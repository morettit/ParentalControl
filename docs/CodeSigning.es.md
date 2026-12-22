# Firma de código y SmartScreen

**Idiomas:** [English](CodeSigning.en.md) | Español | [Français](CodeSigning.fr.md) | [Italiano](CodeSigning.md)

## Índice

- [Por qué Windows muestra un aviso](#por-qué-windows-muestra-un-aviso)
- [Mientras los ejecutables no estén firmados](#mientras-los-ejecutables-no-estén-firmados)
- [Cómo obtener un certificado](#cómo-obtener-un-certificado)
- [Firmar en local](#firmar-en-local)
- [Firmar en el workflow de release](#firmar-en-el-workflow-de-release)
- [Atestaciones de procedencia](#atestaciones-de-procedencia)
- [Linux y macOS](#linux-y-macos)

## Por qué Windows muestra un aviso

Microsoft Defender SmartScreen comprueba los archivos descargados de Internet antes de ejecutarlos y
valora su reputación de dos formas: la del editor, que requiere una firma digital con un certificado
de confianza, y la de cada archivo, que crece con las descargas sin problemas
([documentación de Microsoft](https://learn.microsoft.com/windows/apps/package-and-deploy/smartscreen-reputation)).

- Un ejecutable sin firmar vuelve a empezar desde cero con cada versión: cada release muestra
  **Windows protegió su PC** hasta que ese archivo acumula suficientes descargas.
- Un ejecutable firmado muestra el nombre del editor verificado. Las primeras versiones pueden
  recibir todavía el aviso, pero la reputación se acumula en el certificado y vale también para las
  versiones siguientes firmadas con la misma identidad.
- Los certificados EV ya no evitan el aviso: no compensa pagarlos por este motivo.
- En Windows 11, **Smart App Control**, cuando está activado, bloquea los ejecutables sin firmar y
  sin reputación, sin un botón para ejecutarlos de todas formas. Comprueba todos los ejecutables,
  también los que extrae el ejecutable Full.

Ningún cambio en el código puede evitar el aviso: la solución estable es firmar cada release con el
mismo certificado. El script de release ya firma la interfaz, la CLI y el ejecutable Full en cuanto
hay un certificado disponible.

## Mientras los ejecutables no estén firmados

1. Comparar el hash del archivo descargado con su línea en el archivo `SHA256SUMS` de la release,
   por ejemplo la de
   [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe)
   en
   [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.1.0-win-x64.exe -Algorithm SHA256
   ```

   Desde la 2.1.0 también se puede verificar la
   [atestación de procedencia](#atestaciones-de-procedencia).

2. Si coincide, en la ventana de SmartScreen elegir **Más información** y luego **Ejecutar de todas
   formas**.

Con Smart App Control activado, las versiones sin firmar no se inician.

## Cómo obtener un certificado

Desde junio de 2023 la clave privada de un certificado de firma de código debe guardarse en un
dispositivo certificado, un token o un servicio en la nube: las autoridades de certificación ya no
emiten archivos `.pfx`. Opciones para un desarrollador que publica este proyecto de código abierto
(diciembre de 2026):

| Opción | Coste | Editor mostrado | Firma en el workflow | Condiciones |
|---|---|---|---|---|
| [SignPath Foundation](https://signpath.org/) | gratuita para proyectos de código abierto | SignPath Foundation | sí, y certifica que el ejecutable se compiló desde este repositorio | solicitud de admisión, sección "Code signing policy" en el README, aprobación manual de cada release |
| [Certum Open Source Code Signing](https://shop.certum.eu/) | desde 49 € al año (nube SimplySign) | Open Source Developer, nombre y apellidos | desde el PC con SimplySign Desktop; en el workflow solo con acciones no oficiales que usan la semilla TOTP de SimplySign | solo software de código abierto no comercial, validez de un año |
| [Certum Standard Code Signing](https://shop.certum.eu/) | desde 209 € al año (nube SimplySign), menos en revendedores | nombre y apellidos | como Certum Open Source | también para software comercial |
| Sectigo IV Code Signing (revendedores) | unos 320 $ por un año, más un token USB | nombre y apellidos | no: la clave está en un token USB conectado al PC | identidad verificada con un documento en una videollamada automática |
| [SSL.com](https://www.ssl.com/) IV Code Signing con eSigner | 129 $ al año más 15 $ al mes | nombre y apellidos | sí, con la acción `SSLcom/esigner-codesign` | verificación de identidad |
| [Azure Artifact Signing](https://azure.microsoft.com/pricing/details/artifact-signing/) | 9,99 $ al mes | nombre de la organización | sí, con la acción `Azure/artifact-signing-action` | personas físicas solo en EE. UU. y Canadá, organizaciones también en la Unión Europea |
| Microsoft Store | - | Microsoft | - | requeriría un paquete MSIX, poco adecuado para un programa que instala un servicio y modifica hosts, DNS y firewall |

El camino recomendado es solicitar primero la admisión en SignPath Foundation, gratuita y con la
verificación del origen de los ejecutables. Si no se concede, o para firmar con el propio nombre,
Certum Open Source es la opción más económica: se firma desde el PC con el script de release,
mientras que en un workflow habría que confiar la semilla TOTP a una acción no oficial. SSL.com
cuesta más pero firma en el workflow con una acción oficial.

## Firmar en local

Con el certificado visible en el almacén de certificados de Windows, por ejemplo en un token o a
través de SimplySign Desktop o eSigner CKA:

```powershell
$certificate = Get-ChildItem Cert:\CurrentUser\My -CodeSigningCert | Select-Object -First 1
.\scripts\build-release.ps1 -Tag v2.1.0 -Certificate $certificate
```

El script firma la interfaz y la CLI antes de incluirlas en el zip y en el ejecutable Full, luego el
ejecutable Full, con SHA-256 y una marca de tiempo que mantiene válida la firma después de que
caduque el certificado (`-TimestampServer`, `http://timestamp.digicert.com` por defecto). Se detiene
si un archivo no queda firmado con ese certificado y calcula `SHA256SUMS` sobre los archivos
firmados, que son solo los de Windows. La release que el workflow crea para la etiqueta tiene en
cambio un único `SHA256SUMS-<tag>.txt` para todos los sistemas: para sustituir en ella los
archivos de Windows hay que actualizar también sus líneas en ese archivo.

```powershell
$tag = "v2.1.0"
gh release download $tag --pattern "SHA256SUMS-$tag.txt" --dir release\published --clobber
$others = Get-Content "release\published\SHA256SUMS-$tag.txt" | Where-Object { $_ -notlike "*-win-x64.*" }
$sums = @($others) + @(Get-Content "release\assets\SHA256SUMS-$tag.txt")
[IO.File]::WriteAllText("$PWD\release\published\SHA256SUMS-$tag.txt", ($sums -join "`n") + "`n")
$windows = Get-ChildItem release\assets -File | Where-Object Name -notlike "SHA256SUMS*"
gh release upload $tag $windows.FullName "release\published\SHA256SUMS-$tag.txt" --clobber
```

Las atestaciones de procedencia creadas por el workflow siguen siendo las de los archivos sin
firmar: para los archivos firmados en local y para el nuevo `SHA256SUMS`, `gh attestation verify`
no encuentra ninguna, y en Windows vale la firma. Firmar en el workflow evita ambas cosas.

## Firmar en el workflow de release

El job `windows` del workflow `Release` genera los archivos en tres pasos, entre los cuales un
servicio de firma puede firmar los ejecutables:

| Después del paso | Archivos que firmar |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` y `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

El último paso, `Build release assets` (`-Step Assets`), crea los zip y copia los ejecutables; el
job `checksums` calcula luego un único `SHA256SUMS` con los archivos de todos los sistemas y el job
`publish` crea las atestaciones, de modo que los hashes y las atestaciones corresponden a los
archivos firmados. Cada servicio ofrece una acción de GitHub que añadir después de los dos pasos:
`signpath/github-action-submit-signing-request`, que recibe los archivos subidos con
`actions/upload-artifact`, `SSLcom/esigner-codesign` o `Azure/artifact-signing-action`. Las
credenciales van en los secretos del repositorio, y los archivos firmados deben sustituir a los
originales en la misma ruta, también cuando la acción los escribe en otra carpeta.

## Atestaciones de procedencia

Desde la 2.1.0 el job `publish` del workflow `Release` crea una atestación de procedencia para cada
archivo de la release, incluido `SHA256SUMS`, con
[`actions/attest`](https://github.com/actions/attest). La atestación se firma con un certificado
temporal de [Sigstore](https://www.sigstore.dev/) ligado al workflow, así que no necesita claves
ni secretos, y queda inscrita en el registro público de Sigstore. Con
[GitHub CLI](https://cli.github.com/), por ejemplo para
[`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz):

```bash
gh attestation verify ParentalControl-CLI-v2.1.0-linux-x64.tar.gz --repo morettit/ParentalControl
```

El comando confirma que el archivo lo generó el workflow de este repositorio y muestra el workflow
y la etiqueta de los que procede. A diferencia de una firma de código, la atestación no cambia el
archivo y el sistema operativo no la comprueba: hay que verificarla a mano, como `SHA256SUMS`. Los
ensayos de la release en las ramas `port/**` no crean atestaciones.

## Linux y macOS

- **Linux.** Los paquetes `.deb` y `.rpm` no están firmados: para los assets de una release bastan
  `SHA256SUMS` y las atestaciones. Una firma GPG hace falta para un repositorio APT o RPM, previsto
  más adelante. Fedora 45 comprueba las firmas de los paquetes RPM: `dnf` instala el paquete
  avisando de que ha omitido las comprobaciones OpenPGP, mientras que `rpm -i` lo rechaza.
- **macOS.** Sin el Apple Developer Program no hay Developer ID ni notarización: el script firma
  el programa y la biblioteca SQLite con una firma ad hoc (`codesign --sign -`), gratuita y sin
  certificado, que Apple silicon exige a todo programa pero en la que Gatekeeper no confía. Un
  archivo descargado con un navegador queda en cuarentena: se descarga con `curl` o se quita la
  cuarentena con `xattr -d com.apple.quarantine <archivo>` antes de extraerlo
  ([macOS](CLI.es.md#macos-vista-previa)). No hace falta, ni conviene, desactivar Gatekeeper por
  completo con `spctl --master-disable`.
