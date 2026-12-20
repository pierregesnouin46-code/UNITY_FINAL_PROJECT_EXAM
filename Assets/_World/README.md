# Part 3 - World & Visual Effects (Forest Level + Sky Level)

Level 1: `Assets/_World/Scenes/ForestLevel.unity` - the golem awakens 3 crystals (river island,
ruins, dark forest). The sanctuary gate opens, then a portal lights up behind it.

Level 2: `Assets/_World/Scenes/SkyLevel.unity` - "The Isles of Azur'thal": floating islands at
twilight. Rune pedestals assemble bridges, moving platforms lead to the Ley Nexus, a spiral ramp
climbs the Azur Spire; awakening the Heart of the Spire ends the game (R = play again).

## Rebuild the level
`Tools > Forest Level > Build Forest Level` regenerates the whole scene (terrain, vegetation,
structures, lighting, effects, player). It uses a fixed random seed, so the result is identical
every time. Manual edits made in the scene are overwritten by a rebuild: change the builders instead.

`Tools > Forest Level > Rescatter Vegetation (open scene)` only redoes trees, grass and props.
`Tools > Forest Level > Build Sky Level (Level 2)` regenerates the second level.
`Tools > Player & Camera > 5 - Upgrade Human Motion` trims the landing clip, rebuilds the Animator
(IK pass, soft/hard landing) and adds PlayerFootIK to the PlayerSystem prefab.

## Play always starts at level 1
`Editor/PlayFromLevel1.cs`: the Play button loads `ForestLevel` first, whatever scene is open in the editor.
Switch it off with **Tools > Forest Level > Always Play From Level 1** to test `SkyLevel` directly.

## Demo shortcuts (Play mode)
| Key | Effect |
| --- | --- |
| F5..F9 | Forest: start, river, ruins, forest, sanctuary. Sky: arrival, grove, nexus, spire base, summit |
| F10 | Toggle noon / night |
| F11 | Forest: awaken every crystal (gate + portal). Sky level: build both rune bridges |
| T (hold) | Day/night cycle x30 |

## Skills (part 3)
| Skill | Main files |
| --- | --- |
| 01 Modular prefabs & variants | `Editor/StructureBuilder.cs`, `Prefabs/` |
| 02 ProBuilder modeling | `Editor/StructureBuilder.cs` |
| 05 Interactive environment | `Scripts/Lever.cs`, `StoneDoor.cs`, `MovingPlatform.cs`, `CrystalObjective.cs`, `WaterRespawn.cs` |
| 06 Terrain & texture layers | `Editor/LevelLayout.cs`, `Editor/TerrainBuilder.cs` |
| 07 Vegetation & details | `Editor/VegetationBuilder.cs` |
| 09 Day/night & fog | `Scripts/DayNightCycle.cs`, `Scripts/AtmosphereZone.cs` |
| 36 Dynamic lighting | `DayNightCycle.cs`, `AwakenCrystal.cs`, `AtmosphereZone.cs` |
| 37 Runtime emissive materials | `AwakenCrystal.cs`, `CrystalObjective.cs` |
| 38 Gameplay particles | `Editor/EffectsFactory.cs` |
| 39 Custom shaders | `Shaders/CrystalEnergy`, `TwilightSky`, `PortalVortex`, `EnergyFlow`, `CloudSea` |

Level 2 scripts: `Portal`, `ScreenOverlay` (fade + scene loading), `RunePedestal`, `RuneBridge`,
`FloatingBob`, `GameEndSequence`; editor: `SkyLevelBuilder`, `PortalFactory`, `IslandMeshFactory`.

## External assets & packages (declared)
- **Idyllic Fantasy Nature** by Edenity (Unity Asset Store, free): tree, grass, flower, rock and
  cliff models, terrain layers, Water prefab, FloatingLeafs and GodRays effects, its Shader Graph
  shaders and its `WindControl` / `VegetationBendControl` scripts. Not claimed as our work: only
  their placement, painting and integration are.
- **ProBuilder 6.1.4** (Unity package): modeling tool used by `StructureBuilder.cs`.
- **Rock Golem - Humanoid FREE** (Asset Store) and **Mixamo** animations: see part 1 README.

Everything in `Assets/_World/Scripts`, `Editor`, `Shaders` and the generated prefabs/materials
was written for this project.
