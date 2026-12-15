# Revisione Security e SAST

**Lingue:** [English](SECURITY-REVIEW.en.md) | [Español](SECURITY-REVIEW.es.md) | [Français](SECURITY-REVIEW.fr.md) | Italiano

## Ambito

La revisione SAST valuta esclusivamente il codice sorgente di produzione. I progetti test e le
fixture sotto `src/Tests/` sono esclusi dai risultati, dalla severità e dal conteggio SAST.

## Risultati

| # | Severità | File | Righe | Vulnerabilità | Confidenza |
|---|----------|------|-------|---------------|------------|
| 1 | 🟠 ALTA | src/Windows/WindowsRegistration.cs | 18-21, 62-67, 174-217 | Il binario veniva avviato come SYSTEM o task SYSTEM da una directory modificabile dall'utente. | 8/10 |
| 2 | 🟡 MEDIA | src/Tracking/TrackingWorker.cs | 288-312, 206-285 | La risposta DNS UDP/TCP non era correlata con ID transazione e domanda o validata prima dell'inoltro. | 9/10 |
| 3 | 🟠 ALTA | src/Management/TaskSchedulerService.cs | 33-116 | La UI creava il task SYSTEM direttamente con `schtasks`, puntando all'eseguibile nella cartella di avvio (o alla UI stessa) e aggirando il deploy protetto del rilievo 1. | 8/10 |
| 4 | 🟡 MEDIA | src/Windows/ProcessRunner.cs, src/Management/SystemTools.cs | 20-48, 7-21 | `netsh`, `sc`, `schtasks`, `powershell`, `icacls` e `ipconfig` venivano avviati per nome: Windows cerca anche nella cartella dell'applicazione e in quella di lavoro (CWE-427), quindi un'esecuzione elevata da una cartella di download poteva avviare un binario malevolo. | 7/10 |
| 5 | 🟡 MEDIA | src/Tracking/TrackingWorker.cs | 90-107, 308-560 | Denial of service del proxy DNS locale: un client TCP che chiudeva a metà messaggio causava un ciclo infinito sulla CPU; le query UDP erano servite una alla volta senza timeout verso l'upstream, quindi una sola risposta persa bloccava tutte le risoluzioni del PC. | 9/10 |
| 6 | 🟢 BASSA | src/UI.WPF/MainViewModel.cs | 957-966 | L'esportazione CSV scriveva nomi di dominio provenienti dalle query DNS senza neutralizzare le formule dei fogli di calcolo (CSV injection, CWE-1236). | 8/10 |
| 7 | 🟢 BASSA | src/Windows/FirewallBlocker.cs | 13-43 | I nomi delle regole letti dal file di stato legacy in ProgramData arrivavano a `netsh` senza filtrare le virgolette (argument injection). | 6/10 |

## Correzioni applicate

1. L'installazione copia l'applicazione in `C:\Program Files\ParentalControl` prima della
   registrazione del servizio o del task. Dagli eseguibili in un unico file di una release copia
   solo l'eseguibile e i file della release accanto a esso, mai gli altri file della stessa
   cartella, e non sostituisce le impostazioni già installate.
2. Il forwarding UDP usa una socket connessa per singola query. La risposta viene accettata
   solo dopo il controllo di ID transazione e sezione domanda; in caso contrario viene restituito SERVFAIL.
3. Il forwarding TCP valida l'identità della risposta prima di restituirla al client locale.
4. Sono presenti test DNS per ID corrispondente/diverso, domanda diversa e SERVFAIL.
   I test non costituiscono una vulnerabilità SAST e non sostituiscono la revisione manuale.
5. La UI installa e rimuove il task eseguendo `ParentalControl.exe --install-task` e
   `--uninstall-task` con elevazione UAC: il deploy protetto viene sempre applicato e la UI non
   pianifica mai il proprio eseguibile.
6. Gli strumenti di sistema vengono sempre avviati da `%SystemRoot%\System32` tramite
   `SystemTools.Resolve`; standard output ed error vengono letti in parallelo.
7. Le letture TCP usano `ReceiveExactlyAsync` e un timeout per connessione; ogni query UDP viene
   gestita in modo indipendente con un timeout verso l'upstream che restituisce SERVFAIL; gli
   errori imprevisti non fermano più il listener.
8. I valori CSV che iniziano con `=`, `+`, `-`, `@`, tabulazione o ritorno a capo vengono
   preceduti da `'`.
9. Solo i nomi di regola con il prefisso dell'applicazione e senza virgolette vengono passati a
   `netsh`.

## Scritture nei profili degli utenti

Per disattivare il DNS crittografato dei browser, la protezione, che gira come SYSTEM, scrive nei
profili degli account filtrati sotto `HKEY_USERS\<SID>\Software\Policies`
([DNS crittografato e VPN](../README.md#dns-crittografato-e-vpn)). Le scritture sono limitate così:

- solo i valori fissi dell'elenco incorporato in `BrowserPolicies`: nessun dato letto da file, rete
  o utenti arriva nel registro;
- solo profili con SID di account (`S-1-5-21-…` o `S-1-12-1-…`), mai `.DEFAULT`, le chiavi
  `_Classes` o percorsi composti;
- le chiavi create hanno un ACL protetto, senza ereditarietà: controllo completo a SYSTEM e agli
  amministratori, sola lettura all'account, a `RESTRICTED` e alle app; l'account non può né
  modificarle né eliminarle;
- le chiavi dei criteri che esistevano già, per esempio create dall'account, passano alla
  protezione con lo stesso ACL; i permessi precedenti vengono annotati e ripristinati
  all'annullamento;
- la protezione abilita i privilegi di backup, ripristino e presa di possesso di SYSTEM, così un
  account non può escluderla dalle chiavi del proprio profilo cambiandone i permessi;
- `browser-policies.json`, nella cartella protetta, annota i valori precedenti e le chiavi create:
  l'annullamento ripristina solo i valori che hanno ancora il valore della protezione ed elimina
  solo le chiavi rimaste vuote;
- la disinstallazione carica i profili degli account non collegati con i privilegi di backup e
  ripristino dell'amministratore e li scarica subito dopo.

## Raccomandazioni residue

- Avviare esclusivamente da directory protetta in `C:\Program Files`.
- Preferire DNS-over-TLS o DNS-over-HTTPS per l'autenticità del trasporto.
- Bloccare con il firewall o una policy gestita i server DoH raggiungibili solo per indirizzo IP e
  il fallback UDP/53: i criteri dei browser e la categoria Elusione del filtro coprono i browser
  gestiti e i nomi noti.
- Usare account standard per i figli: un amministratore può cambiare o rimuovere i criteri.
- Attivare e disattivare la protezione da un account che il minore non usa: l'interfaccia esegue
  come amministratore la CLI che ha accanto, che con lo zip estratto o l'eseguibile Full si trova
  in una cartella di quell'account (per l'eseguibile Full `%LOCALAPPDATA%\ParentalControl\Package`,
  ripristinata a ogni avvio). Gli eseguibili non sono ancora firmati
  ([firma del codice](CodeSigning.md)).
- Ripetere la revisione SAST dopo modifiche a installer o listener DNS.
