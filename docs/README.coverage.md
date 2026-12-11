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

Misurazione: 2026-12-11.

| Metrica | Risultato |
|---|---:|
| Line coverage | 85,6% |
| Branch coverage | 77,2% |
| Linee coperte | 5033 di 5874 |
| Rami coperti | 1784 di 2310 |
| Metodi coperti | 896 di 976 (91,8%) |
| Line coverage senza codice di integrazione | 93,4% |
| Branch coverage senza codice di integrazione | 83,7% |
| Test | 374 funzionali + 11 SAST |

Il codice di integrazione escluso, come in SonarCloud e Codecov, è `Program.cs`,
`App.xaml.cs`, `MainWindow.xaml.cs`, la cartella `src/UI.WPF/Desktop/` e `WindowsRegistration.cs`.
Gli adattatori dell'interfaccia collegano solo finestre, dialoghi e processi di Windows: la logica
è in `MainViewModel` e nelle classi di supporto, verificate dai test. Con le sole esclusioni
precedenti (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`) la copertura è 89,6% delle
linee e 79,6% dei rami.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 79,2% |
| ParentalControl.Configuration | 100,0% |
| ParentalControl.Management | 99,0% |
| ParentalControl.Tracking | 91,8% |
| ParentalControl.UI.WPF | 85,9% |

| Componente | Line coverage |
|---|---:|
| MainViewModel | 98,7% |
| SQLiteTrackingStore | 98,7% |
| SQLiteRecoveryService | 95,3% |
| BlocklistComposer | 100,0% |
| CategoryListDownloader | 99,1% |
| HostsBlocker | 98,5% |
| DnsMessage | 93,3% |
| TrackingWorker | 80,5% |

Il gate 80% è raggiunto sulle linee su tutto il codice di produzione e, escludendo il codice di
integrazione, anche sui rami; sull'intero codice i rami sono al 77,2%.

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
