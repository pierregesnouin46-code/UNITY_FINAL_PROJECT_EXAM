using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Menu "Tools > Forest Level": builds the whole game level in a new scene
    /// (Assets/_World/Scenes/ForestLevel.unity), step by step:
    ///   1. materials, particle settings, modular prefabs (EffectsFactory, StructureBuilder)
    ///   2. terrain: heightmap + texture layers (TerrainBuilder)
    ///   3. vegetation: trees, grass, flowers, rocks, river plants (VegetationBuilder)
    ///   4. structures: river, ruins, forest arena, sanctuary (StructureBuilder, ProBuilder)
    ///   5. gameplay: crystal objective wired to the sanctuary gate
    ///   6. lighting: sun, moon, skybox, day/night cycle, fog, fireflies
    ///   7. player (PlayerSystem prefab from the Player &amp; Camera part) + grass bending on the golem
    /// Every step uses a fixed random seed: rebuilding gives the same level.
    /// </summary>
    public static class ForestLevelBuilder
    {
        private const string ScenePath = "Assets/_World/Scenes/ForestLevel.unity";
        private const string TerrainDataPath = EffectsFactory.Gen + "/ForestTerrainData.asset";
        private const string PlayerPrefab = "Assets/_PlayerCamera/Prefabs/PlayerSystem.prefab";
        private const string NaturePrefabs = "Assets/Idyllic Fantasy Nature/Prefabs/";

        [MenuItem("Tools/Forest Level/Build Forest Level", priority = 1)]
        public static void BuildAll()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            try
            {
                Progress("Materials and modular prefabs", 0.05f);
                EffectsFactory.CreateMaterials();
                StructureBuilder.CreatePrefabs();

                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);
                foreach (Camera cam in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include))
                    Object.DestroyImmediate(cam.gameObject);

                Progress("Sculpting and painting the terrain", 0.2f);
                Terrain terrain = TerrainBuilder.Build(TerrainDataPath);

                Progress("Planting vegetation", 0.45f);
                Transform environment = new GameObject("Environment").transform;
                VegetationBuilder.Build(terrain, environment);

                Progress("Building ruins and sanctuary (ProBuilder)", 0.65f);
                Transform level = new GameObject("Level").transform;
                StructureBuilder.Result result = StructureBuilder.BuildLevel(terrain, level);

                Progress("Gameplay, lighting and effects", 0.8f);
                SetupObjective(level, result);
                DayNightCycle dayNight = SetupLighting();
                SetupAmbientEffects(environment, dayNight);

                Progress("Player", 0.9f);
                Transform player = SetupPlayer(terrain);
                GameObject enemyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/_Combat/Enemies/EnemyOrcWarrior.prefab");
                if (enemyPrefab != null)
                {
                    GameObject enemy = (GameObject)PrefabUtility.InstantiatePrefab(enemyPrefab);
                    Vector3 position = new Vector3(10.35f, 0f, -21.2f);
                    position.y = terrain.SampleHeight(position) + terrain.transform.position.y;
                    enemy.transform.position = position;
                }
                SetupNatureControllers(environment, player);
                SetupDemoShortcuts(terrain, player);
                SkyLevelBuilder.AddBloom(0.9f, 1.0f);

                EffectsFactory.EnsureFolder("Assets/_World/Scenes");
                EditorSceneManager.SaveScene(scene, ScenePath);
                AddSceneToBuild(ScenePath);
                Debug.Log($"[Forest Level] Level built and saved at {ScenePath}");
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }
        }

        [MenuItem("Tools/Forest Level/Rescatter Vegetation (open scene)", priority = 2)]
        public static void RescatterVegetation()
        {
            Terrain terrain = Object.FindAnyObjectByType<Terrain>();
            GameObject env = GameObject.Find("Environment");
            if (terrain == null || env == null) { Debug.LogError("[Forest Level] Open the ForestLevel scene first."); return; }

            Transform envT = env.transform;
            foreach (string group in new[] { "Rocks", "Bushes", "RiverPlants", "ArenaRing" })
            {
                Transform g = envT.Find(group);
                if (g != null) Object.DestroyImmediate(g.gameObject);
            }
            VegetationBuilder.Build(terrain, envT);
            EditorSceneManager.MarkSceneDirty(terrain.gameObject.scene);
        }

        // ------------------------------------------------------------------
        private static void SetupObjective(Transform level, StructureBuilder.Result result)
        {
            var go = new GameObject("CrystalObjective");
            go.transform.SetParent(level, false);
            var objective = go.AddComponent<CrystalObjective>();

            var so = new SerializedObject(objective);
            SetArray(so.FindProperty("crystals"), result.Crystals.Cast<Object>().ToList());
            SetArray(so.FindProperty("runes"), result.Runes.Cast<Object>().ToList());
            so.ApplyModifiedPropertiesWithoutUndo();

            if (result.SanctuaryGate != null)
                UnityEventTools.AddVoidPersistentListener(objective.onAllAwakened, result.SanctuaryGate.Open);
            // The portal to the sky level wakes up after the gate (Portal has its own delay)
            if (result.Portal != null)
                UnityEventTools.AddVoidPersistentListener(objective.onAllAwakened, result.Portal.Activate);
        }

        private static DayNightCycle SetupLighting()
        {
            Light sun = Object.FindObjectsByType<Light>(FindObjectsInactive.Include).FirstOrDefault(l => l.type == LightType.Directional);
            if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
            sun.name = "Sun";
            sun.type = LightType.Directional;
            sun.shadows = LightShadows.Soft;

            var moon = new GameObject("Moon").AddComponent<Light>();
            moon.type = LightType.Directional;
            moon.color = new Color(0.55f, 0.65f, 1f);
            moon.intensity = 0f;
            moon.shadows = LightShadows.None;

            var skybox = AssetDatabase.LoadAssetAtPath<Material>("Assets/Idyllic Fantasy Nature/Materials/Skybox/Skybox.mat");
            if (skybox != null)
            {
                if (skybox.HasProperty("_Exposure")) skybox.SetFloat("_Exposure", 1f); // restore the asset default
                RenderSettings.skybox = skybox;
            }

            var go = new GameObject("DayNightCycle");
            var cycle = go.AddComponent<DayNightCycle>();
            var so = new SerializedObject(cycle);
            so.FindProperty("sun").objectReferenceValue = sun;
            so.FindProperty("moon").objectReferenceValue = moon;
            so.FindProperty("skybox").objectReferenceValue = skybox;
            so.ApplyModifiedPropertiesWithoutUndo();

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogDensity = 0.006f;
            return cycle;
        }

        private static void SetupAmbientEffects(Transform environment, DayNightCycle dayNight)
        {
            Transform fx = new GameObject("AmbientFX").transform;
            fx.SetParent(environment, false);

            ParticleSystem meadowFlies = EffectsFactory.Fireflies(fx, new Vector3(40f, 3f, 40f));
            meadowFlies.transform.position = new Vector3(LevelLayout.Start.x, LevelLayout.BaseHeight + 1.5f, LevelLayout.Start.y + 8f);
            ParticleSystem forestFlies = EffectsFactory.Fireflies(fx, new Vector3(55f, 6f, 55f));
            forestFlies.transform.position = new Vector3(LevelLayout.Forest.x, LevelLayout.BaseHeight + 2.5f, LevelLayout.Forest.y);
            ParticleSystem sanctuaryFlies = EffectsFactory.Fireflies(fx, new Vector3(30f, 4f, 30f));
            sanctuaryFlies.transform.position = new Vector3(LevelLayout.Sanctuary.x, LevelLayout.BaseHeight + LevelLayout.SanctuaryHeight + 2f, LevelLayout.Sanctuary.y);

            var so = new SerializedObject(dayNight);
            SetArray(so.FindProperty("nightEffects"), new List<Object> { meadowFlies, forestFlies, sanctuaryFlies });
            so.ApplyModifiedPropertiesWithoutUndo();

            // Asset effects: floating leaves in the meadow and forest, god rays in the forest
            Spawn("FloatingLeafs_Green", fx, new Vector3(LevelLayout.Forest.x, LevelLayout.BaseHeight + 6f, LevelLayout.Forest.y));
            Spawn("FloatingLeafs_Yellow", fx, new Vector3(LevelLayout.Start.x, LevelLayout.BaseHeight + 6f, LevelLayout.Start.y + 10f));
            GameObject godRays = Spawn("GodRays", fx, new Vector3(LevelLayout.Forest.x + 8f, LevelLayout.BaseHeight + 8f, LevelLayout.Forest.y - 6f));
            if (godRays != null)
            {
                var dso = new SerializedObject(dayNight);
                SetArray(dso.FindProperty("dayOnlyObjects"), new List<Object> { godRays });
                dso.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static Transform SetupPlayer(Terrain terrain)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
            if (prefab == null) { Debug.LogError("[Forest Level] PlayerSystem prefab not found."); return null; }
            var system = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Transform player = system.transform.Find("Player");
            Vector3 start = new(LevelLayout.Start.x, 0f, LevelLayout.Start.y);
            start.y = terrain.SampleHeight(start) + 0.1f;
            player.SetPositionAndRotation(start, Quaternion.identity);
            Transform cam = system.transform.Find("Main Camera");
            if (cam != null) cam.position = start + new Vector3(0f, 3f, -5f);
            return player;
        }

        /// <summary>Grass and flowers bend away from the golem (asset feature, origin = our player).</summary>
        internal static void SetupNatureControllers(Transform environment, Transform player)
        {
            GameObject bend = Spawn("Code Related/VegetationBendControl", environment, Vector3.zero);
            if (bend != null && player != null)
            {
                Component c = bend.GetComponents<Component>().FirstOrDefault(x => x != null && x.GetType().Name == "VegetationBendControl");
                if (c != null)
                {
                    var so = new SerializedObject(c);
                    so.FindProperty("_enableBendFeature").boolValue = true;
                    so.FindProperty("_bendOrigin").objectReferenceValue = player;
                    SerializedProperty mats = so.FindProperty("_material");
                    if (mats != null && mats.arraySize == 0)
                    {
                        var list = new List<Object>();
                        foreach (string m in new[] { "Grass/Grass_01", "Grass/Grass_02", "Grass/Grass_03", "Flowers/FlowerMeadow", "Flowers/Flower", "Plants/Plant" })
                        {
                            var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Idyllic Fantasy Nature/Materials/{m}.mat");
                            if (mat != null) list.Add(mat);
                        }
                        SetArray(mats, list);
                    }
                    so.ApplyModifiedPropertiesWithoutUndo();
                }
            }
            Spawn("Code Related/WindControl", environment, Vector3.zero);
        }

        private static void SetupDemoShortcuts(Terrain terrain, Transform player)
        {
            var go = new GameObject("DemoShortcuts (F5-F11)");
            var shortcuts = go.AddComponent<DemoShortcuts>();
            Vector2[] xz = { LevelLayout.Start, new(0f, -63f), new(42f, -4f), new(-27f, 31f), new(0f, 74f) };
            float[] yaws = { 0f, 0f, 0f, -54f, 0f };

            var so = new SerializedObject(shortcuts);
            if (player != null) so.FindProperty("player").objectReferenceValue = player.GetComponent<FinalProject.PlayerCamera.PlayerController>();
            SerializedProperty points = so.FindProperty("points");
            SerializedProperty yawProp = so.FindProperty("yaws");
            points.arraySize = xz.Length;
            yawProp.arraySize = xz.Length;
            for (int i = 0; i < xz.Length; i++)
            {
                Vector3 p = new(xz[i].x, 0f, xz[i].y);
                p.y = terrain.SampleHeight(p) + 0.3f;
                if (i == 2) p.y = LevelLayout.BaseHeight + LevelLayout.RuinsHeight + 0.3f;
                points.GetArrayElementAtIndex(i).vector3Value = p;
                yawProp.GetArrayElementAtIndex(i).floatValue = yaws[i];
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------
        internal static GameObject Spawn(string prefab, Transform parent, Vector3 position)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>(NaturePrefabs + prefab + ".prefab");
            if (asset == null) { Debug.LogWarning($"[Forest Level] Missing prefab {prefab}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.position = position;
            return go;
        }

        internal static void SetArray(SerializedProperty prop, List<Object> values)
        {
            prop.arraySize = values.Count;
            for (int i = 0; i < values.Count; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
        }

        private static void AddSceneToBuild(string path)
        {
            var scenes = EditorBuildSettings.scenes.ToList();
            if (scenes.Any(s => s.path == path)) return;
            scenes.Insert(0, new EditorBuildSettingsScene(path, true));
            EditorBuildSettings.scenes = scenes.ToArray();
        }

        private static void Progress(string step, float t) => EditorUtility.DisplayProgressBar("Building the forest level", step, t);
    }
}
