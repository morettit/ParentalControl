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

Mesure du 2026-12-10.

| Métrique | Résultat |
|---|---:|
| Couverture de lignes | 81,0 % |
| Couverture de branches | 68,9 % |
| Lignes couvertes | 2683 sur 3311 |
| Branches couvertes | 780 sur 1131 |
| Méthodes couvertes | 405 sur 467 (86,7 %) |
| Couverture de lignes sans code d'intégration | 87,0 % |
| Couverture de branches sans code d'intégration | 73,3 % |
| Tests | 231 fonctionnels + 11 SAST |

Le code d'intégration exclu, comme dans SonarCloud et Codecov, est `Program.cs`,
`App.xaml.cs` et `WindowsRegistration.cs`.

| Assembly | Couverture de lignes |
|---|---:|
| ParentalControl | 74,7 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 97,8 % |
| ParentalControl.Tracking | 90,2 % |
| ParentalControl.UI.WPF | 76,1 % |

| Composant | Couverture de lignes |
|---|---:|
| SQLiteTrackingStore | 98,6 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,0 % |
| HostsBlocker | 97,1 % |
| DnsMessage | 93,2 % |
| TrackingWorker | 79,1 % |

Le seuil de 80 % est atteint pour les lignes, désormais aussi sur tout le code de production ; pas encore pour les branches.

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
