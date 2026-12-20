using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 31 - Animator state machine with gameplay-driven transitions.
    /// SKILL 32 - Blend trees, directional locomotion and layered animation.
    ///
    /// This script is the bridge between gameplay and the Animator Controller
    /// (Assets/_PlayerCamera/Animation/PlayerAnimator.controller). It does NOT choose states itself:
    /// it only writes parameters, and the transitions in the Animator react to them:
    ///   Speed (float)      -> 1D blend tree Idle(0) / Walk(1) / Run(2) / Sprint(3)
    ///   MoveX, MoveZ       -> 2D directional blend tree used while strafing (aim / first person / lock-on)
    ///   Strafe (bool)      -> Locomotion <-> Strafe
    ///   Crouch (bool)      -> Locomotion <-> Crouch blend tree
    ///   Grounded (bool), VerticalSpeed (float) -> Falling / Landing
    ///   LandImpact (float) -> fall speed at touchdown: small hops blend straight back to
    ///                         locomotion, only big falls play the heavy "Land" animation
    ///   Jump, Dash (triggers) -> Any State transitions
    ///   Interact (trigger) -> plays on the "UpperBody" LAYER (Avatar Mask = arms/spine/head)
    ///                         so the legs keep walking while the arm presses a button.
    /// Parameters are damped (SetFloat with dampTime) so blends are smooth.
    /// </summary>
    public class PlayerAnimator : MonoBehaviour
    {
        // Hashing the parameter names once is faster than passing strings every frame.
        public static readonly int SpeedId = Animator.StringToHash("Speed");
        public static readonly int MoveXId = Animator.StringToHash("MoveX");
        public static readonly int MoveZId = Animator.StringToHash("MoveZ");
        public static readonly int GroundedId = Animator.StringToHash("Grounded");
        public static readonly int VerticalSpeedId = Animator.StringToHash("VerticalSpeed");
        public static readonly int JumpId = Animator.StringToHash("Jump");
        public static readonly int DashId = Animator.StringToHash("Dash");
        public static readonly int CrouchId = Animator.StringToHash("Crouch");
        public static readonly int StrafeId = Animator.StringToHash("Strafe");
        public static readonly int InteractId = Animator.StringToHash("Interact");
        public static readonly int LandImpactId = Animator.StringToHash("LandImpact");

        [SerializeField] private Animator animator;
        [SerializeField] private PlayerController controller;
        [SerializeField] private PlayerTraversal traversal;
        [SerializeField] private PlayerInteractor interactor;

        [Header("Damping")]
        [SerializeField] private float speedDampTime = 0.15f;
        [SerializeField] private float directionDampTime = 0.1f;

        [Header("Upper body layer")]
        [SerializeField] private string upperBodyLayerName = "UpperBody";
        [SerializeField] private string interactStateName = "Interact";
        [SerializeField] private float layerBlendSpeed = 6f;

        private int upperBodyLayer = -1;
        private float upperBodyWeight;
        private float interactStartTime = float.NegativeInfinity;

        private void Awake()
        {
            if (controller == null) controller = GetComponent<PlayerController>();
            if (traversal == null) traversal = GetComponent<PlayerTraversal>();
            if (interactor == null) interactor = GetComponent<PlayerInteractor>();
            if (animator == null) animator = GetComponentInChildren<Animator>();
        }

        private void Start()
        {
            if (animator != null && animator.runtimeAnimatorController != null)
            {
                upperBodyLayer = animator.GetLayerIndex(upperBodyLayerName);
                animator.applyRootMotion = false; // movement comes from the CharacterController
            }
        }

        private void OnEnable()
        {
            if (traversal != null)
            {
                traversal.Jumped += OnJumped;
                traversal.DashStarted += OnDashStarted;
            }
            if (interactor != null) interactor.InteractionStarted += OnInteractionStarted;
            if (controller != null) controller.Landed += OnLanded;
        }

        private void OnDisable()
        {
            if (traversal != null)
            {
                traversal.Jumped -= OnJumped;
                traversal.DashStarted -= OnDashStarted;
            }
            if (interactor != null) interactor.InteractionStarted -= OnInteractionStarted;
            if (controller != null) controller.Landed -= OnLanded;
        }

        private void Update()
        {
            if (animator == null || animator.runtimeAnimatorController == null) return;
            float dt = Time.deltaTime;

            // --- Locomotion parameters ---
            Vector3 horizontal = controller.HorizontalVelocity;
            animator.SetFloat(SpeedId, NormalizedSpeed(horizontal.magnitude), speedDampTime, dt);

            // Velocity in the character's local space -> direction for the 2D strafe blend tree.
            Vector3 local = transform.InverseTransformDirection(horizontal) / Mathf.Max(0.01f, controller.StrafeSpeed);
            animator.SetFloat(MoveXId, Mathf.Clamp(local.x, -1.5f, 1.5f), directionDampTime, dt);
            animator.SetFloat(MoveZId, Mathf.Clamp(local.z, -1.5f, 1.5f), directionDampTime, dt);

            animator.SetBool(StrafeId, controller.StrafeMode);
            animator.SetBool(CrouchId, controller.IsCrouching);
            animator.SetBool(GroundedId, controller.IsGrounded);
            animator.SetFloat(VerticalSpeedId, controller.VerticalVelocity);

            UpdateUpperBodyLayer(dt);
        }

        /// <summary>Maps m/s to the blend tree scale: 0 idle, 1 walk, 2 run, 3 sprint (crouch: 1 = crouch walk).</summary>
        private float NormalizedSpeed(float speed)
        {
            if (controller.IsCrouching) return speed / controller.CrouchSpeed;
            if (speed <= controller.WalkSpeed) return speed / controller.WalkSpeed;
            if (speed <= controller.RunSpeed)
                return 1f + (speed - controller.WalkSpeed) / (controller.RunSpeed - controller.WalkSpeed);
            return 2f + (speed - controller.RunSpeed) / (controller.SprintSpeed - controller.RunSpeed);
        }

        /// <summary>
        /// Layered animation: the upper-body layer weight goes up to 1 while the Interact state plays
        /// and back down to 0 afterwards, so it never freezes the arms during normal movement.
        /// </summary>
        private void UpdateUpperBodyLayer(float dt)
        {
            if (upperBodyLayer < 0) return;

            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(upperBodyLayer);
            bool playing = state.IsName(interactStateName) || animator.IsInTransition(upperBodyLayer)
                           || Time.time - interactStartTime < 0.25f;
            float target = playing ? 1f : 0f;

            upperBodyWeight = Mathf.MoveTowards(upperBodyWeight, target, layerBlendSpeed * dt);
            animator.SetLayerWeight(upperBodyLayer, upperBodyWeight);
        }

        // --- Gameplay events -> triggers ---
        private void OnJumped(bool isAirJump) => animator?.SetTrigger(JumpId);
        private void OnDashStarted() => animator?.SetTrigger(DashId);
        private void OnLanded(float impactSpeed) => animator?.SetFloat(LandImpactId, impactSpeed);

        private void OnInteractionStarted()
        {
            if (animator == null) return;
            interactStartTime = Time.time;
            animator.SetTrigger(InteractId);
        }
    }
}
