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

Mesure du 2026-12-06.

| Métrique | Résultat |
|---|---:|
| Couverture de lignes | 35,0 % |
| Couverture de branches | 35,3 % |
| Lignes couvertes | 524 sur 1410 |
| Branches couvertes | rapport Cobertura à jour |
| Méthodes couvertes | rapport Cobertura à jour |
| Tests | 93 fonctionnels + 11 SAST |

| Assembly | Couverture de lignes |
|---|---:|
| ParentalControl | 24,0 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Tracking | 47,4 % |

| Composant | Couverture de lignes |
|---|---:|
| SQLiteTrackingStore | 99,3 % |
| TrackingRecord | 100,0 % |
| CategoryListDownloader | 50,5 % |
| HostsBlocker | 34,0 % |
| TrackingWorker | 10,9 % |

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
