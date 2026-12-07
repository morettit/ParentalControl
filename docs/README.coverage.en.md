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

Measurement date: 2026-12-06.

| Metric | Result |
|---|---:|
| Line coverage | 36.1% |
| Branch coverage | 42.5% |
| Covered lines | 524 of 1410 |
| Covered branches | from updated Cobertura |
| Covered methods | from updated Cobertura |
| Test count | 58 functional + 11 SAST |

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 20.7% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 12.5% |
| ParentalControl.Tracking | 56.9% |
| ParentalControl.UI.WPF | 3.9% |

| Component | Line coverage |
|---|---:|
| SQLiteTrackingStore | 99.3% |
| TrackingRecord | 100.0% |
| CategoryListDownloader | 50.5% |
| HostsBlocker | 34.0% |
| TrackingWorker | 10.9% |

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
