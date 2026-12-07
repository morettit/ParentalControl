# Dependencies

**Languages:** English | [Español](Dependencies.es.md) | [Français](Dependencies.fr.md) | [Italiano](Dependencies.md)

## Direct packages

| Project | Package | Version |
|---|---|---|
| ParentalControl | Microsoft.Extensions.Hosting | 10.0.0 |
| ParentalControl | Microsoft.Extensions.Hosting.WindowsServices | 10.0.0 |
| Tracking | Microsoft.Data.Sqlite | 10.0.0 |
| Tracking | SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 |
| Tracking | Microsoft.Extensions.Hosting.Abstractions | 10.0.0 |
| UI WPF | Microsoft.Extensions.Configuration | 10.0.0 |
| UI WPF | Microsoft.Extensions.Configuration.Binder | 10.0.0 |
| UI WPF | Microsoft.Extensions.Configuration.Json | 10.0.0 |
| Tests | coverlet.collector, Microsoft.NET.Test.Sdk, xunit | Current |

## Project references

- App -> Configuration, Tracking, Management
- Management -> Configuration, Tracking
- Tracking -> Configuration
- UI.WPF -> Configuration, Management
- Tests -> App, Configuration, Tracking, Management, UI.WPF

## Verification

```powershell
dotnet list ParentalControl.slnx package --include-transitive
dotnet format style ParentalControl.slnx --verify-no-changes --diagnostics IDE0005
```
