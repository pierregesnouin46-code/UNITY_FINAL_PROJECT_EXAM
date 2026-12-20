using System;
using System.Collections;
using System.Collections.Generic;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.Rendering;

namespace FinalProject.Combat
{
    /// <summary>
    /// The golem's techniques (SKILL 18 combat + cooldowns, SKILL 19 differentiated abilities),
    /// with stylized "anime" effects (SKILL 38 particles, SKILL 39 custom shaders).
    ///
    ///  1. FRACTURE DE CRISTAL (left click, 4 s)  - diagonal sword strike: a white-hot slash crescent,
    ///     glowing fissures race forward on the ground and crystal clusters burst out one after the other,
    ///     each with a small shockwave, sparkles, crystal shards and cartoon dust; they shatter afterwards.
    ///  2. TOURBILLON DE ROCHE (F, 8 s)           - 360 degree spin: two horizontal slash crescents and a
    ///     wind band, then a double shockwave, a circle of fissures and a ring of crystals tilted outward;
    ///     everything close is hit and pushed away (physics force on rigidbodies).
    ///  3. COEUR DE LA MONTAGNE (X, 60 s, ultimate) - a rune circle draws itself under the golem, energy
    ///     streams up and sparkles converge while its crystals blaze; it leaps and slams the ground:
    ///     hit-stop + slow motion, white flash, light pillar, double shockwave, fissures in a 10 m circle,
    ///     two crowns of giant crystals that shatter in a cascade.
    ///
    /// Every technique: draws the sword, faces the camera direction, plays its Animator state
    /// (trigger), locks movement for its duration, then waits for its cooldown.
    /// Crystals and effect meshes are recycled in an object pool (SKILL 4) instead of being destroyed.
    /// </summary>
    public class GolemAbilities : MonoBehaviour
    {
        [Serializable]
        public class Technique
        {
            public string displayName;
            public string key;
            public float cooldown;
            public string animatorTrigger;
            [NonSerialized] public float readyTime;
            public float Remaining => Mathf.Max(0f, readyTime - Time.time);
            public bool Ready => Time.time >= readyTime;
        }

        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private PlayerController controller;
        [SerializeField] private Animator animator;
        [SerializeField] private CrystalSword sword;
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private Renderer[] golemRenderers;

        [Header("Techniques")]
        public Technique fracture = new() { displayName = "Fracture de Cristal", key = "LMB", cooldown = 4f, animatorTrigger = "Technique1" };
        public Technique whirlwind = new() { displayName = "Tourbillon de Roche", key = "F", cooldown = 8f, animatorTrigger = "Technique2" };
        public Technique ultimate = new() { displayName = "Coeur de la Montagne", key = "X", cooldown = 60f, animatorTrigger = "Ultimate" };

        [Header("Fracture de Cristal")]
        [SerializeField] private float fractureHitDelay = 0.52f;
        [SerializeField] private float fractureDuration = 1.1f;
        [SerializeField] private int fractureSpikes = 9;
        [SerializeField] private float fractureSpacing = 1.35f;
        [SerializeField] private float fractureDamage = 30f;

        [Header("Tourbillon de Roche")]
        [SerializeField] private float whirlwindHitDelay = 0.5f;
        [SerializeField] private float whirlwindDuration = 0.95f;
        [SerializeField] private float whirlwindRadius = 4.5f;
        [SerializeField] private float whirlwindForce = 14f;
        [SerializeField] private float whirlwindDamage = 22f;

        [Header("Coeur de la Montagne (ultimate)")]
        [SerializeField] private float ultimateImpactDelay = 1.17f;
        [SerializeField] private float ultimateDuration = 2.3f;
        [SerializeField] private float ultimateRadius = 10f;
        [SerializeField] private float ultimateForce = 30f;
        [SerializeField] private float ultimateDamage = 90f;
        [ColorUsage(true, true)] [SerializeField] private Color golemBlazeColor = new(0.6f, 9f, 2.5f);

        [Header("Stylized effects (built by Tools > Player & Camera > 6)")]
        [SerializeField] private Mesh[] crystalMeshes;
        [SerializeField] private Material crystalMaterial;
        [SerializeField] private Material crystalMaterialBig;
        [SerializeField] private Mesh slashMesh;
        [SerializeField] private Mesh groundQuad;
        [SerializeField] private Mesh cylinderMesh;
        [SerializeField] private Material slashMaterial;
        [SerializeField] private Material shockwaveMaterial;
        [SerializeField] private Material cracksMaterial;
        [SerializeField] private Material runesMaterial;
        [SerializeField] private Material pillarMaterial;
        [SerializeField] private Material windMaterial;
        [SerializeField] private ParticleSystem sparkles;
        [SerializeField] private ParticleSystem crystalShards;
        [SerializeField] private ParticleSystem toonDust;
        [SerializeField] private ParticleSystem energyStreaks;
        [Header("Extra effects from Cartoon FX Remaster Free (optional)")]
        [SerializeField] private GameObject cfxGroundHit;
        [SerializeField] private GameObject cfxSwordHit;
        [SerializeField] private GameObject cfxSpinTrail;
        [Tooltip("Colour applied to the neutral / blue Cartoon FX effects so they match the golem")]
        [SerializeField] private Color cfxTint = new(0.45f, 1f, 0.62f, 1f);
        [SerializeField] private Light impactLight;

