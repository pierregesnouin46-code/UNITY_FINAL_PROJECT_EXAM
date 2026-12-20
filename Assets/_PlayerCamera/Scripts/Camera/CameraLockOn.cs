using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 23 - Camera-based mechanic: lock-on.
    ///
    /// Press Tab: picks the LockOnTarget closest to the centre of the screen, in range and visible
    /// (Linecast for line of sight). While locked the camera rotates automatically toward the target
    /// and the player strafes around it. Press Tab again, go out of range or lose the target to unlock.
    /// Teammates only need to add the LockOnTarget component to their enemies.
    /// </summary>
    public class CameraLockOn : MonoBehaviour
    {
        [SerializeField] private ThirdPersonCameraRig rig;
        [SerializeField] private PlayerInputReader input;
        [SerializeField] private float maxDistance = 15f;
        [Tooltip("Max angle from the screen centre to accept a target.")]
        [SerializeField] private float maxAngle = 40f;
        [SerializeField] private LayerMask lineOfSightMask = ~0;

        public LockOnTarget Current { get; private set; }
        public bool IsLocked => Current != null;

        private Camera cam;

        private void Awake()
        {
            cam = GetComponent<Camera>();
            if (rig == null) rig = GetComponent<ThirdPersonCameraRig>();
        }

        private void Update()
        {
            if (input.LockOnPressed)
            {
                if (IsLocked) Unlock();
                else TryLock();
            }

            // Automatic unlock conditions
            if (IsLocked)
            {
                bool gone = Current == null || !Current.isActiveAndEnabled;
                bool tooFar = !gone && Vector3.Distance(rig.Target.position, Current.transform.position) > maxDistance * 1.2f;
                if (gone || tooFar) Unlock();
            }
        }

        private void TryLock()
        {
            LockOnTarget best = null;
            float bestAngle = maxAngle;
            Vector3 playerPos = rig.Target.position + Vector3.up * 1.2f;

            foreach (LockOnTarget t in LockOnTarget.All)
            {
                Vector3 point = t.LockPoint.position;
                if (Vector3.Distance(playerPos, point) > maxDistance) continue;

                float angle = Vector3.Angle(cam.transform.forward, point - cam.transform.position);
                if (angle > bestAngle) continue;

                if (!HasLineOfSight(playerPos, point, t.transform)) continue;

                bestAngle = angle;
                best = t;
            }

            if (best != null)
            {
                Current = best;
                rig.LookTarget = best.LockPoint;
            }
        }

        private bool HasLineOfSight(Vector3 from, Vector3 to, Transform targetRoot)
        {
            if (!Physics.Linecast(from, to, out RaycastHit hit, lineOfSightMask, QueryTriggerInteraction.Ignore))
                return true;
            return hit.collider.transform.IsChildOf(targetRoot) || hit.collider.transform.IsChildOf(rig.Target);
        }

        public void Unlock()
        {
            Current = null;
            rig.LookTarget = null;
        }

        private void OnGUI()
        {
            if (!IsLocked || cam == null) return;
            Vector3 screen = cam.WorldToScreenPoint(Current.LockPoint.position);
            if (screen.z < 0f) return;
            // Small marker on the locked target (GUI y axis is flipped).
            GUI.color = new Color(1f, 0.3f, 0.2f);
            GUI.Label(new Rect(screen.x - 10, Screen.height - screen.y - 12, 30, 30), "◆");
            GUI.color = Color.white;
        }
    }
}
