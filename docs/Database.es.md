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
5. restauración de la copia más reciente que supera la comprobación de integridad (si está
   dañada se prueban las anteriores), verificada antes de tocar la base dañada;
6. recreación vacía como último recurso.

El historial que muestra la UI se lee con una conexión de solo lectura: consultarlo nunca crea
copias, no aplica migraciones ni modifica la base del servicio. La exportación CSV contiene todas
las filas que cumplen los filtros, sin el límite de 500 filas de la paginación.

## Migraciones SQL

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Los scripts están embebidos en Tracking y excluidos de Cobertura/SAST C#. Cada script aplicado
se registra en la tabla `schema_migrations` (versión, nombre y fecha UTC); al iniciar solo se
ejecutan los scripts cuya versión aún no está registrada. Una nueva migración se añade con un
archivo `NNN_descripcion.sql`.
