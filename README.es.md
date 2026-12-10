# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logotipo de ParentalControl" width="96" align="left" hspace="16"/></p>

**Idiomas:** [English](README.en.md) | Español | [Français](README.fr.md) | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Platform](https://img.shields.io/badge/platform-Windows-0078D4)](https://www.microsoft.com/windows)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Errores](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilidades](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

## Índice

- [Descripción general](#descripción-general)
- [Configuración](#configuración)
- [CLI](#cli)
- [Interfaz WPF](#interfaz-wpf)
- [Fuentes adicionales](#fuentes-adicionales)
- [Esquema SQLite del seguimiento](#esquema-sqlite-del-seguimiento)
- [Despliegue del proxy DNS local](#despliegue-del-proxy-dns-local)
- [Diagramas UML](#diagramas-uml)
- [Flujo BPMN](#flujo-bpmn)
- [Compilación](#compilación)
- [Instalación](#instalación)
- [Visual Studio y pruebas unitarias](#visual-studio-y-pruebas-unitarias)

## Descripción general

ParentalControl es una aplicación Windows C#/.NET 10 que:

- descarga y combina blocklists por categoría;
- bloquea dominios mediante el archivo Windows `hosts`;
- filtra según el usuario de Windows: las cuentas exentas, como las de los padres, no se filtran,
  salvo en las categorías bloqueadas para todos;
- se ejecuta como servicio Windows o tarea programada al inicio;
- ofrece un proxy DNS TCP/UDP local para registrar dominios bloqueados;
- almacena eventos recientes y contadores agregados en SQLite integrado.

El bloqueo mediante `hosts` no bloquea direcciones IP compartidas y no constituye un filtro
profesional completo. Las VPN y los DNS cifrados pueden eludir las protecciones.

## Configuración

Modificar `appsettings.json`:

```json
{
  "ParentalControl": {
    "BlockedDomains": [],
    "CategoryLists": {
      "adult": {
        "Enabled": false,
        "Urls": [
          "https://raw.githubusercontent.com/StevenBlack/hosts/master/alternates/porn/hosts"
        ]
      }
    },
    "RefreshIntervalMinutes": 60,
    "UpdateHostsFile": true,
    "Users": {
      "Mode": "ActiveSession",
      "Exempt": [],
      "Everyone": []
    },
    "Tracking": {
      "Enabled": true,
      "DatabasePath": "C:\\ProgramData\\ParentalControl\\data\\tracking.db",
      "FlushIntervalSeconds": 30,
      "RetentionMaintenanceIntervalHours": 24,
      "UpstreamDns": "1.1.1.1"
    }
  }
}
```

El archivo `appsettings.json` junto al ejecutable siempre prevalece sobre los valores
predeterminados incluidos en el ejecutable: las claves ausentes conservan su valor predeterminado.

Una vez instalada la protección, el servicio lee la copia protegida
`C:\Program Files\ParentalControl\appsettings.json`, que solo los administradores pueden
modificar; la interfaz WPF edita ese archivo automáticamente y las reinstalaciones y
actualizaciones lo conservan: el archivo junto al ejecutable solo sirve como configuración
inicial. Los cambios guardados se aplican en
pocos segundos sin reiniciar el servicio ni la tarea: dominios y categorías se aplican de nuevo
al momento, mientras que el DNS upstream y el seguimiento se aplican a las consultas siguientes.
Un archivo no válido o ausente se ignora y la última configuración válida sigue activa. Solo
`Tracking.DnsPort` (por defecto `53`, no visible en la interfaz porque Windows consulta los
servidores DNS de los adaptadores solo en el puerto 53) requiere un reinicio.

Cada categoría contiene únicamente:

- `Enabled`: habilita o deshabilita la categoría;
- `Urls`: lista de fuentes que contienen los dominios.

Las listas descargadas se almacenan en caché en:

```text
C:\ProgramData\ParentalControl\lists
```

Al iniciarse, la protección bloquea en seguida con estas copias, hasta que terminan las nuevas
descargas, y las usa cuando la red no está disponible.

### Usuarios filtrados

De forma predeterminada el filtro se aplica a todas las cuentas del equipo. La sección `Users`
indica quién está exento, como **Configuración > Usuarios del equipo** en la interfaz:

```json
"Users": {
  "Mode": "ActiveSession",
  "Exempt": [
    { "Sid": "S-1-5-21-1111111111-2222222222-3333333333-1001", "Name": "Mamá" }
  ],
  "Everyone": [ "malware", "configured" ]
}
```

- `Exempt`: las cuentas exentas, identificadas por su SID; el nombre solo sirve para reconocerlas.
  Una cuenta nueva se filtra hasta que se declara exenta.
- `Everyone`: las categorías bloqueadas también para las cuentas exentas, siempre que estén
  activas; `configured` representa los sitios añadidos a mano.
- `Mode`: con `ActiveSession` (predeterminado) solo cuenta quien usa el equipo, es decir el usuario
  de la sesión activa; con `AnySession` los bloqueos se mantienen mientras una cuenta filtrada siga
  conectada, también en una sesión en segundo plano.

La protección comprueba cada 2 segundos los usuarios conectados. Cuando los usuarios que considera
el modo son todos exentos, el filtro DNS bloquea solo las categorías de `Everyone`; en cualquier
otro caso, también sin nadie conectado o con una cuenta que no se puede identificar, lo bloquea
todo. Cuando cambian las reglas o los sitios bloqueados se vacía la caché DNS de Windows. El
archivo `hosts` se aplica a todas las cuentas: con al menos una cuenta exenta solo contiene las
categorías de `Everyone`, y las demás las bloquea el filtro DNS. Sin cuentas exentas nada cambia.
Sin entradas en el archivo `hosts`, esas otras categorías dependen solo del filtro DNS: un
navegador en el que el usuario activa el DNS cifrado (DNS over HTTPS) no lo consulta y las elude,
así que conviene desactivarlo con las directivas del navegador.

Windows no indica al filtro DNS qué cuenta envió una solicitud: con el cambio rápido de usuario y
`ActiveSession`, los programas que siguen abiertos en la sesión en segundo plano de una cuenta
filtrada siguen las reglas de quien usa el equipo. `AnySession` evita este caso, pero también
filtra las cuentas exentas hasta que esa sesión se cierra.

## Fuentes adicionales

- **StevenBlack/hosts**: colección consolidada utilizada para las categorías adult, gambling,
  social y fakenews.
- **OISD NSFW**: lista NSFW pública con soporte de comodines.
- **ShadowWhisperer BlockLists**: lista temática para juego de apuestas.
- **HaGeZi DNS Blocklists**: listas mantenidas para amenazas, gambling, redes sociales,
  fraudes y tracking de Microsoft.
- **hMirror/URLhaus**: espejo público de datos de URLhaus.

Todas las fuentes están deshabilitadas mientras sus categorías tengan `Enabled: false`.

## Esquema SQLite del seguimiento

El historial de bloqueos se guarda en `C:\ProgramData\ParentalControl\data\tracking.db`, una base
SQLite en modo WAL que solo escribe la protección y que la interfaz lee con conexiones de solo
lectura. Tiene cuatro tablas:

- `blocked_attempts`: las solicitudes DNS bloqueadas de los últimos 30 días (fecha y hora UTC,
  dominio, categoría y usuario de Windows);
- `domain_daily_aggregates`: recuentos diarios por dominio, conservados hasta 90 días;
- `category_monthly_aggregates`: recuentos mensuales por categoría, conservados durante
  aproximadamente un año;
- `schema_migrations`: las migraciones SQL aplicadas.

Solo se registran las solicitudes que llegan al filtro DNS local: los dominios que Windows resuelve
mediante el archivo `hosts` no aparecen en el historial. Columnas, escritura, retención, copias de
seguridad, recuperación, permisos y migraciones se describen en
[docs/Database.es.md](docs/Database.es.md).

## Despliegue del proxy DNS local

Durante la instalación del servicio o de la tarea:

- se permiten puertos DNS UDP/TCP `Tracking.DnsPort` en `127.0.0.1` y el tráfico hacia
  `Tracking.UpstreamDns`;
- las tarjetas físicas activas usan `127.0.0.1` como DNS;
- se inicia el proxy UDP/TCP incluido en el ejecutable;
- se verifica la presencia de ambos listeners en `127.0.0.1:53`;
- se configura inicio automático retrasado y reinicio del servicio;
- la desinstalación restaura el DNS de las tarjetas a DHCP.

Los dominios permitidos se reenvían a `Tracking.UpstreamDns`, que solo acepta una dirección IP
con puerto opcional (`1.1.1.1` o `1.1.1.1:53`). Cada consulta se gestiona de forma independiente:
si el upstream no responde en 5 segundos, el cliente recibe `SERVFAIL` sin retrasar las demás
resoluciones. Las consultas bloqueadas reciben `0.0.0.0` (`A`), `::` (`AAAA`) o una respuesta
vacía para los demás tipos. Mientras en el equipo solo hay cuentas exentas, el proxy bloquea solo
las categorías bloqueadas para todos (ver [Usuarios filtrados](#usuarios-filtrados)) y, cuando las
reglas cambian, vacía la caché DNS de Windows con `ipconfig /flushdns`.

El proxy sigue activo con `Tracking.Enabled = false`, porque Windows resuelve todos los nombres
a través de `127.0.0.1`; en ese caso los intentos bloqueados no se registran. Una fuente de
categoría inaccesible y sin copia en caché se omite y se registra en el log: las demás categorías
y los dominios configurados se siguen aplicando.

## Diagramas UML

```mermaid
flowchart LR
    subgraph Solution["ParentalControl.slnx"]
        App["ParentalControl\nHost Windows"]
        Config["ParentalControl.Configuration\nOpciones tipadas"]
        Tracking["ParentalControl.Tracking\nProxy DNS / SQLite"]
        Tests["ParentalControl.Tests\nxUnit"]
    end

    OS["Windows / hosts / firewall"]
    Sources["Blocklists"]
    DB[("tracking.db\nSQLite WAL")]

    App --> Config
    App --> Tracking
    App --> Sources
    App --> OS
    Tracking --> DB
    Tracking --> OS
    Tests --> App
    Tests --> Tracking
```

```mermaid
classDiagram
    class ProtectionSettingsMonitor {
        +CurrentValue
        +OnChange()
        +Reload()
    }
    class ProtectionWorker {
        +ExecuteAsync()
        -ApplyAsync()
    }
    class TrackingWorker {
        +UpdateBlockedDomains()
        +SetScope()
        +TryEnqueue()
        +ExecuteAsync()
    }
    class UserFilterMonitor {
        +ExecuteAsync()
        +RefreshAsync()
    }
    class UserFilterPolicy {
        +Decide()
    }
    class WindowsUserSessions {
        +GetSessions()
    }
    class SQLiteTrackingStore {
        +InitializeAsync()
        +OpenReadOnlyAsync()
        +WriteAsync()
        +ApplyRetentionAsync()
        +QueryAttemptsAsync()
        +ExportAttemptsAsync()
    }
    class SQLiteRecoveryService {
        +InitializeAsync()
        +IntegrityCheckAsync()
        +BackupAsync()
        +RepairAsync()
        +ResetAsync()
    }
    class WindowsRegistration {
        +InstallServiceAsync()
        +UninstallServiceAsync()
        +InstallTaskAsync()
    }

    ProtectionSettingsMonitor <-- ProtectionWorker
    ProtectionSettingsMonitor <-- TrackingWorker
    ProtectionSettingsMonitor <-- UserFilterMonitor
    ProtectionWorker --> HostsBlocker
    ProtectionWorker --> BlocklistComposer
    BlocklistComposer --> CategoryListDownloader
    ProtectionWorker --> TrackingWorker
    UserFilterMonitor --> WindowsUserSessions
    UserFilterMonitor --> UserFilterPolicy
    UserFilterMonitor --> TrackingWorker
    TrackingWorker --> SQLiteTrackingStore
    SQLiteTrackingStore --> SQLiteRecoveryService
```

## Flujo BPMN

```mermaid
flowchart TD
    Start(["Inicio de Windows"])
    Saved(["appsettings.json guardado"])
    Config["Carga appsettings.json"]
    Cached["Bloquea en seguida con las listas en caché\n(filtro DNS)"]
    Sources["Descarga blocklists"]
    Parse["Normaliza y elimina duplicados"]
    Hosts["Actualiza hosts\n(con usuarios exentos: solo categorías para todos)"]
    Mapping["Crea dominio/categoría"]
    DNS["Escucha DNS UDP/TCP"]
    Users["Cada 2 segundos: usuarios conectados\n-> categorías en vigor"]
    Decision{"¿Dominio bloqueado\npara quien usa el equipo?"}
    Block["Responde 0.0.0.0 o ::\nPone el evento en cola con el usuario"]
    Forward["Reenvía al DNS upstream"]
    Open["Abre tracking.db\n(recuperación y copia)"]
    Write["Escribe la cola en SQLite\n(transacciones de 1.000 filas)"]
    RetentionDue{"¿Toca la retención?\n(al abrir y cada 24 horas)"}
    Retention["Agrega a 30 días\nAplica 90/365 días"]
    Wait["Espera FlushIntervalSeconds\no un guardado"]

    Start --> Cached --> Config --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    Start --> Users
    Users -.->|categorías en vigor| Decision
    DNS --> Decision
    Decision -->|Sí| Block --> DNS
    Decision -->|No| Forward --> DNS
    Start --> Open --> Write
    Block -.->|cola en memoria| Write
    Write --> RetentionDue
    RetentionDue -->|Sí| Retention --> Wait
    RetentionDue -->|No| Wait
    Wait --> Write
```

## Estructura de carpetas

```text
src/
  Application/
  Blocklists/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.WPF/
src/Tests/
src/Tests.SAST/
```

- `Application`: entrada, configuración, comandos CLI, orquestación y usuarios filtrados;
- `Blocklists`: descarga, análisis, caché y composición de las listas;
- `Windows`: hosts, limpieza de reglas de firewall heredadas, procesos, usuarios conectados y
  despliegue;
- `Configuration`: opciones tipadas;
- `Management`: servicios de la UI y resolución segura de las herramientas del sistema;
- `Tracking`: proxy DNS local, mensajes DNS, SQLite y retención;
- `UI.WPF`: interfaz gráfica y localizaciones;
- `Tests` y `Tests.SAST`: pruebas xUnit que no modifican el sistema real.

La base SQLite, las migraciones SQL y la recuperación están descritas en
[docs/Database.es.md](docs/Database.es.md). Las dependencias están en
[docs/Dependencies.es.md](docs/Dependencies.es.md).

## SAST y cobertura

La última medición con Cobertura indica 329 pruebas funcionales y 11 SAST aprobadas,
con 86,8 % de líneas y 77,6 % de ramas cubiertas en todo el código de producción, y 94,2 % de
líneas y 83,5 % de ramas excluyendo el código de integración no comprobable (`Program.cs`,
`App.xaml.cs`, `MainWindow.xaml.cs`, la carpeta `src/UI.WPF/Desktop/` y `WindowsRegistration.cs`),
como en SonarCloud y Codecov.
Consultar [docs/README.coverage.es.md](docs/README.coverage.es.md) y
[docs/SECURITY-REVIEW.es.md](docs/SECURITY-REVIEW.es.md).

La cobertura efectiva requiere al menos 80 % de líneas y 80 % de ramas del código de producción.

Componentes principales:

- `MainViewModel`: 98,7% líneas;
- `SQLiteTrackingStore`: 98,7% líneas;
- `SQLiteRecoveryService`: 95,3% líneas;
- `CategoryListDownloader`: 99,1% líneas;
- `HostsBlocker`: 98,5% líneas;
- `DnsMessage`: 93,2% líneas;
- `TrackingWorker`: 80,4% líneas.

En el código comprobable se alcanzan ambos objetivos; en todo el código de producción las líneas
superan el 80 % y las ramas quedan en el 77,6 %: el resto requiere pruebas de integración Windows
para instalador, firewall, servicio y ventanas WPF.

Informes de cobertura:
[English](docs/README.coverage.en.md) |
Español |
[Français](docs/README.coverage.fr.md) |
[Italiano](docs/README.coverage.md)

## CLI

Los comandos, privilegios, códigos de salida y ejemplos están documentados en
[docs/CLI.es.md](docs/CLI.es.md), con variantes [italiana](docs/CLI.md),
[inglesa](docs/CLI.en.md) y [francesa](docs/CLI.fr.md).

## Interfaz WPF

La interfaz WPF utiliza Management sin acceder directamente a SQLite, netsh, sc.exe,
firewall, DNS o hosts. Páginas, guardado, permisos, accesibilidad y diagramas están en
[docs/UI.es.md](docs/UI.es.md), [docs/UI.md](docs/UI.md),
[docs/UI.en.md](docs/UI.en.md) y [docs/UI.fr.md](docs/UI.fr.md).

La interfaz tiene cuatro páginas: Resumen, Protección, Historial y Configuración, que incluye el
mantenimiento del historial. Los cambios se guardan de forma explícita con **Guardar y aplicar**
(Ctrl+S) y la protección los aplica sin reinicios, confirmándolo en la barra de mensajes. Sin
permisos de administrador la configuración es de solo lectura, con el botón **Reiniciar como
administrador**. El idioma (italiano, inglés, español o francés) es una preferencia personal de cada
usuario de Windows y no modifica `appsettings.json`. En **Configuración > Usuarios del equipo** se
eligen las cuentas exentas del filtro, en la página Protección las categorías bloqueadas también para
ellas, y el historial indica el usuario de cada bloqueo.

### Capturas WPF

**Resumen**

![Resumen WPF](docs/screenshots/ui-dashboard.png)

**Protección e historial**

![Protección WPF](docs/screenshots/ui-protection.png)

![Historial WPF](docs/screenshots/ui-history.png)

**Configuración y mantenimiento**

![Configuración WPF](docs/screenshots/ui-settings.png)

![Mantenimiento WPF](docs/screenshots/ui-maintenance.png)

## Dependencias

Los paquetes NuGet directos/transitivos y las project references se describen en
[docs/Dependencies.md](docs/Dependencies.md).

## Compilación

```powershell
dotnet publish -c Release -r win-x64 --self-contained false -o publish
```

## Instalación

Abrir PowerShell como administrador dentro de `publish`:

```powershell
.\ParentalControl.exe --install-service
.\ParentalControl.exe --install-task
.\ParentalControl.exe --uninstall-service
.\ParentalControl.exe --uninstall-task
```

## Visual Studio y pruebas unitarias

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```
