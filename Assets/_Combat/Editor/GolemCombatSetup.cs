using System.Collections.Generic;
using System.Linq;
using FinalProject.PlayerCamera;
using FinalProject.PlayerCamera.EditorTools;
using FinalProject.World.EditorTools;
using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.Rendering;

namespace FinalProject.Combat.EditorTools
{
    /// <summary>
    /// Menu "Tools > Player &amp; Camera > 6 - Add Golem Techniques":
    ///  1. builds the golem's sword from the Asset Store "Fantasy Moon sword" (Hovl Studio), with a green
    ///     crystal version of its textures (URP Lit material),
    ///  2. copies the "Free Sword Animation" clips (EEJANAI Team) used by the techniques and sets them up
    ///     for an in-place character (no forward drift, jumps kept),
    ///  3. places the hand anchor exactly like the sword of the animation pack: the pack's own character is put
    ///     in T-pose with its sword, and the same grip is copied onto the golem's T-pose (Humanoid = same pose),
    ///  4. adds CrystalSword, GolemAbilities, the effects and the HUD to the PlayerSystem prefab,
    ///  5. rebuilds the Animator Controller (technique states).
    /// </summary>
    public static class GolemCombatSetup
    {
        private const string Root = "Assets/_Combat";
        private const string Gen = Root + "/Generated";
        public const string AnimOut = Root + "/Animations";
        private const string SwordPrefabPath = Root + "/Prefabs/MoonGreatsword.prefab";
        private const string OldSwordPrefabPath = Root + "/Prefabs/CrystalGreatsword.prefab";
        private const string PlayerPrefab = "Assets/_PlayerCamera/Prefabs/PlayerSystem.prefab";
        private const string MoonFolder = "Assets/Hovl Studio/MoonSword";
        private const string MoonMeshPrefab = MoonFolder + "/Prefabs/MoonSword 3.prefab";
        private const string PackFolder = "Assets/EEJANAI_Team";
        private const string PackAnims = PackFolder + "/FreeSwordAnimations/Animations";
        private const string PackBot = PackFolder + "/Commons/Model/EEJANAIbot.fbx";
        private const string PackSword = PackFolder + "/FreeSwordAnimations/Prefabs/Sword.prefab";
        private static readonly Color Green = new(0.35f, 1f, 0.55f);

        private static Material swordMat, trailMat;
        private static float swordTipDistance = 1.3f;

        [MenuItem("Tools/Player & Camera/6 - Add Golem Techniques (sword + abilities)", priority = 6)]
        public static void Setup()
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(MoonMeshPrefab) == null || AssetDatabase.LoadAssetAtPath<AnimationClip>(PackAnims + "/slash1.anim") == null)
            {
                Debug.LogError("[Golem Combat] Import \"Fantasy Moon sword\" (Hovl Studio) and \"Free Sword Animation\" (EEJANAI Team) from the Package Manager (My Assets) first.");
                return;
            }
            EffectsFactory.CreateMaterials();
            EffectsFactory.EnsureFolder(Gen);
            EffectsFactory.EnsureFolder(Root + "/Prefabs");
            EffectsFactory.EnsureFolder(AnimOut);
            MakeReadable(MoonFolder + "/Models/MoonSword.fbx");
            MakeReadable(PackFolder + "/FreeSwordAnimations/Models/SwordSample/Sword.obj");
            CreateMaterials();
            CreateClips();

            HandGrip grip = ComputeHandGrip(out float golemHeight);
            GameObject swordPrefab = BuildSwordPrefab(Mathf.Clamp(golemHeight * 0.85f, 1.2f, 2.3f));
            AssetDatabase.DeleteAsset(OldSwordPrefabPath);
            AssetDatabase.DeleteAsset(Gen + "/CrystalBlade.asset");

