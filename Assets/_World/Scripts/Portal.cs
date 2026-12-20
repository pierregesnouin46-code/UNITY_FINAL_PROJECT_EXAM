using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// Magic portal between two levels.
    ///  - Dormant: the stone ring is dark, the vortex is closed.
    ///  - Activate(): after a short delay the ring runes light up, the vortex opens
    ///    (custom shader "FinalProject/PortalVortex", _Open 0 -> 1), light + particles start.
    ///  - Walking into the trigger loads the target scene behind a fade (ScreenOverlay).
    /// In the forest it is activated by CrystalObjective.onAllAwakened (after the sanctuary gate opens).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class Portal : MonoBehaviour
    {
        [Header("Travel")]
        [SerializeField] private string targetScene = "SkyLevel";
        [SerializeField] private string targetTitle = "The Isles of Azur'thal";
        [SerializeField] private string targetSubtitle = "Rekindle the Heart of the Spire";
        [SerializeField] private bool startActive;

        [Header("Visuals")]
        [SerializeField] private Transform vortex;
        [SerializeField] private Renderer vortexRenderer;
        [SerializeField] private Renderer[] runeRenderers;
        [ColorUsage(true, true)] [SerializeField] private Color runeColor = new(1.6f, 0.6f, 4f);
        [SerializeField] private Light portalLight;
        [SerializeField] private float lightIntensity = 8f;
        [SerializeField] private ParticleSystem swirl;
        [SerializeField] private ParticleSystem burst;
        [SerializeField] private float activateDelay = 2.8f;
        [SerializeField] private float openDuration = 2.2f;

        public bool IsOpen { get; private set; }

        private static readonly int OpenId = Shader.PropertyToID("_Open");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");
        private MaterialPropertyBlock block;
        private bool travelling;

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            GetComponent<Collider>().isTrigger = true;
            SetOpenAmount(startActive ? 1f : 0f);
            IsOpen = startActive;
            if (startActive && swirl != null) swirl.Play();
        }

        public void Activate()
        {
            if (IsOpen) return;
            StartCoroutine(OpenRoutine());
        }

        private IEnumerator OpenRoutine()
        {
            yield return new WaitForSeconds(activateDelay);
            if (burst != null) burst.Play();
            if (swirl != null) swirl.Play();
            CameraEffects.Shake(0.4f);

            for (float t = 0f; t < 1f; t += Time.deltaTime / openDuration)
            {
                SetOpenAmount(Mathf.SmoothStep(0f, 1f, t));
                yield return null;
            }
            SetOpenAmount(1f);
            IsOpen = true;
        }

        private void SetOpenAmount(float k)
        {
            if (vortex != null) vortex.localScale = Vector3.one * Mathf.Max(0.001f, k);
            if (vortexRenderer != null)
            {
                vortexRenderer.GetPropertyBlock(block);
                block.SetFloat(OpenId, k);
                vortexRenderer.SetPropertyBlock(block);
                vortexRenderer.enabled = k > 0.001f;
            }
            if (runeRenderers != null)
                foreach (Renderer r in runeRenderers)
                {
                    if (r == null) continue;
                    r.GetPropertyBlock(block);
                    block.SetColor(EmissionId, runeColor * k);
                    r.SetPropertyBlock(block);
                }
            if (portalLight != null)
            {
                portalLight.intensity = lightIntensity * k;
                portalLight.enabled = k > 0.001f;
            }
        }

        private void Update()
        {
            // Gentle breathing of the light once open
            if (IsOpen && portalLight != null)
                portalLight.intensity = lightIntensity * (0.85f + 0.15f * Mathf.Sin(Time.time * 3f));
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsOpen || travelling || string.IsNullOrEmpty(targetScene)) return;
            if (!other.TryGetComponent(out PlayerController player)) return;
            travelling = true;
            AudioManager.Joue(Sfx.Portail);
            if (burst != null) burst.Play();
            CameraEffects.Shake(0.5f);
            player.CanMove = false;
            ScreenOverlay.Instance.LoadScene(targetScene, targetTitle, targetSubtitle);
        }
    }
}
