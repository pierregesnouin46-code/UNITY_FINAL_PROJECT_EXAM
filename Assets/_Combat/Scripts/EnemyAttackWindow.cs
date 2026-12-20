using FinalProject.PlayerCamera;
using UnityEngine;

namespace FinalProject.Combat
{
    /// <summary>Tracks a player's movement during an attack and aligns impact with its animation.</summary>
    internal sealed class EnemyAttackWindow
    {
        public const float ImpactFraction = 0.5f;
        private const float EvadeDistance = 0.25f;

        private PlayerController target;
        private PlayerTraversal traversal;
        private Vector3 lastPosition;
        private float distanceMoved;

        public void Begin(PlayerController player)
        {
            target = player;
            traversal = player != null ? player.GetComponent<PlayerTraversal>() : null;
            lastPosition = player != null ? player.transform.position : Vector3.zero;
            distanceMoved = 0f;
        }

        public void Observe()
        {
            if (target == null) return;
            Vector3 position = target.transform.position;
            Vector3 step = position - lastPosition;
            distanceMoved += step.magnitude;
            lastPosition = position;
            if (traversal != null && traversal.IsDashing) distanceMoved = EvadeDistance;
        }

        public bool PlayerStayedStill => target != null && distanceMoved < EvadeDistance;

        public void Freeze(float seconds)
        {
            if (target != null) target.FreezeMovement(Mathf.Max(0.05f, seconds));
        }

        public static bool Reached(Animator animator, string stateName, float fraction)
        {
            if (animator == null) return true;
            if (animator.IsInTransition(0)) return false;
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            return state.IsName("Base Layer." + stateName) && state.normalizedTime >= fraction;
        }

        public static bool ImpactReady(Animator animator, string stateName, float elapsed, float duration)
        {
            return elapsed >= duration * ImpactFraction && Reached(animator, stateName, ImpactFraction);
        }

        public static bool Finished(Animator animator, string stateName, float elapsed, float duration)
        {
            return elapsed >= duration && Reached(animator, stateName, 1f);
        }

        public static float RemainingTime(Animator animator, string stateName, float elapsed, float duration)
        {
            float remaining = Mathf.Max(0f, duration - elapsed);
            if (animator != null && !animator.IsInTransition(0))
            {
                AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
                if (state.IsName("Base Layer." + stateName))
                    remaining = Mathf.Max(remaining, state.length * Mathf.Max(0f, 1f - state.normalizedTime));
            }
            return remaining;
        }
    }
}
