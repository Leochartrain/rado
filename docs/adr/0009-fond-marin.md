# ADR 0009 : un fond marin calculé, pas stocké

**Décision.** Relief, rochers, algues, épaves, coffres et méduses se calculent à partir des coordonnées du lieu. La sauvegarde ne garde que ce qui a été pris (`Reef.Taken` ; les coffres y ont un numéro négatif).

**Pourquoi.** La mer n'a pas de bord, et une partie doit tenir dans quelques Ko. Le même endroit est toujours pareil quand on y revient.

**Relief.** Plaine vers -15 m, récifs vers -9 m, canyons vers -45 m. Le relief est le même dans toutes les parties : le départ est au-dessus d'un récif, à côté d'un canyon. La graine change les ressources et les épaves.

**Ce que le terrain raconte.**
- Les algues géantes donnent des algues et cachent le nageur du requin.
- Les pentes donnent de la pierre, les canyons du minerai.
- Un mât qui dépasse de l'eau signale une épave ; la tortue y mène.
- Seules les épaves donnent des engrenages de laiton.

**Prix à payer.** La formule du relief existe deux fois (`Seabed.cs`, `floor.gdshaderinc`). Changer une constante déplace épaves et ressources des parties existantes.
