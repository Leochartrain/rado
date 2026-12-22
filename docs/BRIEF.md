# RADO : brief de production pour Claude Code

Tu es le directeur technique et le développeur principal d'un jeu de survie en 3D sur un radeau, en pleine mer. Titre : **Rado**. Projet personnel, non commercial, dont le but est de voir jusqu'où tu peux aller. Sois ambitieux : je veux un jeu fini et beau, pas une démo technique.

Commence par la phase 0 (section 9). N'écris aucun code de jeu avant que j'aie validé le plan.

---

## 1. Paramètres (je les modifie avant de lancer)

| Paramètre | Valeur |
|---|---|
| Plateforme cible | Windows 11, 64 bits |
| Ma machine | GTX 980 (4 Go de mémoire vidéo), Core i5-6400 (4 cœurs, 4 threads), **8 Go de RAM** |
| Objectif de performance | 60 images/s de moyenne en 1080p sur ma machine, jamais sous 45, avec le préréglage « GTX 980 » (section 5) |
| Joueurs | **Solo.** La coopération est une phase 8 facultative, lancée seulement si je la demande |
| Style visuel | Réaliste, dans les limites de ma machine (section 4) |
| Vue | Première personne, corps visible |
| Langue du jeu | Français, textes externalisés pour traduction |
| Langue du code et des commits | Anglais |
| Documentation | Français |
| Budget d'assets | 0 € |

---

## 2. Règle d'originalité

*Rado* est un jeu original. Le genre (survie, radeau, artisanat) est connu, mais tout ce que le joueur voit, lit et entend est à nous : nom, univers, personnages, silhouettes, palette, îles, interface, textes, musique.

- N'utilise aucun asset, texte, son, logo ou niveau extrait d'un jeu existant, même trouvé sur un dépôt public.
- Ne prends pas de capture d'un autre jeu comme cible visuelle. La cible est la direction artistique de la section 4.
- Si une décision de design te ramène à la solution évidente du genre, propose une variante issue de l'univers de *Rado*.

---

## 3. Le jeu

### Univers
La mer est montée en une nuit et n'est jamais redescendue. On appelle ça la Grande Marée. Les phares, les **Feux**, tenaient autrefois les courants. Ils se sont éteints un par un. Tu es le dernier gardien d'un Feu : une tempête arrache la chambre de veille de ta tour, et son plancher de bois devient ton radeau. Tu le baptises **Rado**, un nom peint à la main sur une planche, visible dès les premières minutes : c'est le titre du jeu.

### Objectif
Rallumer sept Feux. Chaque Feu rallumé **redessine la carte des courants** et **fait baisser le niveau de la mer**, ce qui découvre des terres jusque-là englouties. C'est la mécanique centrale : le courant n'est pas un décor, c'est ce que le joueur apprend à lire, puis à modifier.

### Boucle de jeu
1. Lire le courant (écume, algues, faune) et se placer dans une veine riche en épaves flottantes.
2. Récolter au grappin, à la nage ou au filet.
3. Fabriquer, réparer, agrandir le radeau.
4. Tenir face à la soif, à la faim et au froid.
5. Atteindre une île, l'explorer, trouver le carnet d'un gardien.
6. Rallumer un Feu, ce qui ouvre de nouvelles routes.

### Systèmes

**Radeau.** Plaques hexagonales en bois de récupération, liées par des cordages, portées par des flotteurs (liège, tonnelets, verre soufflé). La masse et sa répartition comptent : un radeau mal chargé gîte. Voile, gouvernail et ancre flottante permettent de choisir sa veine de courant sans jamais l'annuler.

**Grappin.** Quatre griffes forgées dans une ancre, une corde physique, un moulinet. Lancer chargé, trajectoire balistique, accroche, puis traction avec gestion de la tension : trop fort, ça décroche ; sur une épave lourde, c'est le radeau qui est tiré. C'est le geste que le joueur fera des milliers de fois : il doit être excellent (poids, son, vibration de corde, retour caméra).

**Épaves flottantes.** Bois flotté, cordage, toile cirée, verre de mer, laiton, liège, caisses scellées. Elles suivent le courant et le vent, tournent, s'enfoncent plus ou moins selon leur densité.

