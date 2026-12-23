# Interfaccia WPF

**Lingue:** [English](UI.en.md) | [Español](UI.es.md) | [Français](UI.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Pagine](#pagine)
- [Salvataggio e applicazione delle impostazioni](#salvataggio-e-applicazione-delle-impostazioni)
- [Sola lettura e permessi](#sola-lettura-e-permessi)
- [Lingua](#lingua)
- [Tema](#tema)
- [Tastiera e accessibilità](#tastiera-e-accessibilità)
- [Linux e macOS](#linux-e-macos)
- [Architettura](#architettura)
- [Test](#test)

## Panoramica

L'interfaccia usa WPF su .NET 10 e comunica solo con il progetto `ParentalControl.Management`:
non accede direttamente a SQLite, netsh, sc.exe, firewall o file hosts.

La finestra ha cinque pagine, raggiungibili dal menu laterale o con Ctrl+1…Ctrl+5:

| Pagina | Contenuto |
|---|---|
| Panoramica | stato della protezione e attività degli ultimi 7 giorni |
| Protezione | categorie e siti da bloccare |
| Utenti | chi viene filtrato: account esenti, regola con più utenti e DNS sicuro dei browser |
| Cronologia | siti bloccati, con filtri ed esportazione |
| Impostazioni | aggiornamento degli elenchi, tema, valori avanzati e manutenzione della cronologia |

In basso la barra dei messaggi mostra l'esito dell'ultima operazione, con un'icona diversa per
informazioni, conferme, avvisi ed errori. Un errore dice cosa non è riuscito e cosa fare, per
esempio *Il backup della cronologia non è riuscito. Riprova; se l'errore si ripete, apri Dettagli.*
Il testo originale dell'errore (ciò che ha scritto la CLI o l'eccezione di .NET) non compare nel
messaggio: il pulsante **Dettagli**, a destra della barra, apre la finestra *Dettagli dell'errore*,
dove il testo si può selezionare e **Copia** copia negli appunti messaggio e dettagli.

**Guida**, in alto, a sinistra del selettore della lingua, e il tasto F1 aprono questa guida su
GitHub nella lingua dell'interfaccia e nella versione della release installata (l'indirizzo contiene
`blob/vX.Y.Z/`); un'interfaccia compilata dai sorgenti apre quella di `main`. Su Windows l'indirizzo
passa da `explorer.exe`, così il browser non viene mai avviato come amministratore, nemmeno dopo
**Riavvia come amministratore**; se nessun browser si apre, il messaggio riporta l'indirizzo.

La finestra si apre adattata all'area di lavoro dello schermo e si può ridurre fino a 980 × 560
pixel, barra del titolo compresa (980 × 540 di contenuto su Linux e macOS): le pagine scorrono e le
barre in basso restano visibili anche su un portatile con la scala dello schermo al 125 o al 150%.

## Pagine

### Panoramica

![Panoramica WPF](screenshots/ui-dashboard.png)

Il riquadro in alto riassume lo stato della protezione con un titolo, un'icona e un colore:

| Stato | Quando | Azione proposta |
|---|---|---|
| Verifica della protezione | all'avvio, prima del primo controllo | nessuna |
| La protezione non è attiva | né il servizio né l'attività all'avvio sono installati | Attiva la protezione |
| La protezione non risponde | è installata, ma il filtro DNS locale non risponde | Controlla di nuovo |
| Nessun sito viene bloccato | è attiva, ma senza categorie attive né siti aggiunti a mano | Scegli cosa bloccare |
| Questo computer è protetto | è attiva, il filtro risponde e c'è qualcosa da bloccare | Aggiorna |

Il controllo interroga `sc.exe` e `schtasks.exe` per sapere se la protezione è installata come
servizio o come attività all'avvio, poi invia una richiesta DNS di prova al filtro locale
(`127.0.0.1`, porta `Tracking.DnsPort`). Quando la protezione è installata è disponibile anche
**Disattiva**, che chiede conferma.

Sotto la descrizione il riquadro dice cosa comporta l'installazione: *Si avvia da sola con il
computer · controllata alle 10:32*, oppure solo *Controllata alle 10:32* se la protezione non è
installata; la modalità (servizio o attività all'avvio) è indicata in **Impostazioni > Avanzate**.
Mentre la protezione viene attivata o disattivata, il riquadro mostra l'operazione (*Attivazione
della protezione in corso…* o *Disattivazione della protezione in corso…*), ricorda di confermare
l'autorizzazione di amministratore se Windows la chiede (su Linux e macOS, di autenticarsi come
amministratore) e mostra una barra di avanzamento senza percentuale; i suoi pulsanti restano
nascosti fino alla fine.

Se alcuni account sono esenti dal filtro, il riquadro lo ricorda: *Il tuo account è esente dal
filtro: per te valgono solo le categorie bloccate per tutti.* quando l'interfaccia è aperta da un
account esente, altrimenti *Esenti dal filtro: Mamma, Papà*.

Sotto, *Attività degli ultimi 7 giorni* mostra i siti bloccati oggi e negli ultimi 7 giorni, la
categoria più bloccata e gli ultimi cinque blocchi con l'ora relativa ("5 min fa"). Da qui si apre
la cronologia completa o si passa a **Blocca un sito**.

### Protezione

![Protezione WPF](screenshots/ui-protection.png)

A sinistra l'elenco delle categorie, ciascuna con un interruttore Attiva/Disattivata; a destra il
dettaglio della categoria selezionata con i suoi elenchi di siti (un indirizzo http o https per
riga).

Le categorie predefinite hanno una chiave fissa, che è anche il valore registrato nella cronologia,
e un nome tradotto nella lingua dell'interfaccia:

| Chiave | Nome | Consigliata |
|---|---|---|
| `adult` | Contenuti per adulti | sì |
| `gambling` | Gioco d'azzardo | sì |
| `malware` | Siti pericolosi | sì |
| `fakenews` | Notizie false | sì |
| `bypass` | Elusione del filtro (DNS crittografato, VPN, proxy e Tor) | sì |
| `social` | Social network | no |
| `tracking` | Telemetria Microsoft (dati di utilizzo di Windows e Office) | no |

Le categorie predefinite non si possono rinominare né eliminare. **Aggiungi categoria** crea una
categoria personalizzata con un nome libero: da 1 a 40 caratteri tra lettere, numeri, spazi,
punti, trattini e trattini bassi, diverso da quello delle altre categorie e dalle chiavi
predefinite (compresa `configured`, usata per i siti aggiunti a mano). Una categoria attiva deve
avere almeno un elenco.

Tutte le categorie sono disattivate per impostazione predefinita. **Usa le categorie consigliate**
(e **Scegli cosa bloccare** nella panoramica) attiva le cinque categorie consigliate senza
salvarle: la scelta diventa effettiva solo con **Salva e applica**. Una categoria predefinita
aggiunta da un aggiornamento compare spenta, con i suoi elenchi, anche se il file delle impostazioni
è di una versione precedente.

Il dettaglio di ogni categoria ha anche **Blocca anche per gli utenti esenti**: la categoria, se
attiva, viene bloccata anche per gli account esenti dal filtro (vedi [Utenti](#utenti)).
L'interruttore è spento per impostazione predefinita.

*Siti bloccati a mano* blocca un dominio anche fuori dalle categorie; vengono bloccati anche i suoi
sottodomini. Si può incollare l'indirizzo completo di una pagina: viene tenuto solo il nome del
sito, in minuscolo e senza duplicati. Ogni sito si rimuove con il pulsante accanto al nome.
**Blocca questi siti anche per gli utenti esenti** vale per tutti i siti aggiunti a mano.

### Utenti

![Utenti WPF](screenshots/ui-users.png)

La pagina *Chi viene filtrato* elenca, nel riquadro *Utenti del computer*, gli account abilitati del
computer, ciascuno con l'interruttore Filtrato/Esente; l'account che usa l'interfaccia è indicato
come *Il tuo account*. Un account nuovo è filtrato finché non viene reso esente. Un account esente
che non esiste più resta in elenco come *Non più presente su questo computer* finché non viene
filtrato di nuovo, il che lo toglie dalle impostazioni. Sotto l'elenco, **Quando sono collegati più
utenti** sceglie *Filtra in base a chi usa il computer* (predefinito) oppure *Filtra finché è
collegato un utente filtrato*, che con il cambio rapido utente filtra anche i genitori finché la
sessione di un figlio resta aperta. Il funzionamento è descritto in
[Utenti filtrati](../README.md#utenti-filtrati).

Nel riquadro *Browser*, **Blocca il DNS sicuro dei browser per gli account filtrati** (attivo per
impostazione predefinita) disattiva il DNS crittografato di Chrome, Edge, Firefox, Brave e Vivaldi
negli account filtrati. Con la protezione installata, sotto l'interruttore compaiono gli account per
cui il blocco è già applicato (oppure *Si applica quando un account filtrato accede a Windows*), i
browser trovati e, con un avviso, quelli che non accettano criteri, come Opera, che si fermano solo
con la categoria Elusione del filtro
([DNS crittografato e VPN](../README.md#dns-crittografato-e-vpn)). Un errore elenca gli account per
cui il blocco non si è potuto applicare.

### Cronologia

![Cronologia WPF](screenshots/ui-history.png)

La protezione registra solo i siti bloccati, quindi la cronologia non ha esito né sorgente. I
filtri si applicano subito: periodo (24 ore, 7 giorni, 30 giorni o date personalizzate; date
invertite vengono scambiate), ricerca del sito (dopo una breve pausa nella digitazione), categoria e
utente; **Azzera filtri**, accanto al numero dei blocchi, li riporta ai valori iniziali. I risultati
sono divisi in pagine di 25 righe, con la tabella Quando / Sito / Categoria / Utente e un riquadro
di dettaglio con sito, categoria, utente e data completa.

L'utente è l'account Windows che usava il computer al momento del blocco
([cosa viene registrato](Database.md#cosa-viene-registrato)); i blocchi registrati prima che la
protezione salvasse l'utente risultano *Non registrato*. Il filtro elenca gli utenti presenti nella
cronologia, con il nome più recente se un account è stato rinominato.

**Esporta CSV** salva tutte le righe che corrispondono ai filtri con le colonne `Timestamp`,
`Domain`, `Category` (chiave), `CategoryName` (nome tradotto) e `User` (nome dell'utente); i valori
che un foglio di calcolo interpreterebbe come formule vengono neutralizzati. La cronologia è letta
con una connessione in sola lettura: consultarla non crea backup e non modifica il database.

### Impostazioni

![Impostazioni WPF](screenshots/ui-settings.png)

- **Generali**: ogni quanti minuti riscaricare gli elenchi (da 5 a 1440).
- **Aspetto**: il tema dell'interfaccia, personale come la lingua ([Tema](#tema)).
- **Avanzate** (sezione richiudibile): prima due righe in sola lettura, **Modalità della
  protezione** (*servizio di Windows*, *attività all'avvio* o *non installata*; su Linux *servizio
  di systemd* e su macOS *servizio di launchd*) e **File delle impostazioni**, con il percorso del
  file in uso; poi server DNS a cui inoltrare le richieste consentite (indirizzo IP con porta
  facoltativa, diverso dal filtro locale), file della cronologia e cartella dei backup con
  **Sfoglia…**, numero di backup da conservare (da 1 a 365) e **Ripristina i valori predefiniti**.

![Manutenzione WPF](screenshots/ui-maintenance.png)

- **Manutenzione della cronologia**: percorso, dimensione e data di modifica del database, poi
  **Verifica integrità** (`PRAGMA integrity_check`), **Crea backup**, **Ripara** (migrazioni
  mancanti se il database è integro, altrimenti ripristino dell'ultimo backup integro o ricreazione
  vuota, con l'esito indicato nel messaggio) ed **Elimina cronologia**, che chiede conferma e, se il
  database è integro, prima ne crea un backup. Il ripristino e l'eliminazione devono sostituire il
  database, che la protezione tiene aperto: vanno eseguiti con la protezione ferma
  ([manutenzione](Database.md#manutenzione)).

## Salvataggio e applicazione delle impostazioni

Le modifiche restano nell'interfaccia finché non vengono salvate. Una barra in basso elenca cosa è
cambiato (per esempio "2 modifiche non salvate: server DNS, Gioco d'azzardo") con due pulsanti:

- **Annulla modifiche** ricarica le impostazioni salvate;
- **Salva e applica** (Ctrl+S) controlla i valori e, se sono validi, salva.

Se un valore non è valido il salvataggio non avviene: il messaggio spiega cosa correggere e
l'interfaccia apre la pagina e il campo da sistemare. Prima di chiudere la finestra, di attivare o
disattivare la protezione o di riavviare come amministratore, le modifiche non salvate vengono
proposte con **Salva**, **Non salvare** e **Annulla**.

Il salvataggio sostituisce `appsettings.json` in modo atomico, conserva i valori che l'interfaccia
non gestisce e tiene la versione precedente come `appsettings.json.backup-<timestamp>` (ultime 10
copie). La lingua non viene scritta nel file.

Se nel frattempo il file è stato sostituito, per esempio da un'installazione avviata da un'altra
finestra, o modificato da un altro programma, il salvataggio non lo sovrascrive: l'interfaccia
ricarica le impostazioni e chiede di ripetere le modifiche. Mentre la protezione viene attivata o
disattivata le impostazioni non sono modificabili, perché la CLI può spostarle nella cartella
protetta.

Durante il salvataggio la barra dei messaggi dice *Salvataggio delle impostazioni in corso…*; su
Linux e macOS è il momento in cui si apre, se serve, la finestra di autenticazione. Dopo il
salvataggio la barra segue la protezione, senza riavvii:

1. *In attesa che la protezione le applichi…*;
2. *La protezione ha ricevuto le impostazioni e sta aggiornando gli elenchi…*;
3. *Impostazioni applicate dalla protezione alle 10:32.*

L'interfaccia legge `status.json`, che il servizio o l'attività scrivono accanto al file delle
impostazioni (vedi [CLI.md](CLI.md)). Se dopo due minuti non c'è conferma compare un avviso; se la
protezione non è installata il messaggio ricorda che le impostazioni verranno usate quando sarà
attivata.

Dopo la prima installazione l'interfaccia legge e salva
`C:\Program Files\ParentalControl\appsettings.json`, cioè il file usato dalla protezione; prima usa
`appsettings.json` accanto all'eseguibile, che l'installazione copia come configurazione iniziale.
La copia installata resta anche dopo la rimozione e non viene sovrascritta da reinstallazioni o
aggiornamenti. La porta del filtro DNS locale non è modificabile dall'interfaccia, perché Windows
interroga i server DNS delle schede di rete solo sulla porta 53: un valore `Tracking.DnsPort`
inserito a mano viene conservato.

## Sola lettura e permessi

La cartella installata è modificabile solo dagli amministratori. Se il file delle impostazioni non
si può modificare, l'interfaccia lo apre in sola lettura: i campi sono disattivati e una barra lo
spiega con il pulsante **Riavvia come amministratore**, che riapre l'interfaccia con la richiesta
UAC mantenendo la lingua scelta.

Se il file delle impostazioni non è valido (JSON malformato o un valore del tipo sbagliato),
l'interfaccia mostra i valori predefiniti in sola lettura, indica il problema, con il testo
originale dell'errore in **Dettagli**, e non sovrascrive mai il file: va corretto a mano o
ripristinato da un backup.

**Attiva la protezione** esegue `ParentalControl.exe --install-task`; **Disattiva** esegue
`--uninstall-service` o `--uninstall-task` a seconda di come è installata e ripristina i DNS delle
schede di rete. Entrambi chiedono l'elevazione UAC; la CLI deve trovarsi nella stessa cartella
dell'interfaccia. Se la richiesta UAC viene rifiutata, la barra dei messaggi mostra un avviso, non
un errore: *Autorizzazione annullata: non è cambiato nulla.* Se invece la CLI non riesce, il
messaggio dice cosa non è riuscito (per esempio *La protezione non è stata attivata: l'installazione
non è riuscita.*) e **Dettagli** riporta il comando, il codice di uscita, anche in esadecimale se il
processo si è arrestato in modo anomalo, e ciò che il comando ha scritto. Windows però restituisce
solo il codice di uscita di un comando eseguito come amministratore: i dettagli ricordano allora che
di solito la causa è nel Visualizzatore eventi, in **Registri di Windows > Applicazione**.

Con i permessi predefiniti la cronologia e la verifica del database funzionano anche senza
elevazione, mentre **Crea backup**, il ripristino di **Ripara** ed **Elimina cronologia** richiedono
l'interfaccia avviata come amministratore ([permessi](Database.md#permessi)).

## Lingua

Il selettore in alto offre italiano, inglese britannico (`en-GB`), spagnolo e francese. La lingua è
una preferenza personale di ogni utente Windows, salvata in
`%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: cambiarla non richiede permessi e non modifica
le impostazioni condivise. All'avvio la lingua è scelta in quest'ordine:

1. l'argomento `--ui-language <cultura>` (usato dal riavvio come amministratore);
2. la preferenza dell'utente;
3. `ParentalControl.Ui.Language` in `appsettings.json`, come valore iniziale per i nuovi utenti;
4. italiano.

Date e ore sono mostrate nell'ora locale e nel formato della lingua scelta, per l'inglese quello
britannico (giorno/mese/anno, 24 ore); anche i nomi delle categorie predefinite sono tradotti.

Le versioni precedenti indicavano l'inglese con `en-US`, che viene letto come `en-GB` ovunque si
trovi: nella preferenza dell'utente, in `--ui-language` e in `ParentalControl.Ui.Language` o
`ParentalControl.Ui.Languages`, che gli aggiornamenti non riscrivono. Solo un elenco che contiene
entrambi i codici mantiene `en-US` come lingua a sé.

Le lingue sono elencate in `ParentalControl.Ui.Languages`; ogni voce contiene codice cultura, nome
visualizzato e nome del flag PNG. I testi sono caricati da
`src/UI.Core/Localization/Locales/<cultura>.json`: per aggiungere una lingua bastano la voce in
configurazione e il relativo file JSON, senza ricompilare. Se il file o una chiave mancano viene
usato l'italiano. Ogni file di localizzazione può definire anche:

- `Name`: nome visualizzato nel selettore;
- `Flag`: nome di un'immagine locale, percorso assoluto o relativo, URI `file://` o `pack://`.

I metadati della localizzazione prevalgono su `ParentalControl.Ui.Languages`. Le immagini relative
vengono cercate nella cartella di installazione e poi in `Assets/Flags`; se mancano viene usato il
globo predefinito.

## Tema

In **Impostazioni > Aspetto** si sceglie il tema dell'interfaccia: **Come Windows** (predefinito),
**Chiaro** o **Scuro**. Come la lingua, è una preferenza personale di ogni utente Windows, salvata
in `%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: si applica subito, senza
**Salva e applica**, si può cambiare anche in sola lettura e non modifica `appsettings.json`.
All'avvio il tema è scelto in quest'ordine:

1. l'argomento `--ui-theme <system|light|dark>` (usato dal riavvio come amministratore);
2. la preferenza dell'utente;
3. **Come Windows**.

**Come Windows** segue la modalità delle app scelta in Windows
(**Impostazioni > Personalizzazione > Colori**), anche quando cambia con la finestra aperta. Con il
tema scuro diventa scura anche la barra del titolo della finestra.

![Panoramica WPF con il tema scuro](screenshots/ui-dashboard-dark.png)

I colori sono in `src/UI.WPF/Themes/Light.xaml` e `Themes/Dark.xaml`, con le stesse chiavi: gli
stili li usano tramite `DynamicResource`, quindi cambiare tema sostituisce solo il dizionario dei
colori. Il tema scuro è composto, non ottenuto invertendo quello chiaro: i pannelli sono più chiari
della pagina e l'accento diventa un riempimento chiaro con il testo scuro. In entrambi i temi il
testo ha un contrasto di almeno 4,5:1, e bordi, icone e indicatori di focus di almeno 3:1.

## Tastiera e accessibilità

| Tasti | Azione |
|---|---|
| Ctrl+1 … Ctrl+5 | apre Panoramica, Protezione, Utenti, Cronologia, Impostazioni |
| Ctrl+S | salva e applica le modifiche |
| F5 | aggiorna lo stato, o la cronologia se è aperta |
| F1 | apre questa guida nel browser |
| Invio nel campo del sito | blocca il sito |
| Esc nelle finestre di conferma | annulla |

- La barra dei messaggi è una regione live: i lettori di schermo annunciano ogni nuovo messaggio
  senza spostare il focus, e il pulsante **Dettagli**, quando c'è, segue il messaggio.
- I titoli di pagina e di sezione sono esposti come intestazioni; ogni campo è associato alla sua
  etichetta e il messaggio di errore è letto come testo di aiuto del campo.
- Gli interruttori sono caselle di controllo con il nome della categoria o dell'account; le righe
  della tabella, le voci degli elenchi e i pulsanti di rimozione dei siti hanno un nome leggibile.
  Le icone sono nascoste ai lettori di schermo.
- Il focus da tastiera è sempre visibile. Il testo ha un contrasto di almeno 4,5:1, i bordi dei
  campi e gli interruttori di almeno 3:1, e gli stati usano sempre icona e testo oltre al colore.
- Le finestre di conferma e quella dei dettagli mostrano nella barra del titolo il nome
  dell'applicazione; la domanda, o *Dettagli dell'errore*, è il titolo nel corpo della finestra ed è
  il nome che i lettori di schermo annunciano quando la finestra si apre.
- Nelle conferme distruttive (disattivazione, eliminazione della cronologia) il pulsante
  predefinito è Annulla.

## Linux e macOS

Su Linux e macOS l'interfaccia è `src/UI.Avalonia`: replica questa con Avalonia, sullo stesso view
model, con le stesse pagine, colori, temi, lingue e scorciatoie. Arriverà con i pacchetti della
fase 5b del piano; per provarla: `dotnet run --project src/UI.Avalonia`. Cambia solo ciò che
dipende dal sistema:

- il carattere è Inter, incluso nel programma, e le icone sono disegnate a linee: Segoe UI e i suoi
  glifi esistono solo su Windows;
- l'interfaccia non diventa mai root e non si riavvia come amministratore. Le impostazioni
  installate, di root, restano modificabili e una barra avvisa che il salvataggio chiederà
  l'autenticazione di un amministratore. **Salva e applica**, **Attiva la protezione**,
  **Disattiva** e la manutenzione della cronologia avviano la CLI accanto all'interfaccia con
  `pkexec` su Linux, che mostra la finestra di polkit, e con la finestra delle credenziali di
  macOS; chiudere la finestra senza autenticarsi non cambia nulla. Le impostazioni di una copia
  estratta dall'archivio, che appartengono all'utente, si salvano senza autenticazione;
- gli account sono quelli di `getent passwd` su Linux e di `dscl` su macOS, con i SID
  `S-1-22-1-<uid>`; l'account che usa l'interfaccia è sempre nell'elenco;
- la cronologia è leggibile solo dagli account amministratori
  ([permessi](Database.md#linux-e-macos));
- i testi che nominano Windows hanno una variante per Linux e macOS: per esempio il tema
  **Come il sistema** o **Come macOS** al posto di **Come Windows**;
- **Guida** e F1 aprono la guida nel browser dell'utente con `xdg-open` su Linux e con `open` su
  macOS;
- su macOS il menu dell'applicazione ha le voci **Nascondi ParentalControl**, **Nascondi altre**,
  **Mostra tutte** ed **Esci da ParentalControl** nella lingua dell'interfaccia, con le scorciatoie
  del sistema (⌘H, ⌥⌘H, ⌘Q), perché Avalonia le scriverebbe in inglese; non c'è il menu Servizi.

Con Orca 46 i lettori di schermo leggono tutta l'interfaccia, tranne i nuovi messaggi della barra
in basso: su Linux Avalonia non annuncia le regioni live, quindi l'esito di un'azione non viene
letto da solo. Con Orca 48 e 50 i menu a tendina non annunciano il valore scelto, e
Orca 51 non legge le applicazioni Avalonia: sono limiti di Avalonia, segnalati in
[AvaloniaUI/Avalonia#22251](https://github.com/AvaloniaUI/Avalonia/issues/22251) e
[AvaloniaUI/Avalonia#22697](https://github.com/AvaloniaUI/Avalonia/issues/22697). La correzione in
prova [AvaloniaUI/Avalonia#22705](https://github.com/AvaloniaUI/Avalonia/pull/22705) fa leggere di
nuovo l'interfaccia a Orca 51.

## Architettura

```mermaid
flowchart LR
    subgraph UI["ParentalControl.UI.WPF"]
        Window["MainWindow (solo collegamenti)"]
        Desktop["Desktop/<br/>WpfUserDialogs · WindowsDesktopSession<br/>WindowsUserAccounts · ConfirmationDialog · DetailsDialog<br/>WindowsThemeService · WindowTitleBar<br/>DesktopComposition"]
    end

    subgraph Core["ParentalControl.UI.Core"]
        ViewModel["MainViewModel<br/>Settings · Protection · History · Theme"]
        Services["MainViewModelServices"]
        Preferences["UserPreferences"]
    end

    subgraph Management["ParentalControl.Management"]
        TaskService["TaskSchedulerService"]
        Probe["DnsProbe"]
        Status["ServiceStatusFile"]
        Query["TrackingQueryService"]
        Maintenance["TrackingMaintenanceService"]
    end

    Window --> ViewModel
    ViewModel --> Services
    Desktop -->|dialoghi, sessione, account e tema| Services
    Services --> Preferences
    Services --> TaskService
    Services --> Probe
    Services --> Query
    Services --> Maintenance
    ViewModel -->|legge| Status
    TaskService -->|"ParentalControl.exe (UAC)"| CLI["CLI"]
    Query -->|sola lettura| SQLite[("SQLite")]
    Maintenance --> SQLite
```

`MainViewModel` è diviso in file parziali (impostazioni, utenti, tema, stato della protezione,
cronologia, cattura degli screenshot) e riceve tutto ciò che tocca il computer da
`MainViewModelServices`: file delle impostazioni, CLI, dialoghi, sessione Windows, account del
computer, preferenze, tema di Windows, sonda DNS, orologio e attese.
`MainWindow.xaml.cs` contiene solo collegamenti: dimensione iniziale adattata allo schermo,
chiusura, focus, lingua, barra del titolo e regione live.

```mermaid
sequenceDiagram
    actor Genitore
    participant VM as MainViewModel
    participant File as appsettings.json
    participant Prot as Servizio o attività
    participant Stato as status.json

    Genitore->>VM: Salva e applica (Ctrl+S)
    VM->>VM: Valida i valori
    VM->>File: Backup e sostituzione atomica
    Prot->>File: Rileva la modifica
    Prot->>Stato: SettingsLoadedAt
    VM->>Stato: Legge ogni secondo (al massimo 2 minuti)
    Prot->>Prot: Siti e copie degli elenchi subito nel filtro DNS
    Prot->>Prot: Elenchi nuovi scaricati insieme, ognuno appena arriva, poi hosts
    Prot->>Stato: SettingsAppliedAt
    VM-->>Genitore: Impostazioni applicate alle 10:32
```

```mermaid
classDiagram
    class MainViewModel {
        +SelectedPageIndex
        +ProtectionState
        +HasUnsavedChanges
        +CanEditSettings
        +SaveSettingsCommand
        +DiscardChangesCommand
        +ActivateProtectionCommand
        +DeactivateProtectionCommand
        +ConfirmPendingChanges()
        +InitializeAsync()
    }
    class MainViewModelServices
    class IUserDialogs
    class IDesktopSession
    class IUserAccounts
    class IThemeService
    class UserPreferences
    class CategorySettingViewModel
    class UserAccountViewModel
    class SettingsSnapshot
    class CategoryCatalog

    MainViewModel --> MainViewModelServices
    MainViewModelServices --> IUserDialogs
    MainViewModelServices --> IDesktopSession
    MainViewModelServices --> IUserAccounts
    MainViewModelServices --> IThemeService
    MainViewModelServices --> UserPreferences
    MainViewModel --> CategorySettingViewModel
    MainViewModel --> UserAccountViewModel
    MainViewModel --> SettingsSnapshot
    CategorySettingViewModel --> CategoryCatalog
```

## Test

Tutta la logica dell'interfaccia è nel view model e nelle classi di supporto, verificate dai test
`MainViewModelTests`, `UiCoreTests` e `UiHelperTests` con servizi simulati: nessun test apre finestre, avvia
processi elevati, usa la rete o il profilo dell'utente, e i file vengono creati in cartelle
temporanee. Un test controlla che ogni testo usato da XAML e view model esista in tutte e quattro
le lingue e che nessun testo abbia lettere accentate rovinate da una codifica sbagliata.

I due temi sono verificati allo stesso modo: definiscono gli stessi colori con il contrasto
richiesto, e gli stili di tooltip, menu, calendario e barre di scorrimento, che gli screenshot non
mostrano, si costruiscono senza errori.

Restano esclusi dalla copertura, come in SonarCloud e Codecov, solo gli adattatori sottili verso il
desktop: `App.xaml.cs`, `MainWindow.xaml.cs` e la cartella `src/UI.WPF/Desktop/`; per Avalonia
`Program.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`, `Capture.cs` e la cartella
`src/UI.Avalonia/Desktop/`.

Gli screenshot si rigenerano con dati di esempio, senza leggere né modificare il computer:

```powershell
.\ParentalControl.UI.WPF.exe --capture-ui --capture-tab <dashboard|protezione|cronologia|impostazioni|utenti|manutenzione> `
  --capture-output <file.png> --ui-language it-IT [--ui-theme dark]
```

Gli screenshot ignorano le preferenze e il tema di Windows del computer che li cattura: sono chiari,
salvo con `--ui-theme dark`, usato per `ui-dashboard-dark.png`.

L'interfaccia di Linux e macOS ha i suoi test in `src/Tests.Avalonia`, che disegnano la finestra
senza schermo su ogni sistema del CI: ogni pagina nei due temi senza errori di binding, un nome per
ogni controllo che riceve il focus, il cambio di lingua con la finestra aperta, il focus sul campo
da correggere, il pulsante sicuro e il nome delle conferme, la finestra dei dettagli di un errore,
le barre in basso visibili con la finestra alla dimensione minima, l'attesa nel riquadro dello stato
e i calendari e i menu di Fluent con i colori dei temi. Altri due test controllano che i temi
abbiano i colori di WPF e che ogni testo dello XAML esista nelle quattro lingue. Gli screenshot si
generano con le stesse opzioni, anche su un computer senza schermo:

```bash
dotnet run --project src/UI.Avalonia -c Release -- --capture-ui --capture-tab dashboard \
  --capture-output ui-dashboard.png --ui-language it-IT
```

Nel laboratorio, `packaging/linux/lab/run_ui.sh` prova la finestra reale su X11 con AT-SPI e Orca,
in WSL e nei contenitori di Ubuntu 24.04, Debian 13 e Fedora 44 e 45; lo scenario `interface` del
laboratorio macOS fa lo stesso sui runner con l'API di accessibilità di macOS. Nelle VM desktop
di Ubuntu 26.04 e Fedora 44, `packaging/linux/lab/hyperv/Invoke-InterfaceTest.ps1` usa
l'interfaccia nella sessione GNOME del figlio come farebbe un genitore, con la vera finestra di
polkit: la chiude, poi si autentica, attiva la protezione, salva una categoria e la disattiva,
senza una seconda richiesta della password nei cinque minuti di `auth_admin_keep`.
