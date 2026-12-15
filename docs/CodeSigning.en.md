# Code signing and SmartScreen

**Languages:** English | [Español](CodeSigning.es.md) | [Français](CodeSigning.fr.md) | [Italiano](CodeSigning.md)

## Table of contents

- [Why Windows shows a warning](#why-windows-shows-a-warning)
- [Until the executables are signed](#until-the-executables-are-signed)
- [Getting a certificate](#getting-a-certificate)
- [Signing locally](#signing-locally)
- [Signing in the release workflow](#signing-in-the-release-workflow)

## Why Windows shows a warning

Microsoft Defender SmartScreen checks files downloaded from the Internet before they run and rates
their reputation in two ways: the reputation of the publisher, which requires a digital signature
with a trusted certificate, and that of the single file, which grows with downloads that cause no
problems ([Microsoft documentation](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).

- An unsigned executable starts again from zero with every version: each release shows **Windows
  protected your PC** until that file has gathered enough downloads.
- A signed executable shows the verified publisher name. The first versions may still get the
  warning, but the reputation builds up on the certificate and also applies to later versions
  signed with the same identity.
- EV certificates no longer avoid the warning: paying for one for this reason is not worth it.
- On Windows 11, **Smart App Control**, when it is on, blocks unsigned executables without a
  reputation, with no button to run them anyway. It checks every executable, including the ones
  the Full executable unpacks.

No change to the code can avoid the warning: the lasting solution is to sign every release with the
same certificate. The release script already signs the interface, the CLI and the Full executable
as soon as a certificate is available.

## Until the executables are signed

1. Compare the hash of the downloaded file with its line in `SHA256SUMS-<tag>.txt`:

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.0.0-win-x64.exe -Algorithm SHA256
   ```

2. If it matches, choose **More info** and then **Run anyway** in the SmartScreen window.

With Smart App Control on, unsigned versions do not start.

## Getting a certificate

Since June 2023 the private key of a code signing certificate must be kept on certified hardware, a
token or a cloud service: certificate authorities no longer issue `.pfx` files. Options for a
developer publishing this open source project (December 2026):

| Option | Cost | Publisher shown | Signing in the workflow | Conditions |
|---|---|---|---|---|
| [SignPath Foundation](https://signpath.org/) | free for open source projects | SignPath Foundation | yes, and it attests that the executable was built from this repository | application for admission, "Code signing policy" section in the README, manual approval of every release |
| [Certum Open Source Code Signing](https://shop.certum.eu/) | from €49 a year (SimplySign cloud) | Open Source Developer, first and last name | on the PC with SimplySign Desktop; in the workflow only with unofficial actions that use the SimplySign TOTP seed | non-commercial open source software only, valid for one year |
| [Certum Standard Code Signing](https://shop.certum.eu/) | from €209 a year (SimplySign cloud), less from resellers | first and last name | as Certum Open Source | commercial software too |
| Sectigo IV Code Signing (resellers) | about $320 for one year, plus a USB token | first and last name | no: the key is on a USB token plugged into the PC | identity checked with a document in an automated video call |
| [SSL.com](https://www.ssl.com/) IV Code Signing with eSigner | $129 a year plus $15 a month | first and last name | yes, with the `SSLcom/esigner-codesign` action | identity verification |
| [Azure Artifact Signing](https://azure.microsoft.com/pricing/details/artifact-signing/) | $9.99 a month | organisation name | yes, with the `Azure/artifact-signing-action` action | individuals only in the USA and Canada, organisations in the European Union too |
| Microsoft Store | - | Microsoft | - | would require an MSIX package, a poor fit for a program that installs a service and changes hosts, DNS and firewall |

The recommended path is to apply to SignPath Foundation first: it is free and verifies where the
executables come from. If it is not granted, or to sign with your own name, Certum Open Source is
the cheapest option: signing happens on the PC with the release script, while a workflow would
have to hand the TOTP seed to an unofficial action. SSL.com costs more but signs in the workflow
with an official action.

## Signing locally

With the certificate visible in the Windows certificate store, for example on a token or through
SimplySign Desktop or eSigner CKA:

```powershell
$certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
.\scripts\build-release.ps1 -Tag v2.1.0 -Certificate $certificate
gh release upload v2.1.0 (Get-ChildItem release\assets -File).FullName --clobber
```

The script signs the interface and the CLI before putting them in the zip and in the Full
executable, then the Full executable, with SHA-256 and a timestamp that keeps the signature valid
after the certificate expires (`-TimestampServer`, `http://timestamp.digicert.com` by default). It
stops if a file does not turn out signed with that certificate, and it computes `SHA256SUMS` on the
signed files. Uploading with `--clobber` replaces the files of the release that the workflow created
for the tag.

## Signing in the release workflow

The `Release` workflow builds the files in three steps, between which a signing service can sign the
executables:

| After the step | Files to sign |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` and `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

The last step, `Build release assets` (`-Step Assets`), creates the zips, copies the executables and
computes `SHA256SUMS`. Each service offers a GitHub action to add after the two steps:
`signpath/github-action-submit-signing-request`, which takes the files uploaded with
`actions/upload-artifact`, `SSLcom/esigner-codesign` or `Azure/artifact-signing-action`. The
credentials go in the repository secrets, and the signed files must replace the originals at the
same path, also when the action writes them to another folder.
