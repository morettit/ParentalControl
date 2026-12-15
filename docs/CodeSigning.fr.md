# Signature du code et SmartScreen

**Langues :** [English](CodeSigning.en.md) | [Español](CodeSigning.es.md) | Français | [Italiano](CodeSigning.md)

## Sommaire

- [Pourquoi Windows affiche un avertissement](#pourquoi-windows-affiche-un-avertissement)
- [Tant que les exécutables ne sont pas signés](#tant-que-les-exécutables-ne-sont-pas-signés)
- [Obtenir un certificat](#obtenir-un-certificat)
- [Signer en local](#signer-en-local)
- [Signer dans le workflow de release](#signer-dans-le-workflow-de-release)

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

1. Comparer l'empreinte du fichier téléchargé avec sa ligne dans `SHA256SUMS-<tag>.txt` :

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.0.0-win-x64.exe -Algorithm SHA256
   ```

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
gh release upload v2.1.0 (Get-ChildItem release\assets -File).FullName --clobber
```

Le script signe l'interface et la CLI avant de les placer dans le zip et dans l'exécutable Full,
puis l'exécutable Full, avec SHA-256 et un horodatage qui garde la signature valide après
l'expiration du certificat (`-TimestampServer`, `http://timestamp.digicert.com` par défaut). Il
s'arrête si un fichier n'est pas signé avec ce certificat et calcule `SHA256SUMS` sur les fichiers
signés. L'envoi avec `--clobber` remplace les fichiers de la release que le workflow a créée pour le
tag.

## Signer dans le workflow de release

Le workflow `Release` construit les fichiers en trois étapes, entre lesquelles un service de
signature peut signer les exécutables :

| Après l'étape | Fichiers à signer |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` et `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

La dernière étape, `Build release assets` (`-Step Assets`), crée les zip, copie les exécutables et
calcule `SHA256SUMS`. Chaque service propose une action GitHub à ajouter après les deux étapes :
`signpath/github-action-submit-signing-request`, qui reçoit les fichiers envoyés avec
`actions/upload-artifact`, `SSLcom/esigner-codesign` ou `Azure/artifact-signing-action`. Les
identifiants vont dans les secrets du dépôt, et les fichiers signés doivent remplacer les originaux
au même chemin, même lorsque l'action les écrit dans un autre dossier.
