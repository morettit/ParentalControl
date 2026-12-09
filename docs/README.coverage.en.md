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
| Line coverage | 81.0% |
| Branch coverage | 68.9% |
| Covered lines | 2683 of 3311 |
| Covered branches | 780 of 1131 |
| Covered methods | 405 of 467 (86.7%) |
| Line coverage without integration code | 87.0% |
| Branch coverage without integration code | 73.3% |
| Test count | 231 functional + 11 SAST |

The excluded integration code, as in SonarCloud and Codecov, is `Program.cs`, `App.xaml.cs`
and `WindowsRegistration.cs`.

| Assembly | Line coverage |
|---|---:|
| ParentalControl | 74.7% |
| ParentalControl.Configuration | 100.0% |
| ParentalControl.Management | 97.8% |
| ParentalControl.Tracking | 90.2% |
| ParentalControl.UI.WPF | 76.1% |

| Component | Line coverage |
|---|---:|
| SQLiteTrackingStore | 98.6% |
| SQLiteRecoveryService | 95.3% |
| BlocklistComposer | 100.0% |
| CategoryListDownloader | 99.0% |
| HostsBlocker | 97.1% |
| DnsMessage | 93.2% |
| TrackingWorker | 79.1% |

The 80% gate is met for lines, now across all production code too; not yet for branches.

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
