using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.Events;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 5 - Interactive switch of the sky level: an arcane rune pedestal.
    /// The golem activates it with E (IInteractable). The floating rune stone above the pedestal
    /// lights up (emission through a MaterialPropertyBlock), spins faster, a burst of particles plays,
    /// then onActivated is invoked (wired to RuneBridge.Build: the bridge assembles itself).
    /// </summary>
    public class RunePedestal : MonoBehaviour, IInteractable, IInteractableHighlight
    {
        [SerializeField] private string prompt = "Activate the rune";
        [SerializeField] private Renderer[] glowRenderers;
        [ColorUsage(true, true)] [SerializeField] private Color dormantColor = new(0.15f, 0.08f, 0.35f);
        [ColorUsage(true, true)] [SerializeField] private Color activeColor = new(1.2f, 0.5f, 4f);
        [SerializeField] private Transform floatingRune;
        [SerializeField] private float idleSpin = 25f;
        [SerializeField] private float activeSpin = 140f;
        [SerializeField] private Light runeLight;
        [SerializeField] private ParticleSystem burst;
        public UnityEvent onActivated;

        public bool IsActive { get; private set; }
        public string InteractionPrompt => IsActive ? "Rune (active)" : prompt;

        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private float glow, highlight, highlightTarget;
        private Vector3 runeBase;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            if (floatingRune != null) runeBase = floatingRune.localPosition;
            Apply();
        }

        public bool CanInteract(PlayerInteractor interactor) => !IsActive;

        public void Interact(PlayerInteractor interactor)
        {
            if (IsActive) return;
            StartCoroutine(ActivateRoutine());
        }

        public void SetHighlighted(bool value) => highlightTarget = value ? 1f : 0f;

        private IEnumerator ActivateRoutine()
        {
            IsActive = true;
            if (burst != null) burst.Play();
            CameraEffects.Shake(0.3f);
            AudioManager.Joue(Sfx.Rune);
            for (float t = 0f; t < 1f; t += Time.deltaTime / 1.2f)
            {
                glow = Mathf.SmoothStep(0f, 1f, t);
                yield return null;
            }
            glow = 1f;
            onActivated?.Invoke();
        }

        private void Update()
        {
            highlight = Mathf.MoveTowards(highlight, highlightTarget, Time.deltaTime * 4f);
            if (floatingRune != null)
            {
                float spin = Mathf.Lerp(idleSpin, activeSpin, glow);
                floatingRune.Rotate(0f, spin * Time.deltaTime, 0f, Space.World);
                floatingRune.localPosition = runeBase + Vector3.up * (Mathf.Sin(Time.time * 1.6f) * 0.15f);
            }
            if (runeLight != null) runeLight.intensity = Mathf.Lerp(0.4f, 4f, glow) + highlight * 0.8f;
            Apply();
        }

        private void Apply()
        {
            if (glowRenderers == null) return;
            Color c = Color.Lerp(dormantColor, activeColor, glow) + activeColor * (0.25f * highlight);
            foreach (Renderer r in glowRenderers)
            {
                if (r == null) continue;
                r.GetPropertyBlock(block);
                block.SetColor(EmissionId, c);
                r.SetPropertyBlock(block);
            }
        }
    }
}
