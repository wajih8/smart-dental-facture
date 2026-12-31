# Smart Dental Facture

Programme Windows (.NET 8, WPF, SQLite) pour un laboratoire de prothèse dentaire : carnets de fiches, travaux du mois et factures PDF.

## Ce qu'il fait

- Docteurs → année → mois, chaque docteur avec ses propres prix.
- Carnets de 50 fiches (1501 – 1550…). Un carnet appartient à un seul docteur ; les carnets repartent à zéro chaque année.
- Fiche déchirée : « Annulé ». Fiche utilisée mais pas reçue : « En attente », puis facturée dans le mois où elle arrive.
- Deux factures : complète (toutes les fiches) et deuxième facture (lignes choisies avec « + »), en PDF ou à l'imprimante.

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
