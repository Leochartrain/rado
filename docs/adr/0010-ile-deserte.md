# ADR 0010 : une île à la fois, calculée puis dessinée

> Le principe « une île à la fois » est remplacé par l'[ADR 0011](0011-archipel.md).

**Décision.** Une seule île existe à un moment donné (`Island.cs`) : un centre, une orientation et une graine. Relief, arbres, choses à ramasser et campement s'en déduisent. La sauvegarde ne garde que ces trois valeurs et ce qui a été pris. La première est à 250 m dans le sens du vent, soit un peu plus de trois minutes de dérive ; quand elle est à 800 m derrière, la suivante attend 900 m plus loin.

**Le relief n'existe qu'en C#.** Le client échantillonne `Island.HeightAt` dans un maillage. Contrairement au fond marin (ADR 0009), il n'y a pas de seconde formule dans un shader.

**Le radeau attend.** Il s'échoue, reste 30 s, puis glisse le long du rivage et repart seul. Tant que quelqu'un est à terre il ne bouge pas, et il laisse encore 10 s après le retour à bord. Il garde toujours le même sens de contournement : sinon il fait des allers-retours dans la baie. Vérifié sur 48 arrivées (12 îles, 4 trajectoires).

**À terre.** Troisième état du joueur, `Ashore`, dans le repère du monde. On perd pied au-delà de 1,35 m d'eau et on reprend pied à 1,15 m. Le grappin et le marteau servent depuis le radeau, la canne aussi depuis la plage. Le requin ne vient pas dans le lagon et n'attaque pas un radeau échoué.

**Chèvres.** Courir les fait fuir. Rester immobile avec de quoi manger les fait venir : c'est la règle « les animaux sont une information et une relation » de la bible, comme pour les mouettes.

**Horizon.** Au loin, l'île est abaissée selon la distance au carré, comme par la courbure de la Terre : elle se lève au lieu d'apparaître.

**Prix à payer.** Changer une constante d'`Island.cs` déplace ce qui est sur l'île des parties existantes. Épaves ordinaires, rochers, algues géantes et méduses sont exclus dans un rayon de 125 m.
