# Rado

Jeu de survie original sur un radeau (Godot 4.8 .NET, C# 14). Brief : `docs/BRIEF.md`. État et suite : `docs/PLAN.md`. Règles du jeu : `docs/SPEC.md`.

## Commandes (PowerShell)
- `tools\run.ps1` : compile et lance (ou `lance rado`)
- `tools\check.ps1` : **vérification unique**, à passer avant chaque commit
- `tools\capture.ps1 nom -Hour 19 -Yaw 60 -Extra '--demo','--give'` : image dans `captures\`

## Pièges
- .NET et Godot sont **portables** dans `D:\claude\outils` : passer par `tools\env.ps1`. Godot .NET plante sans `DOTNET_ROOT`.
- La formule des vagues existe deux fois : `src/Rado.Sim/Sea/Waves.cs` et `game/shaders/ocean.gdshader`. Modifier les deux.
- Même chose pour le fond marin : `src/Rado.Sim/Sea/Seabed.cs` et `game/shaders/floor.gdshaderinc`.
- Tout matériau placé sous l'eau inclut `game/shaders/water.gdshaderinc` (lumière et brume selon la profondeur) ; `SeaColor` dans `Main.World.cs` reprend la même couleur.
- Changer ce qui est enregistré : augmenter `SaveData.CurrentVersion` et ajouter une migration.
- Ressources externes : CC0 seulement, notées dans `docs/THIRD_PARTY.md`. Ne pas contourner un site qui refuse les robots.
- `Rado.Sim` ne référence jamais Godot. Aucune règle de jeu dans `game/`.
- 8 Go de RAM : ne jamais ouvrir Blender, l'éditeur et le jeu ensemble.
- Aucun contenu ni capture d'un jeu existant (brief, section 2).
- Ne jamais pousser sans l'accord de Léo.
