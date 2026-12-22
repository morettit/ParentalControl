# Code signing and SmartScreen

**Languages:** English | [Español](CodeSigning.es.md) | [Français](CodeSigning.fr.md) | [Italiano](CodeSigning.md)

## Table of contents

- [Why Windows shows a warning](#why-windows-shows-a-warning)
- [Until the executables are signed](#until-the-executables-are-signed)
- [Getting a certificate](#getting-a-certificate)
- [Signing locally](#signing-locally)
- [Signing in the release workflow](#signing-in-the-release-workflow)
- [Provenance attestations](#provenance-attestations)
- [Linux and macOS](#linux-and-macos)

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

1. Compare the hash of the downloaded file with its line in the `SHA256SUMS` file of the release,
   for example that of
   [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe)
   in
   [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.1.0-win-x64.exe -Algorithm SHA256
   ```

   Since 2.1.0 the [provenance attestation](#provenance-attestations) can be checked as well.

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
```

The script signs the interface and the CLI before putting them in the zip and in the Full
executable, then the Full executable, with SHA-256 and a timestamp that keeps the signature valid
after the certificate expires (`-TimestampServer`, `http://timestamp.digicert.com` by default). It
stops if a file does not turn out signed with that certificate, and it computes `SHA256SUMS` on the
signed files, which are only the Windows ones. The release that the workflow creates for the tag
has a single `SHA256SUMS-<tag>.txt` for every system instead: to put the Windows files there,
update their lines in that file too.

```powershell
$tag = "v2.1.0"
gh release download $tag --pattern "SHA256SUMS-$tag.txt" --dir release\published --clobber
$others = Get-Content "release\published\SHA256SUMS-$tag.txt" | Where-Object { $_ -notlike "*-win-x64.*" }
$sums = @($others) + @(Get-Content "release\assets\SHA256SUMS-$tag.txt")
[IO.File]::WriteAllText("$PWD\release\published\SHA256SUMS-$tag.txt", ($sums -join "`n") + "`n")
$windows = Get-ChildItem release\assets -File | Where-Object Name -notlike "SHA256SUMS*"
gh release upload $tag $windows.FullName "release\published\SHA256SUMS-$tag.txt" --clobber
```

The provenance attestations created by the workflow remain those of the unsigned files: for the
files signed locally and for the new `SHA256SUMS`, `gh attestation verify` finds none, and on
Windows the signature takes over. Signing in the workflow avoids both.

## Signing in the release workflow

The `windows` job of the `Release` workflow builds the files in three steps, between which a
signing service can sign the executables:

| After the step | Files to sign |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` and `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

The last step, `Build release assets` (`-Step Assets`), creates the zips and copies the executables;
the `checksums` job then computes a single `SHA256SUMS` with the files of every system and the
`publish` job creates the attestations, so the hashes and the attestations cover the signed files.
Each service offers a GitHub action to add after the two steps:
`signpath/github-action-submit-signing-request`, which takes the files uploaded with
`actions/upload-artifact`, `SSLcom/esigner-codesign` or `Azure/artifact-signing-action`. The
credentials go in the repository secrets, and the signed files must replace the originals at the
same path, also when the action writes them to another folder.

## Provenance attestations

Since 2.1.0 the `publish` job of the `Release` workflow creates a provenance attestation for every
file of the release, `SHA256SUMS` included, with
[`actions/attest`](https://github.com/actions/attest). The attestation is signed with a short-lived
[Sigstore](https://www.sigstore.dev/) certificate tied to the workflow, so it needs no keys or
secrets, and it is recorded in the public Sigstore log. With [GitHub CLI](https://cli.github.com/), for example for
[`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz):

```bash
gh attestation verify ParentalControl-CLI-v2.1.0-linux-x64.tar.gz --repo morettit/ParentalControl
```

The command confirms that the file was built by the workflow of this repository and shows the
workflow and the tag it comes from. Unlike a code signature, the attestation does not change the
file and the operating system does not check it: it must be checked by hand, like `SHA256SUMS`.
The rehearsals of the release on the `port/**` branches create no attestations.

## Linux and macOS

- **Linux.** The `.deb` and `.rpm` packages are not signed: `SHA256SUMS` and the attestations are
  enough for the assets of a release. A GPG signature is needed for an APT or RPM repository,
  planned for later. Fedora 45 checks the signatures of RPM packages: `dnf` installs the package
  with a warning that it skipped the OpenPGP checks, while `rpm -i` refuses it.
- **macOS.** Without the Apple Developer Program there is no Developer ID and no notarization: the
  script signs the program and the SQLite library with an ad hoc signature (`codesign --sign -`),
  free and without a certificate, which Apple silicon requires of every program but which
  Gatekeeper does not trust. An archive downloaded with a browser is quarantined: download it with
  `curl`, or remove the quarantine with `xattr -d com.apple.quarantine <archive>` before extracting
  it ([macOS](CLI.en.md#macos-preview)). There is no need to turn Gatekeeper off altogether with
  `spctl --master-disable`, and it should not be done.
