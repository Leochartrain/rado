# Rado

Jeu de survie en mer, à la première personne : un radeau, un grappin, et un archipel ouvert à explorer. Projet personnel et non commercial, en cours de développement, fait avec **Godot 4.8** et **C#**.

![Le radeau aménagé, la nuit](docs/images/nuit.jpg)

## Le jeu

- **Récolter** : les débris arrivent avec le courant, on les ramène au grappin ou avec des filets posés dans le pont.
- **Construire** : 15 pièces (murs, étages, toits, échelles…), des meubles et des machines qu'on pose où on veut.
- **Naviguer** : voile et vent, puis machine à vapeur et barre à roue. Une carte marine garde les îles aperçues.
- **Explorer** : jungles, atolls et volcans placés au hasard, épaves sous l'eau, radeaux abandonnés et leur carnet de bord, trésors enterrés à trouver au détecteur.
- **Survivre** : eau à purifier, potager, cuisine, pêche, chasse, chèvres et poules à bord. Quatre espèces de requins s'en prennent au radeau.

On va où on veut, dans l'ordre qu'on veut. Trois modes : survie, paisible et créatif.

| | |
|---|---|
| ![Le radeau et sa cabane](docs/images/radeau.jpg) | ![Une île couverte de jungle](docs/images/jungle.jpg) |
| ![Un volcan et des épaves échouées](docs/images/volcan.jpg) | ![Les coraux du récif](docs/images/recif.jpg) |

![La fenêtre de fabrication et le sac](docs/images/fabrication.jpg)

## Sous le capot

- **Règles et affichage séparés.** `src/Rado.Sim` contient toutes les règles en C# pur, sans aucune référence à Godot. `game/` ne fait qu'afficher, jouer les sons et lire les commandes.
- **308 tests automatiques** sur les règles : une même graine donne toujours le même monde, et une partie rechargée continue à l'identique.
- **Un joueur automatique** refait les gestes principaux, avec de vrais clics et de vraies touches, à chaque vérification (`tools/check.ps1`).
- **Une mer partagée** : la même formule de vagues tourne en C# et dans le shader, donc le radeau flotte sur l'eau qu'on voit.
- **Sauvegardes durables** : le format en est à sa 21ᵉ version, et les parties des versions précédentes s'ouvrent encore.
- **Beaucoup de choses produites par le code** : la plupart des animaux et des objets, les îles, le ciel, et tous les sons.
- **Mesuré sur une machine modeste** : 100 à 120 images/s en 1080p sur une GTX 980 et un i5-6400 (mesure du 23 décembre 2026).

Les choix techniques sont expliqués dans [`docs/adr`](docs/adr), l'état du projet dans [`docs/PLAN.md`](docs/PLAN.md).

## Lancer le jeu

Il faut Windows, [Godot 4.8 **.NET**](https://godotengine.org/download), le [SDK .NET 10](https://dotnet.microsoft.com/download) et [Git LFS](https://git-lfs.com).

```
git lfs install
git clone https://github.com/Leochartrain/rado.git
cd rado
dotnet build game/Rado.csproj
godot --path game --import
godot --path game
```

`godot` désigne l'exécutable de Godot 4.8 .NET. L'import ne se fait qu'une fois et prend environ une minute. Dans le jeu, `H` affiche les commandes et `Échap` permet de les changer.

## Comment il est fait

Rado est développé avec un agent de développement IA ([Claude Code](https://claude.com/claude-code)) : je décide de ce que doit devenir le jeu, je le teste et je corrige le cap ; l'agent écrit le code.

C'est un jeu original : il reprend un genre connu, la survie sur un radeau, mais aucun de ses éléments ne vient d'un autre jeu. Les modèles et textures externes viennent de [Poly Haven](https://polyhaven.com), sous licence CC0 ; la liste est dans [`docs/THIRD_PARTY.md`](docs/THIRD_PARTY.md).
