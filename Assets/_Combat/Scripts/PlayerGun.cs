using System;
using System.Collections;
using System.Collections.Generic;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.Pool;

namespace FinalProject.Combat
{
    [DefaultExecutionOrder(-50)]
    public sealed class PlayerGun : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private GolemAbilities swordAbilities;
        [SerializeField] private CrystalSword sword;
        [SerializeField] private GameObject handgunPrefab;
        [SerializeField] private Material handgunMaterial;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private Vector3 handPosition = Vector3.zero;
        [SerializeField] private Vector3 handRotation = Vector3.zero;
        [Min(0.1f)] [SerializeField] private float gunSize = 0.36f;
        [Min(1)] [SerializeField] private int magazineSize = 4;
        [Min(0.1f)] [SerializeField] private float reloadSeconds = 4f;
        [Min(0f)] [SerializeField] private float damage = 25f;
        [Min(1f)] [SerializeField] private float range = 60f;
        [Min(1f)] [SerializeField] private float bulletSpeed = 90f;

        private const float BulletRadius = 0.0175f;

        public bool Equipped { get; private set; }
        public int Ammo { get; private set; }
        public int MagazineSize => magazineSize;
        public float ReloadSeconds => reloadSeconds;
        public float ReloadRemaining => Mathf.Max(0f, reloadUntil - Time.time);

        private GameObject gunObject;
        private Transform muzzle;
        private Animator playerAnimator;
        private PlayerController playerController;
        private float reloadUntil;
        private float recoil;
        private bool switchQueued;
        private readonly List<Material> gunMaterials = new List<Material>();
        private Material bulletMaterial;
        private Transform projectileRoot;
        private ObjectPool<GameObject> bulletPool;
        private ObjectPool<GameObject> flashPool;
        private readonly HashSet<GameObject> activeBullets = new HashSet<GameObject>();
        private readonly HashSet<GameObject> activeFlashes = new HashSet<GameObject>();

        private void Awake()
        {
            if (input == null) input = GetComponent<PlayerInputReader>();
            if (swordAbilities == null) swordAbilities = GetComponent<GolemAbilities>();
            if (sword == null) sword = GetComponent<CrystalSword>();
            playerController = GetComponent<PlayerController>();
            playerAnimator = GetComponentInChildren<Animator>();
            if (playerAnimator != null)
                playerAnimator.gameObject.AddComponent<GunAimPose>().Setup(this, playerAnimator);
            Ammo = magazineSize;
            InitializeVisualPools();

            if (handgunPrefab == null || handAnchor == null) return;
            gunObject = Instantiate(handgunPrefab, handAnchor);
            gunObject.name = "M1911 Handgun";
            gunObject.transform.localPosition = handPosition;
            Vector3 handScale = handAnchor.lossyScale;
            gunObject.transform.localScale = new Vector3(
                1f / Mathf.Max(0.0001f, handScale.x),
                1f / Mathf.Max(0.0001f, handScale.y),
                1f / Mathf.Max(0.0001f, handScale.z));
            gunObject.transform.localRotation = Quaternion.Euler(handRotation);
            Renderer[] parts = gunObject.GetComponentsInChildren<Renderer>(true);
            int visibleParts = 0;
            foreach (Renderer part in parts)
                if (part.gameObject.activeInHierarchy) visibleParts++;
            if (visibleParts < 3)
            {
                foreach (Renderer part in parts)
                    for (Transform current = part.transform; current != gunObject.transform; current = current.parent)
                        current.gameObject.SetActive(true);
            }

            // Keep the pistol at a predictable size regardless of its import scale.
            float longestSide = 0f;
            foreach (Renderer part in parts)
                if (part.gameObject.activeInHierarchy)
                    longestSide = Mathf.Max(longestSide, part.bounds.size.x, part.bounds.size.y, part.bounds.size.z);
            if (longestSide > 0.001f)
                gunObject.transform.localScale *= gunSize / longestSide;
            foreach (Transform part in gunObject.GetComponentsInChildren<Transform>(true))
                if (part.name == "Barrel_Location") { muzzle = part; break; }
            UseUrpMaterials();
            // The asset's Fire clip has demo animation events. We use our own shot and recoil.
            Animator gunAnimator = gunObject.GetComponentInChildren<Animator>();
            if (gunAnimator != null) gunAnimator.enabled = false;
            gunObject.SetActive(false);
        }

