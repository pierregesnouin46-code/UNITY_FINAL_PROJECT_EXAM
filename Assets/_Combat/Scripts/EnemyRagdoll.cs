using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.Combat
{
    public static class EnemyRagdoll
    {
        public static void Activate(Animator animator, CharacterController controller, HitInfo hit)
        {
            if (animator == null) return;
            animator.enabled = false;

            Rigidbody[] existing = animator.GetComponentsInChildren<Rigidbody>(true);
            List<Rigidbody> bodies = new List<Rigidbody>();
            if (existing.Length > 0)
            {
                foreach (Collider collider in animator.GetComponentsInChildren<Collider>(true))
                    collider.enabled = true;
                foreach (Rigidbody part in existing)
                {
                    part.isKinematic = false;
                    part.detectCollisions = true;
                    bodies.Add(part);
                }
            }
            else
            {
                BuildFromBones(animator, controller, bodies);
            }

            if (bodies.Count == 0)
            {
                // A model without skin bones can still fall as one physical piece.
                Rigidbody part = animator.gameObject.AddComponent<Rigidbody>();
                CapsuleCollider collider = animator.gameObject.AddComponent<CapsuleCollider>();
                collider.radius = controller.radius;
                collider.height = controller.height;
                collider.center = controller.center;
                bodies.Add(part);
            }

            Vector3 impactPoint = hit.Point;
            Vector3 centre = controller.transform.TransformPoint(controller.center);
            if ((impactPoint - centre).sqrMagnitude > controller.height * controller.height * 4f)
                impactPoint = centre;
            Rigidbody nearest = bodies[0];
            float bestDistance = float.MaxValue;
            foreach (Rigidbody part in bodies)
            {
                float distance = (part.worldCenterOfMass - impactPoint).sqrMagnitude;
                if (distance >= bestDistance) continue;
                nearest = part;
                bestDistance = distance;
            }

            Vector3 direction = hit.Direction;
            if (direction.sqrMagnitude < 0.0001f && hit.Source != null)
                direction = controller.transform.position - hit.Source.transform.position;
            if (direction.sqrMagnitude < 0.0001f) direction = controller.transform.forward;
            direction = (direction.normalized + Vector3.up * 0.25f).normalized;
            nearest.AddForceAtPosition(direction * Mathf.Max(5f, hit.Force), impactPoint, ForceMode.Impulse);
        }

        private static void BuildFromBones(Animator animator, CharacterController controller,
            List<Rigidbody> bodies)
        {
            SkinnedMeshRenderer[] renderers = animator.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            List<Transform> bones = new List<Transform>();
            HashSet<Transform> boneSet = new HashSet<Transform>();
            Transform root = null;
            foreach (SkinnedMeshRenderer renderer in renderers)
            {
                if (root == null) root = renderer.rootBone;
                foreach (Transform bone in renderer.bones)
                    if (bone != null && boneSet.Add(bone)) bones.Add(bone);
            }
            if (root == null)
                foreach (Transform bone in bones)
                    if (!boneSet.Contains(bone.parent)) { root = bone; break; }
            if (root != null && boneSet.Add(root)) bones.Insert(0, root);

            float minimumLength = Mathf.Max(0.04f, controller.height * 0.05f);
            Dictionary<Transform, Rigidbody> byBone = new Dictionary<Transform, Rigidbody>();
            List<Collider> colliders = new List<Collider>();
            foreach (Transform bone in bones)
            {
                Vector3 segment = Vector3.zero;
                foreach (Transform candidate in bones)
                {
                    if (candidate.parent != bone) continue;
                    Vector3 offset = candidate.position - bone.position;
                    if (offset.sqrMagnitude > segment.sqrMagnitude) segment = offset;
                }
                if (bone != root && segment.magnitude < minimumLength) continue;
                if (segment.sqrMagnitude < 0.0001f) segment = animator.transform.up * minimumLength;

                Rigidbody part = bone.gameObject.AddComponent<Rigidbody>();
                part.mass = bone == root ? 8f : Mathf.Clamp(segment.magnitude * 8f, 0.5f, 6f);
                part.interpolation = RigidbodyInterpolation.Interpolate;
                part.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                bodies.Add(part);
                byBone.Add(bone, part);

                GameObject shape = new GameObject("Ragdoll Collider");
                shape.layer = animator.gameObject.layer;
                shape.transform.SetParent(bone, false);
                Vector3 scale = bone.lossyScale;
                shape.transform.localScale = new Vector3(
                    1f / Mathf.Max(0.0001f, Mathf.Abs(scale.x)),
                    1f / Mathf.Max(0.0001f, Mathf.Abs(scale.y)),
                    1f / Mathf.Max(0.0001f, Mathf.Abs(scale.z)));
                shape.transform.SetPositionAndRotation(bone.position + segment * 0.5f,
                    Quaternion.FromToRotation(Vector3.up, segment.normalized));
                CapsuleCollider capsule = shape.AddComponent<CapsuleCollider>();
                capsule.radius = Mathf.Clamp(segment.magnitude * 0.2f, 0.04f, controller.radius * 0.6f);
                capsule.height = segment.magnitude + capsule.radius * 2f;
                colliders.Add(capsule);
            }

            foreach (KeyValuePair<Transform, Rigidbody> entry in byBone)
            {
                Transform ancestor = entry.Key.parent;
                while (ancestor != null && !byBone.ContainsKey(ancestor)) ancestor = ancestor.parent;
                if (ancestor == null) continue;
                CharacterJoint joint = entry.Key.gameObject.AddComponent<CharacterJoint>();
                joint.connectedBody = byBone[ancestor];
                joint.enableCollision = false;
                joint.enablePreprocessing = false;
                joint.lowTwistLimit = new SoftJointLimit { limit = -25f };
                joint.highTwistLimit = new SoftJointLimit { limit = 25f };
                joint.swing1Limit = new SoftJointLimit { limit = 35f };
                joint.swing2Limit = new SoftJointLimit { limit = 35f };
            }

            for (int i = 0; i < colliders.Count; i++)
                for (int j = i + 1; j < colliders.Count; j++)
                    Physics.IgnoreCollision(colliders[i], colliders[j]);
        }
    }
}