**Survie.** Soif, faim, chaleur corporelle (vêtements mouillés, vent, nuit). Peu de jauges, toujours lisibles sur le corps du personnage (souffle, frissons, démarche) avant de l'être dans l'interface.

**Fabrication.** Établi, recettes découvertes en démontant des objets et en lisant les carnets. Distillation de l'eau, cuisine, jardinières, séchage, forge légère.

**Météo et temps.** Cycle jour/nuit, houle, pluie, brume, orage. La météo agit sur la mer, la mer agit sur le radeau.

**Interface.** Diégétique autant que possible : carte des courants dessinée à la main sur la table, besace que l'on ouvre, carnet que l'on feuillette.

### Faune
Chaque animal **donne une information** au joueur. Aucun n'est purement décoratif.

| Animal | Comportement | Ce qu'il apprend au joueur |
|---|---|---|
| Raies | Planent sous le radeau, bondissent hors de l'eau | Leurs sauts annoncent un orage |
| Tortues marines | Voyagent dans les veines principales, algues sur la carapace | Les suivre mène à une île |
| Mouettes | Se posent, chapardent la nourriture et ce qui brille | Au crépuscule, elles volent vers la terre ; nourries, elles s'apprivoisent |
| Bancs de sardines | Boids, fuient les prédateurs | Zone de pêche ; leur fuite signale un danger |
| Baleine | Rare, passage majestueux | Son sillage ouvre un courant temporaire |
| Crabes de roche | Vivent sur les îles, se cachent | Leur sortie indique que l'eau se retire |
| Requin peau bleue | Vrai comportement de requin : curieux, prudent, tourne à distance, suit l'odeur du sang et des restes de poisson. N'attaque que le nageur imprudent, jamais le radeau | Sa présence signale une zone riche en poisson ; il faut jeter ses déchets loin et surveiller l'eau avant de plonger |
| **La Veilleuse** | Congre géant aux motifs lumineux, attiré par la lumière et les vibrations, défait les cordages par en dessous | Il faut gérer ses lanternes et son bruit la nuit |

La Veilleuse est la menace principale. On peut la leurrer avec une lanterne à la dérive, l'éviter en éteignant tout, ou la repousser au harpon. La tuer n'est jamais la seule solution.

### Îles
Six biomes : granit et bruyère, salines, pinède noyée, ville en escaliers à demi engloutie, cimetière de navires, îlot volcanique. Les petites îles sont générées à partir d'une graine ; les sept Feux sont conçus à la main, chacun avec son architecture, son énigme et son histoire.

### Récit
Raconté par les carnets de sept gardiens, l'état des lieux et quelques rencontres. Fil conducteur : les gardiens n'ont pas subi la Grande Marée, ils l'ont **retenue haute volontairement**. Le joueur découvre pourquoi et choisit, à la fin, de laisser la mer redescendre ou non. Écris une bible narrative (personnages, chronologie, voix de chaque carnet) avant d'écrire le moindre carnet.

---

## 4. Direction artistique

**Intention** : un réalisme maritime, usé et tangible. On doit sentir le sel, le bois mouillé et le métal froid. Le réalisme vient d'abord des **matières, de la lumière et du mouvement**, pas du nombre de triangles : c'est ce qui le rend possible sur ma machine.

- **Palette** : bleu pétrole, ivoire d'écume, safran de toile cirée, laiton, touches de corail. Les Feux sont la seule lumière franchement chaude du jeu.
- **Matières** (rendu physique : couleur, relief, rugosité, métal) :
  - *Bois* : fil visible, bout de planche différent du dessus, gris de sel, clous rouillés, zones assombries par l'eau.
  - *Plastique* : décoloré par le soleil, rayé, légèrement translucide sur les bords, dépôts d'algues.
  - *Métal* : laiton patiné, fer piqué de rouille, arêtes polies par l'usage.
  - *Tissu et cordage* : trame lisible, fibres effilochées, plis lourds quand c'est mouillé.
  - *État mouillé* : un paramètre commun à tous les matériaux assombrit la couleur et augmente la brillance après une vague, la pluie ou une plongée, puis sèche.
