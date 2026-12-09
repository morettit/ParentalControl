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
5. restauration de la sauvegarde la plus récente qui passe le contrôle d'intégrité (les plus
   anciennes sont essayées si elle est endommagée), vérifiée avant de toucher la base endommagée;
6. recréation vide en dernier recours.

L'historique affiché par l'interface est lu via une connexion en lecture seule : sa consultation
ne crée jamais de sauvegarde, n'applique pas de migration et ne modifie pas la base du service.
L'export CSV contient toutes les lignes correspondant aux filtres, sans la limite de 500 lignes
de la pagination.

## Migrations SQL

```text
database/migrations/001_initial_schema.sql
database/migrations/002_indexes.sql
```

Les scripts sont embarqués dans Tracking et exclus de Cobertura/SAST C#. Chaque script appliqué
est enregistré dans la table `schema_migrations` (version, nom et date UTC) ; au démarrage,
seuls les scripts dont la version n'est pas encore enregistrée sont exécutés. Une nouvelle
migration s'ajoute avec un fichier `NNN_description.sql`.
