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
| Line coverage | 67.37% |
| Branch coverage | 61.21% |
| Covered lines | 1687 of 2504 |
| Covered branches | 524 of 852 |
| Covered methods | from updated Cobertura |
| Test count | 151 functional + 11 SAST |

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 39.0% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 76.5% |
| ParentalControl.Tracking | 84.2% |
| ParentalControl.UI.WPF | 71.2% |

| Component | Line coverage |
|---|---:|
| SQLiteTrackingStore | 100.0% |
| TrackingRecord | 100.0% |
| CategoryListDownloader | 98.1% |
| HostsBlocker | 81.0% |
| TrackingWorker | 88.2% |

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
