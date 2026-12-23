# ADR 0013 : grappin qui ratisse et filets dans le pont

Date : 2026-12-23. Statut : accepté, à la demande de Léo. Remplace la traction du SPEC 5.3 et la simulation de corde de l'[ADR 0007](0007-corde-du-grappin.md).

## Contexte
Trois reproches de Léo : le grappin tombe à côté de ce qu'on vise, il met trop de temps à revenir, et il passe au-dessus d'un objet sans l'accrocher. Un filet posé sur le pont, en l'air, attrapait des objets dans l'eau.

Causes trouvées dans le code : le lancer ignorait la vitesse du radeau et partait de la main, l'accroche ne se jouait qu'à la chute, et le retour (1,7 à 3,9 m/s) était freiné par une tension qui pouvait tout lâcher.

## Décision
**Grappin** (`Hook.cs`)
- On vise le point d'eau sous le viseur ; la charge ne fixe que la portée (4 m à la longueur de corde). L'arc est calculé pour finir là, dans le repère du radeau, sur la vague qui y sera.
- Si un objet flotte près du viseur, le lancer suit cet objet à sa vitesse. Un cercle sur l'eau le montre (réglage « Montrer où tombera le grappin »).
- Tant qu'il est dans l'eau, il accroche tout ce qui passe à 1,15 m des griffes, sans limite de nombre. Le lancer « derrière puis on ramène » marche donc toujours.
- Retour à 6,5 m/s par rapport au radeau, 8,5 avec le grappin renforcé (corde de 30 m, prise de 1,4 m). Une charge lourde ralentit d'un tiers au plus. Plus de tension ni de décrochage.

**Filet** : une pièce de construction (`Piece.Net`), comme une fondation.
- Il se pose au marteau contre le bord du radeau ou contre un autre filet. On peut marcher dessus et y mettre des murs, pas d'objet.
- Il garde dix objets, visibles dedans. Plein, il les laisse passer. On le vide d'une touche depuis le pont.
- Le shader de l'eau ignore ces cases : la mer se voit entre les mailles.

## Parties déjà commencées
Migration 10 vers 11 : le prix de l'ancien filet revient dans le sac, le grappin revient en main.
