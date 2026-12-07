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

Misurazione: 2026-12-06.

| Metrica | Risultato |
|---|---:|
| Line coverage | 35,0% |
| Branch coverage | 35,3% |
| Linee coperte | 524 di 1410 |
| Rami coperti | da Cobertura aggiornato |
| Metodi coperti | da report aggiornato |
| Test | 93 funzionali + 11 SAST |

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 20,7% |
| ParentalControl.Configuration | 100,0% |
| ParentalControl.Management | 12,5% |
| ParentalControl.Tracking | 56,9% |
| ParentalControl.UI.WPF | 3,9% |

| Componente | Line coverage |
|---|---:|
| SQLiteTrackingStore | 99,3% |
| TrackingRecord | 100,0% |
| CategoryListDownloader | 50,5% |
| HostsBlocker | 34,0% |
| TrackingWorker | 10,9% |

La baseline è ancora sotto il gate 80%.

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
