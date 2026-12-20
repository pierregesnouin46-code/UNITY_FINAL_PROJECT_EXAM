using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Creates the materials and the particle systems of the level.
    /// SKILL 38 - Particle systems integrated with gameplay, all configured from code
    /// (main, emission, shape, colour/size over lifetime, noise modules):
    ///   CrystalBurst (awakening), CrystalSparkles (awake crystal), Fireflies (night only),
    ///   DoorDust (stone doors), WaterSplash (falling in the river).
    /// </summary>
    public static class EffectsFactory
    {
        public const string Gen = "Assets/_World/Generated";
        private const string Tex = "Assets/Idyllic Fantasy Nature/Textures/";

        public static Material Stone, MossyStone, DarkStone, Rune, Crystal, Wood;
        public static Material additive, alpha, firefly;

        public static void CreateMaterials()
        {
            EnsureFolder(Gen);
            Stone = Lit("M_RuinStone", Tex + "Ground/Cobblestone/Cobblestone_Albedo.png", Tex + "Ground/Cobblestone/Cobblestone_Normal.png", new Color(0.85f, 0.85f, 0.8f), 0.15f);
            MossyStone = Lit("M_MossyStone", Tex + "Cliff/Cliff_Albedo.png", Tex + "Cliff/Cliff_Normal.png", Color.white, 0.1f);
            DarkStone = Lit("M_DarkStone", Tex + "Ground/Rock/Rock_Albedo.png", Tex + "Ground/Rock/Rock_Normal.png", new Color(0.45f, 0.47f, 0.5f), 0.2f);
            Wood = Lit("M_Wood", Tex + "Ground/Dirt/Dirt_01_Albedo.png", null, new Color(0.45f, 0.3f, 0.2f), 0.1f);

            // Rune: dark stone whose emission is driven at runtime by CrystalObjective (SKILL 37)
            Rune = Lit("M_Rune", Tex + "Ground/Rock/Rock_Albedo.png", Tex + "Ground/Rock/Rock_Normal.png", new Color(0.3f, 0.32f, 0.35f), 0.3f);
            Rune.EnableKeyword("_EMISSION");
            Rune.SetColor("_EmissionColor", Color.black);
            Rune.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;

            // Crystal: custom shader (SKILL 39)
            Crystal = LoadOrCreate("M_Crystal", Shader.Find("FinalProject/CrystalEnergy"));
            Crystal.SetColor("_EmissionColor", new Color(0.3f, 4f, 1.2f));

            Texture2D soft = SoftParticleTexture();
            additive = Particle("M_ParticleAdditive", soft, true, Color.white);
            alpha = Particle("M_ParticleAlpha", soft, false, Color.white);
            firefly = Particle("M_Firefly", soft, true, new Color(2.5f, 3f, 1.2f));
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------
        // Particle systems
        // ------------------------------------------------------------------
        public static ParticleSystem CrystalBurst(Transform parent, Color color)
        {
            ParticleSystem ps = New("CrystalBurst", parent, additive);
            var main = ps.main;
            main.duration = 1f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
            main.startColor = color;
            main.gravityModifier = 0.4f;
            main.maxParticles = 200;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 90), new ParticleSystem.Burst(0.25f, 40) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.4f;

            FadeOut(ps);
            Shrink(ps);
            return ps;
        }

        public static ParticleSystem CrystalSparkles(Transform parent, Color color)
        {
            ParticleSystem ps = New("CrystalSparkles", parent, additive);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 3f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.2f, 0.8f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.12f);
            main.startColor = color;
            main.gravityModifier = -0.05f; // float up slowly

            var emission = ps.emission;
            emission.rateOverTime = 14f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 25f;
            shape.radius = 0.6f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.3f;
            noise.frequency = 0.5f;

            FadeInOut(ps);
            return ps;
        }

        public static ParticleSystem Fireflies(Transform parent, Vector3 areaSize)
        {
            ParticleSystem ps = New("Fireflies", parent, firefly);
            var main = ps.main;
            main.loop = true;
            main.prewarm = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(5f, 9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.1f, 0.4f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.16f);
            main.maxParticles = 500;

            var emission = ps.emission;
            emission.rateOverTime = 50f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = areaSize;

            var noise = ps.noise;
            noise.enabled = true;
            noise.strength = 0.8f;
            noise.frequency = 0.25f;
            noise.scrollSpeed = 0.2f;

            FadeInOut(ps);
            return ps;
        }

        public static ParticleSystem DoorDust(Transform parent, Vector3 boxSize)
        {
            ParticleSystem ps = New("DoorDust", parent, alpha);
            var main = ps.main;
            main.loop = false;
            main.duration = 2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.5f, 2.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.3f, 1.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.5f, 1.4f);
            main.startColor = new Color(0.55f, 0.48f, 0.38f, 0.6f);
            main.gravityModifier = -0.02f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 40), new ParticleSystem.Burst(0.6f, 30), new ParticleSystem.Burst(1.2f, 20) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = boxSize;

            FadeOut(ps);
            return ps;
        }

        public static ParticleSystem WaterSplash(Transform parent)
        {
            ParticleSystem ps = New("WaterSplash", parent, alpha);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.5f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.2f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.15f, 0.4f);
            main.startColor = new Color(0.8f, 0.92f, 1f, 0.8f);
            main.gravityModifier = 1.3f;

            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 30f;
            shape.radius = 0.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            FadeOut(ps);
            return ps;
        }

        public static ParticleSystem New(string name, Transform parent, Material material)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            return ps;
        }

        public static void FadeOut(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        public static void FadeInOut(ParticleSystem ps)
        {
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
        }

        public static void Shrink(ParticleSystem ps)
        {
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
        }

        // ------------------------------------------------------------------
        // Materials
        // ------------------------------------------------------------------
        public static Material Lit(string name, string albedoPath, string normalPath, Color tint, float smoothness)
        {
            Material m = LoadOrCreate(name, Shader.Find("Universal Render Pipeline/Lit"));
            var albedo = string.IsNullOrEmpty(albedoPath) ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(albedoPath);
            if (albedo != null) m.SetTexture("_BaseMap", albedo);
            m.SetColor("_BaseColor", tint);
            m.SetFloat("_Smoothness", smoothness);
            if (normalPath != null)
            {
                var normal = AssetDatabase.LoadAssetAtPath<Texture2D>(normalPath);
                if (normal != null)
                {
                    m.SetTexture("_BumpMap", normal);
                    m.EnableKeyword("_NORMALMAP");
                }
            }
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material Particle(string name, Texture2D texture, bool isAdditive, Color baseColor)
        {
            Material m = LoadOrCreate(name, Shader.Find("Universal Render Pipeline/Particles/Unlit"));
            m.SetTexture("_BaseMap", texture);
            m.SetColor("_BaseColor", baseColor);
            m.SetFloat("_Surface", 1f); // transparent
            m.SetFloat("_Blend", isAdditive ? 2f : 0f);
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", isAdditive ? (float)BlendMode.One : (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static Material LoadOrCreate(string name, Shader shader)
        {
            string path = $"{Gen}/{name}.mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(shader != null ? shader : Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(m, path);
            }
            else if (shader != null && m.shader != shader) m.shader = shader;
            return m;
        }

        /// <summary>Generates a soft round particle texture (radial falloff) and imports it.</summary>
        public static Texture2D SoftParticleTexture()
        {
            string path = $"{Gen}/T_SoftParticle.png";
            var existing = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            if (existing != null) return existing;

            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(path);
            var importer = (TextureImporter)AssetImporter.GetAtPath(path);
            importer.alphaIsTransparency = true;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.SaveAndReimport();
            return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }
    }
}
