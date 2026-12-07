# Dependencies

**Lingue:** [English](Dependencies.en.md) | [Español](Dependencies.es.md) | [Français](Dependencies.fr.md) | Italiano

## NuGet packages

| Project | Direct package | Version | Purpose |
|---|---|---|---|
| ParentalControl | Microsoft.Extensions.Hosting | 10.0.0 | Host and background workers |
| ParentalControl | Microsoft.Extensions.Hosting.WindowsServices | 10.0.0 | Windows service integration |
| Tracking | Microsoft.Data.Sqlite | 10.0.0 | Embedded SQLite |
| Tracking | SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 | Native SQLite provider |
| Tracking | Microsoft.Extensions.Hosting.Abstractions | 10.0.0 | Worker base abstractions |
| UI WPF | Microsoft.Extensions.Configuration | 10.0.0 | Configuration loading |
| UI WPF | Microsoft.Extensions.Configuration.Binder | 10.0.0 | Typed options |
| UI WPF | Microsoft.Extensions.Configuration.Json | 10.0.0 | appsettings JSON |
| Tests | coverlet.collector | 6.0.4 | Cobertura coverage |
| Tests | Microsoft.NET.Test.Sdk | 17.14.1 | Test runtime |
| Tests | xunit | 2.9.3 | Test framework |
| Tests | xunit.runner.visualstudio | 3.1.4 | Visual Studio/test runner |
| Tests.SAST | Microsoft.NET.Test.Sdk | 17.14.1 | Test runtime |
| Tests.SAST | xunit | 2.9.3 | Test framework |
| Tests.SAST | xunit.runner.visualstudio | 3.1.4 | Test runner |

The `dotnet list ParentalControl.slnx package --include-transitive` command reports all direct
and transitive packages for verification.

## Project references

| Project | References |
|---|---|
| ParentalControl | Configuration, Tracking, Management |
| Management | Configuration, Tracking |
| Tracking | Configuration |
| UI.WPF | Configuration, Management |
| Tests | Root app, Configuration, Tracking, Management, UI.WPF |
| Tests.SAST | Production source as read-only filesystem input |

## Validation

The solution build and test pass after package restore.
Unused directives are verified with:

```powershell
dotnet format style ParentalControl.slnx --verify-no-changes --diagnostics IDE0005
```
