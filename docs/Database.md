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

Il servizio di recupero esegue l'integrity check, le migrazioni, il backup, il ripristino
e la ricreazione di un database vuoto come ultima opzione.

## Script SQL versionati

Lo schema non è definito esclusivamente nel codice C#. Gli script sono conservati in:

```text
database/migrations/
  001_initial_schema.sql
  002_indexes.sql
```

Gli script sono inclusi nel progetto Tracking e nell'eseguibile single-file.
`Tracking.SchemaVersion` identifica la versione attesa; il valore corrente è 2.

Gli script SQL sono esclusi da:

- test Cobertura;
- analisi SAST basata sul progetto test;
- compilazione C#.
