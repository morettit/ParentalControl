# Database

**Lingue:** [English](Database.en.md) | [Español](Database.es.md) | [Français](Database.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Cosa viene registrato](#cosa-viene-registrato)
- [Impostazioni](#impostazioni)
- [Schema](#schema)
- [Scrittura](#scrittura)
- [Retention](#retention)
- [Apertura e recovery](#apertura-e-recovery)
- [Backup](#backup)
- [Lettura dall'interfaccia](#lettura-dallinterfaccia)
- [Manutenzione](#manutenzione)
- [Permessi](#permessi)
- [Migrazioni SQL](#migrazioni-sql)

## Panoramica

La cronologia dei blocchi è un database SQLite locale: non serve un server di database.

| Elemento | Percorso predefinito |
|---|---|
| Database | `C:\ProgramData\ParentalControl\data\tracking.db` |
| File di lavoro di SQLite | `tracking.db-wal` e `tracking.db-shm`, accanto al database |
| Backup | `C:\ProgramData\ParentalControl\backups\tracking-*.db` |

- La protezione (task all'avvio o servizio, eseguita come SYSTEM) è l'unica a scrivere gli eventi:
  apre il database all'avvio e lo tiene aperto finché resta in esecuzione.
- L'interfaccia legge la cronologia con connessioni in sola lettura.
- Verifica, backup, riparazione ed eliminazione si eseguono dall'interfaccia o dalla CLI.

Il database usa il journal WAL con `synchronous=NORMAL`: una transazione confermata sopravvive a un
arresto anomalo del programma, mentre un'interruzione di corrente o un crash del sistema operativo
possono far perdere le ultime transazioni, senza danneggiare il database.

## Cosa viene registrato

Per ogni richiesta DNS bloccata dal filtro DNS locale vengono salvati data e ora UTC, nome
richiesto, categoria e utente Windows che usava il computer (SID e nome dell'account). Le richieste
consentite non vengono salvate e il database non contiene programma, indirizzi IP o indirizzi
completi delle pagine.

- Ogni richiesta bloccata è una riga: aprire un sito può produrne più d'una (per esempio richieste
  `A`, `AAAA` e `HTTPS`, o tentativi ripetuti). I conteggi sono richieste DNS, non visite.
- Windows conserva per breve tempo le risposte di blocco nella propria cache: le richieste ripetute
  in quel periodo non arrivano al filtro e non vengono registrate.
- Con `UpdateHostsFile` attivo (impostazione predefinita) i domini bloccati sono scritti anche nel
  file `hosts` e Windows li risolve da lì senza interrogare il server DNS
  ([client DNS di Windows](https://learn.microsoft.com/troubleshoot/windows-client/networking/troubleshoot-dns-client-resolution-issues)):
  quei blocchi avvengono ma non vengono registrati. Il filtro registra le richieste che lo
  raggiungono, per esempio i sottodomini non elencati nel file `hosts`. Con account esenti il file
  `hosts` contiene solo le categorie bloccate per tutti
  ([utenti filtrati](../README.md#utenti-filtrati)), quindi i blocchi delle altre categorie passano
  tutti dal filtro e vengono registrati.
- Windows non indica al filtro DNS quale account ha inviato la richiesta: viene registrato l'utente
  della sessione attiva al momento del blocco, preferendo la console. Con il cambio rapido utente,
  una richiesta di un programma rimasto aperto nella sessione in background di un altro account
  viene attribuita a chi usa il computer. Senza nessuno collegato l'utente resta vuoto, come nei
  blocchi registrati prima della migrazione `003`.
- Con `Tracking.Enabled = false` il filtro continua a bloccare ma non registra nulla.
- La risposta `NXDOMAIN` al nome `use-application-dns.net`, con cui la protezione impedisce a
  Firefox di attivare da solo il DNS crittografato, non è un blocco e non viene registrata.
- Se il database non si può aprire, la protezione continua a bloccare senza registrare, scrive
  l'errore nel log e riprova dopo 15 minuti, o subito se il percorso cambia.

## Impostazioni

Le chiavi stanno in `ParentalControl` > `Tracking` di `appsettings.json`, che dopo l'installazione è
`C:\Program Files\ParentalControl\appsettings.json`.

| Chiave | Predefinito | Effetto |
|---|---|---|
| `Enabled` | `true` | Registra i blocchi; con `false` il database viene chiuso |
| `DatabasePath` | `C:\ProgramData\ParentalControl\data\tracking.db` | File del database |
| `BackupDirectory` | `C:\ProgramData\ParentalControl\backups` | Cartella dei backup |
| `BackupCount` | `7` | Backup da conservare (almeno 1; da 1 a 365 nell'interfaccia) |
| `FlushIntervalSeconds` | `30` | Intervallo di scrittura, limitato tra 5 e 3600 secondi |
| `RetentionMaintenanceIntervalHours` | `24` | Intervallo della retention, almeno 1 ora |

I percorsi predefiniti sono incorporati nell'eseguibile e non compaiono in `appsettings.json`
finché non vengono cambiati.

Percorso del database, cartella e numero dei backup si modificano anche da **Impostazioni >
Avanzate** nell'interfaccia, che accetta solo percorsi assoluti; gli intervalli solo nel file.
Le modifiche valgono senza riavviare la protezione. Se cambiano percorso, cartella o numero dei
backup, la protezione scrive gli eventi in coda, chiude il database e apre quello indicato come
all'avvio (vedi [Apertura e recovery](#apertura-e-recovery)). I dati non vengono spostati: il
database precedente resta dov'era.

## Schema

### `blocked_attempts`

Le richieste bloccate degli ultimi 30 giorni.

| Colonna | Tipo | Vincoli | Contenuto |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY AUTOINCREMENT | Identificatore interno |
| `timestamp_utc` | TEXT | NOT NULL | Istante del blocco in UTC, ISO 8601 (`2026-12-10T19:37:09.9097140Z`) |
| `domain` | TEXT | NOT NULL | Nome richiesto, in minuscolo, senza punto finale né prefisso `*.` |
| `category` | TEXT | NOT NULL | Chiave della categoria che blocca il dominio |
| `source` | TEXT | NOT NULL | Sempre `hosts-blocklist` |
| `blocked` | INTEGER | NOT NULL, `CHECK (blocked IN (0,1))` | Sempre `1` |
| `user_sid` | TEXT | NOT NULL, predefinito `''` | SID dell'utente che usava il computer, vuoto se nessuno era collegato |
| `user_name` | TEXT | NOT NULL, predefinito `''` | Nome dell'account al momento del blocco |

Indici: `ix_blocked_attempts_timestamp(timestamp_utc)`, `ix_blocked_attempts_domain(domain)` e
`ix_blocked_attempts_user(user_sid, timestamp_utc)`.

`category` contiene la chiave fissa di una categoria predefinita (`adult`, `gambling`, `malware`,
`fakenews`, `bypass`, `social`, `tracking`), `configured` per i siti aggiunti a mano oppure il nome di una
categoria personalizzata; l'interfaccia mostra il nome tradotto. `source` e `blocked` fanno parte
dello schema originale: la protezione scrive sempre `hosts-blocklist` e `1`, e l'interfaccia legge
solo le righe con `blocked = 1`. L'interfaccia filtra gli utenti per `user_sid` e mostra per ogni
SID il `user_name` più recente, così un account rinominato compare con il nome attuale.

### `domain_daily_aggregates`

Conteggi giornalieri per dominio delle richieste più vecchie di 30 giorni, conservati finché il
giorno non supera i 90 giorni.

| Colonna | Tipo | Vincoli | Contenuto |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | Giorno UTC, `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Nome richiesto |
| `category` | TEXT | NOT NULL | Chiave della categoria |
| `access_count` | INTEGER | NOT NULL | Richieste bloccate nel giorno |

Chiave primaria `(day_utc, domain, category)`; indice `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Conteggi mensili per categoria delle richieste più vecchie di 30 giorni, conservati per circa un
anno.

| Colonna | Tipo | Vincoli | Contenuto |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | Mese UTC, `YYYY-MM` |
| `category` | TEXT | NOT NULL | Chiave della categoria |
| `access_count` | INTEGER | NOT NULL | Richieste bloccate nel mese |

Chiave primaria `(month_utc, category)`; indice `ix_category_monthly_aggregates_month(month_utc)`.

### `schema_migrations`

Le migrazioni applicate (vedi [Migrazioni SQL](#migrazioni-sql)).

| Colonna | Tipo | Vincoli | Contenuto |
|---|---|---|---|
| `version` | INTEGER | PRIMARY KEY | Numero della migrazione |
| `name` | TEXT | NOT NULL | Nome del file, per esempio `002_indexes.sql` |
| `applied_utc` | TEXT | NOT NULL | Data di applicazione in UTC, ISO 8601 |

Gli aggregati non sono mostrati dall'interfaccia né dalla CLI: conservano le statistiche dopo
l'eliminazione delle richieste, senza distinguere gli utenti, e si possono consultare con un client
SQLite, aprendo il database in sola lettura:

```powershell
sqlite3 -readonly "C:\ProgramData\ParentalControl\data\tracking.db" `
  "SELECT month_utc, category, access_count FROM category_monthly_aggregates ORDER BY month_utc;"
```

## Scrittura

1. Il filtro DNS risponde subito alla richiesta bloccata e mette l'evento in una coda in memoria
   (fino a 100.000 eventi; se è piena vengono scartati i più vecchi).
2. Ogni `FlushIntervalSeconds` (30 secondi per impostazione predefinita), a ogni salvataggio delle
   impostazioni e all'arresto della protezione, la coda viene scritta nel database in transazioni
   di al massimo 1.000 righe.
3. Se una scrittura fallisce, il lotto resta in coda e viene ritentato al ciclo successivo.

Se il processo viene terminato bruscamente si perdono gli eventi non ancora scritti, al massimo
quelli dell'ultimo intervallo.

## Retention

La retention viene eseguita appena la protezione apre il database e poi ogni
`RetentionMaintenanceIntervalHours` (24 ore per impostazione predefinita). In un'unica transazione:

1. le richieste più vecchie di 30 giorni vengono sommate per giorno UTC, dominio e categoria in
   `domain_daily_aggregates` e per mese UTC e categoria in `category_monthly_aggregates`;
2. le stesse richieste vengono eliminate da `blocked_attempts`;
3. vengono eliminati gli aggregati giornalieri dei giorni più vecchi di 90 giorni e gli aggregati
   mensili dei mesi precedenti a quello di 365 giorni fa.

La cronologia dell'interfaccia legge solo `blocked_attempts`, quindi copre circa gli ultimi 30
giorni, anche scegliendo un periodo personalizzato più ampio.

## Apertura e recovery

Quando la protezione apre il database, all'avvio o dopo un cambio di percorso:

```mermaid
flowchart TD
    Open(["Apertura del database"])
    Exists{"Il file esiste?"}
    Check{"PRAGMA integrity_check\nrestituisce ok?"}
    Create["Crea il database\ncon le migrazioni"]
    Migrate["Applica le migrazioni\nmancanti"]
    Backup["Crea un backup\ne applica la rotazione"]
    HasBackup{"Esiste un backup\nintegro?"}
    Restore["Elimina database, -wal e -shm\ncopia il backup integro più recente\napplica le migrazioni"]
    Recreate["Elimina database, -wal e -shm\nricrea il database vuoto"]
    Ready(["Database pronto"])

    Open --> Exists
    Exists -->|No| Create --> Backup
    Exists -->|Sì| Check
    Check -->|Sì| Migrate --> Backup --> Ready
    Check -->|No| HasBackup
    HasBackup -->|Sì| Restore --> Ready
    HasBackup -->|No| Recreate --> Ready
```

- Ogni backup viene verificato prima di toccare il database danneggiato: si parte dal più recente
  e, se è danneggiato o non si riesce a copiarlo, si prova il precedente. Dopo la copia il database
  viene verificato di nuovo.
- Il database danneggiato viene eliminato, non conservato: per analizzarlo bisogna copiarlo altrove
  prima di avviare la protezione o di eseguire una riparazione.
- Dopo un ripristino o una ricreazione non viene creato un nuovo backup.

## Backup

I backup sono copie complete create con l'API di backup di SQLite, coerenti anche mentre la
protezione scrive. Il nome è `tracking-<AAAAMMGG-hhmmss in UTC>-<identificativo>.db`.

Un backup viene creato:

- a ogni apertura del database da parte della protezione, se il database è nuovo o integro;
- con **Crea backup** nell'interfaccia o `--backup-db` dalla CLI;
- prima di **Elimina cronologia** o `--reset-db --yes`, se il database è integro.

Dopo ogni backup restano i `BackupCount` file `tracking-*.db` più recenti, per data di modifica;
gli altri file della cartella non vengono toccati. Con 7 backup e un avvio al giorno restano circa
7 giorni di copie, ma ogni riavvio della protezione o cambio di percorso ne crea una nuova.

Il ripristino automatico avviene solo se il database è danneggiato. Per tornare volontariamente a
un backup, da un terminale amministratore:

1. fermare la protezione: `sc.exe stop ParentalControl` per il servizio oppure
   `schtasks.exe /End /TN "ParentalControl Startup"` per il task;
2. sostituire `tracking.db` con una copia del backup ed eliminare `tracking.db-wal` e
   `tracking.db-shm`, che appartengono al database sostituito;
3. riavviare la protezione: `sc.exe start ParentalControl` oppure
   `schtasks.exe /Run /TN "ParentalControl Startup"`.

Mentre la protezione è ferma i siti non vengono risolti, perché le schede di rete usano il filtro
locale come DNS.

## Lettura dall'interfaccia

La panoramica e la cronologia aprono una connessione in sola lettura per ogni richiesta, anche
mentre la protezione scrive. Non creano il database se manca (la cronologia risulta vuota), non
applicano migrazioni e non creano backup. Le pagine della cronologia hanno 25 righe; l'esportazione
CSV contiene tutte le righe che corrispondono ai filtri, con l'orario UTC in formato ISO 8601 e il
nome dell'utente. Un database che la protezione non ha ancora aggiornato alla migrazione `003`, per
esempio con `Tracking.Enabled = false`, si legge comunque: i blocchi risultano senza utente.

## Manutenzione

| Interfaccia | CLI | Effetto |
|---|---|---|
| **Verifica integrità** | `--integrity-check` | Esegue `PRAGMA integrity_check` in sola lettura; se il database non esiste lo crea vuoto |
| **Crea backup** | `--backup-db` | Crea un backup e applica la rotazione |
| **Ripara** | `--repair-db` | Database mancante: lo crea. Integro: applica solo le migrazioni mancanti. Danneggiato: ripristina il backup integro più recente o, se non c'è, lo ricrea vuoto |
| **Elimina cronologia** | `--reset-db --yes` | Crea un backup se il database è integro, elimina database, `-wal` e `-shm` e lo ricrea vuoto |

Le operazioni vengono eseguite dal processo che le avvia (interfaccia o CLI), con i permessi di chi
le avvia. Verifica, backup e riparazione di un database integro funzionano anche mentre la
protezione è attiva. Ripristino ed eliminazione invece devono sostituire i file che la protezione
tiene aperti: con la protezione attiva falliscono con un errore di file in uso e il database resta
invariato (il backup creato prima dell'eliminazione resta). Vanno eseguiti con la protezione ferma,
come nel ripristino manuale descritto in [Backup](#backup). Messaggi e codici di uscita della CLI
sono in [CLI.md](CLI.md#comandi-del-database).

## Permessi

La protezione gira come SYSTEM e crea cartelle e file in `C:\ProgramData\ParentalControl`, che
ereditano i permessi predefiniti di `C:\ProgramData`: gli utenti standard possono leggere i file e
crearne di nuovi nelle cartelle, ma non modificare né eliminare quelli creati dalla protezione.
Di conseguenza:

- la cronologia, compresi gli utenti di ogni blocco, è leggibile da tutti gli utenti del computer;
- leggere la cronologia e verificarne l'integrità non richiede elevazione;
- serve un amministratore (l'interfaccia riavviata come amministratore o un terminale elevato) per
  tutto ciò che modifica o elimina file della protezione: la rotazione dei backup (senza
  elevazione **Crea backup** crea la copia ma termina con un errore), le migrazioni, il ripristino
  e la ricreazione eseguiti da **Ripara**, ed **Elimina cronologia**.

### Linux e macOS

| Elemento | Linux | macOS |
|---|---|---|
| Database | `/var/lib/parentalcontrol/data/tracking.db` | `/Library/Application Support/ParentalControl/data/tracking.db` |
| Backup | `/var/lib/parentalcontrol/backups` | `/Library/Application Support/ParentalControl/backups` |

La protezione gira come root e la cronologia è leggibile solo da root e dal gruppo degli
amministratori, più riservata che su Windows:

- su Linux l'installazione (`--install-service`) dà le cartelle `data` e `backups` al gruppo
  `sudo` (Debian, Ubuntu) o `wheel` (Fedora), con permessi `2750`: i file che la protezione vi
  crea, con permessi `0640`, prendono lo stesso gruppo. Una cronologia spostata altrove mantiene i
  permessi della sua cartella;
- su macOS le cartelle ereditano il gruppo `admin` e la protezione crea i file con `Umask` 027;
- gli altri account, come quelli dei figli, non possono aprire la cronologia.

L'interfaccia legge la cronologia senza diventare root. Con la protezione ferma SQLite elimina
`tracking.db-wal` e `tracking.db-shm`, che un amministratore non può ricreare nella cartella:
l'interfaccia apre allora il database come immutabile, cosa sicura perché nessuno lo scrive.
Verifica, backup, riparazione ed eliminazione dall'interfaccia avviano invece la CLI come
amministratore, dopo l'autenticazione ([interfaccia di Linux e macOS](UI.md#linux-e-macos));
riparazione ed eliminazione fermano la protezione e la riavviano.

## Migrazioni SQL

Lo schema è definito da script SQL versionati, non dal codice C#:

```text
database/migrations/
  001_initial_schema.sql          tabelle
  002_indexes.sql                 indici
  003_blocked_attempts_user.sql   utente delle richieste bloccate
```

- Gli script sono incorporati come risorse in `ParentalControl.Tracking`, quindi nell'eseguibile
  pubblicato: il progetto include automaticamente ogni `database/migrations/*.sql`.
- All'apertura vengono applicati, in ordine di versione, gli script il cui numero non è ancora
  registrato in `schema_migrations`. Ogni script gira in una transazione insieme alla sua riga di
  registrazione, quindi viene applicato per intero oppure per niente.
- Una nuova migrazione è un nuovo file `NNN_descrizione.sql` con il numero successivo. Uno script
  già distribuito non va modificato: i database che lo hanno applicato non lo rieseguono.
- Gli script vengono divisi in istruzioni sul carattere `;`, che può quindi comparire solo come
  terminatore: niente trigger con `BEGIN ... END;` né `;` dentro le stringhe.
- Gli script stanno fuori da `src/`, come verifica un test SAST: non rientrano nella copertura né
  nei controlli SAST del codice C#.
