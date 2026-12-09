# Interfaccia WPF

**Lingue:** [English](UI.en.md) | [Español](UI.es.md) | [Français](UI.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Lingua](#lingua)
- [Schermate](#schermate)
- [Flusso operativo](#flusso-operativo)
- [Diagramma UML dei componenti](#diagramma-uml-dei-componenti)
- [Diagramma UML delle classi](#diagramma-uml-delle-classi)
- [Diagramma BPMN](#diagramma-bpmn)
- [Autorizzazioni](#autorizzazioni)

## Panoramica

La UI WPF usa .NET 10 e comunica con il progetto `ParentalControl.Management`.
Non contiene logica diretta per SQLite, netsh, sc.exe, firewall o file hosts.

## Lingua

La barra superiore permette di scegliere italiano, inglese, spagnolo e francese.
La selezione viene salvata in `ParentalControl.Ui.Language` dentro `appsettings.json`.

Le lingue sono configurate in `ParentalControl.Ui.Languages` nel medesimo file.
Ogni voce contiene codice cultura, nome visualizzato e nome del flag PNG.
I testi sono caricati da `src/UI.WPF/Localization/Locales/<cultura>.json`;
per aggiungere una lingua, basta aggiungere la voce in configurazione e il relativo
file JSON, senza modificare o ricompilare il codice WPF. Se il JSON non viene
trovato o una chiave manca, viene usato italiano come fallback.

Ogni file `Localization/Locales/<cultura>.json` può configurare anche:

- `Name`: nome visualizzato nel selettore;
- `Flag`: nome di un'immagine locale, percorso assoluto/relativo, URI `file://`
  oppure URI `pack://`.

I metadati della localizzazione prevalgono su `ParentalControl.Ui.Languages`
in `appsettings.json`. Immagini relative vengono cercate prima nella directory
di installazione e poi in `Assets/Flags`; in caso di assenza viene usato il
globo predefinito.

## Lingua

La barra superiore include un selettore per:

- Italiano (`it-IT`);
- Inglese (`en-US`);
- Spagnolo (`es-ES`);
- Francese (`fr-FR`).

La lingua selezionata viene salvata in `ParentalControl.Ui.Language` dentro
`appsettings.json` e applicata in fase di avvio dall'interfaccia.

La UI e il task schedulato condividono gli stessi servizi core:

```text
MainWindow
  -> MainViewModel
  -> TrackingMaintenanceService
  -> TaskSchedulerService
  -> SQLiteRecoveryService
  -> Windows task/folder/configuration
```

## Screenshot

### Dashboard

![Dashboard WPF](screenshots/ui-dashboard.png)

### Protezione

![Protezione WPF](screenshots/ui-protection.png)

### Impostazioni

![Impostazioni WPF](screenshots/ui-settings.png)

### Database

![Database WPF](screenshots/ui-database.png)

### Cronologia

![Cronologia WPF](screenshots/ui-history.png)

La pagina mostra un riepilogo degli eventi, i domini distinti e le categorie principali.
Sono disponibili filtri per periodo, dominio, categoria, sorgente ed esito.
I risultati sono impaginati e la selezione di una riga mostra i dettagli dell'evento.
La cronologia filtrata può essere esportata in CSV: l'esportazione contiene tutte le righe che
corrispondono ai filtri e neutralizza i valori che un foglio di calcolo interpreterebbe come
formule. La cronologia viene letta con una connessione in sola lettura, quindi la consultazione
non crea backup e non modifica il database.


## Schermate

### Validazione input

I campi mostrano errori in linea e impediscono il salvataggio finché i valori non sono validi:

- nome categoria non vuoto;
- URL HTTP/HTTPS valida;
- dominio di un singolo host valido;
- numero intero entro i range configurati;
- percorso database e backup assoluti;
- DNS upstream indicato come indirizzo IP con porta facoltativa (`1.1.1.1` oppure
  `1.1.1.1:53`), diverso dal proxy locale stesso.

I messaggi di validazione sono tradotti in tutte le lingue disponibili. Durante l'esecuzione di
un comando il relativo pulsante è disabilitato e qualsiasi errore viene mostrato nella barra di
stato. Il salvataggio sostituisce `appsettings.json` in modo atomico e conserva la versione
precedente come `appsettings.json.backup-<timestamp>` (ultime 10 copie).

### File delle impostazioni e applicazione

- Dopo la prima installazione, anche senza riaprire l'interfaccia, la UI legge e salva
  `C:\Program Files\ParentalControl\appsettings.json`, cioè il file usato dal servizio; prima usa
  `appsettings.json` accanto all'eseguibile, che l'installazione copia come configurazione
  iniziale. La copia installata resta anche dopo la rimozione del task e non viene sovrascritta
  da reinstallazioni o aggiornamenti.
- La cartella installata è modificabile solo dagli amministratori: senza elevazione il
  salvataggio viene rifiutato e la barra di stato indica di avviare l'interfaccia come
  amministratore.
- Il servizio applica il file salvato entro pochi secondi, senza riavvio. Le blocklist vengono
  riscaricate solo se cambiano domini, categorie o gestione del file hosts; lingua, DNS upstream
  e tracciamento non richiedono nuovi download.
- La porta del proxy DNS locale non è modificabile dall'interfaccia: Windows interroga i server
  DNS delle schede di rete solo sulla porta 53. Un valore `Tracking.DnsPort` inserito a mano nel
  file viene conservato dal salvataggio.

### Stato

Mostra:

- stato protezione;
- stato task Windows;
- esistenza e percorso database;
- tracking abilitato;
- refresh del database.

### Integrity Check

Esegue `PRAGMA integrity_check` e mostra `OK` o `INVALID`.

### Backup

Crea un backup consistente e mostra il percorso completo.

### Repair

Verifica il database e tenta:

1. schema e migrazione;
2. ripristino del backup valido più recente (e dei precedenti se è danneggiato);
3. ricreazione vuota.

Il messaggio finale indica quale di queste azioni è stata eseguita.

### Reset

Richiede conferma `Yes/No`, crea un backup se possibile e ricrea le tre tabelle.

### Task schedulato

I pulsanti consentono:

- stato;
- installazione;
- rimozione.

Installazione e rimozione eseguono `ParentalControl.exe --install-task` e `--uninstall-task`
con la richiesta di elevazione UAC: la CLI deve trovarsi nella stessa cartella della UI e copia
l'applicazione in `C:\Program Files\ParentalControl` prima di creare il task SYSTEM. La rimozione
ripristina anche i DNS delle schede di rete.

## Flusso operativo

```mermaid
sequenceDiagram
    actor Admin
    participant UI as WPF MainWindow
    participant VM as MainViewModel
    participant Mgmt as Management Services
    participant DB as SQLite
    participant OS as Windows Task/Folder

    Admin->>UI: Seleziona operazione
    UI->>VM: Esegue comando
    VM->>Mgmt: Chiama servizio
    Mgmt->>DB: Integrity/Backup/Reset
    Mgmt->>OS: Stato/Install/Remove task
    Mgmt-->>VM: Esito
    VM-->>UI: Aggiorna StatusText
    UI-->>Admin: Mostra risultato
```

## Diagramma UML dei componenti

```mermaid
flowchart LR
    subgraph UI["UI WPF"]
        Window["MainWindow"]
        ViewModel["MainViewModel"]
        Relay["RelayCommand"]
    end

    subgraph Management["Management"]
        Maintenance["TrackingMaintenanceService"]
        Query["TrackingQueryService"]
        TaskService["TaskSchedulerService"]
        Interfaces["ITrackingMaintenanceService / ITrackingQueryService / ITaskSchedulerService"]
    end

    subgraph Core["Core"]
        Recovery["SQLiteRecoveryService"]
        Store["SQLiteTrackingStore"]
        Windows["ParentalControl.exe --install-task (UAC)"]
    end

    Window --> ViewModel
    ViewModel --> Relay
    ViewModel --> Interfaces
    Interfaces --> Maintenance
    Interfaces --> Query
    Interfaces --> TaskService
    Maintenance --> Recovery
    Query -->|sola lettura| Store
    TaskService --> Windows
    Recovery --> Store
```

## Diagramma UML delle classi

```mermaid
classDiagram
    class MainWindow {
        +InitializeComponent()
    }
    class MainViewModel {
        +StatusText
        +RefreshStatusCommand
        +IntegrityCommand
        +BackupCommand
        +RepairCommand
        +ResetCommand
        +InstallTaskCommand
        +RemoveTaskCommand
    }
    class RelayCommand {
        +Execute()
        +ExecuteAsync()
        +CanExecute()
        +IsExecuting
    }
    class TrackingMaintenanceService {
        +IntegrityCheckAsync()
        +BackupAsync()
        +RepairAsync()
        +ResetAsync()
    }
    class TrackingQueryService {
        +QueryAsync()
        +ReadFilterOptionsAsync()
        +ExportAsync()
    }
    class TaskSchedulerService {
        +IsInstalledAsync()
        +InstallAsync()
        +RemoveAsync()
    }
    class SQLiteRecoveryService {
        +InitializeAsync()
        +IntegrityCheckAsync()
        +BackupAsync()
        +RepairAsync()
        +ResetAsync()
    }

    MainWindow --> MainViewModel
    MainViewModel --> RelayCommand
    MainViewModel --> TrackingMaintenanceService
    MainViewModel --> TrackingQueryService
    MainViewModel --> TaskSchedulerService
    TrackingMaintenanceService --> SQLiteRecoveryService
```

## Diagramma BPMN

```mermaid
flowchart TD
    Start(["Utente apre UI"])
    Choose{"Seleziona operazione"}
    Confirmation{"Operazione amministrativa?"}
    Elevation["Richiede elevazione"]
    Command["Chiama Management"]
    Execute["Esegue operazione"]
    Success{"Esito positivo?"}
    Update["Aggiorna StatusText"]
    Error["Mostra errore"]
    End(["Attende nuova azione"])

    Start --> Choose --> Confirmation
    Confirmation -->|Si| Elevation --> Command
    Confirmation -->|No| Command
    Command --> Execute --> Success
    Success -->|Si| Update --> End
    Success -->|No| Error --> End
```

## Autorizzazioni

Integrity check e backup possono essere disponibili senza elevazione se il database e leggibile.
Task, servizio, DNS, firewall e reset protetto richiedono una sessione amministrativa o UAC.

La UI usa WPF .NET 10 e comunica tramite il progetto Management.

Funzioni:

- stato protezione/task;
- integrity check;
- backup/repair/reset SQLite;
- installazione/rimozione task.

La UI non accede direttamente a SQLite, netsh, sc.exe o file hosts.
