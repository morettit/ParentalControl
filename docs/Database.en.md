# Database

**Languages:** English | [Español](Database.es.md) | [Français](Database.fr.md) | [Italiano](Database.md)

## Location

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

## Backups

```text
C:\ProgramData\ParentalControl\backups
```

## Recovery

The recovery service performs:

1. integrity check;
2. missing schema creation;
3. versioned SQL migrations;
4. consistent backup;
5. restore of the newest backup that passes the integrity check (older backups are tried
   when newer ones are damaged), verified before the damaged database is touched;
6. empty database recreation as final fallback.

The history shown by the UI is read through a read-only connection: browsing it never creates
backups, applies migrations or modifies the service database. The CSV export contains every row
matching the filters, without the 500-row page limit.

## SQL migrations

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Scripts are embedded in the Tracking assembly and excluded from C# coverage/SAST source
evaluation. Every applied script is recorded in the `schema_migrations` table (version, name and
UTC date); at startup only scripts whose version is not recorded yet are executed. Add a new
migration as a `NNN_description.sql` file.
