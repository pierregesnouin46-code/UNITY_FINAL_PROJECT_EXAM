using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 5 - Interactive environment: moving platform that carries the player.
    ///
    /// The platform goes back and forth between its start position and start + travel,
    /// with an ease-in/out and a pause at each end.
    /// CharacterController has no physics, so a moving collider does not drag it along:
    /// PlayerController remembers the object it stands on and adds that object's displacement
    /// to its own movement (see PlayerController.TrackGround). This script runs before the
    /// player scripts so the displacement of the current frame is already applied.
    /// </summary>
    [DefaultExecutionOrder(-80)]
    public class MovingPlatform : MonoBehaviour
    {
        [SerializeField] private Vector3 travel = new(0f, 0f, 8f);
        [SerializeField] private float travelTime = 3f;
        [SerializeField] private float pauseTime = 1f;
        [Tooltip("Phase offset (0..1) so several platforms are not in sync.")]
        [Range(0f, 1f)] [SerializeField] private float phase;

        private Vector3 start;
        private float cycleTime;

        private void Awake()
        {
            start = transform.position;
            cycleTime = phase * (travelTime + pauseTime) * 2f;

            // Kinematic rigidbody = moving collider handled correctly by the physics engine.
            if (!TryGetComponent(out Rigidbody rb)) rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.interpolation = RigidbodyInterpolation.None;
        }

        private void Update()
        {
            cycleTime += Time.deltaTime;
            float leg = travelTime + pauseTime;
            float t = cycleTime % (leg * 2f);
            float k;
            if (t < travelTime) k = t / travelTime;                       // going
            else if (t < leg) k = 1f;                                      // pause at the end
            else if (t < leg + travelTime) k = 1f - (t - leg) / travelTime; // coming back
            else k = 0f;                                                   // pause at the start

            transform.position = start + travel * Mathf.SmoothStep(0f, 1f, k);
        }

        private void OnDrawGizmosSelected()
        {
            Vector3 from = Application.isPlaying ? start : transform.position;
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(from, from + travel);
            Gizmos.DrawWireSphere(from + travel, 0.5f);
        }
    }
}
