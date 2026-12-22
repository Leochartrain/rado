# 0006 : séparation Sim / client

- **État** : accepté, 2026-12-22
- **Décision** : `Rado.Sim` est une bibliothèque `net10.0` **sans référence à Godot** (types `System.Numerics`), à pas fixe (30 Hz), déterministe à graine égale. Le client Godot lit un état et envoie des intentions (`Rado.Protocol` : enregistrements immuables). En solo, `Rado.Host` tourne dans le processus du jeu. Aucun code réseau avant la phase 8. `tools/check` vérifie qu'aucun `using Godot` n'apparaît dans `src/Rado.Sim`.
- **PMV** : Sim + client, avec un Protocol minimal intégré au client tant qu'il n'y a qu'un seul consommateur (à extraire en phase 1).
