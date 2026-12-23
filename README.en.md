# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="ParentalControl logo" width="96" align="left" hspace="16"/></p>

**Languages:** English | [Español](README.es.md) | [Français](README.fr.md) | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Windows](docs/badges/platform-windows.svg)](#download)
[![Linux](docs/badges/platform-linux.svg)](docs/CLI.en.md#linux)
[![macOS](docs/badges/platform-macos.svg)](docs/CLI.en.md#macos-preview)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

<!-- The badges of the platforms and of the supported systems are in docs/badges: scripts/build-badges.ps1 draws them. -->
[![Windows 11](docs/badges/system-windows.svg)](#download)
[![Ubuntu 22.04+](docs/badges/system-ubuntu.svg)](docs/CLI.en.md#linux)
[![Debian 13](docs/badges/system-debian.svg)](docs/CLI.en.md#linux)
[![Fedora 43+](docs/badges/system-fedora.svg)](docs/CLI.en.md#linux)
[![macOS 15+](docs/badges/system-macos.svg)](docs/CLI.en.md#macos-preview)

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
- [Download](#download)
- [Build](#build)
- [Installation](#installation)
- [Visual Studio and unit tests](#visual-studio-and-unit-tests)
- [SAST and coverage](#sast-and-coverage)
- [Dependencies](#dependencies)

## Overview

ParentalControl is a C#/.NET 10 Windows application that:

- downloads and merges category blocklists;
- blocks domains through the Windows `hosts` file;
- filters by Windows user: exempt accounts, such as the parents', are not filtered except for the
  categories blocked for everyone;
- turns off the encrypted DNS of browsers in filtered accounts and offers a category for the
  services that get around the filter (encrypted DNS, VPNs, proxies and Tor);
- runs as a Windows service or startup scheduled task;
- provides a loopback DNS TCP/UDP proxy for blocked-domain tracking;
- stores recent events and aggregated counters in embedded SQLite.

The [CLI](docs/CLI.en.md) also runs on [Linux](docs/CLI.en.md#linux), as a systemd service, and
as a preview on [macOS](docs/CLI.en.md#macos-preview), as a launchd daemon; the graphical
interface is only for Windows for now.

The hosts-file mechanism does not block shared IP addresses and is not a complete professional
category filter. VPNs and encrypted DNS can bypass host-based protections:
[Encrypted DNS and VPNs](#encrypted-dns-and-vpns) describes how the protection counters them.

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
    "Users": {
      "Mode": "ActiveSession",
      "Exempt": [],
      "Everyone": [],
      "LockBrowsers": true
    },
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

At start-up and after every save the protection blocks at once with these copies and with the
sites added by hand, and uses them when the network is unavailable. Lists never downloaded, such
as those of a category just enabled, download at once and side by side, and each one takes
effect as soon as it arrives; the others download again at start-up and then every
`RefreshIntervalMinutes` minutes. A save that changes the sites or the categories does not wait
for the update in progress: it interrupts it, and the update starts again with the new settings.
The downloads ask for gzip or Brotli compression: the lists of GitHub arrive with about a quarter
of the data.

### Filtered users

By default the filter applies to every account of the computer. The `Users` section lists who is
exempt, like **Settings > Computer users** in the interface:

```json
"Users": {
  "Mode": "ActiveSession",
  "Exempt": [
    { "Sid": "S-1-5-21-1111111111-2222222222-3333333333-1001", "Name": "Mom" }
  ],
  "Everyone": [ "malware", "configured" ],
  "LockBrowsers": true
}
```

- `Exempt`: the exempt accounts, identified by their SID; the name only helps to recognise them. A
  new account is filtered until it is made exempt.
- `Everyone`: the categories also blocked for exempt accounts, provided they are enabled;
  `configured` stands for the sites added by hand.
- `Mode`: with `ActiveSession` (default) only the person using the computer counts, that is the
  user of the active session; with `AnySession` the blocks stay while a filtered account is signed
  in, also in a background session.
- `LockBrowsers`: with `true` (default) the protection turns off the encrypted DNS of browsers in
  filtered accounts (see [Encrypted DNS and VPNs](#encrypted-dns-and-vpns)).

The protection checks the signed-in users every 2 seconds. When the users that the mode considers
are all exempt, the DNS filter blocks only the categories in `Everyone`; in every other case, also
with nobody signed in or with an account that cannot be identified, it blocks everything. When the
rules or the blocked sites change, the Windows DNS cache is cleared. The `hosts` file applies to
every account: with at least one exempt account it holds only the categories in `Everyone`, while
the DNS filter blocks the others. Without exempt accounts nothing changes. Without hosts entries
those other categories rely on the DNS filter alone: a browser where the user turns on encrypted DNS
(DNS over HTTPS) does not query it and would bypass them, so the protection turns it off in the
browsers of filtered accounts.

Windows does not tell the DNS filter which account sent a request: with fast user switching and
`ActiveSession`, the programs left open in the background session of a filtered account follow the
rules of the person using the computer. `AnySession` avoids this, but also filters the exempt
accounts until that session is closed.

### Encrypted DNS and VPNs

A browser with encrypted DNS (DNS over HTTPS, DoH) turned on, a VPN or a proxy does not query the
local DNS filter and would get around the blocks. The protection closes these gaps on three
levels:

- **Browser policies.** With `Users.LockBrowsers` on (the default) the protection writes into the
  profile of each filtered account, under `HKEY_USERS\<SID>\Software\Policies`, the policies that
  turn off the encrypted DNS of Chrome, Edge, Brave, Vivaldi and Chromium
  (`DnsOverHttpsMode` = `off`) and of Firefox (`DNSOverHTTPS` with `Enabled` = 0 and `Locked` = 1),
  as well as Brave's Tor windows (`TorDisabled` = 1). The policies also cover browsers installed
  later, which show that they are managed by an organization. The profile of an account is
  available only while the account is signed in: the protection checks it every 5 seconds, puts
  back removed values and makes the policy keys its own and read-only for the account, including
  those that existed before. An account counts as locked only once every policy is in place.
- **Filter bypass category** (`bypass`). Blocks the known encrypted DNS, VPN, proxy and Tor
  servers (HaGeZi `doh-vpn-proxy-bypass` list). It is one of the recommended categories and the
  only defence for browsers that do not accept policies, such as Opera, and for other
  applications.
- **Firefox.** The proxy answers every account that the name `use-application-dns.net` does not
  exist (`NXDOMAIN`), without recording it in the history: Firefox then does not turn on encrypted
  DNS by itself.

Exempt accounts get no policies. When an account becomes exempt or `LockBrowsers` is turned off,
the protection undoes only its own changes and restores the previous values and permissions,
within 5 seconds or the next time the account signs in. The changes are recorded in
`browser-policies.json` next to the settings, and uninstalling undoes them in signed-out accounts
too. **Settings > Computer users** shows the accounts already protected, those where the lock could
not be applied, the browsers found and those that do not accept policies.

Some limits remain: a DoH service reachable only by IP address does not go through DNS and is not
blocked; the children's accounts must be standard accounts, because an administrator can change
the policies; an expert user who tampers with their own registry could suspend the policies for a
few seconds, until the protection restores them, and if it cannot apply them the interface says so.

## Additional sources

- **StevenBlack/hosts**: consolidated hosts-file collection maintained by a long-running public
  project; used for adult, gambling, social and fake-news categories.
- **OISD NSFW**: an explicitly maintained NSFW domain list with wildcard support.
- **ShadowWhisperer BlockLists**: category-focused public repository used for gambling.
- **HaGeZi DNS Blocklists**: maintained thematic lists used for gambling, threat intelligence,
  social networks, fake/scam sites, filter bypass (encrypted DNS, VPNs, proxies and Tor) and
  Microsoft tracking.
- **hMirror/URLhaus**: public mirror of URLhaus malware data.

These sources are deliberately optional and disabled where they are not intended to be active.

## SQLite tracking schema

The block history is stored in `C:\ProgramData\ParentalControl\data\tracking.db`, a SQLite
database in WAL mode written only by the protection and read by the interface through read-only
connections. It has four tables:

- `blocked_attempts`: blocked DNS requests of the last 30 days (UTC date and time, domain,
  category and Windows user);
- `domain_daily_aggregates`: daily counts per domain, kept up to 90 days;
- `category_monthly_aggregates`: monthly counts per category, kept for about one year;
- `schema_migrations`: the applied SQL migrations.

Only requests that reach the local DNS filter are recorded: domains that Windows resolves through
the `hosts` file do not appear in the history. Columns, writes, retention, backups, recovery,
permissions and migrations are described in [docs/Database.en.md](docs/Database.en.md).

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
- while only exempt accounts are at the computer, blocks only the categories blocked for everyone
  (see [Filtered users](#filtered-users)), and clears the Windows DNS cache with
  `ipconfig /flushdns` when the rules change;
- always answers `NXDOMAIN` for `use-application-dns.net`, for every account and without recording
  it, so that Firefox does not turn on encrypted DNS by itself (see
  [Encrypted DNS and VPNs](#encrypted-dns-and-vpns));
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
        +SetScope()
        +TryEnqueue()
        +ExecuteAsync()
    }
    class UserFilterMonitor {
        +ExecuteAsync()
        +RefreshAsync()
    }
    class UserFilterPolicy {
        +Decide()
    }
    class WindowsUserSessions {
        +GetSessions()
    }
    class BrowserPolicyMonitor {
        +ExecuteAsync()
        +Refresh()
    }
    class BrowserPolicyManager {
        +Refresh()
        +RemoveAll()
    }
    class RegistryUserProfiles {
        +Open()
        +MachineBrowsers()
    }
    class SQLiteTrackingStore {
        +InitializeAsync()
        +OpenReadOnlyAsync()
        +WriteAsync()
        +ApplyRetentionAsync()
        +QueryAttemptsAsync()
        +ExportAttemptsAsync()
    }
    class SQLiteRecoveryService {
        +InitializeAsync()
        +IntegrityCheckAsync()
        +BackupAsync()
        +RepairAsync()
        +ResetAsync()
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
    ProtectionSettingsMonitor <-- UserFilterMonitor
    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> BlocklistComposer
    BlocklistComposer --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    UserFilterMonitor --> WindowsUserSessions
    UserFilterMonitor --> UserFilterPolicy
    UserFilterMonitor --> TrackingWorker
    ProtectionSettingsMonitor <-- BrowserPolicyMonitor
    BrowserPolicyMonitor --> WindowsUserSessions
    BrowserPolicyMonitor --> BrowserPolicyManager
    BrowserPolicyManager --> RegistryUserProfiles
    WindowsRegistration --> BrowserPolicyManager
    TrackingWorker --> SQLiteTrackingStore
    SQLiteTrackingStore --> SQLiteRecoveryService
```

## BPMN workflow

The operational process is documented as a Mermaid flowchart with BPMN-style start, decisions,
tasks and waiting points.

```mermaid
flowchart TD
    Start(["Windows service/task starts"])
    Saved(["appsettings.json saved"])
    Config["Load appsettings.json"]
    Cached["Block at once with the copies of the lists\nand the sites added by hand (DNS filter)"]
    Sources["Download the new lists side by side,\neach one active as soon as it arrives,\nthe others at every interval"]
    Parse["Normalize and deduplicate domains"]
    Hosts["Update hosts file\n(with exempt users: categories for everyone only)"]
    Mapping["Update domain -> category map"]
    DNS["Listen on DNS UDP/TCP 127.0.0.1:53"]
    Users["Every 2 seconds: signed-in users\n-> categories in force"]
    Browsers["Every 5 seconds: browser policies\nin signed-in filtered accounts"]
    Canary{"use-application-dns.net?"}
    NameError["Answer NXDOMAIN\nwithout recording it"]
    Query{"Is domain blocked\nfor the person at the computer?"}
    Block["Return 0.0.0.0 or ::\nEnqueue tracking event with the user"]
    Forward["Forward to upstream DNS"]
    Open["Open tracking.db\n(recovery and backup)"]
    Write["Write the queue to SQLite\n(transactions of 1,000 rows)"]
    RetentionDue{"Retention due?\n(on opening and every 24 hours)"}
    Retention["Aggregate after 30 days\nApply 90/365-day retention"]
    Wait["Wait FlushIntervalSeconds\nor a settings save"]

    Start --> Config --> Cached --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    Start --> Users
    Start --> Browsers
    Users -.->|categories in force| Query
    DNS --> Canary
    Canary -->|Yes| NameError --> DNS
    Canary -->|No| Query
    Query -->|Yes| Block --> DNS
    Query -->|No| Forward --> DNS
    Start --> Open --> Write
    Block -.->|in-memory queue| Write
    Write --> RetentionDue
    RetentionDue -->|Yes| Retention --> Wait
    RetentionDue -->|No| Wait
    Wait --> Write
```

## Download

Each [release](https://github.com/morettit/ParentalControl/releases) publishes these files, which
do not need .NET to be installed; the links download those of the latest one,
[2.1.0](https://github.com/morettit/ParentalControl/releases/tag/v2.1.0):

| System | File | Contents |
|---|---|---|
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe) | Interface and CLI in a single file |
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.zip) | Interface, CLI, settings and texts, to extract into a folder and start with `ParentalControl.UI.WPF.exe` |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.exe) | The [CLI](docs/CLI.en.md) alone, in a single file |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.zip) | The CLI with `appsettings.json` |
| Ubuntu 22.04 and later, Debian 13 | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb), [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) | The [CLI for Linux](docs/CLI.en.md#linux) as a package, for x64 and for arm64 |
| Fedora 43 and later | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm), [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) | The CLI for Linux as a package, for x64 and for arm64 |
| The same Linux versions | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz), [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) | The CLI for Linux in an archive, for x64 and for arm64 |
| macOS 15 and later, preview | [`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz), [`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz) | The [CLI for macOS](docs/CLI.en.md#macos-preview), for Apple silicon and for Intel Macs |
| All | [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) | The SHA-256 of each file |

The Full executable unpacks its files into `%LOCALAPPDATA%\ParentalControl\Package\<build>` and
opens the interface from there: later starts reuse the folder, restoring files that are missing or
changed except `appsettings.json`, and a new version removes the folders of the previous ones that
are no longer in use. Turning the protection on copies the application
into `C:\Program Files\ParentalControl`
([task and service commands](docs/CLI.en.md#task-and-service-commands)).

To check a downloaded file, compare its hash with its line in the `SHA256SUMS` file of the same
release, for 2.1.0
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):
on Windows with `Get-FileHash <file> -Algorithm SHA256`, on Linux with
`sha256sum --check --ignore-missing SHA256SUMS-v2.1.0.txt` in the folder of the downloaded files,
on macOS with `shasum -a 256 <file>`. Since 2.1.0 every file also has a provenance attestation,
which [GitHub CLI](https://cli.github.com/) checks with
`gh attestation verify <file> --repo morettit/ParentalControl`
([attestations](docs/CodeSigning.en.md#provenance-attestations)). The Windows executables are not
signed yet: Windows SmartScreen may ask for confirmation the first time. Causes, remedies and
release signing are described in [Code signing and SmartScreen](docs/CodeSigning.en.md).

Releases are published with a `v<major>.<minor>.<patch>` tag: the `Release` workflow builds and
tests the solution, then runs `scripts/build-release.ps1`, which also produces the same files
locally, in `release\assets`:

```powershell
.\scripts\build-release.ps1 -Tag v2.1.0
```

With PowerShell 7 and `-Runtime linux-x64` or `-Runtime linux-arm64`, the same script builds in
`release/<runtime>/assets` the archive and the `.deb` and `.rpm` packages of the CLI for Linux; on
a Mac, with `-Runtime osx-arm64` or `-Runtime osx-x64`, the archive of the CLI for macOS, with the
program signed ad hoc. The workflow builds them on the runners of each system, each after the
portable tests, and starts the program of every archive of the CLI for Linux and macOS on the
processor it is for; it checks that every expected file is there and writes a single `SHA256SUMS`;
then it creates the attestations and publishes the release, if the last nightly tests on Apple
silicon Macs found no fault. The Apple silicon runners of GitHub are often busy for hours: every
push tests macOS on Intel Macs, and the `macos-arm64.yml` workflow repeats the portable tests and
the system test on Apple silicon Macs every night. A push to a `port/**` branch that changes how
the release is built rehearses it with the version `0.0.<run number>`, without attestations and
without publishing anything.

When present, `.github/release-notes/<tag>.md`, written in the four languages like the
documentation, precedes the notes generated by GitHub. With a new version the links to the files
in the READMEs and guides move to it: a test checks that they point to the version of the newest
notes.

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

Removing the protection also undoes the browser policies set in filtered accounts.

## Visual Studio and unit tests

Open `ParentalControl.slnx` or run:

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```

The tests are split into three projects:

- `ParentalControl.Tests` runs on Windows, Linux and macOS: blocklists, DNS proxy, SQLite,
  settings, view model, CLI commands, emulators of the system tools and the links of the
  documentation to the files of the release;
- `ParentalControl.Tests.Windows` covers what only Windows has: the WPF interface, the launcher,
  the registry, Windows sessions and tools;
- `ParentalControl.Tests.SAST` checks the production source code.

On Linux and macOS, run the portable tests:

```bash
dotnet test src/Tests/ParentalControl.Tests.csproj -c Release
```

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
(Italian, English, Spanish or French) and the theme (same as Windows, light or dark) are personal
preferences of each Windows user and do not change `appsettings.json`.
**Settings > Computer users** chooses the accounts exempt from the
filter and the lock on browsers' encrypted DNS, the Protection page the categories blocked for the
exempt accounts too, and the history shows the user of each block.

### WPF screenshots

**Overview**

![WPF overview](docs/screenshots/ui-dashboard.png)

**Protection and History**

![WPF protection](docs/screenshots/ui-protection.png)

![WPF history](docs/screenshots/ui-history.png)

**Settings and maintenance**

![WPF settings](docs/screenshots/ui-settings.png)

![WPF computer users](docs/screenshots/ui-users.png)

![WPF maintenance](docs/screenshots/ui-maintenance.png)

**Dark theme**

![WPF overview in the dark theme](docs/screenshots/ui-dashboard-dark.png)

## SAST and coverage

The solution uses Coverlet/XPlat Cobertura and ReportGenerator. The updated measurement reports:

- 435 functional tests passing on Windows: 360 portable and 75 Windows-only (3 more portable
  tests concern Linux or macOS only);
- 12 passing SAST tests;
- 85.3% line coverage and 77.3% branch coverage across all production code;
- 93.7% line coverage and 84.5% branch coverage excluding non-testable integration code
  (`Program.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, the `src/UI.WPF/Desktop/` folder and
  `WindowsRegistration.cs`), as in SonarCloud and Codecov;
- `MainViewModel`: 98.7%;
- `SQLiteTrackingStore`: 98.7%;
- `SQLiteRecoveryService`: 95.3%;
- `CategoryListDownloader`: 99.1%;
- `HostsBlocker`: 98.4%;
- `DnsMessage`: 93.3%;
- `TrackingWorker`: 84.6%.

The complete report and repeatable commands are in
[docs/README.coverage.en.md](docs/README.coverage.en.md).
SAST findings and applied fixes are documented in
[docs/SECURITY-REVIEW.en.md](docs/SECURITY-REVIEW.en.md).

The solution is considered effectively covered only at or above 80% line coverage and
80% branch coverage across production source code. Both targets are met on testable code; across
all production code lines are above 80% while branches are at 77.3%: the remainder requires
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
  Platform/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.Core/
src/UI.WPF/
src/Launcher/
src/Tests/
src/Tests.Windows/
src/Tests.SAST/
```

`Platform` holds what the protection asks of the system (the `hosts` file, the DNS cache, the
signed-in users, the files the installation copies) with the implementations for Windows, Linux
and macOS; `Windows` holds the code of Windows alone. `UI.Core` holds the view model and the texts
of the interface without WPF, shared with the interfaces of the other systems.

## Dependencies

Direct/transitive NuGet packages, project references and verification commands are in
[docs/Dependencies.md](docs/Dependencies.md).

SQLite schema, versioned migrations and recovery are documented in
[docs/Database.en.md](docs/Database.en.md).
