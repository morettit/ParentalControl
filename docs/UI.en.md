# WPF Interface

**Languages:** English | [Español](UI.es.md) | [Français](UI.fr.md) | [Italiano](UI.md)

## Table of contents

- [Overview](#overview)
- [Language](#language)
- [Language](#language)
- [Screens](#screens)
- [Operational flow](#operational-flow)
- [UML component diagram](#uml-component-diagram)
- [UML class diagram](#uml-class-diagram)
- [BPMN diagram](#bpmn-diagram)
- [Permissions](#permissions)

## Overview

The WPF UI uses .NET 10 and communicates only with `ParentalControl.Management`.
It does not access SQLite, netsh, sc.exe, firewall or hosts directly.

```text
MainWindow -> MainViewModel -> Management Services -> SQLite/Windows
```

## Language

The top toolbar contains a language selector for Italian, English, Spanish and French.
The selection is saved in `ParentalControl.Ui.Language` inside `appsettings.json`.
Languages are listed in `ParentalControl.Ui.Languages` in the same file.
Each entry contains the culture code, display name and PNG flag name.
Text is loaded from `src/UI.WPF/Localization/Locales/<culture>.json`;
adding a language only requires a configuration entry and locale JSON file,
without changing or recompiling the WPF code. Missing files or keys fall back
to Italian.

Each `Localization/Locales/<culture>.json` file can also define:

- `Name`: display name in the language selector;
- `Flag`: local image name, absolute/relative path, `file://` URI or `pack://` URI.

Locale metadata takes precedence over `ParentalControl.Ui.Languages` in
`appsettings.json`. Relative images are resolved from the installation directory
and then from `Assets/Flags`; missing images fall back to the default globe.


## Screenshots

### Dashboard

![WPF dashboard](screenshots/ui-dashboard.png)

### Protection

![WPF protection](screenshots/ui-protection.png)

### Settings

![WPF settings](screenshots/ui-settings.png)

### Database

![WPF database](screenshots/ui-database.png)

### History

![WPF history](screenshots/ui-history.png)

The page shows an event summary, distinct domains and top categories.
Filters are available for period, domain, category, source and outcome.
Results are paginated, and selecting a row shows the event details.
The filtered history can be exported to CSV: the export contains every matching row and values
that a spreadsheet would interpret as formulas are neutralized. The history is read through a
read-only connection, so browsing it never creates backups or modifies the database.

## Screens

### Input validation

Fields show inline errors and block save until values are valid:

- non-empty category name;
- HTTP/HTTPS category URL;
- valid single-host domain;
- integer within configured ranges;
- absolute database and backup paths;
- upstream DNS written as an IP address with an optional port (`1.1.1.1` or `1.1.1.1:53`),
  different from the local proxy itself.

Validation messages are localized in every supported language.

- Status: protection, task, database and tracking state.
- Integrity: runs `PRAGMA integrity_check`.
- Backup: creates a consistent SQLite backup.
- Repair: migrates, restores the newest valid backup or recreates an empty database, and tells
  which of these actions was performed.
- Reset: requires explicit confirmation.
- Task: status, install and remove. Install and remove run `ParentalControl.exe --install-task`
  and `--uninstall-task` (UAC prompt): the CLI must be in the same folder as the UI and copies the
  application to `C:\Program Files\ParentalControl` before creating the SYSTEM task.

While a command runs its button is disabled; any error is shown in the status bar.
Settings are saved by atomically replacing `appsettings.json`; the previous file is kept as
`appsettings.json.backup-<timestamp>` (last 10 copies).

### Settings file and live application

- After the first installation, even without reopening the interface, the UI reads and saves
  `C:\Program Files\ParentalControl\appsettings.json`, the file used by the service; before that
  it uses `appsettings.json` next to the executable, which the installation copies as the initial
  configuration. The installed copy is kept when the task is removed and is never overwritten by
  a reinstall or an update.
- Only administrators can change the installed folder: without elevation the save is rejected
  and the status bar asks to run the interface as administrator.
- The service applies the saved file within a few seconds, without restarting. Block lists are
  downloaded again only when domains, categories or hosts-file management change; language,
  upstream DNS and tracking changes need no download.
- The local DNS proxy port cannot be changed from the interface: Windows queries network adapter
  DNS servers on port 53 only. A `Tracking.DnsPort` value set by hand in the file is preserved
  when saving.

## Operational flow

```mermaid
sequenceDiagram
    actor Admin
    participant UI as WPF MainWindow
    participant VM as MainViewModel
    participant Management as Management Services
    participant DB as SQLite
    participant OS as Windows Task

    Admin->>UI: Select operation
    UI->>VM: Execute command
    VM->>Management: Call service
    Management->>DB: Integrity/Backup/Reset
    Management->>OS: Task state/install/remove
    Management-->>VM: Result
    VM-->>UI: Update StatusText
```

## UML component diagram

```mermaid
flowchart LR
    Window["MainWindow"] --> ViewModel["MainViewModel"]
    ViewModel --> Relay["RelayCommand"]
    ViewModel --> Maintenance["TrackingMaintenanceService"]
    ViewModel --> Query["TrackingQueryService"]
    ViewModel --> TaskService["TaskSchedulerService"]
    Maintenance --> Recovery["SQLiteRecoveryService"]
    Query -->|read-only| Store["SQLite store"]
    TaskService --> Windows["ParentalControl.exe --install-task (UAC)"]
    Recovery --> Store
```

## UML class diagram

```mermaid
classDiagram
    class MainWindow
    class MainViewModel
    class RelayCommand
    class TrackingMaintenanceService
    class TrackingQueryService
    class TaskSchedulerService
    class SQLiteRecoveryService

    MainWindow --> MainViewModel
    MainViewModel --> RelayCommand
    MainViewModel --> TrackingMaintenanceService
    MainViewModel --> TrackingQueryService
    MainViewModel --> TaskSchedulerService
    TrackingMaintenanceService --> SQLiteRecoveryService
```

## BPMN diagram

```mermaid
flowchart TD
    Start(["User opens UI"])
    Choose{"Select operation"}
    Confirm{"Administrative?"}
    Elevate["Request elevation"]
    Execute["Call Management"]
    Success{"Succeeded?"}
    Update["Update StatusText"]
    Error["Show error"]
    End(["Wait"])

    Start --> Choose --> Confirm
    Confirm -->|Yes| Elevate --> Execute
    Confirm -->|No| Execute
    Execute --> Success
    Success -->|Yes| Update --> End
    Success -->|No| Error --> End
```

## Permissions

Integrity and backup may work without elevation when database ACL permits read/write.
Task, service, DNS, firewall, hosts and protected reset operations require elevation.
