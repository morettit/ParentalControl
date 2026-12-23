# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logo ParentalControl" width="96" align="left" hspace="16"/></p>

**Langues :** [English](README.en.md) | [Español](README.es.md) | Français | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Windows](docs/badges/platform-windows.svg)](#téléchargement)
[![Linux](docs/badges/platform-linux.svg)](docs/CLI.fr.md#linux)
[![macOS](docs/badges/platform-macos.svg)](docs/CLI.fr.md#macos-préversion)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnérabilités](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

<!-- Les badges des plateformes et des systèmes pris en charge sont dans docs/badges : scripts/build-badges.ps1 les dessine. -->
[![Windows 11](docs/badges/system-windows.svg)](#téléchargement)
[![Ubuntu 22.04+](docs/badges/system-ubuntu.svg)](docs/CLI.fr.md#linux)
[![Debian 13](docs/badges/system-debian.svg)](docs/CLI.fr.md#linux)
[![Fedora 43+](docs/badges/system-fedora.svg)](docs/CLI.fr.md#linux)
[![macOS 15+](docs/badges/system-macos.svg)](docs/CLI.fr.md#macos-préversion)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Configuration](#configuration)
- [CLI](#cli)
- [Interface WPF](#interface-wpf)
- [Sources supplémentaires](#sources-supplémentaires)
- [Schéma SQLite du suivi](#schéma-sqlite-du-suivi)
- [Déploiement du proxy DNS local](#déploiement-du-proxy-dns-local)
- [Diagrammes UML](#diagrammes-uml)
- [Flux BPMN](#flux-bpmn)
- [Téléchargement](#téléchargement)
- [Compilation](#compilation)
- [Installation](#installation)
- [Visual Studio et tests unitaires](#visual-studio-et-tests-unitaires)

## Vue d'ensemble

ParentalControl est une application Windows C#/.NET 10 qui :

- télécharge et fusionne des listes de blocage par catégorie ;
- bloque les domaines dans le fichier Windows `hosts` ;
- filtre selon l'utilisateur Windows : les comptes exemptés, comme ceux des parents, ne sont pas
  filtrés, sauf pour les catégories bloquées pour tous ;
- désactive le DNS chiffré des navigateurs dans les comptes filtrés et propose une catégorie pour
  les services qui contournent le filtre (DNS chiffré, VPN, proxy et Tor) ;
- s'exécute comme service Windows ou tâche planifiée au démarrage ;
- fournit un proxy DNS TCP/UDP local pour le suivi des domaines bloqués ;
- conserve les événements récents et les compteurs agrégés dans SQLite embarqué.

La [CLI](docs/CLI.fr.md) fonctionne aussi sous [Linux](docs/CLI.fr.md#linux), comme service
systemd, et en préversion sous [macOS](docs/CLI.fr.md#macos-préversion), comme démon launchd ;
l'interface graphique n'existe pour l'instant que pour Windows.

Le mécanisme `hosts` ne bloque pas les adresses IP partagées et ne constitue pas un filtre
professionnel complet. Les VPN et les DNS chiffrés peuvent contourner les protections :
[DNS chiffré et VPN](#dns-chiffré-et-vpn) décrit comment la protection les contre.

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
    "Users": {
      "Mode": "ActiveSession",
      "Exempt": [],
      "Everyone": [],
      "LockBrowsers": true
    },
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

Au démarrage et après chaque enregistrement, la protection bloque aussitôt avec ces copies et
avec les sites ajoutés à la main, et les utilise quand le réseau n'est pas disponible. Les listes
jamais téléchargées, comme celles d'une catégorie qui vient d'être activée, se téléchargent
aussitôt et ensemble, et chacune s'applique dès son arrivée ; les autres se téléchargent de
nouveau au démarrage, puis toutes les `RefreshIntervalMinutes` minutes. Un enregistrement qui
change les sites ou les catégories n'attend pas la mise à jour en cours : il l'interrompt, et la
mise à jour reprend avec les nouveaux paramètres. Les téléchargements demandent la compression
gzip ou Brotli : les listes de GitHub arrivent avec environ un quart des données.

### Utilisateurs filtrés

Par défaut, le filtre s'applique à tous les comptes de l'ordinateur. La section `Users` indique qui
en est exempté, comme **Paramètres > Utilisateurs de l'ordinateur** dans l'interface :

```json
"Users": {
  "Mode": "ActiveSession",
  "Exempt": [
    { "Sid": "S-1-5-21-1111111111-2222222222-3333333333-1001", "Name": "Maman" }
  ],
  "Everyone": [ "malware", "configured" ],
  "LockBrowsers": true
}
```

- `Exempt` : les comptes exemptés, identifiés par leur SID ; le nom sert seulement à les
  reconnaître. Un nouveau compte est filtré tant qu'il n'est pas exempté.
- `Everyone` : les catégories bloquées aussi pour les comptes exemptés, à condition qu'elles soient
  actives ; `configured` désigne les sites ajoutés à la main.
- `Mode` : avec `ActiveSession` (par défaut), seule compte la personne qui utilise l'ordinateur,
  c'est-à-dire l'utilisateur de la session active ; avec `AnySession`, les blocages restent tant
  qu'un compte filtré est connecté, même dans une session en arrière-plan.
- `LockBrowsers` : avec `true` (par défaut), la protection désactive le DNS chiffré des
  navigateurs dans les comptes filtrés (voir [DNS chiffré et VPN](#dns-chiffré-et-vpn)).

La protection vérifie les utilisateurs connectés toutes les 2 secondes. Quand les utilisateurs pris
en compte par le mode sont tous exemptés, le filtre DNS bloque seulement les catégories de
`Everyone` ; dans tous les autres cas, y compris sans personne de connecté ou avec un compte
impossible à identifier, il bloque tout. Quand les règles ou les sites bloqués changent, le cache
DNS de Windows est vidé. Le fichier `hosts` s'applique à tous les comptes : avec au moins un compte
exempté, il ne contient que les catégories de `Everyone`, et le filtre DNS bloque les autres. Sans
compte exempté, rien ne change. Sans entrées dans le fichier `hosts`, ces autres catégories ne
dépendent que du filtre DNS : un navigateur dans lequel l'utilisateur active le DNS chiffré (DNS
over HTTPS) ne l'interroge pas et les contournerait ; c'est pourquoi la protection le désactive
dans les navigateurs des comptes filtrés.

Windows n'indique pas au filtre DNS quel compte a envoyé une requête : avec le changement rapide
d'utilisateur et `ActiveSession`, les programmes restés ouverts dans la session en arrière-plan
d'un compte filtré suivent les règles de la personne qui utilise l'ordinateur. `AnySession` évite
ce cas, mais filtre aussi les comptes exemptés jusqu'à la fermeture de cette session.

### DNS chiffré et VPN

Un navigateur avec le DNS chiffré (DNS over HTTPS, DoH) activé, un VPN ou un proxy n'interrogent
pas le filtre DNS local et contourneraient les blocages. La protection ferme ces brèches à trois
niveaux :

- **Stratégies des navigateurs.** Avec `Users.LockBrowsers` activé (par défaut), la protection
  écrit dans le profil de chaque compte filtré, sous `HKEY_USERS\<SID>\Software\Policies`, les
  stratégies qui désactivent le DNS chiffré de Chrome, Edge, Brave, Vivaldi et Chromium
  (`DnsOverHttpsMode` = `off`) et de Firefox (`DNSOverHTTPS` avec `Enabled` = 0 et `Locked` = 1),
  ainsi que les fenêtres Tor de Brave (`TorDisabled` = 1). Les stratégies valent aussi pour les
  navigateurs installés plus tard, qui indiquent être gérés par une organisation. Le profil d'un
  compte n'est disponible que pendant que le compte est connecté : la protection le vérifie toutes
  les 5 secondes, remet les valeurs supprimées et fait siennes, en lecture seule pour le compte,
  les clés des stratégies, y compris celles qui existaient déjà. Un compte n'est considéré comme
  verrouillé que lorsque toutes les stratégies sont en place.
- **Catégorie Contournement du filtre** (`bypass`). Bloque les serveurs connus de DNS chiffré, de
  VPN, de proxy et de Tor (liste HaGeZi `doh-vpn-proxy-bypass`). C'est l'une des catégories
  recommandées et la seule défense pour les navigateurs qui n'acceptent pas de stratégies, comme
  Opera, et pour les autres applications.
- **Firefox.** Le proxy répond à tous les comptes que le nom `use-application-dns.net` n'existe pas
  (`NXDOMAIN`), sans l'enregistrer dans l'historique : Firefox n'active donc pas le DNS chiffré de
  lui-même.

Les comptes exemptés ne reçoivent pas de stratégies. Quand un compte devient exempté ou que
`LockBrowsers` est désactivé, la protection n'annule que ses propres modifications et rétablit les
valeurs et autorisations précédentes, en 5 secondes ou à la prochaine connexion du compte. Les
modifications sont notées dans `browser-policies.json` à côté des paramètres, et la désinstallation
les annule aussi dans les comptes non connectés. **Paramètres > Utilisateurs de l'ordinateur**
indique les comptes déjà protégés, ceux où le verrouillage n'a pas pu être appliqué, les
navigateurs trouvés et ceux qui n'acceptent pas de stratégies.

Quelques limites demeurent : un service DoH joignable uniquement par adresse IP ne passe pas par le
DNS et n'est pas bloqué ; les comptes des enfants doivent être des comptes standard, car un
administrateur peut modifier les stratégies ; un utilisateur expert qui modifie son propre registre
pourrait suspendre les stratégies pendant quelques secondes, jusqu'à ce que la protection les
rétablisse, et si elle ne parvient pas à les appliquer, l'interface le signale.

## Sources supplémentaires

- **StevenBlack/hosts** : collection consolidée utilisée pour les catégories adult, gambling,
  social et fakenews.
- **OISD NSFW** : liste NSFW publique avec prise en charge des wildcards.
- **ShadowWhisperer BlockLists** : liste thématique pour les jeux d'argent.
- **HaGeZi DNS Blocklists** : listes maintenues pour les menaces, le gambling, les réseaux sociaux,
  les arnaques, le contournement du filtre (DNS chiffré, VPN, proxy et Tor) et le tracking
  Microsoft.
- **hMirror/URLhaus** : miroir public des données URLhaus.

Ces sources restent désactivées tant que leurs entrées ne définissent pas `Enabled: true`.

## Schéma SQLite du suivi

L'historique des blocages est stocké dans `C:\ProgramData\ParentalControl\data\tracking.db`, une
base SQLite en mode WAL écrite uniquement par la protection et lue par l'interface avec des
connexions en lecture seule. Elle contient quatre tables :

- `blocked_attempts` : les requêtes DNS bloquées des 30 derniers jours (date et heure UTC,
  domaine, catégorie et utilisateur Windows) ;
- `domain_daily_aggregates` : comptes quotidiens par domaine, conservés jusqu'à 90 jours ;
- `category_monthly_aggregates` : comptes mensuels par catégorie, conservés environ un an ;
- `schema_migrations` : les migrations SQL appliquées.

Seules les requêtes qui atteignent le filtre DNS local sont enregistrées : les domaines que Windows
résout via le fichier `hosts` n'apparaissent pas dans l'historique. Colonnes, écriture,
conservation, sauvegardes, récupération, autorisations et migrations sont décrites dans
[docs/Database.fr.md](docs/Database.fr.md).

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
ou une réponse vide pour les autres types. Tant que seuls des comptes exemptés sont à l'ordinateur,
le proxy ne bloque que les catégories bloquées pour tous (voir
[Utilisateurs filtrés](#utilisateurs-filtrés)) et, quand les règles changent, vide le cache DNS de
Windows avec `ipconfig /flushdns`. Le nom `use-application-dns.net` reçoit toujours `NXDOMAIN`,
pour tous les comptes et sans être enregistré, afin que Firefox n'active pas le DNS chiffré de
lui-même (voir [DNS chiffré et VPN](#dns-chiffré-et-vpn)).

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
        +SetScope()
        +TryEnqueue()
        +ExecuteAsync()
    }
    class UserFilterMonitor {
        +ExecuteAsync()
        +RefreshAsync()
    }
    class UserFilterPolicy {
        +Decide()
    }
    class WindowsUserSessions {
        +GetSessions()
    }
    class BrowserPolicyMonitor {
        +ExecuteAsync()
        +Refresh()
    }
    class BrowserPolicyManager {
        +Refresh()
        +RemoveAll()
    }
    class RegistryUserProfiles {
        +Open()
        +MachineBrowsers()
    }
    class SQLiteTrackingStore {
        +InitializeAsync()
        +OpenReadOnlyAsync()
        +WriteAsync()
        +ApplyRetentionAsync()
        +QueryAttemptsAsync()
        +ExportAttemptsAsync()
    }
    class SQLiteRecoveryService {
        +InitializeAsync()
        +IntegrityCheckAsync()
        +BackupAsync()
        +RepairAsync()
        +ResetAsync()
    }
    class WindowsRegistration {
        +InstallServiceAsync()
        +UninstallServiceAsync()
        +InstallTaskAsync()
    }

    ProtectionSettingsMonitor <-- ProtectionWorker
    ProtectionSettingsMonitor <-- TrackingWorker
    ProtectionSettingsMonitor <-- UserFilterMonitor
    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> BlocklistComposer
    BlocklistComposer --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    UserFilterMonitor --> WindowsUserSessions
    UserFilterMonitor --> UserFilterPolicy
    UserFilterMonitor --> TrackingWorker
    ProtectionSettingsMonitor <-- BrowserPolicyMonitor
    BrowserPolicyMonitor --> WindowsUserSessions
    BrowserPolicyMonitor --> BrowserPolicyManager
    BrowserPolicyManager --> RegistryUserProfiles
    WindowsRegistration --> BrowserPolicyManager
    TrackingWorker --> SQLiteTrackingStore
    SQLiteTrackingStore --> SQLiteRecoveryService
```

## Flux BPMN

```mermaid
flowchart TD
    Start(["Démarrage Windows"])
    Saved(["appsettings.json enregistré"])
    Config["Charge appsettings.json"]
    Cached["Bloque aussitôt avec les copies des listes\net les sites ajoutés à la main (filtre DNS)"]
    Sources["Télécharge ensemble les nouvelles listes,\nchacune active dès son arrivée,\nles autres à chaque intervalle"]
    Parse["Normalise et déduplique"]
    Hosts["Met à jour hosts\n(avec utilisateurs exemptés : catégories pour tous uniquement)"]
    Mapping["Crée le mapping domaine/catégorie"]
    DNS["Écoute DNS UDP/TCP"]
    Users["Toutes les 2 secondes : utilisateurs connectés\n-> catégories en vigueur"]
    Browsers["Toutes les 5 secondes : stratégies des navigateurs\ndans les comptes filtrés connectés"]
    Canary{"use-application-dns.net ?"}
    NameError["Répond NXDOMAIN\nsans l'enregistrer"]
    Decision{"Domaine bloqué pour\nla personne à l'ordinateur ?"}
    Block["Répond 0.0.0.0 ou ::\nMet l'événement en file avec l'utilisateur"]
    Forward["Transfère au DNS amont"]
    Open["Ouvre tracking.db\n(récupération et sauvegarde)"]
    Write["Écrit la file dans SQLite\n(transactions de 1 000 lignes)"]
    RetentionDue{"Conservation due ?\n(à l'ouverture et toutes les 24 heures)"}
    Retention["Agrège après 30 jours\nApplique 90/365 jours"]
    Wait["Attend FlushIntervalSeconds\nou un enregistrement"]

    Start --> Config --> Cached --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    Start --> Users
    Start --> Browsers
    Users -.->|catégories en vigueur| Decision
    DNS --> Canary
    Canary -->|Oui| NameError --> DNS
    Canary -->|Non| Decision
    Decision -->|Oui| Block --> DNS
    Decision -->|Non| Forward --> DNS
    Start --> Open --> Write
    Block -.->|file en mémoire| Write
    Write --> RetentionDue
    RetentionDue -->|Oui| Retention --> Wait
    RetentionDue -->|Non| Wait
    Wait --> Write
```

## Structure des dossiers

```text
src/
  Application/
  Blocklists/
  Platform/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.Core/
src/UI.WPF/
src/Launcher/
src/Tests/
src/Tests.Windows/
src/Tests.SAST/
```

- `Application` : point d'entrée, configuration, commandes CLI, orchestration, utilisateurs
  filtrés et stratégies des navigateurs ;
- `Blocklists` : téléchargement, analyse, cache et composition des listes ;
- `Platform` : ce que la protection demande au système (fichier `hosts`, cache DNS, utilisateurs
  connectés, fichiers que l'installation copie), avec les implémentations de Windows, Linux et
  macOS ;
- `Windows` : nettoyage des anciennes règles de pare-feu, privilèges, utilisateurs connectés,
  registre des profils utilisateur, stratégies des navigateurs et installation du service ou de la
  tâche ;
- `Configuration` : options typées et chemins par défaut de chaque système ;
- `Management` : services de l'interface et de la CLI, dossiers de l'installation de chaque système,
  lancement sûr des outils système et enregistrement des paramètres ;
- `Tracking` : proxy DNS local, messages DNS, SQLite et retention ;
- `UI.Core` : view model, textes dans les quatre langues et logique de l'interface, sans WPF ;
- `UI.WPF` : interface graphique WPF ;
- `Launcher` : exécutable unique de la release Full ;
- `Tests`, `Tests.Windows` et `Tests.SAST` : tests xUnit qui ne modifient pas le système réel ;
  les premiers s'exécutent sous Windows, Linux et macOS.

La base SQLite, les migrations SQL et le recovery sont décrits dans
[docs/Database.fr.md](docs/Database.fr.md). Les dépendances sont dans
[docs/Dependencies.fr.md](docs/Dependencies.fr.md).

## SAST et couverture

La dernière mesure avec Cobertura indique 435 tests fonctionnels réussis sous Windows (360
portables et 75 propres à Windows ; 3 autres tests portables ne concernent que Linux ou macOS) et
12 tests SAST, avec 85,3 % de couverture des lignes et 77,3 % des branches sur tout le code de
production, et 93,7 % des lignes et 84,5 % des branches en excluant le code d'intégration non testable
(`Program.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, le dossier `src/UI.WPF/Desktop/` et
`WindowsRegistration.cs`), comme dans SonarCloud et Codecov.
Voir [docs/README.coverage.fr.md](docs/README.coverage.fr.md) et
[docs/SECURITY-REVIEW.fr.md](docs/SECURITY-REVIEW.fr.md).

La couverture efficace commence à au moins 80 % des lignes et 80 % des branches du code
de production.

Composants principaux:

- `MainViewModel`: 98,7% lignes;
- `SQLiteTrackingStore`: 98,7% lignes;
- `SQLiteRecoveryService`: 95,3% lignes;
- `CategoryListDownloader`: 99,1% lignes;
- `HostsBlocker`: 98,4% lignes;
- `DnsMessage`: 93,3% lignes;
- `TrackingWorker`: 84,6% lignes.

Les deux objectifs sont atteints sur le code testable ; sur tout le code de production, les lignes
dépassent 80 % et les branches sont à 77,3 % : le reste exige des tests d'intégration Windows pour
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
espagnol ou français) et le thème (comme Windows, clair ou sombre) sont des préférences
personnelles de chaque utilisateur Windows et ne modifient pas `appsettings.json`.
**Paramètres > Utilisateurs de l'ordinateur** choisit les comptes exemptés
du filtre et le verrouillage du DNS chiffré des navigateurs, la page Protection les catégories
bloquées aussi pour les comptes exemptés, et l'historique indique l'utilisateur de chaque blocage.

### Captures WPF

**Vue d'ensemble**

![Vue d'ensemble WPF](docs/screenshots/ui-dashboard.png)

**Protection et historique**

![Protection WPF](docs/screenshots/ui-protection.png)

![Historique WPF](docs/screenshots/ui-history.png)

**Paramètres et maintenance**

![Paramètres WPF](docs/screenshots/ui-settings.png)

![Utilisateurs de l'ordinateur WPF](docs/screenshots/ui-users.png)

![Maintenance WPF](docs/screenshots/ui-maintenance.png)

**Thème sombre**

![Vue d'ensemble WPF avec le thème sombre](docs/screenshots/ui-dashboard-dark.png)

## Dépendances

Les dépendances NuGet directes/transitives et les project references sont décrites dans
[docs/Dependencies.md](docs/Dependencies.md).

## Téléchargement

Chaque [release](https://github.com/morettit/ParentalControl/releases) publie ces fichiers, qui ne
nécessitent pas l'installation de .NET ; les liens téléchargent ceux de la dernière, la
[2.1.0](https://github.com/morettit/ParentalControl/releases/tag/v2.1.0) :

| Système | Fichier | Contenu |
|---|---|---|
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe) | Interface et CLI dans un seul fichier |
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.zip) | Interface, CLI, paramètres et textes, à extraire dans un dossier et à lancer avec `ParentalControl.UI.WPF.exe` |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.exe) | La [CLI](docs/CLI.fr.md) seule, dans un seul fichier |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.zip) | La CLI avec `appsettings.json` |
| Ubuntu 22.04 et suivantes, Debian 13 | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb), [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) | La [CLI pour Linux](docs/CLI.fr.md#linux) dans un paquet, pour x64 et pour arm64 |
| Fedora 43 et suivantes | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm), [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) | La CLI pour Linux dans un paquet, pour x64 et pour arm64 |
| Les mêmes versions de Linux | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz), [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) | La CLI pour Linux dans une archive, pour x64 et pour arm64 |
| macOS 15 et suivants, en préversion | [`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz), [`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz) | La [CLI pour macOS](docs/CLI.fr.md#macos-préversion), pour les Mac Apple silicon et pour les Mac Intel |
| Tous | [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) | Le SHA-256 de chaque fichier |

L'exécutable Full extrait ses fichiers dans `%LOCALAPPDATA%\ParentalControl\Package\<build>` et
ouvre l'interface depuis ce dossier : les démarrages suivants le réutilisent en rétablissant les
fichiers manquants ou modifiés, sauf `appsettings.json`, et une nouvelle version supprime les
dossiers des précédentes qui ne sont plus utilisés. L'activation de la
protection copie l'application dans `C:\Program Files\ParentalControl`
([tâche et service](docs/CLI.fr.md#tâche-et-service)).

Pour vérifier un fichier téléchargé, on compare son empreinte avec sa ligne dans le fichier
`SHA256SUMS` de la même release, pour la 2.1.0
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) :
sous Windows avec `Get-FileHash <fichier> -Algorithm SHA256`, sous Linux avec
`sha256sum --check --ignore-missing SHA256SUMS-v2.1.0.txt` dans le dossier des fichiers
téléchargés, sous macOS avec `shasum -a 256 <fichier>`. Depuis la 2.1.0, chaque fichier a aussi
une attestation de provenance, que [GitHub CLI](https://cli.github.com/) vérifie avec
`gh attestation verify <fichier> --repo morettit/ParentalControl`
([attestations](docs/CodeSigning.fr.md#attestations-de-provenance)). Les exécutables Windows ne
sont pas encore signés : au premier lancement, Windows SmartScreen peut demander une confirmation.
Les causes, les remèdes et la signature des releases sont décrits dans
[Signature du code et SmartScreen](docs/CodeSigning.fr.md).

Les releases sont publiées avec un tag `v<major>.<minor>.<patch>` : le workflow `Release` compile et
teste la solution, puis exécute `scripts/build-release.ps1`, qui produit aussi les mêmes fichiers en
local, dans `release\assets` :

```powershell
.\scripts\build-release.ps1 -Tag v2.1.0
```

Avec PowerShell 7 et `-Runtime linux-x64` ou `-Runtime linux-arm64`, le même script produit dans
`release/<runtime>/assets` l'archive et les paquets `.deb` et `.rpm` de la CLI pour Linux ; sur un
Mac, avec `-Runtime osx-arm64` ou `-Runtime osx-x64`, l'archive de la CLI pour macOS, avec le
programme signé ad hoc. Le workflow les produit sur les runners de chaque système, chacun après les
tests portables, et lance le programme de chaque archive de la CLI pour Linux et macOS sur le
processeur auquel elle est destinée ; il vérifie que tous les fichiers attendus sont là et écrit un
seul `SHA256SUMS` ; puis il crée les attestations et publie la release, si les derniers tests
nocturnes sur les Mac Apple silicon n'ont trouvé aucune erreur. Les runners Apple silicon de GitHub
sont souvent occupés pendant des heures : chaque push teste macOS sur les Mac Intel, et le workflow
`macos-arm64.yml` répète chaque nuit les tests portables et le test système sur les Mac Apple
silicon. Un push sur une branche `port/**` qui change la façon de produire la release la répète
avec la version `0.0.<numéro d'exécution>`, sans attestations et sans rien publier.

S'il existe, `.github/release-notes/<tag>.md`, écrit dans les quatre langues comme la
documentation, précède les notes générées par GitHub. Avec une nouvelle version, les liens vers
les fichiers des README et des guides passent à celle-ci : un test vérifie qu'ils pointent vers la
version des notes les plus récentes.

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

La désinstallation annule aussi les stratégies des navigateurs définies dans les comptes filtrés.

## Visual Studio et tests unitaires

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```

Les tests sont répartis en trois projets : `ParentalControl.Tests` s'exécute sous Windows, Linux et
macOS ; `ParentalControl.Tests.Windows` couvre ce qui n'existe que sous Windows (interface WPF,
launcher, registre, sessions et outils de Windows) ; `ParentalControl.Tests.SAST` contrôle le code
de production. Sous Linux et macOS, on exécute les tests portables :

```bash
dotnet test src/Tests/ParentalControl.Tests.csproj -c Release
```
