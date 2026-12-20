using UnityEditor;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// Builds a magic portal (used in the forest sanctuary and at the arrival point of the sky level):
    ///  - a vertical ring of 16 carved stone blocks (ProBuilder cubes) on a round base,
    ///  - rune insets on every other block (emission driven by Portal.cs),
    ///  - the swirling vortex: a quad with the custom PortalVortex shader,
    ///  - point light, inward swirl particles, arrival burst, trigger volume.
    /// </summary>
    public static class PortalFactory
    {
        public const float RingRadius = 3f;
        public const float RingCentreHeight = 3.3f;

        public static Portal Build(Transform parent, Vector3 basePosition, Quaternion rotation,
                                   string targetScene, string title, string subtitle, bool startActive)
        {
            Material stone = EffectsFactory.DarkStone;
            Material rune = EffectsFactory.Rune;
            Material vortexMat = EffectsFactory.LoadOrCreate("M_PortalVortex", Shader.Find("FinalProject/PortalVortex"));

            var root = new GameObject(string.IsNullOrEmpty(targetScene) ? "ArrivalPortal" : "Portal");
            root.transform.SetParent(parent, false);
            root.transform.SetPositionAndRotation(basePosition, rotation);

            // Round base
            ProBuilderMesh basePlate = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 20, RingRadius + 0.7f, 0.25f, 0);
            Finish(basePlate, "Base", EffectsFactory.Stone, root.transform, new Vector3(0f, 0.125f, 0f));

            // Two legs: the bottom of the ring is open so the golem can walk through
            foreach (float side in new[] { -1f, 1f })
            {
                ProBuilderMesh leg = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.9f, 1.4f, 1f));
                Finish(leg, side < 0 ? "LegLeft" : "LegRight", stone, root.transform, new Vector3(side * 2.25f, 0.95f, 0f));
            }

            // Ring of blocks in the local XY plane (the portal faces +Z)
            const int blocks = 16;
            var runes = new System.Collections.Generic.List<Renderer>();
            for (int i = 0; i < blocks; i++)
            {
                float a = i * Mathf.PI * 2f / blocks;
                if (Mathf.Sin(a) < -0.75f) continue; // open at the bottom (arch)
                Vector3 local = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f) * RingRadius + Vector3.up * RingCentreHeight;
                Quaternion tangent = Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg);
                float size = i % 4 == 0 ? 1.25f : 1f; // bigger "keystones"
                ProBuilderMesh block = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.85f * size, 1.25f, 0.9f * size));
                GameObject b = Finish(block, $"Block_{i:00}", stone, root.transform, local, tangent);

                if (i % 2 == 0)
                {
                    // Glowing rune inset on both faces of the block
                    foreach (float side in new[] { -1f, 1f })
                    {
                        ProBuilderMesh inset = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.38f, 0.6f, 0.06f));
                        GameObject r = Finish(inset, "Rune", rune, b.transform, Vector3.zero, Quaternion.identity, collider: false);
                        r.transform.localPosition = new Vector3(0f, 0f, side * (0.46f * size));
                        r.transform.localRotation = Quaternion.identity;
                        runes.Add(r.GetComponent<Renderer>());
                    }
                }
            }

            // Vortex surface
            var vortexPivot = new GameObject("Vortex").transform;
            vortexPivot.SetParent(root.transform, false);
            vortexPivot.localPosition = Vector3.up * RingCentreHeight;
            GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Object.DestroyImmediate(quad.GetComponent<Collider>());
            quad.name = "VortexSurface";
            quad.transform.SetParent(vortexPivot, false);
            quad.transform.localScale = Vector3.one * (RingRadius * 2f - 0.4f);
            var qr = quad.GetComponent<MeshRenderer>();
            qr.sharedMaterial = vortexMat;
            qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Light and particles
            var lightGo = new GameObject("PortalLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, RingCentreHeight, 0.8f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.65f, 0.45f, 1f);
            light.range = 14f;
            light.shadows = LightShadows.None;

            ParticleSystem swirl = Swirl(root.transform);
            ParticleSystem burst = EffectsFactory.CrystalBurst(vortexPivot, new Color(0.7f, 0.5f, 1f));

            // Trigger: walking through the ring
            var trigger = root.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = new Vector3(0f, RingCentreHeight - 0.4f, 0f);
            trigger.size = new Vector3(RingRadius * 1.5f, RingRadius * 1.6f, 1.2f);

            var portal = root.AddComponent<Portal>();
            var so = new SerializedObject(portal);
            so.FindProperty("targetScene").stringValue = targetScene ?? "";
            so.FindProperty("targetTitle").stringValue = title ?? "";
            so.FindProperty("targetSubtitle").stringValue = subtitle ?? "";
            so.FindProperty("startActive").boolValue = startActive;
            so.FindProperty("vortex").objectReferenceValue = vortexPivot;
            so.FindProperty("vortexRenderer").objectReferenceValue = qr;
            SerializedProperty runeProp = so.FindProperty("runeRenderers");
            runeProp.arraySize = runes.Count;
            for (int i = 0; i < runes.Count; i++) runeProp.GetArrayElementAtIndex(i).objectReferenceValue = runes[i];
            so.FindProperty("portalLight").objectReferenceValue = light;
            so.FindProperty("swirl").objectReferenceValue = swirl;
            so.FindProperty("burst").objectReferenceValue = burst;
            so.ApplyModifiedPropertiesWithoutUndo();
            return portal;
        }

        /// <summary>Sparks spawned on the ring that are sucked toward the centre of the vortex.</summary>
        private static ParticleSystem Swirl(Transform root)
        {
            ParticleSystem ps = EffectsFactory.New("Swirl", root, EffectsFactory.additive);
            ps.transform.localPosition = Vector3.up * RingCentreHeight;
            var main = ps.main;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;
            main.startLifetime = 1.4f;
            main.startSpeed = -2.1f; // negative = toward the centre of the circle
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.18f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.6f, 0.4f, 1f), new Color(0.3f, 1f, 1f));
            main.maxParticles = 300;
            var emission = ps.emission;
            emission.rateOverTime = 70f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = RingRadius - 0.3f;
            shape.radiusThickness = 0f;
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.Local;
            vel.orbitalZ = new ParticleSystem.MinMaxCurve(2.5f);
            EffectsFactory.FadeInOut(ps);
            return ps;
        }

        internal static GameObject Finish(ProBuilderMesh mesh, string name, Material material, Transform parent,
                                          Vector3 localPosition, Quaternion? localRotation = null, bool collider = true)
        {
            mesh.SetMaterial(mesh.faces, material);
            mesh.ToMesh();
            mesh.Refresh();
            GameObject go = mesh.gameObject;
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = localRotation ?? Quaternion.identity;
            if (collider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = go.GetComponent<MeshFilter>().sharedMesh;
            }
            return go;
        }
    }
}
