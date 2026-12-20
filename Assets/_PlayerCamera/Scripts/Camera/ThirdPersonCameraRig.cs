using System;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>Values that describe one camera mode. CameraModeController blends between them.</summary>
    [Serializable]
    public struct CameraModeSettings
    {
        [Tooltip("Distance behind the pivot.")] public float distance;
        [Tooltip("Height of the orbit pivot above the player's feet.")] public float pivotHeight;
        [Tooltip("Sideways offset (over-the-shoulder). Positive = right shoulder.")] public float shoulderOffset;
        public float fieldOfView;
        [Tooltip("How fast the pivot follows the player (0 = instant).")] public float followSmoothTime;
        [Range(0f, 1f)] [Tooltip("1 = mouse-wheel zoom applies to this mode.")] public float zoomInfluence;

        public static CameraModeSettings Lerp(CameraModeSettings a, CameraModeSettings b, float t) => new()
        {
            distance = Mathf.Lerp(a.distance, b.distance, t),
            pivotHeight = Mathf.Lerp(a.pivotHeight, b.pivotHeight, t),
            shoulderOffset = Mathf.Lerp(a.shoulderOffset, b.shoulderOffset, t),
            fieldOfView = Mathf.Lerp(a.fieldOfView, b.fieldOfView, t),
            followSmoothTime = Mathf.Lerp(a.followSmoothTime, b.followSmoothTime, t),
            zoomInfluence = Mathf.Lerp(a.zoomInfluence, b.zoomInfluence, t),
        };
    }

    /// <summary>
    /// SKILL 21 - Follow / orbit camera with smoothing and obstruction handling.
    ///
    /// Put this on the Main Camera (NOT as a child of the player).
    /// Each LateUpdate (after the player has moved):
    ///  1. Mouse input rotates yaw/pitch around the player; pitch is clamped; rotation is smoothed.
    ///  2. The pivot (point the camera orbits) follows the player with SmoothDamp, so the camera lags slightly.
    ///  3. OBSTRUCTION: a SphereCast from the pivot toward the wanted camera position detects walls.
    ///     If something is in the way the camera snaps in front of it immediately,
    ///     then slides back out slowly once the view is clear (no popping).
    ///  4. Optional "fixed shot": blends to a fixed cinematic viewpoint that looks at the player.
    ///  5. Effects (zoom, shake, FOV kick) from CameraEffects are added on top.
    /// </summary>
    [DefaultExecutionOrder(100)] // after the player and the mode controller
    [RequireComponent(typeof(Camera))]
    public class ThirdPersonCameraRig : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private Transform target;
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private CameraEffects effects;

        [Header("Look")]
        [SerializeField] private float sensitivityX = 0.12f;
        [SerializeField] private float sensitivityY = 0.10f;
        [SerializeField] private bool invertY;
        [SerializeField] private float minPitch = -40f;
        [SerializeField] private float maxPitch = 75f;
        [Tooltip("Higher = snappier rotation. 0 = no smoothing.")]
        [SerializeField] private float rotationSharpness = 30f;

        [Header("Obstruction")]
        [SerializeField] private LayerMask collisionMask = ~0;
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private float collisionPadding = 0.1f;
        [SerializeField] private float minDistance = 0.3f;
        [Tooltip("Speed (m/s) at which the camera moves back out after an obstruction.")]
        [SerializeField] private float distanceRecoverSpeed = 5f;

        [Header("Fixed shot (cinematic)")]
        [SerializeField] private float fixedShotBlendTime = 0.8f;

        [Header("Lock-on")]
        [SerializeField] private float lockOnSharpness = 8f;

        /// <summary>Current (blended) settings, written every frame by CameraModeController.</summary>
        public CameraModeSettings Settings { get; set; } = new()
        {
            distance = 4f, pivotHeight = 1.6f, shoulderOffset = 0.4f,
            fieldOfView = 60f, followSmoothTime = 0.06f, zoomInfluence = 1f
        };

        public Transform Target => target;
        public float Yaw => yaw;
        public float Pitch => pitch;
        /// <summary>When set, the camera turns automatically to keep this point in view (lock-on).</summary>
        public Transform LookTarget { get; set; }
        public bool IsObstructed { get; private set; }

        private Camera cam;
        private float yaw, pitch, targetYaw, targetPitch;
        private Vector3 smoothedPivot, pivotVelocity;
        private float currentDistance;
        private Transform fixedShot, lastFixedShot;
        private float fixedShotWeight;
        private readonly RaycastHit[] hits = new RaycastHit[16];

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (effects == null) effects = GetComponent<CameraEffects>();
        }

        private void Start()
        {
            if (target == null) return;
            yaw = targetYaw = target.eulerAngles.y;
            pitch = targetPitch = 15f;
            smoothedPivot = PivotTargetPosition();
            currentDistance = Settings.distance;
        }

        public void SetTarget(Transform newTarget)
        {
            target = newTarget;
            Start();
        }

        private Vector3 PivotTargetPosition() => target.position + Vector3.up * Settings.pivotHeight;

        private void LateUpdate()
        {
            if (target == null) return;
            float dt = Time.deltaTime;

            UpdateRotation(dt);

            // --- Pivot follows the player with a little lag ---
            smoothedPivot = Vector3.SmoothDamp(smoothedPivot, PivotTargetPosition(), ref pivotVelocity,
                                               Settings.followSmoothTime);
            Quaternion orbitRotation = Quaternion.Euler(pitch, yaw, 0f);

            // --- Over-the-shoulder offset (also collision-checked so it never goes through a wall) ---
            Vector3 shoulderDir = orbitRotation * Vector3.right * Mathf.Sign(Settings.shoulderOffset);
            float shoulderLength = CastDistance(smoothedPivot, shoulderDir, Mathf.Abs(Settings.shoulderOffset));
            Vector3 shoulderPoint = smoothedPivot + shoulderDir * shoulderLength;

            // --- Distance with zoom + obstruction ---
            float zoom = effects != null ? Mathf.Lerp(1f, effects.ZoomMultiplier, Settings.zoomInfluence) : 1f;
            float wantedDistance = Settings.distance * zoom;
            Vector3 back = orbitRotation * Vector3.back;
            float allowedDistance = CastDistance(shoulderPoint, back, wantedDistance);
            IsObstructed = allowedDistance < wantedDistance - 0.01f;

            if (allowedDistance < currentDistance)
                currentDistance = allowedDistance; // snap in front of the wall immediately
            else
                currentDistance = Mathf.MoveTowards(currentDistance, allowedDistance, distanceRecoverSpeed * dt);

            Vector3 position = shoulderPoint + back * currentDistance;
            Quaternion rotation = orbitRotation;

            // --- Blend toward a fixed cinematic shot if one is active ---
            float blendSpeed = fixedShotBlendTime > 0f ? dt / fixedShotBlendTime : 1f;
            fixedShotWeight = Mathf.MoveTowards(fixedShotWeight, fixedShot != null ? 1f : 0f, blendSpeed);
            if (fixedShotWeight > 0f && lastFixedShot != null)
            {
                float w = Mathf.SmoothStep(0f, 1f, fixedShotWeight);
                Vector3 shotPos = lastFixedShot.position;
                Quaternion shotRot = Quaternion.LookRotation(smoothedPivot - shotPos);
                position = Vector3.Lerp(position, shotPos, w);
                rotation = Quaternion.Slerp(rotation, shotRot, w);
            }

            // --- Camera effects (shake, FOV kick) ---
            float fov = Settings.fieldOfView;
            if (effects != null)
            {
                effects.Tick(dt);
                position += rotation * effects.ShakePosition;
                rotation *= effects.ShakeRotation;
                fov += effects.FovOffset;
            }

            transform.SetPositionAndRotation(position, rotation);
            cam.fieldOfView = fov;
        }

        private void UpdateRotation(float dt)
        {
            if (LookTarget != null)
            {
                // Lock-on: aim the orbit toward the target.
                Vector3 toTarget = LookTarget.position - smoothedPivot;
                float wantedYaw = Mathf.Atan2(toTarget.x, toTarget.z) * Mathf.Rad2Deg;
                float wantedPitch = -Mathf.Atan2(toTarget.y, new Vector2(toTarget.x, toTarget.z).magnitude) * Mathf.Rad2Deg + 10f;
                float k = 1f - Mathf.Exp(-lockOnSharpness * dt);
                targetYaw = Mathf.LerpAngle(targetYaw, wantedYaw, k);
                targetPitch = Mathf.Clamp(Mathf.Lerp(targetPitch, wantedPitch, k), minPitch, maxPitch);
            }
            else if (input != null)
            {
                Vector2 look = input.Look;
                targetYaw += look.x * sensitivityX;
                targetPitch += look.y * sensitivityY * (invertY ? 1f : -1f);
                targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);
            }

            if (rotationSharpness <= 0f)
            {
                yaw = targetYaw;
                pitch = targetPitch;
            }
            else
            {
                // Frame-rate independent exponential smoothing.
                float k = 1f - Mathf.Exp(-rotationSharpness * dt);
                yaw = Mathf.LerpAngle(yaw, targetYaw, k);
                pitch = Mathf.Lerp(pitch, targetPitch, k);
            }
        }

        /// <summary>
        /// Sphere-casts from origin along dir and returns how far the camera can go
        /// before touching something (ignores the player and trigger volumes).
        /// </summary>
        private float CastDistance(Vector3 origin, Vector3 dir, float maxDistance)
        {
            if (maxDistance <= 0.001f) return 0f;

            int count = Physics.SphereCastNonAlloc(origin, collisionRadius, dir, hits, maxDistance,
                                                   collisionMask, QueryTriggerInteraction.Ignore);
            float closest = maxDistance;
            for (int i = 0; i < count; i++)
            {
                if (hits[i].collider.transform.IsChildOf(target)) continue;
                if (hits[i].distance <= 0f) continue; // started inside a collider
                closest = Mathf.Min(closest, hits[i].distance - collisionPadding);
            }
            return Mathf.Clamp(closest, Mathf.Min(minDistance, maxDistance), maxDistance);
        }

        // ------------------------------------------------------------------
        // Fixed shots (used by CameraZone triggers)
        // ------------------------------------------------------------------
        public void SetFixedShot(Transform shot)
        {
            fixedShot = shot;
            if (shot != null) lastFixedShot = shot;
        }

        public void ClearFixedShot(Transform shot)
        {
            if (fixedShot == shot) fixedShot = null;
        }

        /// <summary>Snap the orbit to a yaw (e.g. after a respawn).</summary>
        public void SetYaw(float newYaw)
        {
            yaw = targetYaw = newYaw;
        }
    }
}
