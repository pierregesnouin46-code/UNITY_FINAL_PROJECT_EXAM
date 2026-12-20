using System.Collections;
using UnityEngine;

namespace FinalProject.Combat
{
    /// <summary>
    /// The golem's sword (Asset Store "Fantasy Moon sword", green crystal version).
    ///  - Sheathed on the back, it moves to the right hand when a technique starts (Draw)
    ///    and goes back a few seconds after the last technique (Sheathe).
    ///  - Its crystals glow more while the sword is drawn and flare during the ultimate
    ///    (emission colour through a MaterialPropertyBlock; "_Awake" if the CrystalEnergy shader is used).
    ///  - A trail follows the tip of the blade during swings.
    /// The two anchors are children of the Humanoid bones (UpperChest / RightHand), so the sword
    /// follows the animations.
    /// </summary>
    public class CrystalSword : MonoBehaviour
    {
        [SerializeField] private Transform sword;
        [SerializeField] private Transform backAnchor;
        [SerializeField] private Transform handAnchor;
        [SerializeField] private Renderer[] crystalRenderers;
        [SerializeField] private TrailRenderer trail;
        [SerializeField] private float sheatheDelay = 1.2f;
        [SerializeField] private float sheathedGlow = 0.25f;
        [SerializeField] private float drawnGlow = 0.75f;

        public bool IsDrawn { get; private set; }
        /// <summary>While true (a technique is running) the sword stays in the hand.</summary>
        public bool Hold { get; set; }

        private static readonly int AwakeId = Shader.PropertyToID("_Awake");
        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private Color[] baseEmission;
        private bool[] usesAwake;
        private MaterialPropertyBlock block;
        private float glow, glowTarget, flare;
        private float lastUse = float.NegativeInfinity;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            int n = crystalRenderers != null ? crystalRenderers.Length : 0;
            baseEmission = new Color[n];
            usesAwake = new bool[n];
            for (int i = 0; i < n; i++)
            {
                Material m = crystalRenderers[i] != null ? crystalRenderers[i].sharedMaterial : null;
                if (m == null) continue;
                usesAwake[i] = m.HasProperty(AwakeId);
                baseEmission[i] = m.HasProperty(EmissionId) ? m.GetColor(EmissionId) : Color.black;
            }
            Attach(backAnchor);
            glow = glowTarget = sheathedGlow;
            if (trail != null) trail.emitting = false;
        }

        /// <summary>Puts the sword in the hand (called when a technique starts).</summary>
        public void Draw()
        {
            lastUse = Time.time;
            if (IsDrawn) return;
            IsDrawn = true;
            Attach(handAnchor);
            glowTarget = drawnGlow;
        }

        public void SheatheNow()
        {
            Hold = false;
            IsDrawn = false;
            Attach(backAnchor);
            glowTarget = sheathedGlow;
            SetTrail(false);
        }

        public void SetTrail(bool on)
        {
            if (trail == null) return;
            if (on) trail.Clear();
            trail.emitting = on;
        }

        /// <summary>Short burst of light on the blade (impact, ultimate).</summary>
        public void Flare(float amount) => flare = Mathf.Max(flare, amount);

        private void Update()
        {
            if (IsDrawn && !Hold && Time.time - lastUse > sheatheDelay)
            {
                IsDrawn = false;
                Attach(backAnchor);
                glowTarget = sheathedGlow;
                SetTrail(false);
            }

            glow = Mathf.MoveTowards(glow, glowTarget, Time.deltaTime * 2f);
            flare = Mathf.MoveTowards(flare, 0f, Time.deltaTime * 1.5f);
            if (crystalRenderers == null) return;
            for (int i = 0; i < crystalRenderers.Length; i++)
            {
                Renderer r = crystalRenderers[i];
                if (r == null) continue;
                r.GetPropertyBlock(block);
                if (usesAwake[i])
                {
                    block.SetFloat(AwakeId, Mathf.Clamp01(glow + flare));
                    block.SetFloat(HighlightId, flare);
                }
                else block.SetColor(EmissionId, baseEmission[i] * (0.35f + 0.9f * glow + 3f * flare));
                r.SetPropertyBlock(block);
            }
        }

        private void Attach(Transform anchor)
        {
            if (sword == null || anchor == null) return;
            sword.SetParent(anchor, false);
            sword.localPosition = Vector3.zero;
            sword.localRotation = Quaternion.identity;
            // keep the real-world size whatever the scale of the bones
            Vector3 s = anchor.lossyScale;
            sword.localScale = new Vector3(1f / Mathf.Max(0.0001f, s.x), 1f / Mathf.Max(0.0001f, s.y), 1f / Mathf.Max(0.0001f, s.z));
        }
    }
}
