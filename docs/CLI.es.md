# CLI

**Idiomas:** [English](CLI.en.md) | Español | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Índice

- [Descripción general](#descripción-general)
- [Comandos](#comandos)
- [Protección](#protección)
- [Tarea y servicio](#tarea-y-servicio)
- [Base de datos](#base-de-datos)
- [Guardar la configuración](#guardar-la-configuración)
- [Linux](#linux)
- [macOS (vista previa)](#macos-vista-previa)
- [Salida y códigos](#salida-y-códigos)
- [Ejemplos](#ejemplos)

## Descripción general

La CLI usa el mismo núcleo que el paquete completo con UI WPF. También funciona en
[Linux](#linux) y, como vista previa, en [macOS](#macos-vista-previa).

## Comandos

| Comando | Descripción | Privilegio |
|---|---|---|
| `--help` | Muestra ayuda | Ninguno |
| `--status` | Muestra estado | Ninguno |
| `--block-now` | Aplica blocklists | Administrador |
| `--unblock-now` | Elimina bloqueos | Administrador |
| `--integrity-check` | Comprueba la integridad de la base | Ninguno |
| `--backup-db` | Crea una copia de seguridad de la base | Administrador |
| `--repair-db` | Repara la base o la restaura desde una copia | Administrador |
| `--reset-db --yes` | Vacía el historial recreando la base | Administrador |
| `--save-settings <file> --expected-sha256 <hash>` | Sustituye la configuración por un archivo verificado | Administrador |
| `--install-task` | Crea tarea de inicio | Administrador |
| `--uninstall-task` | Elimina tarea y deshace las directivas de los navegadores | Administrador |
| `--install-service` | Instala servicio | Administrador |
| `--uninstall-service` | Elimina servicio y deshace las directivas de los navegadores | Administrador |

## Protección

`--block-now` carga listas, actualiza hosts e imprime el número de dominios bloqueados. Una fuente
que no se puede descargar y no tiene copia en caché se omite, así que las demás categorías se
siguen aplicando. Con cuentas exentas del filtro, el archivo hosts solo recibe las categorías
bloqueadas para todos y, si no hay ninguna, se quitan las entradas gestionadas: el archivo hosts se
aplica a todas las cuentas, mientras que la protección instalada bloquea las demás categorías
([usuarios filtrados](../README.es.md#usuarios-filtrados)). Sin elevación termina con código `5`.
`--unblock-now` elimina solo entradas gestionadas.

La CLI lee `appsettings.json` junto al ejecutable; las claves ausentes conservan los valores
predeterminados incluidos en el ejecutable.

## Tarea y servicio

La tarea inicia como SYSTEM.
Los comandos de servicio instalan o eliminan el servicio Windows.
Ambos comandos de instalación copian primero la aplicación en `C:\Program Files\ParentalControl`.
Desde una compilación en varios archivos copian la carpeta del ejecutable, sin los archivos que la
protección escribe mientras se ejecuta. Desde los ejecutables de un solo archivo de una
[release](../README.es.md#descargas) copian solo el ejecutable, instalado como
`ParentalControl.exe`, y los archivos de la release que están a su lado: la interfaz, los textos
y un `appsettings.json` con la sección `ParentalControl`. Los demás archivos de la misma carpeta,
por ejemplo Descargas, se quedan donde están.
La UI activa la protección ejecutando `--install-task` y la desactiva con `--uninstall-service` si
está instalada como servicio o, si no, con `--uninstall-task`, siempre con la solicitud de
elevación UAC.

Los comandos de eliminación esperan a que la protección termine, restauran el DNS de los
adaptadores de red, quitan las reglas del firewall y deshacen las directivas de los navegadores
establecidas en las cuentas filtradas, restaurando los valores y permisos anteriores
([DNS cifrado y VPN](../README.es.md#dns-cifrado-y-vpn)): el perfil de una cuenta sin sesión
iniciada se carga durante la limpieza. Muestran el número de cuentas limpiadas y enumeran por SID
aquellas cuyo perfil no se pudo modificar: sus directivas quedan en
`HKEY_USERS\<SID>\Software\Policies` y en `browser-policies.json`, para que una eliminación
posterior pueda reintentarlo.

La tarea y el servicio vuelven a leer `C:\Program Files\ParentalControl\appsettings.json` pocos
segundos después de cada guardado: no hace falta reinstalarlos ni reiniciarlos, salvo para cambiar
`Tracking.DnsPort`. Reinstalar actualiza la aplicación pero conserva el archivo de configuración
existente: para pasar a una nueva versión se elimina la protección y se instala con el nuevo
ejecutable, o se desactiva y se vuelve a activar desde la nueva interfaz.

Junto al archivo de configuración, la tarea o el servicio escriben `status.json`: cuándo leyeron la
configuración, cuándo terminaron de aplicarla, cuándo actualizaron las listas, cuántos dominios
bloquean y en qué cuentas están en vigor las directivas de los navegadores. La UI lo usa para
confirmar que un guardado está en vigor. El archivo es solo informativo: un error de escritura no
detiene la protección y las reinstalaciones no lo copian. En la misma carpeta,
`browser-policies.json` anota lo que la protección cambió en los perfiles de las cuentas, para
poder deshacerlo; las reinstalaciones también conservan este archivo.

## Base de datos

Los comandos actúan sobre la base indicada por `Tracking.DatabasePath` en el `appsettings.json`
junto al ejecutable; su funcionamiento se describe en
[Database.es.md](Database.es.md#mantenimiento).

- `--integrity-check` ejecuta `PRAGMA integrity_check` en solo lectura e imprime
  `Database integrity: OK` (código `0`) o `Database integrity: INVALID` (código `1`). Si la base no
  existe, la crea vacía.
- `--backup-db` crea una copia coherente con `SqliteConnection.BackupDatabase` en
  `Tracking.BackupDirectory`, conserva las `Tracking.BackupCount` copias más recientes e imprime la
  ruta de la copia.
- `--repair-db` crea la base si falta; si está íntegra solo aplica las migraciones pendientes; si
  está dañada restaura la copia íntegra más reciente, probando las anteriores si hace falta, o si
  no la recrea vacía. Imprime qué recuperación se aplicó.
- `--reset-db --yes` crea una copia si la base está íntegra, después borra la base, `-wal` y
  `-shm` y la recrea vacía. Sin `--yes` termina con código `2` y no toca nada.

Con las rutas predeterminadas los archivos de la base pertenecen a la protección (SYSTEM): rotar
las copias, aplicar migraciones y restaurar, recrear o borrar la base requieren un terminal
elevado. La comprobación, la copia y la reparación de una base íntegra también funcionan con la
protección en marcha; la restauración y el borrado, en cambio, fallan mientras la protección
mantenga abierta la base. Ante un error (base en uso o permisos insuficientes) el comando escribe
el motivo en stderr, sugiere detener el servicio o la tarea y reintentar desde un terminal elevado,
y termina con código `1` sin interrumpirse por una excepción.

## Guardar la configuración

`--save-settings <file> --expected-sha256 <hash>` sustituye la configuración que lee la CLI por el
contenido de `<file>`. Sirve a las interfaces que no pueden escribir la configuración instalada: en
Linux y macOS pertenece a root, y la interfaz iniciará la CLI pidiendo la contraseña de un
administrador. Antes de escribir, el comando:

1. termina con código `5` sin privilegios de administrador (root en Linux y macOS);
2. rechaza un enlace simbólico y un archivo de más de 1 MiB;
3. comprueba que el archivo sea JSON válido, con el objeto `ParentalControl` y valores de los tipos
   esperados, como los lee la protección: si no, termina con código `2`;
4. compara el SHA-256 de la configuración actual con `<hash>`, vacío si el archivo no existe: si
   cambió después de que la interfaz la leyera, termina con código `3` y no escribe nada.

Después guarda como la interfaz: una copia de seguridad con fecha y hora (se conservan las diez más
recientes) y la sustitución atómica del archivo, legible por todos los usuarios (`0644`) en Linux y
macOS. Los mensajes nunca citan el contenido del archivo recibido. La protección en ejecución
aplica la nueva configuración en pocos segundos.

## Linux

Desde la versión 2.1.0 cada [release](../README.es.md#descargas) publica la CLI para Ubuntu 22.04
y posteriores, Debian 13 y Fedora 43 y posteriores, en x64 y arm64. Los archivos de la 2.1.0:

| Contenido | x64 | arm64 |
|---|---|---|
| Archivo comprimido con el ejecutable, la biblioteca SQLite, la configuración y la licencia | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz) | [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) |
| Paquete para Ubuntu y Debian | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb) | [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) |
| Paquete para Fedora | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm) | [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) |

El paquete instala el programa en `/opt/parentalcontrol`, el comando `parentalcontrol`, la unidad
de systemd y la configuración en `/etc/parentalcontrol/appsettings.json`, pero no activa la
protección: como en Windows, la activan los padres.

```bash
sudo apt install ./parentalcontrol-cli_2.1.0-1_amd64.deb    # Ubuntu y Debian
sudo dnf install ./parentalcontrol-cli-2.1.0-1.x86_64.rpm   # Fedora
sudo parentalcontrol --install-service
```

Los paquetes no están firmados: se verifican con
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt)
y con las atestaciones de la release
([Descargas](../README.es.md#descargas)). Fedora 45, que comprueba las firmas de los paquetes RPM,
los instala con `dnf` avisando de que ha omitido las comprobaciones OpenPGP, mientras que `rpm -i`
los rechaza.

Desde el archivo, extraído sin privilegios:

```bash
tar -xzf ParentalControl-CLI-v2.1.0-linux-x64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-linux-x64/ParentalControl --install-service
```

`--install-service`, como `--install-task`, que en Linux hace lo mismo:

1. copia el programa en `/opt/parentalcontrol`, donde solo root puede escribir, y la configuración
   en `/etc/parentalcontrol` si falta, legible por todos (`0644`); instalado desde el archivo,
   añade el comando `parentalcontrol` en `/usr/local/bin`;
2. registra e inicia la unidad `parentalcontrol.service`, que arranca con el equipo y se reinicia
   si se detiene;
3. carga la tabla `inet parentalcontrol` de nftables: las consultas DNS (puerto 53) de todas las
   cuentas salvo root van al filtro, que escucha en `127.0.0.1:5300` (`Tracking.DnsPort`), y el
   DNS sobre TLS (puerto 853) se rechaza; el servicio vuelve a cargar la tabla en cada inicio;
4. desactiva el DNS seguro de los navegadores con sus directivas del sistema: Chrome, Chromium,
   también como snap, Edge, Brave, Vivaldi y Firefox, también como Flatpak; Opera y los
   navegadores Chromium de Flatpak no tienen esas directivas, y `status.json` los enumera;
5. comprueba que el filtro responda en 30 segundos; si no, termina con código `1` e indica el
   registro que hay que consultar.

`--uninstall-service` (o `--uninstall-task`) detiene y desactiva la unidad y elimina la tabla de
nftables, las directivas de los navegadores y las líneas de `/etc/hosts`: el programa, el comando,
la configuración y el historial se quedan. Desinstalar el paquete ejecuta antes
`--uninstall-service`: `sudo apt remove parentalcontrol-cli` conserva la configuración y el
historial, `sudo apt purge parentalcontrol-cli` los elimina junto con las listas descargadas y
`sudo dnf remove parentalcontrol-cli` conserva el historial y aparta la configuración modificada
como `appsettings.json.rpmsave`. Una actualización del paquete conserva la configuración y
reinicia la protección activa con el nuevo programa.

| Qué | Dónde |
|---|---|
| Programa | `/opt/parentalcontrol/ParentalControl` |
| Configuración | `/etc/parentalcontrol/appsettings.json` |
| Estado, historial y copias de seguridad | `/var/lib/parentalcontrol` |
| Listas descargadas | `/var/cache/parentalcontrol/lists` |
| Registro | `journalctl -u parentalcontrol.service` |

Los demás comandos funcionan como en Windows, con `sudo` en lugar de un terminal de
administrador: el historial y la configuración pertenecen a root. `--repair-db` y `--reset-db`
detienen la protección durante la operación y después la vuelven a iniciar.

PowerShell 7 genera los mismos archivos en local: el script descarga nfpm, comprueba su SHA-256 y
los escribe en `release/linux-x64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime linux-x64   # o linux-arm64
```

## macOS (vista previa)

Desde la versión 2.1.0 cada [release](../README.es.md#descargas) publica una vista previa de la
CLI para macOS 15 y posteriores, en Mac con Apple silicon (arm64) e Intel (x64): el archivo
comprimido con el ejecutable, la biblioteca SQLite, la configuración y la licencia, para la 2.1.0
[`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz)
para los Mac con Apple silicon y
[`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz)
para los Intel. El programa y la biblioteca tienen una
firma ad hoc, sin certificado, como Apple silicon exige a todo programa, pero Apple no los ha
notarizado: un archivo descargado con un navegador queda en cuarentena y macOS puede bloquear el
programa que se extrae de él. Un archivo descargado con `curl` no queda en cuarentena:

```bash
curl -LO https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
tar -xzf ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-macos-arm64/ParentalControl --install-service
```

Descargado con un navegador, primero hay que sacar el archivo de la cuarentena:
`xattr -d com.apple.quarantine ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`. Es una vista
previa: las pruebas automáticas se ejecutan en los Mac virtuales de GitHub con macOS 15 y 26, en
los Intel con cada cambio y en los de Apple silicon cada noche y con cada release, todavía no en
un Mac real; quien la pruebe puede contar cómo le ha ido con
el formulario
[Prueba en macOS](https://github.com/morettit/ParentalControl/issues/new?template=macos.yml).

`--install-service`, como `--install-task`, que en macOS hace lo mismo:

1. copia el programa y la biblioteca SQLite en `/Library/Application Support/ParentalControl`,
   donde solo root puede escribir, y la configuración si falta, legible por todos (`0644`); añade
   el comando `parentalcontrol` en `/usr/local/bin`;
2. registra e inicia el daemon de launchd `io.github.morettit.parentalcontrol`, que arranca con el
   equipo y se reinicia si se detiene;
3. anota los servidores DNS de cada servicio de red, también de los desactivados, y los sustituye
   por `127.0.0.1`: el filtro escucha en el puerto 53 (`Tracking.DnsPort`), el único que macOS sabe
   usar; el daemon vuelve a comprobarlo cada minuto, para los servicios añadidos después, como un
   iPhone o un adaptador USB, y para los cambiados a mano. A diferencia de Linux, el DNS sobre TLS
   no se rechaza: la categoría `bypass` bloquea los nombres de los servicios conocidos;
4. desactiva el DNS seguro de Firefox con sus preferencias del sistema y prepara el perfil
   `ParentalControl-Browsers.mobileconfig`, que lo desactiva en Chrome, Edge, Chromium, Brave y
   Vivaldi. macOS no deja que un programa instale un perfil: uno de los padres lo abre con
   `open "/Library/Application Support/ParentalControl/ParentalControl-Browsers.mobileconfig"` y lo
   aprueba una vez en Ajustes del Sistema > General > Gestión de dispositivos; mientras falte,
   `status.json` incluye estos navegadores entre los no gestionados, con Opera;
5. comprueba que el filtro responda en 30 segundos; si no, termina con el código `1` e indica el
   registro que se debe consultar.

Solo se tiene en cuenta la cuenta que está frente a la pantalla: con el cambio rápido de usuario,
las demás cuentas siguen conectadas en segundo plano y no cuentan, así que `AnySession` funciona
como `ActiveSession`.

`--uninstall-service` (o `--uninstall-task`) detiene y elimina el daemon, devuelve a cada servicio
de red sus servidores DNS, o los del DHCP, restaura las preferencias de Firefox y quita el perfil
preparado y las líneas de `/etc/hosts`: el programa, el comando, la configuración y el historial
se conservan. Un perfil ya aprobado se mantiene hasta que uno de los padres lo elimine en Ajustes
del Sistema > General > Gestión de dispositivos, como recuerda el comando.

| Qué | Dónde |
|---|---|
| Programa, configuración y estado | `/Library/Application Support/ParentalControl` |
| Historial y copias de seguridad, reservados a root y al grupo admin | `data` y `backups` en la misma carpeta |
| Listas descargadas | `lists` en la misma carpeta |
| Daemon | `/Library/LaunchDaemons/io.github.morettit.parentalcontrol.plist` |
| Registro | `/Library/Logs/ParentalControl/service.log`, que el daemon rota por sí mismo (cinco archivos de 1 MB); `output.log` guarda los errores del arranque |

Los demás comandos funcionan como en Linux, con `sudo`. `--repair-db` y `--reset-db` detienen la
protección durante la operación y después la vuelven a iniciar.

PowerShell 7 genera el mismo archivo en local en un Mac, porque `codesign` firma el programa y la
biblioteca: el script lo escribe en `release/osx-arm64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime osx-arm64   # o osx-x64
```

## Salida y códigos

- `0` éxito;
- `1` operación fallida;
- `2` confirmación o entrada inválida;
- `3` configuración cambiada después de leerla (`--save-settings`);
- `5` privilegio administrador requerido.

## Ejemplos

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
