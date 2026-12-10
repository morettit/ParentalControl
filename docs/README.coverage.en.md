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
| Line coverage | 86.8% |
| Branch coverage | 77.6% |
| Covered lines | 4245 of 4888 |
| Covered branches | 1421 of 1830 |
| Covered methods | 755 of 821 (91.9%) |
| Line coverage without integration code | 94.2% |
| Branch coverage without integration code | 83.5% |
| Test count | 329 functional + 11 SAST |

The excluded integration code, as in SonarCloud and Codecov, is `Program.cs`, `App.xaml.cs`,
`MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and `WindowsRegistration.cs`. The interface
adapters only connect Windows windows, dialogs and processes: the logic lives in `MainViewModel`
and its helper classes, verified by the tests. With the previous exclusions only (`Program.cs`,
`App.xaml.cs`, `WindowsRegistration.cs`) coverage is 90.5% of lines and 79.6% of branches.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 78.1% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 98.9% |
| ParentalControl.Tracking | 91.7% |
| ParentalControl.UI.WPF | 86.8% |

| Component | Line coverage |
|---|---:|
| MainViewModel | 98.7% |
| SQLiteTrackingStore | 98.7% |
| SQLiteRecoveryService | 95.3% |
| BlocklistComposer | 100.0% |
| CategoryListDownloader | 99.1% |
| HostsBlocker | 98.5% |
| DnsMessage | 93.2% |
| TrackingWorker | 80.4% |

The 80% gate is met for lines across all production code and, excluding integration code, for
branches too; across all code branches are at 77.6%.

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
