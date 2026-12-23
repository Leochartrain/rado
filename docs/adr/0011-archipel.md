# ADR 0011 : une mer ouverte, des îles à leur place

Remplace le « une île à la fois » de l'ADR 0010. Le reste de l'ADR 0010 tient toujours.

**Pourquoi.** Léo trouvait que le jeu suivait une suite imposée : l'île suivante n'existait qu'une fois la précédente dépassée, toujours dans le sens de la dérive. Le changement d'île contenait aussi un défaut qui recréait une île à chaque pas (5 images/s).

**Décision.** La mer est découpée en carrés de 440 m (`Archipelago.cs`). La graine de la partie décide, pour chaque carré, s'il contient une île (78 %), où, et de quel modèle. Rien n'est enregistré : on retrouve une île en revenant au même endroit. L'île du naufragé garde sa place à 250 m du départ, sans autre île à moins de 380 m.

**Trois modèles** (`IslandKind`) : la jungle ; l'atoll, anneau de sable blanc ouvert par une passe, sans eau douce ni minerai ; le volcan, sable noir, beaucoup de minerai, un lac d'eau douce dans le cratère et un panache visible de loin.

**`World.Island`** reste l'île la plus proche : tout ce qui se passe à terre la concerne. Les débris, rochers, épaves et animaux marins interrogent `World.Sea`.

**Repousse.** Une île entière se remplit dès que le radeau est à plus de 200 m de son centre, un minerai du fond à plus de 80 m, la cache d'une épave à plus de 300 m. Un coffre ou un trésor ouvert le reste.

**Voile.** Elle avance dans toutes les directions : pleine vitesse vent arrière, 80 % de travers, 45 % contre le vent. Ce n'est pas réaliste, c'est voulu : toute île visible doit pouvoir être atteinte. Un test y va à la voile contre le vent sur quatre graines.

**Affichage.** À plus de 225 m, une île tient en un seul maillage. Plus près, la version détaillée est calculée sur d'autres fils et posée par tranches de 2 ms par image. Modèles, shaders et animaux sont dessinés une fois, minuscules, au démarrage : sans cela, la première île approchée provoquait des à-coups de 150 ms.

**Prix à payer.** Changer `Cell`, `Chance` ou l'ordre des tirages de `Archipelago.InCell` déplace les îles des parties existantes.
