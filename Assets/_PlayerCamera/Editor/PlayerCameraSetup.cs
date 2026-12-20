using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace FinalProject.PlayerCamera.EditorTools
{
    /// <summary>
    /// Editor menu "Tools > Player & Camera" that builds the assets of the Player & Camera part:
    ///   1. the Animator Controller (states, blend trees, transitions, upper-body layer + Avatar Mask)
    ///   2. the PlayerSystem prefab (player + camera + rebind menu) placed in the open scene
    ///   3. a test scene with steps, ramps, platforms, walls, a tunnel, interactables and targets
    /// Everything it creates is a normal asset you can open and edit afterwards.
    /// </summary>
    public static class PlayerCameraSetup
    {
        private const string Root = "Assets/_PlayerCamera";
        private const string AnimFolder = Root + "/Mixamo/Animations";
        private const string CharacterPath = Root + "/Mixamo/Character/X Bot.fbx";
        private const string ControllerPath = Root + "/Animation/PlayerAnimator.controller";
        /// <summary>Fall speed (m/s) above which the heavy landing animation plays.</summary>
        public const float HardLanding = 11f;

        private const string MaskPath = Root + "/Animation/UpperBody.mask";
        private const string InputPath = Root + "/Input/PlayerControls.inputactions";
        private const string PrefabPath = Root + "/Prefabs/PlayerSystem.prefab";
        private const string ScenePath = Root + "/Scenes/PlayerCameraTest.unity";
        private const string MaterialsFolder = Root + "/TestLevel/Materials";

        // ==================================================================
        // 1. ANIMATOR CONTROLLER
        // ==================================================================
        [MenuItem("Tools/Player & Camera/1 - Build Animator Controller", priority = 1)]
        public static void BuildAnimatorController()
        {
            EnsureFolder(Root + "/Animation");

            // Rebuild in place (same asset = same GUID) so prefabs/scenes keep their reference.
            AnimatorController ctrl = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (ctrl == null)
            {
                ctrl = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }
            else
            {
                while (ctrl.layers.Length > 0) ctrl.RemoveLayer(0);
                while (ctrl.parameters.Length > 0) ctrl.RemoveParameter(0);
                ctrl.AddLayer("Base Layer");
            }

            // ---- Parameters ----
            ctrl.AddParameter("Speed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveX", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("MoveZ", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("VerticalSpeed", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Grounded", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Crouch", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Strafe", AnimatorControllerParameterType.Bool);
            ctrl.AddParameter("Jump", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Dash", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Interact", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("LandImpact", AnimatorControllerParameterType.Float);
            ctrl.AddParameter("Technique1", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Technique2", AnimatorControllerParameterType.Trigger);
            ctrl.AddParameter("Ultimate", AnimatorControllerParameterType.Trigger);

            // IK Pass on the base layer: PlayerFootIK places the feet on the ground (OnAnimatorIK)
            AnimatorControllerLayer[] baseLayers = ctrl.layers;
            baseLayers[0].iKPass = true;
            ctrl.layers = baseLayers;

            AnimatorStateMachine sm = ctrl.layers[0].stateMachine;

            // ---- Locomotion: 1D blend tree on Speed ----
            AnimatorState locomotion = ctrl.CreateBlendTreeInController("Locomotion", out BlendTree locoTree, 0);
            locoTree.blendType = BlendTreeType.Simple1D;
            locoTree.blendParameter = "Speed";
            locoTree.useAutomaticThresholds = false;
            locoTree.AddChild(Clip("Idle"), 0f);
            locoTree.AddChild(Clip("Standard Walk"), 1f);
            locoTree.AddChild(Clip("Standard Run"), 2f);
            locoTree.AddChild(Clip("Fast Run"), 3f);

            // ---- Strafe: 2D freeform directional blend tree on MoveX / MoveZ ----
            AnimatorState strafe = ctrl.CreateBlendTreeInController("Strafe", out BlendTree strafeTree, 0);
            strafeTree.blendType = BlendTreeType.FreeformDirectional2D;
            strafeTree.blendParameter = "MoveX";
            strafeTree.blendParameterY = "MoveZ";
            strafeTree.AddChild(Clip("Idle"), Vector2.zero);
            strafeTree.AddChild(Clip("Standard Walk"), new Vector2(0f, 1f));
            strafeTree.AddChild(Clip("Walking Backwards"), new Vector2(0f, -1f));
            strafeTree.AddChild(Clip("Left Strafe Walking"), new Vector2(-1f, 0f));
            strafeTree.AddChild(Clip("Right Strafe Walking"), new Vector2(1f, 0f));

            // ---- Crouch: 1D blend tree on Speed ----
            AnimatorState crouch = ctrl.CreateBlendTreeInController("Crouch", out BlendTree crouchTree, 0);
            crouchTree.blendType = BlendTreeType.Simple1D;
            crouchTree.blendParameter = "Speed";
            crouchTree.useAutomaticThresholds = false;
            crouchTree.AddChild(Clip("Crouch Idle"), 0f);
            crouchTree.AddChild(Clip("Crouched Walking"), 1f);

            // ---- Air / actions ----
            AnimatorState jump = sm.AddState("Jump");
            jump.motion = Clip("Jumping Up");
            AnimatorState falling = sm.AddState("Falling");
            falling.motion = Clip("Falling Idle");
            AnimatorState land = sm.AddState("Land");
            land.motion = Clip("Falling To Landing");
            AnimatorState dash = sm.AddState("Dash");
            dash.motion = Clip("Sprinting Forward Roll");
            dash.speed = 1.6f;

            sm.defaultState = locomotion;

            // ---- Transitions (all driven by gameplay parameters) ----
            // Locomotion <-> Strafe
            Tr(locomotion, strafe, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Strafe");
            Tr(strafe, locomotion, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Strafe");
            // Locomotion / Strafe <-> Crouch
            Tr(locomotion, crouch, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Crouch");
            Tr(strafe, crouch, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Crouch");
            Tr(crouch, locomotion, 0.2f).AddCondition(AnimatorConditionMode.IfNot, 0, "Crouch");

            // Walking off a ledge -> Falling
            foreach (AnimatorState ground in new[] { locomotion, strafe, crouch })
            {
                var t = Tr(ground, falling, 0.2f);
                t.AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");
                t.AddCondition(AnimatorConditionMode.Less, -3f, "VerticalSpeed");
            }

            // Jump (from anywhere, also re-triggers itself for the double jump)
            AnimatorStateTransition anyJump = sm.AddAnyStateTransition(jump);
            anyJump.AddCondition(AnimatorConditionMode.If, 0, "Jump");
            anyJump.duration = 0.05f;
            anyJump.canTransitionToSelf = true;

            Tr(jump, falling, 0.25f).AddCondition(AnimatorConditionMode.Less, -1f, "VerticalSpeed");
            // Touchdown: a hard landing (fall speed > HardLanding m/s) plays the heavy "Land" clip,
            // a small hop blends straight back to locomotion (the knees still bend: PlayerFootIK spring).
            foreach (AnimatorState air in new[] { jump, falling })
            {
                var hard = Tr(air, land, 0.08f);
                hard.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                hard.AddCondition(AnimatorConditionMode.Greater, HardLanding, "LandImpact");
                if (air == jump) hard.AddCondition(AnimatorConditionMode.Less, 0f, "VerticalSpeed");

                var soft = Tr(air, locomotion, 0.18f);
                soft.AddCondition(AnimatorConditionMode.If, 0, "Grounded");
                soft.AddCondition(AnimatorConditionMode.Less, HardLanding, "LandImpact");
                if (air == jump) soft.AddCondition(AnimatorConditionMode.Less, 0f, "VerticalSpeed");
            }

            // Landing: wait for the end of the impact, or leave early if the player moves.
            Tr(land, locomotion, 0.25f, hasExitTime: true, exitTime: 0.45f);
            Tr(land, locomotion, 0.2f).AddCondition(AnimatorConditionMode.Greater, 0.5f, "Speed");

            // Dash
            AnimatorStateTransition anyDash = sm.AddAnyStateTransition(dash);
            anyDash.AddCondition(AnimatorConditionMode.If, 0, "Dash");
            anyDash.duration = 0.05f;
            anyDash.canTransitionToSelf = false;
            Tr(dash, locomotion, 0.2f, true, 0.55f).AddCondition(AnimatorConditionMode.If, 0, "Grounded");
            Tr(dash, falling, 0.2f, true, 0.55f).AddCondition(AnimatorConditionMode.IfNot, 0, "Grounded");

            // Golem techniques (GolemAbilities sets the triggers). Clips from "Free Sword Animation" (EEJANAI Team),
            // prepared by Tools > Player & Camera > 6 in Assets/_Combat/Animations; Mixamo clips as a fallback.
            (string state, string clip, string fallback, string trigger, float speed, Vector3 pos)[] techniques =
            {
                ("Technique1", "Golem_Fracture", "Sword Slash", "Technique1", 1.15f, new Vector3(850, 240)),
                ("Technique2", "Golem_Whirlwind", "Sword Spin", "Technique2", 1.05f, new Vector3(850, 320)),
                ("Ultimate", "Golem_UltCharge", "Sword Jump Attack", "Ultimate", 1f, new Vector3(850, 400)),
            };
            AnimationClip ultSlam = CombatClip("Golem_UltSlam");
            foreach (var (stateName, clipName, fallback, trigger, speed, pos) in techniques)
            {
                AnimatorState st = sm.AddState(stateName, pos);
                AnimationClip clip = CombatClip(clipName);
                st.motion = clip != null ? clip : Clip(fallback);
                st.speed = clip != null ? speed : 1f;
                AnimatorStateTransition any = sm.AddAnyStateTransition(st);
                any.AddCondition(AnimatorConditionMode.If, 0, trigger);
                any.duration = 0.08f;
                any.canTransitionToSelf = false;

                if (stateName == "Ultimate" && clip != null && ultSlam != null)
                {
                    // charge in guard stance (0.55 s), then leap, aerial flip and slam
                    AnimatorState slam = sm.AddState("UltimateSlam", pos + new Vector3(250, 0));
                    slam.motion = ultSlam;
                    Tr(st, slam, 0.22f, true, 0.55f / Mathf.Max(0.1f, clip.length));
                    Tr(slam, locomotion, 0.3f, true, 0.92f);
                }
                else Tr(st, locomotion, 0.25f, true, 0.9f);
            }

            // Tidy layout in the Animator window
            SetPositions(sm, (locomotion, new Vector3(300, 120)), (strafe, new Vector3(300, 0)),
                         (crouch, new Vector3(300, 240)), (jump, new Vector3(600, 60)),
                         (falling, new Vector3(600, 180)), (land, new Vector3(600, 300)),
                         (dash, new Vector3(50, 300)));

            // ---- Layer 2: upper body (Avatar Mask) ----
            AvatarMask mask = CreateUpperBodyMask();
            ctrl.AddLayer("UpperBody");
            AnimatorControllerLayer[] layers = ctrl.layers;
            layers[1].avatarMask = mask;
            layers[1].blendingMode = AnimatorLayerBlendingMode.Override;
            layers[1].defaultWeight = 0f; // PlayerAnimator raises it while interacting
            ctrl.layers = layers;

            AnimatorStateMachine upper = ctrl.layers[1].stateMachine;
            AnimatorState empty = upper.AddState("Empty", new Vector3(300, 0));
            AnimatorState interact = upper.AddState("Interact", new Vector3(300, 120));
            interact.motion = Clip("Button Pushing");
            upper.defaultState = empty;
            Tr(empty, interact, 0.1f).AddCondition(AnimatorConditionMode.If, 0, "Interact");
            Tr(interact, empty, 0.2f, true, 0.85f);

            EditorUtility.SetDirty(ctrl);
            AssetDatabase.SaveAssets();
            Debug.Log($"[Player & Camera] Animator Controller built at {ControllerPath}");
            Selection.activeObject = ctrl;
        }

        private static AnimatorStateTransition Tr(AnimatorState from, AnimatorState to, float duration,
                                                  bool hasExitTime = false, float exitTime = 0f)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = hasExitTime;
            t.exitTime = exitTime;
            t.duration = duration;
            t.hasFixedDuration = true;
            return t;
        }

        private static void SetPositions(AnimatorStateMachine sm, params (AnimatorState state, Vector3 pos)[] items)
        {
            ChildAnimatorState[] states = sm.states;
            for (int i = 0; i < states.Length; i++)
                foreach (var (state, pos) in items)
                    if (states[i].state == state) states[i].position = pos;
            sm.states = states;
            sm.anyStatePosition = new Vector3(50, 60);
            sm.entryPosition = new Vector3(50, 120);
            sm.exitPosition = new Vector3(850, 120);
        }

        private static AvatarMask CreateUpperBodyMask()
        {
            AssetDatabase.DeleteAsset(MaskPath);
            var mask = new AvatarMask();
            for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
                mask.SetHumanoidBodyPartActive((AvatarMaskBodyPart)i, false);

            foreach (AvatarMaskBodyPart part in new[]
                     {
                         AvatarMaskBodyPart.Body, AvatarMaskBodyPart.Head,
                         AvatarMaskBodyPart.LeftArm, AvatarMaskBodyPart.RightArm,
                         AvatarMaskBodyPart.LeftFingers, AvatarMaskBodyPart.RightFingers,
                         AvatarMaskBodyPart.LeftHandIK, AvatarMaskBodyPart.RightHandIK
                     })
                mask.SetHumanoidBodyPartActive(part, true);

            AssetDatabase.CreateAsset(mask, MaskPath);
            return mask;
        }

        private static AnimationClip CombatClip(string name) =>
            AssetDatabase.LoadAssetAtPath<AnimationClip>($"Assets/_Combat/Animations/{name}.anim");

        private static AnimationClip Clip(string name)
        {
            string path = $"{AnimFolder}/{name}.fbx";
            AnimationClip clip = AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<AnimationClip>()
                .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
            if (clip == null) Debug.LogWarning($"[Player & Camera] Missing animation: {path}");
            return clip;
        }

        // ==================================================================
        // 2. PLAYER + CAMERA
        // ==================================================================
        [MenuItem("Tools/Player & Camera/2 - Create Player + Camera in Scene", priority = 2)]
        public static GameObject CreatePlayerSystem()
        {
            if (AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath) == null)
                BuildAnimatorController();

            var controllerAsset = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath);
            var inputAsset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputPath);

            // Remove other cameras tagged MainCamera (the scene's default camera).
            foreach (Camera c in Camera.allCameras)
                if (c.CompareTag("MainCamera")) Undo.DestroyObjectImmediate(c.gameObject);

            var root = new GameObject("PlayerSystem");
            Undo.RegisterCreatedObjectUndo(root, "Create PlayerSystem");

            // ---------- Player ----------
            var player = new GameObject("Player");
            player.transform.SetParent(root.transform, false);
            var cc = player.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.3f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.stepOffset = 0.35f;
            cc.slopeLimit = 50f;
            cc.skinWidth = 0.04f;

            var reader = player.AddComponent<PlayerInputReader>();
            var controller = player.AddComponent<PlayerController>();
            var traversal = player.AddComponent<PlayerTraversal>();
            var interactor = player.AddComponent<PlayerInteractor>();
            var playerAnimator = player.AddComponent<PlayerAnimator>();

            // ---------- Model ----------
            var characterAsset = AssetDatabase.LoadAssetAtPath<GameObject>(CharacterPath);
            GameObject model;
            if (characterAsset != null)
            {
                model = (GameObject)PrefabUtility.InstantiatePrefab(characterAsset);
            }
            else
            {
                Debug.LogWarning("[Player & Camera] X Bot.fbx not found, using a capsule placeholder.");
                model = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                Object.DestroyImmediate(model.GetComponent<Collider>());
                model.transform.localPosition = Vector3.up;
            }
            model.name = "Model";
            model.transform.SetParent(player.transform, false);

            var animator = model.GetComponent<Animator>();
            if (animator == null) animator = model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controllerAsset;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var audio = model.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1f;
            var animEvents = model.AddComponent<PlayerAnimationEvents>();
            model.AddComponent<PlayerFootIK>();

            // ---------- Camera ----------
            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            camGo.transform.SetParent(root.transform, false);
            camGo.transform.position = new Vector3(0f, 2.5f, -4f);
            var cam = camGo.AddComponent<Camera>();
            cam.nearClipPlane = 0.05f;
            camGo.AddComponent<AudioListener>();
            var effects = camGo.AddComponent<CameraEffects>();
            var rig = camGo.AddComponent<ThirdPersonCameraRig>();
            var lockOn = camGo.AddComponent<CameraLockOn>();
            var modes = camGo.AddComponent<CameraModeController>();

            // ---------- Rebind menu ----------
            var menuGo = new GameObject("RebindMenu");
            menuGo.transform.SetParent(root.transform, false);
            var menu = menuGo.AddComponent<RebindMenu>();

            // ---------- Wire references ----------
            Set(reader, "actionsAsset", inputAsset);
            Set(controller, "input", reader);
            Set(controller, "cameraTransform", camGo.transform);
            Set(traversal, "input", reader);
            Set(interactor, "input", reader);
            Set(interactor, "cameraTransform", camGo.transform);
            Set(playerAnimator, "animator", animator);
            Set(playerAnimator, "controller", controller);
            Set(playerAnimator, "traversal", traversal);
            Set(playerAnimator, "interactor", interactor);
            Set(animEvents, "interactor", interactor);
            Set(animEvents, "controller", controller);
            Set(animEvents, "audioSource", audio);
            Set(effects, "input", reader);
            Set(effects, "player", controller);
            Set(effects, "traversal", traversal);
            Set(rig, "target", player.transform);
            Set(rig, "input", reader);
            Set(rig, "effects", effects);
            Set(lockOn, "rig", rig);
            Set(lockOn, "input", reader);
            Set(modes, "rig", rig);
            Set(modes, "input", reader);
            Set(modes, "player", controller);
            Set(modes, "lockOn", lockOn);
            Set(menu, "input", reader);

            // ---------- Save as prefab so teammates can drop it in their scenes ----------
            EnsureFolder(Root + "/Prefabs");
            PrefabUtility.SaveAsPrefabAssetAndConnect(root, PrefabPath, InteractionMode.AutomatedAction);

            // If the Rock Golem package is in the project, it replaces the X Bot placeholder.
            if (AssetDatabase.LoadAssetAtPath<GameObject>(GolemCharacterSetup.GolemFbx) != null)
                GolemCharacterSetup.UseRockGolem();

            Selection.activeGameObject = player;
            Debug.Log($"[Player & Camera] PlayerSystem created and saved as {PrefabPath}");
            return root;
        }

        private static void Set(Object target, string field, Object value)
        {
            var so = new SerializedObject(target);
            SerializedProperty prop = so.FindProperty(field);
            if (prop == null)
            {
                Debug.LogError($"[Player & Camera] Field '{field}' not found on {target.GetType().Name}");
                return;
            }
            prop.objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ==================================================================
        // 3. TEST SCENE
        // ==================================================================
        [MenuItem("Tools/Player & Camera/3 - Create Test Scene", priority = 3)]
        public static void CreateTestScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
            BuildTestLevel();
            GameObject system = CreatePlayerSystem();
            system.transform.Find("Player").position = new Vector3(0f, 0.1f, -10f);

            EnsureFolder(Root + "/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            Debug.Log($"[Player & Camera] Test scene saved at {ScenePath}. Press Play!");
        }

        private static void BuildTestLevel()
        {
            Material ground = Mat("Ground", new Color(0.45f, 0.47f, 0.5f));
            Material block = Mat("Block", new Color(0.75f, 0.72f, 0.65f));
            Material accent = Mat("Accent", new Color(0.3f, 0.55f, 0.85f));
            Material interactMat = Mat("Interactable", new Color(0.9f, 0.45f, 0.2f));
            Material targetMat = Mat("Target", new Color(0.8f, 0.2f, 0.25f));

            var level = new GameObject("TestLevel").transform;

            Box(level, "Ground", new Vector3(0, -0.5f, 0), new Vector3(60, 1, 60), ground);

            // Steps (step offset test)
            var steps = Group(level, "Steps");
            for (int i = 0; i < 6; i++)
                Box(steps, $"Step{i}", new Vector3(-8f, 0.15f + i * 0.15f, -4f + i * 0.6f),
                    new Vector3(3f, 0.3f + i * 0.3f, 0.6f), block);

            // Ramp (slope test)
            var ramp = Box(level, "Ramp", new Vector3(-14f, 1f, 0f), new Vector3(3f, 0.3f, 8f), block);
            ramp.rotation = Quaternion.Euler(-18f, 0f, 0f);

            // Jump platforms: jump, then double jump, then dash across a gap
            var platforms = Group(level, "JumpPlatforms");
            Box(platforms, "P1_Jump", new Vector3(6f, 0.5f, -2f), new Vector3(3, 1, 3), accent);
            Box(platforms, "P2_DoubleJump", new Vector3(6f, 1.25f, 3f), new Vector3(3, 2.5f, 3), accent);
            Box(platforms, "P3_DashGap", new Vector3(6f, 1.25f, 11f), new Vector3(3, 2.5f, 3), accent);
            Box(platforms, "Tower_FallShake", new Vector3(6f, 2f, 15.5f), new Vector3(3, 4, 3), accent);

            // Walls and pillars (camera obstruction test)
            var walls = Group(level, "CameraObstruction");
            Box(walls, "Wall", new Vector3(-4f, 2f, 8f), new Vector3(8, 4, 0.5f), block);
            for (int i = 0; i < 4; i++)
                Box(walls, $"Pillar{i}", new Vector3(-10f + i * 2.5f, 2f, 13f), new Vector3(0.8f, 4, 0.8f), block);

            // Low tunnel (crouch test: ceiling at 1.35 m)
            var tunnel = Group(level, "CrouchTunnel");
            Box(tunnel, "Roof", new Vector3(16f, 1.6f, -6f), new Vector3(3, 0.5f, 6), block);
            Box(tunnel, "WallL", new Vector3(14.25f, 0.7f, -6f), new Vector3(0.5f, 1.4f, 6), block);
            Box(tunnel, "WallR", new Vector3(17.75f, 0.7f, -6f), new Vector3(0.5f, 1.4f, 6), block);

            // Interactables
            var interactables = Group(level, "Interactables");
            for (int i = 0; i < 3; i++)
            {
                Transform t = Box(interactables, $"Button{i}", new Vector3(-2f + i * 2f, 1f, 3f),
                                  new Vector3(0.6f, 0.6f, 0.6f), interactMat);
                var so = new SerializedObject(t.gameObject.AddComponent<SimpleInteractable>());
                so.FindProperty("prompt").stringValue = i == 2 ? "Use once" : "Press button";
                so.FindProperty("singleUse").boolValue = i == 2;
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            // Lock-on target dummies
            var targets = Group(level, "LockOnTargets");
            for (int i = 0; i < 3; i++)
            {
                GameObject dummy = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                dummy.name = $"TargetDummy{i}";
                dummy.transform.SetParent(targets, false);
                dummy.transform.position = new Vector3(-6f + i * 3f, 1f, 18f);
                dummy.GetComponent<Renderer>().sharedMaterial = targetMat;
                dummy.AddComponent<LockOnTarget>();
            }

            // Cinematic camera zone
            var zoneGo = new GameObject("CameraZone_Cinematic");
            zoneGo.transform.SetParent(level, false);
            zoneGo.transform.position = new Vector3(-14f, 1.5f, -12f);
            var box = zoneGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(6, 3, 6);
            var shot = new GameObject("Shot").transform;
            shot.SetParent(zoneGo.transform, false);
            shot.localPosition = new Vector3(5f, 6f, -5f);
            var zone = zoneGo.AddComponent<CameraZone>();
            var zso = new SerializedObject(zone);
            zso.FindProperty("shot").objectReferenceValue = shot;
            zso.ApplyModifiedPropertiesWithoutUndo();
            Box(level, "CinematicZoneMarker", new Vector3(-14f, 0.01f, -12f), new Vector3(6, 0.02f, 6), interactMat)
                .GetComponent<Collider>().enabled = false;
        }

        private static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static Transform Box(Transform parent, string name, Vector3 position, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.transform.localScale = scale;
            go.GetComponent<Renderer>().sharedMaterial = mat;
            go.isStatic = true;
            return go.transform;
        }

        private static Material Mat(string name, Color color)
        {
            EnsureFolder(MaterialsFolder);
            string path = $"{MaterialsFolder}/{name}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(shader) { color = color };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", color);
            AssetDatabase.CreateAsset(mat, path);
            return mat;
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
