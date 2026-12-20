using System.Collections;
using FinalProject.PlayerCamera;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.World
{
    /// <summary>
    /// Finale of the sky level. When the Heart of the Spire is awakened (AwakenCrystal.Awakened):
    ///  1. a pillar of light shoots up into the sky from the Heart,
    ///  2. the ley lines between the islands flare up and the aurora in the sky grows stronger,
    ///  3. the Heart's light floods the summit,
    ///  4. the victory title appears; R reloads the first level.
    /// </summary>
    public class GameEndSequence : MonoBehaviour
    {
        [SerializeField] private AwakenCrystal heart;
        [SerializeField] private Transform beam;
        [SerializeField] private float beamHeight = 160f;
        [SerializeField] private Light heartLight;
        [SerializeField] private LineRenderer[] leyLines;
        [SerializeField] private ParticleSystem[] finaleEffects;
        [SerializeField] private string restartScene = "ForestLevel";

        private static readonly int AuroraId = Shader.PropertyToID("_AuroraStrength");
        private bool finished;

        private void OnEnable()
        {
            if (heart != null) heart.Awakened += OnHeartAwakened;
        }

        private void OnDisable()
        {
            if (heart != null) heart.Awakened -= OnHeartAwakened;
        }

        private void Start()
        {
            if (beam != null) beam.gameObject.SetActive(false);
            SetLeyLines(0.35f);
            // Work on a copy of the sky material so the asset on disk is never modified.
            if (RenderSettings.skybox != null) RenderSettings.skybox = new Material(RenderSettings.skybox);
        }

        private void OnHeartAwakened(AwakenCrystal _) => StartCoroutine(Finale());

        private IEnumerator Finale()
        {
            CameraEffects.Shake(0.8f);
            foreach (ParticleSystem ps in finaleEffects)
                if (ps != null) ps.Play();

            if (beam != null)
            {
                beam.gameObject.SetActive(true);
                Vector3 full = beam.localScale;
                for (float t = 0f; t < 1f; t += Time.deltaTime / 2.5f)
                {
                    float k = Mathf.SmoothStep(0f, 1f, t);
                    beam.localScale = new Vector3(full.x * (0.3f + 0.7f * k), beamHeight * k, full.z * (0.3f + 0.7f * k));
                    SetLeyLines(Mathf.Lerp(0.35f, 1.6f, k));
                    SetAurora(Mathf.Lerp(0.7f, 1.8f, k));
                    if (heartLight != null) heartLight.range = Mathf.Lerp(18f, 60f, k);
                    yield return null;
                }
            }

            yield return new WaitForSeconds(2.5f);
            ScreenOverlay.Instance.ShowPersistentTitle(
                "AZUR'THAL IS RESTORED",
                "The Heart of the Spire burns again over the isles.",
                "Thank you for playing   -   press R to play again", 0.55f);
            finished = true;
        }

        private void Update()
        {
            if (!finished || Keyboard.current == null || !Keyboard.current.rKey.wasPressedThisFrame) return;
            finished = false;
            ScreenOverlay.Instance.LoadScene(restartScene, "The Forest of Lumen", "Awaken the three crystals");
        }

        private void SetLeyLines(float intensity)
        {
            if (leyLines == null) return;
            Color c = new(intensity, intensity, intensity, 1f);
            foreach (LineRenderer l in leyLines)
                if (l != null) { l.startColor = c; l.endColor = c; }
        }

        private static void SetAurora(float value)
        {
            Material sky = RenderSettings.skybox;
            if (sky != null && sky.HasProperty(AuroraId)) sky.SetFloat(AuroraId, value);
        }
    }
}
