using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.ProBuilder;
using UnityEngine.ProBuilder.MeshOperations;

namespace FinalProject.World.EditorTools
{
    /// <summary>
    /// SKILL 2 - ProBuilder-based 3D modelling and level construction.
    /// SKILL 1 - Modular level design with reusable prefabs and prefab VARIANTS.
    ///
    /// ProBuilder is used through its API (same tool as the ProBuilder window, but scripted):
    ///  - shapes: ShapeGenerator.GenerateCube / Cylinder / Arch / Stair / Pipe
    ///  - mesh editing: TranslateVertices (move the pivot), Extrude (wall tops), DeleteFaces
    ///    (opening in the sanctuary ring wall), SetMaterial, ToMesh + Refresh.
    /// The objects stay editable ProBuilder meshes in the scene (ProBuilder window works on them).
    ///
    /// Modular prefabs saved in Assets/_World/Prefabs, then reused all over the level:
    ///   CrystalShrine        -> variants CrystalShrine_River, CrystalShrine_Forest
    ///   RuinWall             -> variants RuinWall_Broken, RuinWall_Tall
    ///   SanctuaryPillar      -> variant  SanctuaryPillar_Rune (adds a glowing rune band)
    ///   StonePlatform (moving platform)
    /// </summary>
    public static class StructureBuilder
    {
        public const string PrefabFolder = "Assets/_World/Prefabs";

        public class Result
        {
            public readonly List<AwakenCrystal> Crystals = new();
            public readonly List<Renderer> Runes = new();
            public StoneDoor SanctuaryGate;
            public Portal Portal;
            public readonly List<Transform> RespawnPoints = new();
        }

        private static Mesh crystalMesh;

        // ==================================================================
        // Modular prefabs (SKILL 1)
        // ==================================================================
        public static void CreatePrefabs()
        {
            EffectsFactory.EnsureFolder(PrefabFolder);
            crystalMesh = CreateCrystalMesh();

            // ---- Crystal shrine + variants ----
            GameObject shrine = BuildCrystalShrine(new Color(0.3f, 1f, 0.45f));
            GameObject shrineAsset = SavePrefab(shrine, "CrystalShrine");
            SaveVariant(shrineAsset, "CrystalShrine_River", v =>
            {
                Light l = v.GetComponentInChildren<Light>();
                l.color = new Color(0.3f, 0.9f, 1f);
                l.range = 11f;
            });
            SaveVariant(shrineAsset, "CrystalShrine_Forest", v =>
            {
                Light l = v.GetComponentInChildren<Light>();
                l.color = new Color(0.45f, 1f, 0.3f);
                l.range = 16f; // brighter in the dark forest
                v.transform.Find("Pedestal").GetComponent<MeshRenderer>().sharedMaterial = EffectsFactory.MossyStone;
            });

            // ---- Ruin wall + variants ----
            GameObject wall = BuildRuinWall();
            GameObject wallAsset = SavePrefab(wall, "RuinWall");
            SaveVariant(wallAsset, "RuinWall_Broken", v =>
            {
                v.transform.localScale = new Vector3(1f, 0.55f, 1f);
                v.transform.localRotation = Quaternion.Euler(0f, 0f, 3f);
            });
            SaveVariant(wallAsset, "RuinWall_Tall", v => v.transform.localScale = new Vector3(1f, 1.35f, 1f));

            // ---- Sanctuary pillar + rune variant ----
            GameObject pillar = BuildPillar();
            GameObject pillarAsset = SavePrefab(pillar, "SanctuaryPillar");
            SaveVariant(pillarAsset, "SanctuaryPillar_Rune", v =>
            {
                ProBuilderMesh band = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.62f, 0.5f, 0);
                Finish(band, "Rune", EffectsFactory.Rune, v.transform, v.transform.position + Vector3.up * 2.6f, Quaternion.identity, collider: false);
            });

            // ---- Moving stone platform ----
            ProBuilderMesh plat = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(3.2f, 0.6f, 3.2f));
            Finish(plat, "StonePlatform", EffectsFactory.MossyStone, null, Vector3.zero, Quaternion.identity, collider: false);
            plat.gameObject.AddComponent<BoxCollider>();
            plat.gameObject.AddComponent<MovingPlatform>();
            SavePrefab(plat.gameObject, "StonePlatform");

