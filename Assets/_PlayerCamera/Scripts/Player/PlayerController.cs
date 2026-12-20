using System;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    public enum MovementMode { Walk, Run, Sprint, Crouch }

    /// <summary>
    /// SKILL 11 - Player movement with acceleration, rotation and multiple movement modes.
    /// (also covers the idea of skill 13: camera-relative character controller)
    ///
    /// - Movement is CAMERA-RELATIVE: "forward" means "where the camera looks", flattened on the ground.
    /// - Speed is not set instantly: the velocity ACCELERATES / DECELERATES toward the target speed
    ///   (Vector3.MoveTowards), with less control in the air.
    /// - 4 movement modes: Walk (hold Alt), Run (default), Sprint (hold Shift), Crouch (toggle C).
    ///   Crouch shrinks the CharacterController and refuses to stand up under a low ceiling.
    /// - Rotation: the character smoothly turns toward its movement direction (SmoothDampAngle).
    ///   In "strafe mode" (aiming / first person / lock-on) it faces the camera direction instead.
    /// - Gravity is applied manually because CharacterController has no physics.
    ///
    /// Jump and dash live in PlayerTraversal; they talk to this script through its public methods.
    /// </summary>
    [RequireComponent(typeof(CharacterController))]
    public class PlayerController : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private PlayerInputReader input;
        [Tooltip("Camera used to make the movement camera-relative. Defaults to Camera.main.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Speeds (m/s)")]
        [SerializeField] private float walkSpeed = 1.8f;
        [SerializeField] private float runSpeed = 4.5f;
        [SerializeField] private float sprintSpeed = 7f;
        [SerializeField] private float crouchSpeed = 1.5f;
        [Tooltip("Max speed while strafing (aiming). Strafing animations are walking animations.")]
        [SerializeField] private float strafeSpeed = 2.2f;

        [Header("Acceleration (m/s²)")]
        [SerializeField] private float groundAcceleration = 25f;
        [SerializeField] private float groundDeceleration = 30f;
        [Tooltip("Lower value = less control in the air.")]
        [SerializeField] private float airAcceleration = 6f;

        [Header("Rotation")]
        [SerializeField] private float rotationSmoothTime = 0.08f;

        [Header("Gravity")]
        [SerializeField] private float gravity = -25f;
        [SerializeField] private float groundedStickForce = -2f;
        [SerializeField] private float maxFallSpeed = -40f;

        [Header("Crouch")]
        [SerializeField] private float standingHeight = 1.8f;
        [SerializeField] private float crouchHeight = 1.1f;
        [SerializeField] private float heightChangeSpeed = 8f;

        // ---------- Public state (read by the animator, camera, traversal...) ----------
        public MovementMode Mode { get; private set; } = MovementMode.Run;
        public bool IsGrounded { get; private set; }
        public bool IsCrouching => Mode == MovementMode.Crouch;
        /// <summary>When true the character faces the camera direction and side-steps (aim, first person, lock-on).</summary>
        public bool StrafeMode { get; set; }
        /// <summary>When false the player cannot move (e.g. during an interaction or a cutscene).</summary>
        public bool CanMove { get => movementAllowed && Time.time >= frozenUntil; set => movementAllowed = value; }
        public bool IsFrozen => Time.time < frozenUntil;

        public Vector3 HorizontalVelocity { get; private set; }
        public float VerticalVelocity { get; private set; }
        public Vector3 Velocity => HorizontalVelocity + Vector3.up * VerticalVelocity;
        /// <summary>Camera-relative wished direction from the input (length 0..1).</summary>
        public Vector3 DesiredDirection { get; private set; }
        public float Gravity => gravity;

        public float WalkSpeed => walkSpeed;
        public float RunSpeed => runSpeed;
        public float SprintSpeed => sprintSpeed;
        public float CrouchSpeed => crouchSpeed;
        public float StrafeSpeed => strafeSpeed;

        /// <summary>Raised when the player touches the ground. Parameter = falling speed at impact (positive).</summary>
        public event Action<float> Landed;
        public event Action<MovementMode> ModeChanged;

        private CharacterController controller;
        private float rotationVelocity;
        private Vector3? velocityOverride; // set by the dash
        private float lastAirVerticalVelocity;
        private Transform groundTransform;
        private Vector3 groundLastPosition;
        private bool movementAllowed = true;
        private float frozenUntil;

        private void Awake()
        {
            controller = GetComponent<CharacterController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
        }

        private void Start()
        {
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
            SetControllerHeight(standingHeight);
        }

        private void Update()
        {
            float dt = Time.deltaTime;

            ComputeDesiredDirection();
            UpdateMovementMode();
            UpdateHorizontalVelocity(dt);
            UpdateRotation(dt);
            UpdateGravity(dt);
            UpdateCrouchHeight(dt);

            // Final motion. The dash replaces the normal velocity.
            Vector3 motion = velocityOverride ?? (HorizontalVelocity + Vector3.up * VerticalVelocity);

            // Moving ground (platform, lift...): follow how much it moved since last frame.
            Vector3 groundDelta = groundTransform != null ? groundTransform.position - groundLastPosition : Vector3.zero;
            controller.Move(motion * dt + groundDelta);

            UpdateGroundedState();
            TrackGround();
        }

        /// <summary>
        /// Remembers what the player is standing on. If that object moves (moving platform),
        /// its displacement is added to the player's motion next frame, so the player rides it.
        /// Static ground (terrain) never moves, so the delta is simply zero.
        /// </summary>
        private void TrackGround()
        {
            groundTransform = null;
            if (!IsGrounded) return;

            float radius = controller.radius * 0.9f;
            Vector3 origin = transform.position + Vector3.up * (controller.radius + 0.05f);
            if (Physics.SphereCast(origin, radius, Vector3.down, out RaycastHit hit, 0.4f, ~0, QueryTriggerInteraction.Ignore)
                && !hit.collider.transform.IsChildOf(transform))
            {
                groundTransform = hit.collider.transform;
                groundLastPosition = groundTransform.position;
            }
        }

        // ------------------------------------------------------------------
        private void ComputeDesiredDirection()
        {
            Vector2 moveInput = CanMove ? input.Move : Vector2.zero;

            // Camera axes projected on the ground plane.
            Vector3 forward = cameraTransform != null ? cameraTransform.forward : Vector3.forward;
            Vector3 right = cameraTransform != null ? cameraTransform.right : Vector3.right;
            forward.y = 0f;
            right.y = 0f;
            forward.Normalize();
            right.Normalize();

            Vector3 dir = forward * moveInput.y + right * moveInput.x;
            DesiredDirection = Vector3.ClampMagnitude(dir, 1f);
        }

        private void UpdateMovementMode()
        {
            MovementMode previous = Mode;

            if (CanMove && input.CrouchPressed && IsGrounded)
            {
                if (Mode == MovementMode.Crouch)
                {
                    if (CanStandUp()) Mode = MovementMode.Run;
                }
                else Mode = MovementMode.Crouch;
            }

            if (Mode != MovementMode.Crouch)
            {
                bool movingForward = DesiredDirection.sqrMagnitude > 0.01f;
                if (input.SprintHeld && movingForward && !StrafeMode) Mode = MovementMode.Sprint;
                else if (input.WalkHeld) Mode = MovementMode.Walk;
                else Mode = MovementMode.Run;
            }
            else if (CanMove && input.SprintHeld && CanStandUp())
            {
                Mode = MovementMode.Sprint; // sprinting cancels crouch
            }

            if (Mode != previous) ModeChanged?.Invoke(Mode);
        }

        private float TargetSpeed()
        {
            float speed = Mode switch
            {
                MovementMode.Walk => walkSpeed,
                MovementMode.Sprint => sprintSpeed,
                MovementMode.Crouch => crouchSpeed,
                _ => runSpeed
            };
            if (StrafeMode && Mode != MovementMode.Crouch) speed = Mathf.Min(speed, strafeSpeed);
            return speed;
        }

        private void UpdateHorizontalVelocity(float dt)
        {
            Vector3 target = DesiredDirection * TargetSpeed();

            float rate;
            if (!IsGrounded) rate = airAcceleration;
            else rate = target.sqrMagnitude > 0.01f ? groundAcceleration : groundDeceleration;

            // Move the current velocity toward the target by at most rate*dt (= acceleration).
            HorizontalVelocity = Vector3.MoveTowards(HorizontalVelocity, target, rate * dt);
        }

        private void UpdateRotation(float dt)
        {
            float targetYaw;
            if (StrafeMode && cameraTransform != null)
            {
                targetYaw = cameraTransform.eulerAngles.y; // face where the camera looks
            }
            else
            {
                if (DesiredDirection.sqrMagnitude < 0.01f) return; // keep current facing when idle
                targetYaw = Mathf.Atan2(DesiredDirection.x, DesiredDirection.z) * Mathf.Rad2Deg;
            }

            float yaw = Mathf.SmoothDampAngle(transform.eulerAngles.y, targetYaw, ref rotationVelocity, rotationSmoothTime);
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        }

        private void UpdateGravity(float dt)
        {
            if (velocityOverride.HasValue)
            {
                VerticalVelocity = 0f; // no gravity during a dash
                return;
            }

            if (IsGrounded && VerticalVelocity < 0f)
            {
                // Small constant downward force keeps the controller glued to slopes/stairs.
                VerticalVelocity = groundedStickForce;
            }
            else
            {
                VerticalVelocity = Mathf.Max(VerticalVelocity + gravity * dt, maxFallSpeed);
            }
        }

        private void UpdateGroundedState()
        {
            bool wasGrounded = IsGrounded;
            IsGrounded = controller.isGrounded;

            if (!IsGrounded) lastAirVerticalVelocity = VerticalVelocity;

            if (IsGrounded && !wasGrounded)
                Landed?.Invoke(-lastAirVerticalVelocity);
        }

        // ------------------------------------------------------------------
        // Crouch
        // ------------------------------------------------------------------
        private void UpdateCrouchHeight(float dt)
        {
            float target = IsCrouching ? crouchHeight : standingHeight;
            float height = Mathf.MoveTowards(controller.height, target, heightChangeSpeed * dt);
            SetControllerHeight(height);
        }

        private void SetControllerHeight(float height)
        {
            controller.height = height;
            controller.center = new Vector3(0f, height * 0.5f, 0f); // feet stay at the pivot
        }

        /// <summary>Checks there is no ceiling above the crouched player.</summary>
        public bool CanStandUp()
        {
            float radius = controller.radius * 0.9f;
            Vector3 start = transform.position + Vector3.up * (crouchHeight - radius);
            float distance = standingHeight - crouchHeight;
            return !Physics.SphereCast(start, radius, Vector3.up, out _, distance,
                                       ~0, QueryTriggerInteraction.Ignore);
        }

        // ------------------------------------------------------------------
        // API used by PlayerTraversal (jump / dash)
        // ------------------------------------------------------------------
        public void FreezeMovement(float seconds)
        {
            frozenUntil = Mathf.Max(frozenUntil, Time.time + Mathf.Max(0f, seconds));
            HorizontalVelocity = Vector3.zero;
            DesiredDirection = Vector3.zero;
            velocityOverride = null;
        }

        public void SetVerticalVelocity(float value)
        {
            if (IsFrozen) return;
            VerticalVelocity = value;
            IsGrounded = false; // leave the ground this frame
        }

        public void SetVelocityOverride(Vector3 velocity)
        {
            if (!IsFrozen) velocityOverride = velocity;
        }

        public void ClearVelocityOverride(bool keepMomentum)
        {
            if (keepMomentum && velocityOverride.HasValue)
            {
                Vector3 v = velocityOverride.Value;
                HorizontalVelocity = Vector3.ClampMagnitude(new Vector3(v.x, 0f, v.z), sprintSpeed);
            }
            velocityOverride = null;
        }

        public void ForceStand()
        {
            if (IsCrouching && CanStandUp()) Mode = MovementMode.Run;
        }

        /// <summary>Instantly moves the player (checkpoints, respawn...). CharacterController must be disabled to teleport.</summary>
        public void Teleport(Vector3 position, Quaternion rotation)
        {
            controller.enabled = false;
            groundTransform = null;
            transform.SetPositionAndRotation(position, rotation);
            controller.enabled = true;
            HorizontalVelocity = Vector3.zero;
            VerticalVelocity = 0f;
            frozenUntil = 0f;
        }
    }
}
