# Signature du code et SmartScreen

**Langues :** [English](CodeSigning.en.md) | [Español](CodeSigning.es.md) | Français | [Italiano](CodeSigning.md)

## Sommaire

- [Pourquoi Windows affiche un avertissement](#pourquoi-windows-affiche-un-avertissement)
- [Tant que les exécutables ne sont pas signés](#tant-que-les-exécutables-ne-sont-pas-signés)
- [Obtenir un certificat](#obtenir-un-certificat)
- [Signer en local](#signer-en-local)
- [Signer dans le workflow de release](#signer-dans-le-workflow-de-release)
- [Attestations de provenance](#attestations-de-provenance)
- [Linux et macOS](#linux-et-macos)

## Pourquoi Windows affiche un avertissement

Microsoft Defender SmartScreen contrôle les fichiers téléchargés depuis Internet avant leur
exécution et évalue leur réputation de deux façons : celle de l'éditeur, qui exige une signature
numérique avec un certificat de confiance, et celle du fichier lui-même, qui augmente avec les
téléchargements sans problème
([documentation Microsoft](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).

- Un exécutable non signé repart de zéro à chaque version : chaque release affiche **Windows a
  protégé votre ordinateur** tant que ce fichier n'a pas cumulé assez de téléchargements.
- Un exécutable signé affiche le nom de l'éditeur vérifié. Les premières versions peuvent encore
  recevoir l'avertissement, mais la réputation s'accumule sur le certificat et vaut aussi pour les
  versions suivantes signées avec la même identité.
- Les certificats EV n'évitent plus l'avertissement : il ne vaut pas la peine de les payer pour
  cette raison.
- Sous Windows 11, **Smart App Control**, lorsqu'il est activé, bloque les exécutables non signés
  sans réputation, sans bouton pour les exécuter quand même. Il contrôle tous les exécutables, y
  compris ceux que l'exécutable Full extrait.

Aucune modification du code ne peut éviter l'avertissement : la solution durable est de signer
chaque release avec le même certificat. Le script de release signe déjà l'interface, la CLI et
l'exécutable Full dès qu'un certificat est disponible.

## Tant que les exécutables ne sont pas signés

1. Comparer l'empreinte du fichier téléchargé avec sa ligne dans le fichier `SHA256SUMS` de la
   release, par exemple celle de
   [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe)
   dans
   [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) :

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.1.0-win-x64.exe -Algorithm SHA256
   ```

   Depuis la 2.1.0, on peut aussi vérifier
   l'[attestation de provenance](#attestations-de-provenance).

2. Si elle correspond, choisir **Informations complémentaires** puis **Exécuter quand même** dans la
   fenêtre de SmartScreen.

Avec Smart App Control activé, les versions non signées ne démarrent pas.

## Obtenir un certificat

Depuis juin 2023, la clé privée d'un certificat de signature du code doit être conservée sur un
matériel certifié, un jeton ou un service cloud : les autorités de certification ne délivrent plus
de fichiers `.pfx`. Options pour un développeur qui publie ce projet open source (décembre 2026) :

| Option | Coût | Éditeur affiché | Signature dans le workflow | Conditions |
|---|---|---|---|---|
| [SignPath Foundation](https://signpath.org/) | gratuite pour les projets open source | SignPath Foundation | oui, et elle atteste que l'exécutable a été compilé depuis ce dépôt | demande d'admission, section « Code signing policy » dans le README, approbation manuelle de chaque release |
| [Certum Open Source Code Signing](https://shop.certum.eu/) | à partir de 49 € par an (cloud SimplySign) | Open Source Developer, prénom et nom | depuis le PC avec SimplySign Desktop ; dans le workflow seulement avec des actions non officielles qui utilisent la graine TOTP de SimplySign | logiciels open source non commerciaux uniquement, validité d'un an |
| [Certum Standard Code Signing](https://shop.certum.eu/) | à partir de 209 € par an (cloud SimplySign), moins chez les revendeurs | prénom et nom | comme Certum Open Source | logiciels commerciaux aussi |
| Sectigo IV Code Signing (revendeurs) | environ 320 $ pour un an, plus un jeton USB | prénom et nom | non : la clé est sur un jeton USB branché au PC | identité vérifiée avec un document lors d'un appel vidéo automatisé |
| [SSL.com](https://www.ssl.com/) IV Code Signing avec eSigner | 129 $ par an plus 15 $ par mois | prénom et nom | oui, avec l'action `SSLcom/esigner-codesign` | vérification de l'identité |
| [Azure Artifact Signing](https://azure.microsoft.com/pricing/details/artifact-signing/) | 9,99 $ par mois | nom de l'organisation | oui, avec l'action `Azure/artifact-signing-action` | particuliers uniquement aux États-Unis et au Canada, organisations aussi dans l'Union européenne |
| Microsoft Store | - | Microsoft | - | exigerait un paquet MSIX, peu adapté à un programme qui installe un service et modifie hosts, DNS et pare-feu |

Le parcours conseillé est de demander d'abord l'admission à SignPath Foundation, gratuite et avec la
vérification de l'origine des exécutables. Si elle n'est pas accordée, ou pour signer à son propre
nom, Certum Open Source est l'option la moins chère : la signature se fait depuis le PC avec le
script de release, alors qu'un workflow devrait confier la graine TOTP à une action non officielle.
SSL.com coûte plus cher mais signe dans le workflow avec une action officielle.

## Signer en local

Avec le certificat visible dans le magasin de certificats de Windows, par exemple sur un jeton ou
via SimplySign Desktop ou eSigner CKA :

```powershell
$certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
.\scripts\build-release.ps1 -Tag v2.1.0 -Certificate $certificate
```

Le script signe l'interface et la CLI avant de les placer dans le zip et dans l'exécutable Full,
puis l'exécutable Full, avec SHA-256 et un horodatage qui garde la signature valide après
l'expiration du certificat (`-TimestampServer`, `http://timestamp.digicert.com` par défaut). Il
s'arrête si un fichier n'est pas signé avec ce certificat et calcule `SHA256SUMS` sur les fichiers
signés, qui ne sont que ceux de Windows. La release que le workflow crée pour le tag a en revanche
un seul `SHA256SUMS-<tag>.txt` pour tous les systèmes : pour y remplacer les fichiers Windows, il
faut aussi mettre à jour leurs lignes dans ce fichier.

```powershell
$tag = "v2.1.0"
gh release download $tag --pattern "SHA256SUMS-$tag.txt" --dir release\published --clobber
$others = Get-Content "release\published\SHA256SUMS-$tag.txt" | Where-Object { $_ -notlike "*-win-x64.*" }
$sums = @($others) + @(Get-Content "release\assets\SHA256SUMS-$tag.txt")
[IO.File]::WriteAllText("$PWD\release\published\SHA256SUMS-$tag.txt", ($sums -join "`n") + "`n")
$windows = Get-ChildItem release\assets -File | Where-Object Name -notlike "SHA256SUMS*"
gh release upload $tag $windows.FullName "release\published\SHA256SUMS-$tag.txt" --clobber
```

Les attestations de provenance créées par le workflow restent celles des fichiers non signés :
pour les fichiers signés en local et pour le nouveau `SHA256SUMS`, `gh attestation verify` n'en
trouve aucune, et sous Windows c'est la signature qui compte. Signer dans le workflow évite les
deux.

## Signer dans le workflow de release

Le job `windows` du workflow `Release` construit les fichiers en trois étapes, entre lesquelles un
service de signature peut signer les exécutables :

| Après l'étape | Fichiers à signer |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` et `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

La dernière étape, `Build release assets` (`-Step Assets`), crée les zip et copie les exécutables ;
le job `checksums` calcule ensuite un seul `SHA256SUMS` avec les fichiers de tous les systèmes et le
job `publish` crée les attestations, si bien que les empreintes et les attestations portent sur les
fichiers signés. Chaque service propose une action GitHub à ajouter après les deux étapes :
`signpath/github-action-submit-signing-request`, qui reçoit les fichiers envoyés avec
`actions/upload-artifact`, `SSLcom/esigner-codesign` ou `Azure/artifact-signing-action`. Les
identifiants vont dans les secrets du dépôt, et les fichiers signés doivent remplacer les originaux
au même chemin, même lorsque l'action les écrit dans un autre dossier.

## Attestations de provenance

Depuis la 2.1.0, le job `publish` du workflow `Release` crée une attestation de provenance pour
chaque fichier de la release, `SHA256SUMS` compris, avec
[`actions/attest`](https://github.com/actions/attest). L'attestation est signée avec un certificat
temporaire de [Sigstore](https://www.sigstore.dev/) lié au workflow, elle ne demande donc ni clé ni
secret, et elle est inscrite dans le registre public de Sigstore. Avec
[GitHub CLI](https://cli.github.com/), par exemple pour
[`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz) :

```bash
gh attestation verify ParentalControl-CLI-v2.1.0-linux-x64.tar.gz --repo morettit/ParentalControl
```

La commande confirme que le fichier a été produit par le workflow de ce dépôt et indique le
workflow et le tag dont il provient. Contrairement à une signature du code, l'attestation ne
modifie pas le fichier et le système d'exploitation ne la contrôle pas : il faut la vérifier à la
main, comme `SHA256SUMS`. Les répétitions de la release sur les branches `port/**` ne créent pas
d'attestations.

## Linux et macOS

- **Linux.** Les paquets `.deb` et `.rpm` ne sont pas signés : pour les assets d'une release,
  `SHA256SUMS` et les attestations suffisent. Une signature GPG sert à un dépôt APT ou RPM, prévu
  plus tard. Fedora 45 contrôle les signatures des paquets RPM : `dnf` installe le paquet en
  avertissant qu'il a sauté les contrôles OpenPGP, alors que `rpm -i` le refuse.
- **macOS.** Sans Apple Developer Program, il n'y a ni Developer ID ni notarisation : le script
  signe le programme et la bibliothèque SQLite avec une signature ad hoc (`codesign --sign -`),
  gratuite et sans certificat, qu'Apple silicon exige de tout programme mais à laquelle Gatekeeper
  ne fait pas confiance. Une archive téléchargée avec un navigateur est mise en quarantaine : on la
  télécharge avec `curl` ou on retire la quarantaine avec `xattr -d com.apple.quarantine <archive>`
  avant de l'extraire ([macOS](CLI.fr.md#macos-préversion)). Il n'est ni nécessaire ni conseillé
  de désactiver entièrement Gatekeeper avec `spctl --master-disable`.