            AssetDatabase.SaveAssets();
        }

        private static GameObject BuildCrystalShrine(Color glow)
        {
            var root = new GameObject("CrystalShrine");

            // Pedestal: ProBuilder octagonal cylinder + smaller top
            ProBuilderMesh pedestal = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 1.3f, 0.8f, 0);
            Finish(pedestal, "Pedestal", EffectsFactory.Stone, root.transform, new Vector3(0f, 0.4f, 0f), Quaternion.identity);
            ProBuilderMesh top = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.95f, 0.3f, 0);
            Finish(top, "PedestalTop", EffectsFactory.DarkStone, root.transform, new Vector3(0f, 0.95f, 0f), Quaternion.Euler(0f, 22.5f, 0f));

            // Crystal cluster (procedural mesh + custom shader)
            var crystals = new GameObject("Crystals").transform;
            crystals.SetParent(root.transform, false);
            crystals.localPosition = new Vector3(0f, 1.1f, 0f);
            var renderers = new List<Renderer>
            {
                CrystalPiece(crystals, Vector3.zero, Vector3.zero, new Vector3(0.7f, 1.3f, 0.7f)),
                CrystalPiece(crystals, new Vector3(0.45f, 0f, 0.2f), new Vector3(0f, 0f, -25f), new Vector3(0.35f, 0.6f, 0.35f)),
                CrystalPiece(crystals, new Vector3(-0.35f, 0f, -0.3f), new Vector3(20f, 0f, 15f), new Vector3(0.3f, 0.5f, 0.3f))
            };

            var collider = root.AddComponent<CapsuleCollider>();
            collider.center = new Vector3(0f, 1.9f, 0f);
            collider.radius = 0.6f;
            collider.height = 2.2f;

            // Light (SKILL 36)
            var lightGo = new GameObject("CrystalLight");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 2.3f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = glow;
            light.range = 10f;
            light.intensity = 0.3f;
            light.shadows = LightShadows.None;

            // Particles (SKILL 38)
            ParticleSystem burst = EffectsFactory.CrystalBurst(root.transform, glow);
            burst.transform.localPosition = new Vector3(0f, 2f, 0f);
            ParticleSystem sparkles = EffectsFactory.CrystalSparkles(root.transform, glow);
            sparkles.transform.localPosition = new Vector3(0f, 1.2f, 0f);

            var crystal = root.AddComponent<AwakenCrystal>();
            var so = new SerializedObject(crystal);
            SerializedProperty arr = so.FindProperty("crystalRenderers");
            arr.arraySize = renderers.Count;
            for (int i = 0; i < renderers.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = renderers[i];
            so.FindProperty("crystalLight").objectReferenceValue = light;
            so.FindProperty("awakenBurst").objectReferenceValue = burst;
            so.FindProperty("idleSparkles").objectReferenceValue = sparkles;
            so.ApplyModifiedPropertiesWithoutUndo();
            return root;
        }

        private static Renderer CrystalPiece(Transform parent, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = new GameObject("Crystal");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            go.AddComponent<MeshFilter>().sharedMesh = crystalMesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = EffectsFactory.Crystal;
            return r;
        }

        private static GameObject BuildRuinWall()
        {
            // 6 m long, 4 m high, 1 m thick; pivot moved to the bottom with TranslateVertices
            ProBuilderMesh wall = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(6f, 4f, 1f));
            wall.TranslateVertices(Enumerable.Range(0, wall.vertexCount).ToArray(), Vector3.up * 2f);

            // Extrude the top face upward to make a coping stone on top of the wall (mesh editing)
            Face topFace = wall.faces.OrderByDescending(f => FaceCenter(wall, f).y).First();
            wall.Extrude(new[] { topFace }, ExtrudeMethod.FaceNormal, 0.35f);

            Finish(wall, "RuinWall", EffectsFactory.Stone, null, Vector3.zero, Quaternion.identity);
            return wall.gameObject;
        }

        private static GameObject BuildPillar()
        {
            ProBuilderMesh pillar = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 6, 0.5f, 4.5f, 2);
            pillar.TranslateVertices(Enumerable.Range(0, pillar.vertexCount).ToArray(), Vector3.up * 2.25f);
            Finish(pillar, "SanctuaryPillar", EffectsFactory.DarkStone, null, Vector3.zero, Quaternion.identity);

            ProBuilderMesh cap = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(1.4f, 0.35f, 1.4f));
            Finish(cap, "Cap", EffectsFactory.Stone, pillar.transform, new Vector3(0f, 4.65f, 0f), Quaternion.identity, collider: false);
            return pillar.gameObject;
        }

        // ==================================================================
        // Level structures
        // ==================================================================
        public static Result BuildLevel(Terrain terrain, Transform parent)
        {
            var result = new Result();
            BuildRiver(terrain, parent, result);
            BuildRuins(terrain, parent, result);
            BuildForestArena(terrain, parent, result);
            BuildSanctuary(terrain, parent, result);
            return result;
        }

        private static void BuildRiver(Terrain terrain, Transform parent, Result result)
        {
            Transform river = Group(parent, "River");

            // Water surface (asset prefab: plane with the Water shader graph)
            var waterPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Idyllic Fantasy Nature/Prefabs/Water.prefab");
            if (waterPrefab != null)
            {
                var water = (GameObject)PrefabUtility.InstantiatePrefab(waterPrefab, river);
                water.transform.position = new Vector3(0f, LevelLayout.WaterLevel, LevelLayout.RiverZ);
                water.transform.localScale = new Vector3(24f, 1f, 4.2f);
            }

            // Respawn points on both banks and on the island
            result.RespawnPoints.Add(Point(river, "Respawn_South", terrain, 0f, -64f));
            result.RespawnPoints.Add(Point(river, "Respawn_Island", terrain, 0f, -45f));
            result.RespawnPoints.Add(Point(river, "Respawn_North", terrain, 0f, -27f));

            // Trigger under the surface
            var trigger = new GameObject("WaterRespawnTrigger");
            trigger.transform.SetParent(river, false);
            trigger.transform.position = new Vector3(0f, LevelLayout.WaterLevel - 0.3f - 1.5f, LevelLayout.RiverZ);
            var box = trigger.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.size = new Vector3(LevelLayout.Size, 3f, 40f);
            var respawn = trigger.AddComponent<WaterRespawn>();
            ParticleSystem splash = EffectsFactory.WaterSplash(trigger.transform);
            var so = new SerializedObject(respawn);
            SerializedProperty pts = so.FindProperty("respawnPoints");
            pts.arraySize = result.RespawnPoints.Count;
            for (int i = 0; i < result.RespawnPoints.Count; i++) pts.GetArrayElementAtIndex(i).objectReferenceValue = result.RespawnPoints[i];
            so.FindProperty("splash").objectReferenceValue = splash;
            so.ApplyModifiedPropertiesWithoutUndo();

            // Two moving platforms: south bank <-> island <-> north bank
            float top = LevelLayout.WaterLevel + 0.3f - 0.3f; // centre = top - half thickness
            // Each platform stops 0.2 m inside the flat islet so the golem steps off onto level ground.
            float islandEdge = LevelLayout.IslandRadius - 0.2f, half = 1.6f, travel = 7.5f;
            float southEnd = LevelLayout.Island.y - islandEdge - half;   // centre when docked south of the island
            float northEnd = LevelLayout.Island.y + islandEdge + half;   // centre when docked north of the island
            SpawnPlatform(river, new Vector3(0f, top, southEnd - travel), new Vector3(0f, 0f, travel), 0f);
            SpawnPlatform(river, new Vector3(0f, top, northEnd), new Vector3(0f, 0f, travel), 0.5f);

            // Crystal 1 on the island
            result.Crystals.Add(SpawnShrine("CrystalShrine_River", river, terrain, LevelLayout.Island, 180f, "River crystal"));
        }

        private static void BuildRuins(Terrain terrain, Transform parent, Result result)
        {
            Transform ruins = Group(parent, "Ruins");
            Vector2 c = LevelLayout.Ruins;
            float y = LevelLayout.BaseHeight + LevelLayout.RuinsHeight;

            // Courtyard floor slab
            ProBuilderMesh floor = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(17f, 0.6f, 17f));
            Finish(floor, "CourtyardFloor", EffectsFactory.Stone, ruins, new Vector3(c.x, y - 0.1f, c.y + 8f), Quaternion.identity);

            // Walls from modular prefabs (square 16 x 16, door gap in the south wall)
            Vector3 centre = new(c.x, y + 0.2f, c.y + 8f);
            WallLine(ruins, centre + new Vector3(0f, 0f, 8f), 0f, new[] { "RuinWall", "RuinWall_Tall", "RuinWall_Broken" });
            WallLine(ruins, centre + new Vector3(8f, 0f, 0f), 90f, new[] { "RuinWall_Broken", "RuinWall", "RuinWall_Tall" });
            WallLine(ruins, centre + new Vector3(-8f, 0f, 0f), 90f, new[] { "RuinWall_Tall", "RuinWall", "RuinWall" });
            PlaceWall(ruins, "RuinWall", centre + new Vector3(-5.5f, 0f, -8f), 0f, 5f / 6f);
            PlaceWall(ruins, "RuinWall_Broken", centre + new Vector3(5.5f, 0f, -8f), 0f, 5f / 6f);

            // Corner pillars (ProBuilder cylinders)
            foreach (Vector2 corner in new[] { new Vector2(-8, -8), new Vector2(8, -8), new Vector2(-8, 8), new Vector2(8, 8) })
            {
                ProBuilderMesh p = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.8f, 5.5f, 1);
                Finish(p, "CornerPillar", EffectsFactory.MossyStone, ruins, centre + new Vector3(corner.x, 2.75f, corner.y), Quaternion.identity);
            }

            // Door frame: two pillars + ProBuilder arch
            Vector3 doorPos = centre + new Vector3(0f, 0f, -8f);
            foreach (float side in new[] { -2.8f, 2.8f })
            {
                ProBuilderMesh p = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 8, 0.55f, 4.4f, 0);
                Finish(p, "DoorPillar", EffectsFactory.DarkStone, ruins, doorPos + new Vector3(side, 2.2f, 0f), Quaternion.identity);
            }
            ProBuilderMesh arch = ShapeGenerator.GenerateArch(PivotLocation.Center, 180f, 3.4f, 0.8f, 1.2f, 10, true, true, true, true, true);
            Finish(arch, "DoorArch", EffectsFactory.DarkStone, ruins, Vector3.zero, Quaternion.identity);
            PlaceBottomCenter(arch.gameObject, doorPos + new Vector3(0f, 4.4f, 0f));

            // Stone door (slides into the ground)
            var doorRoot = new GameObject("RuinsDoor");
            doorRoot.transform.SetParent(ruins, false);
            doorRoot.transform.position = doorPos;
            ProBuilderMesh slab = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(4.6f, 4.3f, 0.7f));
            slab.TranslateVertices(Enumerable.Range(0, slab.vertexCount).ToArray(), Vector3.up * 2.15f);
            Finish(slab, "DoorSlab", EffectsFactory.MossyStone, doorRoot.transform, doorPos, Quaternion.identity);
            var door = doorRoot.AddComponent<StoneDoor>();
            ParticleSystem dust = EffectsFactory.DoorDust(doorRoot.transform, new Vector3(4.5f, 0.3f, 1f));
            dust.transform.localPosition = new Vector3(0f, 0.2f, -0.6f);
            SetRefs(door, ("door", slab.transform), ("dust", dust));
            var dso = new SerializedObject(door);
            dso.FindProperty("openOffset").vector3Value = new Vector3(0f, -4.4f, 0f);
            dso.ApplyModifiedPropertiesWithoutUndo();

            // Lever outside, left of the door
            Lever lever = BuildLever(ruins, doorPos + new Vector3(-4.5f, 0f, -3f));
            UnityEventTools.AddVoidPersistentListener(lever.onPulled, door.Open);

            // Crystal 2 in the courtyard
            result.Crystals.Add(SpawnShrine("CrystalShrine", ruins, null, new Vector2(c.x, c.y + 10f), 180f, "Ruins crystal", y + 0.2f));
        }

        private static void BuildForestArena(Terrain terrain, Transform parent, Result result)
        {
            Transform forest = Group(parent, "DarkForest");

            // Atmosphere zone: heavier fog and dim light inside the forest (SKILL 36/9)
            var zone = new GameObject("ForestAtmosphereZone");
            zone.transform.SetParent(forest, false);
            zone.transform.position = new Vector3(LevelLayout.Forest.x, LevelLayout.BaseHeight, LevelLayout.Forest.y);
            var col = zone.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(LevelLayout.ForestRadius * 1.7f, 30f, LevelLayout.ForestRadius * 1.7f);
            zone.AddComponent<AtmosphereZone>();

            // Crystal 3 in the middle of the arena (part 2 enemies will guard it)
            result.Crystals.Add(SpawnShrine("CrystalShrine_Forest", forest, terrain, LevelLayout.Arena, 200f, "Forest crystal"));
        }

        private static void BuildSanctuary(Terrain terrain, Transform parent, Result result)
        {
            Transform sanctuary = Group(parent, "Sanctuary");
            Vector2 c = LevelLayout.Sanctuary;
            float ground = LevelLayout.BaseHeight + LevelLayout.SanctuaryHeight;
            Vector3 centre = new(c.x, ground, c.y);

            // Round platform
            ProBuilderMesh platform = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 24, 9.5f, 1f, 0);
            Finish(platform, "Platform", EffectsFactory.Stone, sanctuary, centre + Vector3.up * 0.5f, Quaternion.identity);

            // Stairs up to the platform (south side)
            ProBuilderMesh stairs = ShapeGenerator.GenerateStair(PivotLocation.Center, new Vector3(4.4f, 1f, 3f), 5, true);
            Finish(stairs, "Stairs", EffectsFactory.Stone, sanctuary, Vector3.zero, Quaternion.identity);
            PlaceBottomFront(stairs.gameObject, centre + new Vector3(0f, 0f, -9.3f));

            // Ring wall (pipe) with an opening cut for the gate: DeleteFaces (mesh editing)
            ProBuilderMesh ring = ShapeGenerator.GeneratePipe(PivotLocation.Center, 9.4f, 3f, 0.7f, 32, 1);
            var gapFaces = ring.faces.Where(f =>
            {
                Vector3 fc = FaceCenter(ring, f);
                return fc.z < -6f && Mathf.Abs(fc.x) < 2.4f;
            }).ToList();
            if (gapFaces.Count > 0) ring.DeleteFaces(gapFaces);
            Finish(ring, "RingWall", EffectsFactory.MossyStone, sanctuary, centre + Vector3.up * 2.5f, Quaternion.identity);

            // Pillars from the modular prefabs: 3 rune pillars light up with the crystals
            float[] angles = { 210f, 270f, 330f, 30f, 90f, 150f };
            for (int i = 0; i < angles.Length; i++)
            {
                bool rune = i < 3;
                Vector3 pos = centre + Quaternion.Euler(0f, angles[i], 0f) * Vector3.forward * 7f + Vector3.up * 1f;
                GameObject pillar = PlacePrefab(rune ? "SanctuaryPillar_Rune" : "SanctuaryPillar", sanctuary, pos, Quaternion.identity);
                if (rune && pillar != null)
                {
                    Transform runeT = pillar.transform.Find("Rune");
                    if (runeT != null) result.Runes.Add(runeT.GetComponent<Renderer>());
                }
            }

            // Portal to the sky level (dormant until the three crystals are awake), facing the gate
            result.Portal = PortalFactory.Build(sanctuary, centre + new Vector3(0f, 1f, 4.2f), Quaternion.Euler(0f, 180f, 0f),
                "SkyLevel", "The Isles of Azur'thal", "Rekindle the Heart of the Spire", startActive: false);

            var altarLight = new GameObject("AltarLight").AddComponent<Light>();
            altarLight.transform.SetParent(sanctuary, false);
            altarLight.transform.position = centre + new Vector3(0f, 4f, 2f);
            altarLight.type = LightType.Point;
            altarLight.color = new Color(0.4f, 1f, 0.6f);
            altarLight.range = 14f;
            altarLight.intensity = 3f;

            // Gate in the ring opening
            var gateRoot = new GameObject("SanctuaryGate");
            gateRoot.transform.SetParent(sanctuary, false);
            Vector3 gatePos = centre + new Vector3(0f, 1f, -9.1f);
            gateRoot.transform.position = gatePos;
            ProBuilderMesh slab = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(4.6f, 3.2f, 0.6f));
            slab.TranslateVertices(Enumerable.Range(0, slab.vertexCount).ToArray(), Vector3.up * 1.6f);
            Finish(slab, "GateSlab", EffectsFactory.Rune, gateRoot.transform, gatePos, Quaternion.identity);
            var gate = gateRoot.AddComponent<StoneDoor>();
            ParticleSystem dust = EffectsFactory.DoorDust(gateRoot.transform, new Vector3(4.5f, 0.3f, 1f));
            dust.transform.localPosition = new Vector3(0f, 0.2f, -0.6f);
            SetRefs(gate, ("door", slab.transform), ("dust", dust));
            var gso = new SerializedObject(gate);
            gso.FindProperty("openOffset").vector3Value = new Vector3(0f, -3.3f, 0f);
            gso.ApplyModifiedPropertiesWithoutUndo();
            result.SanctuaryGate = gate;
        }

        // ==================================================================
        // Pieces
        // ==================================================================
        private static Lever BuildLever(Transform parent, Vector3 position)
        {
            var root = new GameObject("Lever");
            root.transform.SetParent(parent, false);
            root.transform.position = position;

            ProBuilderMesh baseBlock = ShapeGenerator.GenerateCube(PivotLocation.Center, new Vector3(0.9f, 1f, 0.7f));
            Finish(baseBlock, "Base", EffectsFactory.DarkStone, root.transform, position + Vector3.up * 0.5f, Quaternion.identity);

            var pivot = new GameObject("Handle").transform;
            pivot.SetParent(root.transform, false);
            pivot.localPosition = new Vector3(0f, 1f, 0f);
            ProBuilderMesh stick = ShapeGenerator.GenerateCylinder(PivotLocation.Center, 6, 0.08f, 1.2f, 0);
            Finish(stick, "Stick", EffectsFactory.Wood, pivot, pivot.position + Vector3.up * 0.6f, Quaternion.identity, collider: false);
            ProBuilderMesh knob = ShapeGenerator.GenerateCube(PivotLocation.Center, Vector3.one * 0.25f);
            Finish(knob, "Knob", EffectsFactory.Rune, pivot, pivot.position + Vector3.up * 1.2f, Quaternion.identity, collider: false);

            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 1f, 0f);
            col.size = new Vector3(1.2f, 2.2f, 1.2f);

            var lever = root.AddComponent<Lever>();
            SetRefs(lever, ("handle", pivot));
            return lever;
        }

        private static void SpawnPlatform(Transform parent, Vector3 position, Vector3 travel, float phase)
        {
            GameObject go = PlacePrefab("StonePlatform", parent, position, Quaternion.identity);
            if (go == null) return;
            var so = new SerializedObject(go.GetComponent<MovingPlatform>());
            so.FindProperty("travel").vector3Value = travel;
            so.FindProperty("phase").floatValue = phase;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static AwakenCrystal SpawnShrine(string prefab, Transform parent, Terrain terrain, Vector2 xz, float yaw, string crystalName, float? y = null)
        {
            float height = y ?? terrain.SampleHeight(new Vector3(xz.x, 0f, xz.y));
            GameObject go = PlacePrefab(prefab, parent, new Vector3(xz.x, height, xz.y), Quaternion.Euler(0f, yaw, 0f));
            var crystal = go.GetComponent<AwakenCrystal>();
            var so = new SerializedObject(crystal);
            so.FindProperty("crystalName").stringValue = crystalName;
            so.ApplyModifiedPropertiesWithoutUndo();
            return crystal;
        }

        private static void WallLine(Transform parent, Vector3 lineCentre, float yaw, string[] prefabs)
        {
            Quaternion rot = Quaternion.Euler(0f, yaw, 0f);
            for (int i = 0; i < 3; i++)
            {
                Vector3 offset = rot * new Vector3((i - 1) * 5.2f, 0f, 0f);
                PlaceWall(parent, prefabs[i], lineCentre + offset, yaw, 5.2f / 6f);
            }
        }

        private static void PlaceWall(Transform parent, string prefab, Vector3 pos, float yaw, float lengthScale)
        {
            GameObject w = PlacePrefab(prefab, parent, pos, Quaternion.Euler(0f, yaw, 0f) * PrefabRotation(prefab));
            if (w != null) w.transform.localScale = Vector3.Scale(w.transform.localScale, new Vector3(lengthScale, 1f, 1f));
        }

        private static Quaternion PrefabRotation(string prefab)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{prefab}.prefab");
            return asset != null ? asset.transform.localRotation : Quaternion.identity;
        }

        private static GameObject PlacePrefab(string name, Transform parent, Vector3 pos, Quaternion rot)
        {
            var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{PrefabFolder}/{name}.prefab");
            if (asset == null) { Debug.LogWarning($"[Forest Level] Missing prefab {name}"); return null; }
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.SetPositionAndRotation(pos, rot);
            return go;
        }

        private static Transform Point(Transform parent, string name, Terrain terrain, float x, float z)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            t.position = new Vector3(x, terrain.SampleHeight(new Vector3(x, 0f, z)) + 0.2f, z);
            return t;
        }

        // ==================================================================
        // ProBuilder helpers
        // ==================================================================
        /// <summary>Applies the material, rebuilds the mesh, parents/positions it and adds a MeshCollider.</summary>
        private static void Finish(ProBuilderMesh pb, string name, Material mat, Transform parent, Vector3 worldPos, Quaternion rot, bool collider = true)
        {
            pb.gameObject.name = name;
            pb.SetMaterial(pb.faces, mat);
            pb.ToMesh();
            pb.Refresh();
            if (parent != null) pb.transform.SetParent(parent, true);
            pb.transform.SetPositionAndRotation(worldPos, rot);
            if (collider)
            {
                var mc = pb.gameObject.AddComponent<MeshCollider>();
                mc.sharedMesh = pb.GetComponent<MeshFilter>().sharedMesh;
            }
        }

        private static Vector3 FaceCenter(ProBuilderMesh pb, Face face)
        {
            Vector3 sum = Vector3.zero;
            IList<Vector3> positions = pb.positions;
            foreach (int i in face.distinctIndexes) sum += positions[i];
            return sum / face.distinctIndexes.Count;
        }

        /// <summary>Moves an object so the bottom-centre of its bounds sits at 'point'.</summary>
        private static void PlaceBottomCenter(GameObject go, Vector3 point)
        {
            Bounds b = go.GetComponent<Renderer>().bounds;
            go.transform.position += new Vector3(point.x - b.center.x, point.y - b.min.y, point.z - b.center.z);
        }

        /// <summary>Moves an object so the bottom of its bounds sits at 'point' and its back (max z) touches it.</summary>
        private static void PlaceBottomFront(GameObject go, Vector3 point)
        {
            Bounds b = go.GetComponent<Renderer>().bounds;
            Vector3 offset = new(point.x - b.center.x, point.y - b.min.y, point.z - b.max.z);
            go.transform.position += offset;
        }

        // ==================================================================
        // Prefab helpers
        // ==================================================================
        private static GameObject SavePrefab(GameObject go, string name)
        {
            string path = $"{PrefabFolder}/{name}.prefab";
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(go, path);
            Object.DestroyImmediate(go);
            return asset;
        }

        /// <summary>Instantiates the base prefab, applies changes, saves it as a Prefab Variant.</summary>
        private static void SaveVariant(GameObject baseAsset, string name, System.Action<GameObject> modify)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(baseAsset);
            modify(instance);
            PrefabUtility.SaveAsPrefabAsset(instance, $"{PrefabFolder}/{name}.prefab");
            Object.DestroyImmediate(instance);
        }

        private static void SetRefs(Object target, params (string field, Object value)[] refs)
        {
            var so = new SerializedObject(target);
            foreach (var (field, value) in refs) so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static Transform Group(Transform parent, string name)
        {
            var t = new GameObject(name).transform;
            t.SetParent(parent, false);
            return t;
        }

        /// <summary>Hexagonal bipyramid with flat shading (each face has its own vertices).</summary>
        private static Mesh CreateCrystalMesh()
        {
            string path = $"{EffectsFactory.Gen}/CrystalMesh.asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null) return existing;

            Vector3 top = new(0f, 1.6f, 0f), bottom = new(0f, -0.3f, 0f);
            var ring = new Vector3[6];
            for (int i = 0; i < 6; i++)
            {
                float a = i * Mathf.PI / 3f;
                ring[i] = new Vector3(Mathf.Cos(a) * 0.45f, 0.2f, Mathf.Sin(a) * 0.45f);
            }

            var verts = new List<Vector3>();
            var tris = new List<int>();
            for (int i = 0; i < 6; i++)
            {
                Vector3 a = ring[i], b = ring[(i + 1) % 6];
                AddTri(verts, tris, top, b, a);
                AddTri(verts, tris, bottom, a, b);
            }

            var mesh = new Mesh { name = "CrystalMesh" };
            mesh.SetVertices(verts);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void AddTri(List<Vector3> v, List<int> t, Vector3 a, Vector3 b, Vector3 c)
        {
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }
    }
}