        public bool Busy { get; private set; }
        public event Action<Technique> TechniqueUsed;

        // Shader properties
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private static readonly int ProgressId = Shader.PropertyToID("_Progress");
        private static readonly int FadeId = Shader.PropertyToID("_Fade");
        private static readonly int GrowId = Shader.PropertyToID("_Grow");
        private static readonly int DissolveId = Shader.PropertyToID("_Dissolve");
        private static readonly int FlashId = Shader.PropertyToID("_Flash");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int SeedId = Shader.PropertyToID("_Seed");
        private static readonly int ScaleId = Shader.PropertyToID("_Scale");
        private static readonly int AspectId = Shader.PropertyToID("_Aspect");
        private static readonly int WidthId = Shader.PropertyToID("_Width");

        /// <summary>One pooled effect object: a mesh, a renderer and its own property block.</summary>
        private class Fx
        {
            public Transform T;
            public MeshFilter Filter;
            public MeshRenderer Renderer;
            public readonly MaterialPropertyBlock Block = new();
        }

        private readonly Stack<Fx> fxPool = new();
        private readonly HashSet<IDamageable> alreadyHit = new();
        private readonly Collider[] overlap = new Collider[64];
        private readonly RaycastHit[] rayHits = new RaycastHit[8];
        private MaterialPropertyBlock golemBlock;
        private Color[] baseEmission;
        private Transform fxRoot;
        private PlayerFootIK footIK;
        private PlayerGun gun;

        private void Awake()
        {
            golemBlock = new MaterialPropertyBlock();
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (controller == null) controller = GetComponent<PlayerController>();
            gun = GetComponent<PlayerGun>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            if (golemRenderers != null)
            {
                baseEmission = new Color[golemRenderers.Length];
                for (int i = 0; i < golemRenderers.Length; i++)
                {
                    Material m = golemRenderers[i] != null ? golemRenderers[i].sharedMaterial : null;
                    baseEmission[i] = m != null && m.HasProperty(EmissionId) ? m.GetColor(EmissionId) : Color.black;
                }
            }
            if (impactLight != null) impactLight.intensity = 0f;
            fxRoot = new GameObject("GolemTechniqueFX").transform; // effects live in the world, not on the golem
        }

        private void Update()
        {
            if (input == null || Busy || !controller.CanMove || !controller.IsGrounded
                || (gun != null && gun.Equipped)) return;
            if (input.UltimatePressed && ultimate.Ready) StartCoroutine(Ultimate());
            else if (input.Technique2Pressed && whirlwind.Ready) StartCoroutine(Whirlwind());
            else if (input.Technique1Pressed && fracture.Ready) StartCoroutine(Fracture());
        }

