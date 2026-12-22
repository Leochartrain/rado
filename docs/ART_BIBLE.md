# Rado : bible artistique

> Référence pour juger chaque capture. Version 0.1 (2026-12-22), à valider par Léo.

## 1. Intention
Réalisme maritime, usé, tangible : sel, bois mouillé, métal froid. Le réalisme vient des matières, de la lumière et du mouvement, pas du nombre de triangles.

## 2. Palette
| Rôle | Couleur | Usage |
|---|---|---|
| Bleu pétrole | `#0B3A42` | mer profonde, ombres, fonds d'interface |
| Ivoire d'écume | `#EFE8D1` | écume, textes, peinture du nom |
| Safran | `#ED9E29` | toile cirée, ciré, ce qui est utile au joueur |
| Laiton | `#B88538` | mécanismes, lanternes |
| Corail | `#E3614D` | danger, en touches rares |

Seuls les Feux et les lanternes donnent une lumière franchement chaude. Un objet récupérable se repère par sa forme et son mouvement avant sa couleur.

## 3. Matières
Bois gris de sel au fil visible, bouts de planche différents du dessus ; laiton patiné et arêtes polies ; fer piqué ; cordage aux fibres effilochées ; toile à plis lourds. Paramètre commun `wet` (0 à 1) : assombrit et fait briller, puis sèche.

## 4. Mer
Houle lisible, crêtes translucides à contre-jour, écume qui suit le courant, fond visible près des côtes. La mer ne traverse jamais le pont.

## 5. Lumière
| Heure | Intention |
|---|---|
| Matin | froid, voilé, contrastes doux |
| Midi | dur, mer turquoise sur les crêtes |
| Couchant | horizon orangé, traînée de soleil, ombres violettes |
| Nuit | bleue et sombre mais jouable ; la lanterne fait un petit îlot chaud |

## 6. Silhouettes propres à Rado
Radeau hexagonal, poteau à lanterne et planche peinte « Rado », flotteurs mélangés (liège, tonnelet, verre soufflé), grappin à quatre griffes forgé dans une ancre.

## 7. Interdits
Primitive brute visible, matériau par défaut, texture étirée, animation qui glisse, mélange de styles entre packs, référence visuelle à un jeu existant.

**Le PMV enfreint volontairement les deux premiers** : ses modèles sont des volumes simples, à remplacer en phase 2.

## 8. Budgets
| Poste (GPU, 16,6 ms) | ms | | Mémoire vidéo (3 Go) | Mo |
|---|---|---|---|---|
| Océan | 3,5 | | Cibles de rendu, ombres | 500 |
| Géométrie | 4 | | Mer, ciel | 250 |
| Ombres | 2,5 | | Mains, outils (2K) | 300 |
| Ciel, brume | 1,5 | | Radeau, épaves (1K partagées) | 500 |
| Effets | 1,5 | | Îles, végétation | 900 |
| Marge | 3,6 | | Faune / marge | 250 / 300 |

Triangles : bras 8 à 12 k, personnage 15 à 20 k, grand animal 6 à 10 k, outil tenu 3 à 6 k, module de radeau 400 à 1 200.
