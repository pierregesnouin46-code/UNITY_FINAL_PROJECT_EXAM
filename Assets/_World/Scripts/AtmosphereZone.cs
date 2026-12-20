using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.World
{
    /// <summary>
    /// SKILL 36 / 9 - Lighting changes by area.
    /// A trigger volume (the dark forest) that makes the atmosphere heavier while the player is
    /// inside: thicker and greener fog, darker ambient light, dimmer sun.
    /// DayNightCycle reads the blended values every frame, so the change is smooth and combines
    /// with the time of day.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class AtmosphereZone : MonoBehaviour
    {
        public static AtmosphereZone Active { get; private set; }

        [SerializeField] private Color fogColor = new(0.12f, 0.2f, 0.17f);
        [SerializeField] private float fogDensity = 0.035f;
        [Range(0f, 1f)] [SerializeField] private float ambientMultiplier = 0.45f;
        [Range(0f, 1f)] [SerializeField] private float sunMultiplier = 0.35f;
        [SerializeField] private float blendSpeed = 0.6f;

        /// <summary>0 = outside, 1 = fully inside (smoothed).</summary>
        public static float Weight { get; private set; }

        public Color FogColor => fogColor;
        public float FogDensity => fogDensity;
        public float AmbientMultiplier => ambientMultiplier;
        public float SunMultiplier => sunMultiplier;

        private static bool playerInside;
        private static float speed = 0.6f;

        // Static state must be cleared when entering Play mode without domain reload.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            Active = null;
            Weight = 0f;
            playerInside = false;
        }

        private void Reset() => GetComponent<Collider>().isTrigger = true;

        private void OnTriggerEnter(Collider other)
        {
            if (!other.TryGetComponent(out PlayerController _)) return;
            Active = this;
            playerInside = true;
            speed = blendSpeed;
        }

        private void OnTriggerExit(Collider other)
        {
            if (!other.TryGetComponent(out PlayerController _)) return;
            playerInside = false;
        }

        /// <summary>Called by DayNightCycle each frame.</summary>
        public static void Tick(float dt)
        {
            Weight = Mathf.MoveTowards(Weight, playerInside ? 1f : 0f, speed * dt);
        }
    }
}
