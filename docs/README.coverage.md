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
`src/Tests/`, `src/Tests.Windows/` e `src/Tests.SAST/` sono esclusi dalla valutazione SAST e dalla valutazione della copertura.

## Risultato minimo accettabile

La soluzione può essere considerata efficacemente testata solo con almeno:

- 80% line coverage;
- 80% branch coverage;
- 100% dei rami DNS sensibili a transazione e domanda;
- nessun test critico fallito.

Il target 80% si applica al codice di produzione, non al numero dei test.

## Baseline attuale

Misurazione: 2026-12-20.

| Metrica | Risultato |
|---|---:|
| Line coverage | 85,3% |
| Branch coverage | 77,3% |
| Linee coperte | 5383 di 6306 |
| Rami coperti | 1937 di 2504 |
| Metodi coperti | 973 di 1061 (91,7%) |
| Line coverage senza codice di integrazione | 93,7% |
| Branch coverage senza codice di integrazione | 84,5% |
| Test | 363 portabili (3 solo per Linux e macOS) + 75 Windows + 12 SAST |

Il codice di integrazione escluso, come in SonarCloud e Codecov, è `Program.cs`
della CLI e del launcher, `App.xaml.cs`, `MainWindow.xaml.cs`, la cartella `src/UI.WPF/Desktop/` e
`WindowsRegistration.cs`.
Gli adattatori dell'interfaccia collegano solo finestre, dialoghi e processi di Windows: la logica
è in `MainViewModel` e nelle classi di supporto, verificate dai test. Con le sole esclusioni
precedenti (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`) la copertura è 90,0% delle
linee e 80,6% dei rami. Senza il suo `Program.cs`, il launcher della release Full è coperto al
93,4%.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 79,0% |
| ParentalControl.Configuration | 100,0% |
| ParentalControl.Launcher | 60,0% |
| ParentalControl.Management | 95,2% |
| ParentalControl.Tracking | 92,8% |
| ParentalControl.UI.Core | 96,5% |
| ParentalControl.UI.WPF | 16,3% |

`ParentalControl.UI.WPF` contiene ormai solo il collegamento con WPF (finestre, dialoghi,
convertitori), in gran parte escluso dalla copertura: view model e logica dell'interfaccia sono in
`ParentalControl.UI.Core`.

| Componente | Line coverage |
|---|---:|
| MainViewModel | 98,7% |
| SQLiteTrackingStore | 98,7% |
| SQLiteRecoveryService | 95,3% |
| BlocklistComposer | 100,0% |
| CategoryListDownloader | 99,1% |
| HostsBlocker | 98,4% |
| DnsMessage | 93,3% |
| TrackingWorker | 84,6% |

Il gate 80% è raggiunto sulle linee su tutto il codice di produzione e, escludendo il codice di
integrazione, anche sui rami; sull'intero codice i rami sono al 77,3%.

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