        private void UseUrpMaterials()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return;
            foreach (Renderer renderer in gunObject.GetComponentsInChildren<Renderer>(true))
            {
                Material[] materials = renderer.materials;
                foreach (Material material in materials)
                {
                    if (material == null || !material.HasProperty("_MainTex")) continue;
                    Material source = handgunMaterial != null ? handgunMaterial : material;
                    Texture color = source.GetTexture("_MainTex");
                    Texture normal = source.GetTexture("_BumpMap");
                    Texture metal = source.GetTexture("_MetallicGlossMap");
                    material.shader = lit;
                    material.SetTexture("_BaseMap", color);
                    material.SetTexture("_BumpMap", normal);
                    material.SetTexture("_MetallicGlossMap", metal);
                    material.SetFloat("_Smoothness", 0.6f);
                    if (normal != null) material.EnableKeyword("_NORMALMAP");
                    if (metal != null) material.EnableKeyword("_METALLICSPECGLOSSMAP");
                    gunMaterials.Add(material);
                }
            }
        }

        private void InitializeVisualPools()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) shader = Shader.Find("Unlit/Color");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
            bulletMaterial = new Material(shader);
            Color bulletColor = new Color(1f, 0.75f, 0.25f);
            if (bulletMaterial.HasProperty("_BaseColor")) bulletMaterial.SetColor("_BaseColor", bulletColor);
            else bulletMaterial.color = bulletColor;

            projectileRoot = new GameObject("Gun Visual Pool").transform;
            bulletPool = new ObjectPool<GameObject>(CreateBulletVisual,
                bullet => { activeBullets.Add(bullet); bullet.SetActive(true); },
                bullet =>
                {
                    activeBullets.Remove(bullet);
                    bullet.GetComponent<TrailRenderer>().Clear();
                    bullet.SetActive(false);
                },
                bullet => { activeBullets.Remove(bullet); Destroy(bullet); },
                true, 8, 24);
            flashPool = new ObjectPool<GameObject>(CreateFlashVisual,
                flash => { activeFlashes.Add(flash); flash.SetActive(true); },
                flash => { activeFlashes.Remove(flash); flash.SetActive(false); },
                flash => { activeFlashes.Remove(flash); Destroy(flash); },
                true, 8, 24);
            WarmPool(bulletPool, 8);
            WarmPool(flashPool, 8);
        }

        private static void WarmPool(ObjectPool<GameObject> pool, int count)
        {
            GameObject[] instances = new GameObject[count];
            for (int i = 0; i < count; i++) instances[i] = pool.Get();
            for (int i = 0; i < count; i++) pool.Release(instances[i]);
        }

        private GameObject CreateBulletVisual()
        {
            GameObject bullet = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            bullet.name = "M1911 Bullet";
            bullet.transform.SetParent(projectileRoot, false);
            bullet.transform.localScale = new Vector3(0.035f, 0.08f, 0.035f);
            Collider collider = bullet.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            bullet.GetComponent<Renderer>().sharedMaterial = bulletMaterial;
            TrailRenderer trail = bullet.AddComponent<TrailRenderer>();
            trail.sharedMaterial = bulletMaterial;
            trail.time = 0.2f;
            trail.startWidth = 0.08f;
            trail.endWidth = 0f;
            trail.startColor = new Color(1f, 0.9f, 0.5f);
            trail.endColor = new Color(1f, 0.35f, 0.05f, 0f);
            bullet.SetActive(false);
            return bullet;
        }

        private GameObject CreateFlashVisual()
        {
            GameObject flash = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            flash.name = "Gun Flash";
            flash.transform.SetParent(projectileRoot, false);
            Collider collider = flash.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            flash.GetComponent<Renderer>().sharedMaterial = bulletMaterial;
            flash.SetActive(false);
            return flash;
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            if (bulletPool != null)
                foreach (GameObject bullet in new List<GameObject>(activeBullets)) bulletPool.Release(bullet);
            if (flashPool != null)
                foreach (GameObject flash in new List<GameObject>(activeFlashes)) flashPool.Release(flash);
        }

        private void OnDestroy()
        {
            if (bulletPool != null) bulletPool.Clear();
            if (flashPool != null) flashPool.Clear();
            if (projectileRoot != null) Destroy(projectileRoot.gameObject);
            foreach (Material material in gunMaterials)
                if (material != null) Destroy(material);
            if (bulletMaterial != null) Destroy(bulletMaterial);
        }

        private void Update()
        {
            if (Ammo == 0 && reloadUntil > 0f && Time.time >= reloadUntil)
            {
                Ammo = magazineSize;
                reloadUntil = 0f;
            }

            recoil = Mathf.MoveTowards(recoil, 0f, Time.deltaTime * 60f);
            if (input == null || !input.GameplayEnabled || (playerController != null && !playerController.CanMove)) return;

            if (input.SwitchWeaponPressed) switchQueued = true;
            if (switchQueued && (swordAbilities == null || !swordAbilities.Busy))
            {
                switchQueued = false;
                Equipped = !Equipped;
                if (gunObject != null) gunObject.SetActive(Equipped);
                if (Equipped && sword != null) sword.SheatheNow();
            }

            if (Equipped && input.Technique1Pressed && Ammo > 0)
                Fire();
        }

        private void LateUpdate()
        {
            if (gunObject != null && Equipped)
            {
                Camera aimCamera = Camera.main;
                Vector3 aim = aimCamera != null ? aimCamera.transform.forward : transform.forward;
                gunObject.transform.rotation = Quaternion.LookRotation(aim, Vector3.up)
                    * Quaternion.Euler(handRotation) * Quaternion.Euler(-recoil, 0f, 0f);
            }
        }

        private void Fire()
        {
            Camera aimCamera = Camera.main;
            if (aimCamera == null) return;

            Ammo--;
            AudioManager.Joue(Sfx.Tir);
            recoil = 15f;
            CameraEffects.Shake(0.08f);
            if (Ammo == 0) reloadUntil = Time.time + reloadSeconds;

            Ray ray = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f));
            RaycastHit[] hits = Physics.RaycastAll(ray, range, ~0, QueryTriggerInteraction.Ignore);
            Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            Vector3 aimPoint = ray.GetPoint(range);
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider.transform.IsChildOf(transform)) continue;
                aimPoint = hit.point;
                break;
            }
            Vector3 startPoint = muzzle != null ? muzzle.position + ray.direction * 0.03f
                : gunObject != null ? gunObject.transform.position + ray.direction * 0.25f
                : transform.position + Vector3.up * 1.4f;
            StartCoroutine(ShowBullet(startPoint, aimPoint, ray.direction));
            StartCoroutine(Flash(startPoint, 0.18f, 0.08f));
        }

        private static bool TryLaunchVelocity(Vector3 start, Vector3 target, float speed,
            Vector3 gravity, out Vector3 velocity, out float flightTime)
        {
            Vector3 offset = target - start;
            float distanceSquared = offset.sqrMagnitude;
            velocity = Vector3.zero;
            flightTime = 0f;
            if (distanceSquared < 0.0001f) return false;

            float gravitySquared = gravity.sqrMagnitude;
            if (gravitySquared < 0.0001f)
            {
                flightTime = Mathf.Sqrt(distanceSquared) / speed;
                velocity = offset / flightTime;
                return true;
            }

            // Solve |offset - 0.5 * gravity * t^2| = speed * t for the shorter arc.
            float b = speed * speed + Vector3.Dot(offset, gravity);
            float discriminant = b * b - gravitySquared * distanceSquared;
            if (b <= 0f || discriminant < 0f) return false;

            float timeSquared = 2f * distanceSquared / (b + Mathf.Sqrt(discriminant));
            if (timeSquared <= 0f) return false;
            flightTime = Mathf.Sqrt(timeSquared);
            velocity = offset / flightTime - 0.5f * gravity * flightTime;
            return true;
        }

        private IEnumerator ShowBullet(Vector3 start, Vector3 aimPoint, Vector3 fallbackDirection)
        {
            Vector3 gravity = Physics.gravity;
            float speed = Mathf.Max(1f, bulletSpeed);
            Vector3 towardAim = aimPoint - start;
            bool aimIsAhead = Vector3.Dot(towardAim, fallbackDirection) > 0f;
            Vector3 launchVelocity;
            float flightTime;
            if (!aimIsAhead || !TryLaunchVelocity(start, aimPoint, speed, gravity,
                out launchVelocity, out flightTime))
            {
                launchVelocity = (aimIsAhead ? towardAim.normalized : fallbackDirection) * speed;
                flightTime = range / speed;
            }

            GameObject bullet = bulletPool.Get();
            bullet.transform.SetPositionAndRotation(start,
                Quaternion.FromToRotation(Vector3.up, launchVelocity.normalized));
            bullet.GetComponent<TrailRenderer>().Clear();

            float elapsed = 0f;
            while (elapsed < flightTime)
            {
                float nextTime = Mathf.Min(elapsed + Time.deltaTime, flightTime);
                Vector3 nextPosition = start + launchVelocity * nextTime
                    + 0.5f * gravity * (nextTime * nextTime);
                Vector3 segment = nextPosition - bullet.transform.position;
                float segmentLength = segment.magnitude;

                if (segmentLength > 0f)
                {
                    RaycastHit[] segmentHits = Physics.SphereCastAll(bullet.transform.position,
                        BulletRadius, segment / segmentLength, segmentLength, ~0,
                        QueryTriggerInteraction.Ignore);
                    Array.Sort(segmentHits, (a, b) => a.distance.CompareTo(b.distance));
                    foreach (RaycastHit hit in segmentHits)
                    {
                        if (hit.collider.transform.IsChildOf(transform)) continue;
                        bullet.transform.position = hit.point;
                        float impactTime = Mathf.Lerp(elapsed, nextTime, hit.distance / segmentLength);
                        Vector3 impactDirection = (launchVelocity + gravity * impactTime).normalized;
                        IDamageable target = hit.collider.GetComponentInParent<IDamageable>();
                        if (target != null)
                            target.TakeHit(new HitInfo
                            {
                                Damage = damage,
                                Point = hit.point,
                                Direction = impactDirection,
                                Source = gameObject,
                                Technique = "M1911 Handgun"
                            });
                        StartCoroutine(Flash(hit.point, 0.22f, 0.12f));
                        yield return new WaitForSeconds(0.15f);
                        bulletPool.Release(bullet);
                        yield break;
                    }
                }

                bullet.transform.position = nextPosition;
                Vector3 currentVelocity = launchVelocity + gravity * nextTime;
                if (currentVelocity.sqrMagnitude > 0.0001f)
                    bullet.transform.rotation = Quaternion.FromToRotation(Vector3.up, currentVelocity.normalized);
                elapsed = nextTime;
                yield return null;
            }
            yield return new WaitForSeconds(0.15f);
            bulletPool.Release(bullet);
        }

        private IEnumerator Flash(Vector3 position, float size, float duration)
        {
            GameObject flash = flashPool.Get();
            flash.transform.position = position;
            for (float time = 0f; time < duration; time += Time.deltaTime)
            {
                flash.transform.localScale = Vector3.one * size * (1f - time / duration);
                yield return null;
            }
            flashPool.Release(flash);
        }
    }
}
