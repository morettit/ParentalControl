# CLI

**Idiomas:** [English](CLI.en.md) | Español | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Índice

- [Descripción general](#descripción-general)
- [Comandos](#comandos)
- [Protección](#protección)
- [Tarea y servicio](#tarea-y-servicio)
- [Base de datos](#base-de-datos)
- [Guardar la configuración](#guardar-la-configuración)
- [Salida y códigos](#salida-y-códigos)
- [Ejemplos](#ejemplos)

## Descripción general

La CLI usa el mismo núcleo que el paquete completo con UI WPF.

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
