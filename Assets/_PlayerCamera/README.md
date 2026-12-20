# Partie 1 : Joueur et caméra

Tout est dans `Assets/_PlayerCamera`. La scène de test est `Scenes/PlayerCameraTest.unity`.

## Utiliser le joueur dans une autre scène
Glisser le prefab `Prefabs/PlayerSystem.prefab` dans la scène. Il contient le joueur, la caméra et le menu des touches.
Supprimer l'ancienne « Main Camera » de la scène : la caméra du prefab la remplace.

## Contrôles (AZERTY)
| Action | Touche |
|---|---|
| Se déplacer | Z Q S D |
| Sprint / Marcher | Maj (maintenu) / Alt (maintenu) |
| Saut / double saut | Espace (relâcher tôt = petit saut) |
| Dash | Ctrl |
| S'accroupir | C |
| Interagir | E |
| Viser (épaule) | Clic droit maintenu |
| 1re / 3e personne | V |
| Verrouiller une cible | Tab |
| Zoom caméra | Molette |
| Changer épée / pistolet | G |
| Tirer (pistolet) | Clic gauche (4 balles, recharge automatique de 4 s) |
| Technique I : Fracture de Cristal | Clic gauche |
| Technique II : Tourbillon de Roche | F |
| Ultime : Coeur de la Montagne | X |
| Menu des touches | F1 |

## Points d'accroche pour les autres parties
- **Portes, leviers, objets (partie 3)** : implémenter l'interface `IInteractable` (`InteractionPrompt`, `CanInteract`, `Interact`). Le joueur les détecte tout seul. Sans code : ajouter `SimpleInteractable` et brancher l'événement `onInteract` dans l'Inspector.
- **Ennemis (partie 2)** : ajouter le composant `LockOnTarget` pour que la caméra puisse les verrouiller (Tab).
- **Dégâts, explosions** : `CameraEffects.Shake(0.5f);` depuis n'importe quel script.
- **Menus, pause, cinématiques (partie 4)** : `FindAnyObjectByType<PlayerInputReader>().SetGameplayEnabled(false)` coupe les contrôles et libère la souris ; `true` les remet. Le menu des touches s'ouvre avec `RebindMenu.Open()`.
- **Audio (partie 4)** : `PlayerAnimationEvents.FootstepPlayed` (pied, position) et `Landed` sont déclenchés par les animation events. On peut aussi glisser des sons dans `Footstep Clips` sur l'objet `Model`.
- **Checkpoints (partie 4)** : `PlayerController.Teleport(position, rotation)`.
- **Plans cinématiques** : un volume `CameraZone` (trigger) avec un Transform `Shot` fait passer la caméra en plan fixe.

## Outils (menu Tools > Player & Camera)
1. Build Animator Controller : reconstruit `Animation/PlayerAnimator.controller` (états, blend trees, transitions, couche UpperBody).
2. Create Player + Camera in Scene : place le joueur dans la scène ouverte et met à jour le prefab.
3. Create Test Scene : recrée la scène de test.

Les fichiers Mixamo placés dans `Mixamo/` sont configurés automatiquement à l'import (Humanoid, boucles, animation events) par `Editor/MixamoImportPostprocessor.cs`.

## Personnage
Le joueur est le **Rock Golem - Humanoid FREE** (AC Game Assets, Unity Asset Store), dans `Assets/RockGolemHumanoid`.
Le menu `Tools > Player & Camera > 4 - Use Rock Golem as Character` convertit ses matériaux en URP, crée le matériau du joueur (`Character/M_Golem_Player.mat` : pierre grise, lueur verte) et le place dans le prefab à la place de X Bot.
Pour changer la couleur de la lueur : `Emission` dans `M_Golem_Player.mat`. Pour qu'elle « brille » vraiment, il faut un Bloom en post-processing (partie 4).
Les prefabs `SK_GolemHumanoid_v1..v5` du package ont un **ragdoll déjà configuré** : utile pour la partie 2 (skill 34).

