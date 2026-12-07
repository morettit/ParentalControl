# Base de datos

**Idiomas:** [English](Database.en.md) | Español | [Français](Database.fr.md) | [Italiano](Database.md)

## Ubicación

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

## Copias

```text
C:\ProgramData\ParentalControl\backups
```

## Recuperación

El servicio de recuperación ejecuta:

1. comprobación de integridad;
2. creación del esquema;
3. migraciones SQL versionadas;
4. copia consistente;
5. restauración del backup válido más reciente;
6. recreación vacía como último recurso.

## Migraciones SQL

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Los scripts están embebidos en Tracking y excluidos de Cobertura/SAST C#. La versión actual
de `Tracking.SchemaVersion` es 2.
