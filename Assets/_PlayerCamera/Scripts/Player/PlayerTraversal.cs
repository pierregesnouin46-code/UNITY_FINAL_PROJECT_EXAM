using System;
using System.Collections;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 12 - Advanced traversal: jump variants + dash.
    ///
    /// Jump variants:
    ///  - Variable height: releasing Jump early cuts the upward speed (short hop vs full jump).
    ///  - Double jump: one extra jump in the air (configurable).
    ///  - Coyote time: you can still jump a few ms after walking off a ledge.
    ///  - Jump buffer: pressing Jump slightly before landing still triggers the jump.
    ///  The jump speed is computed from the wanted HEIGHT with v = sqrt(2 * h * |g|).
    ///
    /// Dash:
    ///  - Short burst in the input direction (or forward), on the ground or once in the air,
    ///    with a cooldown. During the dash gravity is ignored (velocity override in PlayerController).
    /// </summary>
    [DefaultExecutionOrder(-50)] // runs before PlayerController so the new velocity is used this frame
    [RequireComponent(typeof(PlayerController))]
    public class PlayerTraversal : MonoBehaviour
    {
        [SerializeField] private PlayerInputReader input;

        [Header("Jump")]
        [SerializeField] private float jumpHeight = 1.3f;
        [SerializeField] private float airJumpHeight = 1.0f;
        [Tooltip("Number of extra jumps in the air (1 = double jump).")]
        [SerializeField] private int extraAirJumps = 1;
        [Tooltip("Upward speed multiplier applied when Jump is released early.")]
        [Range(0.1f, 1f)] [SerializeField] private float jumpCutMultiplier = 0.45f;
        [SerializeField] private float coyoteTime = 0.12f;
        [SerializeField] private float jumpBufferTime = 0.15f;

        [Header("Dash")]
        [SerializeField] private float dashSpeed = 16f;
        [SerializeField] private float dashDuration = 0.2f;
        [SerializeField] private float dashCooldown = 0.7f;
        [SerializeField] private int maxAirDashes = 1;

        public bool IsDashing { get; private set; }
        public int AirJumpsUsed { get; private set; }
        /// <summary>0..1, how ready the dash is (useful for a HUD cooldown icon).</summary>
        public float DashCooldown01 => dashCooldown <= 0f ? 1f : Mathf.Clamp01(1f - (nextDashTime - Time.time) / dashCooldown);

        /// <summary>Raised on each jump. Parameter = true for an air (double) jump.</summary>
        public event Action<bool> Jumped;
        public event Action DashStarted;
        public event Action DashEnded;

        private PlayerController controller;
        private float lastGroundedTime = float.NegativeInfinity;
        private float lastJumpPressedTime = float.NegativeInfinity;
        private float nextDashTime;
        private int airDashesUsed;
        private bool isJumpRising; // true between a jump and the apex, used for the jump cut

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            if (input == null) input = GetComponent<PlayerInputReader>();
        }

        private void Update()
        {
            if (controller.IsGrounded && controller.VerticalVelocity <= 0f)
            {
                lastGroundedTime = Time.time;
                AirJumpsUsed = 0;
                airDashesUsed = 0;
                isJumpRising = false;
            }

            if (!controller.CanMove) lastJumpPressedTime = float.NegativeInfinity;
            else if (input.JumpPressed) lastJumpPressedTime = Time.time;

            HandleJump();
            HandleJumpCut();
            HandleDash();
        }

        // ------------------------------------------------------------------
        private void HandleJump()
        {
            if (IsDashing || !controller.CanMove) return;

            bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
            bool coyoteOk = Time.time - lastGroundedTime <= coyoteTime;

            if (jumpBuffered && coyoteOk)
            {
                DoJump(jumpHeight, isAirJump: false);
                lastGroundedTime = float.NegativeInfinity; // consume coyote time
            }
            else if (input.JumpPressed && !coyoteOk && AirJumpsUsed < extraAirJumps)
            {
                // Air jump only on a fresh press (not from the buffer).
                AirJumpsUsed++;
                DoJump(airJumpHeight, isAirJump: true);
            }
        }

        private void DoJump(float height, bool isAirJump)
        {
            controller.ForceStand();
            // Physics: speed needed to reach "height" under gravity g -> v = sqrt(2 h |g|)
            float jumpVelocity = Mathf.Sqrt(2f * height * Mathf.Abs(controller.Gravity));
            controller.SetVerticalVelocity(jumpVelocity);
            lastJumpPressedTime = float.NegativeInfinity; // consume the buffer
            isJumpRising = true;
            Jumped?.Invoke(isAirJump);
            AudioManager.Joue(isAirJump ? Sfx.DoubleSaut : Sfx.Saut);
        }

        private void HandleJumpCut()
        {
            if (!isJumpRising) return;

            if (controller.VerticalVelocity <= 0f)
            {
                isJumpRising = false; // apex reached
                return;
            }

            if (input.JumpReleased)
            {
                controller.SetVerticalVelocity(controller.VerticalVelocity * jumpCutMultiplier);
                isJumpRising = false;
            }
        }

        // ------------------------------------------------------------------
        private void HandleDash()
        {
            if (!input.DashPressed || IsDashing || !controller.CanMove) return;
            if (Time.time < nextDashTime) return;
            if (!controller.IsGrounded && airDashesUsed >= maxAirDashes) return;

            Vector3 direction = controller.DesiredDirection.sqrMagnitude > 0.01f
                ? controller.DesiredDirection.normalized
                : transform.forward;

            if (!controller.IsGrounded) airDashesUsed++;
            StartCoroutine(DashRoutine(direction));
        }

        private IEnumerator DashRoutine(Vector3 direction)
        {
            IsDashing = true;
            isJumpRising = false;
            nextDashTime = Time.time + dashCooldown;
            controller.ForceStand();
            transform.rotation = Quaternion.LookRotation(direction); // face the dash direction
            DashStarted?.Invoke();
            AudioManager.Joue(Sfx.Dash);

            float endTime = Time.time + dashDuration;
            while (Time.time < endTime)
            {
                controller.SetVelocityOverride(direction * dashSpeed);
                yield return null;
            }

            controller.ClearVelocityOverride(keepMomentum: true);
            IsDashing = false;
            DashEnded?.Invoke();
        }
    }
}
