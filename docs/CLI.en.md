# CLI

**Languages:** English | [Español](CLI.es.md) | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Table of contents

- [Overview](#overview)
- [Commands](#commands)
- [Protection commands](#protection-commands)
- [Task and service commands](#task-and-service-commands)
- [Database commands](#database-commands)
- [Saving the settings](#saving-the-settings)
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
| `--integrity-check` | Checks the database integrity | No |
| `--backup-db` | Creates a database backup | Administrator |
| `--repair-db` | Repairs the database or restores it from a backup | Administrator |
| `--reset-db --yes` | Empties the history by recreating the database | Administrator |
| `--save-settings <file> --expected-sha256 <hash>` | Replaces the settings with a checked file | Administrator |
| `--install-task` | Creates the startup task | Administrator |
| `--uninstall-task` | Removes the startup task and undoes the browser policies | Administrator |
| `--install-service` | Installs the Windows service | Administrator |
| `--uninstall-service` | Removes the Windows service and undoes the browser policies | Administrator |

## Protection commands

`--block-now` downloads or uses cached blocklists, normalizes domains, updates hosts and prints
the number of blocked domains. A source that cannot be downloaded and has no cached copy is
skipped, so the other categories are still applied. With accounts exempt from the filter, the
hosts file receives only the categories blocked for everyone, and when there are none the managed
entries are removed: the hosts file applies to every account, while the installed protection
blocks the other categories ([filtered users](../README.en.md#filtered-users)). Without elevation
it exits with code `5`.
`--unblock-now` removes only application-managed hosts entries.

The CLI reads `appsettings.json` next to the executable; missing keys keep the defaults embedded
in the executable.

## Task and service commands

The startup task runs as SYSTEM and starts at boot.
The service command registers or removes the automatic Windows service.
Both installation commands first copy the application to `C:\Program Files\ParentalControl`.
From a multi-file build they copy the executable's folder, without the files the protection
writes while it runs. From the single-file executables of a [release](../README.en.md#download)
they copy only the executable, installed as `ParentalControl.exe`, and the release files next to
it: the interface, the texts and an `appsettings.json` with the `ParentalControl` section. Other
files in the same folder, such as Downloads, stay where they are.
The UI turns the protection on by running `--install-task` and turns it off with
`--uninstall-service` when it is installed as a service, otherwise with `--uninstall-task`, always
with a UAC elevation prompt.

The removal commands wait for the protection to end, reset the DNS of the network adapters, remove
the firewall rules and undo the browser policies set in filtered accounts, restoring the previous
values and permissions ([Encrypted DNS and VPNs](../README.en.md#encrypted-dns-and-vpns)): the profile of a
signed-out account is loaded for the time of the cleanup. They print the number of accounts cleaned
and list by SID those whose profile could not be changed: their policies stay under
`HKEY_USERS\<SID>\Software\Policies` and in `browser-policies.json`, so that a later removal can
try again.

The task and the service read `C:\Program Files\ParentalControl\appsettings.json` again within a
few seconds of every save: there is no need to reinstall or restart them, except to change
`Tracking.DnsPort`. Reinstalling updates the application but keeps the existing settings file: to
move to a new version, remove the protection and install it with the new executable, or turn it
off and on again from the new interface.

Next to the settings file the task or the service writes `status.json`: when they read the
settings, when they finished applying them, when they updated the lists, how many domains they
block and in which accounts the browser policies are in force. The UI uses it to confirm that a
save is in effect. The file is informational only: a write error never stops the protection and
reinstalls do not copy it. In the same folder `browser-policies.json` records what the protection
changed in the account profiles, so that it can be undone; reinstalls keep this file too.

## Database commands

The commands act on the database set by `Tracking.DatabasePath` in the `appsettings.json` next to
the executable; their behaviour is described in [Database.en.md](Database.en.md#maintenance).

- `--integrity-check` runs `PRAGMA integrity_check` read-only and prints `Database integrity: OK`
  (code `0`) or `Database integrity: INVALID` (code `1`). It creates an empty database when none
  exists.
- `--backup-db` creates a consistent copy with `SqliteConnection.BackupDatabase` in
  `Tracking.BackupDirectory`, keeps the newest `Tracking.BackupCount` backups and prints the path
  of the copy.
- `--repair-db` creates the database when it is missing; when it is intact it only applies missing
  migrations; when it is damaged it restores the newest intact backup, trying older ones if
  needed, or otherwise recreates it empty. It prints which recovery was applied.
- `--reset-db --yes` creates a backup if the database is intact, then deletes the database, `-wal`
  and `-shm` and recreates it empty. Without `--yes` it exits with code `2` and touches nothing.

With the default paths the database files belong to the protection (SYSTEM): rotating backups,
applying migrations and restoring, recreating or deleting the database need an elevated terminal.
Integrity check, backup and repair of an intact database also work while the protection runs;
restore and reset instead fail as long as the protection keeps the database open. On errors
(database in use or missing permissions) the command prints the reason on stderr, suggests stopping
the service or task and retrying from an elevated terminal, and exits with code `1` instead of
crashing.

## Saving the settings

`--save-settings <file> --expected-sha256 <hash>` replaces the settings that the CLI reads with the
content of `<file>`. It serves the interfaces that cannot write the installed settings: on Linux
and macOS they belong to root, and the interface will start the CLI asking for the password of an
administrator. Before writing, the command:

1. exits with code `5` without administrator privileges (root on Linux and macOS);
2. rejects a symbolic link and a file larger than 1 MiB;
3. checks that the file is valid JSON, with the `ParentalControl` object and values of the
   expected types, as the protection reads them: otherwise it exits with code `2`;
4. compares the SHA-256 of the current settings with `<hash>`, empty when the file does not exist:
   if they changed after the interface read them, it exits with code `3` and writes nothing.

It then saves like the interface does: a backup copy named with date and time (the ten newest are
kept) and an atomic replacement of the file, readable by every user (`0644`) on Linux and macOS.
The messages never quote the content of the received file. The running protection applies the new
settings within a few seconds.

## Output and exit codes

- `0`: success;
- `1`: operation failed;
- `2`: missing confirmation or invalid input;
- `3`: settings changed after they were read (`--save-settings`);
- `5`: administrator privilege required.

## Examples

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
