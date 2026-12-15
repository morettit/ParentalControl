# Firma de código y SmartScreen

**Idiomas:** [English](CodeSigning.en.md) | Español | [Français](CodeSigning.fr.md) | [Italiano](CodeSigning.md)

## Índice

- [Por qué Windows muestra un aviso](#por-qué-windows-muestra-un-aviso)
- [Mientras los ejecutables no estén firmados](#mientras-los-ejecutables-no-estén-firmados)
- [Cómo obtener un certificado](#cómo-obtener-un-certificado)
- [Firmar en local](#firmar-en-local)
- [Firmar en el workflow de release](#firmar-en-el-workflow-de-release)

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

1. Comparar el hash del archivo descargado con su línea en `SHA256SUMS-<tag>.txt`:

   ```powershell
   Get-FileHash .\ParentalControl-Full-v2.0.0-win-x64.exe -Algorithm SHA256
   ```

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
gh release upload v2.1.0 (Get-ChildItem release\assets -File).FullName --clobber
```

El script firma la interfaz y la CLI antes de incluirlas en el zip y en el ejecutable Full, luego el
ejecutable Full, con SHA-256 y una marca de tiempo que mantiene válida la firma después de que
caduque el certificado (`-TimestampServer`, `http://timestamp.digicert.com` por defecto). Se detiene
si un archivo no queda firmado con ese certificado y calcula `SHA256SUMS` sobre los archivos
firmados. La subida con `--clobber` sustituye los archivos de la release que el workflow creó para
la etiqueta.

## Firmar en el workflow de release

El workflow `Release` genera los archivos en tres pasos, entre los cuales un servicio de firma puede
firmar los ejecutables:

| Después del paso | Archivos que firmar |
|---|---|
| `Build the interface and the CLI` (`-Step Binaries`) | `release/ui/ParentalControl.UI.WPF.exe` y `release/cli/ParentalControl.exe` |
| `Build the Full executable` (`-Step Package`) | `release/launcher/ParentalControl.Launcher.exe` |

El último paso, `Build release assets` (`-Step Assets`), crea los zip, copia los ejecutables y
calcula `SHA256SUMS`. Cada servicio ofrece una acción de GitHub que añadir después de los dos pasos:
`signpath/github-action-submit-signing-request`, que recibe los archivos subidos con
`actions/upload-artifact`, `SSLcom/esigner-codesign` o `Azure/artifact-signing-action`. Las
credenciales van en los secretos del repositorio, y los archivos firmados deben sustituir a los
originales en la misma ruta, también cuando la acción los escribe en otra carpeta.
