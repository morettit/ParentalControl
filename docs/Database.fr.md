# Base de données

**Langues :** [English](Database.en.md) | [Español](Database.es.md) | Français | [Italiano](Database.md)

## Emplacement

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

## Sauvegardes

```text
C:\ProgramData\ParentalControl\backups
```

## Récupération

Le service de récupération effectue:

1. contrôle d'intégrité;
2. création du schéma;
3. migrations SQL versionnées;
4. sauvegarde cohérente;
5. restauration du dernier backup valide;
6. recréation vide en dernier recours.

## Migrations SQL

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Les scripts sont embarqués dans Tracking et exclus de Cobertura/SAST C#. La version
actuelle de `Tracking.SchemaVersion` est 2.
