# CLI

**Idiomas:** [English](CLI.en.md) | Español | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Índice

- [Descripción general](#descripción-general)
- [Comandos](#comandos)
- [Protección](#protección)
- [Tarea y servicio](#tarea-y-servicio)
- [Base de datos](#base-de-datos)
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
| `--integrity-check` | Verifica SQLite | Ninguno |
| `--backup-db` | Crea backup SQLite | Ninguno |
| `--repair-db` | Repara o restaura SQLite | Ninguno |
| `--reset-db --yes` | Recrea SQLite | Ninguno |
| `--install-task` | Crea tarea de inicio | Administrador |
| `--uninstall-task` | Elimina tarea | Administrador |
| `--install-service` | Instala servicio | Administrador |
| `--uninstall-service` | Elimina servicio | Administrador |

## Protección

`--block-now` carga listas, actualiza hosts e imprime el número de dominios bloqueados. Una fuente
que no se puede descargar y no tiene copia en caché se omite, así que las demás categorías se
siguen aplicando. Sin elevación termina con código `5`.
`--unblock-now` elimina solo entradas gestionadas.

La CLI lee `appsettings.json` junto al ejecutable; las claves ausentes conservan los valores
predeterminados incluidos en el ejecutable.

## Tarea y servicio

La tarea inicia como SYSTEM.
Los comandos de servicio instalan o eliminan el servicio Windows.
Ambos comandos de instalación copian primero la aplicación en `C:\Program Files\ParentalControl`.
La UI activa la protección ejecutando `--install-task` y la desactiva con `--uninstall-service` si
está instalada como servicio o, si no, con `--uninstall-task`, siempre con la solicitud de
elevación UAC.

La tarea y el servicio vuelven a leer `C:\Program Files\ParentalControl\appsettings.json` pocos
segundos después de cada guardado: no hace falta reinstalarlos ni reiniciarlos, salvo para cambiar
`Tracking.DnsPort`. Reinstalar actualiza la aplicación pero conserva el archivo de configuración
existente.

Junto al archivo de configuración, la tarea o el servicio escriben `status.json`: cuándo leyeron la
configuración, cuándo terminaron de aplicarla, cuándo actualizaron las listas y cuántos dominios
bloquean. La UI lo usa para confirmar que un guardado está en vigor. El archivo es solo
informativo: un error de escritura no detiene la protección y las reinstalaciones no lo copian.

## Base de datos

`--integrity-check`, `--backup-db`, `--repair-db` y `--reset-db --yes` usan el servicio
SQLite compartido con la UI. `--repair-db` prueba la copia más reciente que supera la
comprobación de integridad (y las anteriores si está dañada), recrea la base vacía si ninguna es
válida e imprime qué recuperación se aplicó.

Si la base está en uso o no es accesible (por ejemplo con el servicio en ejecución), el comando
escribe el motivo en stderr y termina con código `1` sin interrumpirse por una excepción.

## Salida y códigos

- `0` éxito;
- `1` operación fallida;
- `2` confirmación o entrada inválida;
- `5` privilegio administrador requerido.

## Ejemplos

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
