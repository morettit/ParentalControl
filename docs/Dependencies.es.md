# Dependencias

**Idiomas:** [English](Dependencies.en.md) | Español | [Français](Dependencies.fr.md) | [Italiano](Dependencies.md)

## Paquetes directos

| Proyecto | Paquete | Versión |
|---|---|---|
| ParentalControl | Microsoft.Extensions.Hosting | 10.0.0 |
| ParentalControl | Microsoft.Extensions.Hosting.WindowsServices | 10.0.0 |
| Tracking | Microsoft.Data.Sqlite | 10.0.0 |
| Tracking | SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 |
| UI WPF | Microsoft.Extensions.Configuration | 10.0.0 |
| UI WPF | Microsoft.Extensions.Configuration.Binder | 10.0.0 |
| UI WPF | Microsoft.Extensions.Configuration.Json | 10.0.0 |
| Tests | coverlet.collector 10.1.1, Microsoft.NET.Test.Sdk 18.13.0, xunit 2.9.3, xunit.runner.visualstudio 4.0.2 | Actual |

## Referencias de proyecto

- App -> Configuration, Tracking, Management
- Management -> Configuration, Tracking
- Tracking -> Configuration
- UI.WPF -> Configuration, Management
- Tests -> App, Configuration, Tracking, Management, UI.WPF, Launcher

## Verificación

```powershell
dotnet list ParentalControl.slnx package --include-transitive
dotnet format style ParentalControl.slnx --verify-no-changes --diagnostics IDE0005
```
