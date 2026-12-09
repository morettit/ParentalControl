# Report Test e Coverage

**Lingue:** [English](README.coverage.en.md) | [Español](README.coverage.es.md) | [Français](README.coverage.fr.md) | Italiano

## Indice

- [Ambito](#ambito)
- [Risultato minimo accettabile](#risultato-minimo-accettabile)
- [Baseline attuale](#baseline-attuale)
- [Report](#report)
- [Comandi coverage](#comandi-coverage)

## Ambito

La copertura misura esclusivamente il codice sorgente di produzione. I file sotto
`src/Tests/` sono esclusi dalla valutazione SAST e dalla valutazione della copertura.

## Risultato minimo accettabile

La soluzione può essere considerata efficacemente testata solo con almeno:

- 80% line coverage;
- 80% branch coverage;
- 100% dei rami DNS sensibili a transazione e domanda;
- nessun test critico fallito.

Il target 80% si applica al codice di produzione, non al numero dei test.

## Baseline attuale

Misurazione: 2026-12-09.

| Metrica | Risultato |
|---|---:|
| Line coverage | 79,3% |
| Branch coverage | 68,5% |
| Linee coperte | 2453 di 3091 |
| Rami coperti | 736 di 1073 |
| Metodi coperti | 379 di 439 (86,3%) |
| Line coverage senza codice di integrazione | 86,3% |
| Branch coverage senza codice di integrazione | 73,6% |
| Test | 219 funzionali + 11 SAST |

Il codice di integrazione escluso, come in SonarCloud e Codecov, è `Program.cs`,
`App.xaml.cs` e `WindowsRegistration.cs`.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 67,8% |
| ParentalControl.Configuration | 100,0% |
| ParentalControl.Management | 97,6% |
| ParentalControl.Tracking | 89,9% |
| ParentalControl.UI.WPF | 76,0% |

| Componente | Line coverage |
|---|---:|
| SQLiteTrackingStore | 98,6% |
| SQLiteRecoveryService | 95,3% |
| BlocklistComposer | 100,0% |
| CategoryListDownloader | 99,0% |
| HostsBlocker | 97,0% |
| DnsMessage | 93,2% |
| TrackingWorker | 75,9% |

Il gate 80% è raggiunto sulle linee del codice testabile, non ancora sui rami.

## Report

- [Report HTML](coverage/index.html)
- [XML Cobertura](coverage/Cobertura.xml)
- [Riepilogo testo](coverage/Summary.txt)

## Comandi coverage

```powershell
dotnet test ParentalControl.slnx -c Release `
  --collect:"XPlat Code Coverage" `
  --results-directory TestResults

reportgenerator `
  -reports:"TestResults/**/coverage.cobertura.xml" `
  -targetdir:"docs/coverage" `
  -reporttypes:"Cobertura;Html;TextSummary"
```

Revisione sicurezza: [SECURITY-REVIEW.md](SECURITY-REVIEW.md)
