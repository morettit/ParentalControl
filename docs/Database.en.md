# Database

**Languages:** English | [Español](Database.es.md) | [Français](Database.fr.md) | [Italiano](Database.md)

## Contents

- [Overview](#overview)
- [What is recorded](#what-is-recorded)
- [Settings](#settings)
- [Schema](#schema)
- [Writes](#writes)
- [Retention](#retention)
- [Opening and recovery](#opening-and-recovery)
- [Backups](#backups)
- [Reading from the interface](#reading-from-the-interface)
- [Maintenance](#maintenance)
- [Permissions](#permissions)
- [SQL migrations](#sql-migrations)

## Overview

The block history is a local SQLite database: no database server is needed.

| Item | Default path |
|---|---|
| Database | `C:\ProgramData\ParentalControl\data\tracking.db` |
| SQLite working files | `tracking.db-wal` and `tracking.db-shm`, next to the database |
| Backups | `C:\ProgramData\ParentalControl\backups\tracking-*.db` |

- The protection (startup task or service, running as SYSTEM) is the only writer of events: it
  opens the database at startup and keeps it open while it runs.
- The interface reads the history through read-only connections.
- Integrity check, backup, repair and deletion run from the interface or the CLI.

The database uses the WAL journal with `synchronous=NORMAL`: a committed transaction survives a
program crash, while a power loss or an operating system crash can lose the last transactions
without damaging the database.

## What is recorded

For every DNS request blocked by the local DNS filter, the UTC date and time, the requested name,
the category and the Windows user who was using the computer (account SID and name) are stored.
Allowed requests are not stored, and the database holds no program, IP address or full page
address.

- Every blocked request is one row: opening a site can produce several (for example `A`, `AAAA`
  and `HTTPS` requests, or retries). Counts are DNS requests, not visits.
- Windows keeps block answers in its cache for a short time: requests repeated during that time do
  not reach the filter and are not recorded.
- With `UpdateHostsFile` on (the default) blocked domains are also written to the `hosts` file and
  Windows resolves them from there without querying the DNS server
  ([Windows DNS client](https://learn.microsoft.com/troubleshoot/windows-client/networking/troubleshoot-dns-client-resolution-issues)):
  those blocks happen but are not recorded. The filter records the requests that reach it, for
  example subdomains not listed in the `hosts` file. With exempt accounts the `hosts` file holds
  only the categories blocked for everyone ([filtered users](../README.en.md#filtered-users)), so
  the blocks of the other categories all go through the filter and are recorded.
- Windows does not tell the DNS filter which account sent a request: the user of the session that
  is active when the block happens is recorded, preferring the console. With fast user switching, a
  request from a program left open in the background session of another account is attributed to
  the person using the computer. With nobody signed in the user stays empty, as in the blocks
  recorded before migration `003`.
- With `Tracking.Enabled = false` the filter keeps blocking but records nothing.
- The `NXDOMAIN` answer to `use-application-dns.net`, with which the protection stops Firefox from
  turning on encrypted DNS by itself, is not a block and is not recorded.
- If the database cannot be opened, the protection keeps blocking without recording, logs the
  error and retries after 15 minutes, or at once when the path changes.

## Settings

The keys are in `ParentalControl` > `Tracking` of `appsettings.json`, which after installation is
`C:\Program Files\ParentalControl\appsettings.json`.

| Key | Default | Effect |
|---|---|---|
| `Enabled` | `true` | Records blocks; with `false` the database is closed |
| `DatabasePath` | `C:\ProgramData\ParentalControl\data\tracking.db` | Database file |
| `BackupDirectory` | `C:\ProgramData\ParentalControl\backups` | Backup folder |
| `BackupCount` | `7` | Backups to keep (at least 1; 1 to 365 in the interface) |
| `FlushIntervalSeconds` | `30` | Write interval, limited to 5–3600 seconds |
| `RetentionMaintenanceIntervalHours` | `24` | Retention interval, at least 1 hour |

The default paths are built into the executable and do not appear in `appsettings.json` until
they are changed.

The database path and the backup folder and count can also be changed from **Settings > Advanced**
in the interface, which accepts only absolute paths; the intervals only in the file. Changes apply
without restarting the protection. When the path, the backup folder or the backup count changes,
the protection writes the queued events, closes the database and opens the new one as at startup
(see [Opening and recovery](#opening-and-recovery)). Data is not moved: the previous database stays
where it was.

## Schema

### `blocked_attempts`

Blocked requests of the last 30 days.

| Column | Type | Constraints | Content |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY AUTOINCREMENT | Internal identifier |
| `timestamp_utc` | TEXT | NOT NULL | Time of the block in UTC, ISO 8601 (`2026-12-10T19:37:09.9097140Z`) |
| `domain` | TEXT | NOT NULL | Requested name, lowercase, without trailing dot or `*.` prefix |
| `category` | TEXT | NOT NULL | Key of the category that blocks the domain |
| `source` | TEXT | NOT NULL | Always `hosts-blocklist` |
| `blocked` | INTEGER | NOT NULL, `CHECK (blocked IN (0,1))` | Always `1` |
| `user_sid` | TEXT | NOT NULL, default `''` | SID of the user who was using the computer, empty when nobody was signed in |
| `user_name` | TEXT | NOT NULL, default `''` | Account name at the time of the block |

Indexes: `ix_blocked_attempts_timestamp(timestamp_utc)`, `ix_blocked_attempts_domain(domain)` and
`ix_blocked_attempts_user(user_sid, timestamp_utc)`.

`category` holds the fixed key of a predefined category (`adult`, `gambling`, `malware`,
`fakenews`, `bypass`, `social`, `tracking`), `configured` for sites added by hand, or the name of a custom
category; the interface shows the translated name. `source` and `blocked` belong to the original
schema: the protection always writes `hosts-blocklist` and `1`, and the interface reads only rows
with `blocked = 1`. The interface filters users by `user_sid` and shows the latest `user_name` of
each SID, so a renamed account appears with its current name.

### `domain_daily_aggregates`

Daily counts per domain of requests older than 30 days, kept until the day is more than 90 days
old.

| Column | Type | Constraints | Content |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | UTC day, `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Requested name |
| `category` | TEXT | NOT NULL | Category key |
| `access_count` | INTEGER | NOT NULL | Blocked requests on that day |

Primary key `(day_utc, domain, category)`; index `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Monthly counts per category of requests older than 30 days, kept for about one year.

| Column | Type | Constraints | Content |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | UTC month, `YYYY-MM` |
| `category` | TEXT | NOT NULL | Category key |
| `access_count` | INTEGER | NOT NULL | Blocked requests in that month |

Primary key `(month_utc, category)`; index `ix_category_monthly_aggregates_month(month_utc)`.

### `schema_migrations`

The applied migrations (see [SQL migrations](#sql-migrations)).

| Column | Type | Constraints | Content |
|---|---|---|---|
| `version` | INTEGER | PRIMARY KEY | Migration number |
| `name` | TEXT | NOT NULL | File name, for example `002_indexes.sql` |
| `applied_utc` | TEXT | NOT NULL | Application time in UTC, ISO 8601 |

The aggregates are not shown by the interface or the CLI: they keep statistics after requests are
deleted, without distinguishing users, and can be queried with any SQLite client, opening the
database read-only:

```powershell
sqlite3 -readonly "C:\ProgramData\ParentalControl\data\tracking.db" `
  "SELECT month_utc, category, access_count FROM category_monthly_aggregates ORDER BY month_utc;"
```

## Writes

1. The DNS filter answers the blocked request at once and puts the event in an in-memory queue (up
   to 100,000 events; when it is full the oldest are dropped).
2. Every `FlushIntervalSeconds` (30 seconds by default), on every settings save and when the
   protection stops, the queue is written to the database in transactions of at most 1,000 rows.
3. If a write fails, the batch stays queued and is retried on the next cycle.

If the process is killed abruptly, the events not yet written are lost: at most those of the last
interval.

## Retention

Retention runs as soon as the protection opens the database and then every
`RetentionMaintenanceIntervalHours` (24 hours by default). In a single transaction:

1. requests older than 30 days are summed by UTC day, domain and category into
   `domain_daily_aggregates` and by UTC month and category into `category_monthly_aggregates`;
2. the same requests are deleted from `blocked_attempts`;
3. daily aggregates of days older than 90 days and monthly aggregates of months before the month
   of 365 days ago are deleted.

The interface history reads only `blocked_attempts`, so it covers roughly the last 30 days, even
when a wider custom period is chosen.

## Opening and recovery

When the protection opens the database, at startup or after a path change:

```mermaid
flowchart TD
    Open(["Database opened"])
    Exists{"Does the file exist?"}
    Check{"Does PRAGMA integrity_check\nreturn ok?"}
    Create["Create the database\nwith the migrations"]
    Migrate["Apply missing\nmigrations"]
    Backup["Create a backup\nand rotate"]
    HasBackup{"Is there an intact\nbackup?"}
    Restore["Delete database, -wal and -shm\ncopy the newest intact backup\napply the migrations"]
    Recreate["Delete database, -wal and -shm\nrecreate an empty database"]
    Ready(["Database ready"])

    Open --> Exists
    Exists -->|No| Create --> Backup
    Exists -->|Yes| Check
    Check -->|Yes| Migrate --> Backup --> Ready
    Check -->|No| HasBackup
    HasBackup -->|Yes| Restore --> Ready
    HasBackup -->|No| Recreate --> Ready
```

- Every backup is verified before the damaged database is touched: the newest comes first and, if
  it is damaged or cannot be copied, the previous one is tried. After the copy the database is
  verified again.
- The damaged database is deleted, not kept: to analyse it, copy it elsewhere before starting the
  protection or running a repair.
- No new backup is created after a restore or a recreation.

## Backups

Backups are full copies made with the SQLite backup API, consistent even while the protection
writes. The name is `tracking-<YYYYMMDD-hhmmss in UTC>-<identifier>.db`.

A backup is created:

- every time the protection opens the database, if the database is new or intact;
- with **Create backup** in the interface or `--backup-db` from the CLI;
- before **Delete history** or `--reset-db --yes`, if the database is intact.

After every backup the newest `BackupCount` `tracking-*.db` files, by modification date, are kept;
other files in the folder are not touched. With 7 backups and one start a day about 7 days of copies
remain, but every protection restart or path change creates a new one.

Automatic restore happens only when the database is damaged. To go back to a backup on purpose,
from an administrator terminal:

1. stop the protection: `sc.exe stop ParentalControl` for the service or
   `schtasks.exe /End /TN "ParentalControl Startup"` for the task;
2. replace `tracking.db` with a copy of the backup and delete `tracking.db-wal` and
   `tracking.db-shm`, which belong to the replaced database;
3. start the protection again: `sc.exe start ParentalControl` or
   `schtasks.exe /Run /TN "ParentalControl Startup"`.

While the protection is stopped, sites are not resolved, because the network adapters use the
local filter as DNS.

## Reading from the interface

The overview and the history open a read-only connection for every request, even while the
protection writes. They do not create the database when it is missing (the history is empty), apply
migrations or create backups. History pages hold 25 rows; the CSV export contains every row
matching the filters, with the UTC time in ISO 8601 format and the user name. A database the
protection has not upgraded to migration `003` yet, for example with `Tracking.Enabled = false`,
can still be read: its blocks have no user.

## Maintenance

| Interface | CLI | Effect |
|---|---|---|
| **Check integrity** | `--integrity-check` | Runs `PRAGMA integrity_check` read-only; creates an empty database when it does not exist |
| **Create backup** | `--backup-db` | Creates a backup and rotates the backups |
| **Repair** | `--repair-db` | Missing database: creates it. Intact: applies only missing migrations. Damaged: restores the newest intact backup or, if there is none, recreates it empty |
| **Delete history** | `--reset-db --yes` | Creates a backup if the database is intact, deletes database, `-wal` and `-shm` and recreates it empty |

The operations run in the process that starts them (interface or CLI), with the permissions of
whoever starts them. Integrity check, backup and repair of an intact database also work while the
protection runs. Restore and deletion instead must replace the files the protection keeps open:
while the protection runs they fail with a file-in-use error and the database stays unchanged (the
backup made before the deletion remains). Run them with the protection stopped, as in the manual
restore described in [Backups](#backups). CLI messages and exit codes are in
[CLI.en.md](CLI.en.md#database-commands).

## Permissions

The protection runs as SYSTEM and creates folders and files in `C:\ProgramData\ParentalControl`,
which inherit the default permissions of `C:\ProgramData`: standard users can read the files and
create new ones in the folders, but cannot modify or delete those created by the protection.
As a consequence:

- the history, including the user of each block, can be read by every user of the computer;
- reading the history and checking its integrity need no elevation;
- an administrator (the interface restarted as administrator or an elevated terminal) is needed
  for everything that modifies or deletes files of the protection: backup rotation (without
  elevation **Create backup** creates the copy but ends with an error), the migrations, restore and
  recreation run by **Repair**, and **Delete history**.

### Linux and macOS

| Item | Linux | macOS |
|---|---|---|
| Database | `/var/lib/parentalcontrol/data/tracking.db` | `/Library/Application Support/ParentalControl/data/tracking.db` |
| Backups | `/var/lib/parentalcontrol/backups` | `/Library/Application Support/ParentalControl/backups` |

The protection runs as root and only root and the group of the administrators can read the
history, which is more private than on Windows:

- on Linux the installation (`--install-service`) gives the `data` and `backups` folders to the
  `sudo` group (Debian, Ubuntu) or `wheel` (Fedora), with permissions `2750`: the files the
  protection creates in them, with permissions `0640`, take the same group. A history moved
  elsewhere keeps the permissions of its folder;
- on macOS the folders inherit the `admin` group and the protection creates its files with
  `Umask` 027;
- the other accounts, such as those of the children, cannot open the history.

The interface reads the history without becoming root. With the protection stopped SQLite deletes
`tracking.db-wal` and `tracking.db-shm`, which an administrator cannot create again in the folder:
the interface then opens the database as immutable, which is safe because nobody writes it. Check,
backup, repair and deletion from the interface instead start the CLI as administrator, after the
authentication ([interface of Linux and macOS](UI.en.md#linux-and-macos)); repair and deletion
stop the protection and start it again.

## SQL migrations

The schema is defined by versioned SQL scripts, not by C# code:

```text
database/migrations/
  001_initial_schema.sql          tables
  002_indexes.sql                 indexes
  003_blocked_attempts_user.sql   user of the blocked requests
```

- The scripts are embedded as resources in `ParentalControl.Tracking`, hence in the published
  executable: the project automatically includes every `database/migrations/*.sql`.
- On opening, the scripts whose number is not yet recorded in `schema_migrations` are applied in
  version order. Each script runs in one transaction together with its bookkeeping row, so it is
  applied entirely or not at all.
- A new migration is a new `NNN_description.sql` file with the next number. A script already
  shipped must not be changed: databases that applied it do not run it again.
- Scripts are split into statements on the `;` character, which may therefore appear only as a
  terminator: no triggers with `BEGIN ... END;` and no `;` inside strings.
- The scripts live outside `src/`, as a SAST test verifies: they are outside coverage and the SAST
  checks of the C# code.