## Techniques et épée (`Assets/_Combat`)
Le golem porte la **Fantasy Moon sword** (Hovl Studio, Asset Store, gratuite) en version cristal vert (textures recolorées dans `_Combat/Generated`, matériau URP Lit). Elle est rangée dans le dos, dégainée à chaque technique et rangée 1,2 s après. La prise en main est copiée sur celle du pack d'animations (son personnage est mis en T-pose avec son épée, puis la même prise est reportée sur le T-pose du golem).
| Technique | Touche | Recharge | Animation (Free Sword Animation) | Effet |
|---|---|---|---|---|
| Fracture de Cristal | Clic gauche | 4 s | slash7 | Coup diagonal dans le sol : une ligne de 9 pics de cristal jaillit (30 dégâts) |
| Tourbillon de Roche | F | 8 s | slash2 | Coup tournoyant à 360° : onde de débris, couronne de pics, repousse tout dans 4,5 m |
| Coeur de la Montagne | X | 60 s | battle stance + slash9 | Garde pendant que les cristaux se chargent, bond avec salto puis impact : flash, ralenti, onde de choc, deux couronnes de pics, 90 dégâts dans 10 m |

**Effets stylisés (style anime, `Assets/_Combat/Shaders` + `GolemVfxSetup.cs`)** :
- `StylizedCrystal.shader` : cristaux en toon shading (3 bandes de lumière, facettes plates, dégradé émeraude → menthe, reflet net, liseré lumineux, scintillements, contour noir façon dessin animé), apparition de bas en haut avec une ligne lumineuse (`_Grow`), éclatement en dissolve (`_Dissolve`), flash blanc (`_Flash`).
- `VfxSlash.shader` : croissant de coup d'épée (ligne blanche brûlante, queue qui se déchire).
- `VfxGround.shader` : onde de choc, fissures lumineuses (cellules de Voronoï) et cercle de runes, tout calculé dans le shader.
- `VfxPillar.shader` : colonne de lumière de l'ultime et bande de vent du tourbillon.
- Maillages générés par code : 4 grappes de cristaux, éclat, arc, quad de sol, cylindre. Particules : étoiles scintillantes, éclats de cristal (particules maillage avec collisions), poussière cartoon, traînées d'énergie.
- Tous les objets d'effet sont recyclés dans un pool. Menu `Tools > Player & Camera > 7 - Rebuild Technique Effects` pour refaire uniquement les effets.

- Les clips du pack sont copiés dans `_Combat/Animations` (rotation et sauts gardés dans la pose, déplacement avant retiré : le golem reste sur place).
- `GolemAbilities` : techniques, recharges, effets (pics recyclés dans un pool), dégâts via `IDamageable` (`TakeHit(HitInfo)`) et force physique sur les Rigidbody. L'IK des pieds est coupé pendant une technique.
- `CrystalSword` : dos / main, traînée, lueur des cristaux. `AbilityHUD` : barre des techniques.
- Menu `Tools > Player & Camera > 6 - Add Golem Techniques (sword + abilities)` : refait l'épée, les clips et installe tout sur le prefab (les deux packs doivent être importés).

## Assets externes
- Personnage : Rock Golem - Humanoid FREE, AC Game Assets (Unity Asset Store, Standard EULA).
- Épée : Fantasy Moon sword, Hovl Studio (Unity Asset Store, Standard EULA).
- Animations des techniques : Free Sword Animation, EEJANAI Team (Unity Asset Store, Standard EULA).
- Effets complémentaires : Cartoon FX Remaster Free, Jean Moreno (Unity Asset Store, Standard EULA) : coup d'épée en croix, spirale du tourbillon, poussière d'impact au sol.
- Animations : Mixamo (Adobe). X Bot (Mixamo) reste en placeholder dans `Mixamo/Character`.
- Aucun package de gameplay externe : tous les scripts sont écrits pour le projet.
