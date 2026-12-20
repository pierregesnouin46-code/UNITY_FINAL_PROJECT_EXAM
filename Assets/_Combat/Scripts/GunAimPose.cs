using UnityEngine;

namespace FinalProject.Combat
{
    public sealed class GunAimPose : MonoBehaviour
    {
        private PlayerGun gun;
        private Animator animator;

        public void Setup(PlayerGun owner, Animator playerAnimator)
        {
            gun = owner;
            animator = playerAnimator;
        }

        private void OnAnimatorIK(int layerIndex)
        {
            if (animator == null || !animator.isHuman) return;
            bool aiming = gun != null && gun.Equipped;
            animator.SetIKPositionWeight(AvatarIKGoal.RightHand, aiming ? 1f : 0f);
            animator.SetIKPositionWeight(AvatarIKGoal.LeftHand, aiming ? 1f : 0f);
            if (!aiming) return;

            Camera camera = Camera.main;
            Vector3 forward = camera != null ? camera.transform.forward : gun.transform.forward;
            Vector3 right = gun.transform.right;
            Transform chest = animator.GetBoneTransform(HumanBodyBones.Chest);
            Vector3 centre = chest != null ? chest.position : gun.transform.position + Vector3.up * 1.4f;

            animator.SetIKPosition(AvatarIKGoal.RightHand,
                centre + forward * 0.48f + right * 0.22f - Vector3.up * 0.08f);
            animator.SetIKPosition(AvatarIKGoal.LeftHand,
                centre + forward * 0.42f - right * 0.02f - Vector3.up * 0.10f);
        }
    }
}
