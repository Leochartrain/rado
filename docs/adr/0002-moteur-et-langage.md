# 0002 : moteur, langage, pilote graphique

- **État** : accepté, 2026-12-22
- **Décision** : Godot **4.8 stable .NET**, C# 14 / .NET 10, Forward+, **Vulkan par défaut** (D3D12 en repli dans les options), physique Jolt. Godot et le SDK .NET sont **portables** dans `D:\claude\outils`, et les scripts passent `DOTNET_ROOT` et `PATH` à Godot.
- **Pourquoi** : choix du brief, confirmés. Mesure : Vulkan est environ 25 % plus rapide que D3D12 sur la GTX 980 (PLAN.md, phase 0). Godot 4.8 impose .NET 10.
- **Repli** : 4.7.2 si une dépendance critique casse (gdUnit4Net 5.1 exige au moins la 4.7).
