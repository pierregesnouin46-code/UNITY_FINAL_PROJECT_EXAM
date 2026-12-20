using System.Linq;
using UnityEditor;
using UnityEngine;

namespace FinalProject.PlayerCamera.EditorTools
{
    /// <summary>
    /// Replaces the X Bot placeholder with the "Rock Golem - Humanoid FREE" model (AC Game Assets).
    ///  - converts the package's Built-in "Standard" materials to URP Lit (they would be pink in URP)
    ///  - creates the player material (grey stone + bright green glow, like the art direction reference)
    ///  - swaps the Model inside the PlayerSystem prefab, keeps the same Animator Controller:
    ///    the Mixamo animations are retargeted automatically because both rigs are Humanoid
    ///  - resizes the CharacterController and the camera presets to the golem's size
    /// The package prefabs (with ragdoll) are left untouched for the combat teammate.
    /// </summary>
    public static class GolemCharacterSetup
    {
        public const string GolemFolder = "Assets/RockGolemHumanoid";
        public const string GolemFbx = GolemFolder + "/SK_GolemHumanoid.fbx";
        private const string BaseMaterialPath = GolemFolder + "/Materials/M_rg_humanoid_v3.mat";
        private const string PlayerMaterialPath = "Assets/_PlayerCamera/Character/M_Golem_Player.mat";
        private const string PrefabPath = "Assets/_PlayerCamera/Prefabs/PlayerSystem.prefab";
        private const string ControllerPath = "Assets/_PlayerCamera/Animation/PlayerAnimator.controller";

        private const float TargetHeight = 2.1f;          // golem height in metres
        private static readonly Color GlowColor = new(0.2f, 1f, 0.4f);
        private const float GlowIntensity = 3f;           // HDR multiplier (bloom makes it glow)

        [MenuItem("Tools/Player & Camera/4 - Use Rock Golem as Character", priority = 4)]
        public static void UseRockGolem()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(GolemFbx) == null)
            {
                EditorUtility.DisplayDialog("Rock Golem", $"Model not found at {GolemFbx}.\nImport the Rock Golem package first.", "OK");
                return;
            }

