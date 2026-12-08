# Rapport des tests et couverture

**Langues :** [English](README.coverage.en.md) | [Español](README.coverage.es.md) | Français | [Italiano](README.coverage.md)

## Sommaire

- [Périmètre](#périmètre)
- [Résultat minimum acceptable](#résultat-minimum-acceptable)
- [Base actuelle](#base-actuelle)
- [Rapports](#rapports)
- [Commandes de couverture](#commandes-de-couverture)

## Périmètre

La couverture mesure uniquement le code source de production. Les fichiers sous
`src/Tests/` sont exclus du SAST et de l'évaluation de couverture.

## Résultat minimum acceptable

La solution est considérée correctement testée uniquement avec au moins :

- 80 % de couverture de lignes ;
- 80 % de couverture de branches ;
- 100 % des branches DNS sensibles à la transaction/demande ;
- aucun test critique en échec.

La cible de 80 % concerne le code de production, pas le nombre de tests.

## Base actuelle

Mesure du 2026-12-08.

| Métrique | Résultat |
|---|---:|
| Couverture de lignes | 64,28 % |
| Couverture de branches | 52,83 % |
| Lignes couvertes | 1575 sur 2450 |
| Branches couvertes | 448 sur 848 |
| Méthodes couvertes | rapport Cobertura à jour |
| Tests | 127 fonctionnels + 11 SAST |

| Assembly | Couverture de lignes |
|---|---:|
| ParentalControl | 32,9 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 72,9 % |
| ParentalControl.Tracking | 83,6 % |
| ParentalControl.UI.WPF | 66,2 % |

| Composant | Couverture de lignes |
|---|---:|
| SQLiteTrackingStore | 100,0 % |
| TrackingRecord | 100,0 % |
| CategoryListDownloader | 98,1 % |
| HostsBlocker | 81,0 % |
| TrackingWorker | 88,2 % |

La base reste sous le seuil de 80 %.

## Rapports

- [Rapport HTML](coverage/index.html)
- [XML Cobertura](coverage/Cobertura.xml)
- [Résumé texte](coverage/Summary.txt)

## Commandes de couverture

```powershell
dotnet test ParentalControl.slnx -c Release `
  --collect:"XPlat Code Coverage" `
  --results-directory TestResults

reportgenerator `
  -reports:"TestResults/**/coverage.cobertura.xml" `
  -targetdir:"docs/coverage" `
  -reporttypes:"Cobertura;Html;TextSummary"
```

Revue sécurité : [SECURITY-REVIEW.fr.md](SECURITY-REVIEW.fr.md)
