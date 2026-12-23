# ADR 0015 : machine à vapeur et barre à roue

**Date** : 2026-12-23. **Statut** : accepté. Complète les ADR 0008 et 0011.

## Contexte
Léo veut aller où il veut, comme dans Raft. La voile suffit pour atteindre une île, mais le radeau ne tournait jamais et rien ne permettait de tenir une vitesse face au vent.

## Décision
- **Le radeau tourne** : `Raft.Yaw` change enfin. Il pivote autour du milieu de ses plaques, plus vite quand il a de l'erre, moins vite quand il est grand. Tout ce qui est à bord vit dans son repère (ADR 0004), donc rien d'autre ne change.
- **La barre dit où est l'avant** : son orientation à la pose fixe la proue. On la prend avec la touche d'action, les pieds ne bougent plus, avant et arrière règlent l'allure (arrière, stop, lente, toute), gauche et droite tournent. Lâchée, elle revient au milieu et le radeau garde son cap.
- **La machine** pousse vers la proue à 4,4 m/s, même contre le vent. Une machine pour 16 plaques ; au-delà, la vitesse baisse avec la racine du rapport. Le foyer contient dix planches de 40 s, et ne brûle qu'en route.
- **Sans machine**, la barre hisse ou baisse les voiles et les ramène vers la proue : elle sert dès le début de la partie.
- S'échouer arrête la machine ; un nageur à la mer arrête les hélices, comme il ralentit déjà le radeau.

## Conséquences
- Tout ce qui se calcule en repère du radeau (filets, requin, débris) est déjà correct pour un radeau tourné.
- La vue d'un joueur à bord tourne avec le radeau. Le réglage de roulis n'y change rien.
- Sauvegarde version 17 : allure de la machine et planches du foyer.
