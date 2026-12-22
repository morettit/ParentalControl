# Dipendenze

**Lingue:** [English](Dependencies.en.md) | [Español](Dependencies.es.md) | [Français](Dependencies.fr.md) | Italiano

## Pacchetti NuGet diretti

| Progetto | Pacchetto NuGet | Versione | Scopo |
|---|---|---|---|
| ParentalControl | Microsoft.Extensions.Hosting | 10.0.0 | Host applicativo e worker in background |
| ParentalControl | Microsoft.Extensions.Hosting.WindowsServices | 10.0.0 | Integrazione come servizio Windows |
| ParentalControl | Microsoft.Extensions.Hosting.Systemd | 10.0.0 | Integrazione come servizio systemd su Linux |
| Tracking | Microsoft.Data.Sqlite | 10.0.0 | Database SQLite embedded |
| Tracking | SQLitePCLRaw.bundle_e_sqlite3 | 3.0.5 | Provider nativo SQLite |
| Tracking | Microsoft.Extensions.Hosting.Abstractions | 10.0.0 | Astrazioni per i worker |
| UI.Core | Microsoft.Extensions.Configuration | 10.0.0 | Caricamento della configurazione |
| UI.Core | Microsoft.Extensions.Configuration.Binder | 10.0.0 | Binding verso opzioni tipizzate |
| UI.Core | Microsoft.Extensions.Configuration.Json | 10.0.0 | Lettura di `appsettings.json` |
| Tests | coverlet.collector | 10.1.1 | Raccolta Cobertura |
| Tests | Microsoft.NET.Test.Sdk | 18.13.0 | Runtime dei test |
| Tests | xunit | 2.9.3 | Framework di test |
| Tests | xunit.runner.visualstudio | 4.0.2 | Adattatore Visual Studio |
| Tests.Windows | Stessi pacchetti di Tests | Stesse versioni | Test di ciò che esiste solo su Windows |
| Tests.SAST | Microsoft.NET.Test.Sdk | 18.13.0 | Runtime dei test SAST |
| Tests.SAST | xunit | 2.9.3 | Framework dei test SAST |
| Tests.SAST | xunit.runner.visualstudio | 4.0.2 | Adattatore Visual Studio |

Il comando seguente elenca i pacchetti diretti e transitivi di ogni progetto:

```powershell
dotnet list ParentalControl.slnx package --include-transitive
```

## Riferimenti tra progetti

| Progetto | Riferimenti |
|---|---|
| ParentalControl | Configuration, Tracking, Management |
| Management | Configuration, Tracking |
| Tracking | Configuration |
| UI.Core | Configuration, Management |
| UI.WPF | Configuration, Management, UI.Core |
| Tests | App root, Configuration, Tracking, Management, UI.Core |
| Tests.Windows | App root, Configuration, Tracking, Management, UI.Core, UI.WPF, Launcher |
| Tests.SAST | Lettura in sola lettura delle sorgenti di produzione |

## Verifica delle dipendenze

```powershell
dotnet restore ParentalControl.slnx
dotnet list ParentalControl.slnx package --include-transitive
dotnet format style ParentalControl.slnx --verify-no-changes --diagnostics IDE0005
```

La build e i test sono validi solo se restore, compilation e verifica IDE0005 completano senza
errori. I pacchetti non devono essere aggiunti manualmente ai progetti quando sono già transitivi.
