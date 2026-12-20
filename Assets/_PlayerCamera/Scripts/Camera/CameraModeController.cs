using System;
using FinalProject.Combat;
using UnityEngine;
using UnityEngine.Rendering;

namespace FinalProject.PlayerCamera
{
    public enum CameraMode { ThirdPerson, Aim, FirstPerson }

    /// <summary>
    /// SKILL 22 - Camera modes and transitions.
    ///
    /// Three gameplay modes, each described by a CameraModeSettings preset:
    ///  - ThirdPerson : free orbit behind the player (default).
    ///  - Aim         : hold right click, camera moves over the right shoulder, closer, lower FOV (zoom),
    ///                  the character turns to face where the camera looks (strafe).
    ///  - FirstPerson : press V, the camera goes to the eyes and the character body is hidden
    ///                  (it still casts its shadow).
    /// Plus a CINEMATIC fixed-shot mode, triggered by CameraZone volumes in the level.
    ///
    /// TRANSITIONS: when the mode changes, we remember the current settings and interpolate
    /// toward the new preset over "transitionDuration" using an ease-in-out AnimationCurve,
    /// so distance, height, shoulder offset and FOV all glide smoothly instead of popping.
    /// </summary>
    [DefaultExecutionOrder(90)] // just before the camera rig
    public class CameraModeController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private ThirdPersonCameraRig rig;
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private PlayerController player;
        [SerializeField] private CameraLockOn lockOn;
        [Tooltip("Renderers hidden in first person (defaults to all renderers under the player).")]
        [SerializeField] private Renderer[] hideInFirstPerson;

        [Header("Mode presets")]
        [SerializeField] private CameraModeSettings thirdPerson = new()
        { distance = 4f, pivotHeight = 1.6f, shoulderOffset = 0.35f, fieldOfView = 60f, followSmoothTime = 0.06f, zoomInfluence = 1f };
        [SerializeField] private CameraModeSettings aim = new()
        { distance = 1.6f, pivotHeight = 1.55f, shoulderOffset = 0.6f, fieldOfView = 45f, followSmoothTime = 0.02f, zoomInfluence = 0f };
        [SerializeField] private CameraModeSettings gunAim = new()
        { distance = 2.6f, pivotHeight = 1.75f, shoulderOffset = 0.9f, fieldOfView = 52f, followSmoothTime = 0.02f, zoomInfluence = 0f };
        [SerializeField] private CameraModeSettings firstPerson = new()
        { distance = 0f, pivotHeight = 1.62f, shoulderOffset = 0f, fieldOfView = 70f, followSmoothTime = 0f, zoomInfluence = 0f };

        [Header("Transitions")]
        [SerializeField] private float transitionDuration = 0.35f;
        [SerializeField] private AnimationCurve transitionCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        [Tooltip("How much the camera pivot goes down when the player crouches.")]
        [SerializeField] private float crouchPivotDrop = 0.55f;
        [SerializeField] private float crouchSmoothTime = 0.12f;

        [Header("Crosshair")]
        [SerializeField] private bool showCrosshair = true;

        public CameraMode Mode { get; private set; } = CameraMode.ThirdPerson;
        public event Action<CameraMode> ModeChanged;

        private bool firstPersonToggled;
        private CameraModeSettings blendFrom, current;
        private float blendT = 1f;
        private float crouchOffset, crouchVelocity;
        private bool bodyHidden;
        private PlayerGun gun;

        private void Awake()
        {
            if (rig == null) rig = GetComponent<ThirdPersonCameraRig>();
            if (lockOn == null) lockOn = GetComponent<CameraLockOn>();
            current = blendFrom = thirdPerson;
        }

        private void Start()
        {
            if (player != null) gun = player.GetComponent<PlayerGun>();
            if ((hideInFirstPerson == null || hideInFirstPerson.Length == 0) && player != null)
                hideInFirstPerson = player.GetComponentsInChildren<Renderer>();
        }

        private void LateUpdate()
        {
            // 1. Which mode does the player want?
            if (input.SwitchCameraPressed) firstPersonToggled = !firstPersonToggled;
            CameraMode wanted = firstPersonToggled ? CameraMode.FirstPerson
                              : input.AimHeld || (gun != null && gun.Equipped) ? CameraMode.Aim
                              : CameraMode.ThirdPerson;
            if (wanted != Mode) SetMode(wanted);

            // 2. Blend from the previous settings to the new preset.
            blendT = transitionDuration > 0f ? Mathf.Clamp01(blendT + Time.deltaTime / transitionDuration) : 1f;
            current = CameraModeSettings.Lerp(blendFrom, Preset(Mode), transitionCurve.Evaluate(blendT));

            // 3. Lower the pivot when crouching (smoothed separately so it works in every mode).
            float wantedDrop = player != null && player.IsCrouching ? crouchPivotDrop : 0f;
            crouchOffset = Mathf.SmoothDamp(crouchOffset, wantedDrop, ref crouchVelocity, crouchSmoothTime);
            CameraModeSettings final = current;
            final.pivotHeight -= crouchOffset;
            rig.Settings = final;

            // 4. Gameplay consequences of the mode.
            bool lockedOn = lockOn != null && lockOn.IsLocked;
            if (player != null) player.StrafeMode = Mode != CameraMode.ThirdPerson || lockedOn || (gun != null && gun.Equipped);

            bool hide = Mode == CameraMode.FirstPerson && blendT > 0.6f;
            if (hide != bodyHidden) SetBodyHidden(hide);
        }

        public void SetMode(CameraMode mode)
        {
            blendFrom = current; // start the blend from where the camera is right now
            blendT = 0f;
            Mode = mode;
            ModeChanged?.Invoke(mode);
        }

        /// <summary>Forces first person on/off (e.g. from a settings menu).</summary>
        public void SetFirstPerson(bool value) => firstPersonToggled = value;

        private CameraModeSettings Preset(CameraMode mode) => mode switch
        {
            CameraMode.Aim => gun != null && gun.Equipped ? gunAim : aim,
            CameraMode.FirstPerson => firstPerson,
            _ => thirdPerson
        };

        private void SetBodyHidden(bool hidden)
        {
            bodyHidden = hidden;
            if (hideInFirstPerson == null) return;
            foreach (Renderer r in hideInFirstPerson)
            {
                if (r == null) continue;
                r.shadowCastingMode = hidden ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            }
        }

        private void OnGUI()
        {
            if (!showCrosshair || Mode == CameraMode.ThirdPerson || !input.GameplayEnabled) return;
            const float size = 4f;
            Rect r = new Rect(Screen.width / 2f - size / 2f, Screen.height / 2f - size / 2f, size, size);
            GUI.DrawTexture(r, Texture2D.whiteTexture);
        }
    }
}
