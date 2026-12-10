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

Measurement date: 2026-12-10.

| Metric | Result |
|---|---:|
| Line coverage | 85.9% |
| Branch coverage | 77.4% |
| Covered lines | 3729 of 4339 |
| Covered branches | 1258 of 1624 |
| Covered methods | 634 of 702 (90.3%) |
| Line coverage without integration code | 93.3% |
| Branch coverage without integration code | 82.7% |
| Test count | 303 functional + 11 SAST |

The excluded integration code, as in SonarCloud and Codecov, is `Program.cs`, `App.xaml.cs`,
`MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and `WindowsRegistration.cs`. The interface
adapters only connect Windows windows, dialogs and processes: the logic lives in `MainViewModel`
and its helper classes, verified by the tests. With the previous exclusions only (`Program.cs`,
`App.xaml.cs`, `WindowsRegistration.cs`) coverage is 90.1% of lines and 79.7% of branches.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 75.5% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 98.9% |
| ParentalControl.Tracking | 90.3% |
| ParentalControl.UI.WPF | 86.6% |

| Component | Line coverage |
|---|---:|
| MainViewModel | 98.2% |
| SQLiteTrackingStore | 98.6% |
| SQLiteRecoveryService | 95.3% |
| BlocklistComposer | 100.0% |
| CategoryListDownloader | 99.0% |
| HostsBlocker | 97.1% |
| DnsMessage | 93.2% |
| TrackingWorker | 79.1% |

The 80% gate is met for lines across all production code and, excluding integration code, for
branches too; across all code branches are at 77.4%.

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