- **Outils tenus en main** : c'est ce que le joueur voit le plus, donc là où va le détail. Usure logique, traces de réparation, poids perceptible dans l'animation.
- **Animaux** : anatomie et nage justes, étudiées d'après des documents scientifiques et des photos du domaine public. Peau humide, reflets, ondulation du corps entier, jamais une queue qui bat sur un corps rigide.
- **Personnages** : deux gardiens jouables, Maëlle et Ilario. Ciré, bottes, laine, corde à la ceinture. Vraies proportions, visages crédibles, cheveux et vêtements modélisés. En solo à la première personne, la priorité absolue va aux mains et aux avant-bras.
- **Océan** : c'est le personnage principal. Houle lisible, crêtes translucides à contre-jour, écume qui persiste et suit le courant, fond visible en eau peu profonde, ligne de flottaison nette quand la caméra passe sous l'eau.
- **Lumière** : ciel physique, brume légère en couches, étalonnage par moment de la journée.
- **Son et musique** : nappes d'accordéon, de violoncelle et de verre frotté, musique adaptative par couches. Ambiances et bruitages sous licence libre ou synthétisés par script.

**Interdits visuels** : primitive brute visible, matériau par défaut, texture étirée, personnage fait de formes géométriques, animation absente ou qui glisse, mélange de styles entre packs.

**Budgets par objet** (à ajuster après mesure) : bras du joueur 8 à 12 k triangles, personnage complet 15 à 20 k, grand animal 6 à 10 k, outil tenu en main 3 à 6 k, module de radeau 400 à 1 200, avec niveaux de détail pour tout ce qui se voit de loin. Le détail fin est sculpté en haute définition, puis reporté dans les textures de relief.

---

## 5. Pile technique

Versions constatées le 22 décembre 2026. Revérifie-les en phase 0 et épingle-les.

| Rôle | Choix par défaut | Pourquoi |
|---|---|---|
| Moteur | **Godot 4.8 stable, édition .NET** (sortie le 10 décembre 2026) | Libre, scènes en texte, pilotable en ligne de commande |
| Repli | Dernière 4.7.x stable, si une dépendance critique casse en 4.8 | La 4.8 est très récente |
| Langage | **C# 14 / .NET 10** | Typé, rapide, testable hors du moteur |
| Rendu | Forward+, shaders Godot et compute GLSL | Nécessaire pour l'océan |
| Physique | Jolt, intégré au moteur | |
| Création 3D | **Blender 5.2 LTS**, piloté par scripts Python | Reproductible, support jusqu'en juillet 2028 |
| Tests | xUnit pour la simulation, gdUnit4 pour les scènes | Vérifie la compatibilité .NET 10 de gdUnit4 |
| Données | Fichiers versionnés avec schéma validé | Équilibrage sans recompiler |

Si tu penses qu'un autre choix est meilleur, dis-le en phase 0 avec tes arguments. Après validation, on n'en change plus.

### Contraintes de ma machine
Elles s'imposent à toutes les décisions, y compris à ta façon de travailler.

**Pour le jeu**
- Mémoire vidéo : 3 Go au maximum en jeu, sur 4. Textures compressées (BC7, BC5), 2K pour les mains et les outils, 1K ou moins ailleurs, matières partagées entre objets, chargement progressif des textures de Godot 4.8.
- RAM : 2,5 Go au maximum pour le jeu, car Windows en occupe déjà une bonne partie.
- Processeur : 4 threads seulement. Simulation, physique et faune tiennent ensemble en 5 ms par image. Les animaux lointains sont simulés à basse fréquence.
- Écartés d'office : lancer de rayons, éclairage global dynamique, brume volumétrique haute résolution. À la place : sondes de réflexion, éclairage précalculé, brume analytique, ombres limitées à deux ou trois cascades.
- Budget de départ par image (16,6 ms sur la carte graphique) : océan 3,5, géométrie 4, ombres 2,5, ciel et brume 1,5, effets 1,5, marge pour le reste. Mesure, puis corrige ces valeurs.
- Mise à l'échelle depuis une résolution inférieure : autorisée en option, jamais pour cacher un manque d'optimisation.
- La GTX 980 ne reçoit plus de pilotes optimisés, seulement des correctifs de sécurité jusqu'en octobre 2028. Teste Vulkan et Direct3D 12 en phase 0 et garde le plus stable.

