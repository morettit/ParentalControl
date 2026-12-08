# Interface WPF

**Langues :** [English](UI.en.md) | [Español](UI.es.md) | Français | [Italiano](UI.md)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Langue](#langue)
- [Langue](#langue)
- [Écrans](#ecrans)
- [Flux opérationnel](#flux-operationnel)
- [Composants UML](#composants-uml)
- [Classes UML](#classes-uml)
- [Diagramme BPMN](#diagramme-bpmn)
- [Autorisations](#autorisations)

## Vue d'ensemble

L'interface WPF utilise .NET 10 et le projet `ParentalControl.Management`.
Elle n'appelle pas directement SQLite, netsh, sc.exe, firewall ou hosts.

## Langue

La barre supérieure propose italien, anglais, espagnol et français.
Le choix est enregistré dans `ParentalControl.Ui.Language` dans `appsettings.json`.
Les langues sont configurées dans `ParentalControl.Ui.Languages` du même fichier.
Chaque entrée contient le code culturel, le nom affiché et le nom du PNG du
drapeau. Les textes proviennent de
`src/UI.WPF/Localization/Locales/<culture>.json`; ajouter une langue exige
seulement une entrée de configuration et son fichier JSON, sans recompilation
WPF. Les fichiers ou clés absents utilisent l'italien comme repli.

Chaque fichier `Localization/Locales/<culture>.json` peut définir :

- `Name` : nom affiché dans le sélecteur ;
- `Flag` : nom d'image local, chemin absolu/relatif, URI `file://` ou URI `pack://`.

Les métadonnées du fichier local prennent le pas sur
`ParentalControl.Ui.Languages` dans `appsettings.json`. Les images relatives sont
cherchées dans le répertoire d'installation puis dans `Assets/Flags`; en cas
d'absence, le globe par défaut est utilisé.

## Écrans

### Validation des entrées

Les champs affichent les erreurs en ligne et bloquent la sauvegarde jusqu'à validation :

- nom de catégorie non vide;
- URL HTTP/HTTPS;
- nom de domaine valide;
- nombre entier dans les limites;
- port DNS 1-65535;
- chemins absolus;
- DNS upstream valide.

- état protection/tâche;
- integrity check;
- backup;
- repair;
- reset;
- installer/supprimer la tâche.


## Captures d'écran

### Tableau de bord
![Tableau de bord WPF](screenshots/ui-dashboard.png)

### Protection
![Protection WPF](screenshots/ui-protection.png)

### Paramètres
![Paramètres WPF](screenshots/ui-settings.png)

### Base de données
![Base de données WPF](screenshots/ui-database.png)

### Historique
![Historique WPF](screenshots/ui-history.png)

La page affiche un résumé des événements, les domaines distincts et les catégories principales.
Des filtres permettent de choisir la période, le domaine, la catégorie, la source et le résultat.
Les résultats sont paginés et la sélection d'une ligne affiche les détails.
L'historique filtré peut être exporté en CSV.

## Flux opérationnel

```mermaid
sequenceDiagram
    actor Admin
    participant UI as WPF
    participant VM as MainViewModel
    participant MGMT as Management
    participant DB as SQLite

    Admin->>UI: Choisit une action
    UI->>VM: Lance la commande
    VM->>MGMT: Appelle le service
    MGMT->>DB: Integrity/Backup/Reset
    MGMT-->>VM: Retourne l'état
    VM-->>UI: Met à jour StatusText
```

## Composants UML

```mermaid
flowchart LR
    Window["MainWindow"] --> ViewModel["MainViewModel"]
    ViewModel --> Maintenance["TrackingMaintenanceService"]
    ViewModel --> TaskService["TaskSchedulerService"]
    Maintenance --> Recovery["SQLiteRecoveryService"]
    TaskService --> Windows["Tâche Windows"]
```

## Classes UML

```mermaid
classDiagram
    class MainWindow
    class MainViewModel
    class TrackingMaintenanceService
    class TaskSchedulerService
    class SQLiteRecoveryService

    MainWindow --> MainViewModel
    MainViewModel --> TrackingMaintenanceService
    MainViewModel --> TaskSchedulerService
    TrackingMaintenanceService --> SQLiteRecoveryService
```

## Diagramme BPMN

```mermaid
flowchart TD
    Start(["Ouvre l'UI"]) --> Action{"Choix"}
    Action --> Elevated{"Administratif?"}
    Elevated -->|Oui| UAC["Demande élévation"]
    Elevated -->|Non| Execute["Exécute"]
    UAC --> Execute
    Execute --> Result{"Succès?"}
    Result -->|Oui| Update["Affiche succès"]
    Result -->|Non| Error["Affiche erreur"]
```

## Autorisations

Le task, le service, DNS, firewall, hosts et reset nécessitent des privilèges élevés.
