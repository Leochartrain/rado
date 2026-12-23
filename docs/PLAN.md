# Rado : plan de production

> Phases, jalons, état. Mis à jour à chaque fin de tâche.
> Dernière mise à jour : 2026-12-23.

## État

| Phase | État |
|---|---|
| 0. Reconnaissance et plan | **Livrée, en attente de validation** (documents de premier jet, mesures faites) |
| 0bis. PMV en boîte grise | **Jouable** (2026-12-22), à tester par Léo |
| 1. Fondations | **en cours** (branche `phase-1`) : sauvegarde, menu, contrôle, captures faits ; reste chaîne Blender et hook |
| 2. Tranche verticale | **entamée** : ciel, mer, bras provisoires |
| 3 à 7 | à faire |
| 8. Coopération | seulement sur demande |

## Phase 0 : reconnaissance (résultats)

### Machine (relevé du 2026-12-22)
| | |
|---|---|
| Processeur | i5-6400, 4 cœurs, 4 threads |
| RAM | 7,9 Go, **2,9 Go libres** avec Discord, Chrome, Defender et l'overlay NVIDIA ouverts |
| Carte graphique | GTX 980 4 Go, pilote 582.78 (32.0.15.8278, juin 2026), Vulkan 1.4.312 |
| Écran | 1920 × 1080, 144 Hz |
| C: | SSD SATA 128 Go, **19 Go libres** |
| D: | **disque dur** 1 To, 508 Go libres (projet, Godot, Blender ici) |
| Outils présents | git 2.56, git-lfs 3.8, Python 3.9 (`py`), Node 24, gh |
| Absents au départ | .NET 10 SDK et Godot (ajoutés depuis en portable), Blender, ffmpeg, 7-Zip |

