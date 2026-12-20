using UnityEditor;
using UnityEngine;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// SKILL 6 - Terrain sculpting, heightmaps and terrain texture layers.
    ///
    /// 1. HEIGHTMAP: for every heightmap sample we compute LevelLayout.Height(x, z)
    ///    (Perlin hills + border mountains + plateaus + carved river) and normalise it by MaxHeight.
    /// 2. TEXTURE LAYERS (splatmap): for every alphamap texel we compute a weight per layer
    ///    from rules (slope from GetSteepness, height, distance to the path, zones) and normalise
    ///    so the weights sum to 1:
    ///       Grass everywhere, Forest floor in the dark forest, Dirt on the path,
    ///       Rock on steep slopes and mountains, Sand on river banks, Cobblestone in the ruins
    ///       and sanctuary, Dirt &amp; stone in the arena.
    /// </summary>
    public static class TerrainBuilder
    {
        private const string LayerFolder = "Assets/Idyllic Fantasy Nature/Terrain Layer/";
        private const int HeightRes = 513;
        private const int AlphaRes = 512;

        // Layer indices
        private const int Grass = 0, ForestFloor = 1, Dirt = 2, Rock = 3, Sand = 4, Cobble = 5, DirtStone = 6;

        public static Terrain Build(string dataPath)
        {
            var data = new TerrainData
            {
                heightmapResolution = HeightRes,
                alphamapResolution = AlphaRes,
                baseMapResolution = 1024,
                size = new Vector3(LevelLayout.Size, LevelLayout.MaxHeight, LevelLayout.Size)
            };
            data.SetDetailResolution(256, 16);

            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(data, dataPath);

            SculptHeights(data);
            PaintLayers(data);

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = "Terrain";
            go.transform.position = LevelLayout.TerrainOrigin;
            go.isStatic = true;

            Terrain terrain = go.GetComponent<Terrain>();
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 120f;
            terrain.drawInstanced = true;
            EditorUtility.SetDirty(data);
            return terrain;
        }

        // ------------------------------------------------------------------
        private static void SculptHeights(TerrainData data)
        {
            int res = data.heightmapResolution;
            var heights = new float[res, res]; // [z, x]
            for (int zi = 0; zi < res; zi++)
            {
                for (int xi = 0; xi < res; xi++)
                {
                    Vector2 w = ToWorld(xi, zi, res);
                    heights[zi, xi] = Mathf.Clamp01(LevelLayout.Height(w.x, w.y) / LevelLayout.MaxHeight);
                }
            }
            data.SetHeights(0, 0, heights);
        }

        private static void PaintLayers(TerrainData data)
        {
            data.terrainLayers = new[]
            {
                Layer("Grass_Layer"), Layer("Forest_Layer"), Layer("Dirt_Layer"), Layer("Rock_Layer"),
                Layer("Sand_Layer"), Layer("Cobblestone_Layer"), Layer("Dirt_Stone_Layer")
            };

            int res = data.alphamapResolution;
            int layers = data.terrainLayers.Length;
            var maps = new float[res, res, layers];
            var w = new float[layers];

            for (int zi = 0; zi < res; zi++)
            {
                for (int xi = 0; xi < res; xi++)
                {
                    float u = xi / (res - 1f), v = zi / (res - 1f);
                    Vector2 p = ToWorld(xi, zi, res);
                    float height = data.GetInterpolatedHeight(u, v);
                    float steep = data.GetSteepness(u, v); // degrees

                    System.Array.Clear(w, 0, layers);
                    w[Grass] = 1f;

                    float forest = LevelLayout.Disc(p.x, p.y, LevelLayout.Forest, LevelLayout.ForestRadius - 6f, 8f);
                    w[ForestFloor] = forest * 2f;

                    // Patchy variation so big areas are not uniform
                    float patch = Mathf.PerlinNoise(p.x * 0.08f, p.y * 0.08f);
                    w[ForestFloor] += Mathf.Clamp01(patch - 0.65f) * 2f;

                    float distToRiver = Mathf.Abs(p.y - LevelLayout.RiverCenterZ(p.x));
                    float bank = 1f - LevelLayout.Smooth((distToRiver - 13f) / 4f);
                    bank *= height < LevelLayout.BaseHeight + 0.6f ? 1f : 0f;
                    w[Sand] = bank * 3f;

                    // Painted path is narrower (about 4 m) than the area kept free of trees
                    float pathDist = LevelLayout.DistanceToPath(p);
                    w[Dirt] = (1f - LevelLayout.Smooth((pathDist - 1.6f) / 1.4f)) * 4f;

                    w[Cobble] = Mathf.Max(LevelLayout.Disc(p.x, p.y, LevelLayout.Ruins, 10f, 2f),
                                          LevelLayout.Disc(p.x, p.y, LevelLayout.Sanctuary, 10f, 2f)) * 6f;
                    w[DirtStone] = LevelLayout.Disc(p.x, p.y, LevelLayout.Arena, LevelLayout.ArenaRadius - 2f, 4f) * 5f;

                    float rock = Mathf.InverseLerp(26f, 40f, steep) + Mathf.InverseLerp(LevelLayout.BaseHeight + 12f, LevelLayout.BaseHeight + 22f, height);
                    w[Rock] = Mathf.Clamp01(rock) * 8f;

                    float sum = 0f;
                    for (int i = 0; i < layers; i++) sum += w[i];
                    for (int i = 0; i < layers; i++) maps[zi, xi, i] = w[i] / sum;
                }
            }
            data.SetAlphamaps(0, 0, maps);
        }

        private static TerrainLayer Layer(string name)
        {
            var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(LayerFolder + name + ".terrainlayer");
            if (layer == null) Debug.LogWarning($"[Forest Level] Terrain layer not found: {name}");
            return layer;
        }

        /// <summary>Grid index -> world (x, z).</summary>
        private static Vector2 ToWorld(int xi, int zi, int res)
        {
            float x = LevelLayout.TerrainOrigin.x + xi / (res - 1f) * LevelLayout.Size;
            float z = LevelLayout.TerrainOrigin.z + zi / (res - 1f) * LevelLayout.Size;
            return new Vector2(x, z);
        }
    }
}
