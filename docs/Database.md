# Database

**Lingue:** [English](Database.en.md) | [Español](Database.es.md) | [Français](Database.fr.md) | Italiano

Il database SQLite viene creato automaticamente all'avvio.

Percorso:

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

Backup:

```text
C:\ProgramData\ParentalControl\backups
```

La recovery esegue integrity check, migrazioni, backup, restore e ricreazione vuota.

## Script SQL versionati

Lo schema non e definito esclusivamente in codice C#. Gli script sono mantenuti in:

```text
database/migrations/
  001_initial_schema.sql
  002_indexes.sql
```

Gli script sono embedded nel progetto Tracking e nel single-file eseguibile.
`Tracking.SchemaVersion` identifica la versione attesa; il valore corrente e 2.

Gli script SQL sono esclusi da:

- test Cobertura;
- analisi SAST basata sul progetto test;
- compilazione C#.
