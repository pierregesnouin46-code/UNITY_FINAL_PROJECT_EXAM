using System;
using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 37 - Material with emission and runtime visual state change.
    /// SKILL 36 - Dynamic lighting (the crystal light turns on and pulses).
    /// SKILL 38 - Particles integrated with gameplay (burst on awaken, sparkles while awake).
    ///
    /// A dormant crystal the golem can awaken with Interact (E). It implements IInteractable,
    /// so the PlayerInteractor from the Player &amp; Camera part detects it with no extra code.
    /// On awaken:
    ///  - the "_Awake" value of the CrystalEnergy shader goes from 0 to 1 over a few seconds
    ///    (MaterialPropertyBlock: per-object value without duplicating the material)
    ///  - its Point Light fades in and then pulses
    ///  - a particle burst plays, then idle sparkles loop
    ///  - the camera shakes slightly and the Awakened event tells CrystalObjective.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class AwakenCrystal : MonoBehaviour, IInteractable, IInteractableHighlight
    {
        [SerializeField] private string crystalName = "Crystal";
        [SerializeField] private Renderer[] crystalRenderers;
        [SerializeField] private Light crystalLight;
        [SerializeField] private ParticleSystem awakenBurst;
        [SerializeField] private ParticleSystem idleSparkles;

        [Header("Animation")]
        [SerializeField] private float awakenDuration = 2.5f;
        [SerializeField] private AnimationCurve awakenCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [SerializeField] private float dormantLightIntensity = 0.3f;
        [SerializeField] private float awakeLightIntensity = 6f;
        [SerializeField] private float lightPulseAmount = 0.25f;
        [SerializeField] private float lightPulseSpeed = 2f;

        public bool IsAwake { get; private set; }
        public string CrystalName => crystalName;
        public event Action<AwakenCrystal> Awakened;

        public string InteractionPrompt => IsAwake ? $"{crystalName} (awakened)" : $"Awaken {crystalName}";

        private static readonly int AwakeId = Shader.PropertyToID("_Awake");
        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");
        private MaterialPropertyBlock block;
        private float awakeAmount;
        private float highlight, highlightTarget;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            if (crystalRenderers == null || crystalRenderers.Length == 0) crystalRenderers = GetComponentsInChildren<MeshRenderer>();
            if (crystalLight != null) crystalLight.intensity = dormantLightIntensity;
            ApplyVisuals();
        }

        public bool CanInteract(PlayerInteractor interactor) => !IsAwake;

        public void Interact(PlayerInteractor interactor)
        {
            if (IsAwake) return;
            StartCoroutine(AwakenRoutine());
        }

        public void SetHighlighted(bool value) => highlightTarget = value ? 1f : 0f;

        /// <summary>Awakens the crystal from code (debug, save system...).</summary>
        public void AwakenInstantly()
        {
            IsAwake = true;
            awakeAmount = 1f;
            if (idleSparkles != null) idleSparkles.Play();
            Awakened?.Invoke(this);
        }

        private IEnumerator AwakenRoutine()
        {
            IsAwake = true;
            AudioManager.Joue(Sfx.CristalActive);
            if (awakenBurst != null) awakenBurst.Play();
            CameraEffects.Shake(0.35f);

            float t = 0f;
            while (t < 1f)
            {
                t += Time.deltaTime / awakenDuration;
                awakeAmount = awakenCurve.Evaluate(Mathf.Clamp01(t));
                yield return null;
            }

            awakeAmount = 1f;
            if (idleSparkles != null) idleSparkles.Play();
            Awakened?.Invoke(this);
        }

        private void Update()
        {
            highlight = Mathf.MoveTowards(highlight, highlightTarget, Time.deltaTime * 4f);
            ApplyVisuals();

            if (crystalLight != null)
            {
                float baseIntensity = Mathf.Lerp(dormantLightIntensity, awakeLightIntensity, awakeAmount);
                float pulse = 1f + Mathf.Sin(Time.time * lightPulseSpeed) * lightPulseAmount * awakeAmount;
                crystalLight.intensity = baseIntensity * pulse;
            }
        }

        private void ApplyVisuals()
        {
            if (crystalRenderers == null) return;
            foreach (Renderer r in crystalRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetFloat(AwakeId, awakeAmount);
                block.SetFloat(HighlightId, highlight);
                r.SetPropertyBlock(block);
            }
        }
    }
}
