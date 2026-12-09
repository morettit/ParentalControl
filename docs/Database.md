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

Il ripristino verifica l'integrità di ogni backup prima di toccare il database danneggiato:
viene usato il backup valido più recente e, se è corrotto, quelli precedenti. Solo se nessun
backup è valido il database viene ricreato vuoto.

La cronologia mostrata dalla UI viene letta in sola lettura: la consultazione non crea backup,
non applica migrazioni e non modifica il database del servizio. L'esportazione CSV contiene
tutte le righe che corrispondono ai filtri, senza il limite di 500 righe della paginazione.

## Script SQL versionati

Lo schema non è definito esclusivamente nel codice C#. Gli script sono conservati in:

```text
database/migrations/
  001_initial_schema.sql
  002_indexes.sql
```

Gli script sono inclusi nel progetto Tracking e nell'eseguibile single-file.
Ogni script applicato viene registrato nella tabella `schema_migrations` (versione, nome e
data UTC); all'avvio vengono eseguiti solo gli script con un numero di versione non ancora
registrato. Una nuova migrazione si aggiunge con un file `NNN_descrizione.sql`.

Gli script SQL sono esclusi da:

- test Cobertura;
- analisi SAST basata sul progetto test;
- compilazione C#.
