# Test and Coverage Report

**Languages:** English | [Español](README.coverage.es.md) | [Français](README.coverage.fr.md) | [Italiano](README.coverage.md)

## Index

- [Scope](#scope)
- [Minimum acceptable result](#minimum-acceptable-result)
- [Current baseline](#current-baseline)
- [Reports](#reports)
- [Coverage commands](#coverage-commands)

## Scope

Coverage measures production source code only. Files under `src/Tests/`, `src/Tests.Windows/`, `src/Tests.Avalonia/` and `src/Tests.SAST/` are excluded from
SAST and coverage evaluation.

## Minimum acceptable result

The solution is effectively covered only at or above:

- 80% line coverage;
- 80% branch coverage;
- 100% of security-sensitive DNS transaction/question branches;
- no failed critical tests.

The 80% target applies to production source code and is not a test-count target.

## Current baseline

Measurement date: 2026-12-20.

| Metric | Result |
|---|---:|
| Line coverage | 86.0% |
| Branch coverage | 77.5% |
| Covered lines | 5493 of 6386 |
| Covered branches | 1972 of 2544 |
| Covered methods | 1004 of 1098 (91.4%) |
| Line coverage without integration code | 93.5% |
| Branch coverage without integration code | 84.6% |
| Test count | 379 portable (3 for Linux and macOS only) + 84 Windows + 12 SAST |

The excluded integration code, as in SonarCloud and Codecov, is the `Program.cs` of the CLI and of
the launcher, `App.xaml.cs`, `MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and
`WindowsRegistration.cs`; for Linux, `LinuxRegistration.cs`, `LogindUserSessions.cs` and
`UnixUserNames.cs`; for macOS, `MacRegistration.cs` and `MacConsoleSessions.cs`. They connect
the commands to the tools of the system and call libsystemd, the C library and the System
Configuration framework.
For the Avalonia interface of Linux and macOS, `Program.cs`, `App.axaml.cs`,
`MainWindow.axaml.cs`, `Capture.cs` and the `src/UI.Avalonia/Desktop/` folder are excluded like
their WPF counterparts, together with the XAML that Avalonia compiles. SonarCloud also receives the reports of the portable tests run on Linux and
macOS: the code that runs only there counts as covered, as in Codecov, which gets one report
per system. The interface
adapters only connect Windows windows, dialogs and processes: the logic lives in `MainViewModel`
and its helper classes, verified by the tests. With the previous exclusions only (`Program.cs`,
`App.xaml.cs`, `WindowsRegistration.cs`) coverage is 89.8% of lines and 80.5% of branches.
Without its `Program.cs`, the launcher of the Full release is 93.4% covered.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 81.6% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Launcher | 60.0% |
| ParentalControl.Management | 94.4% |
| ParentalControl.Tracking | 92.7% |
| ParentalControl.UI.Core | 96.9% |
| ParentalControl.UI.WPF | 16.0% |

`ParentalControl.UI.WPF` now holds only the WPF glue (windows, dialogs, converters), mostly
excluded from coverage: the view model and the logic of the interface are in
`ParentalControl.UI.Core`.

| Component | Line coverage |
|---|---:|
| MainViewModel | 98.8% |
| SQLiteTrackingStore | 98.8% |
| SQLiteRecoveryService | 95.4% |
| BlocklistComposer | 100.0% |
| CategoryListDownloader | 99.1% |
| HostsBlocker | 98.5% |
| DnsMessage | 93.4% |
| TrackingWorker | 84.2% |

The 80% gate is met for lines across all production code and, excluding integration code, for
branches too; across all code branches are at 77.5%.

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
