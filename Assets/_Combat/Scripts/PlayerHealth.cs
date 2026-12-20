using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.Combat
{
    [RequireComponent(typeof(PlayerController))]
    public sealed class PlayerHealth : MonoBehaviour, IDamageable
    {
        [Min(1f)] [SerializeField] private float maxHealth = 100f;
        [Min(0f)] [SerializeField] private float hitInvulnerability = 0.6f;
        [Min(0f)] [SerializeField] private float healDelay = 5f;
        [Min(0f)] [SerializeField] private float healPerSecond = 5f;

        public float Health { get; private set; }
        public float MaxHealth => maxHealth;
        public float LastHitTime { get; private set; } = float.NegativeInfinity;

        private PlayerController controller;
        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private float nextHitTime;

        private void Awake()
        {
            controller = GetComponent<PlayerController>();
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            Health = maxHealth;
        }

        private void Update()
        {
            if (Health < maxHealth && Time.time - LastHitTime >= healDelay)
                Health = Mathf.Min(maxHealth, Health + healPerSecond * Time.deltaTime);
        }

        public void TakeHit(HitInfo hit)
        {
            if (hit.Damage <= 0f || Time.time < nextHitTime) return;
            nextHitTime = Time.time + hitInvulnerability;
            Health = Mathf.Max(0f, Health - hit.Damage);
            LastHitTime = Time.time;
            CameraEffects.Shake(Mathf.Clamp(hit.Damage / maxHealth, 0.15f, 0.6f));
            AudioManager.Joue(Sfx.DegatsRecus);
            if (Health > 0f) return;

            controller.Teleport(spawnPosition, spawnRotation);
            Health = maxHealth;
            nextHitTime = Time.time + 1.5f;
        }
    }
}