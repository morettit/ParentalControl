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
5. latest valid backup restore;
6. empty database recreation as final fallback.

## SQL migrations

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Scripts are embedded in the Tracking assembly and excluded from C# coverage/SAST source
evaluation. `Tracking.SchemaVersion` currently expects version 2.
