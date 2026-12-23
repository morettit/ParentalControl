# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logo ParentalControl" width="96" align="left" hspace="16"/></p>

**Lingue:** [English](README.en.md) | [Español](README.es.md) | [Français](README.fr.md) | Italiano

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Windows](docs/badges/platform-windows.svg)](#download)
[![Linux](docs/badges/platform-linux.svg)](docs/CLI.md#linux)
[![macOS](docs/badges/platform-macos.svg)](docs/CLI.md#macos-anteprima)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Bugs](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilities](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

<!-- I badge delle piattaforme e dei sistemi supportati sono in docs/badges: li disegna scripts/build-badges.ps1. -->
[![Windows 11](docs/badges/system-windows.svg)](#download)
[![Ubuntu 22.04+](docs/badges/system-ubuntu.svg)](docs/CLI.md#linux)
[![Debian 13](docs/badges/system-debian.svg)](docs/CLI.md#linux)
[![Fedora 43+](docs/badges/system-fedora.svg)](docs/CLI.md#linux)
[![macOS 15+](docs/badges/system-macos.svg)](docs/CLI.md#macos-anteprima)

## Indice

- [Panoramica](#panoramica)
- [Configurazione](#configurazione)
- [CLI](#cli)
- [Interfaccia WPF](#interfaccia-wpf)
- [Fonti aggiuntive](#fonti-aggiuntive)
- [Schema SQLite del tracking](#schema-sqlite-del-tracking)
- [Deploy del proxy DNS locale](#deploy-del-proxy-dns-locale)
- [Diagrammi UML](#diagrammi-uml)
- [Flusso BPMN](#flusso-bpmn)
- [Download](#download)
- [Compilazione](#compilazione)
- [Installazione](#installazione)
- [Visual Studio e unit test](#visual-studio-e-unit-test)
- [Misurazione SAST e copertura](#misurazione-sast-e-copertura)
- [Dipendenze](#dipendenze)

## Panoramica

Applicazione C# per Windows che combina:

- blocco di domini nel file `hosts`;
- scaricamento periodico di blocklist per categoria;
- blocco DNS tramite file `hosts`, senza bloccare indirizzi IP condivisi;
- filtro in base all'utente Windows: gli account esenti, per esempio quelli dei genitori, non
  vengono filtrati, tranne che per le categorie bloccate per tutti;
- blocco del DNS crittografato dei browser negli account filtrati e categoria per i servizi che
  aggirano il filtro (DNS crittografato, VPN, proxy e Tor);
- esecuzione continua come servizio Windows o task schedulato all'avvio.

La [CLI](docs/CLI.md) funziona anche su [Linux](docs/CLI.md#linux), come servizio systemd, e in
anteprima su [macOS](docs/CLI.md#macos-anteprima), come demone launchd; l'interfaccia grafica è
per ora solo per Windows.

Questa soluzione blocca domini tramite `hosts` e non è un filtro professionale a categorie.
VPN, DNS crittografati o altre configurazioni possono limitarne l'efficacia: la sezione
[DNS crittografato e VPN](#dns-crittografato-e-vpn) descrive come la protezione li contrasta.

## Configurazione

Modificare `appsettings.json`:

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
      },
      "gambling": {
        "Enabled": false,
        "Urls": [
          "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/gambling/hosts"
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
    }
  }
}
```

Il file `appsettings.json` accanto all'eseguibile prevale sempre sui valori predefiniti
incorporati nell'eseguibile: le chiavi assenti dal file mantengono il valore predefinito.

Una volta installata la protezione, il servizio legge la copia protetta
`C:\Program Files\ParentalControl\appsettings.json`, modificabile solo dagli amministratori;
l'interfaccia WPF modifica automaticamente quel file, che reinstallazioni e aggiornamenti
conservano: il file accanto all'eseguibile serve solo come configurazione iniziale. Le modifiche
salvate vengono applicate
entro pochi secondi, senza riavviare il servizio o il task: domini e categorie vengono
riapplicati subito, DNS upstream e tracciamento valgono per le query successive. Un file non
valido o assente viene ignorato e restano attive le ultime impostazioni valide. Solo
`Tracking.DnsPort` (predefinita `53`, non esposta nell'interfaccia perché Windows interroga i
server DNS delle schede di rete solo sulla porta 53) richiede il riavvio.

La configurazione può scaricare blocklist mantenute da StevenBlack/hosts o da fonti mirror,
convertirle in domini validi e aggiornare il file `hosts`. La copia scaricata viene salvata in
`C:\ProgramData\ParentalControl\lists`: all'avvio e dopo ogni salvataggio la protezione blocca
subito con queste copie e con i siti aggiunti a mano, e le usa quando la rete non è disponibile.
Gli elenchi mai scaricati, come quelli di una categoria appena attivata, si scaricano subito e
insieme, e ognuno vale appena arriva; gli altri si riscaricano all'avvio e poi ogni
`RefreshIntervalMinutes` minuti. Un salvataggio che cambia siti o categorie non aspetta
l'aggiornamento in corso: lo interrompe, e l'aggiornamento riparte con le nuove impostazioni.
I download chiedono la compressione gzip o Brotli: gli elenchi di GitHub arrivano con circa un
quarto dei dati.
Non vengono più create regole firewall basate sugli IP.

Ogni categoria contiene esclusivamente:

- `Enabled`: attiva o disattiva la categoria;
- `Urls`: elenco delle fonti da cui scaricare i domini.

Tutte le categorie presenti sono disabilitate finché `Enabled` non viene impostato a `true`.
È possibile aggiungerne altre creando una nuova voce con lo stesso formato.
Per una categoria possono essere specificate più fonti dentro `Urls`.

### Utenti filtrati

Per impostazione predefinita il filtro vale per tutti gli account del computer. La sezione `Users`
indica chi ne è esente, come **Impostazioni > Utenti del computer** nell'interfaccia:

```json
"Users": {
  "Mode": "ActiveSession",
  "Exempt": [
    { "Sid": "S-1-5-21-1111111111-2222222222-3333333333-1001", "Name": "Mamma" }
  ],
  "Everyone": [ "malware", "configured" ],
  "LockBrowsers": true
}
```

- `Exempt`: gli account esenti, identificati dal SID; il nome serve solo a riconoscerli. Un account
  nuovo è filtrato finché non viene reso esente.
- `Everyone`: le categorie bloccate anche per gli account esenti, purché attive; `configured` indica
  i siti aggiunti a mano.
- `Mode`: con `ActiveSession` (predefinito) conta solo chi usa il computer, cioè l'utente della
  sessione attiva; con `AnySession` i blocchi restano finché è collegato un account filtrato, anche
  in una sessione in background.
- `LockBrowsers`: con `true` (predefinito) la protezione disattiva il DNS crittografato dei browser
  negli account filtrati (vedi [DNS crittografato e VPN](#dns-crittografato-e-vpn)).

La protezione controlla ogni 2 secondi gli utenti collegati. Quando gli utenti considerati dalla
modalità sono tutti esenti, il filtro DNS blocca solo le categorie in `Everyone`; in tutti gli altri
casi, anche senza nessuno collegato o con un account che non si riesce a identificare, blocca
tutto. Quando cambiano le regole o i siti bloccati viene svuotata la cache DNS di Windows. Il file
`hosts` vale per tutti gli account: con almeno un account esente contiene solo le categorie in
`Everyone`, mentre le altre sono bloccate dal filtro DNS. Senza account esenti il comportamento non
cambia. Senza le voci nel file `hosts` quelle altre categorie dipendono solo dal filtro DNS: un
browser in cui l'utente attiva il DNS crittografato (DNS over HTTPS) non lo interroga e le
aggirerebbe: per questo la protezione lo disattiva nei browser degli account filtrati.

Windows non comunica al filtro DNS quale account ha inviato una richiesta: con il cambio rapido
utente e `ActiveSession`, i programmi rimasti aperti nella sessione in background di un account
filtrato seguono le regole di chi usa il computer. `AnySession` evita questo caso, ma filtra anche
gli account esenti finché quella sessione non viene chiusa.

### DNS crittografato e VPN

Un browser con il DNS crittografato (DNS over HTTPS, DoH) attivo, una VPN o un proxy non
interrogano il filtro DNS locale e aggirerebbero i blocchi. La protezione chiude questi varchi su
tre livelli:

- **Criteri dei browser.** Con `Users.LockBrowsers` attivo (predefinito) la protezione scrive nel
  profilo di ogni account filtrato, sotto `HKEY_USERS\<SID>\Software\Policies`, i criteri che
  disattivano il DNS crittografato di Chrome, Edge, Brave, Vivaldi e Chromium
  (`DnsOverHttpsMode` = `off`) e di Firefox (`DNSOverHTTPS` con `Enabled` = 0 e `Locked` = 1),
  oltre alle finestre Tor di Brave (`TorDisabled` = 1). I criteri valgono anche per i browser
  installati in seguito, che indicano di essere gestiti da un'organizzazione. Il profilo di un
  account è disponibile solo mentre l'account è collegato: la protezione lo controlla ogni
  5 secondi, rimette i valori rimossi e rende le chiavi dei criteri sue e in sola lettura per
  l'account, anche quelle che esistevano già. Un account risulta bloccato solo quando tutti i
  criteri sono al loro posto.
- **Categoria Elusione del filtro** (`bypass`). Blocca i server noti di DNS crittografato, VPN,
  proxy e Tor (lista HaGeZi `doh-vpn-proxy-bypass`). È una delle categorie consigliate e l'unica
  difesa per i browser che non accettano criteri, come Opera, e per le altre applicazioni.
- **Firefox.** Il proxy risponde a tutti gli account che il nome `use-application-dns.net` non
  esiste (`NXDOMAIN`), senza registrarlo nella cronologia: così Firefox non attiva da solo il DNS
  crittografato.

Gli account esenti non ricevono criteri. Quando un account diventa esente o `LockBrowsers` viene
disattivato, la protezione annulla solo le proprie modifiche e ripristina i valori e i permessi
precedenti, entro 5 secondi o al successivo accesso dell'account. Le modifiche sono annotate in
`browser-policies.json` accanto alle impostazioni e la disinstallazione le annulla anche negli
account non collegati. **Impostazioni > Utenti del computer** indica gli account già protetti,
quelli per cui il blocco non si è potuto applicare, i browser trovati e quelli che non accettano
criteri.

Restano alcuni limiti: un servizio DoH raggiungibile solo tramite indirizzo IP non passa dal DNS e
non viene bloccato; gli account dei figli devono essere account standard, perché un amministratore
può cambiare i criteri; un utente esperto che manomette il proprio registro potrebbe sospendere i
criteri per qualche secondo, finché la protezione non li ripristina, e se non riesce ad applicarli
l'interfaccia lo segnala.

## Fonti aggiuntive

- **StevenBlack/hosts**: collezione consolidata mantenuta dal progetto, originariamente verificata con
  fonti multiple, usata per contenuti adulti, gambling, social e fake news.
- **OISD NSFW**: https://oisd.nl/ mantiene una lista NSFW esplicita. È stata aggiunta come fonte
  indipendente adulta e supporta domini wildcard.
- **ShadowWhisperer BlockLists**: repository pubblico focalizzato su categorie. Il file Gambling
  distingue casinò e scommesse ed è stato aggiunto alla categoria omonima.
- **HaGeZi DNS Blocklists**: progetto pubblico con liste tematiche; aggiunte per gambling,
  malware/phishing, social, fake/scam, elusione del filtro (DNS crittografato, VPN, proxy e Tor) e
  tracking nativo Windows/Office.
- **hMirror/URLhaus**: mirror mantenuto del feed URLhaus, aggiunto come seconda sorgente malware
  indipendente dalla lista principale URLhaus.

## Download

Ogni [release](https://github.com/morettit/ParentalControl/releases) pubblica questi file, che non
richiedono .NET installato; i collegamenti scaricano quelli dell'ultima, la
[2.1.0](https://github.com/morettit/ParentalControl/releases/tag/v2.1.0):

| Sistema | File | Contenuto |
|---|---|---|
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe) | Interfaccia e CLI in un unico file |
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.zip) | Interfaccia, CLI, impostazioni e testi, da estrarre in una cartella e avviare con `ParentalControl.UI.WPF.exe` |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.exe) | Solo la [CLI](docs/CLI.md), in un unico file |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.zip) | La CLI con `appsettings.json` |
| Ubuntu 22.04 e successive, Debian 13 | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb), [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) | La [CLI per Linux](docs/CLI.md#linux) in un pacchetto, per x64 e per arm64 |
| Fedora 43 e successive | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm), [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) | La CLI per Linux in un pacchetto, per x64 e per arm64 |
| Le stesse versioni di Linux | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz), [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) | La CLI per Linux in un archivio, per x64 e per arm64 |
| macOS 15 e successivi, in anteprima | [`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz), [`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz) | La [CLI per macOS](docs/CLI.md#macos-anteprima), per i Mac Apple Silicon e per quelli Intel |
| Tutti | [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) | L'impronta SHA-256 di ogni file |

L'eseguibile Full estrae i suoi file in `%LOCALAPPDATA%\ParentalControl\Package\<build>` e apre
l'interfaccia da lì: gli avvii successivi riusano la cartella ripristinando i file mancanti o
modificati, tranne `appsettings.json`, e una nuova versione rimuove le cartelle delle precedenti
non più in uso. Attivando la protezione, l'applicazione si copia in
`C:\Program Files\ParentalControl`
([comandi del task e del servizio](docs/CLI.md#comandi-del-task-e-del-servizio)).

Per verificare un file scaricato, se ne confronta l'impronta con la sua riga nel file `SHA256SUMS`
della stessa release, per la 2.1.0
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):
su Windows con `Get-FileHash <file> -Algorithm SHA256`, su Linux con
`sha256sum --check --ignore-missing SHA256SUMS-v2.1.0.txt` nella cartella dei file scaricati, su
macOS con `shasum -a 256 <file>`. Dalla 2.1.0 ogni file ha anche un'attestazione di provenienza,
che [GitHub CLI](https://cli.github.com/) verifica con
`gh attestation verify <file> --repo morettit/ParentalControl`
([attestazioni](docs/CodeSigning.md#attestazioni-di-provenienza)). Gli eseguibili di Windows non
sono ancora firmati: al primo avvio Windows SmartScreen può chiedere una conferma. Cause, rimedi e
firma delle release sono descritti in [Firma del codice e SmartScreen](docs/CodeSigning.md).

Le release si pubblicano con un tag `v<major>.<minor>.<patch>`: il workflow `Release` compila e
testa la soluzione, poi esegue `scripts/build-release.ps1`, che produce gli stessi file anche in
locale, in `release\assets`:

```powershell
.\scripts\build-release.ps1 -Tag v2.1.0
```

Con PowerShell 7 e `-Runtime linux-x64` o `-Runtime linux-arm64` lo stesso script produce in
`release/<runtime>/assets` l'archivio e i pacchetti `.deb` e `.rpm` della CLI per Linux; su un
Mac, con `-Runtime osx-arm64` o `-Runtime osx-x64`, l'archivio della CLI per macOS, con il
programma firmato ad hoc. Il workflow li produce sui runner di ogni sistema, ciascuno dopo i test
portabili, e avvia il programma di ogni archivio della CLI per Linux e macOS sul processore a cui è
destinato; controlla che ci siano tutti i file attesi e scrive un unico `SHA256SUMS`; poi crea le
attestazioni e pubblica la release, se l'ultima verifica notturna sui Mac Apple Silicon non ha
trovato errori. I runner Apple Silicon di GitHub sono spesso occupati per ore: ogni push prova
macOS sui Mac Intel, e il workflow `macos-arm64.yml` ripete ogni notte i test portabili e il test di
sistema sui Mac Apple Silicon. Un push su un branch `port/**` che cambia il modo di produrre la
release la prova con la versione `0.0.<numero dell'esecuzione>`, senza attestazioni e senza
pubblicare nulla.

Se presente, `.github/release-notes/<tag>.md`, scritto nelle quattro lingue come la documentazione,
precede le note generate da GitHub. Con una nuova versione i collegamenti ai file nei README e
nelle guide passano a quella: un test controlla che indichino la versione delle note più recenti.

## Compilazione

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

## Installazione

Aprire PowerShell come amministratore nella cartella `publish`:

```powershell
.\ParentalControl.exe --install-service
```

Alternativa con task schedulato:

```powershell
.\ParentalControl.exe --install-task
```

Per rimuovere:

```powershell
.\ParentalControl.exe --uninstall-service
.\ParentalControl.exe --uninstall-task
```

La rimozione annulla anche i criteri dei browser impostati negli account filtrati.

## Visual Studio e unit test

Aprire `ParentalControl.slnx` in Visual Studio o eseguire dalla riga di comando:

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```

I test sono divisi in tre progetti:

- `ParentalControl.Tests` gira su Windows, Linux e macOS: blocklist, proxy DNS, SQLite,
  configurazione, view model, comandi della CLI, emulatori degli strumenti di sistema e collegamenti
  della documentazione ai file della release;
- `ParentalControl.Tests.Windows` copre ciò che esiste solo su Windows: interfaccia WPF, launcher,
  registro, sessioni e strumenti di Windows;
- `ParentalControl.Tests.SAST` controlla il sorgente di produzione.

Su Linux e macOS si eseguono i test portabili:

```bash
dotnet test src/Tests/ParentalControl.Tests.csproj -c Release
```

## CLI

La documentazione completa dei comandi CLI, privilegi, codici di uscita ed esempi e disponibile in
[docs/CLI.md](docs/CLI.md). La versione inglese, francese e spagnola sono in
[docs/CLI.en.md](docs/CLI.en.md), [docs/CLI.fr.md](docs/CLI.fr.md) e [docs/CLI.es.md](docs/CLI.es.md).

## Interfaccia WPF

La UI usa WPF .NET 10 e comunica con il progetto Management, senza accedere direttamente a
SQLite, firewall, DNS o file hosts. Pagine, salvataggio, permessi, accessibilità e diagrammi sono
documentati in [docs/UI.md](docs/UI.md), con traduzioni
[docs/UI.en.md](docs/UI.en.md), [docs/UI.fr.md](docs/UI.fr.md) e [docs/UI.es.md](docs/UI.es.md).

L'interfaccia ha quattro pagine: Panoramica, Protezione, Cronologia e Impostazioni, che include la
manutenzione della cronologia. Le modifiche si salvano in modo esplicito con **Salva e applica**
(Ctrl+S) e la protezione le applica senza riavvii, confermandolo nella barra dei messaggi. Senza
permessi di amministratore le impostazioni sono in sola lettura, con il pulsante **Riavvia come
amministratore**. La lingua (italiano, inglese, spagnolo o francese) e il tema (come Windows, chiaro
o scuro) sono preferenze personali di ogni utente Windows e non modificano `appsettings.json`.
In **Impostazioni > Utenti del computer** si
scelgono gli account esenti dal filtro e il blocco del DNS crittografato dei browser, nella pagina
Protezione le categorie bloccate anche per gli esenti, e la cronologia indica l'utente di ogni blocco.

### Schermate UI

**Panoramica**

![Panoramica UI WPF](docs/screenshots/ui-dashboard.png)

**Protezione e Cronologia**

![Protezione UI WPF](docs/screenshots/ui-protection.png)

![Cronologia UI WPF](docs/screenshots/ui-history.png)

**Impostazioni e manutenzione**

![Impostazioni UI WPF](docs/screenshots/ui-settings.png)

![Utenti del computer UI WPF](docs/screenshots/ui-users.png)

![Manutenzione UI WPF](docs/screenshots/ui-maintenance.png)

**Tema scuro**

![Panoramica UI WPF con il tema scuro](docs/screenshots/ui-dashboard-dark.png)

## Misurazione SAST e copertura

La soluzione usa Coverlet/XPlat Cobertura e ReportGenerator. La misurazione aggiornata registra:

- 435 test funzionali superati su Windows: 360 portabili e 75 solo di Windows (altri 3 test
  portabili riguardano solo Linux o macOS);
- 12 test SAST superati;
- 85,3% line coverage e 77,3% branch coverage su tutto il codice di produzione;
- 93,7% line coverage e 84,5% branch coverage escludendo il codice di integrazione non
  testabile (`Program.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, la cartella `src/UI.WPF/Desktop/`
  e `WindowsRegistration.cs`), come in SonarCloud e Codecov;
- `MainViewModel`: 98,7%;
- `SQLiteTrackingStore`: 98,7%;
- `SQLiteRecoveryService`: 95,3%;
- `CategoryListDownloader`: 99,1%;
- `HostsBlocker`: 98,4%;
- `DnsMessage`: 93,3%;
- `TrackingWorker`: 84,6%.

Il report completo e i comandi ripetibili sono descritti in
[docs/README.coverage.md](docs/README.coverage.md).
La verifica SAST e le relative correzioni sono documentate in
[docs/SECURITY-REVIEW.md](docs/SECURITY-REVIEW.md).

La soluzione è considerata efficacemente coperta solo a partire da almeno l'80% delle linee
e dell'80% dei rami del codice di produzione. Sul codice testabile entrambi i target sono
raggiunti; sull'intero codice di produzione le linee superano l'80% mentre i rami restano al
77,3%: il residuo richiede test di integrazione Windows per installer, firewall, servizio e
finestre WPF.

Report coverage tradotti:
[English](docs/README.coverage.en.md) |
[Español](docs/README.coverage.es.md) |
[Français](docs/README.coverage.fr.md) |
Italiano

La soluzione è organizzata in dieci progetti .NET 10:

- `ParentalControl`: servizio/task, CLI e hosting; il codice proprio di Windows è in `src/Windows`
  e il resto compila anche per Linux e macOS;
- `ParentalControl.Configuration`: modello tipizzato delle opzioni e validazione del DNS upstream;
- `ParentalControl.Tracking`: proxy DNS locale, database SQLite embedded, migrazioni e retention;
- `ParentalControl.Management`: servizi usati dall'interfaccia e dalla CLI (manutenzione, cronologia
  in sola lettura, task, salvataggio delle impostazioni, cartelle di ogni sistema);
- `ParentalControl.UI.Core`: view model e testi dell'interfaccia, senza WPF;
- `ParentalControl.UI.WPF`: interfaccia grafica WPF;
- `ParentalControl.Launcher`: eseguibile unico della release Full, che estrae interfaccia e CLI
  e apre l'interfaccia;
- `ParentalControl.Tests`: suite xUnit portabile che non modifica il sistema reale;
- `ParentalControl.Tests.Windows`: test di WPF, launcher, registro e sessioni di Windows;
- `ParentalControl.Tests.SAST`: controlli statici sul sorgente di produzione.

## Dipendenze

Package NuGet diretti e transitivi, project reference e comandi di verifica sono documentati in
[docs/Dependencies.md](docs/Dependencies.md).

Schema SQLite, migrazioni versionate e recovery sono documentati in
[docs/Database.md](docs/Database.md).

## Struttura delle cartelle

```text
src/
  Application/
    AppConfiguration.cs
    BrowserPolicyManager.cs
    BrowserPolicyMonitor.cs
    BrowserPolicyState.cs
    CliCommandDispatcher.cs
    Program.cs
    ProtectionRunner.cs
    ProtectionSettingsMonitor.cs
    ProtectionStatusSnapshot.cs
    ProtectionWorker.cs
    SettingsCommand.cs
    UserFilterMonitor.cs
    UserFilterPolicy.cs
  Blocklists/
    BlocklistComposer.cs
    CategoryListDownloader.cs
  Platform/
    ApplicationFiles.cs
    Contracts.cs
    DnsCacheFlushers.cs
    HostsBlocker.cs
    ProtectionPlatform.cs
    UserSessions.cs
  Windows/
    BrowserPolicies.cs
    FirewallBlocker.cs
    ProcessPrivileges.cs
    UserProfileRegistry.cs
    WindowsRegistration.cs
    WindowsUserSessions.cs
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

- `Application`: entry point, configurazione, comandi CLI, orchestrazione dei worker, utenti
  filtrati e criteri dei browser.
- `Blocklists`: download, parsing, cache e composizione delle liste per categoria.
- `Platform`: ciò che la protezione chiede al sistema (file `hosts`, cache DNS, utenti collegati,
  file che l'installazione copia), con le implementazioni di Windows, Linux e macOS.
- `Windows`: pulizia delle regole firewall legacy, privilegi, utenti collegati, registro dei
  profili utente, criteri dei browser e installazione servizio/task.
- `Configuration`: modelli tipizzati delle opzioni e percorsi predefiniti di ogni sistema.
- `Management`: servizi per l'interfaccia e la CLI, cartelle dell'installazione di ogni sistema,
  avvio sicuro degli strumenti di sistema e salvataggio delle impostazioni.
- `Tracking`: proxy DNS locale, messaggi DNS, SQLite e retention.
- `UI.Core`: view model, testi nelle quattro lingue e logica dell'interfaccia, senza WPF.
- `UI.WPF`: interfaccia grafica WPF.
- `Launcher`: eseguibile unico della release Full.
- `Tests`, `Tests.Windows` e `Tests.SAST`: test xUnit indipendenti dalla macchina reale; i primi
  girano su Windows, Linux e macOS.

## Schema SQLite del tracking

La cronologia dei blocchi è salvata in `C:\ProgramData\ParentalControl\data\tracking.db`, un
database SQLite in modalità WAL scritto solo dalla protezione e letto dall'interfaccia con
connessioni in sola lettura. Contiene quattro tabelle:

- `blocked_attempts`: le richieste DNS bloccate degli ultimi 30 giorni (data e ora UTC, dominio,
  categoria e utente Windows);
- `domain_daily_aggregates`: conteggi giornalieri per dominio, conservati fino a 90 giorni;
- `category_monthly_aggregates`: conteggi mensili per categoria, conservati per circa un anno;
- `schema_migrations`: le migrazioni SQL applicate.

Vengono registrate solo le richieste che raggiungono il filtro DNS locale: i domini che Windows
risolve tramite il file `hosts` non compaiono nella cronologia. Colonne, scrittura, retention,
backup, recovery, permessi e migrazioni sono descritti in [docs/Database.md](docs/Database.md).

## Diagrammi UML

Il diagramma dei componenti descrive i progetti della solution e i punti di integrazione.

```mermaid
flowchart LR
    subgraph Solution["ParentalControl.slnx"]
        App["ParentalControl\nHost Windows / Worker"]
        Config["ParentalControl.Configuration\nOpzioni tipizzate"]
        Tracking["ParentalControl.Tracking\nDNS proxy / SQLite"]
        Tests["ParentalControl.Tests\nxUnit"]
    end

    OS["Windows / DNS / Hosts / Firewall"]
    Sources["Blocklist remote"]
    DB[("tracking.db\nSQLite WAL")]

    App --> Config
    App --> Tracking
    App --> Sources
    App --> OS
    Tracking --> DB
    Tracking --> OS
    Tests --> App
    Tests --> Tracking
    Tests --> Config
```

Il diagramma delle responsabilità mostra i worker principali e i loro collaboratori.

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
    class HostsBlocker {
        +ApplyAsync()
        +RemoveAsync()
    }
    class BlocklistComposer {
        +ComposeAsync()
    }
    class CategoryListDownloader {
        +DownloadAsync()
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

## Flusso BPMN

Il processo operativo, rappresentato come diagramma di flusso BPMN-simile:

```mermaid
flowchart TD
    Start(["Avvio servizio/task"])
    Saved(["Salvataggio di appsettings.json"])
    Config["Carica appsettings.json"]
    Cached["Blocca subito con le copie degli elenchi\ne i siti aggiunti a mano (filtro DNS)"]
    Sources["Scarica insieme gli elenchi nuovi,\nognuno attivo appena arriva,\ngli altri a ogni intervallo"]
    Parse["Normalizza e deduplica domini"]
    Hosts["Aggiorna file hosts\n(con utenti esenti: solo categorie per tutti)"]
    Mapping["Aggiorna dominio -> categoria"]
    DNS["Ascolta DNS UDP/TCP su 127.0.0.1:53"]
    Users["Ogni 2 secondi: utenti collegati\n-> categorie in vigore"]
    Browsers["Ogni 5 secondi: criteri dei browser\nnegli account filtrati collegati"]
    Canary{"use-application-dns.net?"}
    NameError["Rispondi NXDOMAIN\nsenza registrarlo"]
    Query{"Dominio bloccato\nper chi usa il computer?"}
    ResponseBlock["Rispondi 0.0.0.0 o ::\nAccoda evento con l'utente"]
    Forward["Inoltra al DNS upstream"]
    Open["Apri tracking.db\n(recovery e backup)"]
    Write["Scrivi la coda in SQLite\n(transazioni da 1.000 righe)"]
    RetentionDue{"Retention dovuta?\n(all'apertura e ogni 24 ore)"}
    Retention["Aggrega oltre 30 giorni\nApplica retention 90/365"]
    Wait["Attendi FlushIntervalSeconds\no un salvataggio"]

    Start --> Config --> Cached --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    Start --> Users
    Start --> Browsers
    Users -.->|categorie in vigore| Query
    DNS --> Canary
    Canary -->|Sì| NameError --> DNS
    Canary -->|No| Query
    Query -->|Sì| ResponseBlock --> DNS
    Query -->|No| Forward --> DNS
    Start --> Open --> Write
    ResponseBlock -.->|coda in memoria| Write
    Write --> RetentionDue
    RetentionDue -->|Sì| Retention --> Wait
    RetentionDue -->|No| Wait
    Wait --> Write
```

## Deploy del proxy DNS locale

- Il servizio registra in Windows Firewall quattro regole dedicate:
  ingresso UDP/TCP sulla porta `Tracking.DnsPort` verso `127.0.0.1`;
  uscita UDP/TCP verso `Tracking.UpstreamDns` (`1.1.1.1` per impostazione predefinita).
- Le schede di rete fisiche attive vengono configurate per usare `127.0.0.1` come DNS.
- Il proxy è incluso nell'eseguibile pubblicato; non sono necessari pacchetti aggiuntivi.
- Dopo l'avvio del servizio viene verificata la presenza del listener TCP e UDP sulla porta 53.
- Disinstallazione e rimozione del task ripristinano i DNS delle schede attive a DHCP.
- Il listener inoltra i domini non bloccati a `Tracking.UpstreamDns`, che accetta solo un
  indirizzo IP con porta facoltativa (`1.1.1.1` oppure `1.1.1.1:53`). Ogni query viene gestita
  in modo indipendente: se l'upstream non risponde entro 5 secondi il client riceve `SERVFAIL`,
  senza rallentare le altre risoluzioni.
- Le query bloccate ricevono `0.0.0.0` (record `A`), `::` (record `AAAA`) oppure una risposta
  vuota per gli altri tipi di record.
- Mentre al computer ci sono solo account esenti, il proxy blocca soltanto le categorie bloccate per
  tutti (vedi [Utenti filtrati](#utenti-filtrati)); quando le regole cambiano svuota la cache DNS di
  Windows con `ipconfig /flushdns`.
- Il nome `use-application-dns.net` riceve sempre `NXDOMAIN`, per tutti gli account e senza
  registrarlo, così Firefox non attiva da solo il DNS crittografato (vedi
  [DNS crittografato e VPN](#dns-crittografato-e-vpn)).
- Il proxy resta attivo anche con `Tracking.Enabled = false`, perché Windows risolve tutti i nomi
  tramite `127.0.0.1`: in questo caso i tentativi bloccati non vengono registrati.
- Una fonte di categoria irraggiungibile e senza copia in cache viene saltata e registrata nel log:
  le altre categorie e i domini configurati restano applicati.
