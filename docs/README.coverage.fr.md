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
`src/Tests/`, `src/Tests.Windows/` et `src/Tests.SAST/` sont exclus du SAST et de l'évaluation de couverture.

## Résultat minimum acceptable

La solution est considérée correctement testée uniquement avec au moins :

- 80 % de couverture de lignes ;
- 80 % de couverture de branches ;
- 100 % des branches DNS sensibles à la transaction/demande ;
- aucun test critique en échec.

La cible de 80 % concerne le code de production, pas le nombre de tests.

## Base actuelle

Mesure du 2026-12-20.

| Métrique | Résultat |
|---|---:|
| Couverture de lignes | 85,3 % |
| Couverture de branches | 77,3 % |
| Lignes couvertes | 5383 sur 6306 |
| Branches couvertes | 1937 sur 2504 |
| Méthodes couvertes | 973 sur 1061 (91,7 %) |
| Couverture de lignes sans code d'intégration | 93,7 % |
| Couverture de branches sans code d'intégration | 84,5 % |
| Tests | 363 portables (3 pour Linux et macOS seulement) + 75 Windows + 12 SAST |

Le code d'intégration exclu, comme dans SonarCloud et Codecov, est `Program.cs` de la CLI et du
launcher, `App.xaml.cs`, `MainWindow.xaml.cs`, le dossier `src/UI.WPF/Desktop/` et
`WindowsRegistration.cs`. Les
adaptateurs de l'interface ne font que relier fenêtres, dialogues et processus Windows : la logique
se trouve dans `MainViewModel` et ses classes d'aide, vérifiées par les tests. Avec les seules
exclusions précédentes (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`), la couverture est
de 90,0 % des lignes et 80,6 % des branches. Sans son `Program.cs`, le launcher de la release
Full est couvert à 93,4 %.

| Assembly | Couverture de lignes |
|---|---:|
| ParentalControl | 79,0 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Launcher | 60,0 % |
| ParentalControl.Management | 95,2 % |
| ParentalControl.Tracking | 92,8 % |
| ParentalControl.UI.Core | 96,5 % |
| ParentalControl.UI.WPF | 16,3 % |

`ParentalControl.UI.WPF` ne contient plus que le lien avec WPF (fenêtres, dialogues,
convertisseurs), en grande partie exclu de la couverture : le view model et la logique de
l'interface se trouvent dans `ParentalControl.UI.Core`.

| Composant | Couverture de lignes |
|---|---:|
| MainViewModel | 98,7 % |
| SQLiteTrackingStore | 98,7 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,1 % |
| HostsBlocker | 98,4 % |
| DnsMessage | 93,3 % |
| TrackingWorker | 84,6 % |

Le seuil de 80 % est atteint pour les lignes sur tout le code de production et, en excluant le
code d'intégration, aussi pour les branches ; sur tout le code, les branches sont à 77,3 %.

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