        // ==================================================================
        // 1. Fracture de Cristal
        // ==================================================================
        private IEnumerator Fracture()
        {
            Begin(fracture);
            yield return Wait(0.15f);
            sword.SetTrail(true);
            yield return Wait(fractureHitDelay - 0.23f);

            // the slash crescent comes just before the blade hits the ground
            // crescent facing the camera (behind the golem), from top-right down to bottom-left
            Vector3 fwd = Flat(transform.forward);
            Vector3 right = Flat(transform.right);
            Quaternion facing = Quaternion.AngleAxis(-28f, fwd) * Quaternion.LookRotation(right, -fwd);
            Slash(transform.position + Vector3.up * 1.4f + fwd * 1.3f, facing, 2.1f, 0.26f, clockwise: true);
            yield return Wait(0.08f);

            sword.SetTrail(false);
            sword.Flare(0.8f);
            CameraEffects.Shake(0.4f);
            Vector3 origin = transform.position;
            float length = 1.8f + fractureSpikes * fractureSpacing + 0.8f;
            CracksLine(origin + fwd * 0.6f, fwd, length, 3.4f, 0.4f, 1.2f, 0.5f);
            Shockwave(origin + fwd * 1.4f, 2.4f, 0.32f, 0.08f);
            SpawnPrefab(cfxSwordHit, origin + fwd * 1.5f + Vector3.up * 0.9f, Quaternion.LookRotation(fwd), 1.3f, true);
            SpawnPrefab(cfxGroundHit, origin + fwd * 1.6f, Quaternion.identity, 1.1f, false);

            alreadyHit.Clear();
            for (int i = 0; i < fractureSpikes; i++)
            {
                Vector3 p = origin + fwd * (1.8f + i * fractureSpacing) + Flat(transform.right) * Mathf.Sin(i * 1.7f) * 0.35f;
                if (TryGround(p, out Vector3 ground))
                {
                    float h = Mathf.Lerp(1.3f, 2.7f, Mathf.Sin(i / (float)(fractureSpikes - 1) * Mathf.PI));
                    if (i == fractureSpikes - 1) h *= 1.25f;
                    StartCoroutine(Crystal(ground, fwd, h, 1f, 0.95f, false, UnityEngine.Random.Range(-10f, 10f)));
                    Shockwave(ground, 0.9f + h * 0.3f, 0.28f, 0.13f);
                    EmitBurst(toonDust, ground + Vector3.up * 0.2f, 3, 3.2f, 0.6f);
                    EmitBurst(crystalShards, ground + Vector3.up * 0.4f, 4, 6f, 1.3f);
                    EmitBurst(sparkles, ground + Vector3.up * h * 0.5f, 3, 2.5f, 0.5f);
                    HitArea(ground + Vector3.up, 1.4f, fractureDamage, 6f, "Fracture de Cristal");
                }
                yield return Wait(0.035f);
            }
            yield return Wait(Mathf.Max(0f, fractureDuration - fractureHitDelay - fractureSpikes * 0.035f));
            End();
        }

        // ==================================================================
        // 2. Tourbillon de Roche
        // ==================================================================
        private IEnumerator Whirlwind()
        {
            Begin(whirlwind);
            sword.SetTrail(true);
            Vector3 c = transform.position;
            float yaw = transform.eulerAngles.y;
            yield return Wait(0.1f);

            WindBand(c, 2.2f, 1.9f, 0.6f);
            SpawnPrefab(cfxSpinTrail, c + Vector3.up * 1.0f, Quaternion.Euler(0f, yaw, 0f), 1.5f, true);
            // tilted a little so the crescents are seen from the camera
            Slash(c + Vector3.up * 1.15f, Quaternion.Euler(0f, yaw - 90f, 0f) * Quaternion.Euler(14f, 0f, 0f), 2.7f, 0.3f, clockwise: true);
            yield return Wait(0.16f);
            Slash(c + Vector3.up * 0.9f, Quaternion.Euler(0f, yaw + 90f, 0f) * Quaternion.Euler(-12f, 0f, 0f), 3.1f, 0.3f, clockwise: true);
            yield return Wait(Mathf.Max(0f, whirlwindHitDelay - 0.26f));

            sword.Flare(0.6f);
            CameraEffects.Shake(0.45f);
            Shockwave(c, 5.6f, 0.42f, 0.05f);
            Shockwave(c, 4.2f, 0.6f, 0.15f);
            CracksCircle(c, 4.8f, 0.25f, 0.9f, 0.5f);
            SpawnPrefab(cfxGroundHit, c, Quaternion.identity, 1.6f, false);
            RadialBurst(crystalShards, c + Vector3.up * 1.0f, 36, 11f, 0.35f);
            RadialBurst(toonDust, c + Vector3.up * 0.25f, 22, 6.5f, 0.05f);
            RadialBurst(sparkles, c + Vector3.up * 1.1f, 28, 9f, 0.2f);
            alreadyHit.Clear();
            HitArea(c + Vector3.up, whirlwindRadius, whirlwindDamage, whirlwindForce, "Tourbillon de Roche");

            // a ring of crystals tilted outward
            for (int i = 0; i < 8; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, yaw + i * 45f + 22f, 0f) * Vector3.forward;
                if (TryGround(c + dir * 3f, out Vector3 ground))
                    StartCoroutine(Crystal(ground, dir, UnityEngine.Random.Range(1.2f, 1.7f), 1f, 0.8f, false, 32f));
            }
            yield return Wait(Mathf.Max(0f, whirlwindDuration - whirlwindHitDelay - 0.3f));
            sword.SetTrail(false);
            yield return Wait(0.3f);
            End();
        }

