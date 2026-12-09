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

Misurazione: 2026-12-10.

| Metrica | Risultato |
|---|---:|
| Line coverage | 81,0% |
| Branch coverage | 68,9% |
| Linee coperte | 2683 di 3311 |
| Rami coperti | 780 di 1131 |
| Metodi coperti | 405 di 467 (86,7%) |
| Line coverage senza codice di integrazione | 87,0% |
| Branch coverage senza codice di integrazione | 73,3% |
| Test | 231 funzionali + 11 SAST |

Il codice di integrazione escluso, come in SonarCloud e Codecov, è `Program.cs`,
`App.xaml.cs` e `WindowsRegistration.cs`.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 74,7% |
| ParentalControl.Configuration | 100,0% |
| ParentalControl.Management | 97,8% |
| ParentalControl.Tracking | 90,2% |
| ParentalControl.UI.WPF | 76,1% |

| Componente | Line coverage |
|---|---:|
| SQLiteTrackingStore | 98,6% |
| SQLiteRecoveryService | 95,3% |
| BlocklistComposer | 100,0% |
| CategoryListDownloader | 99,0% |
| HostsBlocker | 97,1% |
| DnsMessage | 93,2% |
| TrackingWorker | 79,1% |

Il gate 80% è raggiunto sulle linee, ora anche sull'intero codice di produzione; non ancora sui rami.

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