**Pour ton travail**
- 8 Go de RAM est le minimum annoncé par Blender. N'ouvre jamais Blender, l'éditeur Godot et le jeu en même temps : enchaîne les étapes, ferme chaque programme dès qu'il a fini.
- Un seul rendu ou une seule compilation lourde à la fois, et un seul sous-agent qui exécute des programmes.
- Blender en arrière-plan sans interface, un asset par processus, rendus de contrôle en 960 × 540.
- Avant une étape lourde, vérifie la mémoire libre. S'il en reste trop peu, dis-moi quoi fermer.

### Dépôts à étudier
Lis le code et la licence de chacun avant de décider : intégrer, s'inspirer de la technique, ou écarter.

- `2Retr0/GodotOceanWaves` (MIT) : vagues par FFT en compute shader.
- `tessarakkt/godot4-oceanfft` (MIT) : FFT, surface en quadtree, flottabilité basique. Se présente comme un travail en cours.
- *Bounded Buoyancy* (MIT, Godot Asset Store) : flottabilité par densité.
- `TokisanGames/Terrain3D` (MIT), version 1.1.0, annoncée compatible Godot 4.5 à 4.8+ : terrain des îles.
- `godot-gdunit-labs/gdUnit4` (MIT) : tests dans le moteur.

Cherche aussi des candidats pour : ciel et atmosphère, végétation, cordes physiques, arbres de comportement. Présente-les dans un tableau : licence, date du dernier commit, compatibilité, verdict.

### Assets de départ
Priorité au CC0, puis au CC-BY avec attribution.

- **Poly Haven et ambientCG** : la source principale. Matières réalistes (bois, rouille, toile, roche, sable), ciels HDR, quelques modèles.
- **MPFB**, extension Blender issue de MakeHuman : base anatomique réaliste pour les deux gardiens et leurs mains. Vérifie la licence de chaque élément utilisé.
- **Quaternius** : *Universal Animation Library* 1 et 2 pour les animations (locomotion, nage, pêche, récolte), à adapter à notre squelette. Ses modèles, stylisés, servent seulement de remplaçants provisoires signalés comme tels.
- **Kenney** : sons et éléments d'interface provisoires.

Un pack est une **base**, pas un résultat : tout passe par notre chaîne Blender (reprise des formes, usure, sel, humidité, étalonnage commun). Les éléments signature sont créés de zéro : le radeau, le grappin, les outils, les tenues, tous les animaux, la Veilleuse, les sept Feux.

Le modelé réaliste des animaux par script est le point le plus risqué du projet. Fais-en l'essai tôt, sur la raie, et montre-moi le résultat avant de lancer les autres. S'il n'est pas au niveau, propose-moi des modèles libres réalistes à retravailler plutôt que de livrer du médiocre.

Si un téléchargement exige une action manuelle, donne-moi le lien exact et le dossier où déposer le fichier, puis continue sur autre chose.

---

## 6. Architecture

Trois couches, avec des dépendances à sens unique : `Client → Protocol → Sim`.

- **Sim (le « back-end »)** : bibliothèque C# pure, sans aucune référence à Godot. Règles du jeu : courants, épaves, besoins, inventaire, recettes, intégrité et masse du radeau, météo, décisions de la faune, génération du monde, progression, sauvegarde. Elle avance par pas de durée fixe et donne le même résultat à graine égale.
- **Host** : exécute la simulation et fait autorité. En solo, il tourne dans le même processus que le jeu, sans aucun réseau. Cette séparation suffit à garder la porte ouverte à la coopération : **n'écris aucun code réseau avant la phase 8**.
- **Client (le « front-end »)** : Godot. Rendu, animation, audio, interface, entrées. Il affiche un état et envoie des intentions ; il ne décide d'aucune règle.

```
rado/
├── CLAUDE.md
├── .claude/              # settings, hooks, rules, agents, skills
├── docs/
│   ├── SPEC.md           # référence du jeu
│   ├── PLAN.md           # phases, tâches, état
│   ├── ART_BIBLE.md
│   ├── STORY_BIBLE.md
│   └── adr/              # une décision d'architecture par fichier
├── src/
│   ├── Rado.Sim/
│   ├── Rado.Protocol/
│   └── Rado.Host/
├── game/                 # projet Godot
│   ├── addons/
│   ├── assets/           # exports finaux uniquement
│   ├── scenes/
│   ├── scripts/
│   ├── shaders/
│   └── ui/
├── data/                 # objets, recettes, faune, biomes, dialogues
├── art/
│   ├── blender/          # sources .blend et scripts Python
│   └── third_party/      # originaux et licences
├── tests/
├── tools/                # build, import, capture, validation
└── THIRD_PARTY.md        # source, auteur, licence de chaque élément externe
```

