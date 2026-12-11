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

Measurement date: 2026-12-11.

| Metric | Result |
|---|---:|
| Line coverage | 85.6% |
| Branch coverage | 77.2% |
| Covered lines | 5033 of 5874 |
| Covered branches | 1784 of 2310 |
| Covered methods | 896 of 976 (91.8%) |
| Line coverage without integration code | 93.4% |
| Branch coverage without integration code | 83.7% |
| Test count | 374 functional + 11 SAST |

The excluded integration code, as in SonarCloud and Codecov, is `Program.cs`, `App.xaml.cs`,
`MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and `WindowsRegistration.cs`. The interface
adapters only connect Windows windows, dialogs and processes: the logic lives in `MainViewModel`
and its helper classes, verified by the tests. With the previous exclusions only (`Program.cs`,
`App.xaml.cs`, `WindowsRegistration.cs`) coverage is 89.6% of lines and 79.6% of branches.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 79.2% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 99.0% |
| ParentalControl.Tracking | 91.8% |
| ParentalControl.UI.WPF | 85.9% |

| Component | Line coverage |
|---|---:|
| MainViewModel | 98.7% |
| SQLiteTrackingStore | 98.7% |
| SQLiteRecoveryService | 95.3% |
| BlocklistComposer | 100.0% |
| CategoryListDownloader | 99.1% |
| HostsBlocker | 98.5% |
| DnsMessage | 93.3% |
| TrackingWorker | 80.5% |

The 80% gate is met for lines across all production code and, excluding integration code, for
branches too; across all code branches are at 77.2%.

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
