# ADR 0012 : radeau carré

Date : 2026-12-23. Statut : accepté, à la demande de Léo. Remplace la grille hexagonale du SPEC (5.2).

## Contexte
Léo veut un radeau carré, des constructions familières du genre et de la décoration. L'hexagone gênait surtout les murs, les escaliers et les meubles.

## Décision
- `Square(Q, R)` : 1,5 m de côté, quatre voisins. Le côté s a pour opposé s + 2 ; seuls les côtés 0 et 1 sont enregistrés.
- Radeau de départ : 2 x 2.
- Les meubles sont des `Station` comme les autres, une par plaque, orientées par quarts de tour (`Tile.Turn`).
- Modèles de meubles : Poly Haven (CC0). Aucun contenu d'un jeu existant.

## Parties déjà commencées
Migration 9 vers 10 : le pont et ce qui est posé dessus restent, les étages et les murs reviennent dans le sac, et un radeau trop petit est complété à 2 x 2.

## Débris
Un changement de vent ou de cap laissait jusqu'à 90 m vides devant le radeau. S'il y a moins de 14 objets sur la route proche, il en remonte du fond entre 28 et 95 m.
