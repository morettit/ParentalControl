# CLI

**Lingue:** [English](CLI.en.md) | [Español](CLI.es.md) | [Français](CLI.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Comandi](#comandi)
- [Comandi di protezione](#comandi-di-protezione)
- [Comandi del task e del servizio](#comandi-del-task-e-del-servizio)
- [Comandi del database](#comandi-del-database)
- [Salvare le impostazioni](#salvare-le-impostazioni)
- [Linux](#linux)
- [macOS (anteprima)](#macos-anteprima)
- [Output, codici e privilegi](#output-codici-e-privilegi)
- [Esempi](#esempi)

## Panoramica

Il pacchetto CLI usa lo stesso core del pacchetto full con UI WPF. Non apre una finestra desktop:
ogni operazione viene eseguita dal terminale e termina con un codice di uscita. Funziona anche su
[Linux](#linux) e, in anteprima, su [macOS](#macos-anteprima).

## Comandi

| Comando | Descrizione | Privilegi |
|---|---|---|
| `--help` | Mostra i comandi disponibili | Nessuno |
| `--status` | Restituisce stato tracking, database e hosts | Nessuno |
| `--block-now` | Applica subito le blocklist configurate | Amministratore |
| `--unblock-now` | Rimuove i blocchi gestiti | Amministratore |
| `--integrity-check` | Verifica l'integrità del database | Nessuno |
| `--backup-db` | Crea un backup del database | Amministratore |
| `--repair-db` | Ripara il database o lo ripristina da un backup | Amministratore |
| `--reset-db --yes` | Svuota la cronologia ricreando il database | Amministratore |
| `--save-settings <file> --expected-sha256 <hash>` | Sostituisce le impostazioni con un file controllato | Amministratore |
| `--install-task` | Crea il task all'avvio come SYSTEM | Amministratore |
| `--uninstall-task` | Rimuove il task e annulla i criteri dei browser | Amministratore |
| `--install-service` | Installa il servizio Windows | Amministratore |
| `--uninstall-service` | Rimuove il servizio Windows e annulla i criteri dei browser | Amministratore |

## Comandi di protezione

`--block-now` scarica o usa le blocklist cache, normalizza i domini, aggiorna il file hosts e
stampa il numero di domini bloccati. Una fonte non scaricabile e senza copia in cache viene
saltata, quindi le altre categorie vengono comunque applicate. Con account esenti dal filtro il
file hosts riceve solo le categorie bloccate per tutti, e se nessuna lo è i blocchi gestiti vengono
rimossi: il file hosts vale per ogni account, mentre le altre categorie sono bloccate dalla
protezione installata ([utenti filtrati](../README.md#utenti-filtrati)). Senza elevazione termina
con codice `5`.
`--unblock-now` rimuove esclusivamente le righe inserite dal software.

La CLI legge `appsettings.json` accanto all'eseguibile; le chiavi assenti mantengono i valori
predefiniti incorporati nell'eseguibile.

## Comandi del task e del servizio

`--install-task` crea `ParentalControl Startup` con avvio al boot, utente SYSTEM e privilegi
elevati. `--uninstall-task` elimina solo il task gestito dall'applicazione.

`--install-service` registra il servizio automatico e aggiunge le regole DNS/firewall.
`--uninstall-service` ferma e elimina il servizio.

Entrambi i comandi di installazione copiano prima l'applicazione in
`C:\Program Files\ParentalControl`. Da una compilazione in più file copiano la cartella
dell'eseguibile, senza i file che la protezione scrive durante l'esecuzione. Dagli eseguibili in
un unico file di una [release](../README.md#download) copiano solo l'eseguibile, installato come
`ParentalControl.exe`, e i file della release accanto a esso: l'interfaccia, i testi e un
`appsettings.json` con la sezione `ParentalControl`. Gli altri file della stessa cartella, per
esempio Download, restano dove sono. La UI attiva la protezione eseguendo `--install-task` e la
disattiva con `--uninstall-service` se è installata come servizio, altrimenti con
`--uninstall-task`, sempre con la richiesta di elevazione UAC.

I comandi di rimozione aspettano che la protezione sia terminata, ripristinano il DNS delle schede
di rete, rimuovono le regole firewall e annullano i criteri dei browser impostati negli account
filtrati, ripristinando i valori e i permessi precedenti
([DNS crittografato e VPN](../README.md#dns-crittografato-e-vpn)): il profilo di un account non
collegato viene caricato per il tempo della pulizia. Stampano il numero di account ripuliti ed
elencano per SID quelli il cui profilo non si è potuto modificare: i loro criteri restano sotto
`HKEY_USERS\<SID>\Software\Policies` e in `browser-policies.json`, così una rimozione successiva
può riprovare.

Il task e il servizio rileggono `C:\Program Files\ParentalControl\appsettings.json` entro pochi
secondi da ogni salvataggio: non serve reinstallarli né riavviarli, salvo per cambiare
`Tracking.DnsPort`. Una reinstallazione aggiorna l'applicazione ma conserva il file delle
impostazioni già presente: per passare a una nuova versione si rimuove la protezione e la si
installa con il nuovo eseguibile, oppure la si disattiva e riattiva dalla nuova interfaccia.

Accanto al file delle impostazioni il task o il servizio scrivono `status.json`: quando hanno
letto le impostazioni, quando hanno finito di applicarle, quando hanno aggiornato gli elenchi,
quanti domini bloccano e in quali account sono in vigore i criteri dei browser. L'interfaccia lo
usa per confermare che un salvataggio è in vigore. Il file è solo informativo: un errore di
scrittura non ferma la protezione e le reinstallazioni non lo copiano. Nella stessa cartella
`browser-policies.json` annota cosa la protezione ha cambiato nei profili degli account, per
poterlo annullare; anche questo file è conservato dalle reinstallazioni.

## Comandi del database

I comandi agiscono sul database indicato da `Tracking.DatabasePath` in `appsettings.json` accanto
all'eseguibile; il funzionamento è descritto in [Database.md](Database.md#manutenzione).

- `--integrity-check` esegue `PRAGMA integrity_check` in sola lettura e stampa
  `Database integrity: OK` (codice `0`) oppure `Database integrity: INVALID` (codice `1`). Se il
  database non esiste lo crea vuoto.
- `--backup-db` crea una copia coerente con `SqliteConnection.BackupDatabase` in
  `Tracking.BackupDirectory`, conserva i `Tracking.BackupCount` backup più recenti e stampa il
  percorso della copia.
- `--repair-db` crea il database se manca; se è integro applica solo le migrazioni mancanti; se è
  danneggiato ripristina il backup integro più recente, provando i precedenti se serve, o in
  mancanza lo ricrea vuoto. Stampa quale recupero è stato applicato.
- `--reset-db --yes` crea un backup se il database è integro, poi elimina database, `-wal` e
  `-shm` e lo ricrea vuoto. Senza `--yes` termina con codice `2` e non tocca nulla.

Con i percorsi predefiniti i file del database appartengono alla protezione (SYSTEM): servono i
privilegi di amministratore per ruotare i backup, applicare migrazioni e ripristinare, ricreare o
eliminare il database. Verifica, backup e riparazione di un database integro funzionano anche con
la protezione in esecuzione; ripristino ed eliminazione invece falliscono finché la protezione
tiene aperto il database. In caso di errore (database in uso o permessi insufficienti) il comando
scrive il motivo su stderr, suggerisce di fermare il servizio o il task e di riprovare da un
terminale elevato, e termina con codice `1` senza interrompersi con un'eccezione.

## Salvare le impostazioni

`--save-settings <file> --expected-sha256 <hash>` sostituisce le impostazioni lette dalla CLI con
il contenuto di `<file>`. Serve alle interfacce che non possono scrivere le impostazioni
installate: su Linux e macOS appartengono a root, e l'interfaccia avvierà la CLI chiedendo la
password di un amministratore. Prima di scrivere, il comando:

1. termina con codice `5` senza i privilegi di amministratore (root su Linux e macOS);
2. rifiuta un collegamento simbolico e un file oltre 1 MiB;
3. controlla che il file sia JSON valido, con l'oggetto `ParentalControl` e valori dei tipi
   attesi, come li legge la protezione: altrimenti termina con codice `2`;
4. confronta lo SHA-256 delle impostazioni attuali con `<hash>`, vuoto se il file non esiste: se
   sono cambiate dopo che l'interfaccia le ha lette termina con codice `3` e non scrive nulla.

Poi salva come l'interfaccia: una copia di backup con data e ora (restano le dieci più recenti) e
la sostituzione atomica del file, leggibile da tutti gli utenti (`0644`) su Linux e macOS. I
messaggi non riportano mai il contenuto del file ricevuto. La protezione in esecuzione applica le
nuove impostazioni entro pochi secondi.

## Linux

Dalla versione 2.1.0 ogni [release](../README.md#download) pubblica la CLI per Ubuntu 22.04 e
successive, Debian 13 e Fedora 43 e successive, su x64 e arm64. I file della 2.1.0:

| Contenuto | x64 | arm64 |
|---|---|---|
| Archivio con eseguibile, libreria SQLite, impostazioni e licenza | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz) | [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) |
| Pacchetto per Ubuntu e Debian | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb) | [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) |
| Pacchetto per Fedora | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm) | [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) |

Il pacchetto installa il programma in `/opt/parentalcontrol`, il comando `parentalcontrol`,
l'unità systemd e le impostazioni in `/etc/parentalcontrol/appsettings.json`, ma non attiva la
protezione: come su Windows, la attivano i genitori.

```bash
sudo apt install ./parentalcontrol-cli_2.1.0-1_amd64.deb    # Ubuntu e Debian
sudo dnf install ./parentalcontrol-cli-2.1.0-1.x86_64.rpm   # Fedora
sudo parentalcontrol --install-service
```

I pacchetti non sono firmati: si verificano con
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt)
e con le attestazioni della release
([Download](../README.md#download)). Fedora 45, che controlla le firme dei pacchetti RPM, li
installa con `dnf` avvisando che ha saltato i controlli OpenPGP, mentre `rpm -i` li rifiuta.

Dall'archivio, estratto senza privilegi:

```bash
tar -xzf ParentalControl-CLI-v2.1.0-linux-x64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-linux-x64/ParentalControl --install-service
```

`--install-service`, come `--install-task`, che su Linux fa lo stesso:

1. copia il programma in `/opt/parentalcontrol`, dove solo root può scrivere, e le impostazioni in
   `/etc/parentalcontrol` se mancano, leggibili da tutti (`0644`); installato dall'archivio,
   aggiunge il comando `parentalcontrol` in `/usr/local/bin`;
2. registra e avvia l'unità `parentalcontrol.service`, che parte con il computer e riparte se si
   ferma;
3. carica la tabella `inet parentalcontrol` di nftables: le richieste DNS (porta 53) di ogni
   account tranne root vanno al filtro, in ascolto su `127.0.0.1:5300` (`Tracking.DnsPort`), e il
   DNS su TLS (porta 853) è rifiutato; il servizio ricarica la tabella a ogni avvio;
4. disattiva il DNS sicuro dei browser con i loro criteri di sistema: Chrome, Chromium, anche come
   snap, Edge, Brave, Vivaldi e Firefox, anche come Flatpak; Opera e i browser Chromium di Flatpak
   non hanno questi criteri, e `status.json` li elenca;
5. controlla che il filtro risponda entro 30 secondi; altrimenti termina con codice `1` e indica
   il registro da consultare.

`--uninstall-service` (o `--uninstall-task`) ferma e disattiva l'unità e rimuove la tabella di
nftables, i criteri dei browser e le righe di `/etc/hosts`: programma, comando, impostazioni e
cronologia restano. La rimozione del pacchetto esegue prima `--uninstall-service`:
`sudo apt remove parentalcontrol-cli` conserva impostazioni e cronologia,
`sudo apt purge parentalcontrol-cli` le elimina insieme agli elenchi scaricati e
`sudo dnf remove parentalcontrol-cli` conserva la cronologia e mette da parte le impostazioni
modificate in `appsettings.json.rpmsave`. Un aggiornamento del pacchetto conserva le impostazioni
e riavvia con il nuovo programma la protezione attiva.

| Cosa | Dove |
|---|---|
| Programma | `/opt/parentalcontrol/ParentalControl` |
| Impostazioni | `/etc/parentalcontrol/appsettings.json` |
| Stato, cronologia e backup | `/var/lib/parentalcontrol` |
| Elenchi scaricati | `/var/cache/parentalcontrol/lists` |
| Registro | `journalctl -u parentalcontrol.service` |

Gli altri comandi funzionano come su Windows, con `sudo` al posto di un terminale da
amministratore: cronologia e impostazioni appartengono a root. `--repair-db` e `--reset-db`
fermano la protezione per il tempo dell'operazione e poi la riavviano.

Gli stessi file si producono in locale con PowerShell 7: lo script scarica nfpm, ne verifica lo
SHA-256 e li scrive in `release/linux-x64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime linux-x64   # oppure linux-arm64
```

## macOS (anteprima)

Dalla versione 2.1.0 ogni [release](../README.md#download) pubblica in anteprima la CLI per macOS
15 e successivi, sui Mac Apple Silicon (arm64) e Intel (x64): l'archivio con
eseguibile, libreria SQLite, impostazioni e licenza, per la 2.1.0
[`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz)
per i Mac Apple Silicon e
[`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz)
per quelli Intel. Il programma e la libreria hanno una firma ad hoc, senza
certificato, come Apple Silicon richiede a ogni programma, ma non sono notarizzati da Apple: un
archivio scaricato con un browser è in quarantena e macOS può bloccare il programma che se ne
estrae. Un archivio scaricato con `curl` non è in quarantena:

```bash
curl -LO https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
tar -xzf ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-macos-arm64/ParentalControl --install-service
```

Scaricato con un browser, l'archivio va prima tolto dalla quarantena:
`xattr -d com.apple.quarantine ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`. È un'anteprima: le
prove automatiche girano sui Mac virtuali di GitHub con macOS 15 e 26, su quelli Intel a ogni
modifica e su quelli Apple Silicon ogni notte e a ogni release, non ancora su un Mac reale; chi la
prova può raccontare com'è andata con il modulo
[Prova su macOS](https://github.com/morettit/ParentalControl/issues/new?template=macos.yml).

`--install-service`, come `--install-task`, che su macOS fa lo stesso:

1. copia il programma e la libreria SQLite in `/Library/Application Support/ParentalControl`,
   dove solo root può scrivere, e le impostazioni se mancano, leggibili da tutti (`0644`); aggiunge
   il comando `parentalcontrol` in `/usr/local/bin`;
2. registra e avvia il demone launchd `io.github.morettit.parentalcontrol`, che parte con il
   computer e riparte se si ferma;
3. annota i server DNS di ogni servizio di rete, anche di quelli disattivati, e li sostituisce con
   `127.0.0.1`: il filtro ascolta sulla porta 53 (`Tracking.DnsPort`), l'unica che macOS sa usare;
   il demone ricontrolla ogni minuto, per i servizi aggiunti dopo, come un iPhone o un adattatore
   USB, e per quelli cambiati a mano. A differenza di Linux, il DNS su TLS non viene rifiutato: la
   categoria `bypass` blocca i nomi dei servizi noti;
4. disattiva il DNS sicuro di Firefox con le sue preferenze di sistema e prepara il profilo
   `ParentalControl-Browsers.mobileconfig`, che lo disattiva in Chrome, Edge, Chromium, Brave e
   Vivaldi. macOS non lascia installare un profilo a un programma: un genitore lo apre con
   `open "/Library/Application Support/ParentalControl/ParentalControl-Browsers.mobileconfig"` e
   lo approva una volta in Impostazioni di Sistema > Generali > Gestione dispositivi; finché manca,
   `status.json` elenca questi browser tra quelli non gestiti, con Opera;
5. controlla che il filtro risponda entro 30 secondi; altrimenti termina con codice `1` e indica
   il registro da consultare.

Conta solo l'account davanti allo schermo: con il cambio rapido utente gli altri account restano
collegati in secondo piano e non contano, quindi `AnySession` vale come `ActiveSession`.

`--uninstall-service` (o `--uninstall-task`) ferma e rimuove il demone, restituisce a ogni
servizio di rete i suoi server DNS, o quelli del DHCP, ripristina le preferenze di Firefox e toglie
il profilo preparato e le righe di `/etc/hosts`: programma, comando, impostazioni e cronologia
restano. Un profilo già approvato resta finché un genitore non lo rimuove in Impostazioni di
Sistema > Generali > Gestione dispositivi, come ricorda il comando.

| Cosa | Dove |
|---|---|
| Programma, impostazioni e stato | `/Library/Application Support/ParentalControl` |
| Cronologia e backup, riservati a root e al gruppo admin | `data` e `backups` nella stessa cartella |
| Elenchi scaricati | `lists` nella stessa cartella |
| Demone | `/Library/LaunchDaemons/io.github.morettit.parentalcontrol.plist` |
| Registro | `/Library/Logs/ParentalControl/service.log`, che il demone ruota da sé (cinque file da 1 MB); `output.log` raccoglie gli errori dell'avvio |

Gli altri comandi funzionano come su Linux, con `sudo`. `--repair-db` e `--reset-db` fermano la
protezione per il tempo dell'operazione e poi la riavviano.

Lo stesso archivio si produce in locale con PowerShell 7 su un Mac, perché `codesign` firma il
programma e la libreria: lo script lo scrive in `release/osx-arm64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime osx-arm64   # oppure osx-x64
```

## Output, codici e privilegi

- `--status` e i comandi manutenzione restituiscono JSON o testo leggibile;
- gli errori vengono scritti su stderr;
- `0`: successo;
- `1`: operazione fallita;
- `2`: conferma mancante o input non valido;
- `3`: impostazioni cambiate dopo la lettura (`--save-settings`);
- `5`: privilegi amministratore richiesti.

## Esempi

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```

## Comandi

```text
--help
--status
--integrity-check
--backup-db
--repair-db
--reset-db --yes
--save-settings <file> --expected-sha256 <hash>
--install-task
--uninstall-task
--install-service
--uninstall-service
--block-now
--unblock-now
```

Gli output amministrativi sono in JSON dove applicabile e gli errori vengono scritti su stderr.
