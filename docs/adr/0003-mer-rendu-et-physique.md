# 0003 : une même mer pour le rendu et la physique

- **État** : accepté, 2026-12-22
- **Contexte** : relire côté processeur une FFT calculée sur la carte graphique coûte cher et arrive avec une image de retard.
- **Décision** : les **grandes vagues** sont une somme de 4 à 8 vagues de Gerstner, définie une seule fois dans `data/sea/*.json` et évaluée **à l'identique** en C# (`Rado.Sim.Sea.Waves`) et en shader. Elles portent la flottabilité. La **FFT** sert seulement au détail visuel (normales et écume, cascade 256, technique inspirée de GodotOceanWaves, MIT) et n'a aucun effet physique. Hauteur au point (x, z) : résolution par 2 à 3 itérations de point fixe (inversion du déplacement horizontal de Gerstner).
- **Mesure** : FFT 1024 × 3 cascades + clipmap = 3,05 ms GPU sur la GTX 980 en 1080p (budget 3,5 ms). La FFT 256 réduira ce coût.
- **PMV** : Gerstner seul (pas de FFT), avec un shader simple.
