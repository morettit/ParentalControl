# Base de données

**Langues :** [English](Database.en.md) | [Español](Database.es.md) | Français | [Italiano](Database.md)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Ce qui est enregistré](#ce-qui-est-enregistré)
- [Paramètres](#paramètres)
- [Schéma](#schéma)
- [Écriture](#écriture)
- [Conservation](#conservation)
- [Ouverture et récupération](#ouverture-et-récupération)
- [Sauvegardes](#sauvegardes)
- [Lecture depuis l'interface](#lecture-depuis-linterface)
- [Maintenance](#maintenance)
- [Autorisations](#autorisations)
- [Migrations SQL](#migrations-sql)

## Vue d'ensemble

L'historique des blocages est une base SQLite locale : aucun serveur de base de données n'est
nécessaire.

| Élément | Chemin par défaut |
|---|---|
| Base de données | `C:\ProgramData\ParentalControl\data\tracking.db` |
| Fichiers de travail de SQLite | `tracking.db-wal` et `tracking.db-shm`, à côté de la base |
| Sauvegardes | `C:\ProgramData\ParentalControl\backups\tracking-*.db` |

- La protection (tâche de démarrage ou service, exécutée en tant que SYSTEM) est la seule à écrire
  les événements : elle ouvre la base au démarrage et la garde ouverte tant qu'elle s'exécute.
- L'interface lit l'historique avec des connexions en lecture seule.
- Vérification, sauvegarde, réparation et effacement se lancent depuis l'interface ou la CLI.

La base utilise le journal WAL avec `synchronous=NORMAL` : une transaction validée survit à un arrêt
brutal du programme, tandis qu'une coupure de courant ou un plantage du système d'exploitation
peuvent faire perdre les dernières transactions sans endommager la base.

## Ce qui est enregistré

Pour chaque requête DNS bloquée par le filtre DNS local, la date et l'heure UTC, le nom demandé, la
catégorie et l'utilisateur Windows qui utilisait l'ordinateur (SID et nom du compte) sont
enregistrés. Les requêtes autorisées ne sont pas enregistrées et la base ne contient ni programme,
ni adresse IP, ni adresse complète de page.

- Chaque requête bloquée est une ligne : ouvrir un site peut en produire plusieurs (par exemple des
  requêtes `A`, `AAAA` et `HTTPS`, ou des nouvelles tentatives). Les comptes sont des requêtes DNS,
  pas des visites.
- Windows garde brièvement les réponses de blocage dans son cache : les requêtes répétées pendant
  ce temps n'atteignent pas le filtre et ne sont pas enregistrées.
- Avec `UpdateHostsFile` activé (valeur par défaut), les domaines bloqués sont aussi écrits dans le
  fichier `hosts` et Windows les résout depuis ce fichier sans interroger le serveur DNS
  ([client DNS de Windows](https://learn.microsoft.com/troubleshoot/windows-client/networking/troubleshoot-dns-client-resolution-issues)) :
  ces blocages ont lieu mais ne sont pas enregistrés. Le filtre enregistre les requêtes qui lui
  parviennent, par exemple les sous-domaines absents du fichier `hosts`. Avec des comptes exemptés,
  le fichier `hosts` ne contient que les catégories bloquées pour tous
  ([utilisateurs filtrés](../README.fr.md#utilisateurs-filtrés)) : les blocages des autres
  catégories passent donc tous par le filtre et sont enregistrés.
- Windows n'indique pas au filtre DNS quel compte a envoyé la requête : c'est l'utilisateur de la
  session active au moment du blocage qui est enregistré, en privilégiant la console. Avec le
  changement rapide d'utilisateur, une requête d'un programme resté ouvert dans la session en
  arrière-plan d'un autre compte est attribuée à la personne qui utilise l'ordinateur. Sans
  personne de connecté, l'utilisateur reste vide, comme pour les blocages enregistrés avant la
  migration `003`.
- Avec `Tracking.Enabled = false`, le filtre continue de bloquer mais n'enregistre rien.
- La réponse `NXDOMAIN` au nom `use-application-dns.net`, par laquelle la protection empêche
  Firefox d'activer de lui-même le DNS chiffré, n'est pas un blocage et n'est pas enregistrée.
- Si la base ne peut pas être ouverte, la protection continue de bloquer sans enregistrer, écrit
  l'erreur dans le journal et réessaie au bout de 15 minutes, ou aussitôt si le chemin change.

## Paramètres

Les clés se trouvent dans `ParentalControl` > `Tracking` de `appsettings.json`, qui après
l'installation est `C:\Program Files\ParentalControl\appsettings.json`.

| Clé | Par défaut | Effet |
|---|---|---|
| `Enabled` | `true` | Enregistre les blocages ; avec `false`, la base est fermée |
| `DatabasePath` | `C:\ProgramData\ParentalControl\data\tracking.db` | Fichier de la base |
| `BackupDirectory` | `C:\ProgramData\ParentalControl\backups` | Dossier des sauvegardes |
| `BackupCount` | `7` | Sauvegardes conservées (au moins 1 ; de 1 à 365 dans l'interface) |
| `FlushIntervalSeconds` | `30` | Intervalle d'écriture, limité entre 5 et 3600 secondes |
| `RetentionMaintenanceIntervalHours` | `24` | Intervalle de la conservation, au moins 1 heure |

Les chemins par défaut sont intégrés à l'exécutable et n'apparaissent dans `appsettings.json`
qu'une fois modifiés.

Le chemin de la base ainsi que le dossier et le nombre de sauvegardes se modifient aussi dans
**Paramètres > Avancé** de l'interface, qui n'accepte que des chemins absolus ; les intervalles,
seulement dans le fichier. Les modifications s'appliquent sans redémarrer la protection. Si le
chemin, le dossier ou le nombre de sauvegardes change, la protection écrit les événements en
attente, ferme la base et ouvre la nouvelle comme au démarrage (voir
[Ouverture et récupération](#ouverture-et-récupération)). Les données ne sont pas déplacées :
l'ancienne base reste où elle était.

## Schéma

### `blocked_attempts`

Les requêtes bloquées des 30 derniers jours.

| Colonne | Type | Contraintes | Contenu |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY AUTOINCREMENT | Identifiant interne |
| `timestamp_utc` | TEXT | NOT NULL | Instant du blocage en UTC, ISO 8601 (`2026-12-10T19:37:09.9097140Z`) |
| `domain` | TEXT | NOT NULL | Nom demandé, en minuscules, sans point final ni préfixe `*.` |
| `category` | TEXT | NOT NULL | Clé de la catégorie qui bloque le domaine |
| `source` | TEXT | NOT NULL | Toujours `hosts-blocklist` |
| `blocked` | INTEGER | NOT NULL, `CHECK (blocked IN (0,1))` | Toujours `1` |
| `user_sid` | TEXT | NOT NULL, par défaut `''` | SID de l'utilisateur qui utilisait l'ordinateur, vide si personne n'était connecté |
| `user_name` | TEXT | NOT NULL, par défaut `''` | Nom du compte au moment du blocage |

Index : `ix_blocked_attempts_timestamp(timestamp_utc)`, `ix_blocked_attempts_domain(domain)` et
`ix_blocked_attempts_user(user_sid, timestamp_utc)`.

`category` contient la clé fixe d'une catégorie prédéfinie (`adult`, `gambling`, `malware`,
`fakenews`, `bypass`, `social`, `tracking`), `configured` pour les sites ajoutés à la main ou le nom d'une
catégorie personnalisée ; l'interface affiche le nom traduit. `source` et `blocked` font partie du
schéma d'origine : la protection écrit toujours `hosts-blocklist` et `1`, et l'interface ne lit que
les lignes avec `blocked = 1`. L'interface filtre les utilisateurs par `user_sid` et affiche le
`user_name` le plus récent de chaque SID : un compte renommé apparaît avec son nom actuel.

### `domain_daily_aggregates`

Comptes quotidiens par domaine des requêtes de plus de 30 jours, conservés jusqu'à ce que le jour
dépasse 90 jours.

| Colonne | Type | Contraintes | Contenu |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | Jour UTC, `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Nom demandé |
| `category` | TEXT | NOT NULL | Clé de la catégorie |
| `access_count` | INTEGER | NOT NULL | Requêtes bloquées ce jour-là |

Clé primaire `(day_utc, domain, category)` ; index `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Comptes mensuels par catégorie des requêtes de plus de 30 jours, conservés environ un an.

| Colonne | Type | Contraintes | Contenu |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | Mois UTC, `YYYY-MM` |
| `category` | TEXT | NOT NULL | Clé de la catégorie |
| `access_count` | INTEGER | NOT NULL | Requêtes bloquées dans le mois |

Clé primaire `(month_utc, category)` ; index `ix_category_monthly_aggregates_month(month_utc)`.

### `schema_migrations`

Les migrations appliquées (voir [Migrations SQL](#migrations-sql)).

| Colonne | Type | Contraintes | Contenu |
|---|---|---|---|
| `version` | INTEGER | PRIMARY KEY | Numéro de la migration |
| `name` | TEXT | NOT NULL | Nom du fichier, par exemple `002_indexes.sql` |
| `applied_utc` | TEXT | NOT NULL | Date d'application en UTC, ISO 8601 |

Ni l'interface ni la CLI n'affichent les agrégats : ils conservent les statistiques après
l'effacement des requêtes, sans distinguer les utilisateurs, et se consultent avec n'importe quel
client SQLite, en ouvrant la base en lecture seule :

```powershell
sqlite3 -readonly "C:\ProgramData\ParentalControl\data\tracking.db" `
  "SELECT month_utc, category, access_count FROM category_monthly_aggregates ORDER BY month_utc;"
```

## Écriture

1. Le filtre DNS répond aussitôt à la requête bloquée et place l'événement dans une file en mémoire
   (jusqu'à 100 000 événements ; quand elle est pleine, les plus anciens sont abandonnés).
2. Toutes les `FlushIntervalSeconds` (30 secondes par défaut), à chaque enregistrement des
   paramètres et à l'arrêt de la protection, la file est écrite dans la base par transactions d'au
   plus 1 000 lignes.
3. Si une écriture échoue, le lot reste dans la file et est réessayé au cycle suivant.

Si le processus est arrêté brutalement, les événements pas encore écrits sont perdus : au plus ceux
du dernier intervalle.

## Conservation

La conservation s'exécute dès que la protection ouvre la base, puis toutes les
`RetentionMaintenanceIntervalHours` (24 heures par défaut). En une seule transaction :

1. les requêtes de plus de 30 jours sont additionnées par jour UTC, domaine et catégorie dans
   `domain_daily_aggregates` et par mois UTC et catégorie dans `category_monthly_aggregates` ;
2. ces mêmes requêtes sont supprimées de `blocked_attempts` ;
3. les agrégats quotidiens des jours de plus de 90 jours et les agrégats mensuels des mois
   antérieurs à celui d'il y a 365 jours sont supprimés.

L'historique de l'interface ne lit que `blocked_attempts` : il couvre donc environ les 30 derniers
jours, même avec une période personnalisée plus large.

## Ouverture et récupération

Quand la protection ouvre la base, au démarrage ou après un changement de chemin :

```mermaid
flowchart TD
    Open(["Ouverture de la base"])
    Exists{"Le fichier existe ?"}
    Check{"PRAGMA integrity_check\nrenvoie ok ?"}
    Create["Crée la base\navec les migrations"]
    Migrate["Applique les migrations\nmanquantes"]
    Backup["Crée une sauvegarde\net applique la rotation"]
    HasBackup{"Existe-t-il une\nsauvegarde intègre ?"}
    Restore["Supprime la base, -wal et -shm\ncopie la sauvegarde intègre la plus récente\napplique les migrations"]
    Recreate["Supprime la base, -wal et -shm\nrecrée une base vide"]
    Ready(["Base prête"])

    Open --> Exists
    Exists -->|Non| Create --> Backup
    Exists -->|Oui| Check
    Check -->|Oui| Migrate --> Backup --> Ready
    Check -->|Non| HasBackup
    HasBackup -->|Oui| Restore --> Ready
    HasBackup -->|Non| Recreate --> Ready
```

- Chaque sauvegarde est vérifiée avant de toucher la base endommagée : on commence par la plus
  récente et, si elle est endommagée ou ne peut pas être copiée, on essaie la précédente. Après la
  copie, la base est vérifiée de nouveau.
- La base endommagée est supprimée, pas conservée : pour l'analyser, il faut la copier ailleurs
  avant de démarrer la protection ou de lancer une réparation.
- Aucune nouvelle sauvegarde n'est créée après une restauration ou une recréation.

## Sauvegardes

Les sauvegardes sont des copies complètes créées avec l'API de sauvegarde de SQLite, cohérentes
même pendant que la protection écrit. Le nom est
`tracking-<AAAAMMJJ-hhmmss en UTC>-<identifiant>.db`.

Une sauvegarde est créée :

- à chaque ouverture de la base par la protection, si la base est nouvelle ou intègre ;
- avec **Créer une sauvegarde** dans l'interface ou `--backup-db` depuis la CLI ;
- avant **Effacer l'historique** ou `--reset-db --yes`, si la base est intègre.

Après chaque sauvegarde, les `BackupCount` fichiers `tracking-*.db` les plus récents, par date de
modification, sont conservés ; les autres fichiers du dossier ne sont pas touchés. Avec 7
sauvegardes et un démarrage par jour, il reste environ 7 jours de copies, mais chaque redémarrage
de la protection ou changement de chemin en crée une nouvelle.

La restauration automatique n'a lieu que si la base est endommagée. Pour revenir volontairement à
une sauvegarde, depuis un terminal administrateur :

1. arrêter la protection : `sc.exe stop ParentalControl` pour le service ou
   `schtasks.exe /End /TN "ParentalControl Startup"` pour la tâche ;
2. remplacer `tracking.db` par une copie de la sauvegarde et supprimer `tracking.db-wal` et
   `tracking.db-shm`, qui appartiennent à la base remplacée ;
3. redémarrer la protection : `sc.exe start ParentalControl` ou
   `schtasks.exe /Run /TN "ParentalControl Startup"`.

Tant que la protection est arrêtée, les sites ne sont pas résolus, car les cartes réseau utilisent
le filtre local comme DNS.

## Lecture depuis l'interface

La vue d'ensemble et l'historique ouvrent une connexion en lecture seule pour chaque requête, même
pendant que la protection écrit. Ils ne créent pas la base si elle manque (l'historique est vide),
n'appliquent pas de migration et ne créent pas de sauvegarde. Les pages de l'historique comptent 25
lignes ; l'export CSV contient toutes les lignes correspondant aux filtres, avec l'heure UTC au
format ISO 8601 et le nom de l'utilisateur. Une base que la protection n'a pas encore mise à jour
avec la migration `003`, par exemple avec `Tracking.Enabled = false`, reste lisible : ses blocages
apparaissent sans utilisateur.

## Maintenance

| Interface | CLI | Effet |
|---|---|---|
| **Vérifier l'intégrité** | `--integrity-check` | Exécute `PRAGMA integrity_check` en lecture seule ; crée une base vide si elle n'existe pas |
| **Créer une sauvegarde** | `--backup-db` | Crée une sauvegarde et applique la rotation |
| **Réparer** | `--repair-db` | Base absente : la crée. Intègre : applique seulement les migrations manquantes. Endommagée : restaure la sauvegarde intègre la plus récente ou, à défaut, la recrée vide |
| **Effacer l'historique** | `--reset-db --yes` | Crée une sauvegarde si la base est intègre, supprime la base, `-wal` et `-shm` et la recrée vide |

Les opérations s'exécutent dans le processus qui les lance (interface ou CLI), avec les
autorisations de la personne qui les lance. Vérification, sauvegarde et réparation d'une base
intègre fonctionnent aussi pendant que la protection s'exécute. La restauration et l'effacement
doivent en revanche remplacer des fichiers que la protection garde ouverts : pendant qu'elle
s'exécute, ils échouent avec une erreur de fichier utilisé et la base reste inchangée (la sauvegarde
faite avant l'effacement est conservée). Il faut les lancer avec la protection arrêtée, comme pour
la restauration manuelle décrite dans [Sauvegardes](#sauvegardes). Les messages et codes de sortie
de la CLI sont dans [CLI.fr.md](CLI.fr.md#base-de-données).

## Autorisations

La protection s'exécute en tant que SYSTEM et crée dossiers et fichiers dans
`C:\ProgramData\ParentalControl`, qui héritent des autorisations par défaut de `C:\ProgramData` :
les utilisateurs standard peuvent lire les fichiers et en créer de nouveaux dans les dossiers, mais
ne peuvent ni modifier ni supprimer ceux créés par la protection. Par conséquent :

- l'historique, y compris l'utilisateur de chaque blocage, est lisible par tous les utilisateurs de
  l'ordinateur ;
- lire l'historique et vérifier son intégrité ne demandent pas d'élévation ;
- il faut un administrateur (l'interface redémarrée en tant qu'administrateur ou un terminal
  élevé) pour tout ce qui modifie ou supprime des fichiers de la protection : la rotation des
  sauvegardes (sans élévation, **Créer une sauvegarde** crée la copie mais se termine par une
  erreur), les migrations, la restauration et la recréation lancées par **Réparer**, et
  **Effacer l'historique**.

### Linux et macOS

| Élément | Linux | macOS |
|---|---|---|
| Base de données | `/var/lib/parentalcontrol/data/tracking.db` | `/Library/Application Support/ParentalControl/data/tracking.db` |
| Sauvegardes | `/var/lib/parentalcontrol/backups` | `/Library/Application Support/ParentalControl/backups` |

La protection s'exécute en tant que root et seuls root et le groupe des administrateurs peuvent
lire l'historique, plus confidentiel que sous Windows :

- sous Linux, l'installation (`--install-service`) donne les dossiers `data` et `backups` au
  groupe `sudo` (Debian, Ubuntu) ou `wheel` (Fedora), avec les autorisations `2750` : les fichiers
  que la protection y crée, avec les autorisations `0640`, prennent le même groupe. Un historique
  déplacé ailleurs garde les autorisations de son dossier ;
- sous macOS, les dossiers héritent du groupe `admin` et la protection crée ses fichiers avec
  `Umask` 027 ;
- les autres comptes, comme ceux des enfants, ne peuvent pas ouvrir l'historique.

L'interface lit l'historique sans devenir root. Protection arrêtée, SQLite supprime
`tracking.db-wal` et `tracking.db-shm`, qu'un administrateur ne peut pas recréer dans le dossier :
l'interface ouvre alors la base comme immuable, ce qui est sûr puisque personne ne l'écrit. La
vérification, la sauvegarde, la réparation et l'effacement depuis l'interface lancent en revanche
la CLI en tant qu'administrateur, après l'authentification
([interface de Linux et macOS](UI.fr.md#linux-et-macos)) ; la réparation et l'effacement arrêtent
la protection et la redémarrent.

## Migrations SQL

Le schéma est défini par des scripts SQL versionnés, pas par le code C# :

```text
database/migrations/
  001_initial_schema.sql          tables
  002_indexes.sql                 index
  003_blocked_attempts_user.sql   utilisateur des requêtes bloquées
```

- Les scripts sont embarqués comme ressources dans `ParentalControl.Tracking`, donc dans
  l'exécutable publié : le projet inclut automatiquement chaque `database/migrations/*.sql`.
- À l'ouverture, les scripts dont le numéro n'est pas encore enregistré dans `schema_migrations`
  sont appliqués dans l'ordre des versions. Chaque script s'exécute dans une transaction avec sa
  ligne d'enregistrement : il est appliqué entièrement ou pas du tout.
- Une nouvelle migration est un nouveau fichier `NNN_description.sql` avec le numéro suivant. Un
  script déjà distribué ne doit pas être modifié : les bases qui l'ont appliqué ne le réexécutent
  pas.
- Les scripts sont découpés en instructions sur le caractère `;`, qui ne peut donc apparaître que
  comme terminateur : pas de trigger avec `BEGIN ... END;` ni de `;` dans les chaînes.
- Les scripts se trouvent hors de `src/`, comme le vérifie un test SAST : ils sont exclus de la
  couverture et des contrôles SAST du code C#.
