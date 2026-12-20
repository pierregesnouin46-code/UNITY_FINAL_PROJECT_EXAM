using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// SKILL 7 - Foliage and vegetation placement, variation and terrain details.
    ///
    /// Rule-based scattering with a fixed random seed (same result every rebuild):
    ///  - TREES (terrain tree instances, GPU friendly): a jittered grid gives evenly spread points;
    ///    each point picks a species from its biome: firs in the dark forest and on the mountains,
    ///    willows along the river, broadleaf and blossom trees in the meadows.
    ///    Variation: random height scale 0.8-1.3, width linked to height, random rotation, colour variants.
    ///  - GRASS and FLOWERS (terrain detail layers): density from Perlin noise patches,
    ///    removed on the path, in the river, on cobblestone and steep slopes.
    ///  - ROCKS, BUSHES, REEDS, LILY PADS (prefab instances): placed by zone, aligned to the ground normal,
    ///    random scale and rotation. A ring of big rocks closes the arena.
    /// Nothing is placed on the path, in clearings, in the river or on slopes over 32 degrees.
    /// </summary>
    public static class VegetationBuilder
    {
        private const string P = "Assets/Idyllic Fantasy Nature/Prefabs/";

        public static void Build(Terrain terrain, Transform parent, int seed = 1234)
        {
            var rng = new System.Random(seed);
            PlaceTrees(terrain, rng);
            PaintDetails(terrain, rng);
            PlaceProps(terrain, parent, rng);
        }

        // ------------------------------------------------------------------
        // Trees
        // ------------------------------------------------------------------
        private static void PlaceTrees(Terrain terrain, System.Random rng)
        {
            TerrainData data = terrain.terrainData;
            var protos = new List<TreePrototype>();
            int[] broadleaf = AddTrees(protos, "BroadleafTree_01_Green", "BroadleafTree_02_Green", "BroadleafTree_03_Green",
                                       "BroadleafTree_04_Green", "BroadleafTree_05_Green", "BroadleafTree_02_Purple", "BroadleafTree_04_Blue");
            int[] blossom = AddTrees(protos, "BlossomTree_01", "BlossomTree_02", "BlossomTree_03", "BlossomTree_04", "BlossomTree_05");
            int[] willow = AddTrees(protos, "WillowTree_01_Green", "WillowTree_02_Green", "WillowTree_03_Pink", "WillowTree_04_Green", "WillowTree_05_Purple");
            int[] fir = AddTrees(protos, "Fir_01", "Fir_02", "Fir_03", "Fir_04", "Fir_05");
            data.treePrototypes = protos.ToArray();
            data.RefreshPrototypes();

            var trees = new List<TreeInstance>();
            const float cell = 5f;
            float half = LevelLayout.Size / 2f;

            for (float gz = -half; gz < half; gz += cell)
            {
                for (float gx = -half; gx < half; gx += cell)
                {
                    float x = gx + (float)rng.NextDouble() * cell;
                    float z = gz + (float)rng.NextDouble() * cell;
                    if (IsBlocked(terrain, x, z, 5.5f)) continue;

                    float forest = LevelLayout.Disc(x, z, LevelLayout.Forest, LevelLayout.ForestRadius - 4f, 6f);
                    float riverDist = Mathf.Abs(z - LevelLayout.RiverCenterZ(x));
                    float edge = half - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
                    float roll = (float)rng.NextDouble();

                    int[] species;
                    if (forest > 0.5f) { if (roll > 0.8f) continue; species = fir; }
                    else if (riverDist > 16f && riverDist < 26f) { if (roll > 0.3f) continue; species = willow; }
                    else if (edge < 26f) { if (roll > 0.55f) continue; species = fir; }
                    else
                    {
                        if (roll > 0.16f) continue;
                        species = rng.NextDouble() < 0.4 ? blossom : broadleaf;
                    }
                    if (species.Length == 0) continue;

                    float heightScale = Mathf.Lerp(0.8f, 1.3f, (float)rng.NextDouble());
                    trees.Add(new TreeInstance
                    {
                        prototypeIndex = species[rng.Next(species.Length)],
                        position = ToNormalized(terrain, x, z),
                        heightScale = heightScale,
                        widthScale = heightScale * Mathf.Lerp(0.9f, 1.1f, (float)rng.NextDouble()),
                        rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                        color = Color.white,
                        lightmapColor = Color.white
                    });
                }
            }

            data.SetTreeInstances(trees.ToArray(), true);
            terrain.treeDistance = 220f;
            terrain.treeBillboardDistance = 120f;
            Debug.Log($"[Forest Level] {trees.Count} trees placed.");
        }

        private static int[] AddTrees(List<TreePrototype> protos, params string[] names)
        {
            var indices = new List<int>();
            foreach (string n in names)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(P + n + ".prefab");
                if (prefab == null) { Debug.LogWarning($"[Forest Level] Missing tree {n}"); continue; }
                indices.Add(protos.Count);
                protos.Add(new TreePrototype { prefab = prefab, bendFactor = 0f });
            }
            return indices.ToArray();
        }

        // ------------------------------------------------------------------
        // Grass and flowers (terrain details)
        // ------------------------------------------------------------------
        private static void PaintDetails(Terrain terrain, System.Random rng)
        {
            TerrainData data = terrain.terrainData;
            string[] grassNames = { "Grass_01", "Grass_02", "Grass_03" };
            string[] flowerNames = { "FlowerMeadow_Pink", "FlowerMeadow_Purple", "FlowerMeadow_White", "FlowerMeadow_OrangePinkRedPurpleBlue", "FlowerMeadow_Blue" };

            var protos = new List<DetailPrototype>();
            foreach (string n in grassNames) protos.Add(Detail(n, 0.8f, 1.4f));
            int firstFlower = protos.Count;
            foreach (string n in flowerNames) protos.Add(Detail(n, 0.8f, 1.2f));
            protos.RemoveAll(p => p.prototype == null);
            data.detailPrototypes = protos.ToArray();
            // Values in the detail maps = number of instances per cell (not a coverage percentage)
            data.SetDetailScatterMode(DetailScatterMode.InstanceCountMode);

            int res = data.detailResolution;
            var layers = new int[protos.Count][,];
            for (int i = 0; i < layers.Length; i++) layers[i] = new int[res, res];

            for (int zi = 0; zi < res; zi++)
            {
                for (int xi = 0; xi < res; xi++)
                {
                    float u = (xi + 0.5f) / res, v = (zi + 0.5f) / res;
                    float x = LevelLayout.TerrainOrigin.x + u * LevelLayout.Size;
                    float z = LevelLayout.TerrainOrigin.z + v * LevelLayout.Size;
                    if (LevelLayout.PathMask(x, z) > 0.3f || LevelLayout.RiverCarve(x, z) > 0.05f) continue;
                    if (data.GetSteepness(u, v) > 32f) continue;
                    if (LevelLayout.Disc(x, z, LevelLayout.Ruins, 11f, 1f) > 0.5f || LevelLayout.Disc(x, z, LevelLayout.Sanctuary, 11f, 1f) > 0.5f) continue;

                    // Grass: noise patches, a bit thinner in the forest
                    float noise = Mathf.PerlinNoise(x * 0.06f, z * 0.06f);
                    float forest = LevelLayout.Disc(x, z, LevelLayout.Forest, LevelLayout.ForestRadius - 4f, 6f);
                    int grassCount = Mathf.RoundToInt(Mathf.Lerp(0f, 3f, noise) * (1f - 0.6f * forest));
                    if (grassCount > 0 && firstFlower > 0) layers[rng.Next(firstFlower)][zi, xi] = grassCount;

                    // Flowers: meadow around the start, around the sanctuary and in random sunny patches
                    float meadow = Mathf.Max(LevelLayout.Disc(x, z, LevelLayout.Start, 30f, 10f),
                                   Mathf.Max(LevelLayout.Disc(x, z, LevelLayout.Sanctuary, 26f, 8f),
                                             Mathf.Clamp01((Mathf.PerlinNoise(x * 0.03f + 50f, z * 0.03f) - 0.62f) * 4f)));
                    meadow *= 1f - forest;
                    int flowerKinds = protos.Count - firstFlower;
                    if (flowerKinds > 0 && meadow > 0.2f && rng.NextDouble() < meadow * 0.35)
                    {
                        // Noise picks the flower colour, so colours form patches instead of confetti
                        float pick = Mathf.PerlinNoise(x * 0.05f, z * 0.05f + 90f);
                        int flowerLayer = firstFlower + Mathf.Clamp(Mathf.FloorToInt(pick * flowerKinds), 0, flowerKinds - 1);
                        layers[flowerLayer][zi, xi] = 1;
                    }
                }
            }

            for (int i = 0; i < layers.Length; i++) data.SetDetailLayer(0, 0, i, layers[i]);
            terrain.detailObjectDistance = 70f;
            terrain.detailObjectDensity = 0.8f;
        }

        private static DetailPrototype Detail(string name, float minScale, float maxScale)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(P + name + ".prefab");
            if (prefab == null) Debug.LogWarning($"[Forest Level] Missing detail {name}");
            return new DetailPrototype
            {
                prototype = prefab,
                usePrototypeMesh = true,
                useInstancing = true,
                renderMode = DetailRenderMode.VertexLit,
                minWidth = minScale, maxWidth = maxScale,
                minHeight = minScale, maxHeight = maxScale,
                noiseSpread = 0.4f,
                healthyColor = Color.white,
                dryColor = new Color(0.9f, 0.9f, 0.8f)
            };
        }

        // ------------------------------------------------------------------
        // Props: rocks, bushes, river plants
        // ------------------------------------------------------------------
        private static void PlaceProps(Terrain terrain, Transform parent, System.Random rng)
        {
            Transform rocks = Group(parent, "Rocks");
            Transform bushes = Group(parent, "Bushes");
            Transform river = Group(parent, "RiverPlants");
            Transform arena = Group(parent, "ArenaRing");
            float half = LevelLayout.Size / 2f - 12f;

            string[] rockNames = { "Rock_Big_01", "Rock_Big_02", "Rock_Big_03", "Rock_Medium_01", "Rock_Medium_02", "Rock_Medium_03",
                                   "Rock_Small_01", "Rock_Small_02", "Rock_Small_03", "Stone_Big_01", "Stone_Medium_02", "Stones_01", "Stones_02" };
            string[] bushNames = { "Bush_01_01", "Bush_01_02", "Bush_02_01", "Bush_02_02", "Bush_03_01", "Bush_03_02", "Plant_01", "Plant_03", "Plant_05", "Plant_07" };

            // Rocks: random, with a preference for being near the path (they frame it)
            for (int i = 0; i < 160; i++)
            {
                float x = Rand(rng, -half, half), z = Rand(rng, -half, half);
                float d = LevelLayout.DistanceToPath(new Vector2(x, z));
                if (d < 3.5f || (d > 14f && rng.NextDouble() < 0.6)) continue;
                if (IsBlocked(terrain, x, z, 1.5f, allowNearPath: true)) continue;
                Place(terrain, rockNames[rng.Next(rockNames.Length)], rocks, x, z, Rand(rng, 0.6f, 1.5f), rng, alignToGround: true, sink: 0.15f);
            }

            // Bushes and plants: forest edges and meadows
            for (int i = 0; i < 220; i++)
            {
                float x = Rand(rng, -half, half), z = Rand(rng, -half, half);
                if (IsBlocked(terrain, x, z, 3f)) continue;
                Place(terrain, bushNames[rng.Next(bushNames.Length)], bushes, x, z, Rand(rng, 0.8f, 1.4f), rng, alignToGround: false, sink: 0f);
            }

            // Reeds and cattails on the river banks, lily pads on the water
            string[] reeds = { "Reeds_01", "Reeds_02", "Reeds_03", "Cattail_01", "Cattail_02", "Cattail_03" };
            string[] lilies = { "LilyPads_01", "LilyPads_02", "LilyPads_03", "Waterlily_01", "Waterlily_02" };
            for (int i = 0; i < 140; i++)
            {
                float x = Rand(rng, -half, half);
                if (Mathf.Abs(x) < 6f) continue; // keep the crossing clear
                float centre = LevelLayout.RiverCenterZ(x);
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                if (i % 3 == 0)
                {
                    float z = centre + side * Rand(rng, 2f, 9f);
                    var lily = Instantiate(lilies[rng.Next(lilies.Length)], river);
                    if (lily == null) continue;
                    lily.transform.position = new Vector3(x, LevelLayout.WaterLevel + 0.02f, z);
                    lily.transform.rotation = Quaternion.Euler(0f, Rand(rng, 0f, 360f), 0f);
                }
                else
                {
                    float z = centre + side * Rand(rng, 12.5f, 15f);
                    Place(terrain, reeds[rng.Next(reeds.Length)], river, x, z, Rand(rng, 0.8f, 1.3f), rng, alignToGround: false, sink: 0.1f);
                }
            }

            // Ring of big rocks around the arena, with two openings for the path
            for (float angle = 0f; angle < 360f; angle += 24f)
            {
                Vector2 dir = new(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
                Vector2 pos = LevelLayout.Arena + dir * (LevelLayout.ArenaRadius + 2f);
                if (LevelLayout.DistanceToPath(pos) < 5f) continue;
                Place(terrain, rng.NextDouble() < 0.5 ? "Rock_Big_01" : "Rock_Big_02", arena, pos.x, pos.y, Rand(rng, 1.3f, 1.8f), rng, alignToGround: true, sink: 0.3f);
            }
        }

        // ------------------------------------------------------------------
        // Helpers
        // ------------------------------------------------------------------
        /// <summary>True if nothing should grow here (path, clearings, river, buildings, steep slopes).</summary>
        public static bool IsBlocked(Terrain terrain, float x, float z, float clearance, bool allowNearPath = false)
        {
            if (!allowNearPath && LevelLayout.DistanceToPath(new Vector2(x, z)) < 3.5f + clearance) return true;
            if (LevelLayout.Disc(x, z, LevelLayout.Start, LevelLayout.StartRadius + clearance, 0.01f) > 0.5f) return true;
            if (LevelLayout.Disc(x, z, LevelLayout.Arena, LevelLayout.ArenaRadius + clearance, 0.01f) > 0.5f) return true;
            if (LevelLayout.Disc(x, z, LevelLayout.Ruins, LevelLayout.RuinsPlateauRadius + clearance, 0.01f) > 0.5f) return true;
            if (LevelLayout.Disc(x, z, LevelLayout.Sanctuary, LevelLayout.SanctuaryRadius + 4f + clearance, 0.01f) > 0.5f) return true;
            if (LevelLayout.RiverCarve(x, z) > 0.02f) return true;

            Vector3 n = ToNormalized(terrain, x, z);
            if (n.x < 0f || n.x > 1f || n.z < 0f || n.z > 1f) return true;
            return terrain.terrainData.GetSteepness(n.x, n.z) > 32f;
        }

        private static Vector3 ToNormalized(Terrain terrain, float x, float z)
        {
            float u = (x - LevelLayout.TerrainOrigin.x) / LevelLayout.Size;
            float v = (z - LevelLayout.TerrainOrigin.z) / LevelLayout.Size;
            float h = terrain.terrainData.GetInterpolatedHeight(Mathf.Clamp01(u), Mathf.Clamp01(v)) / LevelLayout.MaxHeight;
            return new Vector3(u, h, v);
        }

        private static GameObject Place(Terrain terrain, string prefabName, Transform parent, float x, float z, float scale,
                                        System.Random rng, bool alignToGround, float sink)
        {
            GameObject go = Instantiate(prefabName, parent);
            if (go == null) return null;
            float y = terrain.SampleHeight(new Vector3(x, 0f, z)) + terrain.transform.position.y - sink * scale;
            go.transform.position = new Vector3(x, y, z);
            Quaternion yaw = Quaternion.Euler(0f, Rand(rng, 0f, 360f), 0f);
            if (alignToGround)
            {
                Vector3 n = ToNormalized(terrain, x, z);
                Vector3 normal = terrain.terrainData.GetInterpolatedNormal(n.x, n.z);
                go.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal) * yaw;
            }
            else go.transform.rotation = yaw;
            go.transform.localScale = Vector3.one * scale;
            go.isStatic = true;
            return go;
        }

        private static GameObject Instantiate(string prefabName, Transform parent)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(P + prefabName + ".prefab");
            if (prefab == null) { Debug.LogWarning($"[Forest Level] Missing prefab {prefabName}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            return go;
        }

        private static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        private static float Rand(System.Random rng, float min, float max) => min + (float)rng.NextDouble() * (max - min);
    }
}
