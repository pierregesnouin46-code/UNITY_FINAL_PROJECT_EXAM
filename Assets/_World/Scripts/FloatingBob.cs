using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// Makes an object float: slow vertical bobbing, optional spin and optional orbit around a point.
    /// Used for the distant floating islands, the debris rocks, the rune stones around the Heart...
    /// Each object gets its own phase so they never move in sync.
    /// </summary>
    public class FloatingBob : MonoBehaviour
    {
        [SerializeField] private float bobAmplitude = 0.5f;
        [SerializeField] private float bobSpeed = 0.5f;
        [SerializeField] private Vector3 spinDegreesPerSecond = Vector3.zero;
        [SerializeField] private Vector3 orbitCenter;
        [SerializeField] private float orbitDegreesPerSecond;
        [SerializeField] private float phase = -1f;

        private Vector3 start;
        private float angle;

        private void Start()
        {
            start = transform.position;
            if (phase < 0f) phase = Random.value * Mathf.PI * 2f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            Vector3 basePos = start;
            if (orbitDegreesPerSecond != 0f)
            {
                angle += orbitDegreesPerSecond * dt;
                Vector3 offset = start - orbitCenter;
                basePos = orbitCenter + Quaternion.Euler(0f, angle, 0f) * offset;
            }
            transform.position = basePos + Vector3.up * (Mathf.Sin(Time.time * bobSpeed + phase) * bobAmplitude);
            if (spinDegreesPerSecond != Vector3.zero) transform.Rotate(spinDegreesPerSecond * dt, Space.Self);
        }
    }
}
