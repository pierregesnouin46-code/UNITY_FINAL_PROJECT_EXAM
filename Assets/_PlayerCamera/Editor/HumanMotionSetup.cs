using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FinalProject.PlayerCamera.EditorTools
{
    /// <summary>
    /// Menu "Tools > Player & Camera > 5 - Upgrade Human Motion".
    /// 1. Trims the Mixamo "Falling To Landing" clip so it starts at touchdown. The original clip
    ///    starts in the air; with its height baked into the pose, the body went down by the height
    ///    of the fall while the character was already on the ground = sinking into the floor.
    /// 2. Rebuilds the Animator Controller (IK Pass, soft/hard landing).
    /// 3. Updates the PlayerSystem prefab: adds PlayerFootIK and softer, more human movement values.
    /// </summary>
    public static class HumanMotionSetup
    {
        private const string LandPath = "Assets/_PlayerCamera/Mixamo/Animations/Falling To Landing.fbx";
        private const string PrefabPath = "Assets/_PlayerCamera/Prefabs/PlayerSystem.prefab";

        [MenuItem("Tools/Player & Camera/5 - Upgrade Human Motion", priority = 5)]
        public static void Upgrade()
        {
            FixLandingClip();
            PlayerCameraSetup.BuildAnimatorController();
            UpgradePrefab();
            AssetDatabase.SaveAssets();
            Debug.Log("[Human Motion] Done: landing clip trimmed, controller rebuilt, prefab upgraded.");
        }

        // ------------------------------------------------------------------
        private static void FixLandingClip()
        {
            var importer = AssetImporter.GetAtPath(LandPath) as ModelImporter;
            if (importer == null) { Debug.LogWarning("[Human Motion] Landing clip not found."); return; }

            ModelImporterClipAnimation[] clips = importer.clipAnimations;
            if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
            ModelImporterClipAnimation c = clips[0];
            if (c.firstFrame > 0.5f)
            {
                Debug.Log($"[Human Motion] Landing clip already trimmed (starts at frame {c.firstFrame}).");
                return;
            }

            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(LandPath).OfType<AnimationClip>()
                .FirstOrDefault(x => !x.name.StartsWith("__preview__"));
            float contact = 0f;
            if (clip != null)
            {
                // RootT.y = height of the body centre. In the air it is high, it reaches the standing
                // height at touchdown, dips (absorption) and comes back to standing at the end.
                EditorCurveBinding binding = AnimationUtility.GetCurveBindings(clip)
                    .FirstOrDefault(b => b.propertyName == "RootT.y");
                AnimationCurve curve = binding.propertyName == "RootT.y" ? AnimationUtility.GetEditorCurve(clip, binding) : null;
                if (curve != null)
                {
                    float start = curve.Evaluate(0f), end = curve.Evaluate(clip.length);
                    if (start - end > 0.15f)
                    {
                        for (float t = 0f; t < clip.length; t += 1f / 120f)
                            if (curve.Evaluate(t) <= end + 0.04f) { contact = t; break; }
                    }
                    Debug.Log($"[Human Motion] Landing clip body height: start {start:F2}, end {end:F2}, touchdown at {contact:F2}s");
                }
            }
            if (contact <= 0f && clip != null) contact = clip.length * 0.22f; // fallback

            float fps = clip != null ? clip.frameRate : 30f;
            c.firstFrame = Mathf.Floor(contact * fps);
            c.lockRootHeightY = true;   // height baked into the pose...
            c.heightFromFeet = true;    // ...measured from the feet, which are on the ground at the new first frame
            c.keepOriginalPositionY = false;
            c.events = new[] { new AnimationEvent { functionName = "Land", time = 0.03f } };
            clips[0] = c;
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
            Debug.Log($"[Human Motion] Landing clip now starts at frame {c.firstFrame}.");
        }

        // ------------------------------------------------------------------
        private static void UpgradePrefab()
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform player = root.transform.Find("Player");
                Transform model = player != null ? player.Find("Model") : null;
                if (model == null) { Debug.LogError("[Human Motion] Player/Model not found in the prefab."); return; }

                // Softer, more human movement: slower acceleration/turning, smoother blends.
                var controller = player.GetComponent<PlayerController>();
                SetFloat(controller, "groundAcceleration", 13f);
                SetFloat(controller, "groundDeceleration", 17f);
                SetFloat(controller, "rotationSmoothTime", 0.13f);
                SetFloat(player.GetComponent<PlayerAnimator>(), "speedDampTime", 0.15f);

                var ik = model.GetComponent<PlayerFootIK>();
                if (ik == null) ik = model.gameObject.AddComponent<PlayerFootIK>();
                Transform cam = root.transform.Find("Main Camera");
                var so = new SerializedObject(ik);
                so.FindProperty("controller").objectReferenceValue = controller;
                if (cam != null) so.FindProperty("cameraTransform").objectReferenceValue = cam;
                so.FindProperty("ankleHeight").floatValue = MeasureAnkleHeight(model);
                so.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>Ankle bone height above the lowest point of the mesh (sole), in world metres.</summary>
        private static float MeasureAnkleHeight(Transform model)
        {
            var animator = model.GetComponent<Animator>();
            Transform foot = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.LeftFoot) : null;
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            if (foot == null || renderers.Length == 0) return 0.12f;
            Bounds b = renderers[0].bounds;
            foreach (Renderer r in renderers) b.Encapsulate(r.bounds);
            float h = Mathf.Clamp(foot.position.y - b.min.y, 0.05f, 0.3f);
            Debug.Log($"[Human Motion] Ankle height measured: {h:F3} m");
            return h;
        }

        private static void SetFloat(Object target, string field, float value)
        {
            if (target == null) return;
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[Human Motion] Field {field} not found on {target.GetType().Name}"); return; }
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
