# 0007 : corde du grappin

- **État** : remplacé par l'[ADR 0013](0013-grappin-et-filets.md) le 2026-12-23 (plus de tension, corde dessinée avec un affaissement)
- **Décision** : corde = chaîne verlet de 24 à 40 nœuds, contraintes de distance (4 itérations), simulée en C# côté Sim (la tension est une règle de jeu). Le rendu est un tube lissé (Catmull-Rom) en un seul maillage dynamique, avec le cordage en texture. Les dépôts de cordes Godot existants sont écartés (2D ou non maintenus, et la tension doit vivre dans la Sim).
- **PMV** : corde tendue en segment droit avec un léger affaissement, sans verlet.
