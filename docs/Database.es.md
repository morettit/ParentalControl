# Base de datos

**Idiomas:** [English](Database.en.md) | Español | [Français](Database.fr.md) | [Italiano](Database.md)

## Índice

- [Descripción general](#descripción-general)
- [Qué se registra](#qué-se-registra)
- [Configuración](#configuración)
- [Esquema](#esquema)
- [Escritura](#escritura)
- [Retención](#retención)
- [Apertura y recuperación](#apertura-y-recuperación)
- [Copias de seguridad](#copias-de-seguridad)
- [Lectura desde la interfaz](#lectura-desde-la-interfaz)
- [Mantenimiento](#mantenimiento)
- [Permisos](#permisos)
- [Migraciones SQL](#migraciones-sql)

## Descripción general

El historial de bloqueos es una base de datos SQLite local: no hace falta un servidor de base de
datos.

| Elemento | Ruta predeterminada |
|---|---|
| Base de datos | `C:\ProgramData\ParentalControl\data\tracking.db` |
| Archivos de trabajo de SQLite | `tracking.db-wal` y `tracking.db-shm`, junto a la base |
| Copias de seguridad | `C:\ProgramData\ParentalControl\backups\tracking-*.db` |

- La protección (tarea de inicio o servicio, ejecutada como SYSTEM) es la única que escribe
  eventos: abre la base al iniciarse y la mantiene abierta mientras se ejecuta.
- La interfaz lee el historial con conexiones de solo lectura.
- La comprobación, la copia, la reparación y el borrado se ejecutan desde la interfaz o la CLI.

La base usa el journal WAL con `synchronous=NORMAL`: una transacción confirmada sobrevive a un
cierre inesperado del programa, mientras que un corte de luz o un fallo del sistema operativo
pueden perder las últimas transacciones sin dañar la base.

## Qué se registra

Por cada solicitud DNS bloqueada por el filtro DNS local se guardan la fecha y hora UTC, el nombre
solicitado, la categoría y el usuario de Windows que usaba el equipo (SID y nombre de la cuenta).
Las solicitudes permitidas no se guardan y la base no contiene programa, direcciones IP ni
direcciones completas de páginas.

- Cada solicitud bloqueada es una fila: abrir un sitio puede producir varias (por ejemplo
  solicitudes `A`, `AAAA` y `HTTPS`, o reintentos). Los recuentos son solicitudes DNS, no visitas.
- Windows conserva durante poco tiempo las respuestas de bloqueo en su caché: las solicitudes
  repetidas en ese tiempo no llegan al filtro y no se registran.
- Con `UpdateHostsFile` activado (valor predeterminado) los dominios bloqueados también se escriben
  en el archivo `hosts` y Windows los resuelve desde allí sin consultar el servidor DNS
  ([cliente DNS de Windows](https://learn.microsoft.com/troubleshoot/windows-client/networking/troubleshoot-dns-client-resolution-issues)):
  esos bloqueos ocurren, pero no se registran. El filtro registra las solicitudes que le llegan,
  por ejemplo los subdominios que no figuran en el archivo `hosts`. Con cuentas exentas el archivo
  `hosts` solo contiene las categorías bloqueadas para todos
  ([usuarios filtrados](../README.es.md#usuarios-filtrados)), así que los bloqueos de las demás
  categorías pasan todos por el filtro y se registran.
- Windows no indica al filtro DNS qué cuenta envió la solicitud: se registra el usuario de la sesión
  activa en el momento del bloqueo, con preferencia por la consola. Con el cambio rápido de usuario,
  una solicitud de un programa que sigue abierto en la sesión en segundo plano de otra cuenta se
  atribuye a quien usa el equipo. Sin nadie conectado el usuario queda vacío, como en los bloqueos
  registrados antes de la migración `003`.
- Con `Tracking.Enabled = false` el filtro sigue bloqueando, pero no registra nada.
- La respuesta `NXDOMAIN` al nombre `use-application-dns.net`, con la que la protección impide que
  Firefox active por sí solo el DNS cifrado, no es un bloqueo y no se registra.
- Si la base no se puede abrir, la protección sigue bloqueando sin registrar, escribe el error en
  el log y lo vuelve a intentar a los 15 minutos, o en seguida si cambia la ruta.

## Configuración

Las claves están en `ParentalControl` > `Tracking` de `appsettings.json`, que tras la instalación es
`C:\Program Files\ParentalControl\appsettings.json`.

| Clave | Predeterminado | Efecto |
|---|---|---|
| `Enabled` | `true` | Registra los bloqueos; con `false` la base se cierra |
| `DatabasePath` | `C:\ProgramData\ParentalControl\data\tracking.db` | Archivo de la base |
| `BackupDirectory` | `C:\ProgramData\ParentalControl\backups` | Carpeta de las copias |
| `BackupCount` | `7` | Copias que se conservan (al menos 1; de 1 a 365 en la interfaz) |
| `FlushIntervalSeconds` | `30` | Intervalo de escritura, limitado entre 5 y 3600 segundos |
| `RetentionMaintenanceIntervalHours` | `24` | Intervalo de la retención, al menos 1 hora |

Las rutas predeterminadas están incorporadas en el ejecutable y no aparecen en
`appsettings.json` hasta que se cambian.

La ruta de la base y la carpeta y el número de copias también se cambian en **Configuración >
Avanzado** de la interfaz, que solo acepta rutas absolutas; los intervalos, solo en el archivo.
Los cambios se aplican sin reiniciar la protección. Si cambian la ruta, la carpeta o el número de
copias, la protección escribe los eventos pendientes, cierra la base y abre la indicada como al
iniciarse (véase [Apertura y recuperación](#apertura-y-recuperación)). Los datos no se mueven: la
base anterior se queda donde estaba.

## Esquema

### `blocked_attempts`

Las solicitudes bloqueadas de los últimos 30 días.

| Columna | Tipo | Restricciones | Contenido |
|---|---|---|---|
| `id` | INTEGER | PRIMARY KEY AUTOINCREMENT | Identificador interno |
| `timestamp_utc` | TEXT | NOT NULL | Momento del bloqueo en UTC, ISO 8601 (`2026-12-10T19:37:09.9097140Z`) |
| `domain` | TEXT | NOT NULL | Nombre solicitado, en minúsculas, sin punto final ni prefijo `*.` |
| `category` | TEXT | NOT NULL | Clave de la categoría que bloquea el dominio |
| `source` | TEXT | NOT NULL | Siempre `hosts-blocklist` |
| `blocked` | INTEGER | NOT NULL, `CHECK (blocked IN (0,1))` | Siempre `1` |
| `user_sid` | TEXT | NOT NULL, predeterminado `''` | SID del usuario que usaba el equipo, vacío si no había nadie conectado |
| `user_name` | TEXT | NOT NULL, predeterminado `''` | Nombre de la cuenta en el momento del bloqueo |

Índices: `ix_blocked_attempts_timestamp(timestamp_utc)`, `ix_blocked_attempts_domain(domain)` e
`ix_blocked_attempts_user(user_sid, timestamp_utc)`.

`category` contiene la clave fija de una categoría predefinida (`adult`, `gambling`, `malware`,
`fakenews`, `bypass`, `social`, `tracking`), `configured` para los sitios añadidos a mano o el nombre de una
categoría personalizada; la interfaz muestra el nombre traducido. `source` y `blocked` forman parte
del esquema original: la protección siempre escribe `hosts-blocklist` y `1`, y la interfaz solo lee
las filas con `blocked = 1`. La interfaz filtra los usuarios por `user_sid` y muestra el `user_name`
más reciente de cada SID, de modo que una cuenta renombrada aparece con su nombre actual.

### `domain_daily_aggregates`

Recuentos diarios por dominio de las solicitudes con más de 30 días, conservados hasta que el día
supera los 90 días.

| Columna | Tipo | Restricciones | Contenido |
|---|---|---|---|
| `day_utc` | TEXT | NOT NULL | Día UTC, `YYYY-MM-DD` |
| `domain` | TEXT | NOT NULL | Nombre solicitado |
| `category` | TEXT | NOT NULL | Clave de la categoría |
| `access_count` | INTEGER | NOT NULL | Solicitudes bloqueadas en el día |

Clave primaria `(day_utc, domain, category)`; índice `ix_domain_daily_aggregates_day(day_utc)`.

### `category_monthly_aggregates`

Recuentos mensuales por categoría de las solicitudes con más de 30 días, conservados durante
aproximadamente un año.

| Columna | Tipo | Restricciones | Contenido |
|---|---|---|---|
| `month_utc` | TEXT | NOT NULL | Mes UTC, `YYYY-MM` |
| `category` | TEXT | NOT NULL | Clave de la categoría |
| `access_count` | INTEGER | NOT NULL | Solicitudes bloqueadas en el mes |

Clave primaria `(month_utc, category)`; índice `ix_category_monthly_aggregates_month(month_utc)`.

### `schema_migrations`

Las migraciones aplicadas (véase [Migraciones SQL](#migraciones-sql)).

| Columna | Tipo | Restricciones | Contenido |
|---|---|---|---|
| `version` | INTEGER | PRIMARY KEY | Número de la migración |
| `name` | TEXT | NOT NULL | Nombre del archivo, por ejemplo `002_indexes.sql` |
| `applied_utc` | TEXT | NOT NULL | Fecha de aplicación en UTC, ISO 8601 |

Ni la interfaz ni la CLI muestran los agregados: conservan las estadísticas después de borrar las
solicitudes, sin distinguir usuarios, y se pueden consultar con cualquier cliente SQLite, abriendo
la base en solo lectura:

```powershell
sqlite3 -readonly "C:\ProgramData\ParentalControl\data\tracking.db" `
  "SELECT month_utc, category, access_count FROM category_monthly_aggregates ORDER BY month_utc;"
```

## Escritura

1. El filtro DNS responde en seguida a la solicitud bloqueada y pone el evento en una cola en
   memoria (hasta 100.000 eventos; si está llena se descartan los más antiguos).
2. Cada `FlushIntervalSeconds` (30 segundos por defecto), en cada guardado de la configuración y al
   detenerse la protección, la cola se escribe en la base en transacciones de 1.000 filas como
   máximo.
3. Si una escritura falla, el lote se queda en la cola y se reintenta en el ciclo siguiente.

Si el proceso se termina de forma brusca, se pierden los eventos aún no escritos: como mucho los
del último intervalo.

## Retención

La retención se ejecuta en cuanto la protección abre la base y después cada
`RetentionMaintenanceIntervalHours` (24 horas por defecto). En una única transacción:

1. las solicitudes con más de 30 días se suman por día UTC, dominio y categoría en
   `domain_daily_aggregates` y por mes UTC y categoría en `category_monthly_aggregates`;
2. esas mismas solicitudes se borran de `blocked_attempts`;
3. se borran los agregados diarios de días con más de 90 días y los agregados mensuales de los
   meses anteriores al de hace 365 días.

El historial de la interfaz solo lee `blocked_attempts`, así que cubre aproximadamente los últimos
30 días, aunque se elija un periodo personalizado más amplio.

## Apertura y recuperación

Cuando la protección abre la base, al iniciarse o tras un cambio de ruta:

```mermaid
flowchart TD
    Open(["Apertura de la base"])
    Exists{"¿Existe el archivo?"}
    Check{"¿PRAGMA integrity_check\ndevuelve ok?"}
    Create["Crea la base\ncon las migraciones"]
    Migrate["Aplica las migraciones\npendientes"]
    Backup["Crea una copia\ny aplica la rotación"]
    HasBackup{"¿Hay una copia\níntegra?"}
    Restore["Borra la base, -wal y -shm\ncopia la copia íntegra más reciente\naplica las migraciones"]
    Recreate["Borra la base, -wal y -shm\nrecrea la base vacía"]
    Ready(["Base lista"])

    Open --> Exists
    Exists -->|No| Create --> Backup
    Exists -->|Sí| Check
    Check -->|Sí| Migrate --> Backup --> Ready
    Check -->|No| HasBackup
    HasBackup -->|Sí| Restore --> Ready
    HasBackup -->|No| Recreate --> Ready
```

- Cada copia se comprueba antes de tocar la base dañada: se empieza por la más reciente y, si está
  dañada o no se puede copiar, se prueba la anterior. Después de copiarla, la base se vuelve a
  comprobar.
- La base dañada se borra, no se conserva: para analizarla hay que copiarla a otro sitio antes de
  iniciar la protección o de ejecutar una reparación.
- Después de una restauración o una recreación no se crea una copia nueva.

## Copias de seguridad

Las copias son completas, se crean con la API de copia de SQLite y son coherentes aunque la
protección esté escribiendo. El nombre es `tracking-<AAAAMMDD-hhmmss en UTC>-<identificador>.db`.

Se crea una copia:

- cada vez que la protección abre la base, si la base es nueva o está íntegra;
- con **Crear copia de seguridad** en la interfaz o `--backup-db` desde la CLI;
- antes de **Borrar historial** o `--reset-db --yes`, si la base está íntegra.

Después de cada copia se conservan los `BackupCount` archivos `tracking-*.db` más recientes, por
fecha de modificación; los demás archivos de la carpeta no se tocan. Con 7 copias y un inicio al
día quedan unos 7 días de copias, pero cada reinicio de la protección o cambio de ruta crea una
nueva.

La restauración automática solo se produce si la base está dañada. Para volver a una copia a
propósito, desde un terminal de administrador:

1. detener la protección: `sc.exe stop ParentalControl` para el servicio o
   `schtasks.exe /End /TN "ParentalControl Startup"` para la tarea;
2. sustituir `tracking.db` por el archivo de la copia de seguridad y borrar `tracking.db-wal` y
   `tracking.db-shm`, que pertenecen a la base sustituida;
3. volver a iniciar la protección: `sc.exe start ParentalControl` o
   `schtasks.exe /Run /TN "ParentalControl Startup"`.

Mientras la protección está detenida los sitios no se resuelven, porque las tarjetas de red usan el
filtro local como DNS.

## Lectura desde la interfaz

El resumen y el historial abren una conexión de solo lectura para cada solicitud, incluso mientras
la protección escribe. No crean la base si falta (el historial aparece vacío), no aplican
migraciones y no crean copias. Las páginas del historial tienen 25 filas; la exportación CSV
contiene todas las filas que cumplen los filtros, con la hora UTC en formato ISO 8601 y el nombre
del usuario. Una base que la protección todavía no ha actualizado a la migración `003`, por ejemplo
con `Tracking.Enabled = false`, se puede leer igualmente: sus bloqueos aparecen sin usuario.

## Mantenimiento

| Interfaz | CLI | Efecto |
|---|---|---|
| **Comprobar integridad** | `--integrity-check` | Ejecuta `PRAGMA integrity_check` en solo lectura; si la base no existe, la crea vacía |
| **Crear copia de seguridad** | `--backup-db` | Crea una copia y aplica la rotación |
| **Reparar** | `--repair-db` | Base inexistente: la crea. Íntegra: solo aplica las migraciones pendientes. Dañada: restaura la copia íntegra más reciente o, si no hay, la recrea vacía |
| **Borrar historial** | `--reset-db --yes` | Crea una copia si la base está íntegra, borra la base, `-wal` y `-shm` y la recrea vacía |

Las operaciones se ejecutan en el proceso que las inicia (interfaz o CLI), con los permisos de
quien las inicia. La comprobación, la copia y la reparación de una base íntegra también funcionan
con la protección en marcha. La restauración y el borrado, en cambio, deben sustituir archivos que
la protección mantiene abiertos: con la protección en marcha fallan con un error de archivo en uso
y la base no cambia (la copia hecha antes del borrado se conserva). Hay que ejecutarlos con la
protección detenida, como en la restauración manual descrita en
[Copias de seguridad](#copias-de-seguridad). Los mensajes y códigos de salida de la CLI están en
[CLI.es.md](CLI.es.md#base-de-datos).

## Permisos

La protección se ejecuta como SYSTEM y crea carpetas y archivos en
`C:\ProgramData\ParentalControl`, que heredan los permisos predeterminados de `C:\ProgramData`:
los usuarios estándar pueden leer los archivos y crear otros nuevos en las carpetas, pero no
modificar ni borrar los creados por la protección. Por lo tanto:

- todos los usuarios del equipo pueden leer el historial, incluido el usuario de cada bloqueo;
- leer el historial y comprobar su integridad no requiere elevación;
- hace falta un administrador (la interfaz reiniciada como administrador o un terminal elevado)
  para todo lo que modifica o borra archivos de la protección: la rotación de las copias (sin
  elevación **Crear copia de seguridad** crea la copia pero termina con un error), las
  migraciones, la restauración y la recreación que ejecuta **Reparar**, y **Borrar historial**.

### Linux y macOS

| Elemento | Linux | macOS |
|---|---|---|
| Base de datos | `/var/lib/parentalcontrol/data/tracking.db` | `/Library/Application Support/ParentalControl/data/tracking.db` |
| Copias de seguridad | `/var/lib/parentalcontrol/backups` | `/Library/Application Support/ParentalControl/backups` |

La protección se ejecuta como root y solo root y el grupo de los administradores pueden leer el
historial, más reservado que en Windows:

- en Linux la instalación (`--install-service`) da las carpetas `data` y `backups` al grupo
  `sudo` (Debian, Ubuntu) o `wheel` (Fedora), con permisos `2750`: los archivos que la protección
  crea en ellas, con permisos `0640`, toman el mismo grupo. Un historial movido a otro lugar
  conserva los permisos de su carpeta;
- en macOS las carpetas heredan el grupo `admin` y la protección crea los archivos con `Umask` 027;
- las demás cuentas, como las de los hijos, no pueden abrir el historial.

La interfaz lee el historial sin pasar a ser root. Con la protección detenida SQLite borra
`tracking.db-wal` y `tracking.db-shm`, que un administrador no puede volver a crear en la carpeta:
la interfaz abre entonces la base de datos como inmutable, lo que es seguro porque nadie la
escribe. En cambio, comprobar, copiar, reparar y borrar desde la interfaz inician la CLI como
administrador, tras la autenticación ([interfaz de Linux y macOS](UI.es.md#linux-y-macos));
reparar y borrar detienen la protección y la vuelven a iniciar.

## Migraciones SQL

El esquema lo definen scripts SQL versionados, no el código C#:

```text
database/migrations/
  001_initial_schema.sql          tablas
  002_indexes.sql                 índices
  003_blocked_attempts_user.sql   usuario de las solicitudes bloqueadas
```

- Los scripts están incrustados como recursos en `ParentalControl.Tracking`, y por tanto en el
  ejecutable publicado: el proyecto incluye automáticamente cada `database/migrations/*.sql`.
- Al abrir la base se aplican, por orden de versión, los scripts cuyo número aún no está
  registrado en `schema_migrations`. Cada script se ejecuta en una transacción junto con su fila de
  registro, así que se aplica entero o no se aplica.
- Una migración nueva es un archivo nuevo `NNN_descripcion.sql` con el número siguiente. Un script
  ya distribuido no se debe modificar: las bases que lo aplicaron no lo vuelven a ejecutar.
- Los scripts se dividen en instrucciones por el carácter `;`, que por eso solo puede aparecer como
  terminador: nada de triggers con `BEGIN ... END;` ni `;` dentro de cadenas.
- Los scripts están fuera de `src/`, como comprueba una prueba SAST: no entran en la cobertura ni
  en los controles SAST del código C#.
