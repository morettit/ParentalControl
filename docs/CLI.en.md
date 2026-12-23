# CLI

**Languages:** English | [Español](CLI.es.md) | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Table of contents

- [Overview](#overview)
- [Commands](#commands)
- [Protection commands](#protection-commands)
- [Task and service commands](#task-and-service-commands)
- [Database commands](#database-commands)
- [Saving the settings](#saving-the-settings)
- [Linux](#linux)
- [macOS (preview)](#macos-preview)
- [Output and exit codes](#output-and-exit-codes)
- [Examples](#examples)

## Overview

The CLI uses the same core as the full UI package and exits after completing a command. It
also runs on [Linux](#linux) and, as a preview, on [macOS](#macos-preview).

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

## Linux

Since version 2.1.0 every [release](../README.en.md#download) publishes the CLI for Ubuntu 22.04
and later, Debian 13 and Fedora 43 and later, on x64 and arm64. The files of 2.1.0:

| Contents | x64 | arm64 |
|---|---|---|
| Archive with the executable, the SQLite library, the settings and the license | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz) | [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) |
| Package for Ubuntu and Debian | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb) | [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) |
| Package for Fedora | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm) | [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) |

The package installs the program in `/opt/parentalcontrol`, the `parentalcontrol` command, the
systemd unit and the settings in `/etc/parentalcontrol/appsettings.json`, but it does not turn the
protection on: as on Windows, the parents do.

```bash
sudo apt install ./parentalcontrol-cli_2.1.0-1_amd64.deb    # Ubuntu and Debian
sudo dnf install ./parentalcontrol-cli-2.1.0-1.x86_64.rpm   # Fedora
sudo parentalcontrol --install-service
```

The packages are not signed: check them with
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt)
and with the attestations of the release
([Download](../README.en.md#download)). Fedora 45, which checks the signatures of RPM packages,
installs them with `dnf` with a warning that it skipped the OpenPGP checks, while `rpm -i` refuses
them.

From the archive, unpacked without privileges:

```bash
tar -xzf ParentalControl-CLI-v2.1.0-linux-x64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-linux-x64/ParentalControl --install-service
```

`--install-service`, like `--install-task`, which does the same on Linux:

1. copies the program to `/opt/parentalcontrol`, which only root can write, and the settings to
   `/etc/parentalcontrol` when they are missing, readable by everyone (`0644`); installed from the
   archive, it adds the `parentalcontrol` command to `/usr/local/bin`;
2. registers and starts the `parentalcontrol.service` unit, which starts with the computer and
   again when it stops;
3. loads the `inet parentalcontrol` table of nftables: the DNS requests (port 53) of every account
   but root go to the filter, listening on `127.0.0.1:5300` (`Tracking.DnsPort`), and DNS over TLS
   (port 853) is refused; the service loads the table again at every start;
4. turns off the secure DNS of the browsers through their system policies: Chrome, Chromium, also
   as a snap, Edge, Brave, Vivaldi and Firefox, also as a Flatpak; Opera and the Chromium browsers
   of Flatpak have no such policies, and `status.json` lists them;
5. checks that the filter answers within 30 seconds; otherwise it exits with code `1` and names
   the log to read.

`--uninstall-service` (or `--uninstall-task`) stops and disables the unit and removes the table of
nftables, the browser policies and the lines of `/etc/hosts`: the program, the command, the
settings and the history stay. Removing the package runs `--uninstall-service` first:
`sudo apt remove parentalcontrol-cli` keeps the settings and the history,
`sudo apt purge parentalcontrol-cli` deletes them with the downloaded lists and
`sudo dnf remove parentalcontrol-cli` keeps the history and sets the changed settings aside as
`appsettings.json.rpmsave`. An update of the package keeps the settings and restarts a running
protection with the new program.

| What | Where |
|---|---|
| Program | `/opt/parentalcontrol/ParentalControl` |
| Settings | `/etc/parentalcontrol/appsettings.json` |
| Status, history and backups | `/var/lib/parentalcontrol` |
| Downloaded lists | `/var/cache/parentalcontrol/lists` |
| Log | `journalctl -u parentalcontrol.service` |

The other commands work as on Windows, with `sudo` instead of an administrator terminal: the
history and the settings belong to root. `--repair-db` and `--reset-db` stop the protection for
the time of the operation and then start it again.

PowerShell 7 builds the same files locally: the script downloads nfpm, checks its SHA-256 and
writes them to `release/linux-x64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime linux-x64   # or linux-arm64
```

## macOS (preview)

Since version 2.1.0 every [release](../README.en.md#download) publishes a preview of the CLI for
macOS 15 and later, on Apple silicon (arm64) and Intel (x64) Macs: the archive with the
executable, the SQLite library, the settings and the license, for 2.1.0
[`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz)
for Apple silicon Macs and
[`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz)
for Intel ones. The program and the library have an ad hoc signature, without a
certificate, as Apple silicon requires of every program, but Apple has not notarized them: an
archive downloaded with a browser is quarantined and macOS can block the program extracted from
it. An archive downloaded with `curl` is not quarantined:

```bash
curl -LO https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
tar -xzf ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-macos-arm64/ParentalControl --install-service
```

Downloaded with a browser, the archive must leave the quarantine first:
`xattr -d com.apple.quarantine ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`. This is a preview:
the automatic tests run on the virtual Macs of GitHub with macOS 15 and 26, on the Intel ones at
every change and on the Apple silicon ones every night and at every release, not yet on a real
Mac; if you try it, tell us how it went with the
[macOS test](https://github.com/morettit/ParentalControl/issues/new?template=macos.yml) form.

`--install-service`, like `--install-task`, which does the same on macOS:

1. copies the program and the SQLite library to `/Library/Application Support/ParentalControl`,
   where only root can write, and the settings if they are missing, readable by everyone
   (`0644`); it adds the `parentalcontrol` command to `/usr/local/bin`;
2. registers and starts the launchd daemon `io.github.morettit.parentalcontrol`, which starts with
   the computer and again if it stops;
3. notes the DNS servers of every network service, disabled ones included, and replaces them with
   `127.0.0.1`: the filter listens on port 53 (`Tracking.DnsPort`), the only one macOS can use;
   the daemon checks again every minute, for services added later, such as an iPhone or a USB
   adapter, and for those changed by hand. Unlike on Linux, DNS over TLS is not refused: the
   `bypass` category blocks the names of the known services;
4. turns off the secure DNS of Firefox through its system preferences and prepares the
   `ParentalControl-Browsers.mobileconfig` profile, which turns it off in Chrome, Edge, Chromium,
   Brave and Vivaldi. macOS does not let a program install a profile: a parent opens it with
   `open "/Library/Application Support/ParentalControl/ParentalControl-Browsers.mobileconfig"` and
   approves it once in System Settings > General > Device Management; until then, `status.json`
   lists these browsers among the unmanaged ones, with Opera;
5. checks that the filter answers within 30 seconds; otherwise it exits with code `1` and names
   the log to read.

Only the account in front of the screen counts: with fast user switching the other accounts stay
signed in, in the background, and do not count, so `AnySession` works as `ActiveSession`.

`--uninstall-service` (or `--uninstall-task`) stops and removes the daemon, gives every network
service its DNS servers back, or those of DHCP, restores the preferences of Firefox and removes
the prepared profile and the entries of `/etc/hosts`: the program, the command, the settings and
the history stay. An approved profile stays until a parent removes it in System Settings >
General > Device Management, as the command reminds.

| What | Where |
|---|---|
| Program, settings and status | `/Library/Application Support/ParentalControl` |
| History and backups, reserved to root and the admin group | `data` and `backups` in the same folder |
| Downloaded lists | `lists` in the same folder |
| Daemon | `/Library/LaunchDaemons/io.github.morettit.parentalcontrol.plist` |
| Log | `/Library/Logs/ParentalControl/service.log`, which the daemon rotates itself (five files of 1 MB); `output.log` keeps the errors of the start |

The other commands work as on Linux, with `sudo`. `--repair-db` and `--reset-db` stop the
protection for the time of the operation and then start it again.

PowerShell 7 builds the same archive locally on a Mac, because `codesign` signs the program and the
library: the script writes it to `release/osx-arm64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime osx-arm64   # or osx-x64
```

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
