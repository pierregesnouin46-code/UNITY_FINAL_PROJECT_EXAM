using UnityEngine;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Shared description of the level: key locations and the math that shapes the ground.
    /// All the builders read from here, so moving a zone only means changing one number.
    ///
    /// Route: Clearing (start) -> River (crystal 1 on an island) -> Ruins on a plateau (crystal 2)
    ///        -> Dark forest arena (crystal 3) -> Sanctuary on a hill (opens with 3 crystals).
    /// World coordinates in metres, terrain centred on (0,0).
    /// </summary>
    public static class LevelLayout
    {
        public const float Size = 240f;          // terrain width/length
        public const float MaxHeight = 50f;      // terrain height range
        public const float BaseHeight = 10f;     // normal ground level
        public static readonly Vector3 TerrainOrigin = new(-Size / 2f, 0f, -Size / 2f);

        // ---- Zones (x, z) ----
        public static readonly Vector2 Start = new(0f, -95f);
        public const float StartRadius = 14f;

        public const float RiverZ = -45f;             // river axis
        public const float RiverFullHalfWidth = 11f;  // full depth inside this distance
        public const float RiverBankWidth = 5f;       // slope of the banks
        public const float RiverDepth = 5f;
        public static float WaterLevel => BaseHeight - 1.6f;
        public static readonly Vector2 Island = new(0f, -45f);
        public const float IslandRadius = 3.5f;
        public const float IslandFade = 1.2f;                 // short, so the platforms dock on flat ground
        public static float IslandTop => WaterLevel + 0.35f;  // low flat islet, level with the platforms

        public static readonly Vector2 Ruins = new(42f, 8f);
        public const float RuinsPlateauRadius = 17f;
        public const float RuinsPlateauFade = 16f;
        public const float RuinsHeight = 6f;

        public static readonly Vector2 Forest = new(-42f, 38f);
        public const float ForestRadius = 34f;
        public static readonly Vector2 Arena = new(-42f, 42f);
        public const float ArenaRadius = 12f;

        public static readonly Vector2 Sanctuary = new(0f, 92f);
        public const float SanctuaryRadius = 14f;
        public const float SanctuaryFade = 12f;
        public const float SanctuaryHeight = 4f;

        /// <summary>The walking route, used for the dirt path and to keep it free of trees.</summary>
        public static readonly Vector2[] Path =
        {
            new(0f, -95f), new(0f, -62f), new(0f, -45f), new(0f, -28f), new(18f, -16f),
            new(32f, -8f), new(42f, -6f), new(42f, 8f), new(42f, -6f), new(32f, -4f), new(26f, 8f),
            new(4f, 24f), new(-22f, 30f), new(-42f, 42f), new(-34f, 62f), new(-14f, 76f), new(0f, 92f)
        };

        // ------------------------------------------------------------------
        // Height function (metres) - SKILL 6
        // ------------------------------------------------------------------
        public static float Height(float x, float z)
        {
            float path = PathMask(x, z);

            // 1. Gentle rolling hills (fractal Perlin noise), flattened near the path.
            float h = BaseHeight + (Fbm(x * 0.017f, z * 0.017f) - 0.5f) * 7f * (1f - 0.75f * path);
            h = Mathf.Max(h, BaseHeight - 1f); // no accidental dips below the water level

            // 2. Mountains along the border keep the player inside the map.
            float edge = Size / 2f - Mathf.Max(Mathf.Abs(x), Mathf.Abs(z));
            float mountain = 1f - Mathf.Clamp01(edge / 30f);
            h += mountain * mountain * (24f + Fbm(x * 0.05f + 40f, z * 0.05f) * 14f);

            // 3. Flat areas (start clearing, arena).
            h = Mathf.Lerp(h, BaseHeight, Disc(x, z, Start, StartRadius, 10f));
            h = Mathf.Lerp(h, BaseHeight + 0.3f, Disc(x, z, Arena, ArenaRadius, 8f));

            // 4. Plateaus for the ruins and the sanctuary.
            h = Mathf.Lerp(h, BaseHeight + RuinsHeight, Disc(x, z, Ruins, RuinsPlateauRadius, RuinsPlateauFade));
            h = Mathf.Lerp(h, BaseHeight + SanctuaryHeight, Disc(x, z, Sanctuary, SanctuaryRadius, SanctuaryFade));

            // 5. River carved through the valley, except the island.
            float carve = RiverCarve(x, z);
            h = Mathf.Lerp(h, BaseHeight - RiverDepth, carve);

            // 6. The island is a low flat islet at the height of the moving platforms.
            h = Mathf.Lerp(h, IslandTop, IslandMask(x, z));

            return h;
        }

        /// <summary>River centre line meanders a little but crosses x = 0 exactly at RiverZ.</summary>
        public static float RiverCenterZ(float x) => RiverZ + Mathf.Sin(x * 0.045f) * 4f;

        /// <summary>1 in the river bed, 0 on dry land.</summary>
        public static float RiverCarve(float x, float z)
        {
            float dz = Mathf.Abs(z - RiverCenterZ(x));
            float carve = 1f - Smooth((dz - RiverFullHalfWidth) / RiverBankWidth);
            carve *= Smooth((Vector2.Distance(new Vector2(x, z), Island) - IslandRadius) / IslandFade);
            return Mathf.Clamp01(carve);
        }

        /// <summary>1 on the island, 0 in the water around it.</summary>
        public static float IslandMask(float x, float z)
            => 1f - Smooth((Vector2.Distance(new Vector2(x, z), Island) - IslandRadius) / IslandFade);

        // ------------------------------------------------------------------
        // Masks
        // ------------------------------------------------------------------
        /// <summary>1 on the path, 0 more than 5 m away.</summary>
        public static float PathMask(float x, float z)
        {
            float d = DistanceToPath(new Vector2(x, z));
            return 1f - Smooth((d - 2.5f) / 2.5f);
        }

        public static float DistanceToPath(Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i < Path.Length - 1; i++)
                best = Mathf.Min(best, DistanceToSegment(p, Path[i], Path[i + 1]));
            return best;
        }

        /// <summary>1 inside radius, fades to 0 over 'fade' metres.</summary>
        public static float Disc(float x, float z, Vector2 centre, float radius, float fade)
        {
            float d = Vector2.Distance(new Vector2(x, z), centre);
            return 1f - Smooth((d - radius) / Mathf.Max(0.01f, fade));
        }

        public static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        public static float Fbm(float x, float z)
        {
            float sum = 0f, amp = 0.5f, freq = 1f;
            for (int i = 0; i < 4; i++)
            {
                sum += Mathf.PerlinNoise(x * freq + 13.1f, z * freq + 7.7f) * amp;
                freq *= 2f;
                amp *= 0.5f;
            }
            return sum / 0.9375f;
        }

        private static float DistanceToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }
}
