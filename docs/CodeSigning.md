# Firma del codice e SmartScreen

**Lingue:** [English](CodeSigning.en.md) | [Español](CodeSigning.es.md) | [Français](CodeSigning.fr.md) | Italiano

## Indice

- [Perché Windows mostra un avviso](#perché-windows-mostra-un-avviso)
- [Finché gli eseguibili non sono firmati](#finché-gli-eseguibili-non-sono-firmati)
- [Come ottenere un certificato](#come-ottenere-un-certificato)
- [Firmare in locale](#firmare-in-locale)
- [Firmare nel workflow di release](#firmare-nel-workflow-di-release)
- [Attestazioni di provenienza](#attestazioni-di-provenienza)
- [Linux e macOS](#linux-e-macos)

## Perché Windows mostra un avviso

Microsoft Defender SmartScreen controlla i file scaricati da Internet prima di avviarli e ne valuta
la reputazione in due modi: quella dell'editore, che richiede una firma digitale con un certificato
attendibile, e quella del singolo file, che cresce con i download senza problemi
([documentazione Microsoft](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).

- Un eseguibile non firmato riparte da zero a ogni versione: ogni release mostra **Windows ha
  protetto il PC** finché quel file non ha accumulato abbastanza download.
- Un eseguibile firmato mostra il nome dell'editore verificato. Le prime versioni possono ricevere
  ancora l'avviso, ma la reputazione si accumula sul certificato e vale anche per le versioni
  successive firmate con la stessa identità.
- I certificati EV non evitano più l'avviso: non conviene pagarli per questo motivo.
- Su Windows 11 **Smart App Control**, quando è attivo, blocca gli eseguibili non firmati privi di
  reputazione, senza un pulsante per avviarli comunque. Controlla tutti gli eseguibili, compresi
  quelli che l'eseguibile Full estrae.

Nessuna modifica al codice può evitare l'avviso: la soluzione stabile è firmare ogni release con lo
stesso certificato. Lo script di release firma già l'interfaccia, la CLI e l'eseguibile Full appena
è disponibile un certificato.

## Finché gli eseguibili non sono firmati

1. Confrontare l'impronta del file scaricato con la sua riga nel file `SHA256SUMS` della release,
   per esempio quella di
   [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe)
   in
   [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.1.0-win-x64.exe -Algorithm SHA256
   ```

   Dalla 2.1.0 si può verificare anche
   l'[attestazione di provenienza](#attestazioni-di-provenienza).

2. Se coincide, nella finestra di SmartScreen scegliere **Ulteriori informazioni** e poi
   **Esegui comunque**.

Con Smart App Control attivo le versioni non firmate non si avviano.

## Come ottenere un certificato

Dal giugno 2023 la chiave privata di un certificato di firma del codice deve stare in un dispositivo
certificato, un token o un servizio cloud: le autorità di certificazione non rilasciano più file
`.pfx`. Opzioni per uno sviluppatore che pubblica questo progetto open source (dicembre 2026):

| Opzione | Costo | Editore mostrato | Firma nel workflow | Condizioni |
|---|---|---|---|---|
| [SignPath Foundation](https://signpath.org/) | gratuita per i progetti open source | SignPath Foundation | sì, e attesta che l'eseguibile è stato compilato da questo repository | domanda di ammissione, sezione "Code signing policy" nel README, approvazione manuale di ogni release |
| [Certum Open Source Code Signing](https://shop.certum.eu/) | da 49 € l'anno (cloud SimplySign) | Open Source Developer, nome e cognome | dal PC con SimplySign Desktop; nel workflow solo con azioni non ufficiali che usano il seed TOTP di SimplySign | solo software open source non commerciale, validità di un anno |
| [Certum Standard Code Signing](https://shop.certum.eu/) | da 209 € l'anno (cloud SimplySign), meno presso i rivenditori | nome e cognome | come Certum Open Source | anche per software commerciale |
| Sectigo IV Code Signing (rivenditori) | circa 320 $ per un anno, più un token USB | nome e cognome | no: la chiave sta su un token USB collegato al PC | identità verificata con un documento in una videochiamata automatica |
| [SSL.com](https://www.ssl.com/) IV Code Signing con eSigner | 129 $ l'anno più 15 $ al mese | nome e cognome | sì, con l'azione `SSLcom/esigner-codesign` | verifica dell'identità |
| [Azure Artifact Signing](https://azure.microsoft.com/pricing/details/artifact-signing/) | 9,99 $ al mese | nome dell'organizzazione | sì, con l'azione `Azure/artifact-signing-action` | persone fisiche solo negli USA e in Canada, organizzazioni anche nell'Unione europea |
| Microsoft Store | - | Microsoft | - | richiederebbe un pacchetto MSIX, poco adatto a un programma che installa un servizio e modifica hosts, DNS e firewall |

Il percorso consigliato è chiedere prima l'ammissione a SignPath Foundation, gratuita e con la
verifica dell'origine degli eseguibili. Se non viene concessa, o per firmare con il proprio nome,
Certum Open Source è l'opzione più economica: si firma dal PC con lo script di release, mentre in un
workflow bisognerebbe affidare il seed TOTP a un'azione non ufficiale. SSL.com costa di più ma firma
nel workflow con un'azione ufficiale.

## Firmare in locale

Con il certificato visibile nell'archivio certificati di Windows, per esempio su un token oppure
tramite SimplySign Desktop o eSigner CKA:

```powershell
$certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
.\scripts\build-release.ps1 -Tag v2.1.0 -Certificate $certificate
```

Lo script firma l'interfaccia e la CLI prima di inserirle nello zip e nell'eseguibile Full, poi
l'eseguibile Full, con SHA-256 e una marca temporale che mantiene valida la firma dopo la scadenza
del certificato (`-TimestampServer`, predefinito `http://timestamp.digicert.com`). Si ferma se un
file non risulta firmato con quel certificato e calcola `SHA256SUMS` sui file firmati, che sono
solo quelli di Windows. La release creata dal workflow per il tag ha invece un unico
`SHA256SUMS-<tag>.txt` per tutti i sistemi: per sostituirvi i file di Windows si aggiornano anche
le loro righe in quel file.

```powershell
$tag = "v2.1.0"
gh release download $tag --pattern "SHA256SUMS-$tag.txt" --dir release\published --clobber
$others = Get-Content "release\published\SHA256SUMS-$tag.txt" | Where-Object { $_ -notlike "*-win-x64.*" }
$sums = @($others) + @(Get-Content "release\assets\SHA256SUMS-$tag.txt")
[IO.File]::WriteAllText("$PWD\release\published\SHA256SUMS-$tag.txt", ($sums -join "`n") + "`n")
$windows = Get-ChildItem release\assets -File | Where-Object Name -notlike "SHA256SUMS*"
gh release upload $tag $windows.FullName "release\published\SHA256SUMS-$tag.txt" --clobber
```

Le attestazioni di provenienza create dal workflow restano quelle dei file non firmati: per i file
firmati in locale e per il nuovo `SHA256SUMS`, `gh attestation verify` non ne trova, e su Windows
vale la firma. Firmare nel workflow evita entrambe le cose.

## Firmare nel workflow di release

Il job `windows` del workflow `Release` costruisce i file in tre passaggi, tra i quali un servizio
di firma può firmare gli eseguibili:

| Dopo il passaggio | File da firmare |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` e `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

L'ultimo passaggio, `Build release assets` (`-Step Assets`), crea gli zip e copia gli eseguibili;
il job `checksums` calcola poi un unico `SHA256SUMS` con i file di tutti i sistemi e il job
`publish` crea le attestazioni, così impronte e attestazioni riguardano i file firmati. Ogni
servizio offre un'azione GitHub da aggiungere dopo i due passaggi:
`signpath/github-action-submit-signing-request`, che riceve i file caricati con
`actions/upload-artifact`, `SSLcom/esigner-codesign` oppure `Azure/artifact-signing-action`. Le
credenziali vanno nei secret del repository e i file firmati devono sostituire gli originali nello
stesso percorso, anche quando l'azione li scrive in un'altra cartella.

## Attestazioni di provenienza

Dalla 2.1.0 il job `publish` del workflow `Release` crea un'attestazione di provenienza per ogni
file della release, compreso `SHA256SUMS`, con
[`actions/attest`](https://github.com/actions/attest). L'attestazione è firmata con un certificato
temporaneo di [Sigstore](https://www.sigstore.dev/) legato al workflow, quindi non servono chiavi
né segreti, ed è registrata nel registro pubblico di Sigstore. Con
[GitHub CLI](https://cli.github.com/), per esempio per
[`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz):

```bash
gh attestation verify ParentalControl-CLI-v2.1.0-linux-x64.tar.gz --repo morettit/ParentalControl
```

Il comando conferma che il file è stato prodotto dal workflow di questo repository e mostra il
workflow e il tag da cui viene. A differenza di una firma del codice, l'attestazione non cambia il
file e il sistema operativo non la controlla: va verificata a mano, come `SHA256SUMS`. Le prove
della release sui branch `port/**` non creano attestazioni.

## Linux e macOS

- **Linux.** I pacchetti `.deb` e `.rpm` non sono firmati: per gli asset della release bastano
  `SHA256SUMS` e le attestazioni. Una firma GPG serve a un repository APT o RPM, previsto più
  avanti. Fedora 45 controlla le firme dei pacchetti RPM: `dnf` installa il pacchetto avvisando
  che ha saltato i controlli OpenPGP, mentre `rpm -i` lo rifiuta.
- **macOS.** Senza Apple Developer Program non ci sono un Developer ID né la notarizzazione: lo
  script firma il programma e la libreria SQLite con una firma ad hoc (`codesign --sign -`),
  gratuita e senza certificato, che Apple Silicon richiede a ogni programma ma di cui Gatekeeper
  non si fida. Un archivio scaricato con un browser è in quarantena: lo si scarica con `curl`
  oppure si toglie la quarantena con `xattr -d com.apple.quarantine <archivio>` prima di
  estrarlo ([macOS](CLI.md#macos-anteprima)). Non serve, e non va fatto, disattivare Gatekeeper
  per intero con `spctl --master-disable`.