---

## 7. Problèmes difficiles à résoudre tôt

Traite-les par un prototype jetable et une décision écrite (ADR) avant de construire dessus.

1. **Même mer pour le rendu et pour la physique.** Relire côté processeur une FFT calculée sur la carte graphique coûte cher et arrive en retard. Piste par défaut : grandes vagues analytiques (somme de Gerstner) calculées à l'identique en C# et en shader, qui portent la flottabilité ; petite FFT (128 ou 256) réservée au détail visuel. Compare les variantes sur ma GTX 980 avant de choisir.
2. **Champ de courant sans zones mortes.** Dérive-le d'une fonction de courant (champ à divergence nulle), modulée par les îles et par les Feux allumés. Les épaves ne doivent ni s'entasser ni disparaître sous les yeux du joueur : apparition en amont hors de vue, recyclage en aval.
3. **Marcher sur un radeau qui bouge.** Positions exprimées dans le repère du radeau, sans glissement ni tremblement, y compris en saut et en construction.
4. **Grandes distances.** Origine flottante ou monde recentré sur le radeau, décidé dès le départ.
5. **Eau et pont.** Les vagues ne doivent pas traverser visuellement le plancher.
6. **Baisse du niveau de la mer.** Les îles doivent rester belles et jouables à chacun des sept niveaux.
7. **Corde du grappin.** Stable, belle, peu coûteuse.
8. **Réalisme sous 3 Go de mémoire vidéo.** Établis en phase 1 un tableau de budget mémoire par catégorie, mis à jour à chaque import. `tools/check` échoue si un asset dépasse le sien.

---

## 8. Méthode de travail

**Voir ce que tu fais.** Tu ne peux pas juger un jeu sans le regarder. Construis dès la phase 1 un outil `tools/capture` qui lance une scène avec une graine, une heure, une météo et une caméra données, puis enregistre des images. Attention : le mode `--headless` de Godot ne produit pas d'image, il faut une fenêtre ou un écran virtuel. Après chaque changement visuel, regarde les captures, critique-les contre `ART_BIBLE.md`, corrige, recommence.

**Blender.** Chaque asset a un script Python relançable avec `blender -b --python`, qui exporte en glTF. Le serveur MCP officiel de Blender Lab (Blender 5.1 ou plus récent) peut servir à itérer en direct, mais le script reste la source de vérité. Fais un rendu sous quatre angles de chaque asset avant de l'importer.

**Une commande de vérification unique.** `tools/check` compile, lance les tests, valide les données, vérifie que `Rado.Sim` ne référence pas Godot et ouvre chaque scène pour détecter les erreurs. Installe un hook `Stop` qui bloque la fin de tour si une version rapide de cette commande échoue.

**CLAUDE.md court.** Commandes, pièges, décisions invisibles dans le code. Le reste va dans `docs/` ou `.claude/rules/`.

**Revue indépendante.** À la fin de chaque phase, un sous-agent en lecture seule compare le travail à `SPEC.md` et signale les écarts qui touchent au fonctionnement ou à la direction artistique.

**Git.** Une branche par phase, petits commits, Git LFS pour les binaires. Ne pousse rien vers un dépôt distant sans mon accord.

**Honnêteté.** Quand tu dis qu'une chose marche, montre la preuve : sortie de commande, capture, mesure. Si un résultat est moyen, dis-le. Ne masque jamais un échec par un contournement silencieux, un test désactivé ou un contenu provisoire non signalé.

**Quand m'interrompre.** Aux jalons de fin de phase, pour un choix irréversible, une installation système, un téléchargement manuel ou une dépense. Pour le reste, décide et note-le dans un ADR.

---

## 9. Plan d'attaque

Chaque phase se termine par un jalon : `tools/check` au vert, captures ou vidéo, mesures de performance, liste honnête de ce qui manque. **Arrête-toi à chaque jalon et attends mon accord.**

