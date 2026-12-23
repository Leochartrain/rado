# Rado : spécification du jeu

> Référence fonctionnelle. Toute fonctionnalité est « terminée » au sens de la section 10 du brief
> quand elle respecte ce document. Les valeurs chiffrées vivent dans `data/` et sont réglées en jeu ;
> celles d'ici sont des cibles de départ.
> Version 0.1, phase 0 (2026-12-22), à valider par Léo.

## 1. Fiche

| | |
|---|---|
| Genre | Survie, artisanat et navigation en mer, en solo, à la première personne |
| Plateforme | Windows 11 64 bits ; machine de référence : GTX 980, i5-6400, 8 Go |
| Durée visée | 12 à 18 h pour l'histoire principale (sept Feux), à confirmer (question Q2) |
| Langue | Français ; toutes les chaînes externalisées (`data/text/fr.*`) |
| Joueurs | Solo. Coopération seulement en phase 8, sur demande |

## 2. Promesse

On apprend à **lire la mer**, puis à **la réécrire**. Au départ, le courant décide où va le radeau. À la fin, c'est le joueur qui a redessiné la carte des courants et fait baisser la mer, et c'est à lui de décider s'il termine ce qu'il a commencé.

Trois sensations à tenir à chaque minute :
1. **Le poids** : le grappin, une planche trempée ou une ancre flottante pèsent, et on le sent.
2. **L'attention** : chaque animal, chaque bande d'écume, chaque couleur du ciel est une information.
3. **La tenue** : le radeau est un objet qu'on entretient, qu'on équilibre, qui vieillit et dont on est fier.

## 3. Univers (résumé ; détail dans `STORY_BIBLE.md`)

La Grande Marée a noyé la côte en une nuit. Les sept **Feux** tenaient les courants. Le joueur, dernier gardien d'un Feu, dérive sur le plancher de sa chambre de veille, baptisé **Rado**. Rallumer les Feux redessine les courants et fait baisser la mer. On découvre que les gardiens l'ont retenue haute volontairement, et le joueur choisit à la fin de la laisser redescendre ou non.

## 4. Boucle de jeu

```
lire le courant → se placer dans une veine → récolter → fabriquer / agrandir
      ↑                                                              ↓
rallumer un Feu ← explorer une île, trouver un carnet ← survivre (soif, faim, souffle ; froid reporté)
```

- **Boucle courte (30 s)** : repérer une épave, lancer le grappin, la ramener.
- **Boucle moyenne (10 à 20 min)** : un besoin (eau, chaleur, place) → une recette → une construction.
- **Boucle longue (1 à 2 h)** : atteindre une île, résoudre son Feu, voir la carte changer.

## 5. Systèmes

