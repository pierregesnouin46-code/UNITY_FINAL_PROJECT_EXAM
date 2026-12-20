using System;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 9 - Dynamic environment system: day/night cycle with fog.
    /// SKILL 36 - Dynamic lighting changes.
    ///
    /// timeOfDay goes from 0 to 1 (0 = midnight, 0.25 = sunrise, 0.5 = noon, 0.75 = sunset).
    /// Every frame:
    ///  - the sun (directional light) rotates around the X axis: angle = timeOfDay * 360 - 90
    ///  - its colour and intensity come from a Gradient / AnimationCurve (orange at sunrise, white at noon)
    ///  - a moon light takes over at night
    ///  - ambient light, fog colour and skybox exposure follow the time of day
    ///  - inside an AtmosphereZone (dark forest) fog gets thicker and light dimmer (blended)
    ///  - night-only effects (fireflies) start at dusk and stop at dawn
    /// </summary>
    public class DayNightCycle : MonoBehaviour
    {
        public static DayNightCycle Instance { get; private set; }

        [Header("Time")]
        [SerializeField] private float dayLengthSeconds = 600f;
        [Range(0f, 1f)] [SerializeField] private float timeOfDay = 0.32f;
        [SerializeField] private bool running = true;
        [SerializeField] private float timeScale = 1f;
        [Tooltip("Hold this key to fast-forward time (demo).")]
        [SerializeField] private Key fastForwardKey = Key.T;
        [SerializeField] private float fastForwardScale = 30f;

        [Header("Lights")]
        [SerializeField] private Light sun;
        [SerializeField] private Light moon;
        [SerializeField] private float sunYaw = -35f;
        [SerializeField] private Gradient sunColor = DefaultSunColor();
        [SerializeField] private AnimationCurve sunIntensity = DefaultSunIntensity();
        [SerializeField] private float moonIntensity = 0.35f;

        [Header("Ambient & fog")]
        [SerializeField] private Gradient ambientColor = DefaultAmbient();
        [SerializeField] private Gradient fogColor = DefaultFog();
        [SerializeField] private float fogDensity = 0.006f;
        [SerializeField] private Material skybox;

        [Header("Night effects")]
        [SerializeField] private ParticleSystem[] nightEffects;
        [Tooltip("Shown by day only (e.g. the god rays of the forest).")]
        [SerializeField] private GameObject[] dayOnlyObjects;

        public float TimeOfDay => timeOfDay;
        public bool IsNight => timeOfDay < 0.22f || timeOfDay > 0.78f;
        public event Action<bool> NightChanged;

        private bool wasNight;
        private static readonly int ExposureId = Shader.PropertyToID("_Exposure");

        private void Awake()
        {
            Instance = this;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            wasNight = !IsNight; // force the first update of the night effects

            // Work on a copy of the skybox material so the asset on disk is never modified.
            if (skybox != null)
            {
                skybox = new Material(skybox);
                RenderSettings.skybox = skybox;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            float scale = timeScale;
            if (Keyboard.current != null && Keyboard.current[fastForwardKey].isPressed) scale *= fastForwardScale;

            if (running && dayLengthSeconds > 0f)
                timeOfDay = Mathf.Repeat(timeOfDay + dt * scale / dayLengthSeconds, 1f);

            Apply(dt);
        }

        public void SetTime(float t)
        {
            timeOfDay = Mathf.Repeat(t, 1f);
            Apply(0f);
        }

        public void SetTimeScale(float scale) => timeScale = scale;

        private void Apply(float dt)
        {
            AtmosphereZone.Tick(dt);
            float zoneWeight = AtmosphereZone.Active != null ? AtmosphereZone.Weight : 0f;
            AtmosphereZone zone = AtmosphereZone.Active;

            // Daylight factor 0 (night) .. 1 (day)
            float daylight = Mathf.Clamp01(sunIntensity.Evaluate(timeOfDay) / 1.3f);

            if (sun != null)
            {
                sun.transform.rotation = Quaternion.Euler(timeOfDay * 360f - 90f, sunYaw, 0f);
                sun.color = sunColor.Evaluate(timeOfDay);
                float zoneSun = zone != null ? Mathf.Lerp(1f, zone.SunMultiplier, zoneWeight) : 1f;
                sun.intensity = sunIntensity.Evaluate(timeOfDay) * zoneSun;
                sun.shadows = sun.intensity > 0.05f ? LightShadows.Soft : LightShadows.None;
            }

            if (moon != null)
            {
                moon.transform.rotation = Quaternion.Euler(timeOfDay * 360f + 90f, sunYaw + 180f, 0f);
                moon.intensity = moonIntensity * (1f - daylight);
                moon.enabled = moon.intensity > 0.01f;
            }

            float zoneAmbient = zone != null ? Mathf.Lerp(1f, zone.AmbientMultiplier, zoneWeight) : 1f;
            RenderSettings.ambientLight = ambientColor.Evaluate(timeOfDay) * zoneAmbient;

            Color baseFog = fogColor.Evaluate(timeOfDay);
            RenderSettings.fogColor = zone != null ? Color.Lerp(baseFog, zone.FogColor * Mathf.Lerp(0.3f, 1f, daylight), zoneWeight) : baseFog;
            RenderSettings.fogDensity = zone != null ? Mathf.Lerp(fogDensity, zone.FogDensity, zoneWeight) : fogDensity;

            if (skybox != null && skybox.HasProperty(ExposureId))
                skybox.SetFloat(ExposureId, Mathf.Lerp(0.12f, 1.1f, daylight));

            bool night = IsNight;
            if (night != wasNight)
            {
                wasNight = night;
                if (nightEffects != null)
                    foreach (ParticleSystem ps in nightEffects)
                        if (ps != null) { if (night) ps.Play(); else ps.Stop(); }
                if (dayOnlyObjects != null)
                    foreach (GameObject go in dayOnlyObjects)
                        if (go != null) go.SetActive(!night);
                NightChanged?.Invoke(night);
            }
        }

        // ---------------- Default curves (editable in the Inspector) ----------------
        private static Gradient DefaultSunColor() => MakeGradient(
            (0.20f, new Color(1f, 0.45f, 0.25f)), (0.30f, new Color(1f, 0.8f, 0.6f)),
            (0.50f, new Color(1f, 0.97f, 0.9f)), (0.70f, new Color(1f, 0.75f, 0.5f)), (0.80f, new Color(1f, 0.4f, 0.25f)));

        private static Gradient DefaultAmbient() => MakeGradient(
            (0.00f, new Color(0.08f, 0.09f, 0.18f)), (0.25f, new Color(0.45f, 0.38f, 0.42f)),
            (0.50f, new Color(0.62f, 0.66f, 0.7f)), (0.75f, new Color(0.5f, 0.36f, 0.34f)), (1.00f, new Color(0.08f, 0.09f, 0.18f)));

        private static Gradient DefaultFog() => MakeGradient(
            (0.00f, new Color(0.05f, 0.07f, 0.14f)), (0.25f, new Color(0.85f, 0.6f, 0.55f)),
            (0.50f, new Color(0.7f, 0.82f, 0.9f)), (0.75f, new Color(0.9f, 0.55f, 0.45f)), (1.00f, new Color(0.05f, 0.07f, 0.14f)));

        private static AnimationCurve DefaultSunIntensity() => new(
            new Keyframe(0f, 0f), new Keyframe(0.22f, 0f), new Keyframe(0.3f, 0.8f),
            new Keyframe(0.5f, 1.3f), new Keyframe(0.7f, 0.8f), new Keyframe(0.78f, 0f), new Keyframe(1f, 0f));

        private static Gradient MakeGradient(params (float t, Color c)[] keys)
        {
            var g = new Gradient();
            var colorKeys = new GradientColorKey[keys.Length];
            for (int i = 0; i < keys.Length; i++) colorKeys[i] = new GradientColorKey(keys[i].c, keys[i].t);
            g.SetKeys(colorKeys, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
            return g;
        }
    }
}
