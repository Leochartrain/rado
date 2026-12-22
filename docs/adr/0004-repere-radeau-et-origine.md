# 0004 : repère du radeau et grandes distances

- **État** : accepté, 2026-12-22
- **Décision** :
  1. **Monde recentré sur le radeau.** La simulation garde des coordonnées monde en `double`. Le client affiche tout relativement à une origine qui saute par pas de 1 km quand le radeau s'en éloigne (origine flottante). La mer est finie (12 × 12 km), donc les `double` suffisent largement.
  2. **Le joueur et les objets posés vivent dans le repère local du radeau** : le personnage est un enfant du nœud radeau et se déplace en coordonnées locales. Seul le mouvement du radeau (houle, dérive) les emporte, ce qui évite tout glissement.
  3. Le saut se calcule en repère local. Le roulis est transmis à la caméra avec un facteur réglable (option mal de mer).
- **Conséquences** : la collision joueur–radeau est une simple collision locale contre la forme du pont, peu coûteuse et stable.