Chaque système a ses règles dans `Rado.Sim` (C# pur, testé). Le client Godot ne fait qu'afficher et envoyer des intentions.

### 5.1 Mer et courants
- **Houle** : somme de vagues analytiques (Gerstner), identique en C# et en shader, qui porte la flottabilité. Le détail visuel vient d'une petite FFT, sans effet sur la physique (ADR 0003).
- **Champ de courant** : dérivé d'une fonction de courant ψ(x, z) : u = ∂ψ/∂z, v = −∂ψ/∂x. La divergence est donc nulle par construction, sans puits ni sources. ψ = somme de « veines » (bandes gaussiennes le long de splines) + tourbillons + contournement des îles (méthode des images ou condition ψ = constante sur les côtes).
- **Veines** : 3 à 6 veines actives autour du joueur, chacune avec un débit, une richesse en épaves et des signes visibles : bande d'écume, algues alignées, faune.
- **Feux** : chaque Feu allumé ajoute ou réoriente des veines (données dans `data/feux/*.json`) et baisse le niveau de la mer d'un cran (7 niveaux, voir 5.9).
- **Vent** : séparé du courant. Il agit sur la voile et sur les épaves émergées, selon leur prise au vent.

### 5.2 Radeau
- **Grille carrée** de plaques de 1,5 m de côté (modifié le 2026-12-23 à la demande de Léo ; c'était un hexagone, voir ADR 0012). Fondation, plancher, poteaux, mur, demi-mur, rambarde, fenêtre, porte, portillon, escalier, toit, blindage.
- **Plaque** = plancher + liaison (cordage, puis chevilles, puis ferrures) + flotteur (liège, tonnelet, verre soufflé). Chaque flotteur a un volume, une masse et une usure.
- **Flottabilité** : calculée par plaque sur la surface Gerstner. Le centre de masse et le centre de poussée donnent le gîte et l'assiette. Un radeau mal chargé penche, et au-delà de 12° les objets non fixés glissent.
- **Intégrité** : chaque liaison a des points de vie. La houle, les chocs et la Veilleuse les usent ; une liaison rompue détache la plaque, qui part au courant.
- **Navigation** : une voile (vent), un gouvernail (cap relatif) et une ancre flottante (ralentit, stabilise) permettent de changer de veine. Une voile avance dans toutes les directions, lentement contre le vent : toute île visible peut être atteinte (ADR 0011).
- **Repère** : le joueur et les objets posés vivent dans le repère du radeau (ADR 0004).

### 5.3 Grappin
- Quatre griffes forgées dans une ancre de phare, avec une corde de 20 m au départ (améliorable) et un moulinet.
- **Lancer** : on maintient pour charger (0,2 à 1,2 s), la trajectoire est balistique avec un léger effet du vent, et un arc d'aide discret apparaît seulement en mode accessibilité.
- **Accroche** : la probabilité dépend de l'angle d'arrivée et de la forme de l'épave.
- **Traction** : la tension T se calcule à partir de la masse de l'épave, de sa traînée et du courant relatif. Une jauge diégétique (vibration de la corde, son, tremblement des mains) remplace la barre d'interface. Au-dessus de T_max, ça décroche. Si l'épave est plus lourde que le radeau ne peut en tirer, c'est le radeau qui avance vers elle.
- **Retour** : son de corde qui grince et de moulinet à cliquet, petit à-coup de caméra à l'accroche, mains qui se crispent.
- **Rendu** : chaîne de particules verlet simulée en C# (24 à 40 nœuds), rendue en tube lissé par un shader (ADR 0007).

### 5.4 Épaves flottantes
| Matière | Densité relative | Comportement | Usage |
|---|---|---|---|
| Bois flotté | 0,5 à 0,7 | flotte haut, tourne | planches, chevilles |
| Cordage | 0,9 | traîne juste sous la surface | liaisons, filets |
| Toile cirée | 0,95 | gonflée par le vent | voile, abris, sacs |
| Verre de mer | coule lentement en flacon ouvert | brille au soleil | flotteurs, distillation, lanternes |
| Laiton | dans une caisse | flotte grâce à la caisse | mécanismes, outils |
| Liège | 0,24 | flotte très haut | flotteurs |
| Caisse scellée | variable | flotte bas, lourde | contenu tiré au sort par biome |

- Elles apparaissent **en amont, hors de vue** (au-delà de 120 m et hors du cône de vision) et sont recyclées en aval au-delà de 250 m. Leur densité visée est réglée par veine. Aucune ne disparaît dans le champ de vision.
- Leur dérive suit le courant, avec une part de vent selon leur prise au vent et une rotation selon leur forme.

### 5.5 Survie
| Besoin | Baisse | Signes sur le corps (avant l'interface) | Effet à zéro |
|---|---|---|---|
| Soif | 100 → 0 en ~45 min de jeu | lèvres sèches, voix rauque, souffle court | vue qui se trouble, puis évanouissement |
| Faim | 100 → 0 en ~70 min | gestes plus lents, ventre qui gargouille | vitesse −30 %, puis évanouissement |
| Chaleur | dépend des vêtements mouillés, du vent, de la nuit | frissons, mains qui tremblent (le grappin vise moins bien) | engourdissement, puis évanouissement |

- **Évanouissement** : ce n'est pas une mort sèche. Le joueur se réveille sur le radeau, avec des pertes (un objet, une plaque, du temps). La mort définitive n'existe qu'en mode « Gardien » (question Q3).
- L'interface reste minimale : trois petits symboles discrets qui n'apparaissent qu'en cas de besoin, et l'état complet se lit dans le carnet.

### 5.6 Fabrication
- **Découverte** : démonter un objet apprend sa recette, et les carnets en donnent d'autres. Aucun arbre de recettes n'est visible d'avance.
- **Postes** : établi, alambic solaire puis à feu, foyer, jardinière, séchoir, forge légère (laiton et fer).
- **Recettes** dans `data/recipes/*.json` (schéma validé). Le temps de fabrication se joue en jeu par une animation des mains, sans attente sur une barre.

### 5.7 Météo et temps
- Une journée de jeu dure 40 min. Le ciel est physique et l'étalonnage suit le moment du jour.
- États : calme, brise, houle, pluie, brume, orage. Une chaîne de Markov par biome régit les transitions, avec des signes avant-coureurs (ciel, raies, baromètre fabriqué).
- La météo règle la houle (amplitude, période, direction), le vent, la visibilité et le refroidissement.

### 5.8 Faune
Chaque animal **donne une information**. Le tableau du brief fait foi ; les règles précises sont ici :
| Animal | Règle de simulation | Signal pour le joueur |
|---|---|---|
| Raies | 1 à 3 sous le radeau ; 2 à 5 min avant un orage, elles se mettent à sauter | annonce de l'orage |
| Tortues | suivent le cœur des veines principales ; l'une d'elles est toujours en route vers l'île la plus proche | direction d'une île |
| Mouettes | chapardent ce qui est posé et brillant ; au crépuscule, elles volent vers la terre ; nourries 5 fois, l'une d'elles s'apprivoise et rapporte de petits objets | direction de la terre ; compagnon |
| Sardines | bancs en boids (≤ 200 individus, imposteurs au loin) ; fuite brusque quand un prédateur approche | zone de pêche ; danger |
| Baleine | 1 passage tous les 2 à 4 jours de jeu ; son sillage crée une veine temporaire pendant 3 min | raccourci |
| Crabes de roche | sortent quand le niveau de la mer baisse (après un Feu) | confirmation que l'eau se retire |
| Requin peau bleue | il tourne autour du radeau, aileron dehors. Toutes les 4 à 6 min il resserre ses cercles puis ronge une plaque extérieure ; il chasse aussi le nageur resté plus de 7 s dans l'eau. La lance (ou, à défaut, le grappin) le fait fuir | ses cercles se resserrent : attaque dans moins de 30 s (modifié le 2026-12-22 à la demande de Léo) |
| **La Veilleuse** | congre géant aux motifs lumineux, la nuit. Lumière et vibrations l'attirent, et elle défait les liaisons par en dessous | gérer les lanternes et le bruit |

**La Veilleuse**, trois réponses jouables : un leurre (une lanterne lâchée à la dérive l'attire ailleurs), l'évitement (tout éteindre, ne plus bouger, ancre flottante pour réduire le bruit) ou le harpon (elle recule et revient plus méfiante). On ne peut pas la tuer à la première rencontre. Plus tard, une fin de quête permet de l'apaiser pour de bon, sans la tuer.

### 5.9 Îles et niveaux de la mer
- **Six biomes** : granit et bruyère, salines, pinède noyée, ville en escaliers, cimetière de navires, îlot volcanique.
- **Mer ouverte** : des îles de trois modèles (jungle, atoll, volcan) à des places fixes tirées de la graine, repérées sur une carte marine ; leurs ressources reviennent quand on s'éloigne (ADR 0011).
- **Petites îles** générées à partir d'une graine (Terrain3D + éléments posés à la main), 30 à 120 m de diamètre.
- **Sept Feux** faits à la main : six Feux, un par biome, plus le Feu-Mère, sous la tour de départ (voir la bible narrative).
- **Sept niveaux de la mer** (0 = départ, 6 = après le dernier Feu). Chaque île est conçue et vérifiée à chaque niveau : `tools/capture` fait une image par niveau, et le contrôle refuse une île sans ces sept captures.

### 5.10 Récit
Sept carnets de gardiens (un par Feu), des lieux qui racontent par leur état, trois rencontres (les Flottants), deux fins. Détail dans `STORY_BIBLE.md`.

### 5.11 Interface
Diégétique d'abord :
- **Carte des courants** : sur la table de la chambre de veille, on la dessine soi-même. Une veine apparaît quand on l'a suivie ou qu'on l'a lue dans un carnet.
- **Besace** : on l'ouvre, et les objets y sont rangés en vrai, avec un volume.
- **Carnet** : on le feuillette, on y retrouve ses notes, ses recettes et son état.
- Ce qui reste hors du monde : sous-titres, aide aux commandes (désactivable), menus.

### 5.12 Sauvegarde
Instantané versionné de l'état de `Rado.Sim` (sérialisation binaire + en-tête JSON avec la version du schéma), avec migrations testées. Sauvegarde automatique au réveil et à l'entrée d'une île, et trois emplacements manuels.

## 6. Personnages jouables
Maëlle et Ilario, au choix au début. Même gameplay, voix et carnet personnels différents (bible narrative).

## 7. Hors périmètre (sauf décision contraire)
- Multijoueur avant la phase 8.
- Combat comme activité principale : on se défend, on ne chasse pas les monstres.
- Monde ouvert infini : la mer est finie (≈ 12 × 12 km), avec des bords de tempête justifiés par le récit.
- Éditeur de niveaux, mods.

## 8. Accessibilité (phase 7, mais prévue dès l'architecture)
Daltonisme (les signes ne reposent jamais sur la couleur seule), taille du texte, mode « mal de mer » (horizon stabilisé, roulis de caméra réduit), maintien ou bascule pour chaque action tenue, sous-titres avec indication de direction, remappage complet, manette.

## 9. Performance (rappel)
60 images/s de moyenne en 1080p, jamais sous 45, avec le préréglage « GTX 980 ». Au maximum 3 Go de mémoire vidéo et 2,5 Go de RAM. Simulation, physique et faune tiennent ensemble en 5 ms par image. Les budgets par poste sont dans `ART_BIBLE.md` §8 et dans les ADR.
