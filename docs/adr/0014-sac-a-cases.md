# ADR 0014 : un sac à cases, une barre, des coffres

Date : 2026-12-23. Statut : accepté, à la demande de Léo (« s'inspirer fortement de Raft », avec la direction artistique de Rado).

## Contexte
Le sac était une liste de compteurs sans limite et les outils des drapeaux « fabriqué ou non ». Rien à ranger, rien à choisir d'emporter, rien à remplacer.

## Décision
**Un seul module** (`Inventory.cs`) pour le sac, ce qu'on porte et les coffres : des cases, chacune avec une seule sorte de chose. Vingt par case, une seule pour l'équipement.
- Sac : barre de 10 cases (touches 1 à 0, molette), 15 poches, 10 cases de plus avec un sac à dos.
- Porté : tête (lampe), dos (sac à dos), côté (bouteille d'air), pieds (palmes).
- Rangement : caisse 10, coffre 20, grande malle 40. Un coffre plein ne se démonte pas. Si le requin arrache la fondation dessous, son contenu flotte dans un baluchon.

**Les outils sont des objets.** Grappin, lance et canne s'usent (200, 40 et 40 fois, 700 pour le grappin renforcé), se cassent et se refabriquent. La barre décide de ce que font les mains.

**Rien ne disparaît sans bruit.** Sac plein : les débris restent à l'eau, un tonneau entamé devient un baluchon, ce qu'on fabrique est refusé, ce qu'on jette flotte et se repêche.

**Client** : `SlotView` dessine une case d'un trait (image, nombre, usure). `Hud.Bag.cs` déplace les piles à la souris ; il ne connaît aucune règle, il appelle `Inventory.Move`, `Send`, `Sort` et `World.Discard`.

## Parties déjà commencées
Migration 11 vers 12 : les outils deviennent des objets, le reste remplit les cases, le surplus va dans des coffres posés sur le pont, puis dans un baluchon à côté du radeau.
