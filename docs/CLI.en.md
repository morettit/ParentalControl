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

`--block-now` downloads or uses cached blocklists, normalizes domains and updates hosts.
`--unblock-now` removes only application-managed hosts entries.

## Task and service commands

The startup task runs as SYSTEM and starts at boot.
The service command registers or removes the automatic Windows service.

## Database commands

`--integrity-check` executes `PRAGMA integrity_check`.
`--backup-db` uses `SqliteConnection.BackupDatabase`.
`--repair-db` tries schema repair, latest valid backup, then empty recreation.
`--reset-db --yes` requires explicit confirmation and retains the backup policy.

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