            PlayerCameraSetup.BuildAnimatorController();
            PatchPlayer(swordPrefab, grip);
            AssetDatabase.SaveAssets();
            Debug.Log("[Golem Combat] Moon sword and techniques installed on the PlayerSystem prefab.");
        }

        private static void MakeReadable(string path)
        {
            if (AssetImporter.GetAtPath(path) is ModelImporter mi && !mi.isReadable)
            {
                mi.isReadable = true;
                mi.SaveAndReimport();
            }
        }

        // ------------------------------------------------------------------
        private static void CreateMaterials()
        {
            // The Moon sword, green version: Hovl's textures + a recoloured albedo / emission (crystals in green)
            swordMat = Mat("M_MoonSword_Golem", Shader.Find("Universal Render Pipeline/Lit"));
            swordMat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Gen + "/MoonSword_Albedo_Green.png"));
            swordMat.SetColor("_BaseColor", Color.white);
            string normalPath = MoonFolder + "/Textures/MoonSword1_Normal.png";
            if (AssetImporter.GetAtPath(normalPath) is TextureImporter ti && ti.textureType != TextureImporterType.NormalMap)
            {
                ti.textureType = TextureImporterType.NormalMap;
                ti.SaveAndReimport();
            }
            swordMat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath));
            swordMat.EnableKeyword("_NORMALMAP");
            swordMat.SetTexture("_MetallicGlossMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MoonFolder + "/Textures/MoonSword1_MetallicSmoothness.png"));
            swordMat.EnableKeyword("_METALLICSPECGLOSSMAP");
            swordMat.SetFloat("_Smoothness", 0.9f);
            swordMat.SetTexture("_OcclusionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(MoonFolder + "/Textures/MoonSword1_AO.png"));
            swordMat.EnableKeyword("_OCCLUSIONMAP");
            swordMat.SetTexture("_EmissionMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Gen + "/MoonSword_Emission_Green.png"));
            swordMat.SetColor("_EmissionColor", new Color(2.2f, 2.2f, 2.2f));
            swordMat.EnableKeyword("_EMISSION");
            swordMat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            trailMat = Mat("M_SwordTrail", Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            trailMat.SetTexture("_BaseMap", EffectsFactory.SoftParticleTexture());
            trailMat.SetColor("_BaseColor", Color.white);
            trailMat.SetFloat("_Surface", 1f);
            trailMat.SetFloat("_Blend", 2f);
            trailMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            trailMat.SetFloat("_DstBlend", (float)BlendMode.One);
            trailMat.SetFloat("_ZWrite", 0f);
            trailMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            trailMat.renderQueue = (int)RenderQueue.Transparent;
            foreach (Material m in new[] { swordMat, trailMat }) EditorUtility.SetDirty(m);
        }

        private static Material Mat(string name, Shader shader)
        {
            string path = $"{Gen}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
            else if (m.shader != shader) m.shader = shader;
            return m;
        }

        // ------------------------------------------------------------------
        // Animations: copies of the pack's clips, set up for the golem
        // ------------------------------------------------------------------
        private static void CreateClips()
        {
            MakeClip("slash7", "Golem_Fracture", false);       // heavy diagonal slash down into the ground
            MakeClip("slash2", "Golem_Whirlwind", false);      // full 360 degree spinning slash
            MakeClip("battle stance", "Golem_UltCharge", true); // guard stance while the crystals charge
            MakeClip("slash9", "Golem_UltSlam", false);        // leap, aerial flip and slam
        }

        private static void MakeClip(string source, string name, bool loop)
        {
            var src = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{PackAnims}/{source}.anim");
            if (src == null) { Debug.LogWarning($"[Golem Combat] Missing clip {source}"); return; }
            AnimationClip clip = Object.Instantiate(src);
            clip.name = name;
            // the pack animates its own sword object: not needed on the golem
            foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                if (b.type == typeof(Transform)) AnimationUtility.SetEditorCurve(clip, b, null);
            AnimationClipSettings st = AnimationUtility.GetAnimationClipSettings(clip);
            st.loopTime = loop;
            st.loopBlendOrientation = true;   // body turns stay in the pose (spins are visible)
            st.keepOriginalOrientation = true;
            st.loopBlendPositionY = true;     // jumps stay in the pose
            st.keepOriginalPositionY = true;
            st.loopBlendPositionXZ = false;   // forward lunges become root motion, ignored: the golem stays in place
            st.keepOriginalPositionXZ = false;
            AnimationUtility.SetAnimationClipSettings(clip, st);

            string path = $"{AnimOut}/{name}.anim";
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing != null)
            {
                EditorUtility.CopySerialized(clip, existing);
                existing.name = name;
                EditorUtility.SetDirty(existing);
                Object.DestroyImmediate(clip);
            }
            else AssetDatabase.CreateAsset(clip, path);
        }

        // ------------------------------------------------------------------
        // Sword shape analysis: blade axis, edge axis, grip point (in mesh space)
        // ------------------------------------------------------------------
        private struct SwordShape
        {
            public Vector3 Blade, Edge, Grip, End0, End1;
            public float Length, TipDistance;
        }

        private static SwordShape Analyse(Mesh mesh)
        {
            Vector3[] v = mesh.vertices;
            Bounds b = mesh.bounds;
            Vector3 size = b.size;
            int a = size.x >= size.y && size.x >= size.z ? 0 : (size.y >= size.z ? 1 : 2);
            int o1 = (a + 1) % 3, o2 = (a + 2) % 3;
            float min = b.min[a], max = b.max[a], len = Mathf.Max(0.0001f, max - min);
            const int bins = 48;
            var lo1 = Enumerable.Repeat(float.MaxValue, bins).ToArray(); var hi1 = Enumerable.Repeat(float.MinValue, bins).ToArray();
            var lo2 = Enumerable.Repeat(float.MaxValue, bins).ToArray(); var hi2 = Enumerable.Repeat(float.MinValue, bins).ToArray();
            foreach (Vector3 p in v)
            {
                int i = Mathf.Clamp((int)((p[a] - min) / len * bins), 0, bins - 1);
                lo1[i] = Mathf.Min(lo1[i], p[o1]); hi1[i] = Mathf.Max(hi1[i], p[o1]);
                lo2[i] = Mathf.Min(lo2[i], p[o2]); hi2[i] = Mathf.Max(hi2[i], p[o2]);
            }
            float W(int i) => hi1[i] < lo1[i] ? 0f : Mathf.Max(hi1[i] - lo1[i], hi2[i] - lo2[i]);
            int guard = 0;
            for (int i = 1; i < bins; i++) if (W(i) > W(guard)) guard = i;
            float guardPos = min + (guard + 0.5f) / bins * len;
            bool handleAtMin;
            if (guard > bins * 0.3f && guard < bins * 0.7f)
            {
                // no clear guard near an end: the handle is the narrower end
                float w0 = 0f, w1 = 0f;
                for (int i = 0; i < bins / 6; i++) { w0 += W(i); w1 += W(bins - 1 - i); }
                handleAtMin = w0 < w1;
                guardPos = handleAtMin ? min + len * 0.22f : max - len * 0.22f;
            }
            else handleAtMin = guardPos - min < max - guardPos;
            float pommel = handleAtMin ? min : max, tip = handleAtMin ? max : min;
            float gripAlong = Mathf.Lerp(guardPos, pommel, 0.42f);

            // centre of the handle cross-section, and the edge axis measured on the blade only
            Vector3 gripCentre = Vector3.zero; int n = 0;
            float bladeStart = Mathf.Lerp(guardPos, tip, 0.15f);
            float e1Lo = float.MaxValue, e1Hi = float.MinValue, e2Lo = float.MaxValue, e2Hi = float.MinValue;
            foreach (Vector3 p in v)
            {
                float t = p[a];
                bool inHandle = handleAtMin ? t < guardPos && t > pommel : t > guardPos && t < pommel;
                if (inHandle) { gripCentre += p; n++; }
                bool inBlade = handleAtMin ? t > bladeStart : t < bladeStart;
                if (inBlade) { e1Lo = Mathf.Min(e1Lo, p[o1]); e1Hi = Mathf.Max(e1Hi, p[o1]); e2Lo = Mathf.Min(e2Lo, p[o2]); e2Hi = Mathf.Max(e2Hi, p[o2]); }
            }
            gripCentre = n > 0 ? gripCentre / n : b.center;
            gripCentre[a] = gripAlong;

            var shape = new SwordShape();
            shape.Blade = Vector3.zero; shape.Blade[a] = handleAtMin ? 1f : -1f;
            shape.Edge = Vector3.zero; shape.Edge[(e1Hi - e1Lo) >= (e2Hi - e2Lo) ? o1 : o2] = 1f;
            shape.Grip = gripCentre;
            shape.Length = len;
            shape.TipDistance = Mathf.Abs(tip - gripAlong);
            shape.End0 = gripCentre; shape.End0[a] = min;
            shape.End1 = gripCentre; shape.End1[a] = max;
            return shape;
        }

        // ------------------------------------------------------------------
        // The sword prefab: origin = centre of the grip, blade along +Y, edges along X, flat faces along Z
        // ------------------------------------------------------------------
        private static GameObject BuildSwordPrefab(float length)
        {
            Mesh mesh = AssetDatabase.LoadAssetAtPath<GameObject>(MoonMeshPrefab).GetComponentInChildren<MeshFilter>().sharedMesh;
            SwordShape sh = Analyse(mesh);
            float s = length / sh.Length;
            swordTipDistance = sh.TipDistance * s;

            var root = new GameObject("MoonGreatsword");
            var visual = new GameObject("Visual").transform;
            visual.SetParent(root.transform, false);
            Quaternion meshFrame = Quaternion.LookRotation(Vector3.Cross(sh.Edge, sh.Blade), sh.Blade);
            Quaternion r = Quaternion.Inverse(meshFrame);
            visual.localRotation = r;
            visual.localScale = Vector3.one * s;
            visual.localPosition = -(r * (sh.Grip * s));
            visual.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = visual.gameObject.AddComponent<MeshRenderer>();
            mr.sharedMaterial = swordMat;
            mr.shadowCastingMode = ShadowCastingMode.On;

            // Trail on the upper half of the blade
            var tip = new GameObject("TrailPoint");
            tip.transform.SetParent(root.transform, false);
            tip.transform.localPosition = new Vector3(0f, sh.TipDistance * s * 0.75f, 0f);
            var trail = tip.AddComponent<TrailRenderer>();
            trail.sharedMaterial = trailMat;
            trail.time = 0.2f;
            trail.minVertexDistance = 0.04f;
            float w = sh.TipDistance * s * 0.55f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, w), new Keyframe(1f, 0f));
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(new Color(0.7f, 1f, 0.8f), 0f), new GradientColorKey(new Color(0.2f, 1f, 0.5f), 1f) },
                      new[] { new GradientAlphaKey(0.75f, 0f), new GradientAlphaKey(0f, 1f) });
            trail.colorGradient = g;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.emitting = false;

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, SwordPrefabPath);
            Object.DestroyImmediate(root);
            return prefab;
        }

        // ------------------------------------------------------------------
        // Sword on the back: hilt over the right shoulder, blade down to the left hip,
        // laid flat just behind the surface of the golem's back (measured on its mesh)
        // ------------------------------------------------------------------
        private static void PlaceOnBack(Transform anchor, Transform model, Animator animator)
        {
            Vector3 fwd = Vector3.ProjectOnPlane(model.forward, Vector3.up).normalized;
            Vector3 up = Vector3.up;
            Vector3 right = Vector3.Cross(up, fwd);
            Transform chest = anchor.parent;
            Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine);
            Transform shoulderR = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
            Transform foot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            float h = Mathf.Max(0.5f, (head.position.y - foot.position.y) * 1.12f);
            Vector3 centre = spine != null ? spine.position : chest.position; // body centre line

            // grip just above the right shoulder blade, blade going down towards the left hip
            Vector3 bladeDir = (-up * 0.93f - right * 0.36f).normalized;
            Vector3 grip = new Vector3(centre.x, shoulderR.position.y + 0.04f * h, centre.z) + right * 0.11f * h;

            // Back surface: for points along the blade, the furthest-back vertex of the body around that point
            var smrs = model.GetComponentsInChildren<SkinnedMeshRenderer>();
            var verts = new List<Vector3>();
            foreach (SkinnedMeshRenderer smr in smrs)
            {
                var baked = new Mesh();
                smr.BakeMesh(baked, true);
                Matrix4x4 m = Matrix4x4.TRS(smr.transform.position, smr.transform.rotation, Vector3.one);
                foreach (Vector3 v in baked.vertices) verts.Add(m.MultiplyPoint3x4(v));
                Object.DestroyImmediate(baked);
            }
            float backDepth = -0.12f * h; // fallback (depth along fwd, from the centre line; negative = behind)
            if (verts.Count > 0)
            {
                float radius = 0.07f * h;
                float deepest = 0f;
                bool any = false;
                for (int i = 0; i <= 12; i++)
                {
                    Vector3 sample = grip + bladeDir * (swordTipDistance * 0.85f * i / 12f);
                    foreach (Vector3 v in verts)
                    {
                        Vector3 d = v - sample;
                        float side = Vector3.Dot(d, right), vertical = d.y;
                        if (side * side + vertical * vertical > radius * radius) continue;
                        float depth = Vector3.Dot(v - centre, fwd);
                        if (depth > 0f) continue; // front of the body
                        if (!any || depth < deepest) { deepest = depth; any = true; }
                    }
                }
                if (any) backDepth = deepest - 0.035f * h; // a little gap for the blade thickness
            }
            Vector3 pos = grip + fwd * (Vector3.Dot(centre - grip, fwd) + backDepth);
            anchor.SetPositionAndRotation(pos, Quaternion.LookRotation(-fwd, bladeDir)); // sword +Y (blade) goes down-left, flat against the back
        }

        // ------------------------------------------------------------------
        // Hand anchor copied from the animation pack's own character
        // ------------------------------------------------------------------
        private struct HandGrip { public Vector3 LocalPosition; public Quaternion LocalRotation; public bool Valid; }

        private static void PoseTPose(Animator animator)
        {
            var map = new Dictionary<string, SkeletonBone>();
            foreach (SkeletonBone sb in animator.avatar.humanDescription.skeleton) map[sb.name] = sb;
            foreach (Transform t in animator.GetComponentsInChildren<Transform>(true))
            {
                if (t == animator.transform || !map.TryGetValue(t.name, out SkeletonBone sb)) continue;
                t.localPosition = sb.position;
                t.localRotation = sb.rotation;
            }
        }

        private static HandGrip ComputeHandGrip(out float golemHeight)
        {
            golemHeight = 1.9f;
            var result = new HandGrip();

            // 1. The pack's character in T-pose, holding its sword as in every clip
            GameObject bot = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PackBot));
            Vector3 bladeW, edgeW, offsetW;
            float botArm;
            try
            {
                bot.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Animator ba = bot.GetComponent<Animator>();
                PoseTPose(ba);
                Transform hand = ba.GetBoneTransform(HumanBodyBones.RightHand);
                Transform middle = ba.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                Transform lower = ba.GetBoneTransform(HumanBodyBones.RightLowerArm);
                botArm = Vector3.Distance(hand.position, lower.position);

                Vector3 lp = Vector3.zero; Quaternion lr = Quaternion.identity;
                var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(PackAnims + "/slash1.anim");
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip))
                {
                    if (b.type != typeof(Transform) || !b.path.EndsWith("/Sword")) continue;
                    float val = AnimationUtility.GetEditorCurve(clip, b).Evaluate(0f);
                    switch (b.propertyName)
                    {
                        case "m_LocalPosition.x": lp.x = val; break;
                        case "m_LocalPosition.y": lp.y = val; break;
                        case "m_LocalPosition.z": lp.z = val; break;
                        case "m_LocalRotation.x": lr.x = val; break;
                        case "m_LocalRotation.y": lr.y = val; break;
                        case "m_LocalRotation.z": lr.z = val; break;
                        case "m_LocalRotation.w": lr.w = val; break;
                    }
                }
                lr = Quaternion.Normalize(lr);
                GameObject packSword = AssetDatabase.LoadAssetAtPath<GameObject>(PackSword);
                MeshFilter mf = packSword.GetComponentInChildren<MeshFilter>();
                SwordShape sh = Analyse(mf.sharedMesh);
                Matrix4x4 meshToHand = Matrix4x4.TRS(lp, lr, Vector3.one) * (packSword.transform.worldToLocalMatrix * mf.transform.localToWorldMatrix);
                Matrix4x4 meshToWorld = hand.localToWorldMatrix * meshToHand;

                Vector3 palm = Vector3.Lerp(hand.position, middle != null ? middle.position : hand.position, 0.5f);
                Vector3 end0 = meshToWorld.MultiplyPoint3x4(sh.End0), end1 = meshToWorld.MultiplyPoint3x4(sh.End1);
                Vector3 axis = (end1 - end0).normalized;
                Vector3 gripW = end0 + axis * Vector3.Dot(palm - end0, axis); // point of the blade axis inside the fist
                bladeW = (Vector3.Distance(end1, palm) > Vector3.Distance(end0, palm) ? axis : -axis);
                edgeW = Vector3.ProjectOnPlane(meshToWorld.MultiplyVector(sh.Edge), bladeW).normalized;
                offsetW = gripW - palm;
            }
            finally { Object.DestroyImmediate(bot); }

            // 2. The golem in T-pose: same grip in world space, then expressed in its hand bone
            GameObject golem = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                Transform model = golem.transform.Find("Player/Model");
                Animator ga = model.GetComponent<Animator>();
                PoseTPose(ga);
                Transform hand = ga.GetBoneTransform(HumanBodyBones.RightHand);
                Transform middle = ga.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                Transform lower = ga.GetBoneTransform(HumanBodyBones.RightLowerArm);
                Transform head = ga.GetBoneTransform(HumanBodyBones.Head);
                Transform foot = ga.GetBoneTransform(HumanBodyBones.LeftFoot);
                golemHeight = (head.position.y - foot.position.y) * 1.12f;
                float ratio = Vector3.Distance(hand.position, lower.position) / Mathf.Max(0.01f, botArm);
                Vector3 palm = Vector3.Lerp(hand.position, middle != null ? middle.position : hand.position, 0.5f);
                // the model may face another way than +Z: turn the pack's world directions with it
                Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(model.forward, Vector3.up).normalized, Vector3.up);
                Vector3 blade = facing * bladeW, edge = facing * edgeW;
                Quaternion world = Quaternion.LookRotation(Vector3.Cross(edge, blade), blade);
                result.LocalRotation = Quaternion.Inverse(hand.rotation) * world;
                result.LocalPosition = hand.InverseTransformPoint(palm + facing * offsetW * ratio);
                result.Valid = true;
            }
            finally { PrefabUtility.UnloadPrefabContents(golem); }
            return result;
        }

        // ------------------------------------------------------------------
        private static void PatchPlayer(GameObject swordPrefab, HandGrip grip)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PlayerPrefab);
            try
            {
                Transform player = root.transform.Find("Player");
                Transform model = player.Find("Model");
                Animator animator = model.GetComponent<Animator>();
                Transform cam = root.transform.Find("Main Camera");

                // Remove a previous install (menu can be run again)
                foreach (string n in new[] { "SwordHandAnchor", "SwordBackAnchor", "AbilityFX" })
                    foreach (Transform t in root.GetComponentsInChildren<Transform>(true).Where(t => t.name == n).ToList())
                        Object.DestroyImmediate(t.gameObject);
                Transform oldHud = root.transform.Find("AbilityHUD");
                if (oldHud != null) Object.DestroyImmediate(oldHud.gameObject);

                // ---------- Anchors from the bind pose ----------
                Transform hand = animator.GetBoneTransform(HumanBodyBones.RightHand);
                Transform chest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
                if (chest == null) chest = animator.GetBoneTransform(HumanBodyBones.Chest);
                if (chest == null) chest = animator.GetBoneTransform(HumanBodyBones.Spine);
                Transform middle = animator.GetBoneTransform(HumanBodyBones.RightMiddleProximal);
                Transform thumb = animator.GetBoneTransform(HumanBodyBones.RightThumbProximal);
                Transform lowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
                float scale = model.lossyScale.y;

                var handAnchor = new GameObject("SwordHandAnchor").transform;
                handAnchor.SetParent(hand, false);
                if (grip.Valid)
                {
                    handAnchor.localPosition = grip.LocalPosition;
                    handAnchor.localRotation = grip.LocalRotation;
                }
                else
                {
                    Vector3 fingers = middle != null ? (middle.position - hand.position).normalized : (hand.position - lowerArm.position).normalized;
                    Vector3 bladeDir = thumb != null ? Vector3.ProjectOnPlane(thumb.position - hand.position, fingers).normalized : model.forward;
                    Vector3 palm = Vector3.Cross(fingers, bladeDir).normalized;
                    handAnchor.SetPositionAndRotation(hand.position + fingers * 0.08f * scale, Quaternion.LookRotation(palm, bladeDir));
                }

                var backAnchor = new GameObject("SwordBackAnchor").transform;
                backAnchor.SetParent(chest, false);
                PlaceOnBack(backAnchor, model, animator);

                var sword = (GameObject)PrefabUtility.InstantiatePrefab(swordPrefab, backAnchor);
                sword.transform.localPosition = Vector3.zero;
                sword.transform.localRotation = Quaternion.identity;
                Vector3 ls = backAnchor.lossyScale;
                sword.transform.localScale = new Vector3(1f / ls.x, 1f / ls.y, 1f / ls.z);

                // ---------- CrystalSword ----------
                CrystalSword cs = player.GetComponent<CrystalSword>();
                if (cs == null) cs = player.gameObject.AddComponent<CrystalSword>();
                var so = new SerializedObject(cs);
                so.FindProperty("sword").objectReferenceValue = sword.transform;
                so.FindProperty("backAnchor").objectReferenceValue = backAnchor;
                so.FindProperty("handAnchor").objectReferenceValue = handAnchor;
                Renderer[] crystalRenderers = sword.GetComponentsInChildren<MeshRenderer>().Where(r => r.sharedMaterial == swordMat).Cast<Renderer>().ToArray();
                SetArray(so.FindProperty("crystalRenderers"), crystalRenderers);
                so.FindProperty("trail").objectReferenceValue = sword.GetComponentInChildren<TrailRenderer>();
                so.FindProperty("sheatheDelay").floatValue = 1.2f;
                so.ApplyModifiedPropertiesWithoutUndo();

                // ---------- GolemAbilities ----------
                GolemAbilities ga = player.GetComponent<GolemAbilities>();
                if (ga == null) ga = player.gameObject.AddComponent<GolemAbilities>();
                var gso = new SerializedObject(ga);
                gso.FindProperty("input").objectReferenceValue = player.GetComponent<PlayerInputReader>();
                gso.FindProperty("controller").objectReferenceValue = player.GetComponent<PlayerController>();
                gso.FindProperty("animator").objectReferenceValue = animator;
                gso.FindProperty("sword").objectReferenceValue = cs;
                if (cam != null) gso.FindProperty("cameraTransform").objectReferenceValue = cam;
                SetArray(gso.FindProperty("golemRenderers"), model.GetComponentsInChildren<SkinnedMeshRenderer>().Cast<Renderer>().ToArray());
                // timings matched to the "Free Sword Animation" clips
                gso.FindProperty("fractureHitDelay").floatValue = 0.52f;
                gso.FindProperty("fractureDuration").floatValue = 1.1f;
                gso.FindProperty("whirlwindHitDelay").floatValue = 0.5f;
                gso.FindProperty("whirlwindDuration").floatValue = 0.95f;
                gso.FindProperty("ultimateImpactDelay").floatValue = 1.17f;
                gso.FindProperty("ultimateDuration").floatValue = 2.3f;
                gso.ApplyModifiedPropertiesWithoutUndo();

                // ---------- Stylized technique effects (crystals, slashes, ground effects, particles) ----------
                GolemVfxSetup.Install(root.transform, player, ga);

                // ---------- HUD ----------
                var hud = new GameObject("AbilityHUD").AddComponent<AbilityHUD>();
                hud.transform.SetParent(root.transform, false);
                var hso = new SerializedObject(hud);
                hso.FindProperty("abilities").objectReferenceValue = ga;
                hso.ApplyModifiedPropertiesWithoutUndo();

                PrefabUtility.SaveAsPrefabAsset(root, PlayerPrefab);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SetArray(SerializedProperty prop, Object[] values)
        {
            prop.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }
    }
}
