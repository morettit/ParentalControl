# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="ParentalControl logo" width="96" align="left" hspace="16"/></p>

**Languages:** English | [Español](README.es.md) | [Français](README.fr.md) | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4)](https://www.microsoft.com/windows)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

## Table of contents

- [Overview](#overview)
- [Configuration](#configuration)
- [CLI](#cli)
- [WPF interface](#wpf-interface)
- [Additional sources](#additional-sources)
- [SQLite tracking schema](#sqlite-tracking-schema)
- [Local DNS proxy deployment](#local-dns-proxy-deployment)
- [UML diagrams](#uml-diagrams)
- [BPMN workflow](#bpmn-workflow)
- [Build](#build)
- [Installation](#installation)
- [Visual Studio and unit tests](#visual-studio-and-unit-tests)
- [SAST and coverage](#sast-and-coverage)
- [Dependencies](#dependencies)

## Overview

ParentalControl is a C#/.NET 10 Windows application that:

- downloads and merges category blocklists;
- blocks domains through the Windows `hosts` file;
- runs as a Windows service or startup scheduled task;
- provides a loopback DNS TCP/UDP proxy for blocked-domain tracking;
- stores recent events and aggregated counters in embedded SQLite.

The hosts-file mechanism does not block shared IP addresses and is not a complete professional
category filter. VPNs and encrypted DNS can bypass host-based protections.

## Configuration

Configure `appsettings.json`:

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
    "Tracking": {
      "Enabled": true,
      "DatabasePath": "C:\\ProgramData\\ParentalControl\\data\\tracking.db",
      "FlushIntervalSeconds": 30,
      "RetentionMaintenanceIntervalHours": 24,
      "UpstreamDns": "1.1.1.1"
    }
  }
}
```

The `appsettings.json` file next to the executable always overrides the defaults embedded in the
executable: keys missing from the file keep their default value.

Once the protection is installed, the service reads the protected copy
`C:\Program Files\ParentalControl\appsettings.json`, which only administrators can change; the
WPF interface edits that file automatically; reinstalls and updates keep it, as the file next to
the executable only seeds the first installation. Saved changes are applied within a few seconds
without restarting the service or the task: domains and categories are applied again at once,
while the upstream DNS and tracking settings apply to the next queries. An invalid or missing
file is ignored and the last valid settings stay active. Only `Tracking.DnsPort` (default `53`,
not shown in the interface because Windows queries network adapter DNS servers on port 53 only)
requires a restart.

Each category has only:

- `Enabled`: enables or disables the category;
- `Urls`: a list of sources containing the domains.

Downloaded lists are cached under:

```text
C:\ProgramData\ParentalControl\lists
```

## Additional sources

- **StevenBlack/hosts**: consolidated hosts-file collection maintained by a long-running public
  project; used for adult, gambling, social and fake-news categories.
- **OISD NSFW**: an explicitly maintained NSFW domain list with wildcard support.
- **ShadowWhisperer BlockLists**: category-focused public repository used for gambling.
- **HaGeZi DNS Blocklists**: maintained thematic lists used for gambling, threat intelligence,
  social networks, fake/scam sites and Microsoft tracking.
- **hMirror/URLhaus**: public mirror of URLhaus malware data.

These sources are deliberately optional and disabled where they are not intended to be active.

## SQLite tracking schema

The default database is:

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

The database uses WAL journaling, normal synchronous writes and transactional batch writes.

### `blocked_attempts`

Stores detailed attempts for 30 days.

| Column | Type | Constraint | Description |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY, AUTOINCREMENT | Internal event identifier |
| `timestamp_utc` | TEXT | NOT NULL | ISO 8601 UTC timestamp |
| `domain` | TEXT | NOT NULL | Normalized domain |
| `category` | TEXT | NOT NULL | Category responsible for the block |
| `source` | TEXT | NOT NULL | Blocklist responsible for the domain |
| `blocked` | INTEGER | NOT NULL, 0/1 | Whether the attempt was blocked |

Indexes:

- `ix_blocked_attempts_timestamp(timestamp_utc)`
- `ix_blocked_attempts_domain(domain)`

### `domain_daily_aggregates`

Stores per-domain access counts for the 90-day aggregate period.

| Column | Type | Constraint | Description |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | UTC day in `YYYY-MM-DD` format |
| `domain` | TEXT | NOT NULL | Normalized domain |
| `category` | TEXT | NOT NULL | Category responsible for the block |
| `access_count` | INTEGER | NOT NULL | Attempts on that domain/day/category |

Primary key:

```text
PRIMARY KEY (day_utc, domain, category)
```

Index: `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Stores per-category access counts for one year.

| Column | Type | Constraint | Description |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | UTC month in `YYYY-MM` format |
| `category` | TEXT | NOT NULL | Category name |
| `access_count` | INTEGER | NOT NULL | Attempts in that month/category |

Primary key:

```text
PRIMARY KEY (month_utc, category)
```

Index: `ix_category_monthly_aggregates_month(month_utc)`.

### Retention policy

- `blocked_attempts`: 30 days.
- Before detailed events expire, aggregate them by UTC day/domain/category.
- `domain_daily_aggregates`: 90 days.
- Aggregate the same expired events by UTC month/category.
- `category_monthly_aggregates`: 365 days.
- Run retention at startup and after
  `Tracking.RetentionMaintenanceIntervalHours`.

## Local DNS proxy deployment

During service or startup-task installation, the application:

- allows loopback inbound DNS traffic on TCP/UDP port `Tracking.DnsPort`;
- allows upstream DNS traffic to `Tracking.UpstreamDns`;
- configures active physical adapters to use `127.0.0.1`;
- starts the service in delayed-automatic mode and enables automatic restart;
- verifies that TCP and UDP listeners exist on `127.0.0.1:53`;
- resets active adapters to DHCP DNS when uninstalling.

At runtime the proxy:

- forwards allowed queries to `Tracking.UpstreamDns`, which accepts only an IP address with an
  optional port (`1.1.1.1` or `1.1.1.1:53`);
- handles every query independently: when the upstream does not answer within 5 seconds the
  client receives `SERVFAIL` and other resolutions are not delayed;
- answers blocked queries with `0.0.0.0` (`A`), `::` (`AAAA`) or an empty answer for other types;
- keeps running when `Tracking.Enabled` is `false`, because Windows resolves every name through
  `127.0.0.1`; in that case blocked attempts are simply not recorded.

A category source that cannot be downloaded and has no cached copy is skipped and logged: the other
categories and the configured domains are still applied.

The proxy and SQLite native library are published with the application. No external database server
is required.

## UML diagrams

### Component diagram

```mermaid
flowchart LR
    subgraph Solution["ParentalControl.slnx"]
        App["ParentalControl\nWindows host / workers"]
        Config["ParentalControl.Configuration\nTyped options"]
        Tracking["ParentalControl.Tracking\nDNS proxy / SQLite"]
        Tests["ParentalControl.Tests\nxUnit"]
    end

    OS["Windows DNS / hosts / firewall"]
    Sources["Remote blocklists"]
    DB[("tracking.db\nSQLite WAL")]

    App --> Config
    App --> Tracking
    App --> Sources
    App --> OS
    Tracking --> DB
    Tracking --> OS
    Tests --> App
    Tests --> Tracking
    Tests --> Config
```

### Responsibility diagram

```mermaid
classDiagram
    class ProtectionSettingsMonitor {
        +CurrentValue
        +OnChange()
        +Reload()
    }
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
    class HostsBlocker {
        +ApplyAsync()
        +RemoveAsync()
    }
    class BlocklistComposer {
        +ComposeAsync()
    }
    class CategoryListDownloader {
        +DownloadAsync()
    }

    ProtectionSettingsMonitor <-- ProtectionWorker
    ProtectionSettingsMonitor <-- TrackingWorker
    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> BlocklistComposer
    BlocklistComposer --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    TrackingWorker --> SQLiteTrackingStore
```

## BPMN workflow

The operational process is documented as a Mermaid flowchart with BPMN-style start, decisions,
tasks and waiting points.

```mermaid
flowchart TD
    Start(["Windows service/task starts"])
    Saved(["appsettings.json saved"])
    Config["Load appsettings.json"]
    Sources["Download category blocklists"]
    Parse["Normalize and deduplicate domains"]
    Hosts["Update hosts file"]
    Mapping["Update domain -> category map"]
    DNS["Listen on DNS UDP/TCP 127.0.0.1:53"]
    Query{"Is domain blocked?"}
    Block["Return 0.0.0.0\nEnqueue tracking event"]
    Forward["Forward to upstream DNS"]
    Batch{"Buffer or flush interval?"}
    SQLite["Write batch transactionally"]
    Retention["Aggregate after 30 days\nApply 90/365-day retention"]
    Wait["Wait for next cycle"]

    Start --> Config --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    DNS --> Query
    Query -->|Yes| Block --> Batch
    Query -->|No| Forward --> Wait
    Batch -->|Yes| SQLite --> Retention --> Wait
    Batch -->|No| Wait
    Wait --> DNS
```

## Build

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

## Installation

Open an elevated PowerShell in `publish`:

```powershell
.\ParentalControl.exe --install-service
```

Startup-task alternative:

```powershell
.\ParentalControl.exe --install-task
```

Remove:

```powershell
.\ParentalControl.exe --uninstall-service
.\ParentalControl.exe --uninstall-task
```

## Visual Studio and unit tests

Open `ParentalControl.slnx` or run:

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```

The `ParentalControl.Tests` project contains xUnit coverage for blocklist parsing,
hosts/Adblock/wildcard formats, domain normalization, hosts deduplication and SQLite retention.

## CLI

Complete CLI command, privilege, exit-code and example documentation is available in
[docs/CLI.en.md](docs/CLI.en.md), with [Italian](docs/CLI.md),
[French](docs/CLI.fr.md) and [Spanish](docs/CLI.es.md) variants.

## WPF interface

The WPF interface communicates with the Management project and does not access SQLite,
firewall, DNS or hosts directly. Pages, saving, permissions, accessibility and diagrams are in
[docs/UI.en.md](docs/UI.en.md), with [Italian](docs/UI.md),
[French](docs/UI.fr.md) and [Spanish](docs/UI.es.md) variants.

The interface has four pages: Overview, Protection, History and Settings, which includes the
history maintenance. Changes are saved explicitly with **Save and apply** (Ctrl+S) and the
protection applies them without restarts, confirming it in the message bar. Without administrator
rights the settings are read-only, with a **Restart as administrator** button. The language
(Italian, English, Spanish or French) is a personal preference of each Windows user and does not
change `appsettings.json`.

### WPF screenshots

**Overview**

![WPF overview](docs/screenshots/ui-dashboard.png)

**Protection and History**

![WPF protection](docs/screenshots/ui-protection.png)

![WPF history](docs/screenshots/ui-history.png)

**Settings and maintenance**

![WPF settings](docs/screenshots/ui-settings.png)

![WPF maintenance](docs/screenshots/ui-maintenance.png)

## SAST and coverage

The solution uses Coverlet/XPlat Cobertura and ReportGenerator. The updated measurement reports:

- 303 passing functional tests;
- 11 passing SAST tests;
- 85.9% line coverage and 77.4% branch coverage across all production code;
- 93.3% line coverage and 82.7% branch coverage excluding non-testable integration code
  (`Program.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and
  `WindowsRegistration.cs`), as in SonarCloud and Codecov;
- `MainViewModel`: 98.2%;
- `SQLiteTrackingStore`: 98.6%;
- `SQLiteRecoveryService`: 95.3%;
- `CategoryListDownloader`: 99.0%;
- `HostsBlocker`: 97.1%;
- `DnsMessage`: 93.2%;
- `TrackingWorker`: 79.1%.

The complete report and repeatable commands are in
[docs/README.coverage.en.md](docs/README.coverage.en.md).
SAST findings and applied fixes are documented in
[docs/SECURITY-REVIEW.en.md](docs/SECURITY-REVIEW.en.md).

The solution is considered effectively covered only at or above 80% line coverage and
80% branch coverage across production source code. Both targets are met on testable code; across
all production code lines are above 80% while branches are at 77.4%: the remainder requires
Windows integration tests for the installer, firewall, service and WPF windows.

Coverage reports:
[English](docs/README.coverage.en.md) |
[Español](docs/README.coverage.es.md) |
[Français](docs/README.coverage.fr.md) |
[Italiano](docs/README.coverage.md)

## Folder structure

```text
src/
  Application/
  Blocklists/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.WPF/
src/Tests/
src/Tests.SAST/
```

## Dependencies

Direct/transitive NuGet packages, project references and verification commands are in
[docs/Dependencies.md](docs/Dependencies.md).

SQLite schema, versioned migrations and recovery are documented in
[docs/Database.en.md](docs/Database.en.md).