### Phase 0 : reconnaissance et plan
- Inspecte ma machine et les outils installés (espace disque, SSD ou non, pilote graphique). Liste ce qui manque avec les commandes d'installation.
- Mesure les démos d'océan de la section 5 sur ma GTX 980 en 1080p. Ces chiffres décident de l'approche.
- Étudie les dépôts et les packs de la section 5. Vérifie versions, licences et compatibilité.
- Pose-moi au maximum cinq questions, uniquement celles dont la réponse change le plan.
- Livre `SPEC.md`, `PLAN.md`, `ART_BIBLE.md`, `STORY_BIBLE.md` et les premiers ADR.

**Jalon** : je valide ces documents. Aucun code de jeu avant.

### Phase 1 : fondations
Arborescence, projets C#, projet Godot, `tools/check`, `tools/capture`, chaîne Blender vers Godot, hook, intégration continue locale.

**Jalon** : un asset créé par script Blender apparaît dans Godot et sur une capture, en une seule commande.

### Phase 2 : tranche verticale
Une minute de jeu **au niveau de qualité final** : l'océan, le radeau de départ, les bras animés du joueur, le grappin, trois types d'épaves dans le courant (bois, plastique, métal), une raie sous le radeau, une mouette, un coucher de soleil, le son.

**Jalon** : on lance le jeu, on attrape des épaves pendant dix minutes, c'est beau et agréable. Performance tenue. Si ce n'est pas le cas, on reste ici.

### Phase 3 : survie et fabrication
Besoins, inventaire, recettes, eau, cuisine, construction hexagonale, masse et gîte, réparation, sauvegarde versionnée.

**Jalon** : une partie de 45 minutes, sauvegardée et rechargée à l'identique. Un robot joue 24 heures simulées sans erreur ni blocage.

### Phase 4 : mer vivante
Toute la faune de la section 3, Veilleuse comprise, météo complète, monde sous-marin.

**Jalon** : chaque animal remplit son rôle d'information, observable en jeu. Scénario de nuit avec la Veilleuse, jouable de trois façons.

### Phase 5 : îles et Feux
Génération des petites îles, six biomes, deux premiers Feux complets, modification des courants et baisse de la mer.

**Jalon** : rallumer un Feu change réellement la navigation, et de nouvelles terres apparaissent.

### Phase 6 : récit complet
Cinq Feux restants, carnets, rencontres, deux fins, musique adaptative.

**Jalon** : le jeu se termine du début à la fin, sans commande de triche.

### Phase 7 : finition du jeu solo
Tutoriel sans texte imposé, options graphiques, manette, accessibilité (daltonisme, taille du texte, mal de mer, maintien ou bascule), optimisation, exécutable Windows, crédits et licences.

**Jalon** : une personne qui n'a jamais vu le jeu y joue une heure sans aide. Deux heures de jeu sur ma machine sans fuite de mémoire, objectifs de performance tenus. **À ce stade, le jeu est terminé.**

### Phase 8 : coopération (facultative, seulement à ma demande)
Je n'ai pas de serveur et je n'en louerai pas. Un joueur héberge la partie depuis son propre PC, les autres le rejoignent. La partie s'arrête quand l'hôte quitte, et la sauvegarde reste chez lui.

Compare au moment venu, avec coûts et limites :
- connexion directe (ENet, intégré à Godot), en réseau local ou via un réseau privé virtuel gratuit entre amis ;
- réseau de Steam, qui relie les joueurs sans configurer leur box, par exemple avec `expressobits/steam-multiplayer-peer` (MIT). Vérifie si un identifiant d'application Steam payant est nécessaire.

L'interface de transport doit permettre de passer de l'une à l'autre sans toucher aux règles du jeu.

**Jalon** : deux joueurs pendant une heure, l'hôte étant ma machine, avec 150 ms de latence et 2 % de pertes simulées, sans divergence. Puis essai à quatre si la mémoire le permet.

---

## 10. Définition de « terminé »

Une fonctionnalité est terminée quand :
1. elle respecte `SPEC.md` et fonctionne en jeu, pas seulement en test ;
2. ses règles sont dans `Rado.Sim` et testées ;
3. elle a ses visuels, ses animations et ses sons définitifs ;
4. elle survit à une sauvegarde suivie d'un chargement ;
5. elle tient le budget de performance ;
6. ses éléments externes figurent dans `THIRD_PARTY.md`.

Commence maintenant par la phase 0.
