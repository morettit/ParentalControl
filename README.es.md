# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logotipo de ParentalControl" width="96" align="left" hspace="16"/></p>

**Idiomas:** [English](README.en.md) | Español | [Français](README.fr.md) | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4)](https://www.microsoft.com/windows)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Errores](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilidades](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

## Índice

- [Descripción general](#descripción-general)
- [Configuración](#configuración)
- [CLI](#cli)
- [Interfaz WPF](#interfaz-wpf)
- [Fuentes adicionales](#fuentes-adicionales)
- [Esquema SQLite del seguimiento](#esquema-sqlite-del-seguimiento)
- [Despliegue del proxy DNS local](#despliegue-del-proxy-dns-local)
- [Diagramas UML](#diagramas-uml)
- [Flujo BPMN](#flujo-bpmn)
- [Compilación](#compilación)
- [Instalación](#instalación)
- [Visual Studio y pruebas unitarias](#visual-studio-y-pruebas-unitarias)

## Descripción general

ParentalControl es una aplicación Windows C#/.NET 10 que:

- descarga y combina blocklists por categoría;
- bloquea dominios mediante el archivo Windows `hosts`;
- se ejecuta como servicio Windows o tarea programada al inicio;
- ofrece un proxy DNS TCP/UDP local para registrar dominios bloqueados;
- almacena eventos recientes y contadores agregados en SQLite integrado.

El bloqueo mediante `hosts` no bloquea direcciones IP compartidas y no constituye un filtro
profesional completo. Las VPN y los DNS cifrados pueden eludir las protecciones.

## Configuración

Modificar `appsettings.json`:

```json
{
  "ParentalControl": {
    "BlockedDomains": [],
    "CategoryLists": {
      "adult": {
        "Enabled": false,
        "Urls": [
          "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn/hosts"
        ]
      }
    },
    "RefreshIntervalMinutes": 60,
    "UpdateHostsFile": true,
    "UpdateFirewallRules": false,
    "Tracking": {
      "Enabled": true,
      "DatabasePath": "C:\\ProgramData\\ParentalControl\\data\\tracking.db",
      "FlushIntervalSeconds": 30,
      "RetentionMaintenanceIntervalHours": 24,
      "DnsPort": 53,
      "UpstreamDns": "1.1.1.1"
    }
  }
}
```

Cada categoría contiene únicamente:

- `Enabled`: habilita o deshabilita la categoría;
- `Urls`: lista de fuentes que contienen los dominios.

Las listas descargadas se almacenan en caché en:

```text
C:\ProgramData\ParentalControl\lists
```

## Fuentes adicionales

- **StevenBlack/hosts**: colección consolidada utilizada para las categorías adult, gambling,
  social y fakenews.
- **OISD NSFW**: lista NSFW pública con soporte de comodines.
- **ShadowWhisperer BlockLists**: lista temática para juego de apuestas.
- **HaGeZi DNS Blocklists**: listas mantenidas para amenazas, gambling, redes sociales,
  fraudes y tracking de Microsoft.
- **hMirror/URLhaus**: espejo público de datos de URLhaus.

Todas las fuentes están deshabilitadas mientras sus categorías tengan `Enabled: false`.

## Esquema SQLite del seguimiento

Base de datos predeterminada:

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

La base usa modo WAL, escritura sincrónica `NORMAL` y transacciones para lotes y limpieza.

### `blocked_attempts`

Guarda eventos detallados durante 30 días.

| Columna | Tipo | Restricción | Descripción |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY, AUTOINCREMENT | Identificador interno |
| `timestamp_utc` | TEXT | NOT NULL | Marca de tiempo ISO 8601 en UTC |
| `domain` | TEXT | NOT NULL | Dominio normalizado |
| `category` | TEXT | NOT NULL | Categoría responsable del bloqueo |
| `source` | TEXT | NOT NULL | Blocklist responsable del dominio |
| `blocked` | INTEGER | NOT NULL, 0/1 | Resultado del bloqueo |

Índices:

- `ix_blocked_attempts_timestamp(timestamp_utc)`
- `ix_blocked_attempts_domain(domain)`

### `domain_daily_aggregates`

Guarda recuentos diarios por dominio durante 90 días agregados.

| Columna | Tipo | Restricción | Descripción |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | Día UTC en formato `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Dominio normalizado |
| `category` | TEXT | NOT NULL | Categoría |
| `access_count` | INTEGER | NOT NULL | Número de intentos |

Clave primaria:

```text
PRIMARY KEY (day_utc, domain, category)
```

Índice: `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Guarda recuentos mensuales por categoría durante un año.

| Columna | Tipo | Restricción | Descripción |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | Mes UTC en formato `YYYY-MM` |
| `category` | TEXT | NOT NULL | Categoría |
| `access_count` | INTEGER | NOT NULL | Número de intentos |

Clave primaria:

```text
PRIMARY KEY (month_utc, category)
```

Índice: `ix_category_monthly_aggregates_month(month_utc)`.

### Política de retención

- `blocked_attempts`: 30 días.
- Cuando los eventos caducan se agregan por día/dominio/categoría.
- `domain_daily_aggregates`: 90 días.
- Los mismos eventos se agregan por mes/categoría.
- `category_monthly_aggregates`: 365 días.
- El mantenimiento se ejecuta al inicio y según
  `Tracking.RetentionMaintenanceIntervalHours`.

## Despliegue del proxy DNS local

Durante la instalación del servicio o de la tarea:

- se permiten puertos DNS UDP/TCP 53 en `127.0.0.1`;
- las tarjetas físicas activas usan `127.0.0.1` como DNS;
- se inicia el proxy UDP/TCP incluido en el ejecutable;
- se verifica la presencia de ambos listeners en `127.0.0.1:53`;
- se configura inicio automático retrasado y reinicio del servicio;
- la desinstalación restaura el DNS de las tarjetas a DHCP.

Los dominios permitidos se reenvían a `Tracking.UpstreamDns`.

## Diagramas UML

```mermaid
flowchart LR
    subgraph Solution["ParentalControl.slnx"]
        App["ParentalControl\nHost Windows"]
        Config["ParentalControl.Configuration\nOpciones tipadas"]
        Tracking["ParentalControl.Tracking\nProxy DNS / SQLite"]
        Tests["ParentalControl.Tests\nxUnit"]
    end

    OS["Windows / hosts / firewall"]
    Sources["Blocklists"]
    DB[("tracking.db\nSQLite WAL")]

    App --> Config
    App --> Tracking
    App --> Sources
    App --> OS
    Tracking --> DB
    Tracking --> OS
    Tests --> App
    Tests --> Tracking
```

```mermaid
classDiagram
    class ProtectionWorker {
        +ExecuteAsync()
        -ApplyAsync()
    }
    class TrackingWorker {
        +UpdateBlockedDomains()
        +TryEnqueue()
        +ExecuteAsync()
    }
    class SQLiteTrackingStore {
        +InitializeAsync()
        +WriteAsync()
        +ApplyRetentionAsync()
        +ReadRecentAttemptsAsync()
    }
    class WindowsRegistration {
        +InstallServiceAsync()
        +UninstallServiceAsync()
        +InstallTaskAsync()
    }

    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    TrackingWorker --> SQLiteTrackingStore
```

## Flujo BPMN

```mermaid
flowchart TD
    Start(["Inicio de Windows"])
    Config["Carga appsettings.json"]
    Sources["Descarga blocklists"]
    Parse["Normaliza y elimina duplicados"]
    Hosts["Actualiza hosts"]
    Mapping["Crea dominio/categoría"]
    DNS["Escucha DNS UDP/TCP"]
    Decision{"¿Dominio bloqueado?"}
    Block["Responde 0.0.0.0\nRegistra evento"]
    Forward["Reenvía al DNS upstream"]
    Batch{"¿Lote o intervalo listo?"}
    SQLite["Escribe en SQLite"]
    Retention["Agrega a 30 días\nAplica 90/365 días"]
    Wait["Espera el siguiente ciclo"]

    Start --> Config --> Sources --> Parse --> Hosts --> Mapping --> DNS
    DNS --> Decision
    Decision -->|Sí| Block --> Batch
    Decision -->|No| Forward --> Wait
    Batch -->|Sí| SQLite --> Retention --> Wait
    Batch -->|No| Wait
    Wait --> DNS
```

## Estructura de carpetas

```text
src/
  Application/
  Blocklists/
  Networking/
  Windows/
src/Configuration/
src/Tracking/
src/Tests/
```

- `Application`: entrada, comandos CLI y orquestación;
- `Blocklists`: descarga, análisis y caché;
- `Networking`: resolución DNS y red;
- `Windows`: hosts, firewall, procesos y despliegue;
- `Configuration`: opciones tipadas;
- `Tracking`: proxy DNS local, SQLite y retención;
- `Tests`: pruebas xUnit.

La base SQLite, las migraciones SQL y la recuperación están descritas en
[docs/Database.es.md](docs/Database.es.md). Las dependencias están en
[docs/Dependencies.es.md](docs/Dependencies.es.md).

## SAST y cobertura

La última medición con Cobertura indica 151 pruebas funcionales y 11 SAST aprobadas,
con 68,65 % de líneas cubiertas y 60,28 % de ramas cubiertas.
Consultar [docs/README.coverage.es.md](docs/README.coverage.es.md) y
[docs/SECURITY-REVIEW.es.md](docs/SECURITY-REVIEW.es.md).

La cobertura efectiva requiere al menos 80 % de líneas y 80 % de ramas del código de producción.

Componentes principales:

- `SQLiteTrackingStore`: 99,3% líneas;
- `TrackingRecord`: 100% líneas;
- `CategoryListDownloader`: 50,5% líneas;
- `HostsBlocker`: 34,0% líneas;
- `TrackingWorker`: 10,9% líneas.

El gate del 80 % no está alcanzado y requiere pruebas de integración Windows para
instalador, firewall, hosts, DNS, tarea y elevación.

Informes de cobertura:
[English](docs/README.coverage.en.md) |
Español |
[Français](docs/README.coverage.fr.md) |
[Italiano](docs/README.coverage.md)

## CLI

Los comandos, privilegios, códigos de salida y ejemplos están documentados en
[docs/CLI.es.md](docs/CLI.es.md), con variantes [italiana](docs/CLI.md),
[inglesa](docs/CLI.en.md) y [francesa](docs/CLI.fr.md).

## Interfaz WPF

La interfaz WPF utiliza Management sin acceder directamente a SQLite, netsh, sc.exe,
firewall, DNS o hosts. UML, secuencia, BPMN y pantallas están en
[docs/UI.es.md](docs/UI.es.md), [docs/UI.md](docs/UI.md),
[docs/UI.en.md](docs/UI.en.md) y [docs/UI.fr.md](docs/UI.fr.md).

La UI ofrece italiano, inglés, español y francés. La selección se guarda en `ParentalControl.Ui.Language`.

### Capturas WPF

**Panel principal**

![Panel WPF](docs/screenshots/ui-dashboard.png)

**Protección, configuración, base de datos e historial**

![Protección WPF](docs/screenshots/ui-protection.png)
![Configuración WPF](docs/screenshots/ui-settings.png)

![Base de datos WPF](docs/screenshots/ui-database.png)

![Historial WPF](docs/screenshots/ui-history.png)

## Dependencias

Los paquetes NuGet directos/transitivos y las project references se describen en
[docs/Dependencies.md](docs/Dependencies.md).

## Compilación

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

## Instalación

Abrir PowerShell como administrador dentro de `publish`:

```powershell
.\ParentalControl.exe --install-service
.\ParentalControl.exe --install-task
.\ParentalControl.exe --uninstall-service
.\ParentalControl.exe --uninstall-task
```

## Visual Studio y pruebas unitarias

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```
