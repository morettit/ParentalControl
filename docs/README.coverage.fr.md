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
| Couverture de lignes | 85,9 % |
| Couverture de branches | 77,4 % |
| Lignes couvertes | 3729 sur 4339 |
| Branches couvertes | 1258 sur 1624 |
| Méthodes couvertes | 634 sur 702 (90,3 %) |
| Couverture de lignes sans code d'intégration | 93,3 % |
| Couverture de branches sans code d'intégration | 82,7 % |
| Tests | 303 fonctionnels + 11 SAST |

Le code d'intégration exclu, comme dans SonarCloud et Codecov, est `Program.cs`, `App.xaml.cs`,
`MainWindow.xaml.cs`, le dossier `src/UI.WPF/Desktop/` et `WindowsRegistration.cs`. Les
adaptateurs de l'interface ne font que relier fenêtres, dialogues et processus Windows : la logique
se trouve dans `MainViewModel` et ses classes d'aide, vérifiées par les tests. Avec les seules
exclusions précédentes (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`), la couverture est
de 90,1 % des lignes et 79,7 % des branches.

| Assembly | Couverture de lignes |
|---|---:|
| ParentalControl | 75,5 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 98,9 % |
| ParentalControl.Tracking | 90,3 % |
| ParentalControl.UI.WPF | 86,6 % |

| Composant | Couverture de lignes |
|---|---:|
| MainViewModel | 98,2 % |
| SQLiteTrackingStore | 98,6 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,0 % |
| HostsBlocker | 97,1 % |
| DnsMessage | 93,2 % |
| TrackingWorker | 79,1 % |

Le seuil de 80 % est atteint pour les lignes sur tout le code de production et, en excluant le
code d'intégration, aussi pour les branches ; sur tout le code, les branches sont à 77,4 %.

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
