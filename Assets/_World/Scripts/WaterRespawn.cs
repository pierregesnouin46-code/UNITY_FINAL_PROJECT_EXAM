using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// Trigger volume under the river surface: a golem is made of stone and sinks,
    /// so falling in the water sends the player back to the nearest respawn point (river bank),
    /// with a splash particle effect. The checkpoint system of part 4 can replace the points.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class WaterRespawn : MonoBehaviour
    {
        [SerializeField] private Transform[] respawnPoints;
        [SerializeField] private ParticleSystem splash;

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent(out PlayerController player)) return;

            if (splash != null)
            {
                splash.transform.position = new Vector3(other.transform.position.x, transform.position.y + GetComponent<Collider>().bounds.extents.y, other.transform.position.z);
                splash.Play();
            }

            Transform point = Nearest(other.transform.position);
            if (point != null) player.Teleport(point.position, point.rotation);
            CameraEffects.Shake(0.3f);
        }

        private Transform Nearest(Vector3 from)
        {
            Transform best = null;
            float bestDist = float.MaxValue;
            foreach (Transform p in respawnPoints)
            {
                if (p == null) continue;
                float d = (p.position - from).sqrMagnitude;
                if (d < bestDist) { bestDist = d; best = p; }
            }
            return best;
        }
    }
}
