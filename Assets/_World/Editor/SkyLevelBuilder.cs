using System.Collections.Generic;
using System.Linq;
using FinalProject.PlayerCamera;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Menu "Tools > Forest Level > Build Sky Level (Level 2)": builds the second level,
    /// THE ISLES OF AZUR'THAL - floating islands at twilight above a sea of clouds.
    ///
    ///  A. Moonwell Isle   - arrival portal, glowing moonwell with a light column, rune pillars,
    ///                       a glowing stream that falls off the island as a waterfall.
    ///  B. Glowcap Grove   - giant glowing mushrooms, coloured trees, fireflies, butterflies.
    ///  C. Ley Nexus       - small island reached with moving platforms; its rune pedestal
    ///                       assembles the second bridge.
    ///  D. Azur Spire      - a tall arcane tower with a spiral ramp of floating slabs; on top,
    ///                       the Heart of the Spire: awakening it ends the game.
    ///  + distant floating islands that bob slowly, ley lines of energy between the isles,
    ///    custom twilight sky (aurora, moon, stars), sea of clouds, bloom post-processing.
    /// Falling into the void sends the golem back to the nearest island (WaterRespawn reused).
    /// </summary>
    public static class SkyLevelBuilder
    {
        public const string ScenePath = "Assets/_World/Scenes/SkyLevel.unity";
        private const string PlayerPrefab = "Assets/_PlayerCamera/Prefabs/PlayerSystem.prefab";
        private const string Nature = "Assets/Idyllic Fantasy Nature/";
        private const string Tex = Nature + "Textures/";

        private static Material grass, cliff, spireStone, arcaneGlow, moonWater, stem, runeTile;
        private static Material capCyan, capViolet, capTeal, waterfallMat, streamMat, columnMat, leyMat, beamMat, cloudMat, skyMat, heartMat;
        private static System.Random rng;
        // Paths the player uses (moving platforms, bridges): no floating rock may come close to them
        private static readonly List<(Vector3 a, Vector3 b, float radius)> keepOut = new();

        private class Isle
        {
            public string Name;
            public Vector3 Centre;
            public float Radius;
            public IslandMeshFactory.Shape Shape;
            public GameObject Go;
            public MeshCollider Collider;
            public readonly List<(Vector2 c, float r)> Clear = new();
        }

        [MenuItem("Tools/Forest Level/Build Sky Level (Level 2)", priority = 3)]
        public static void Build()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                rng = new System.Random(777);
                keepOut.Clear();
                Progress("Materials", 0.05f);
                EffectsFactory.CreateMaterials();
                if (AssetDatabase.LoadAssetAtPath<GameObject>(StructureBuilder.PrefabFolder + "/SanctuaryPillar_Rune.prefab") == null)
                    StructureBuilder.CreatePrefabs();
                CreateMaterials();

                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                    Object.DestroyImmediate(cam.gameObject);

                Progress("Sky, light and fog", 0.1f);
                SetupLighting();

                Progress("Floating islands", 0.2f);
                Transform islandsRoot = new GameObject("Islands").transform;
                Isle a = MakeIsle(islandsRoot, "A_MoonwellIsle", new Vector3(0f, 0f, 0f), 18f, 26f, 11, 0.35f);
                Isle b = MakeIsle(islandsRoot, "B_GlowcapGrove", new Vector3(0f, 3f, 46f), 14f, 20f, 23, 0.5f);
                Isle c = MakeIsle(islandsRoot, "C_LeyNexus", new Vector3(40f, 7f, 58f), 8f, 14f, 37, 0.25f);
                Isle d = MakeIsle(islandsRoot, "D_AzurSpire", new Vector3(22f, 12f, 100f), 20f, 34f, 41, 0.35f);
                Physics.SyncTransforms();

                Transform level = new GameObject("Level").transform;
                Transform decor = new GameObject("Decor").transform;

                Progress("Moonwell Isle", 0.3f);
                Portal arrival = PortalFactory.Build(level, Ground(a, 0f, -11f), Quaternion.identity, "", "", "", startActive: true);
                a.Clear.Add((new Vector2(0f, -11f), 5f));
                a.Clear.Add((new Vector2(0f, -4.5f), 3f)); // spawn point
                Vector3 moonwell = BuildMoonwell(level, a);

                Progress("Rune bridges and platforms", 0.4f);
                Transform gameplay = new GameObject("Gameplay").transform;
                gameplay.SetParent(level, false);
                Vector3 bridge1Start = EdgePoint(a, b, 1.6f), bridge1End = EdgePoint(b, a, 1.6f);
                RuneBridge bridge1 = BuildBridge(gameplay, "RuneBridge_1", bridge1Start, bridge1End);
                keepOut.Add((bridge1Start, bridge1End, 6f));
                ClearLine(a, bridge1Start, a.Centre, 3f); ClearLine(b, bridge1End, b.Centre, 3f);
                RunePedestal pedestal1 = BuildPedestal(gameplay, "RunePedestal_1", bridge1Start + Right(bridge1Start, bridge1End) * 3.2f - Dir(a, b) * 1.5f, a);
                UnityEventTools.AddVoidPersistentListener(pedestal1.onActivated, bridge1.Build);

                BuildPlatforms(gameplay, b, c);

                Vector3 bridge2Start = EdgePoint(c, d, 1.4f), bridge2End = EdgePoint(d, c, 1.6f);
                RuneBridge bridge2 = BuildBridge(gameplay, "RuneBridge_2", bridge2Start, bridge2End);
                keepOut.Add((bridge2Start, bridge2End, 6f));
                ClearLine(d, bridge2End, d.Centre, 3f);
                RunePedestal pedestal2 = BuildPedestal(gameplay, "RunePedestal_2", Ground(c, c.Centre.x, c.Centre.z), c);
                UnityEventTools.AddVoidPersistentListener(pedestal2.onActivated, bridge2.Build);
                BuildNexusObelisks(level, c);

                Progress("Azur Spire", 0.55f);
                Vector3 towerBase = Ground(d, d.Centre.x - 1f, d.Centre.z + 4f);
                d.Clear.Add((new Vector2(towerBase.x, towerBase.z), 12.5f));
                Vector3 summit = BuildSpire(level, d, towerBase, bridge2End, out Vector3 summitSpawn);
                AwakenCrystal heart = BuildHeart(level, summit + Vector3.up * 0.9f, out Light heartLight);

                Progress("Glowcap mushrooms, trees and flowers", 0.65f);
                BuildMushrooms(decor, b);
                Vegetation(decor, a, trees: 10, bushes: 8, grassCount: 70, flowers: 30, rocks: 8, palette: new[] { "WillowTree_01_Purple", "WillowTree_03_Blue", "BlossomTree_02", "BlossomTree_04", "WillowTree_02_Pink" });
                Vegetation(decor, b, trees: 6, bushes: 5, grassCount: 45, flowers: 20, rocks: 5, palette: new[] { "BroadleafTree_02_Blue", "BroadleafTree_04_Purple", "WillowTree_04_Blue" });
                Vegetation(decor, c, trees: 1, bushes: 3, grassCount: 15, flowers: 8, rocks: 4, palette: new[] { "BroadleafTree_01_Purple" });
                Vegetation(decor, d, trees: 10, bushes: 6, grassCount: 65, flowers: 25, rocks: 8, palette: new[] { "BlossomTree_01", "BlossomTree_03", "WillowTree_05_Purple", "BroadleafTree_03_Purple", "WillowTree_01_Blue" });

                Progress("Distant islands, waterfalls and ley lines", 0.75f);
                List<Vector3> distantAnchors = BuildDistantIsles(decor);
                var leyLines = new List<LineRenderer>
                {
                    LeyLine(decor, summit + Vector3.up * 3f, moonwell + Vector3.up * 2f, 30f),
                    LeyLine(decor, summit + Vector3.up * 3f, Ground(c, c.Centre.x, c.Centre.z) + Vector3.up * 6f, 18f),
                };
                foreach (Vector3 anchor in distantAnchors.Take(4)) leyLines.Add(LeyLine(decor, summit + Vector3.up * 3f, anchor, 35f));
                BuildCloudSea(decor);
                BuildFloatingDebris(decor, new[] { a, b, c, d });

                Progress("Finale, player and effects", 0.85f);
                SetupFinale(level, heart, heartLight, summit, leyLines);
                SetupVoidRespawn(level, new[] { Ground(a, 0f, -4.5f), Ground(b, b.Centre.x, b.Centre.z - 3f), Ground(c, c.Centre.x - 2f, c.Centre.z), bridge2End + Dir(d, c) * -3f + Vector3.up * 0.3f });
                Transform player = SetupPlayer(Ground(a, 0f, -4.5f));
                ForestLevelBuilder.SetupNatureControllers(decor, player);
                SetupShortcuts(player, new[]
                {
                    Ground(a, 0f, -4.5f), Ground(b, b.Centre.x, b.Centre.z - 4f), Ground(c, c.Centre.x - 2.5f, c.Centre.z),
                    bridge2End - Dir(c, d) * -2.5f + Vector3.up * 0.3f, summitSpawn
                }, new[] { 0f, 0f, 0f, 0f, 0f });
                AddBloom(1.25f, 0.95f, extraGrade: true);
                AmbientParticles(decor, new[] { a, b, d });

                EffectsFactory.EnsureFolder("Assets/_World/Scenes");
                EditorSceneManager.SaveScene(scene, ScenePath);
                AddSceneToBuild(ScenePath);
                Debug.Log($"[Sky Level] Level built and saved at {ScenePath}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        // ==================================================================
        // Materials
        // ==================================================================
        private static void CreateMaterials()
        {
            EffectsFactory.EnsureFolder(IslandMeshFactory.Folder);
            grass = EffectsFactory.Lit("Sky_IslandGrass", Tex + "Ground/Grass/Grass_Albedo.png", Tex + "Ground/Grass/Grass_Normal.png", new Color(0.72f, 0.86f, 0.78f), 0.1f);
            cliff = EffectsFactory.Lit("Sky_IslandCliff", Tex + "Cliff/Cliff_Albedo.png", Tex + "Cliff/Cliff_Normal.png", new Color(0.78f, 0.72f, 0.9f), 0.12f);
            spireStone = EffectsFactory.Lit("Sky_SpireStone", Tex + "Ground/Cobblestone/Cobblestone_Albedo.png", Tex + "Ground/Cobblestone/Cobblestone_Normal.png", new Color(0.8f, 0.76f, 0.95f), 0.2f);
            stem = EffectsFactory.Lit("Sky_MushroomStem", Tex + "Ground/Sand/Sand_Albedo.png", null, new Color(0.92f, 0.88f, 0.85f), 0.25f);

            arcaneGlow = Emissive("Sky_ArcaneGlow", new Color(0.12f, 0.08f, 0.22f), new Color(1.3f, 0.5f, 3.4f));
            runeTile = Emissive("Sky_RuneTile", new Color(0.55f, 0.5f, 0.72f), new Color(0.05f, 0.025f, 0.14f), Tex + "Ground/Rock/Rock_Albedo.png");
            moonWater = Emissive("Sky_MoonWater", new Color(0.05f, 0.22f, 0.28f), new Color(0.15f, 1.0f, 1.2f));
            moonWater.SetFloat("_Smoothness", 0.95f);
            capCyan = Emissive("Sky_CapCyan", new Color(0.15f, 0.5f, 0.6f), new Color(0.2f, 1.8f, 2.2f));
            capViolet = Emissive("Sky_CapViolet", new Color(0.4f, 0.2f, 0.6f), new Color(1.6f, 0.5f, 2.6f));
            capTeal = Emissive("Sky_CapTeal", new Color(0.1f, 0.5f, 0.35f), new Color(0.3f, 2.2f, 1.2f));

            Shader flow = Shader.Find("FinalProject/EnergyFlow");
            waterfallMat = Flow("Sky_Waterfall", flow, new Color(0.25f, 1.4f, 1.9f), speed: -1.4f, tiling: 1f, streaks: 11f, widthFade: 1f, endFade: 0f, base_: 0.3f);
            streamMat = Flow("Sky_Stream", flow, new Color(0.2f, 1.2f, 1.6f), speed: -0.9f, tiling: 1f, streaks: 5f, widthFade: 1f, endFade: 0f, base_: 0.35f);
            columnMat = Flow("Sky_LightColumn", flow, new Color(0.3f, 1.2f, 1.6f), speed: -0.5f, tiling: 2f, streaks: 14f, widthFade: 0f, endFade: 0.45f, base_: 0.18f);
            leyMat = Flow("Sky_LeyLine", flow, new Color(1.1f, 0.45f, 2.8f), speed: -0.8f, tiling: 9f, streaks: 1f, widthFade: 1f, endFade: 0.04f, base_: 0.45f);
            leyMat.SetFloat("_FlowAlongU", 1f);
            beamMat = Flow("Sky_FinalBeam", flow, new Color(1.4f, 0.9f, 3f), speed: -1.2f, tiling: 3f, streaks: 18f, widthFade: 0f, endFade: 0.12f, base_: 0.45f);

            cloudMat = EffectsFactory.LoadOrCreate("Sky_CloudSea", Shader.Find("FinalProject/CloudSea"));
            skyMat = EffectsFactory.LoadOrCreate("Sky_TwilightSky", Shader.Find("FinalProject/TwilightSky"));
            heartMat = EffectsFactory.LoadOrCreate("Sky_HeartCrystal", Shader.Find("FinalProject/CrystalEnergy"));
            heartMat.SetColor("_BaseColor", new Color(0.12f, 0.05f, 0.25f));
            heartMat.SetColor("_EmissionColor", new Color(1.6f, 0.6f, 4f));
            foreach (Material m in new[] { cloudMat, skyMat, heartMat }) EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
        }

        private static Material Emissive(string name, Color baseColor, Color emission, string albedo = null)
        {
            Material m = EffectsFactory.Lit(name, albedo, null, baseColor, 0.4f);
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(m);
            return m;
        }

        private static Material Flow(string name, Shader shader, Color color, float speed, float tiling, float streaks, float widthFade, float endFade, float base_)
        {
            Material m = EffectsFactory.LoadOrCreate(name, shader);
            m.SetColor("_Color", color);
            m.SetFloat("_Speed", speed);
            m.SetFloat("_Tiling", tiling);
            m.SetFloat("_Streaks", streaks);
            m.SetFloat("_WidthFade", widthFade);
            m.SetFloat("_EndFade", endFade);
            m.SetFloat("_Base", base_);
            m.SetFloat("_FlowAlongU", 0f);
            EditorUtility.SetDirty(m);
            return m;
        }

        // ==================================================================
        // Lighting, sky, fog, post-processing
        // ==================================================================
        private static readonly Vector3 MoonDir = new Vector3(0.35f, 0.45f, 0.82f).normalized;

        private static void SetupLighting()
        {
            Light moon = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).FirstOrDefault(l => l.type == LightType.Directional);
            if (moon == null) moon = new GameObject("Moonlight").AddComponent<Light>();
            moon.name = "Moonlight";
            moon.type = LightType.Directional;
            moon.color = new Color(0.78f, 0.72f, 1f);
            moon.intensity = 1.35f;
            moon.shadows = LightShadows.Soft;
            moon.transform.rotation = Quaternion.LookRotation(-MoonDir);

            skyMat.SetVector("_MoonDir", MoonDir);
            RenderSettings.skybox = skyMat;
            RenderSettings.sun = moon;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.42f, 0.34f, 0.68f);
            RenderSettings.ambientEquatorColor = new Color(0.32f, 0.22f, 0.45f);
            RenderSettings.ambientGroundColor = new Color(0.12f, 0.08f, 0.2f);
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = new Color(0.33f, 0.22f, 0.48f);
            RenderSettings.fogDensity = 0.0042f;
        }

        /// <summary>Global URP Volume with Bloom (glowing crystals, runes, energy) - also used by the forest.</summary>
        public static void AddBloom(float intensity, float threshold, bool extraGrade = false)
        {
            EffectsFactory.EnsureFolder(EffectsFactory.Gen);
            string path = $"{EffectsFactory.Gen}/{(extraGrade ? "PP_SkyLevel" : "PP_Forest")}.asset";
            AssetDatabase.DeleteAsset(path);
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.intensity.Override(intensity);
            bloom.threshold.Override(threshold);
            bloom.scatter.Override(0.72f);
            if (extraGrade)
            {
                Tonemapping tone = profile.Add<Tonemapping>(true);
                tone.mode.Override(TonemappingMode.ACES);
                ColorAdjustments grade = profile.Add<ColorAdjustments>(true);
                grade.postExposure.Override(0.35f);
                grade.saturation.Override(12f);
                Vignette vignette = profile.Add<Vignette>(true);
                vignette.intensity.Override(0.28f);
            }
            foreach (VolumeComponent comp in profile.components) AssetDatabase.AddObjectToAsset(comp, profile);
            EditorUtility.SetDirty(profile);
            AssetDatabase.SaveAssets();

            var go = new GameObject("PostProcessVolume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = profile;

            foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
            {
                var data = cam.GetUniversalAdditionalCameraData();
                if (data != null) data.renderPostProcessing = true;
            }
        }

        // ==================================================================
        // Islands
        // ==================================================================
        private static Isle MakeIsle(Transform parent, string name, Vector3 centre, float radius, float depth, int seed, float bumps)
        {
            var isle = new Isle { Name = name, Centre = centre, Radius = radius };
            isle.Shape = IslandMeshFactory.Create(name, radius, depth, seed, bumps);
            var go = new GameObject("Isle_" + name);
            go.transform.SetParent(parent, false);
            go.transform.position = centre;
            go.AddComponent<MeshFilter>().sharedMesh = isle.Shape.Mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = new[] { grass, cliff };
            isle.Collider = go.AddComponent<MeshCollider>();
            isle.Collider.sharedMesh = isle.Shape.Mesh;
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
            isle.Go = go;
            return isle;
        }

        /// <summary>Point on the grass of an island (raycast on its own collider only).</summary>
        private static Vector3 Ground(Isle isle, float x, float z)
        {
            var ray = new Ray(new Vector3(x, isle.Centre.y + 40f, z), Vector3.down);
            if (isle.Collider.Raycast(ray, out RaycastHit hit, 120f)) return hit.point;
            return new Vector3(x, isle.Centre.y, z);
        }

        private static bool TryGround(Isle isle, float x, float z, out Vector3 point, out Vector3 normal)
        {
            var ray = new Ray(new Vector3(x, isle.Centre.y + 40f, z), Vector3.down);
            if (isle.Collider.Raycast(ray, out RaycastHit hit, 120f) && hit.normal.y > 0.5f)
            {
                point = hit.point; normal = hit.normal; return true;
            }
            point = Vector3.zero; normal = Vector3.up; return false;
        }

        private static Vector3 Dir(Isle from, Isle to)
        {
            Vector3 d = to.Centre - from.Centre;
            d.y = 0f;
            return d.normalized;
        }

        /// <summary>Point on the edge of "from" facing "to", "inset" metres inside the outline.</summary>
        private static Vector3 EdgePoint(Isle from, Isle to, float inset)
        {
            Vector3 dir = Dir(from, to);
            float angle = Mathf.Atan2(dir.z, dir.x);
            float r = from.Shape.EdgeRadius(angle) - inset;
            Vector3 p = from.Centre + dir * r;
            return Ground(from, p.x, p.z);
        }

        private static Vector3 Right(Vector3 a, Vector3 b)
        {
            Vector3 d = b - a; d.y = 0f;
            return Vector3.Cross(Vector3.up, d.normalized);
        }

        private static void ClearLine(Isle isle, Vector3 from, Vector3 to, float width)
        {
            for (float t = 0f; t <= 1f; t += 0.1f)
            {
                Vector3 p = Vector3.Lerp(from, to, t);
                isle.Clear.Add((new Vector2(p.x, p.z), width));
            }
        }

        private static bool IsClear(Isle isle, float x, float z, float margin)
        {
            foreach (var (c, r) in isle.Clear)
                if ((new Vector2(x, z) - c).sqrMagnitude < (r + margin) * (r + margin)) return false;
            return true;
        }

        private static IEnumerable<Vector3> Scatter(Isle isle, int count, float margin, float edgeInset, float minR01 = 0f)
        {
            int placed = 0, tries = 0;
            while (placed < count && tries < count * 40)
            {
                tries++;
                float ang = Rand(0f, Mathf.PI * 2f);
                float r = Mathf.Sqrt(Rand(minR01 * minR01, 1f)) * (isle.Shape.EdgeRadius(ang) - edgeInset);
                float x = isle.Centre.x + Mathf.Cos(ang) * r, z = isle.Centre.z + Mathf.Sin(ang) * r;
                if (!IsClear(isle, x, z, margin)) continue;
                if (!TryGround(isle, x, z, out Vector3 p, out _)) continue;
                placed++;
                yield return p;
            }
        }

        // ==================================================================
        // Moonwell Isle
        // ==================================================================
        private static Vector3 BuildMoonwell(Transform level, Isle a)
        {
            Transform root = new GameObject("Moonwell").transform;
            root.SetParent(level, false);
            Vector3 centre = Ground(a, 0f, 3f);
            root.position = centre;
            a.Clear.Add((new Vector2(0f, 3f), 10f));

            ProBuilderMesh basin = ShapeGenerator.GeneratePipe(PivotLocation.Center, 4.4f, 1.1f, 0.8f, 32, 1);
            PortalFactory.Finish(basin, "Basin", spireStone, root, new Vector3(0f, 0.35f, 0f));
            ProBuilderMesh floor = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 28, 3.7f, 0.5f, 0);
            PortalFactory.Finish(floor, "BasinFloor", EffectsFactory.DarkStone, root, new Vector3(0f, -0.1f, 0f));
            ProBuilderMesh water = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 28, 3.65f, 0.08f, 0);
            PortalFactory.Finish(water, "MoonWater", moonWater, root, new Vector3(0f, 0.62f, 0f), collider: false);

            // Column of light rising from the water
            GameObject column = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(column.GetComponent<Collider>());
            column.name = "LightColumn";
            column.transform.SetParent(root, false);
            column.transform.localPosition = new Vector3(0f, 0.6f + 22f, 0f);
            column.transform.localScale = new Vector3(3.2f, 22f, 3.2f);
            Renderer cr = column.GetComponent<Renderer>();
            cr.sharedMaterial = columnMat;
            cr.shadowCastingMode = ShadowCastingMode.Off;

            var lightGo = new GameObject("MoonwellLight");
            lightGo.transform.SetParent(root, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.5f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.4f, 1f, 1f);
            light.range = 18f;
            light.intensity = 5f;

            ParticleSystem motes = EffectsFactory.CrystalSparkles(root, new Color(0.5f, 1f, 1f));
            motes.transform.localPosition = new Vector3(0f, 0.7f, 0f);
            var mm = motes.main; mm.playOnAwake = true; mm.startLifetime = new ParticleSystem.MinMaxCurve(3f, 6f);
            var me = motes.emission; me.rateOverTime = 40f;
            var ms = motes.shape; ms.radius = 3f; ms.angle = 5f;

            // Ring of rune pillars (modular prefab from the forest, SKILL 1) with glowing runes
            // (no pillar to the north = bridge, east = stream, south = arrival portal)
            foreach (float ang in new[] { 35f, 145f, 215f, 270f, 325f })
            {
                Vector3 p = centre + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 8.5f;
                p = Ground(a, p.x, p.z);
                GameObject pillar = PlacePrefab(StructureBuilder.PrefabFolder + "/SanctuaryPillar_Rune.prefab", root, p);
                Transform rune = pillar != null ? pillar.transform.Find("Rune") : null;
                if (rune != null) rune.GetComponent<Renderer>().sharedMaterial = arcaneGlow;
            }

            // Glowing stream from the moonwell to the east edge, then the waterfall
            float edgeR = a.Shape.EdgeRadius(0.06f);
            var path = new List<Vector3>();
            for (float x = 4.6f; x <= edgeR - 0.2f; x += 0.8f)
                path.Add(Ground(a, a.Centre.x + x, a.Centre.z + 3f + Mathf.Sin(x * 0.35f) * 1.2f) + Vector3.up * 0.06f);
            Ribbon(root, "Stream", path, 1.5f, streamMat, worldTiling: 3f);
            a.Clear.Add((new Vector2(edgeR * 0.5f, 3f), 2f));
            for (int i = 0; i < path.Count; i += 2) a.Clear.Add((new Vector2(path[i].x, path[i].z), 1.6f));
            Vector3 lip = path[^1];
            Waterfall(level, lip, Vector3.right, 2.2f, 90f);
            return centre;
        }

        // ==================================================================
        // Waterfalls, streams and ley lines
        // ==================================================================
        private static void Waterfall(Transform parent, Vector3 lip, Vector3 outward, float width, float drop)
        {
            var root = new GameObject("Waterfall").transform;
            root.SetParent(parent, false);
            var pts = new List<Vector3>();
            const int seg = 30;
            for (int s = 0; s <= seg; s++)
            {
                float t = (float)s / seg;
                pts.Add(lip + outward * (3.5f * (1f - Mathf.Exp(-t * 6f))) + Vector3.down * (drop * t));
            }
            // Main sheet + a wider, fainter veil behind it
            FallingSheet(root, "Sheet", pts, outward, width, 1f);
            FallingSheet(root, "Veil", pts.Select(p => p + outward * 0.2f).ToList(), outward, width * 1.8f, 0.45f);

            ParticleSystem mist = EffectsFactory.CrystalSparkles(root, new Color(0.6f, 1f, 1f, 0.8f));
            mist.transform.position = lip + outward * 0.6f;
            var main = mist.main; main.playOnAwake = true; main.gravityModifier = 0.6f; main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 4f);
            var em = mist.emission; em.rateOverTime = 35f;
        }

        private static void FallingSheet(Transform parent, string name, List<Vector3> pts, Vector3 outward, float width, float brightness)
        {
            Vector3 side = Vector3.Cross(Vector3.up, outward).normalized;
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var tris = new List<int>();
            float length = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                if (i > 0) length += Vector3.Distance(pts[i], pts[i - 1]);
                float t = (float)i / (pts.Count - 1);
                float w = width * (1f + t * 0.9f) * 0.5f;
                verts.Add(pts[i] - side * w);
                verts.Add(pts[i] + side * w);
                float v = length / 7f;
                uvs.Add(new Vector2(0f, v)); uvs.Add(new Vector2(1f, v));
                float fade = Mathf.Clamp01(t * 25f) * (1f - Mathf.SmoothStep(0.45f, 1f, t)) * brightness;
                cols.Add(new Color(1f, 1f, 1f, fade)); cols.Add(new Color(1f, 1f, 1f, fade));
                if (i > 0)
                {
                    int b = i * 2;
                    tris.AddRange(new[] { b - 2, b - 1, b + 1, b - 2, b + 1, b });
                }
            }
            MeshObject(parent, name, verts, uvs, cols, tris, waterfallMat);
        }

        private static void Ribbon(Transform parent, string name, List<Vector3> pts, float width, Material mat, float worldTiling)
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var cols = new List<Color>();
            var tris = new List<int>();
            float length = 0f;
            for (int i = 0; i < pts.Count; i++)
            {
                Vector3 fwd = (i < pts.Count - 1 ? pts[i + 1] - pts[i] : pts[i] - pts[i - 1]).normalized;
                Vector3 side = Vector3.Cross(Vector3.up, fwd).normalized * (width * 0.5f);
                if (i > 0) length += Vector3.Distance(pts[i], pts[i - 1]);
                verts.Add(pts[i] - side); verts.Add(pts[i] + side);
                uvs.Add(new Vector2(0f, length / worldTiling)); uvs.Add(new Vector2(1f, length / worldTiling));
                float fade = Mathf.Clamp01(i / 2f);
                cols.Add(new Color(1f, 1f, 1f, fade)); cols.Add(new Color(1f, 1f, 1f, fade));
                if (i > 0)
                {
                    int b = i * 2;
                    tris.AddRange(new[] { b - 2, b - 1, b + 1, b - 2, b + 1, b });
                }
            }
            MeshObject(parent, name, verts, uvs, cols, tris, mat);
        }

        private static void MeshObject(Transform parent, string name, List<Vector3> verts, List<Vector2> uvs, List<Color> cols, List<int> tris, Material mat)
        {
            var mesh = new Mesh { name = name };
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            var go = new GameObject(name);
            go.transform.SetParent(parent, true);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
        }

        private static LineRenderer LeyLine(Transform parent, Vector3 a, Vector3 b, float arc)
        {
            var go = new GameObject("LeyLine");
            go.transform.SetParent(parent, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.sharedMaterial = leyMat;
            lr.useWorldSpace = true;
            lr.textureMode = LineTextureMode.Stretch;
            lr.widthMultiplier = 0.55f;
            lr.numCapVertices = 2;
            lr.shadowCastingMode = ShadowCastingMode.Off;
            const int n = 40;
            lr.positionCount = n;
            Vector3 ctrl = (a + b) * 0.5f + Vector3.up * arc;
            for (int i = 0; i < n; i++)
            {
                float t = i / (n - 1f);
                lr.SetPosition(i, (1 - t) * (1 - t) * a + 2 * (1 - t) * t * ctrl + t * t * b);
            }
            Color dim = new(0.35f, 0.35f, 0.35f, 1f);
            lr.startColor = dim; lr.endColor = dim;
            return lr;
        }

        // ==================================================================
        // Bridges, pedestals, platforms
        // ==================================================================
        private static RuneBridge BuildBridge(Transform parent, string name, Vector3 start, Vector3 end)
        {
            var root = new GameObject(name).transform;
            root.SetParent(parent, false);
            Vector3 dir = end - start;
            float len = new Vector2(dir.x, dir.z).magnitude;
            int count = Mathf.CeilToInt(len / 1.5f);
            var tiles = new List<Transform>();
            Quaternion slope = Quaternion.LookRotation(dir.normalized, Vector3.up);
            for (int i = 0; i <= count; i++)
            {
                float t = (float)i / count;
                Vector3 surface = Vector3.Lerp(start, end, t) + Vector3.up * 0.04f;
                Quaternion rot = slope * Quaternion.Euler(0f, Rand(-6f, 6f), 0f);
                ProBuilderMesh hex = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 6, 1.25f, 0.45f, 0);
                GameObject tile = PortalFactory.Finish(hex, $"Tile_{i:00}", runeTile, root, Vector3.zero);
                tile.transform.SetPositionAndRotation(surface - rot * Vector3.up * 0.225f, rot);
                tiles.Add(tile.transform);

                // A small crystal shard hangs under every other stone
                if (i % 2 == 1)
                {
                    GameObject shard = CrystalPiece(tile.transform, heartMat, new Vector3(0f, -0.35f, 0f), Quaternion.Euler(180f, Rand(0f, 360f), 0f), 0.35f);
                    shard.name = "Shard";
                }
            }
            ParticleSystem puff = EffectsFactory.CrystalBurst(root, new Color(0.7f, 0.45f, 1f));
            var bridge = root.gameObject.AddComponent<RuneBridge>();
            var so = new SerializedObject(bridge);
            SerializedProperty tp = so.FindProperty("tiles");
            tp.arraySize = tiles.Count;
            for (int i = 0; i < tiles.Count; i++) tp.GetArrayElementAtIndex(i).objectReferenceValue = tiles[i];
            so.FindProperty("puff").objectReferenceValue = puff;
            so.ApplyModifiedPropertiesWithoutUndo();
            return bridge;
        }

        private static RunePedestal BuildPedestal(Transform parent, string name, Vector3 position, Isle isle)
        {
            Vector3 ground = Ground(isle, position.x, position.z);
            isle.Clear.Add((new Vector2(ground.x, ground.z), 2.2f));
            var root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.position = ground;

            ProBuilderMesh column = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.75f, 1.2f, 0);
            PortalFactory.Finish(column, "Column", spireStone, root.transform, new Vector3(0f, 0.6f, 0f), collider: false);
            ProBuilderMesh plate = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.95f, 0.22f, 0);
            GameObject plateGo = PortalFactory.Finish(plate, "GlowPlate", arcaneGlow, root.transform, new Vector3(0f, 1.3f, 0f), collider: false);
            ProBuilderMesh runeStone = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.45f, 0.8f, 0.14f));
            GameObject runeGo = PortalFactory.Finish(runeStone, "FloatingRune", arcaneGlow, root.transform, new Vector3(0f, 2.2f, 0f), collider: false);

            var lightGo = new GameObject("RuneLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.2f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.7f, 0.45f, 1f);
            light.range = 7f;

            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.1f, 0f);
            col.radius = 0.95f;
            col.height = 2.6f;

            ParticleSystem burst = EffectsFactory.CrystalBurst(runeGo.transform, new Color(0.75f, 0.5f, 1f));
            var pedestal = root.AddComponent<RunePedestal>();
            var so = new SerializedObject(pedestal);
            SerializedProperty glow = so.FindProperty("glowRenderers");
            glow.arraySize = 2;
            glow.GetArrayElementAtIndex(0).objectReferenceValue = plateGo.GetComponent<Renderer>();
            glow.GetArrayElementAtIndex(1).objectReferenceValue = runeGo.GetComponent<Renderer>();
            so.FindProperty("floatingRune").objectReferenceValue = runeGo.transform;
            so.FindProperty("runeLight").objectReferenceValue = light;
            so.FindProperty("burst").objectReferenceValue = burst;
            so.ApplyModifiedPropertiesWithoutUndo();
            return pedestal;
        }

        /// <summary>Three moving stones between the grove and the nexus: slide, lift, slide.</summary>
        private static void BuildPlatforms(Transform parent, Isle b, Isle c)
        {
            Vector3 dir = Dir(b, c);
            Vector3 e0 = EdgePoint(b, c, 0.6f);
            Vector3 e1 = EdgePoint(c, b, 0.6f);
            float L = new Vector2(e1.x - e0.x, e1.z - e0.z).magnitude;
            float low = e0.y - 0.3f, high = e1.y - 0.3f;
            ClearLine(b, e0, b.Centre, 2.5f);
            ClearLine(c, e1, c.Centre, 2.5f);

            Vector3 At(float along, float y) { Vector3 p = e0 + dir * along; p.y = y; return p; }
            float p1 = 2.1f, p1Travel = 7f;
            float p2 = p1 + p1Travel + 3.4f;
            float p3 = p2 + 3.4f;
            float p3Travel = Mathf.Max(0.5f, L - 2.1f - p3);

            SpawnPlatform(parent, "Platform_Slide1", At(p1, low), dir * p1Travel, 0f);
            SpawnPlatform(parent, "Platform_Lift", At(p2, low), Vector3.up * (high - low), 0.5f);
            SpawnPlatform(parent, "Platform_Slide2", At(p3, high), dir * p3Travel, 0f);

            // The whole route of the three stones (and the jumps between them) is kept clear of floating rocks
            keepOut.Add((At(p1 - 2f, low), At(p1 + p1Travel + 2f, low), 7f));
            keepOut.Add((At(p2, low), At(p2, high), 7f));
            keepOut.Add((At(p3 - 2f, high), At(p3 + p3Travel + 2f, high), 7f));
        }

        private static void SpawnPlatform(Transform parent, string name, Vector3 position, Vector3 travel, float phase)
        {
            GameObject go = PlacePrefab(StructureBuilder.PrefabFolder + "/StonePlatform.prefab", parent, position);
            if (go == null) return;
            go.name = name;
            go.GetComponent<Renderer>().sharedMaterial = runeTile;
            var so = new SerializedObject(go.GetComponent<MovingPlatform>());
            so.FindProperty("travel").vector3Value = travel;
            so.FindProperty("phase").floatValue = phase;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildNexusObelisks(Transform level, Isle c)
        {
            Transform root = new GameObject("LeyNexus").transform;
            root.SetParent(level, false);
            for (int i = 0; i < 3; i++)
            {
                float ang = i * 120f + 90f;
                Vector3 p = c.Centre + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 4.6f;
                p = Ground(c, p.x, p.z);
                c.Clear.Add((new Vector2(p.x, p.z), 1.5f));
                ProBuilderMesh obelisk = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.8f, 4.5f, 0.8f));
                GameObject o = PortalFactory.Finish(obelisk, $"Obelisk_{i}", spireStone, root, Vector3.zero);
                o.transform.position = p + Vector3.up * 2.1f;
                o.transform.rotation = Quaternion.Euler(Rand(-6f, 6f), ang, Rand(-6f, 6f));
                GameObject tip = CrystalPiece(o.transform, heartMat, new Vector3(0f, 2.4f, 0f), Quaternion.identity, 0.7f);
                tip.name = "Tip";
                tip.AddComponent<FloatingBob>();
            }
        }

        // ==================================================================
        // The Spire and the Heart
        // ==================================================================
        private static Vector3 BuildSpire(Transform level, Isle d, Vector3 towerBase, Vector3 arrival, out Vector3 summitSpawn)
        {
            Transform root = new GameObject("AzurSpire").transform;
            root.SetParent(level, false);
            root.position = towerBase;

            (float r, float h)[] sections = { (6f, 9f), (5f, 10f), (4f, 9.5f) };
            float y = -0.5f;
            foreach (var (r, h) in sections)
            {
                ProBuilderMesh body = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 20, r, h, 2);
                PortalFactory.Finish(body, "Section", spireStone, root, new Vector3(0f, y + h * 0.5f, 0f));
                y += h;
                ProBuilderMesh band = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 20, r + 0.35f, 0.5f, 0);
                PortalFactory.Finish(band, "RuneBand", arcaneGlow, root, new Vector3(0f, y, 0f), collider: false);
            }

            // Summit platform
            float topY = y + 0.8f;
            ProBuilderMesh platform = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 28, 7.4f, 0.8f, 0);
            PortalFactory.Finish(platform, "SummitPlatform", spireStone, root, new Vector3(0f, y + 0.4f, 0f));

            // Four arcane horns leaning over the Heart
            for (int i = 0; i < 4; i++)
            {
                float ang = 45f + i * 90f;
                Vector3 dirOut = Quaternion.Euler(0f, ang, 0f) * Vector3.forward;
                Vector3 hornUp = (Vector3.up - dirOut * 0.25f).normalized; // leaning toward the Heart
                ProBuilderMesh horn = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.6f, 8f, 0.6f));
                GameObject hg = PortalFactory.Finish(horn, $"Horn_{i}", spireStone, root, Vector3.zero);
                hg.transform.rotation = Quaternion.FromToRotation(Vector3.up, hornUp) * Quaternion.Euler(0f, ang, 0f);
                hg.transform.position = towerBase + dirOut * 5.8f + Vector3.up * topY + hornUp * 4f;
                GameObject tip = CrystalPiece(hg.transform, heartMat, new Vector3(0f, 4.2f, 0f), Quaternion.identity, 0.55f);
                tip.name = "HornCrystal";
            }

            // Spiral ramp of floating slabs around the tower (from the ground to the summit)
            Transform ramp = new GameObject("SpiralRamp").transform;
            ramp.SetParent(root, false);
            const float radius = 9.3f, rise = 0.3f, arc = 0.85f;
            float step = arc / radius;
            Vector3 toArrival = arrival - towerBase; toArrival.y = 0f;
            float start = Mathf.Atan2(toArrival.z, toArrival.x) + 0.45f;
            float baseY = 0.15f;
            int count = Mathf.CeilToInt((topY - baseY) / rise);
            float angle = start;
            for (int i = 0; i <= count; i++)
            {
                angle = start + i * step;
                float sy = Mathf.Min(baseY + i * rise, topY);
                Vector3 radial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
                Vector3 tangent = new(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
                Vector3 fwd = (tangent * arc + Vector3.up * (i < count ? rise : 0f)).normalized;
                Quaternion rot = Quaternion.LookRotation(fwd, Vector3.up);
                Vector3 surface = towerBase + radial * radius + Vector3.up * sy;
                GameObject slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
                slab.name = $"Slab_{i:000}";
                slab.transform.SetParent(ramp, false);
                slab.transform.SetPositionAndRotation(surface - rot * Vector3.up * 0.175f, rot);
                slab.transform.localScale = new Vector3(2.6f, 0.35f, 1.15f);
                slab.GetComponent<Renderer>().sharedMaterial = runeTile;
                GameObjectUtility.SetStaticEditorFlags(slab, StaticEditorFlags.BatchingStatic);
            }
            // Landing: from the end of the ramp onto the summit platform
            Vector3 endRadial = new(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
            GameObject landing = GameObject.CreatePrimitive(PrimitiveType.Cube);
            landing.name = "Landing";
            landing.transform.SetParent(ramp, false);
            landing.transform.position = towerBase + endRadial * 8.2f + Vector3.up * (topY - 0.195f); // 2 cm lower: no z-fighting
            landing.transform.rotation = Quaternion.LookRotation(endRadial, Vector3.up);
            landing.transform.localScale = new Vector3(2.8f, 0.35f, 3.4f);
            landing.GetComponent<Renderer>().sharedMaterial = runeTile;

            summitSpawn = towerBase + endRadial * 5f + Vector3.up * (topY + 0.2f);
            return towerBase + Vector3.up * topY;
        }

        private static AwakenCrystal BuildHeart(Transform level, Vector3 position, out Light light)
        {
            var root = new GameObject("HeartOfTheSpire");
            root.transform.SetParent(level, false);
            root.transform.position = position;

            var visual = new GameObject("Crystals").transform;
            visual.SetParent(root.transform, false);
            var renderers = new List<Renderer>();
            renderers.Add(CrystalPiece(visual, heartMat, Vector3.zero, Quaternion.identity, 2.1f).GetComponent<Renderer>());
            for (int i = 0; i < 7; i++)
            {
                float ang = i * 360f / 7f;
                Vector3 offset = Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 0.9f;
                Quaternion tilt = Quaternion.Euler(0f, ang, 0f) * Quaternion.Euler(28f + Rand(-6f, 6f), 0f, 0f);
                renderers.Add(CrystalPiece(visual, heartMat, offset + Vector3.up * 0.1f, tilt, Rand(0.8f, 1.2f)).GetComponent<Renderer>());
            }
            var bob = visual.gameObject.AddComponent<FloatingBob>();
            var bso = new SerializedObject(bob);
            bso.FindProperty("bobAmplitude").floatValue = 0.25f;
            bso.FindProperty("bobSpeed").floatValue = 1.2f;
            bso.FindProperty("spinDegreesPerSecond").vector3Value = new Vector3(0f, 14f, 0f);
            bso.ApplyModifiedPropertiesWithoutUndo();

            var col = root.AddComponent<CapsuleCollider>();
            col.center = new Vector3(0f, 1.6f, 0f);
            col.radius = 1.3f;
            col.height = 4.2f;

            var lightGo = new GameObject("HeartLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2f, 0f);
            light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.75f, 0.5f, 1f);
            light.range = 18f;
            light.shadows = LightShadows.None;

            ParticleSystem burst = EffectsFactory.CrystalBurst(lightGo.transform, new Color(0.8f, 0.55f, 1f));
            var bm = burst.main; bm.startSpeed = new ParticleSystem.MinMaxCurve(5f, 14f); bm.maxParticles = 400;
            ParticleSystem sparkles = EffectsFactory.CrystalSparkles(lightGo.transform, new Color(0.8f, 0.6f, 1f));
            var se = sparkles.emission; se.rateOverTime = 40f;
            var ss = sparkles.shape; ss.radius = 1.6f;

            // Rune stones orbiting the Heart
            for (int i = 0; i < 5; i++)
            {
                float ang = i * 72f;
                ProBuilderMesh stone = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.4f, 0.75f, 0.14f));
                GameObject s = PortalFactory.Finish(stone, $"OrbitRune_{i}", arcaneGlow, root.transform, Vector3.zero, collider: false);
                s.transform.position = position + Quaternion.Euler(0f, ang, 0f) * Vector3.forward * 3.3f + Vector3.up * 2f;
                s.transform.rotation = Quaternion.Euler(0f, ang, 0f);
                var fb = s.AddComponent<FloatingBob>();
                var so2 = new SerializedObject(fb);
                so2.FindProperty("orbitCenter").vector3Value = position;
                so2.FindProperty("orbitDegreesPerSecond").floatValue = 30f;
                so2.FindProperty("bobAmplitude").floatValue = 0.3f;
                so2.ApplyModifiedPropertiesWithoutUndo();
            }

            var heart = root.AddComponent<AwakenCrystal>();
            var so = new SerializedObject(heart);
            so.FindProperty("crystalName").stringValue = "the Heart of the Spire";
            SerializedProperty rp = so.FindProperty("crystalRenderers");
            rp.arraySize = renderers.Count;
            for (int i = 0; i < renderers.Count; i++) rp.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            so.FindProperty("crystalLight").objectReferenceValue = light;
            so.FindProperty("awakenBurst").objectReferenceValue = burst;
            so.FindProperty("idleSparkles").objectReferenceValue = sparkles;
            so.FindProperty("awakenDuration").floatValue = 3f;
            so.FindProperty("dormantLightIntensity").floatValue = 1.5f;
            so.FindProperty("awakeLightIntensity").floatValue = 14f;
            so.ApplyModifiedPropertiesWithoutUndo();
            return heart;
        }

        private static GameObject CrystalPiece(Transform parent, Material mat, Vector3 localPos, Quaternion localRot, float scale)
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(EffectsFactory.Gen + "/CrystalMesh.asset");
            var go = new GameObject("Crystal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = localRot;
            go.transform.localScale = Vector3.one * scale;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }

        private static void SetupFinale(Transform level, AwakenCrystal heart, Light heartLight, Vector3 summit, List<LineRenderer> leyLines)
        {
            var go = new GameObject("GameEndSequence");
            go.transform.SetParent(level, false);

            var beamRoot = new GameObject("FinalBeam").transform;
            beamRoot.SetParent(go.transform, false);
            beamRoot.position = summit + Vector3.up * 1f;
            beamRoot.localScale = new Vector3(4f, 1f, 4f);
            GameObject cyl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Object.DestroyImmediate(cyl.GetComponent<Collider>());
            cyl.transform.SetParent(beamRoot, false);
            cyl.transform.localPosition = Vector3.up;
            var r = cyl.GetComponent<Renderer>();
            r.sharedMaterial = beamMat;
            r.shadowCastingMode = ShadowCastingMode.Off;

            ParticleSystem shock = EffectsFactory.CrystalBurst(go.transform, new Color(0.9f, 0.7f, 1f));
            shock.transform.position = summit + Vector3.up * 2f;
            var sm = shock.main; sm.startSpeed = new ParticleSystem.MinMaxCurve(10f, 22f); sm.maxParticles = 600; sm.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            var se = shock.emission; se.SetBursts(new[] { new ParticleSystem.Burst(0f, 300), new ParticleSystem.Burst(0.4f, 200) });

            var end = go.AddComponent<GameEndSequence>();
            var so = new SerializedObject(end);
            so.FindProperty("heart").objectReferenceValue = heart;
            so.FindProperty("beam").objectReferenceValue = beamRoot;
            so.FindProperty("beamHeight").floatValue = 80f;
            so.FindProperty("heartLight").objectReferenceValue = heartLight;
            SerializedProperty lp = so.FindProperty("leyLines");
            lp.arraySize = leyLines.Count;
            for (int i = 0; i < leyLines.Count; i++) lp.GetArrayElementAtIndex(i).objectReferenceValue = leyLines[i];
            SerializedProperty fp = so.FindProperty("finaleEffects");
            fp.arraySize = 1;
            fp.GetArrayElementAtIndex(0).objectReferenceValue = shock;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ==================================================================
        // Mushrooms, vegetation, distant islands, clouds
        // ==================================================================
        private static void BuildMushrooms(Transform parent, Isle b)
        {
            Transform root = new GameObject("GlowcapMushrooms").transform;
            root.SetParent(parent, false);
            Material[] caps = { capCyan, capViolet, capTeal };
            int i = 0;
            foreach (Vector3 p in Scatter(b, 11, 2.5f, 2.5f, 0.15f).ToList())
            {
                float h = Rand(4f, 10.5f);
                float capR = h * Rand(0.28f, 0.38f);
                Mushroom(root, p, h, capR, caps[i % caps.Length], Rand(-1.2f, 1.2f), i % 3 == 0);
                b.Clear.Add((new Vector2(p.x, p.z), capR * 0.5f));
                i++;
            }
            // little ones
            foreach (Vector3 p in Scatter(b, 14, 0.8f, 1.5f).ToList())
                Mushroom(root, p, Rand(0.6f, 1.6f), Rand(0.35f, 0.6f), caps[rng.Next(caps.Length)], Rand(-0.2f, 0.2f), false);
        }

        private static void Mushroom(Transform parent, Vector3 pos, float height, float capRadius, Material cap, float lean, bool withLight)
        {
            var root = new GameObject("GlowMushroom");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(pos - Vector3.up * 0.1f, Quaternion.Euler(0f, Rand(0f, 360f), 0f));

            float stemR = Mathf.Max(0.12f, capRadius * 0.2f);
            ProBuilderMesh stemMesh = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 10, stemR, height, 5);
            var positions = stemMesh.positions.ToList();
            for (int i = 0; i < positions.Count; i++)
            {
                Vector3 v = positions[i];
                float t = (v.y + height * 0.5f) / height;            // 0 bottom .. 1 top
                float taper = Mathf.Lerp(1.35f, 0.8f, t);           // wider foot
                v.x *= taper; v.z *= taper;
                v.x += lean * t * t;                                // curved stem
                positions[i] = v;
            }
            stemMesh.positions = positions;
            PortalFactory.Finish(stemMesh, "Stem", stem, root.transform, new Vector3(0f, height * 0.5f, 0f), collider: height > 2f);

            ProBuilderMesh capMesh = ShapeGenerator.GenerateIcosahedron(PivotLocation.Center, capRadius, 2, true, false);
            GameObject capGo = PortalFactory.Finish(capMesh, "Cap", cap, root.transform, new Vector3(lean, height, 0f), collider: height > 2f);
            capGo.transform.localScale = new Vector3(1f, 0.42f, 1f);

            if (withLight)
            {
                var l = new GameObject("CapLight").AddComponent<Light>();
                l.transform.SetParent(root.transform, false);
                l.transform.localPosition = new Vector3(lean, height - capRadius * 0.5f, 0f);
                l.type = LightType.Point;
                l.color = cap.GetColor("_EmissionColor").gamma * 0.5f;
                l.range = capRadius * 4f;
                l.intensity = 2.5f;
                l.shadows = LightShadows.None;
            }
        }

        private static void Vegetation(Transform parent, Isle isle, int trees, int bushes, int grassCount, int flowers, int rocks, string[] palette)
        {
            Transform root = new GameObject("Vegetation_" + isle.Name).transform;
            root.SetParent(parent, false);
            foreach (Vector3 p in Scatter(isle, trees, 3.5f, 3.5f, 0.25f).ToList())
            {
                NaturePrefab(palette[rng.Next(palette.Length)], root, p, Rand(0.8f, 1.25f));
                isle.Clear.Add((new Vector2(p.x, p.z), 2.5f));
            }
            string[] bushNames = { "Bush_01_01", "Bush_02_02", "Bush_03_01", "Plant_02", "Plant_05" };
            foreach (Vector3 p in Scatter(isle, bushes, 1f, 2f).ToList()) NaturePrefab(bushNames[rng.Next(bushNames.Length)], root, p, Rand(0.8f, 1.3f));
            string[] grassNames = { "Grass_01", "Grass_02", "Grass_03" };
            foreach (Vector3 p in Scatter(isle, grassCount, 0.3f, 1f).ToList()) NaturePrefab(grassNames[rng.Next(grassNames.Length)], root, p, Rand(0.9f, 1.5f));
            string[] flowerNames = { "FlowerMeadow_BluePurple", "FlowerMeadow_Purple", "FlowerMeadow_PurpleRedPink", "Flower_Blue_01", "Flower_Purple", "FlowerMeadow_White" };
            foreach (Vector3 p in Scatter(isle, flowers, 0.5f, 1.5f).ToList()) NaturePrefab(flowerNames[rng.Next(flowerNames.Length)], root, p, Rand(0.9f, 1.3f));
            string[] rockNames = { "Rock_Medium_01", "Rock_Medium_02", "Rock_Small_01", "Stone_Medium_02", "Stones_01" };
            foreach (Vector3 p in Scatter(isle, rocks, 1.5f, 1.2f).ToList()) NaturePrefab(rockNames[rng.Next(rockNames.Length)], root, p - Vector3.up * 0.15f, Rand(0.8f, 1.6f));
        }

        private static List<Vector3> BuildDistantIsles(Transform parent)
        {
            Transform root = new GameObject("DistantIsles").transform;
            root.SetParent(parent, false);
            var anchors = new List<Vector3>();
            (Vector3 pos, float r, bool fall)[] specs =
            {
                (new Vector3(-58f, 16f, 34f), 9f, true), (new Vector3(-46f, -6f, 112f), 12f, false),
                (new Vector3(78f, 22f, 118f), 10f, true), (new Vector3(92f, -4f, 18f), 8f, false),
                (new Vector3(-22f, 34f, 158f), 7f, false), (new Vector3(70f, 38f, 64f), 6f, false),
                (new Vector3(-74f, 6f, -38f), 11f, true), (new Vector3(44f, -12f, -56f), 9f, false),
                (new Vector3(10f, 48f, -90f), 13f, false), (new Vector3(-100f, 24f, 90f), 14f, false)
            };
            string[] treePalette = { "WillowTree_02_Purple", "BlossomTree_05", "WillowTree_03_Pink", "BroadleafTree_05_Blue", "Fir_02" };
            for (int i = 0; i < specs.Length; i++)
            {
                var (pos, r, fall) = specs[i];
                Isle isle = MakeIsle(root, $"Far_{i:00}", pos, r, r * 1.7f, 100 + i, 0.4f);
                Physics.SyncTransforms();
                // Trees (decor only) and a slow bob of the whole island
                foreach (Vector3 p in Scatter(isle, Mathf.RoundToInt(r * 0.45f), 2.5f, 2f).ToList())
                {
                    NaturePrefab(treePalette[rng.Next(treePalette.Length)], isle.Go.transform, p, Rand(0.8f, 1.3f));
                }
                if (fall)
                {
                    float ang = Rand(0f, Mathf.PI * 2f);
                    Vector3 outward = new(Mathf.Cos(ang), 0f, Mathf.Sin(ang));
                    Vector3 lip = Ground(isle, pos.x + outward.x * (isle.Shape.EdgeRadius(ang) - 0.3f), pos.z + outward.z * (isle.Shape.EdgeRadius(ang) - 0.3f));
                    Waterfall(isle.Go.transform, lip, outward, 1.4f, 60f);
                }
                ClearStatic(isle.Go); // it moves: no static batching
                var fb = isle.Go.AddComponent<FloatingBob>();
                var so = new SerializedObject(fb);
                so.FindProperty("bobAmplitude").floatValue = Rand(0.8f, 1.8f);
                so.FindProperty("bobSpeed").floatValue = Rand(0.15f, 0.3f);
                so.ApplyModifiedPropertiesWithoutUndo();
                Object.DestroyImmediate(isle.Collider); // decor: no physics needed
                anchors.Add(pos + Vector3.up * 2f);
            }
            return anchors;
        }

        private static void BuildFloatingDebris(Transform parent, Isle[] isles)
        {
            Transform root = new GameObject("FloatingDebris").transform;
            root.SetParent(parent, false);
            string[] rockNames = { "Rock_Medium_01", "Rock_Medium_03", "Rock_Small_02", "Rock_Big_02" };
            foreach (Isle isle in isles)
                for (int i = 0; i < 6; i++)
                {
                    // Pick a spot away from the platforms and bridges (a few tries, else no rock)
                    Vector3 p = Vector3.zero;
                    bool found = false;
                    for (int attempt = 0; attempt < 30 && !found; attempt++)
                    {
                        float ang = Rand(0f, Mathf.PI * 2f);
                        float dist = isle.Radius + Rand(3f, 10f);
                        p = isle.Centre + new Vector3(Mathf.Cos(ang) * dist, Rand(-14f, 2f), Mathf.Sin(ang) * dist);
                        found = !NearKeepOut(p);
                    }
                    if (!found) continue;
                    GameObject rock = NaturePrefab(rockNames[rng.Next(rockNames.Length)], root, p, Rand(0.8f, 2.2f));
                    if (rock == null) continue;
                    ClearStatic(rock);
                    foreach (Collider c in rock.GetComponentsInChildren<Collider>()) Object.DestroyImmediate(c);
                    var fb = rock.AddComponent<FloatingBob>();
                    var so = new SerializedObject(fb);
                    so.FindProperty("bobAmplitude").floatValue = Rand(0.4f, 1.2f);
                    so.FindProperty("bobSpeed").floatValue = Rand(0.3f, 0.7f);
                    so.FindProperty("spinDegreesPerSecond").vector3Value = new Vector3(Rand(-5f, 5f), Rand(-12f, 12f), Rand(-5f, 5f));
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
        }

        private static bool NearKeepOut(Vector3 p)
        {
            foreach (var (a, b, radius) in keepOut)
            {
                Vector3 ab = b - a;
                float t = ab.sqrMagnitude > 0.0001f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
                if ((a + ab * t - p).sqrMagnitude < radius * radius) return true;
            }
            return false;
        }

        private static void BuildCloudSea(Transform parent)
        {
            GameObject plane = GameObject.CreatePrimitive(PrimitiveType.Plane);
            Object.DestroyImmediate(plane.GetComponent<Collider>());
            plane.name = "CloudSea";
            plane.transform.SetParent(parent, false);
            plane.transform.position = new Vector3(15f, -58f, 50f);
            plane.transform.localScale = new Vector3(160f, 1f, 160f);
            var r = plane.GetComponent<Renderer>();
            r.sharedMaterial = cloudMat;
            r.shadowCastingMode = ShadowCastingMode.Off;
            // a second, higher and thinner layer for depth
            GameObject upper = Object.Instantiate(plane, parent);
            upper.name = "CloudSea_Upper";
            upper.transform.position = new Vector3(15f, -38f, 50f);
        }

        private static void AmbientParticles(Transform parent, Isle[] isles)
        {
            foreach (Isle isle in isles)
            {
                ParticleSystem flies = EffectsFactory.Fireflies(parent, new Vector3(isle.Radius * 1.8f, 5f, isle.Radius * 1.8f));
                flies.transform.position = isle.Centre + Vector3.up * 2.5f;
                var main = flies.main; main.playOnAwake = true; main.maxParticles = 180;
                var em = flies.emission; em.rateOverTime = 22f;
            }
            GameObject leaves = AssetDatabase.LoadAssetAtPath<GameObject>(Nature + "Demo/Prefabs/FloatingLeafs_Purple.prefab");
            if (leaves != null)
                foreach (Isle isle in new[] { isles[0], isles[2] })
                {
                    var go = (GameObject)PrefabUtility.InstantiatePrefab(leaves, parent);
                    go.transform.position = isle.Centre + Vector3.up * 7f;
                }
            GameObject butterflies = AssetDatabase.LoadAssetAtPath<GameObject>(Nature + "Prefabs/ButterflySpawnArea.prefab");
            if (butterflies != null)
            {
                var go = (GameObject)PrefabUtility.InstantiatePrefab(butterflies, parent);
                go.transform.position = isles[1].Centre + Vector3.up * 1.5f;
            }
        }

        // ==================================================================
        // Player, respawn, shortcuts
        // ==================================================================
        private static void SetupVoidRespawn(Transform level, Vector3[] points)
        {
            var root = new GameObject("VoidRespawn");
            root.transform.SetParent(level, false);
            var list = new List<Transform>();
            for (int i = 0; i < points.Length; i++)
            {
                var p = new GameObject($"Respawn_{i}").transform;
                p.SetParent(root.transform, false);
                p.position = points[i] + Vector3.up * 0.3f;
                list.Add(p);
            }
            var trigger = new GameObject("VoidTrigger");
            trigger.transform.SetParent(root.transform, false);
            trigger.transform.position = new Vector3(15f, -32f, 50f);
            var box = trigger.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(1200f, 8f, 1200f);
            var respawn = trigger.AddComponent<WaterRespawn>();
            var so = new SerializedObject(respawn);
            SerializedProperty pts = so.FindProperty("respawnPoints");
            pts.arraySize = list.Count;
            for (int i = 0; i < list.Count; i++) pts.GetArrayElementAtIndex(i).objectReferenceValue = list[i];
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform SetupPlayer(Vector3 start)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (prefab == null) { Debug.LogError("[Sky Level] PlayerSystem prefab not found."); return null; }
            var system = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Transform player = system.transform.Find("Player");
            player.SetPositionAndRotation(start + Vector3.up * 0.1f, Quaternion.identity);
            Transform cam = system.transform.Find("Main Camera");
            if (cam != null)
            {
                cam.position = start + new Vector3(0f, 3f, -5f);
                var c = cam.GetComponent<Camera>();
                if (c != null) c.farClipPlane = 1500f;
            }
            return player;
        }

        private static void SetupShortcuts(Transform player, Vector3[] points, float[] yaws)
        {
            var go = new GameObject("DemoShortcuts (F5-F11)");
            var shortcuts = go.AddComponent<DemoShortcuts>();
            var so = new SerializedObject(shortcuts);
            if (player != null) so.FindProperty("player").objectReferenceValue = player.GetComponent<PlayerController>();
            SerializedProperty pp = so.FindProperty("points");
            SerializedProperty yp = so.FindProperty("yaws");
            pp.arraySize = points.Length;
            yp.arraySize = points.Length;
            for (int i = 0; i < points.Length; i++)
            {
                pp.GetArrayElementAtIndex(i).vector3Value = points[i] + Vector3.up * 0.3f;
                yp.GetArrayElementAtIndex(i).floatValue = yaws[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        private static GameObject NaturePrefab(string name, Transform parent, Vector3 position, float scale)
        {
            return PlacePrefab(Nature + "Prefabs/" + name + ".prefab", parent, position, Quaternion.Euler(0f, Rand(0f, 360f), 0f), scale);
        }

        private static GameObject PlacePrefab(string path, Transform parent, Vector3 position, Quaternion? rotation = null, float scale = 1f)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (asset == null) { Debug.LogWarning($"[Sky Level] Missing prefab {path}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.SetPositionAndRotation(position, rotation ?? Quaternion.identity);
            go.transform.localScale *= scale;
            return go;
        }

        private static void ClearStatic(GameObject root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, 0);
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes.Where(s => !s.path.EndsWith("SampleScene.unity")).ToList();
            if (!scenes.Any(s => s.path == path)) scenes.Add(new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static float Rand(float min, float max) => min + (float)rng.NextDouble() * (max - min);

        private static void Progress(string step, float t) => EditorUtility.DisplayProgressBar("Building the sky level", step, t);
    }
}
