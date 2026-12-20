# CLI

**Lingue:** [English](CLI.en.md) | [Español](CLI.es.md) | [Français](CLI.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Comandi](#comandi)
- [Comandi di protezione](#comandi-di-protezione)
- [Comandi del task e del servizio](#comandi-del-task-e-del-servizio)
- [Comandi del database](#comandi-del-database)
- [Salvare le impostazioni](#salvare-le-impostazioni)
- [Output, codici e privilegi](#output-codici-e-privilegi)
- [Esempi](#esempi)

## Panoramica

Il pacchetto CLI usa lo stesso core del pacchetto full con UI WPF. Non apre una finestra desktop:
ogni operazione viene eseguita dal terminale e termina con un codice di uscita.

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
