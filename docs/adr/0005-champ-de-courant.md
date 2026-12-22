# 0005 : champ de courant sans zones mortes

> Remplacé par 0008 (2026-12-23).

- **État** : accepté, 2026-12-22
- **Décision** : vitesse du courant dérivée d'une **fonction de courant** ψ : u = ∂ψ/∂z, w = −∂ψ/∂x, donc une divergence nulle par construction. ψ = somme de veines (profil tangentiel en tanh autour d'une courbe), de tourbillons gaussiens et d'un courant de fond. Les îles imposent ψ constant sur leur contour (approximation par un dipôle autour d'un cercle). Les Feux allumés ajoutent ou modifient des veines (données). Dérivées par différences finies centrées (pas de 0,5 m), dans `Rado.Sim`.
- **Épaves** : apparition en amont, à plus de 120 m et hors du cône de vue, recyclage en aval au-delà de 250 m, densité visée par veine.