Le projet vit sur D:, un disque dur : les imports Godot et les rendus Blender seront plus lents que sur SSD. Accepté (C: n'a que 19 Go libres).

### Outils, versions épinglées
| Outil | Version | Où | Remarque |
|---|---|---|---|
| Godot .NET | **4.8 stable** (10/12/2026), SHA-512 vérifié | `D:\claude\outils\godot` (portable) | exige le SDK .NET 10 |
| Godot standard | 4.8 stable | idem | pour les démos GDScript et l'outil de capture |
| .NET SDK | 10.0 (dernier correctif du canal) | `D:\claude\outils\dotnet` (portable, `-NoPath`) | pas d'installation système |
| Blender | 5.2 LTS (14/07/2026, support jusqu'en juillet 2028) | à installer (portable zip) | phase 1 |
| gdUnit4 (GDScript) | 6.2.3 (01/11/2026) | addon | tests de scènes |
| gdUnit4Net | **5.1.0-rc7** | NuGet | seule version qui cible .NET 10 (la 5.0.0 stable ne cible que net8/net9). Préversion : à épingler, avec repli sur gdUnit4 GDScript |
| xUnit | v3 | NuGet | tests de `Rado.Sim` |

### Mesures d'océan, GTX 980, 1080p, plein écran, sans synchronisation verticale
Outil : `D:\claude\outils\rado-phase0\bench\rado_bench.gd` (8 s de préchauffage, 20 s de mesure, temps GPU mesuré par Godot).

| Démo | Godot | Pilote graphique | Img/s moy. | 1 % bas | GPU ms moy. | Mémoire vidéo | Triangles |
|---|---|---|---|---|---|---|---|
| GodotOceanWaves, FFT 1024 × 3 cascades, maillage haut | 4.8 | Vulkan | **130** | 120 | **3,05** | 787 Mo | 67 k |
| godot4-oceanfft, FFT 128, quadtree | 4.8 | Vulkan | 47 | 43 | 16,5 | 821 Mo | 13,6 M |
| godot4-oceanfft | 4.8 | Direct3D 12 | 38 | 36 | 20,9 | 843 Mo | 13,6 M |

Constats :
- **GodotOceanWaves ne fonctionne plus tel quel** sur Godot 4.7.2 ni 4.8 (validation plus stricte des push constants et des images `readonly`). Deux corrections de deux lignes suffisent (bourrage des push constants supprimé, qualificatif `readonly` retiré). Il reste un petit avertissement de texture sur les embruns. Le dépôt n'a pas bougé depuis avril 2025 : on **s'inspire de sa technique** (spectre TMA, cascades, clipmap, éclairage) dans notre propre code, sans l'intégrer tel quel.
- **godot4-oceanfft** : le coût vient du maillage (13,6 M de triangles), pas de la FFT. Écarté.
- **Vulkan est environ 25 % plus rapide que Direct3D 12** sur cette carte. Choix : Vulkan, avec D3D12 en repli dans les options.
- La FFT tient dans le budget de 3,5 ms pour l'océan. L'approche par défaut de l'ADR 0003 est confirmée.

### Dépôts et compléments étudiés (licence, dernier commit au 2026-12-22)
| Dépôt | Licence | Activité | Compatibilité | Verdict |
|---|---|---|---|---|
| 2Retr0/GodotOceanWaves | MIT | avril 2025 | cassé en 4.7/4.8, réparable | **S'inspirer de la technique** (FFT visuelle) |
| tessarakkt/godot4-oceanfft | MIT | nov. 2025 | tourne en 4.8 | Écarté (maillage trop lourd, travail en cours) |
| NPARKYN84/bounded-buoyancy | MIT | nov. 2026, 1 étoile | 4.4+ | Lire pour l'idée de masse ajoutée ; notre flottabilité est dans `Rado.Sim` |
| TokisanGames/Terrain3D | MIT | v1.1.0 (30/10/2026), actif | annoncé 4.5 à 4.8+ | **Intégrer** (îles, phase 5) |
| godot-gdunit-labs/gdUnit4 | MIT | v6.2.3, actif | 4.7+ | **Intégrer** |
| godot-gdunit-labs/gdUnit4Net | MIT | 5.1.0-rc7, actif | .NET 10 en préversion | **Intégrer**, version épinglée |
| TokisanGames/Sky3D | MIT | v2.1.0 (mai 2026), actif | 4.x | **Candidat ciel et cycle jour/nuit**, à mesurer en phase 2 |
| NeoCry/BrunetonSkyAtmosphere | MIT | nov. 2026, 15 étoiles | 4.4+ | Référence technique pour un ciel physique maison |
| HungryProton/scatter | MIT | sept. 2026, très utilisé | 4.x | **Candidat végétation** et placement d'éléments sur les îles |
| dreadpon/godot_spatial_gardener | MIT | mars 2025 | 4.x | Repli végétation |
| limbonaut/limboai | MIT | déc. 2026, très actif | 4.x, GDExtension | **Candidat IA** (arbres de comportement de la faune, côté client) ; les décisions de la faune restent dans `Rado.Sim`, donc probablement un arbre de comportement maison en C# |
| Cordes : verlet-rope, rope-gen-mesh-3d… | MIT | variés | | **Écartés** : la corde est simulée en C# (verlet, 24 à 40 nœuds), rendue en tube (ADR 0007) |
| expressobits/steam-multiplayer-peer | MIT | déc. 2025 | GDExtension | Phase 8 seulement |

Packs : Poly Haven et ambientCG (CC0), Kenney (CC0), Quaternius UAL (CC0, à revérifier à l'import), MPFB (code GPL ; les ressources générées et les ressources « système » ont leur propre licence, souvent CC0, **à vérifier élément par élément** et à noter dans `THIRD_PARTY.md`).

## Phase 0bis : PMV en boîte grise (ajoutée le 2026-12-22)

Objectif : un jeu jouable tout de suite, sur lequel on passera ensuite le temps à améliorer. Modèles géométriques simples, mer en Gerstner, **contenu provisoire signalé comme tel**.

Contenu :
- [x] Solution .NET : `Rado.Sim` (C# pur : vagues, courant, épaves, besoins, inventaire, recettes, radeau hexagonal) + tests xUnit
- [x] Projet Godot 4.8 .NET : mer Gerstner (même formule qu'en C#), radeau qui flotte et tangue
- [x] Joueur à la première personne qui marche sur le radeau en mouvement
- [x] Grappin : charger, lancer, accrocher, ramener
- [x] Épaves qui dérivent dans le courant (bois, plastique, métal, caisses), apparition et recyclage hors de vue
- [x] Soif, faim, inventaire, construction de plaques hexagonales, alambic, nourriture
- [x] Cycle jour/nuit simple, sons provisoires
- [x] `tools/check` minimal (compilation + tests)

### Résultats mesurés (GTX 980, 1080p plein écran, 15 s, robot actif)
219 img/s en moyenne, 5,2 ms au 99e centile, 230 Mo de mémoire vidéo, 86 Mo de RAM allouée par Godot (hors .NET). `tools/check` au vert : 10 tests de simulation, et un essai avec de vrais clics et touches.

### Ce qui manque ou reste provisoire
- Pas de nage, pas de météo, d'animaux, d'îles ni de récit.
- Modèles en volumes simples, bras gantés provisoires (générés par le code), sons synthétisés, interface classique.
- Mer sans FFT ; corde sans simulation (affaissement calculé) ; pas de vue sous l'eau.
- Le froid, la masse, le gîte et l'usure du radeau ne sont pas simulés : il suit la houle.
- Recettes, vagues et courants sont dans le code, pas encore dans `data/`.
- Équilibrage jamais testé par un humain.

### Ajouts après le PMV (2026-12-22, branche `phase-1`)
- **Sauvegarde versionnée** (`SaveGame.cs`, JSON) : une partie rechargée continue à l'identique (testé). Automatique toutes les 60 s, à la pause et en quittant. Fichier précédent gardé en `.bak`, fichier illisible mis de côté. Écart avec SPEC 5.12 : JSON au lieu de binaire, un seul emplacement ; position du joueur et direction du regard non enregistrées.
- **Horloge de la mer** : `double` côté Sim et boucle de 600 s pour les vagues, sinon la précision se dégradait en quelques heures.
- **Menu pause** : volume, souris, roulis, nouvelle partie, quitter. Pause automatique si la fenêtre perd le focus.
- **Ciel** : nuages, soleil, lune, étoiles. **Mer** : écume en dentelle, collerette autour du radeau, crêtes translucides (64 plaques au maximum pour le masque du pont).
- **Mesure** : 95 img/s en 1080p, 11,9 ms au 99e centile, 232 Mo de mémoire vidéo, **avec une autre partie ouverte en même temps** : à refaire seul.

### Retours de Léo du 2026-12-22 (soir)
Demandé et fait : eau transparente, mer moins agitée, menu de paramètres, inventaire, vrais modèles, nage, requin. **Le froid est reporté** (à sa demande).
- **Eau claire** : réfraction et absorption par la profondeur (`ocean.gdshader`). Banc de sable vers -14,5 m, formule en double dans `Sea/Seabed.cs` et `seabed.gdshader`. Écart avec la bible d'histoire : on est sur des hauts-fonds, à trancher quand viendront les îles.
- **Corps du joueur** dans la simulation (`PlayerBody.cs`) : marche, saut, nage, plongée, souffle de 28 s, remontée à bord. Marcher ne fait jamais tomber à l'eau, il faut sauter.
- **Tonneaux immergés** : suspendus sous un flotteur de liège, inaccessibles au grappin.
- **Requin** (`Shark.cs`) : rôde aileron dehors, attaque une plaque extérieure toutes les 4 à 6 min, jamais la plaque de la lanterne ni une plaque qui couperait le radeau ; chasse le nageur après 7 s. Trois coups de lance (ou six de grappin) le font fuir. Inspiré du principe général du genre, règles et valeurs propres à Rado.
- **Météo** (calme, brise, houle, pluie, brume, tempête), **raies** qui bondissent dans les 3 min avant une tempête, **mouettes** qui signalent les caisses, volent ou s'apprivoisent.
- **Sauvegarde version 2** ; les parties de la version 1 s'ouvrent encore (testé avec un vrai fichier).
- **Mesure** en 1080p, qualité moyenne : 110 img/s sur le radeau, 124 sous l'eau, 108 en tempête, 390 Mo de mémoire vidéo. Une mesure isolée à 65 juste après une compilation, non reproduite. Une ancienne partie tournait à côté.

Reste provisoire : sons synthétisés, pas de bras visibles pendant la nage, mouettes et raies générées par le code, pas de nourriture autre que les biscuits, rien à ramasser sur le fond.

### Demandes de Léo du 2026-12-23
**Fait** : mêmes types de ressources que Raft, construction, vent et voile, touches réglables.
- **Ressources** : planches, plastique, feuilles (à la surface) ; ferraille, pommes de terre, betteraves (tonneaux) ; pierre, sable, argile, algues, minerais (au fond) ; corde, clous, briques (à la main) ; lingots, verre (fonderie).
- **Construction** (`Structure.cs`) : fondation, plancher, poteaux, mur, rambarde, fenêtre, porte, escalier, toit, blindage. Trois étages. Un étage tient sur les poteaux, murs ou escaliers du dessous et dépasse de 2 cases au plus ; ce qui n'est plus soutenu tombe et rend la moitié.
- **Navigation** (`Wind.cs`, ADR 0008) : fanion, voile à orienter, ancre, pagaie.
- **Touches** : onglet « Touches et souris », chaque action se change, une touche déjà prise est échangée.
- **Sauvegarde version 3**, versions 1 et 2 encore lues (objets convertis).
- **Mesure** 1080p, qualité moyenne : 123 img/s petit radeau, 107 grand radeau à étage, 101 en construisant, 137 sous l'eau.

### Demandes de Léo du 2026-12-23, deuxième série
**Fonds marins** (ADR 0009)
- Relief : plaine vers -15 m, récifs vers -9 m, canyons vers -45 m ; rochers, coraux, forêts d'algues (on s'y cache du requin). La couleur et la lumière baissent avec la profondeur.
- Épaves à fouiller : la première est près du départ, 3 à 5 coffres accessibles chacune. Seuls ces coffres donnent des engrenages de laiton.
- Animaux : bancs de poissons, tortue qui mène à une épave non fouillée, méduses qui piquent, baleine qui passe.

**Menus et fabrication**, inspirés du principe de Raft (onglets, liste, détail, table de recherche), avec les couleurs, icônes et règles de Rado
- Fenêtre à cinq onglets : matériaux, outils, vivre à bord, naviguer, plonger.
- **Table d'étude** : démonter un objet l'apprend. Sept recettes à débloquer, dont la fonderie, la lanterne et le grappin renforcé.
- **Canne à pêche** (`Fishing.cs`), **gril**, **bac de culture**, **appât** contre le requin.
- **Plongée** : palmes (vitesse ×1,4), bouteille d'air (souffle ×3), lampe automatique.
- Barre de 7 cases : la canne est en [5], boire passe en [6], manger en [7].
- **Sauvegarde version 5**, versions 1 à 4 encore lues.
- Écart avec SPEC 5.6 : les recettes à étudier sont visibles d'avance, en grisé, avec ce qu'il faut étudier.

**Mesure** 1080p, qualité moyenne : 124 img/s grand radeau (99e centile 9,1 ms), 126 sac ouvert, 158 au fond d'un canyon avec la lampe, 141 dans les algues, 123 devant une épave. 520 à 650 Mo de mémoire vidéo.

Pas fait : sac à places limitées, usure des outils, îles, vrais sons, bras visibles pendant la nage.

### Demandes de Léo du 2026-12-23, troisième série
**Dérive** : le radeau avance six fois plus vite (1,3 m/s, 2,3 sous voile), les débris arrivent de devant et glissent le long de la coque, sillage et moustache d'écume. Le radeau ralentit pour un nageur (ADR 0008).

**Île déserte** (ADR 0010, `Island.cs`, `LandLife.cs`, `IslandView.cs`)
- Première île à 250 m dans le sens du vent. Le radeau s'y échoue et attend.
- Cocotiers, bananiers, jungle, fougères, fleurs, source d'eau douce, colline avec un drapeau, « SOS » en pierres, épave sur le bord du lagon.
- Campement d'un naufragé : cabane, foyer, coffre, journal de cinq pages.
- À ramasser : noix de coco, bananes, bois flotté, feuilles, pierres, argile, algues. Tout repousse ou revient en 10 à 25 min.
- Chèvres (fuient si l'on court, donnent du lait contre à manger), crabes (à attraper, à griller), perroquets.
- **Sauvegarde version 6**, versions 1 à 5 encore lues.
- **Mesure** 1080p, qualité moyenne : 79 img/s face à l'île, 95 sur la plage, 108 dans la jungle, 114 en mer (99e centile 13,6 ms au pire), 787 Mo de mémoire vidéo.

**Ajouts de la nuit du 23 décembre** (choisis sans Léo, à valider avec Léo)
- Foyer de la cabane à rallumer : 2 planches, éclaire, cuit les aliments, s'éteint après 5 à 10 min.
- Dormir de 19 h à 7 h dans la cabane ou dans un hamac : soif et faim à moitié, soigne, les cuissons finissent. Refusé pendant une attaque de requin.
- Quatorze objectifs dans l'ordre, un seul affiché, aucun n'est bloquant (`Goals.cs`, réglage pour les cacher).
- Boussole : cap, vent, terre la plus proche, radeau quand on en est loin (`CompassStrip.cs`).
- Les débris n'apparaissent plus dans la jungle. Vagues calculées par quatre : un pas de simulation passe d'environ 97 à 50 µs en mer.
- La nuit, le plancton brille dans le sillage et autour du nageur (`ocean.gdshader`). Mesure en mer, 1080p : 103 img/s le jour, 101 la nuit.
- Dans l'eau, deux bras nagent la brasse à la place du grappin. Noix de coco et bananes se plantent dans le bac.
- Les îles après la première sont sauvages : pas de campement, relief et colline différents, minerais de fer et de cuivre à terre. Troncs penchés solides jusqu'à hauteur des yeux.
- Longue-vue (touche C, modifiable) ; feu, gril et fonderie crépitent. Une nouvelle touche ne dérange plus celles choisies par le joueur.
- Mesure à terre, 1080p : 108 img/s sur la plage, 104 dans la jungle sauvage, 79 devant le feu la nuit (840 Mo de mémoire vidéo).
- Orage : éclairs au loin, tonnerre retardé selon la distance (`Lightning.cs`, réglage pour couper les flashs). Lucioles sur les îles la nuit (`firefly.gdshader`).
- Trésor enterré sur chaque île sauvage, sous une croix de pierres : trois coups de pagaie (`Island.Treasure`, `World.Dig`). Mise en scène : `--wild --beast=Treasure --give --paddle --use=2`.
- Retours de Léo du 23 décembre au matin :
  - Butin en bas à droite, avec image et nombre (`PickupFeed.cs`). Les lignes « +2 … » ont quitté le centre de l'écran.
  - Touche dessinée sur l'objet à portée (`Prompt.cs`). Maintenir pour miner, creuser ou ouvrir : `World.WorkFor`, `World.Work`, `Intents.Work`. Un appui bref (`World.Touch`) ne suffit que pour ce qui se ramasse.
  - Démarche : `Main.Gait`, calée sur la distance parcourue, réglage « Mouvement de la vue en marchant ».
  - Quatre requins (`SharkTraits`) : bleu, marteau, tigre, blanc. Un autre peut venir après une fuite de plus de 40 m. Quatre baleines (`Whales.cs`) : à bosse, cachalot, bleue, famille d'orques, avec leur souffle.
  - Sauvegarde version 8 : espèce du requin et de la baleine. Mise en scène : `--portrait=Tiger`, `--whale=Sperm`, `--shark=White`, `--beast=Iron --work`.
- **Branche `phase-2-archipel`** (demande de Léo : plusieurs îles, aller où on veut, ressources qui reviennent, performances) :
  - Archipel et trois modèles d'îles, repousse en s'éloignant, voile dans toutes les directions ([ADR 0011](adr/0011-archipel.md)).
  - Carte marine (`Chart.cs`, touche V) : îles vues, noms, clic pour fixer un cap, repris sur la bande du haut. La bande s'affiche toujours ; l'objet Boussole y ajoute la terre la plus proche.
  - La touche R oriente toutes les voiles depuis n'importe où à bord. Voile moins chère : 6 planches, 6 feuilles, 2 cordes.
  - Les quatre requins viennent dès le premier jour, selon les eaux (`SharkTraits.Common`) : blanc au large profond, tigre près des îles, marteau sur les hauts-fonds.
  - Résolution automatique (`Pace.cs`, réglage « Alléger l'image quand le jeu ralentit »).
  - Mesures à 1080p : mer 103 → 117 img/s, au large de l'île 81 → 108, jungle 95 → 100. Traversée à 25 m/s devant plusieurs îles : 25 ms au pire, contre 150.
  - Outils : `--probe` (coût de chaque élément pour la carte graphique), `--tow=vitesse,angle` avec `--bench` (à-coups en route), `--wild=Atoll|Volcano|Jungle`, `--menu=map`.
  - Sauvegarde version 9, versions 1 à 8 encore lues.
- **Sauvegarde version 7** (objectifs), versions 1 à 6 encore lues.

## Questions pour Léo (sans urgence, le PMV n'en dépend pas)
1. **Q1, priorité** : après le PMV, d'abord la beauté (phase 2) ou d'abord plus de jeu (phase 3) ?
2. **Q2, durée** : 12 à 18 h pour l'histoire, est-ce la bonne taille ?
3. **Q3, mort** : évanouissement avec pertes par défaut, mort définitive en option ?
4. **Q4, récit** : la bible narrative (la Braise, les Flottants, les deux fins) te plaît-elle ?

## Phases suivantes

Celles du brief, inchangées (1 à 8), avec un seul ajustement : la phase 1 reprend le PMV comme base au lieu de partir de zéro.

## Radeau carré et décoration (2026-12-23, branche `phase-3-radeau-carre`)

À la demande de Léo : grille carrée de 1,5 m, demi-mur, portillon, onglet Décoration (13 objets), débris qui remontent près du radeau quand la route est vide.

**Mesure** 1080p : 121 img/s dans la partie de Léo, 102 sur une grande base meublée.

### Se rapprocher de Raft, sans le copier (2026-12-23, même branche)

Demande de Léo (appel vocal) : s'inspirer fortement de Raft, avec la direction artistique de Rado, et continuer seul. Mécaniques et habitudes du genre reprises, modèles, textes et valeurs à nous.

| Fait | Où |
|---|---|
| Grappin précis, cercle sur l'eau, plusieurs prises ; filets posés sur l'eau, dix objets | ADR 0013 |
| Sac à cases, barre de 10, vêtements portés, trois coffres, outils qui s'usent | ADR 0014 |
| Bouteilles à remplir, purificateur au bois | `World.Dip`, `Station.Purifier` |
| Requin qu'on peut tuer, dépecer, griller, accrocher en trophée ; lance en fer | `Shark.cs` |
| Haches et arbres à abattre, souches qui repoussent | `Island.Trees` |
| Meubles et machines posés n'importe où, dans tous les sens, repris entiers | `Fixtures.cs` |
| Échelle, toit de palmes en pente qui se raccorde tout seul | `Structure.cs`, `Props.Slope` |
| Grand bac, épouvantail, mouettes pillardes, marmite et cinq plats à effet | `Fixture.Jobs`, `Recipes.PerkOf` |
| Machine à vapeur et barre à roue : le radeau tourne, avance contre le vent et brûle des planches ; la barre seule conduit les voiles | ADR 0015, `Raft.Steering` |
| Chasse : sangliers des îles sauvages (ils chargent tout droit), arc, flèches de pierre et de fer, gilet de cuir, ragoût qui rend costaud | `Archery`, `LandLife.StepBoar`, `HuntTests` |
| Élevage : poules sur les îles, filet à lancer, bête portée dans les bras, bac à herbe (elles y vont seules), lait, œufs, omelette qui porte chance ; dix bêtes au plus, elles ne meurent jamais de faim | `Herd`, `LandLife.Snare`, `HerdTests` |
| Radeaux abandonnés : quatre sortes (pêcheur, jardinier, marin, bricoleur), un dans plus d'un carré de mer sur deux, entre les îles ; on y monte, on les fouille (caisses, malle, tonneaux), le carnet de bord apprend une recette ; vidé et hors de vue, il coule et un autre prend sa place ; des mouettes tournent au-dessus | `Strays`, `PlayerBody.Visit`, `StraysView`, `Weld`, `StrayTests` |
| Chasse au trésor : boîtes à biscuits, valises et coffres-forts enterrés sur toutes les îles (rien ne les montre), détecteur de laiton qui tinte de plus en plus vite et dont l'aiguille monte, pelle qui les sort coup par coup et prend aussi sable et argile, pièces anciennes pour le futur comptoir ; ce qui est déterré ne revient pas | `BuriedTests.cs` (9 essais), test joueur, images (atoll, volcan, jungle), sauvegarde v21 |
| Trois modes de jeu dans le menu pause : survie, paisible, créatif (gratuit, vol en appuyant deux fois sur saut) | `World.Mode`, `PlayerBody.Fly` |

Sauvegarde version 21, versions 1 à 20 encore lues.

**Outils de mise en scène ajoutés** : `--mode=Creative`, `--fly=x:y:z`, `--steer=degrés:allure`, `--near=Boar:Charge:6` (avec `--wild` et `--island=20,5`), `--herd=x:z[:hungry]`, `--stray=Fisher[:aboard|Crate|Trunk|Barrel|Logbook|swim]`, `--arms=Goat`, `--novice` (rien d'étudié), `--deck=5x3`, `--place=Pot@2:0:90`, `--placing=Chair:45`, `--stand=1:0`, `--hut`, `--busy=FishStew`, `--eat=SharkRoast`, `--eye=x:y:z --eyeto=x:y:z`.

**Reste à faire** : relais flottant (ci-dessous), récepteur radio, fondations triangulaires, peinture, objets accrochés aux murs, mesure des performances près d'un radeau abandonné, mémoire du jeu (environ 2 Go).

**Prochain : relais flottant de la Compagnie des Feux** (conçu, rien n'est écrit). Un `Stray` de 3 x 3 carrés, de sorte `Relay`, jamais pillé, dont un toujours proche du départ. Comptoir (`Stash.Counter`, un appui sur [E]), auvent, étagères, grande lanterne visible de loin. Tenu par un veilleur mécanique original : tête en lanterne de phare aux volets qui clignent, torse en cloche de laiton avec un hublot sur ses rouages. Vend et rachète contre des pièces anciennes, stock renouvelé tous les trois jours, objets de décoration vendus seulement là. À enregistrer : relais vus et stock pris (sauvegarde v22). Fenêtre d'échange, marque sur la carte marine.