        // ==================================================================
        // 3. Coeur de la Montagne (ultimate)
        // ==================================================================
        private IEnumerator Ultimate()
        {
            Begin(ultimate);
            Vector3 c = transform.position;
            StartCoroutine(RuneCircle(c, 3.6f, ultimateImpactDelay));
            if (energyStreaks != null) energyStreaks.Play();
            CameraEffects.Shake(0.15f);
            bool leapDone = false;

            // Charge: crystals blaze, sparkles converge, then the leap
            float nextSpark = 0f;
            for (float t = 0f; t < ultimateImpactDelay; t += Time.deltaTime)
            {
                float k = Mathf.Clamp01(t / ultimateImpactDelay);
                SetGolemGlow(k * k);
                sword.Flare(k);
                if (t >= nextSpark) { nextSpark = t + 0.03f; Converge(c + Vector3.up * 1.2f, 3.2f, 2); }
                if (!leapDone && t > 0.55f)
                {
                    leapDone = true;
                    Shockwave(c, 2f, 0.3f, 0.1f);
                    RadialBurst(toonDust, c + Vector3.up * 0.2f, 12, 4.5f, 0.1f);
                    sword.SetTrail(true);
                }
                yield return null;
            }

            // IMPACT
            if (energyStreaks != null) energyStreaks.Stop();
            sword.SetTrail(false);
            c = transform.position;
            if (CameraEffects.Instance != null) CameraEffects.Instance.KickFov(14f);
            CameraEffects.Shake(1f);
            FinalProject.World.ScreenOverlay.Instance.Flash(new Color(0.85f, 1f, 0.92f, 0.8f), 0.45f);

            Shockwave(c, 12f, 0.55f, 0.03f);
            Shockwave(c, 9f, 0.95f, 0.12f);
            CracksCircle(c, 10.5f, 0.22f, 2f, 0.8f);
            Pillar(c, 1.9f, 18f, 0.8f);
            WindBand(c, 3.2f, 2.6f, 0.5f);
            SpawnPrefab(cfxGroundHit, c, Quaternion.identity, 2.8f, false);
            RadialBurst(crystalShards, c + Vector3.up * 0.5f, 70, 20f, 0.25f);
            RadialBurst(toonDust, c + Vector3.up * 0.2f, 46, 11f, 0.03f);
            RadialBurst(sparkles, c + Vector3.up * 1.2f, 70, 15f, 0.35f);
            if (impactLight != null) StartCoroutine(ImpactLight());
            alreadyHit.Clear();
            HitArea(c + Vector3.up, ultimateRadius, ultimateDamage, ultimateForce, "Coeur de la Montagne");
            StartCoroutine(Crown(c, 10, 4.2f, 3.4f, 0f, 2f));
            StartCoroutine(Crown(c, 14, 7.4f, 4.6f, 0.12f, 2.2f));

            // hit-stop, then a short slow motion
            Time.timeScale = 0.05f;
            yield return new WaitForSecondsRealtime(0.09f);
            Time.timeScale = 0.45f;
            yield return new WaitForSecondsRealtime(0.45f);
            Time.timeScale = 1f;

            for (float t = 0f; t < 1.2f; t += Time.deltaTime)
            {
                SetGolemGlow(1f - t / 1.2f);
                yield return null;
            }
            SetGolemGlow(0f);
            yield return Wait(Mathf.Max(0f, ultimateDuration - ultimateImpactDelay - 1.7f));
            End();
        }

