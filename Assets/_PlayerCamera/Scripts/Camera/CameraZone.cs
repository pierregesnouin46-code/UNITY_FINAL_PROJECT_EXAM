using UnityEngine;

namespace FinalProject.PlayerCamera
{
    /// <summary>
    /// SKILL 22 - Cinematic camera mode trigger.
    ///
    /// A trigger volume: when the player walks in, the camera blends to a fixed viewpoint
    /// ("shot" transform) that keeps looking at the player, like a security camera or a
    /// dramatic angle. When the player leaves, it blends back to the orbit camera.
    /// Needs a Collider with "Is Trigger" checked.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class CameraZone : MonoBehaviour
    {
        [Tooltip("Where the camera goes. Only its position is used; it always looks at the player.")]
        [SerializeField] private Transform shot;

        private ThirdPersonCameraRig rig;

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent(out PlayerController _)) return;
            rig = FindAnyObjectByType<ThirdPersonCameraRig>();
            if (rig != null) rig.SetFixedShot(shot);
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other.TryGetComponent(out PlayerController _)) return;
            if (rig != null) rig.ClearFixedShot(shot);
        }

        private void OnDrawGizmos()
        {
            if (shot == null) return;
            Gizmos.color = new Color(1f, 0.6f, 0f);
            Gizmos.DrawWireSphere(shot.position, 0.3f);
            Gizmos.DrawLine(shot.position, transform.position);
        }
    }
}
