using UnityEngine;

namespace FinalProject.Combat
{
    public sealed class EnemyFootsteps : MonoBehaviour
    {
        // There is no enemy footstep sound assigned yet. The method prevents Unity
        // from reporting a missing AnimationEvent receiver on every step.
        public void Footstep(AnimationEvent animationEvent) { }
    }
}