        private IEnumerator Crown(Vector3 centre, int count, float radius, float height, float delay, float life)
        {
            yield return new WaitForSeconds(delay);
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = Quaternion.Euler(0f, i * 360f / count + delay * 100f, 0f) * Vector3.forward;
                if (TryGround(centre + dir * radius, out Vector3 ground))
                {
                    // the outer crown shatters a little later: a cascade from the centre outward
                    StartCoroutine(Crystal(ground, dir, height * UnityEngine.Random.Range(0.8f, 1.15f), 1.15f, life + i * 0.03f, true, 20f));
                    EmitBurst(toonDust, ground + Vector3.up * 0.2f, 3, 4f, 0.5f);
                    EmitBurst(sparkles, ground + Vector3.up * height * 0.6f, 2, 3f, 0.4f);
                }
            }
        }

        private IEnumerator ImpactLight()
        {
            impactLight.transform.position = transform.position + Vector3.up * 1.5f;
            for (float t = 0f; t < 1f; t += Time.unscaledDeltaTime / 0.9f)
            {
                impactLight.intensity = Mathf.Lerp(25f, 0f, t);
                yield return null;
            }
            impactLight.intensity = 0f;
        }

        // ==================================================================
        // Stylized effect building blocks
        // ==================================================================

        /// <summary>A crystal cluster grows out of the ground with a white flash, stays, then shatters.</summary>
        private IEnumerator Crystal(Vector3 ground, Vector3 forward, float height, float girth, float life, bool big, float tiltOutward)
        {
            if (crystalMeshes == null || crystalMeshes.Length == 0) yield break;
            Mesh mesh = crystalMeshes[UnityEngine.Random.Range(0, crystalMeshes.Length)];
            Fx fx = GetFx(mesh, big ? crystalMaterialBig : crystalMaterial, true);
            Quaternion rot = Quaternion.LookRotation(forward, Vector3.up)
                           * Quaternion.Euler(tiltOutward, UnityEngine.Random.Range(0f, 360f), UnityEngine.Random.Range(-6f, 6f));
            fx.T.SetPositionAndRotation(ground, rot);
            Vector3 full = new(height * 0.85f * girth, height, height * 0.85f * girth);

            // grow (0.16 s) with a small overshoot, white flash fading out
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.16f)
            {
                float k = Mathf.Clamp01(t);
                float overshoot = 1f + 0.14f * Mathf.Sin(k * Mathf.PI);
                fx.T.localScale = new Vector3(full.x * (0.7f + 0.3f * k), full.y * overshoot, full.z * (0.7f + 0.3f * k));
                fx.Block.SetFloat(GrowId, 1f - (1f - k) * (1f - k));
                fx.Block.SetFloat(FlashId, 1f - k * 0.6f);
                fx.Block.SetFloat(DissolveId, 0f);
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            fx.T.localScale = full;
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.2f)
            {
                fx.Block.SetFloat(GrowId, 1f);
                fx.Block.SetFloat(FlashId, (1f - Mathf.Clamp01(t)) * 0.4f);
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            fx.Block.SetFloat(FlashId, 0f);
            fx.Renderer.SetPropertyBlock(fx.Block);
            yield return new WaitForSeconds(Mathf.Max(0f, life - 0.2f));

            // shatter: dissolve with glowing edges + shards and sparkles
            Vector3 middle = ground + Vector3.up * height * 0.45f;
            EmitBurst(crystalShards, middle, Mathf.RoundToInt(3 + height * 2.5f), 4.5f, 0.9f, height * 0.25f);
            EmitBurst(sparkles, middle, Mathf.RoundToInt(2 + height), 2.5f, 0.5f, height * 0.3f);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.28f)
            {
                fx.Block.SetFloat(DissolveId, Mathf.Clamp01(t));
                fx.Block.SetFloat(FlashId, Mathf.Clamp01(t) * 0.25f);
                fx.T.localScale = full * (1f + 0.06f * t);
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            Release(fx);
        }

        /// <summary>Crescent slash on an arc mesh (radius in metres). Clockwise = seen from above / from the arc normal.</summary>
        private void Slash(Vector3 centre, Quaternion rotation, float radius, float duration, bool clockwise)
        {
            if (slashMesh == null) return;
            Fx fx = GetFx(slashMesh, slashMaterial, false);
            fx.T.SetPositionAndRotation(centre, rotation);
            fx.T.localScale = new Vector3(clockwise ? -radius : radius, radius, radius);
            StartCoroutine(Animate(fx, duration, (f, t) =>
            {
                float e = 1f - (1f - t) * (1f - t);
                f.Block.SetFloat(ProgressId, Mathf.Lerp(0f, 1.6f, e));
                f.Block.SetFloat(FadeId, 1f - Mathf.SmoothStep(0.75f, 1f, t));
            }));
        }

        /// <summary>Ring that grows on the ground up to 'radius' metres.</summary>
        private void Shockwave(Vector3 centre, float radius, float duration, float width)
        {
            if (groundQuad == null) return;
            Fx fx = GetFx(groundQuad, shockwaveMaterial, false);
            PlaceOnGround(fx, centre, 0.06f);
            fx.T.localScale = new Vector3(radius * 2.2f, 1f, radius * 2.2f);
            fx.Block.SetFloat(WidthId, width);
            fx.Block.SetFloat(SeedId, UnityEngine.Random.Range(0f, 50f));
            StartCoroutine(Animate(fx, duration, (f, t) =>
            {
                float e = 1f - Mathf.Pow(1f - t, 3f);
                f.Block.SetFloat(ProgressId, Mathf.Lerp(0.02f, 0.88f, e));
                f.Block.SetFloat(FadeId, 1f - Mathf.SmoothStep(0.45f, 1f, t));
            }));
        }

        private void CracksCircle(Vector3 centre, float radius, float reveal, float hold, float fade)
        {
            if (groundQuad == null) return;
            Fx fx = GetFx(groundQuad, cracksMaterial, false);
            PlaceOnGround(fx, centre, 0.05f + radius * 0.012f);
            fx.T.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
            fx.Block.SetFloat(ScaleId, radius * 2f / 0.9f);
            fx.Block.SetFloat(AspectId, 1f);
            fx.Block.SetFloat(SeedId, UnityEngine.Random.Range(0f, 50f));
            StartCoroutine(RevealHoldFade(fx, reveal, hold, fade));
        }

        /// <summary>
        /// Fissures racing forward along a line. The line is cut into pieces of ~2.5 m, each laid on the
        /// ground under it (a single long quad would sink into uneven terrain).
        /// </summary>
        private void CracksLine(Vector3 start, Vector3 forward, float length, float width, float reveal, float hold, float fade)
        {
            if (groundQuad == null) return;
            int pieces = Mathf.Max(1, Mathf.CeilToInt(length / 2.5f));
            float seed = UnityEngine.Random.Range(0f, 50f);
            for (int k = 0; k < pieces; k++)
            {
                Fx fx = GetFx(groundQuad, cracksMaterial, false);
                Vector3 mid = start + forward * length * (k + 0.5f) / pieces;
                Vector3 normal = Vector3.up;
                if (TryGround(mid, out Vector3 g, out Vector3 n)) { mid = g; normal = n; }
                fx.T.SetPositionAndRotation(mid + normal * 0.05f, Quaternion.LookRotation(Vector3.ProjectOnPlane(forward, normal), normal));
                fx.T.localScale = new Vector3(width, 1f, length / pieces * 1.03f);
                fx.Block.SetFloat(ScaleId, width / 0.8f);
                fx.Block.SetFloat(AspectId, length / width);
                fx.Block.SetFloat(SeedId, seed);
                fx.Block.SetFloat("_Shape", 1f);
                fx.Block.SetFloat("_AlongStart", k / (float)pieces);
                fx.Block.SetFloat("_AlongSize", 1f / pieces);
                StartCoroutine(RevealHoldFade(fx, reveal, hold, fade));
            }
        }

        private IEnumerator RevealHoldFade(Fx fx, float reveal, float hold, float fade)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / reveal)
            {
                fx.Block.SetFloat(ProgressId, 1f - Mathf.Pow(1f - t, 2f));
                fx.Block.SetFloat(FadeId, 1f);
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            fx.Block.SetFloat(ProgressId, 1.1f);
            fx.Renderer.SetPropertyBlock(fx.Block);
            yield return new WaitForSeconds(hold);
            for (float t = 0f; t < 1f; t += Time.deltaTime / fade)
            {
                fx.Block.SetFloat(FadeId, 1f - t);
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            fx.Block.SetFloat("_Shape", 0f);
            Release(fx);
        }

        /// <summary>Magic circle drawn under the golem during the charge; it flares and vanishes at the impact.</summary>
        private IEnumerator RuneCircle(Vector3 centre, float radius, float impactTime)
        {
            if (groundQuad == null) yield break;
            Fx fx = GetFx(groundQuad, runesMaterial, false);
            PlaceOnGround(fx, centre, 0.07f);
            fx.T.localScale = new Vector3(radius * 2f, 1f, radius * 2f);
            fx.Block.SetFloat(SeedId, UnityEngine.Random.Range(0f, 20f));
            for (float t = 0f; t < impactTime; t += Time.deltaTime)
            {
                fx.Block.SetFloat(ProgressId, Mathf.Clamp01(t / 0.45f));
                fx.Block.SetFloat(FadeId, 0.6f + 0.6f * (t / impactTime));
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            for (float t = 0f; t < 1f; t += Time.deltaTime / 0.5f)
            {
                float s = radius * 2f * (1f + 1.4f * (1f - Mathf.Pow(1f - t, 2f)));
                fx.T.localScale = new Vector3(s, 1f, s);
                fx.Block.SetFloat(FadeId, 1.4f * (1f - t));
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            Release(fx);
        }

        private void Pillar(Vector3 centre, float radius, float height, float duration)
        {
            if (cylinderMesh == null) return;
            Fx fx = GetFx(cylinderMesh, pillarMaterial, false);
            fx.T.SetPositionAndRotation(GroundAt(centre), Quaternion.identity);
            StartCoroutine(Animate(fx, duration, (f, t) =>
            {
                float r = radius * Mathf.Lerp(1f, 0.15f, t * t);
                f.T.localScale = new Vector3(r, height * (0.6f + 0.4f * Mathf.Min(1f, t * 6f)), r);
                f.Block.SetFloat(FadeId, 1f - Mathf.SmoothStep(0.5f, 1f, t));
            }));
        }

        private void WindBand(Vector3 centre, float radius, float height, float duration)
        {
            if (cylinderMesh == null) return;
            Fx fx = GetFx(cylinderMesh, windMaterial, false);
            fx.T.SetPositionAndRotation(GroundAt(centre) + Vector3.up * 0.1f, Quaternion.identity);
            StartCoroutine(Animate(fx, duration, (f, t) =>
            {
                float r = radius * Mathf.Lerp(0.6f, 1.25f, 1f - (1f - t) * (1f - t));
                f.T.localScale = new Vector3(r, height * Mathf.Lerp(1f, 0.6f, t), r);
                f.T.Rotate(0f, 900f * Time.deltaTime, 0f);
                f.Block.SetFloat(FadeId, Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI));
            }));
        }

        /// <summary>Sparkles appear around a circle and fly to the centre (energy gathering).</summary>
        private void Converge(Vector3 centre, float radius, int count)
        {
            if (sparkles == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                Vector3 dir = UnityEngine.Random.onUnitSphere;
                dir.y = Mathf.Abs(dir.y) * 0.6f;
                Vector3 from = centre + dir.normalized * radius;
                ep.position = from;
                ep.velocity = (centre - from) / 0.35f;
                ep.startLifetime = 0.35f;
                sparkles.Emit(ep, 1);
            }
        }

        /// <summary>Spawns a Cartoon FX prefab (if assigned); 'tint' recolours it in the golem's green.</summary>
        private void SpawnPrefab(GameObject prefab, Vector3 position, Quaternion rotation, float scale, bool tint)
        {
            if (prefab == null) return;
            GameObject go = Instantiate(prefab, position, rotation, fxRoot);
            go.transform.localScale = Vector3.one * scale;
            foreach (ParticleSystem ps in go.GetComponentsInChildren<ParticleSystem>(true))
            {
                var main = ps.main;
                main.scalingMode = ParticleSystemScalingMode.Hierarchy; // follows the scale given here
                if (!tint) continue;
                ParticleSystem.MinMaxGradient c = main.startColor;
                c.color *= cfxTint; c.colorMin *= cfxTint; c.colorMax *= cfxTint;
                main.startColor = c;
            }
            if (tint)
                foreach (Light l in go.GetComponentsInChildren<Light>(true)) l.color *= cfxTint;
            Destroy(go, 4f);
        }

        // ------------------------------------------------------------------
        // Pool
        // ------------------------------------------------------------------
        private Fx GetFx(Mesh mesh, Material material, bool castShadows)
        {
            Fx fx;
            if (fxPool.Count > 0) fx = fxPool.Pop();
            else
            {
                var go = new GameObject("FX");
                go.transform.SetParent(fxRoot, false);
                fx = new Fx { T = go.transform, Filter = go.AddComponent<MeshFilter>(), Renderer = go.AddComponent<MeshRenderer>() };
                fx.Renderer.lightProbeUsage = LightProbeUsage.Off;
                fx.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            fx.Filter.sharedMesh = mesh;
            fx.Renderer.sharedMaterial = material;
            fx.Renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            fx.Block.Clear();
            fx.Renderer.SetPropertyBlock(fx.Block);
            fx.T.localScale = Vector3.one;
            fx.T.gameObject.SetActive(true);
            return fx;
        }

        private void Release(Fx fx)
        {
            fx.T.gameObject.SetActive(false);
            fxPool.Push(fx);
        }

        private IEnumerator Animate(Fx fx, float duration, Action<Fx, float> step)
        {
            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                step(fx, Mathf.Clamp01(t));
                fx.Renderer.SetPropertyBlock(fx.Block);
                yield return null;
            }
            step(fx, 1f);
            Release(fx);
        }

        // ==================================================================
        // Shared helpers
        // ==================================================================
        private void Begin(Technique technique)
        {
            Busy = true;
            technique.readyTime = Time.time + technique.cooldown;
            TechniqueUsed?.Invoke(technique);

            // face where the camera looks
            if (cameraTransform != null)
            {
                Vector3 f = Flat(cameraTransform.forward);
                if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(f, Vector3.up);
            }
            controller.CanMove = false;
            if (footIK == null && animator != null) footIK = animator.GetComponent<PlayerFootIK>();
            if (footIK != null) footIK.Suppressed = true;
            sword.Draw();
            sword.Hold = true;
            if (animator != null && !string.IsNullOrEmpty(technique.animatorTrigger)) animator.SetTrigger(technique.animatorTrigger);
        }

        private void End()
        {
            sword.Hold = false;
            sword.Draw(); // keeps the sword in hand a little longer
            controller.CanMove = true;
            if (footIK != null) footIK.Suppressed = false;
            Busy = false;
        }

        private void HitArea(Vector3 centre, float radius, float damage, float force, string technique)
        {
            int count = Physics.OverlapSphereNonAlloc(centre, radius, overlap, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider c = overlap[i];
                if (c.transform.IsChildOf(transform)) continue;
                Vector3 dir = Flat(c.bounds.center - centre).normalized;

                IDamageable target = c.GetComponentInParent<IDamageable>();
                if (target != null && alreadyHit.Add(target))
                    target.TakeHit(new HitInfo { Damage = damage, Point = c.ClosestPoint(centre), Direction = dir, Force = force, Source = gameObject, Technique = technique });

                Rigidbody rb = c.attachedRigidbody;
                if (rb != null && !rb.isKinematic)
                    rb.AddExplosionForce(force, centre - Vector3.up, radius * 1.2f, 0.6f, ForceMode.Impulse);
            }
        }

        private void SetGolemGlow(float k)
        {
            if (golemRenderers == null) return;
            for (int i = 0; i < golemRenderers.Length; i++)
            {
                Renderer r = golemRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(golemBlock);
                golemBlock.SetColor(EmissionId, Color.Lerp(baseEmission[i], golemBlazeColor, k));
                r.SetPropertyBlock(golemBlock);
            }
        }

        private bool TryGround(Vector3 p, out Vector3 ground)
        {
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 3f, Vector3.down, rayHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            ground = p;
            for (int i = 0; i < n; i++)
            {
                if (rayHits[i].collider.transform.IsChildOf(transform)) continue;
                if (rayHits[i].distance < best) { best = rayHits[i].distance; ground = rayHits[i].point; }
            }
            return best < float.MaxValue;
        }

        private Vector3 GroundAt(Vector3 p) => TryGround(p, out Vector3 g) ? g : p;

        private bool TryGround(Vector3 p, out Vector3 ground, out Vector3 normal)
        {
            normal = Vector3.up;
            int n = Physics.RaycastNonAlloc(p + Vector3.up * 3f, Vector3.down, rayHits, 8f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            ground = p;
            for (int i = 0; i < n; i++)
            {
                if (rayHits[i].collider.transform.IsChildOf(transform)) continue;
                if (rayHits[i].distance < best) { best = rayHits[i].distance; ground = rayHits[i].point; normal = rayHits[i].normal; }
            }
            return best < float.MaxValue;
        }

        /// <summary>Lays a flat effect on the ground, tilted like the ground, slightly above it, random turn.</summary>
        private void PlaceOnGround(Fx fx, Vector3 centre, float lift)
        {
            Vector3 normal = Vector3.up;
            if (TryGround(centre, out Vector3 g, out Vector3 n)) { centre = g; normal = Vector3.Slerp(Vector3.up, n, 0.7f); }
            Quaternion spin = Quaternion.AngleAxis(UnityEngine.Random.Range(0f, 360f), normal);
            fx.T.SetPositionAndRotation(centre + normal * lift, spin * Quaternion.FromToRotation(Vector3.up, normal));
        }

        /// <summary>Random burst around a point, biased upward.</summary>
        private static void EmitBurst(ParticleSystem ps, Vector3 position, int count, float speed, float upward, float spread = 0.15f)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                ep.position = position + UnityEngine.Random.insideUnitSphere * spread;
                ep.velocity = (UnityEngine.Random.onUnitSphere + Vector3.up * upward).normalized * speed * UnityEngine.Random.Range(0.45f, 1f);
                ps.Emit(ep, 1);
            }
        }

        /// <summary>Particles thrown outward in a horizontal ring (shockwave).</summary>
        private static void RadialBurst(ParticleSystem ps, Vector3 centre, int count, float speed, float upward)
        {
            if (ps == null) return;
            var ep = new ParticleSystem.EmitParams();
            for (int i = 0; i < count; i++)
            {
                float a = i * Mathf.PI * 2f / count + UnityEngine.Random.Range(-0.05f, 0.05f);
                Vector3 dir = new(Mathf.Cos(a), upward * UnityEngine.Random.Range(0.5f, 1.5f), Mathf.Sin(a));
                ep.position = centre + new Vector3(dir.x, 0f, dir.z) * 0.6f;
                ep.velocity = dir.normalized * speed * UnityEngine.Random.Range(0.7f, 1f);
                ps.Emit(ep, 1);
            }
        }

        private static Vector3 Flat(Vector3 v) { v.y = 0f; return v.sqrMagnitude > 0.0001f ? v.normalized : Vector3.forward; }

        private static WaitForSeconds Wait(float s) => new(Mathf.Max(0f, s));

        private void OnDisable()
        {
            if (Time.timeScale < 1f) Time.timeScale = 1f;
            if (controller != null) controller.CanMove = true;
            Busy = false;
        }

        private void OnDestroy()
        {
            if (fxRoot != null) Destroy(fxRoot.gameObject);
        }
    }
}
