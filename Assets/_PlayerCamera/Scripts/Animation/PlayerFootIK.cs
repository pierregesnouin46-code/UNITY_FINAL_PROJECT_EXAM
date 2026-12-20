using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// Procedural layer on top of the Mixamo animations (Humanoid IK, OnAnimatorIK).
    /// Lives on the "Model" object, next to the Animator. The base layer needs "IK Pass" enabled.
    ///
    /// 1. FOOT IK + PELVIS GROUNDING
    ///    For each foot, a raycast finds the ground under the animated foot. The foot is moved so it
    ///    rests on the real ground (slopes, steps) and is rotated to the ground normal.
    ///    The pelvis is lowered/raised by the smallest foot correction, so the lower foot can reach
    ///    the ground and the body NEVER goes below the terrain (fixes the landing sinking).
    /// 2. LANDING ABSORPTION
    ///    On landing, a spring pushes the pelvis down then back up. The feet stay planted (IK),
    ///    so the knees bend: the bigger the fall, the deeper the bend.
    /// 3. LEAN
    ///    The body leans into turns (like a runner) and slightly forward when accelerating.
    /// 4. HEAD LOOK
    ///    The head and chest turn toward where the camera is looking.
    /// </summary>
    [RequireComponent(typeof(Animator))]
    public class PlayerFootIK : MonoBehaviour
    {
        [SerializeField] private PlayerController controller;
        [SerializeField] private Transform cameraTransform;

        [Header("Feet")]
        [SerializeField] private LayerMask groundMask = ~0;
        [Tooltip("Height of the ankle above the sole, in metres (after the model scale).")]
        [SerializeField] private float ankleHeight = 0.12f;
        [SerializeField] private float rayAbove = 0.9f;
        [SerializeField] private float rayBelow = 0.9f;
        [SerializeField] private float maxPelvisDrop = 0.55f;
        [SerializeField] private float maxPelvisRaise = 1.4f;
        [SerializeField] private float pelvisSmooth = 14f;
        [SerializeField, Range(0f, 1f)] private float footRotationWeight = 0.7f;

        [Header("Landing absorption")]
        [SerializeField] private float landDipPerImpact = 0.022f;
        [SerializeField] private float maxLandDip = 0.45f;
        [SerializeField] private float springStiffness = 140f;
        [SerializeField] private float springDamping = 16f;

        [Header("Lean")]
        [SerializeField] private float turnLeanPerDegPerSec = 0.035f;
        [SerializeField] private float maxTurnLean = 12f;
        [SerializeField] private float accelLeanPerMs2 = 1.2f;
        [SerializeField] private float maxAccelLean = 7f;
        [SerializeField] private float leanSmooth = 6f;

        [Header("Head look")]
        [SerializeField, Range(0f, 1f)] private float lookWeight = 0.65f;

        /// <summary>Turns foot IK, lean and head look off (e.g. during a sword technique).</summary>
        public bool Suppressed { get; set; }

        private Animator animator;
        private float ikWeight, suppress;
        private float pelvisOffset;
        private float dip, dipVelocity;
        private float lean, pitch;
        private float lastYaw, lastSpeed;
        private readonly RaycastHit[] hits = new RaycastHit[8];

        private void Awake()
        {
            animator = GetComponent<Animator>();
            if (controller == null) controller = GetComponentInParent<PlayerController>();
            if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        }

        private void OnEnable()
        {
            if (controller != null) controller.Landed += OnLanded;
        }

        private void OnDisable()
        {
            if (controller != null) controller.Landed -= OnLanded;
        }

        private void Start()
        {
            lastYaw = transform.eulerAngles.y;
        }

        private void OnLanded(float impactSpeed)
        {
            // Bigger fall = deeper knee bend (spring velocity pointing down).
            float depth = Mathf.Min(impactSpeed * landDipPerImpact, maxLandDip);
            dipVelocity -= depth * springStiffness * 0.18f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || controller == null) return;

            // Landing spring (critically damped-ish): dip'' = -k dip - c dip'
            float accel = -springStiffness * dip - springDamping * dipVelocity;
            dipVelocity += accel * dt;
            dip += dipVelocity * dt;
            dip = Mathf.Clamp(dip, -maxLandDip, 0.1f);

            // Lean from turn rate and acceleration (only on the ground)
            float yaw = transform.eulerAngles.y;
            float yawRate = Mathf.DeltaAngle(lastYaw, yaw) / dt;
            lastYaw = yaw;
            float speed = controller.HorizontalVelocity.magnitude;
            float speedAccel = (speed - lastSpeed) / dt;
            lastSpeed = speed;

            suppress = Mathf.MoveTowards(suppress, Suppressed ? 1f : 0f, dt * 8f);
            bool grounded = controller.IsGrounded && !Suppressed;
            float speedFactor = Mathf.Clamp01(speed / Mathf.Max(0.1f, controller.RunSpeed));
            float leanTarget = grounded ? Mathf.Clamp(-yawRate * turnLeanPerDegPerSec * speedFactor, -maxTurnLean, maxTurnLean) : 0f;
            float pitchTarget = grounded ? Mathf.Clamp(speedAccel * accelLeanPerMs2 / 10f, -maxAccelLean, maxAccelLean) : 0f;
            lean = Mathf.Lerp(lean, leanTarget, 1f - Mathf.Exp(-leanSmooth * dt));
            pitch = Mathf.Lerp(pitch, pitchTarget, 1f - Mathf.Exp(-leanSmooth * dt));

            // Feet IK only on the ground; fades in/out smoothly
            ikWeight = Mathf.MoveTowards(ikWeight, grounded ? 1f : 0f, dt * (grounded ? 8f : 12f));
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (layerIndex != 0 || animator == null) return;
            float dt = Time.deltaTime;
            float rootY = transform.position.y;

            // ---------- Feet ----------
            float leftDelta = 0f, rightDelta = 0f;
            Vector3 leftNormal = Vector3.up, rightNormal = Vector3.up;
            bool leftHit = ikWeight > 0.01f && FootTarget(AvatarIKGoal.LeftFoot, rootY, out leftDelta, out leftNormal);
            bool rightHit = ikWeight > 0.01f && FootTarget(AvatarIKGoal.RightFoot, rootY, out rightDelta, out rightNormal);

            // Pelvis follows the foot that needs to go lowest (or raises the body if both feet are under the ground)
            float pelvisTarget = 0f;
            if (leftHit || rightHit)
            {
                float l = leftHit ? leftDelta : rightDelta;
                float r = rightHit ? rightDelta : leftDelta;
                pelvisTarget = Mathf.Clamp(Mathf.Min(l, r), -maxPelvisDrop, maxPelvisRaise) * ikWeight;
            }
            pelvisOffset = Mathf.Lerp(pelvisOffset, pelvisTarget, 1f - Mathf.Exp(-pelvisSmooth * dt));

            Vector3 up = Vector3.up;
            Vector3 body = animator.bodyPosition;
            body += up * (pelvisOffset + dip);
            animator.bodyPosition = body;

            // Lean: rotate the hips around the character's forward axis (turns) and right axis (acceleration)
            Quaternion leanRot = Quaternion.AngleAxis(lean, transform.forward) * Quaternion.AngleAxis(pitch, transform.right);
            animator.bodyRotation = leanRot * animator.bodyRotation;

            ApplyFoot(AvatarIKGoal.LeftFoot, leftHit, leftDelta, leftNormal);
            ApplyFoot(AvatarIKGoal.RightFoot, rightHit, rightDelta, rightNormal);

            // ---------- Head look ----------
            if (cameraTransform != null && lookWeight > 0f)
            {
                Vector3 lookPoint = cameraTransform.position + cameraTransform.forward * 12f;
                Vector3 toLook = (lookPoint - transform.position).normalized;
                float facing = Vector3.Dot(transform.forward, toLook); // only look in front of the body
                float w = lookWeight * Mathf.Clamp01((facing - 0.1f) / 0.5f) * (1f - suppress);
                animator.SetLookAtWeight(w, 0.15f, 0.7f, 1f, 0.6f);
                animator.SetLookAtPosition(lookPoint);
            }
        }

        /// <summary>
        /// Finds the ground under one animated foot. delta = how much the foot must move vertically
        /// so it rests on the ground (positive = foot was under the ground).
        /// </summary>
        private bool FootTarget(AvatarIKGoal goal, float rootY, out float delta, out Vector3 normal)
        {
            delta = 0f;
            normal = Vector3.up;
            Vector3 foot = animator.GetIKPosition(goal);

            // Height of the animated ankle above the character's root (0 = sole on the floor plane).
            float animatedLift = Mathf.Max(0f, foot.y - rootY - ankleHeight);

            Vector3 origin = new(foot.x, rootY + rayAbove, foot.z);
            int count = Physics.RaycastNonAlloc(origin, Vector3.down, hits, rayAbove + rayBelow, groundMask, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            RaycastHit ground = default;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(controller.transform)) continue; // ignore the player itself
                if (hits[i].distance < best) { best = hits[i].distance; ground = hits[i]; }
            }
            if (best == float.MaxValue) return false;

            float desiredAnkleY = ground.point.y + ankleHeight + animatedLift;
            delta = desiredAnkleY - foot.y;
            normal = ground.normal;
            return true;
        }

        private void ApplyFoot(AvatarIKGoal goal, bool hasGround, float delta, Vector3 normal)
        {
            if (!hasGround || ikWeight <= 0.01f)
            {
                animator.SetIKPositionWeight(goal, 0f);
                animator.SetIKRotationWeight(goal, 0f);
                return;
            }

            // The body already moved by pelvisOffset + dip; the foot goes to the ground target.
            Vector3 foot = animator.GetIKPosition(goal);
            foot.y += delta;
            animator.SetIKPosition(goal, foot);
            animator.SetIKPositionWeight(goal, ikWeight);

            Quaternion slope = Quaternion.FromToRotation(Vector3.up, normal);
            animator.SetIKRotation(goal, slope * animator.GetIKRotation(goal));
            animator.SetIKRotationWeight(goal, ikWeight * footRotationWeight);
        }
    }
}
