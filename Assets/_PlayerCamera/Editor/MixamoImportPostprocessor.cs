using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace FinalProject.PlayerCamera.EditorTools
{
    /// <summary>
    /// Configures Mixamo FBX files dropped in Assets/_PlayerCamera/Mixamo/ the first time they are imported:
    ///  - Rig = Humanoid (needed for retargeting and Avatar Masks)
    ///  - Loop Time on locomotion clips
    ///  - Root motion baked into the pose (movement comes from the CharacterController)
    ///  - Animation events (Footstep / Land / InteractPoint) used by PlayerAnimationEvents (skill 33)
    /// It only runs when the file has no import settings yet, so manual changes in the
    /// Inspector afterwards are kept.
    /// </summary>
    public class MixamoImportPostprocessor : AssetPostprocessor
    {
        private const string MixamoRoot = "Assets/_PlayerCamera/Mixamo/";
        private const string AnimationsRoot = MixamoRoot + "Animations/";

        private static readonly HashSet<string> LoopingClips = new()
        {
            "Idle", "Standard Walk", "Standard Run", "Fast Run", "Walking Backwards",
            "Left Strafe Walking", "Right Strafe Walking", "Crouch Idle", "Crouched Walking", "Falling Idle"
        };

        private static readonly HashSet<string> FootstepClips = new()
        {
            "Standard Walk", "Standard Run", "Fast Run", "Walking Backwards",
            "Left Strafe Walking", "Right Strafe Walking", "Crouched Walking"
        };

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(MixamoRoot) || !assetImporter.importSettingsMissing) return;

            var importer = (ModelImporter)assetImporter;
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;

            bool isAnimation = assetPath.StartsWith(AnimationsRoot);
            importer.importAnimation = isAnimation;
            if (isAnimation)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.None;
            }
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(AnimationsRoot) || !assetImporter.importSettingsMissing) return;

            var importer = (ModelImporter)assetImporter;
            string clipName = Path.GetFileNameWithoutExtension(assetPath);
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;

            foreach (ModelImporterClipAnimation clip in clips)
            {
                clip.name = clipName;
                clip.loopTime = LoopingClips.Contains(clipName);

                // Root motion is not used: bake everything into the pose.
                clip.lockRootRotation = true;
                clip.keepOriginalOrientation = true;
                clip.lockRootPositionXZ = true;
                clip.keepOriginalPositionXZ = true;

                // Height baked into the pose. "Based upon Feet" keeps the feet on the capsule's
                // bottom: for the jump, the CharacterController provides the real height, so the
                // body must not go up a second time.
                clip.lockRootHeightY = true;
                bool feetBased = clipName is "Jumping Up" or "Falling To Landing" or "Crouch Idle" or "Crouched Walking";
                clip.heightFromFeet = feetBased;
                clip.keepOriginalPositionY = !feetBased;

                clip.events = BuildEvents(clipName);
            }

            importer.clipAnimations = clips;
        }

        /// <summary>Event times are NORMALIZED (0 = start of clip, 1 = end).</summary>
        private static AnimationEvent[] BuildEvents(string clipName)
        {
            var events = new List<AnimationEvent>();

            if (FootstepClips.Contains(clipName))
            {
                events.Add(new AnimationEvent { functionName = "Footstep", time = 0.02f, intParameter = 0 });
                events.Add(new AnimationEvent { functionName = "Footstep", time = 0.52f, intParameter = 1 });
            }
            else if (clipName == "Falling To Landing")
            {
                events.Add(new AnimationEvent { functionName = "Land", time = 0.12f });
            }
            else if (clipName == "Button Pushing")
            {
                events.Add(new AnimationEvent { functionName = "InteractPoint", time = 0.45f });
            }

            return events.ToArray();
        }
    }
}
