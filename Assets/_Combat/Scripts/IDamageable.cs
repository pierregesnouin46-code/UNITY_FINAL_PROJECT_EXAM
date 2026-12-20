using UnityEngine;

namespace FinalProject.Combat
{
    public interface IDamageable
    {
        void TakeHit(HitInfo hit);
    }

    public struct HitInfo
    {
        public float Damage;
        public Vector3 Point;
        public Vector3 Direction;
        public float Force;
        public GameObject Source;
        public string Technique;
    }
}
