# CLI

**Lingue:** [English](CLI.en.md) | [Español](CLI.es.md) | [Français](CLI.fr.md) | Italiano

## Indice

- [Panoramica](#panoramica)
- [Comandi](#comandi)
- [Comandi di protezione](#comandi-di-protezione)
- [Comandi del task e del servizio](#comandi-del-task-e-del-servizio)
- [Comandi del database](#comandi-del-database)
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
| `--integrity-check` | Verifica integrita SQLite | Nessuno |
| `--backup-db` | Crea backup SQLite | Nessuno |
| `--repair-db` | Ripara o ripristina SQLite dal backup | Nessuno |
| `--reset-db --yes` | Ricrea il database dopo conferma esplicita | Nessuno |
| `--install-task` | Crea il task all'avvio come SYSTEM | Amministratore |
| `--uninstall-task` | Rimuove il task | Amministratore |
| `--install-service` | Installa il servizio Windows | Amministratore |
| `--uninstall-service` | Rimuove il servizio Windows | Amministratore |

## Comandi di protezione

`--block-now` scarica o usa le blocklist cache, normalizza i domini, aggiorna il file hosts e
stampa il numero di domini bloccati. Una fonte non scaricabile e senza copia in cache viene
saltata, quindi le altre categorie vengono comunque applicate. Senza elevazione termina con
codice `5`.
`--unblock-now` rimuove esclusivamente le righe inserite dal software.

La CLI legge `appsettings.json` accanto all'eseguibile; le chiavi assenti mantengono i valori
predefiniti incorporati nell'eseguibile.

## Comandi del task e del servizio

`--install-task` crea `ParentalControl Startup` con avvio al boot, utente SYSTEM e privilegi
elevati. `--uninstall-task` elimina solo il task gestito dall'applicazione.

`--install-service` registra il servizio automatico e aggiunge le regole DNS/firewall.
`--uninstall-service` ferma e elimina il servizio.

Entrambi i comandi di installazione copiano prima l'applicazione in
`C:\Program Files\ParentalControl`. La UI attiva la protezione eseguendo `--install-task` e la
disattiva con `--uninstall-service` se è installata come servizio, altrimenti con
`--uninstall-task`, sempre con la richiesta di elevazione UAC.

Il task e il servizio rileggono `C:\Program Files\ParentalControl\appsettings.json` entro pochi
secondi da ogni salvataggio: non serve reinstallarli né riavviarli, salvo per cambiare
`Tracking.DnsPort`. Una reinstallazione aggiorna l'applicazione ma conserva il file delle
impostazioni già presente.

Accanto al file delle impostazioni il task o il servizio scrivono `status.json`: quando hanno
letto le impostazioni, quando hanno finito di applicarle, quando hanno aggiornato gli elenchi e
quanti domini bloccano. L'interfaccia lo usa per confermare che un salvataggio è in vigore. Il
file è solo informativo: un errore di scrittura non ferma la protezione e le reinstallazioni non
lo copiano.

## Comandi del database

`--integrity-check` usa `PRAGMA integrity_check`.

`--backup-db` usa `SqliteConnection.BackupDatabase` e crea un file nel percorso configurato
da `Tracking.BackupDirectory`.

`--repair-db`:

1. verifica il database;
2. prova il backup valido più recente e, se è danneggiato, quelli precedenti;
3. ricrea lo schema vuoto se nessun backup è recuperabile;
4. stampa quale recupero è stato applicato.

`--reset-db --yes` richiede la conferma esplicita `--yes`, crea un backup se il database e valido
e ricrea lo schema.

Se il database è in uso o non accessibile (ad esempio con il servizio in esecuzione), il comando
scrive il motivo su stderr e termina con codice `1` senza interrompersi con un'eccezione.

## Output, codici e privilegi

- `--status` e i comandi manutenzione restituiscono JSON o testo leggibile;
- gli errori vengono scritti su stderr;
- `0`: successo;
- `1`: operazione fallita;
- `2`: conferma mancante o input non valido;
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
--install-task
--uninstall-task
--install-service
--uninstall-service
--block-now
--unblock-now
```

Gli output amministrativi sono in JSON dove applicabile e gli errori vengono scritti su stderr.
