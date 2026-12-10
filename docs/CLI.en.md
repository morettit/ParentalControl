# CLI

**Languages:** English | [Español](CLI.es.md) | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Table of contents

- [Overview](#overview)
- [Commands](#commands)
- [Protection commands](#protection-commands)
- [Task and service commands](#task-and-service-commands)
- [Database commands](#database-commands)
- [Output and exit codes](#output-and-exit-codes)
- [Examples](#examples)

## Overview

The CLI uses the same core as the full UI package and exits after completing a command.

## Commands

| Command | Description | Elevation |
|---|---|---|
| `--help` | Lists commands | No |
| `--status` | Shows protection and database status | No |
| `--block-now` | Applies configured blocklists | Administrator |
| `--unblock-now` | Removes managed blocks | Administrator |
| `--integrity-check` | Runs SQLite integrity check | No |
| `--backup-db` | Creates SQLite backup | No |
| `--repair-db` | Repairs or restores SQLite backup | No |
| `--reset-db --yes` | Recreates SQLite after explicit confirmation | No |
| `--install-task` | Creates the startup task | Administrator |
| `--uninstall-task` | Removes the startup task | Administrator |
| `--install-service` | Installs the Windows service | Administrator |
| `--uninstall-service` | Removes the Windows service | Administrator |

## Protection commands

`--block-now` downloads or uses cached blocklists, normalizes domains, updates hosts and prints
the number of blocked domains. A source that cannot be downloaded and has no cached copy is
skipped, so the other categories are still applied. Without elevation it exits with code `5`.
`--unblock-now` removes only application-managed hosts entries.

The CLI reads `appsettings.json` next to the executable; missing keys keep the defaults embedded
in the executable.

## Task and service commands

The startup task runs as SYSTEM and starts at boot.
The service command registers or removes the automatic Windows service.
Both installation commands first copy the application to `C:\Program Files\ParentalControl`.
The UI turns the protection on by running `--install-task` and turns it off with
`--uninstall-service` when it is installed as a service, otherwise with `--uninstall-task`, always
with a UAC elevation prompt.

The task and the service read `C:\Program Files\ParentalControl\appsettings.json` again within a
few seconds of every save: there is no need to reinstall or restart them, except to change
`Tracking.DnsPort`. Reinstalling updates the application but keeps the existing settings file.

Next to the settings file the task or the service writes `status.json`: when they read the
settings, when they finished applying them, when they updated the lists and how many domains they
block. The UI uses it to confirm that a save is in effect. The file is informational only: a write
error never stops the protection and reinstalls do not copy it.

## Database commands

`--integrity-check` executes `PRAGMA integrity_check`.
`--backup-db` uses `SqliteConnection.BackupDatabase`.
`--repair-db` tries schema repair, the newest backup that passes the integrity check (older
ones when it is damaged), then empty recreation, and prints which recovery was applied.
`--reset-db --yes` requires explicit confirmation and retains the backup policy.

If the database is in use or not accessible (for example while the service is running), the
command prints the reason on stderr and exits with code `1` instead of crashing.

## Output and exit codes

- `0`: success;
- `1`: operation failed;
- `2`: missing confirmation or invalid input;
- `5`: administrator privilege required.

## Examples

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
