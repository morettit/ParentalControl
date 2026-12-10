# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logo ParentalControl" width="96" align="left" hspace="16"/></p>

**Langues :** [English](README.en.md) | [Español](README.es.md) | Français | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4)](https://www.microsoft.com/windows)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnérabilités](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Configuration](#configuration)
- [CLI](#cli)
- [Interface WPF](#interface-wpf)
- [Sources supplémentaires](#sources-supplementaires)
- [Schéma SQLite du suivi](#schéma-sqlite-du-suivi)
- [Déploiement du proxy DNS local](#déploiement-du-proxy-dns-local)
- [Diagrammes UML](#diagrammes-uml)
- [Flux BPMN](#flux-bpmn)
- [Compilation](#compilation)
- [Installation](#installation)
- [Visual Studio et tests unitaires](#visual-studio-et-tests-unitaires)

## Vue d'ensemble

ParentalControl est une application Windows C#/.NET 10 qui :

- télécharge et fusionne des listes de blocage par catégorie ;
- bloque les domaines dans le fichier Windows `hosts` ;
- s'exécute comme service Windows ou tâche planifiée au démarrage ;
- fournit un proxy DNS TCP/UDP local pour le suivi des domaines bloqués ;
- conserve les événements récents et les compteurs agrégés dans SQLite embarqué.

Le mécanisme `hosts` ne bloque pas les adresses IP partagées et ne constitue pas un filtre
professionnel complet. Les VPN et les DNS chiffrés peuvent contourner les protections.

## Configuration

Configurer `appsettings.json` :

```json
{
  "ParentalControl": {
    "BlockedDomains": [],
    "CategoryLists": {
      "adult": {
        "Enabled": false,
        "Urls": [
          "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn/hosts"
        ]
      }
    },
    "RefreshIntervalMinutes": 60,
    "UpdateHostsFile": true,
    "Tracking": {
      "Enabled": true,
      "DatabasePath": "C:\\ProgramData\\ParentalControl\\data\\tracking.db",
      "FlushIntervalSeconds": 30,
      "RetentionMaintenanceIntervalHours": 24,
      "UpstreamDns": "1.1.1.1"
    }
  }
}
```

Le fichier `appsettings.json` placé à côté de l'exécutable prévaut toujours sur les valeurs par
défaut intégrées à l'exécutable : les clés absentes du fichier conservent leur valeur par défaut.

Une fois la protection installée, le service lit la copie protégée
`C:\Program Files\ParentalControl\appsettings.json`, modifiable uniquement par les
administrateurs ; l'interface WPF modifie automatiquement ce fichier, que les réinstallations et
mises à jour conservent : le fichier à côté de l'exécutable ne sert que de configuration
initiale. Les modifications
enregistrées sont appliquées en quelques secondes, sans redémarrer le service ni la tâche :
domaines et catégories sont appliqués de nouveau immédiatement, tandis que le DNS amont et le
suivi s'appliquent aux requêtes suivantes. Un fichier invalide ou absent est ignoré et les
derniers paramètres valides restent actifs. Seul `Tracking.DnsPort` (`53` par défaut, absent de
l'interface car Windows n'interroge les serveurs DNS des cartes réseau que sur le port 53)
nécessite un redémarrage.

Chaque catégorie contient uniquement :

- `Enabled` : active ou désactive la catégorie ;
- `Urls` : liste des sources contenant les domaines.

Les listes téléchargées sont mises en cache dans :

```text
C:\ProgramData\ParentalControl\lists
```

## Sources supplémentaires

- **StevenBlack/hosts** : collection consolidée utilisée pour les catégories adult, gambling,
  social et fakenews.
- **OISD NSFW** : liste NSFW publique avec prise en charge des wildcards.
- **ShadowWhisperer BlockLists** : liste thématique pour les jeux d'argent.
- **HaGeZi DNS Blocklists** : listes maintenues pour les menaces, le gambling, les réseaux sociaux,
  les arnaques et le tracking Microsoft.
- **hMirror/URLhaus** : miroir public des données URLhaus.

Ces sources restent désactivées tant que leurs entrées ne définissent pas `Enabled: true`.

## Schéma SQLite du suivi

Base de données par défaut :

```text
C:\ProgramData\ParentalControl\data\tracking.db
```

La base utilise le mode WAL, des écritures synchronisées en mode `NORMAL` et des transactions
pour les lots et la conservation.

### `blocked_attempts`

Événements détaillés conservés pendant 30 jours.

| Colonne | Type | Contrainte | Description |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY, AUTOINCREMENT | Identifiant interne |
| `timestamp_utc` | TEXT | NOT NULL | Horodatage ISO 8601 en UTC |
| `domain` | TEXT | NOT NULL | Domaine normalisé |
| `category` | TEXT | NOT NULL | Catégorie ayant provoqué le blocage |
| `source` | TEXT | NOT NULL | Liste responsable du domaine |
| `blocked` | INTEGER | NOT NULL, 0/1 | Résultat du blocage |

Index :

- `ix_blocked_attempts_timestamp(timestamp_utc)`
- `ix_blocked_attempts_domain(domain)`

### `domain_daily_aggregates`

Comptes par domaine pour une période agrégée de 90 jours.

| Colonne | Type | Contrainte | Description |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | Jour UTC au format `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Domaine normalisé |
| `category` | TEXT | NOT NULL | Catégorie |
| `access_count` | INTEGER | NOT NULL | Nombre de tentatives |

Clé primaire :

```text
PRIMARY KEY (day_utc, domain, category)
```

Index : `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Comptes mensuels par catégorie conservés pendant un an.

| Colonne | Type | Contrainte | Description |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | Mois UTC au format `YYYY-MM` |
| `category` | TEXT | NOT NULL | Catégorie |
| `access_count` | INTEGER | NOT NULL | Nombre de tentatives |

Clé primaire :

```text
PRIMARY KEY (month_utc, category)
```

Index : `ix_category_monthly_aggregates_month(month_utc)`.

### Politique de conservation

- `blocked_attempts` : 30 jours.
- Après 30 jours, les événements sont agrégés par jour/domaine/catégorie.
- `domain_daily_aggregates` : 90 jours.
- Les événements sont aussi agrégés par mois/catégorie.
- `category_monthly_aggregates` : 365 jours.
- La maintenance s'exécute au démarrage et selon
  `Tracking.RetentionMaintenanceIntervalHours`.

## Déploiement du proxy DNS local

Lors de l'installation du service ou de la tâche planifiée :

- autoriser les ports `Tracking.DnsPort` UDP/TCP sur `127.0.0.1` et le trafic vers
  `Tracking.UpstreamDns` dans Windows Firewall ;
- configurer les cartes réseau physiques actives avec `127.0.0.1` comme DNS ;
- démarrer le proxy UDP/TCP inclus dans l'exécutable ;
- vérifier la présence des deux listeners sur `127.0.0.1:53` ;
- configurer le démarrage différé automatique et la relance du service ;
- remettre les DNS à DHCP lors de la désinstallation.

Le proxy transfère les domaines autorisés vers `Tracking.UpstreamDns`, qui n'accepte qu'une
adresse IP avec un port facultatif (`1.1.1.1` ou `1.1.1.1:53`). Chaque requête est traitée
indépendamment : si l'amont ne répond pas en 5 secondes, le client reçoit `SERVFAIL` sans
ralentir les autres résolutions. Les requêtes bloquées reçoivent `0.0.0.0` (`A`), `::` (`AAAA`)
ou une réponse vide pour les autres types.

Le proxy reste actif avec `Tracking.Enabled = false`, car Windows résout tous les noms via
`127.0.0.1` ; dans ce cas, les tentatives bloquées ne sont pas enregistrées. Une source de
catégorie injoignable et sans copie en cache est ignorée et journalisée : les autres catégories et
les domaines configurés restent appliqués.

## Diagrammes UML

```mermaid
flowchart LR
    subgraph Solution["ParentalControl.slnx"]
        App["ParentalControl\nHost Windows"]
        Config["ParentalControl.Configuration\nOptions typées"]
        Tracking["ParentalControl.Tracking\nProxy DNS / SQLite"]
        Tests["ParentalControl.Tests\nxUnit"]
    end

    OS["Windows / hosts / firewall"]
    Sources["Listes de blocage"]
    DB[("tracking.db\nSQLite WAL")]

    App --> Config
    App --> Tracking
    App --> Sources
    App --> OS
    Tracking --> DB
    Tracking --> OS
    Tests --> App
    Tests --> Tracking
```

```mermaid
classDiagram
    class ProtectionSettingsMonitor {
        +CurrentValue
        +OnChange()
        +Reload()
    }
    class ProtectionWorker {
        +ExecuteAsync()
        -ApplyAsync()
    }
    class TrackingWorker {
        +UpdateBlockedDomains()
        +TryEnqueue()
        +ExecuteAsync()
    }
    class SQLiteTrackingStore {
        +InitializeAsync()
        +WriteAsync()
        +ApplyRetentionAsync()
        +ReadRecentAttemptsAsync()
    }
    class WindowsRegistration {
        +InstallServiceAsync()
        +UninstallServiceAsync()
        +InstallTaskAsync()
    }

    ProtectionSettingsMonitor <-- ProtectionWorker
    ProtectionSettingsMonitor <-- TrackingWorker
    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> BlocklistComposer
    BlocklistComposer --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    TrackingWorker --> SQLiteTrackingStore
```

## Flux BPMN

```mermaid
flowchart TD
    Start(["Démarrage Windows"])
    Saved(["appsettings.json enregistré"])
    Config["Charge appsettings.json"]
    Sources["Télécharge les listes"]
    Parse["Normalise et déduplique"]
    Hosts["Met à jour hosts"]
    Mapping["Crée le mapping domaine/catégorie"]
    DNS["Écoute DNS UDP/TCP"]
    Decision{"Domaine bloqué ?"}
    Block["Répond 0.0.0.0\nEnregistre l'événement"]
    Forward["Transfère au DNS amont"]
    Batch{"Lot ou intervalle prêt ?"}
    SQLite["Écrit dans SQLite"]
    Retention["Agrége 30 jours\nApplique 90/365 jours"]
    Wait["Attends le prochain cycle"]

    Start --> Config --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    DNS --> Decision
    Decision -->|Oui| Block --> Batch
    Decision -->|Non| Forward --> Wait
    Batch -->|Oui| SQLite --> Retention --> Wait
    Batch -->|Non| Wait
    Wait --> DNS
```

## Structure des dossiers

```text
src/
  Application/
  Blocklists/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.WPF/
src/Tests/
src/Tests.SAST/
```

- `Application` : point d'entrée, configuration, commandes CLI et orchestration ;
- `Blocklists` : téléchargement, analyse, cache et composition des listes ;
- `Windows` : hosts, nettoyage des anciennes règles de pare-feu, processus et déploiement ;
- `Configuration` : options typées ;
- `Management` : services de l'interface et résolution sûre des outils système ;
- `Tracking` : proxy DNS local, messages DNS, SQLite et retention ;
- `UI.WPF` : interface graphique et localisations ;
- `Tests` et `Tests.SAST` : tests xUnit qui ne modifient pas le système réel.

La base SQLite, les migrations SQL et le recovery sont décrits dans
[docs/Database.fr.md](docs/Database.fr.md). Les dépendances sont dans
[docs/Dependencies.fr.md](docs/Dependencies.fr.md).

## SAST et couverture

La dernière mesure avec Cobertura indique 303 tests fonctionnels et 11 tests SAST réussis,
avec 85,9 % de couverture des lignes et 77,4 % des branches sur tout le code de production, et
93,3 % des lignes et 82,7 % des branches en excluant le code d'intégration non testable
(`Program.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, le dossier `src/UI.WPF/Desktop/` et
`WindowsRegistration.cs`), comme dans SonarCloud et Codecov.
Voir [docs/README.coverage.fr.md](docs/README.coverage.fr.md) et
[docs/SECURITY-REVIEW.fr.md](docs/SECURITY-REVIEW.fr.md).

La couverture efficace commence à au moins 80 % des lignes et 80 % des branches du code
de production.

Composants principaux:

- `MainViewModel`: 98,2% lignes;
- `SQLiteTrackingStore`: 98,6% lignes;
- `SQLiteRecoveryService`: 95,3% lignes;
- `CategoryListDownloader`: 99,0% lignes;
- `HostsBlocker`: 97,1% lignes;
- `DnsMessage`: 93,2% lignes;
- `TrackingWorker`: 79,1% lignes.

Les deux objectifs sont atteints sur le code testable ; sur tout le code de production, les lignes
dépassent 80 % et les branches sont à 77,4 % : le reste exige des tests d'intégration Windows pour
l'installeur, le pare-feu, le service et les fenêtres WPF.

Rapports de couverture :
[English](docs/README.coverage.en.md) |
[Español](docs/README.coverage.es.md) |
Français |
[Italiano](docs/README.coverage.md)

## CLI

Les commandes, les privilèges, les codes de sortie et les exemples sont documentés dans
[docs/CLI.fr.md](docs/CLI.fr.md), avec [italien](docs/CLI.md),
[anglais](docs/CLI.en.md) et [espagnol](docs/CLI.es.md).

## Interface WPF

La UI WPF utilise les services Management et ne touche pas directement à SQLite, netsh,
sc.exe, firewall, DNS ou hosts. Pages, enregistrement, autorisations, accessibilité et diagrammes
sont dans [docs/UI.fr.md](docs/UI.fr.md), [docs/UI.md](docs/UI.md),
[docs/UI.en.md](docs/UI.en.md) et [docs/UI.es.md](docs/UI.es.md).

L'interface comporte quatre pages : Vue d'ensemble, Protection, Historique et Paramètres, qui
inclut la maintenance de l'historique. Les modifications s'enregistrent explicitement avec
**Enregistrer et appliquer** (Ctrl+S) et la protection les applique sans redémarrage, en le
confirmant dans la barre des messages. Sans droits d'administrateur, les paramètres sont en lecture
seule, avec le bouton **Redémarrer en tant qu'administrateur**. La langue (italien, anglais,
espagnol ou français) est une préférence personnelle de chaque utilisateur Windows et ne modifie
pas `appsettings.json`.

### Captures WPF

**Vue d'ensemble**

![Vue d'ensemble WPF](docs/screenshots/ui-dashboard.png)

**Protection et historique**

![Protection WPF](docs/screenshots/ui-protection.png)

![Historique WPF](docs/screenshots/ui-history.png)

**Paramètres et maintenance**

![Paramètres WPF](docs/screenshots/ui-settings.png)

![Maintenance WPF](docs/screenshots/ui-maintenance.png)

## Dépendances

Les dépendances NuGet directes/transitives et les project references sont décrites dans
[docs/Dependencies.md](docs/Dependencies.md).

## Compilation

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

## Installation

Ouvrir PowerShell avec des droits administrateur dans `publish` :

```powershell
.\ParentalControl.exe --install-service
.\ParentalControl.exe --install-task
.\ParentalControl.exe --uninstall-service
.\ParentalControl.exe --uninstall-task
```

## Visual Studio et tests unitaires

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```
