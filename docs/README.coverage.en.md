# Test and Coverage Report

**Languages:** English | [Español](README.coverage.es.md) | [Français](README.coverage.fr.md) | [Italiano](README.coverage.md)

## Index

- [Scope](#scope)
- [Minimum acceptable result](#minimum-acceptable-result)
- [Current baseline](#current-baseline)
- [Reports](#reports)
- [Coverage commands](#coverage-commands)

## Scope

Coverage measures production source code only. Files under `src/Tests/` are excluded from
SAST and coverage evaluation.

## Minimum acceptable result

The solution is effectively covered only at or above:

- 80% line coverage;
- 80% branch coverage;
- 100% of security-sensitive DNS transaction/question branches;
- no failed critical tests.

The 80% target applies to production source code and is not a test-count target.

## Current baseline

Measurement date: 2026-12-08.

| Metric | Result |
|---|---:|
| Line coverage | 49.71% |
| Branch coverage | 45.16% |
| Covered lines | 1213 of 2440 |
| Covered branches | 383 of 848 |
| Covered methods | from updated Cobertura |
| Test count | 123 functional + 11 SAST |

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 25.9% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 70.8% |
| ParentalControl.Tracking | 64.0% |
| ParentalControl.UI.WPF | 50.3% |

| Component | Line coverage |
|---|---:|
| SQLiteTrackingStore | 100.0% |
| TrackingRecord | 100.0% |
| CategoryListDownloader | 82.7% |
| HostsBlocker | 81.0% |
| TrackingWorker | 52.8% |

The baseline is below the 80% acceptance gate.

## Reports

- [HTML coverage report](coverage/index.html)
- [Cobertura XML](coverage/Cobertura.xml)
- [Text summary](coverage/Summary.txt)

## Coverage commands

```powershell
dotnet test ParentalControl.slnx -c Release `
  --collect:"XPlat Code Coverage" `
  --results-directory TestResults

reportgenerator `
  -reports:"TestResults/**/coverage.cobertura.xml" `
  -targetdir:"docs/coverage" `
  -reporttypes:"Cobertura;Html;TextSummary"
```

Security review: [SECURITY-REVIEW.en.md](SECURITY-REVIEW.en.md)