            ConvertGolemMaterialsToUrp();
            Material playerMaterial = CreatePlayerMaterial();

            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                SwapModel(root, playerMaterial);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Player & Camera] Rock Golem is now the player character.");
        }

        // ------------------------------------------------------------------
        // Materials
        // ------------------------------------------------------------------
        private static void ConvertGolemMaterialsToUrp()
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) return; // not a URP project

            foreach (string guid in AssetDatabase.FindAssets("t:Material", new[] { GolemFolder }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
                if (m == null || m.shader == null || m.shader.name != "Standard") continue;

                Texture albedo = m.GetTexture("_MainTex");
                Color color = m.GetColor("_Color");
                Texture normal = m.GetTexture("_BumpMap");
                Texture metallic = m.GetTexture("_MetallicGlossMap");
                Texture emissionMap = m.GetTexture("_EmissionMap");
                Color emission = m.GetColor("_EmissionColor");
                float smoothness = m.GetFloat("_GlossMapScale");

                m.shader = lit;
                m.SetTexture("_BaseMap", albedo);
                m.SetColor("_BaseColor", color);
                if (normal != null) { m.SetTexture("_BumpMap", normal); m.EnableKeyword("_NORMALMAP"); }
                if (metallic != null)
                {
                    m.SetTexture("_MetallicGlossMap", metallic);
                    m.SetFloat("_Smoothness", smoothness);
                    m.EnableKeyword("_METALLICSPECGLOSSMAP");
                }
                if (emissionMap != null)
                {
                    m.SetTexture("_EmissionMap", emissionMap);
                    m.SetColor("_EmissionColor", emission);
                    m.EnableKeyword("_EMISSION");
                    m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
                }
                EditorUtility.SetDirty(m);
            }
        }

        private static Material CreatePlayerMaterial()
        {
            var source = AssetDatabase.LoadAssetAtPath<Material>(BaseMaterialPath);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(PlayerMaterialPath);
            if (mat == null)
            {
                EnsureFolder("Assets/_PlayerCamera/Character");
                mat = new Material(source);
                AssetDatabase.CreateAsset(mat, PlayerMaterialPath);
            }
            else
            {
                mat.shader = source.shader;
                mat.CopyPropertiesFromMaterial(source);
            }

            mat.shaderKeywords = source.shaderKeywords;
            mat.SetColor("_EmissionColor", GlowColor * GlowIntensity);
            mat.EnableKeyword("_EMISSION");
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        // ------------------------------------------------------------------
        // Model swap
        // ------------------------------------------------------------------
        private static void SwapModel(GameObject systemRoot, Material material)
        {
            Transform player = systemRoot.transform.Find("Player");
            Transform oldModel = player.Find("Model");
            AudioClip[] footsteps = null;
            if (oldModel != null)
            {
                var oldEvents = oldModel.GetComponent<PlayerAnimationEvents>();
                if (oldEvents != null)
                    footsteps = new SerializedObject(oldEvents).FindProperty("footstepClips") is { } p
                        ? Enumerable.Range(0, p.arraySize).Select(i => p.GetArrayElementAtIndex(i).objectReferenceValue as AudioClip).ToArray()
                        : null;
                Object.DestroyImmediate(oldModel.gameObject);
            }

            // --- New model ---
            var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(GolemFbx);
            var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, player);
            model.name = "Model";
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one;

            Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
            foreach (Renderer r in renderers)
                r.sharedMaterials = Enumerable.Repeat(material, r.sharedMaterials.Length).ToArray();

            // Scale to the wanted height and put the feet on the ground.
            Bounds bounds = ComputeBounds(renderers);
            if (bounds.size.y > 0.01f)
            {
                model.transform.localScale = Vector3.one * (TargetHeight / bounds.size.y);
                bounds = ComputeBounds(renderers);
                model.transform.position += Vector3.up * (player.position.y - bounds.min.y);
            }

            // --- Animator: same controller, golem avatar ---
            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            animator.avatar = AssetDatabase.LoadAllAssetsAtPath(GolemFbx).OfType<Avatar>().FirstOrDefault();
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var audio = model.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;

            var events = model.AddComponent<PlayerAnimationEvents>();
            var interactor = player.GetComponent<PlayerInteractor>();
            var controller = player.GetComponent<PlayerController>();
            Set(events, "interactor", interactor);
            Set(events, "controller", controller);
            Set(events, "audioSource", audio);
            if (footsteps != null && footsteps.Length > 0)
            {
                var so = new SerializedObject(events);
                SerializedProperty arr = so.FindProperty("footstepClips");
                arr.arraySize = footsteps.Length;
                for (int i = 0; i < footsteps.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = footsteps[i];
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            Set(player.GetComponent<PlayerAnimator>(), "animator", animator);

            // --- Collision capsule sized for the golem ---
            var cc = player.GetComponent<CharacterController>();
            float ccHeight = TargetHeight - 0.1f;
            cc.height = ccHeight;
            cc.radius = 0.42f;
            cc.center = new Vector3(0f, ccHeight * 0.5f, 0f);
            SetFloat(controller, "standingHeight", ccHeight);
            SetFloat(controller, "crouchHeight", 1.3f);

            // --- Camera presets for a taller character ---
            Transform camT = systemRoot.transform.Find("Main Camera");
            var modes = camT != null ? camT.GetComponent<CameraModeController>() : null;
            if (modes != null)
            {
                SetFloat(modes, "thirdPerson.distance", 4.6f);
                SetFloat(modes, "thirdPerson.pivotHeight", 1.85f);
                SetFloat(modes, "thirdPerson.shoulderOffset", 0.45f);
                SetFloat(modes, "aim.distance", 2.0f);
                SetFloat(modes, "aim.pivotHeight", 1.85f);
                SetFloat(modes, "aim.shoulderOffset", 0.8f);
                SetFloat(modes, "firstPerson.pivotHeight", 1.9f);
                SetFloat(modes, "crouchPivotDrop", 0.6f);
            }
        }

        private static Bounds ComputeBounds(Renderer[] renderers)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++) b.Encapsulate(renderers[i].bounds);
            return b;
        }

        private static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string field, float value)
        {
            var so = new SerializedObject(target);
            SerializedProperty p = so.FindProperty(field);
            if (p == null) { Debug.LogWarning($"[Player & Camera] {field} not found on {target.GetType().Name}"); return; }
            p.floatValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
