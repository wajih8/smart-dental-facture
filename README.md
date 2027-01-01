# Smart Dental Facture

Programme Windows (.NET 8, WPF, SQLite) pour un laboratoire de prothèse dentaire : carnets de fiches, travaux du mois et factures PDF.

## Ce qu'il fait

- Docteurs → année → mois, chaque docteur avec ses propres prix.
- Carnets de 50 fiches (1501 – 1550…). Un carnet appartient à un seul docteur ; les carnets repartent à zéro chaque année.
- Dents choisies sur un schéma des 32 dents, teinte choisie dans le teintier Vita (A1 – D4) ou écrite.
- PPA (résine, Flexite, Stilitte) : quantité 1, seul le nombre de dents est écrit, et le prix est calculé par arcade avec les tarifs du docteur
  (résine : 1re dent + dents suppl. ; Flexite : par tranche ; Stilitte : base + dents). On peut aussi écrire « PPA < 6 dents ».
- Fiche déchirée : « Annulé ». Fiche utilisée mais pas reçue : « En attente », puis facturée dans le mois où elle arrive.
- Deux factures : complète (toutes les fiches) et deuxième facture (lignes choisies avec « + »), en PDF, en Excel ou à l'imprimante. Le client de la deuxième peut être « Docteur passager » ou un autre nom.
- Tableau de bord : revenu par mois, par docteur et par travail, nombre de pièces par travail chaque mois (Zircone, CCM…), avances, tarifs comparés et prix facturés hors tarif.
- Stock des matières premières : fournisseurs, factures d'achat (HT, TVA, TTC), consommation du jour, seuil minimum par matière, liste à commander,
  bons de commande par fournisseur ou globaux (jamais de prix dessus). Chaque quantité garde son fournisseur, sa facture et son prix.
- Import d'un classeur Excel du laboratoire (Réglages) : ajoute ce qui manque, sans rien remplacer ni compter deux fois.

## Télécharger

Le `.exe` prêt à utiliser est dans [Releases](https://github.com/wajih8/smart-dental-facture/releases/latest). Il démarre sans données.

## Construire

```powershell
dotnet test tests
dotnet publish src/App -c Release -o dist
```

Le résultat est `dist/Smart Dental Facture.exe`, un seul fichier, rien à installer.

## Données

Les données sont dans `Documents\Smart Dental Facture\facture.db`, avec une copie par jour dans `Sauvegardes`.
La variable `SDF_DATA` permet d'utiliser un autre dossier (tests).

Le dossier `seed/` (docteurs, prix et fiches importés d'Excel par `tools/import_excel.py`) n'est jamais envoyé sur GitHub.
S'il existe au moment de construire, il est intégré dans le `.exe` : ne partagez pas ce fichier.

PDF : [QuestPDF](https://www.questpdf.com), licence Community.
