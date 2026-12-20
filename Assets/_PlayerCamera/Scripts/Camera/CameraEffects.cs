using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 23 - Camera-based mechanics: zoom and shake (+ FOV kick).
    ///
    /// ZOOM: the mouse wheel changes a zoom multiplier (0.5x .. 1.6x of the mode distance),
    ///       smoothed with SmoothDamp. Aiming (right click) is the other zoom: it lowers the FOV
    ///       through the "Aim" camera mode (see CameraModeController).
    ///
    /// SHAKE: "trauma" model. Events add trauma (0..1); shake strength = trauma²,
    ///        so small hits are subtle and big hits are strong. Trauma decays over time.
    ///        The offset uses Perlin noise (smooth and random) instead of Random.value (jittery).
    ///        Triggered automatically by hard landings and dashes.
    ///        Any script can call CameraEffects.Shake(0.5f) (e.g. when the player takes damage).
    ///
    /// FOV KICK: short field-of-view increase on dash to sell the speed.
    ///
    /// This component only computes values; ThirdPersonCameraRig applies them in LateUpdate.
    /// </summary>
    public class CameraEffects : MonoBehaviour
    {
        public static CameraEffects Instance { get; private set; }

        [SerializeField] private PlayerInputReader input;
        [SerializeField] private PlayerController player;
        [SerializeField] private PlayerTraversal traversal;

        [Header("Zoom (mouse wheel)")]
        [SerializeField] private float minZoom = 0.5f;
        [SerializeField] private float maxZoom = 1.6f;
        [SerializeField] private float zoomStep = 0.1f;
        [SerializeField] private float zoomSmoothTime = 0.12f;

        [Header("Shake")]
        [SerializeField] private float maxShakeAngle = 3f;
        [SerializeField] private float maxShakeOffset = 0.12f;
        [SerializeField] private float shakeFrequency = 20f;
        [Tooltip("Trauma lost per second.")]
        [SerializeField] private float traumaDecay = 1.6f;

        [Header("Automatic triggers")]
        [Tooltip("Falling speed (m/s) under which landing does not shake.")]
        [SerializeField] private float minLandingSpeed = 9f;
        [SerializeField] private float landingSpeedForMaxShake = 25f;
        [SerializeField] private float dashTrauma = 0.25f;
        [SerializeField] private float dashFovKick = 8f;
        [SerializeField] private float fovKickRecoverSpeed = 30f;

        public float ZoomMultiplier { get; private set; } = 1f;
        public float FovOffset { get; private set; }
        public Vector3 ShakePosition { get; private set; }
        public Quaternion ShakeRotation { get; private set; } = Quaternion.identity;
        public float Trauma { get; private set; }

        private float targetZoom = 1f, zoomVelocity;
        private float seed;

        private void Awake()
        {
            Instance = this;
            seed = Random.value * 100f;
        }

        private void OnEnable()
        {
            if (player != null) player.Landed += OnLanded;
            if (traversal != null) traversal.DashStarted += OnDash;
        }

        private void OnDisable()
        {
            if (player != null) player.Landed -= OnLanded;
            if (traversal != null) traversal.DashStarted -= OnDash;
            if (Instance == this) Instance = null;
        }

        /// <summary>Global helper: CameraEffects.Shake(0.4f) from any script.</summary>
        public static void Shake(float trauma)
        {
            if (Instance != null) Instance.AddTrauma(trauma);
        }

        public void AddTrauma(float amount) => Trauma = Mathf.Clamp01(Trauma + amount);

        public void KickFov(float degrees) => FovOffset = Mathf.Max(FovOffset, degrees);

        private void OnLanded(float impactSpeed)
        {
            if (impactSpeed < minLandingSpeed) return;
            float t = Mathf.InverseLerp(minLandingSpeed, landingSpeedForMaxShake, impactSpeed);
            AddTrauma(Mathf.Lerp(0.2f, 0.8f, t));
        }

        private void OnDash()
        {
            AddTrauma(dashTrauma);
            KickFov(dashFovKick);
        }

        /// <summary>Called once per frame by the camera rig.</summary>
        public void Tick(float dt)
        {
            // --- Zoom ---
            float scroll = input != null ? input.Zoom : 0f;
            if (Mathf.Abs(scroll) > 0.01f)
                targetZoom = Mathf.Clamp(targetZoom - Mathf.Sign(scroll) * zoomStep, minZoom, maxZoom);
            ZoomMultiplier = Mathf.SmoothDamp(ZoomMultiplier, targetZoom, ref zoomVelocity, zoomSmoothTime);

            // --- FOV kick recovers back to 0 ---
            FovOffset = Mathf.MoveTowards(FovOffset, 0f, fovKickRecoverSpeed * dt);

            // --- Shake ---
            Trauma = Mathf.Max(0f, Trauma - traumaDecay * dt);
            float shake = Trauma * Trauma;
            if (shake <= 0f)
            {
                ShakePosition = Vector3.zero;
                ShakeRotation = Quaternion.identity;
                return;
            }

            float time = Time.time * shakeFrequency;
            float Noise(float offset) => Mathf.PerlinNoise(seed + offset, time) * 2f - 1f; // -1..1

            ShakeRotation = Quaternion.Euler(
                maxShakeAngle * shake * Noise(0f),
                maxShakeAngle * shake * Noise(10f),
                maxShakeAngle * shake * Noise(20f));
            ShakePosition = new Vector3(Noise(30f), Noise(40f), 0f) * (maxShakeOffset * shake);
        }
    }
}
