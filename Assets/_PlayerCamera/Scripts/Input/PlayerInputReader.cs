using UnityEngine;
using UnityEngine.InputSystem;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 15 - Input System integration with configurable controls.
    ///
    /// Single entry point between the Input System and the gameplay scripts.
    /// Every other script (movement, camera, interaction...) asks THIS component
    /// "is jump pressed?" instead of reading the keyboard directly.
    /// Benefits:
    ///  - controls can be rebound at runtime (see RebindMenu) without touching gameplay code;
    ///  - gameplay input can be switched off in one call (pause menu, cutscene, rebind menu);
    ///  - custom bindings are saved in PlayerPrefs and restored at start.
    /// </summary>
    [DefaultExecutionOrder(-100)] // read input before any gameplay script runs
    public class PlayerInputReader : MonoBehaviour
    {
        public const string BindingsSaveKey = "PlayerControls.BindingOverrides";

        [Tooltip("The PlayerControls.inputactions asset.")]
        [SerializeField] private InputActionAsset actionsAsset;

        [Tooltip("Lock and hide the mouse cursor when the game starts.")]
        [SerializeField] private bool lockCursorOnStart = true;

        private InputActionMap playerMap;
        private InputAction move, look, zoom, jump, dash, sprint, walk, crouch,
                            interact, aim, switchCamera, lockOn, openControls,
                            technique1, technique2, ultimate, switchWeapon;

        /// <summary>The asset (used by the rebind menu).</summary>
        public InputActionAsset Actions => actionsAsset;

        /// <summary>False while a menu has taken control of the input.</summary>
        public bool GameplayEnabled { get; private set; } = true;

        // ---------- Values read by the other scripts ----------
        public Vector2 Move => GameplayEnabled ? move.ReadValue<Vector2>() : Vector2.zero;
        public Vector2 Look => GameplayEnabled ? look.ReadValue<Vector2>() : Vector2.zero;
        public float Zoom => GameplayEnabled ? zoom.ReadValue<float>() : 0f;

        public bool JumpPressed => jump.WasPressedThisFrame();
        public bool JumpHeld => jump.IsPressed();
        public bool JumpReleased => jump.WasReleasedThisFrame();
        public bool DashPressed => dash.WasPressedThisFrame();
        public bool SprintHeld => sprint.IsPressed();
        public bool WalkHeld => walk.IsPressed();
        public bool CrouchPressed => crouch.WasPressedThisFrame();
        public bool InteractPressed => interact.WasPressedThisFrame();
        public bool AimHeld => aim.IsPressed();
        public bool SwitchCameraPressed => switchCamera.WasPressedThisFrame();
        public bool LockOnPressed => lockOn.WasPressedThisFrame();
        public bool OpenControlsPressed => openControls.WasPressedThisFrame();
        public bool Technique1Pressed => technique1 != null && technique1.WasPressedThisFrame();
        public bool Technique2Pressed => technique2 != null && technique2.WasPressedThisFrame();
        public bool UltimatePressed => ultimate != null && ultimate.WasPressedThisFrame();
        public bool SwitchWeaponPressed => switchWeapon != null && switchWeapon.WasPressedThisFrame();

        /// <summary>Debug text: is the menu action enabled and which key is it bound to.</summary>
        public string DescribeOpenControls() =>
            $"enabled={openControls.enabled}, phase={openControls.phase}, binding={openControls.bindings[0].effectivePath}, controls={openControls.controls.Count}";

        private void Awake()
        {
            if (actionsAsset == null)
            {
                Debug.LogError("[PlayerInputReader] No InputActionAsset assigned.", this);
                enabled = false;
                return;
            }

            // Restore the bindings the player customised last time.
            LoadBindingOverrides();


            playerMap = actionsAsset.FindActionMap("Player", throwIfNotFound: true);
            move = playerMap.FindAction("Move", true);
            look = playerMap.FindAction("Look", true);
            zoom = playerMap.FindAction("Zoom", true);
            jump = playerMap.FindAction("Jump", true);
            dash = playerMap.FindAction("Dash", true);
            sprint = playerMap.FindAction("Sprint", true);
            walk = playerMap.FindAction("Walk", true);
            crouch = playerMap.FindAction("Crouch", true);
            interact = playerMap.FindAction("Interact", true);
            aim = playerMap.FindAction("Aim", true);
            switchCamera = playerMap.FindAction("SwitchCamera", true);
            lockOn = playerMap.FindAction("LockOn", true);
            openControls = playerMap.FindAction("OpenControls", true);
            technique1 = playerMap.FindAction("Technique1", false);
            technique2 = playerMap.FindAction("Technique2", false);
            ultimate = playerMap.FindAction("Ultimate", false);
            switchWeapon = playerMap.FindAction("SwitchWeapon", false);
        }

        private void OnEnable()
        {
            if (playerMap == null) return;
            playerMap.Enable();
            if (lockCursorOnStart) SetCursorLocked(true);
        }

        private void OnDisable()
        {
            playerMap?.Disable();
        }

        /// <summary>
        /// Turns gameplay input on/off. Call this from a pause menu, a cutscene, etc.
        /// The "OpenControls" action stays active so the rebind menu can always be closed.
        /// </summary>
        public void SetGameplayEnabled(bool value)
        {
            GameplayEnabled = value;
            foreach (InputAction action in playerMap.actions)
            {
                if (action == openControls) continue;
                if (value) action.Enable(); else action.Disable();
            }
            SetCursorLocked(value);
        }

        public static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        // ---------- Saving / loading custom bindings ----------
        public void SaveBindingOverrides()
        {
            PlayerPrefs.SetString(BindingsSaveKey, actionsAsset.SaveBindingOverridesAsJson());
            PlayerPrefs.Save();
        }

        public void LoadBindingOverrides()
        {
            string json = PlayerPrefs.GetString(BindingsSaveKey, string.Empty);
            if (!string.IsNullOrEmpty(json))
                actionsAsset.LoadBindingOverridesFromJson(json);

            // The key that opens the controls menu must always stay F1, otherwise the player
            // could lock himself out of the menu (an old saved rebind is ignored).
            InputAction menu = actionsAsset.FindAction("Player/OpenControls");
            menu?.RemoveAllBindingOverrides();
        }

        public void ResetAllBindings()
        {
            actionsAsset.RemoveAllBindingOverrides();
            PlayerPrefs.DeleteKey(BindingsSaveKey);
        }
    }
}
