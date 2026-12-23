# ParentalControl

<p><img src="src/UI.WPF/Assets/Logo/logo.png" alt="Logotipo de ParentalControl" width="96" align="left" hspace="16"/></p>

**Idiomas:** [English](README.en.md) | Español | [Français](README.fr.md) | [Italiano](README.md)

[![Build](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/morettit/ParentalControl/actions/workflows/ci.yml)
[![Release](https://img.shields.io/github/v/release/morettit/ParentalControl?display_name=tag&sort=semver)](https://github.com/morettit/ParentalControl/releases)
[![.NET](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/)
[![Windows](docs/badges/platform-windows.svg)](#descargas)
[![Linux](docs/badges/platform-linux.svg)](docs/CLI.es.md#linux)
[![macOS](docs/badges/platform-macos.svg)](docs/CLI.es.md#macos-vista-previa)
[![Codecov](https://codecov.io/gh/morettit/ParentalControl/graph/badge.svg?branch=main)](https://codecov.io/gh/morettit/ParentalControl)
[![License](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Quality Gate](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=alert_status)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Errores](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=bugs)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Vulnerabilidades](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=vulnerabilities)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)
[![Code Smells](https://sonarcloud.io/api/project_badges/measure?project=morettit_ParentalControl&metric=code_smells)](https://sonarcloud.io/dashboard?id=morettit_ParentalControl)

<!-- Las insignias de las plataformas y de los sistemas compatibles están en docs/badges: las dibuja scripts/build-badges.ps1. -->
[![Windows 11](docs/badges/system-windows.svg)](#descargas)
[![Ubuntu 22.04+](docs/badges/system-ubuntu.svg)](docs/CLI.es.md#linux)
[![Debian 13](docs/badges/system-debian.svg)](docs/CLI.es.md#linux)
[![Fedora 43+](docs/badges/system-fedora.svg)](docs/CLI.es.md#linux)
[![macOS 15+](docs/badges/system-macos.svg)](docs/CLI.es.md#macos-vista-previa)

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
- [Descargas](#descargas)
- [Compilación](#compilación)
- [Instalación](#instalación)
- [Visual Studio y pruebas unitarias](#visual-studio-y-pruebas-unitarias)

## Descripción general

ParentalControl es una aplicación Windows C#/.NET 10 que:

- descarga y combina blocklists por categoría;
- bloquea dominios mediante el archivo Windows `hosts`;
- filtra según el usuario de Windows: las cuentas exentas, como las de los padres, no se filtran,
  salvo en las categorías bloqueadas para todos;
- desactiva el DNS cifrado de los navegadores en las cuentas filtradas y ofrece una categoría para
  los servicios que eluden el filtro (DNS cifrado, VPN, proxy y Tor);
- se ejecuta como servicio Windows o tarea programada al inicio;
- ofrece un proxy DNS TCP/UDP local para registrar dominios bloqueados;
- almacena eventos recientes y contadores agregados en SQLite integrado.

La [CLI](docs/CLI.es.md) funciona también en [Linux](docs/CLI.es.md#linux), como servicio de
systemd, y como vista previa en [macOS](docs/CLI.es.md#macos-vista-previa), como demonio de
launchd; la interfaz gráfica es por ahora solo para Windows.

El bloqueo mediante `hosts` no bloquea direcciones IP compartidas y no constituye un filtro
profesional completo. Las VPN y los DNS cifrados pueden eludir las protecciones:
[DNS cifrado y VPN](#dns-cifrado-y-vpn) describe cómo las contrarresta la protección.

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
      "Everyone": [],
      "LockBrowsers": true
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

Al iniciarse y después de cada guardado, la protección bloquea en seguida con estas copias y con
los sitios añadidos a mano, y las usa cuando la red no está disponible. Las listas nunca
descargadas, como las de una categoría recién activada, se descargan en seguida y a la vez, y
cada una se aplica en cuanto llega; las demás se vuelven a descargar al iniciarse y luego cada
`RefreshIntervalMinutes` minutos. Un guardado que cambia los sitios o las categorías no espera a
la actualización en curso: la interrumpe, y la actualización vuelve a empezar con la nueva
configuración. Las descargas piden la compresión gzip o Brotli: las listas de GitHub llegan con
alrededor de una cuarta parte de los datos.

### Usuarios filtrados

De forma predeterminada el filtro se aplica a todas las cuentas del equipo. La sección `Users`
indica quién está exento, como **Configuración > Usuarios del equipo** en la interfaz:

```json
"Users": {
  "Mode": "ActiveSession",
  "Exempt": [
    { "Sid": "S-1-5-21-1111111111-2222222222-3333333333-1001", "Name": "Mamá" }
  ],
  "Everyone": [ "malware", "configured" ],
  "LockBrowsers": true
}
```

- `Exempt`: las cuentas exentas, identificadas por su SID; el nombre solo sirve para reconocerlas.
  Una cuenta nueva se filtra hasta que se declara exenta.
- `Everyone`: las categorías bloqueadas también para las cuentas exentas, siempre que estén
  activas; `configured` representa los sitios añadidos a mano.
- `Mode`: con `ActiveSession` (predeterminado) solo cuenta quien usa el equipo, es decir el usuario
  de la sesión activa; con `AnySession` los bloqueos se mantienen mientras una cuenta filtrada siga
  conectada, también en una sesión en segundo plano.
- `LockBrowsers`: con `true` (predeterminado) la protección desactiva el DNS cifrado de los
  navegadores en las cuentas filtradas (ver [DNS cifrado y VPN](#dns-cifrado-y-vpn)).

La protección comprueba cada 2 segundos los usuarios conectados. Cuando los usuarios que considera
el modo son todos exentos, el filtro DNS bloquea solo las categorías de `Everyone`; en cualquier
otro caso, también sin nadie conectado o con una cuenta que no se puede identificar, lo bloquea
todo. Cuando cambian las reglas o los sitios bloqueados se vacía la caché DNS de Windows. El
archivo `hosts` se aplica a todas las cuentas: con al menos una cuenta exenta solo contiene las
categorías de `Everyone`, y las demás las bloquea el filtro DNS. Sin cuentas exentas nada cambia.
Sin entradas en el archivo `hosts`, esas otras categorías dependen solo del filtro DNS: un
navegador en el que el usuario activa el DNS cifrado (DNS over HTTPS) no lo consulta y las
eludiría: por eso la protección lo desactiva en los navegadores de las cuentas filtradas.

Windows no indica al filtro DNS qué cuenta envió una solicitud: con el cambio rápido de usuario y
`ActiveSession`, los programas que siguen abiertos en la sesión en segundo plano de una cuenta
filtrada siguen las reglas de quien usa el equipo. `AnySession` evita este caso, pero también
filtra las cuentas exentas hasta que esa sesión se cierra.

### DNS cifrado y VPN

Un navegador con el DNS cifrado (DNS over HTTPS, DoH) activado, una VPN o un proxy no consultan el
filtro DNS local y eludirían los bloqueos. La protección cierra estas vías en tres niveles:

- **Directivas de los navegadores.** Con `Users.LockBrowsers` activado (predeterminado) la
  protección escribe en el perfil de cada cuenta filtrada, en `HKEY_USERS\<SID>\Software\Policies`,
  las directivas que desactivan el DNS cifrado de Chrome, Edge, Brave, Vivaldi y Chromium
  (`DnsOverHttpsMode` = `off`) y de Firefox (`DNSOverHTTPS` con `Enabled` = 0 y `Locked` = 1),
  además de las ventanas Tor de Brave (`TorDisabled` = 1). Las directivas también valen para los
  navegadores instalados más adelante, que indican que los administra una organización. El perfil
  de una cuenta solo está disponible mientras la cuenta tiene la sesión iniciada: la protección lo
  comprueba cada 5 segundos, vuelve a poner los valores eliminados y hace suyas, y de solo lectura
  para la cuenta, las claves de las directivas, también las que ya existían. Una cuenta figura como
  bloqueada solo cuando todas las directivas están en su sitio.
- **Categoría Elusión del filtro** (`bypass`). Bloquea los servidores conocidos de DNS cifrado,
  VPN, proxy y Tor (lista HaGeZi `doh-vpn-proxy-bypass`). Es una de las categorías recomendadas y
  la única defensa para los navegadores que no aceptan directivas, como Opera, y para las demás
  aplicaciones.
- **Firefox.** El proxy responde a todas las cuentas que el nombre `use-application-dns.net` no
  existe (`NXDOMAIN`), sin registrarlo en el historial: así Firefox no activa por sí solo el DNS
  cifrado.

Las cuentas exentas no reciben directivas. Cuando una cuenta pasa a estar exenta o se desactiva
`LockBrowsers`, la protección deshace solo sus propios cambios y restaura los valores y permisos
anteriores, en 5 segundos o la próxima vez que la cuenta inicie sesión. Los cambios se anotan en
`browser-policies.json` junto a la configuración, y la desinstalación también los deshace en las
cuentas sin sesión iniciada. **Configuración > Usuarios del equipo** muestra las cuentas ya
protegidas, aquellas en las que el bloqueo no se pudo aplicar, los navegadores encontrados y los
que no aceptan directivas.

Quedan algunos límites: un servicio DoH accesible solo mediante dirección IP no pasa por el DNS y
no se bloquea; las cuentas de los hijos deben ser cuentas estándar, porque un administrador puede
cambiar las directivas; un usuario experto que manipule su propio registro podría suspender las
directivas durante unos segundos, hasta que la protección las restaura, y si no consigue
aplicarlas la interfaz lo indica.

## Fuentes adicionales

- **StevenBlack/hosts**: colección consolidada utilizada para las categorías adult, gambling,
  social y fakenews.
- **OISD NSFW**: lista NSFW pública con soporte de comodines.
- **ShadowWhisperer BlockLists**: lista temática para juego de apuestas.
- **HaGeZi DNS Blocklists**: listas mantenidas para amenazas, gambling, redes sociales,
  fraudes, elusión del filtro (DNS cifrado, VPN, proxy y Tor) y tracking de Microsoft.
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
reglas cambian, vacía la caché DNS de Windows con `ipconfig /flushdns`. El nombre
`use-application-dns.net` siempre recibe `NXDOMAIN`, para todas las cuentas y sin registrarse,
para que Firefox no active por sí solo el DNS cifrado (ver [DNS cifrado y VPN](#dns-cifrado-y-vpn)).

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
    class BrowserPolicyMonitor {
        +ExecuteAsync()
        +Refresh()
    }
    class BrowserPolicyManager {
        +Refresh()
        +RemoveAll()
    }
    class RegistryUserProfiles {
        +Open()
        +MachineBrowsers()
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
    ProtectionSettingsMonitor <-- BrowserPolicyMonitor
    BrowserPolicyMonitor --> WindowsUserSessions
    BrowserPolicyMonitor --> BrowserPolicyManager
    BrowserPolicyManager --> RegistryUserProfiles
    WindowsRegistration --> BrowserPolicyManager
    TrackingWorker --> SQLiteTrackingStore
    SQLiteTrackingStore --> SQLiteRecoveryService
```

## Flujo BPMN

```mermaid
flowchart TD
    Start(["Inicio de Windows"])
    Saved(["appsettings.json guardado"])
    Config["Carga appsettings.json"]
    Cached["Bloquea en seguida con las copias de las listas\ny los sitios añadidos a mano (filtro DNS)"]
    Sources["Descarga a la vez las listas nuevas,\ncada una activa en cuanto llega,\nlas demás en cada intervalo"]
    Parse["Normaliza y elimina duplicados"]
    Hosts["Actualiza hosts\n(con usuarios exentos: solo categorías para todos)"]
    Mapping["Crea dominio/categoría"]
    DNS["Escucha DNS UDP/TCP"]
    Users["Cada 2 segundos: usuarios conectados\n-> categorías en vigor"]
    Browsers["Cada 5 segundos: directivas de los navegadores\nen las cuentas filtradas conectadas"]
    Canary{"¿use-application-dns.net?"}
    NameError["Responde NXDOMAIN\nsin registrarlo"]
    Decision{"¿Dominio bloqueado\npara quien usa el equipo?"}
    Block["Responde 0.0.0.0 o ::\nPone el evento en cola con el usuario"]
    Forward["Reenvía al DNS upstream"]
    Open["Abre tracking.db\n(recuperación y copia)"]
    Write["Escribe la cola en SQLite\n(transacciones de 1.000 filas)"]
    RetentionDue{"¿Toca la retención?\n(al abrir y cada 24 horas)"}
    Retention["Agrega a 30 días\nAplica 90/365 días"]
    Wait["Espera FlushIntervalSeconds\no un guardado"]

    Start --> Config --> Cached --> Sources --> Parse --> Hosts --> Mapping --> DNS
    Saved --> Config
    Start --> Users
    Start --> Browsers
    Users -.->|categorías en vigor| Decision
    DNS --> Canary
    Canary -->|Sí| NameError --> DNS
    Canary -->|No| Decision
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
  Platform/
  Windows/
src/Configuration/
src/Management/
src/Tracking/
src/UI.Core/
src/UI.WPF/
src/Launcher/
src/Tests/
src/Tests.Windows/
src/Tests.SAST/
```

- `Application`: entrada, configuración, comandos CLI, orquestación, usuarios filtrados y
  directivas de los navegadores;
- `Blocklists`: descarga, análisis, caché y composición de las listas;
- `Platform`: lo que la protección pide al sistema (archivo `hosts`, caché DNS, usuarios
  conectados, archivos que copia la instalación), con las implementaciones de Windows, Linux y
  macOS;
- `Windows`: limpieza de reglas de firewall heredadas, privilegios, usuarios conectados, registro
  de los perfiles de usuario, directivas de los navegadores e instalación del servicio o la tarea;
- `Configuration`: opciones tipadas y rutas predeterminadas de cada sistema;
- `Management`: servicios de la interfaz y de la CLI, carpetas de la instalación de cada sistema,
  ejecución segura de las herramientas del sistema y guardado de la configuración;
- `Tracking`: proxy DNS local, mensajes DNS, SQLite y retención;
- `UI.Core`: view model, textos en los cuatro idiomas y lógica de la interfaz, sin WPF;
- `UI.WPF`: interfaz gráfica WPF;
- `Launcher`: ejecutable único de la release Full;
- `Tests`, `Tests.Windows` y `Tests.SAST`: pruebas xUnit que no modifican el sistema real; las
  primeras se ejecutan en Windows, Linux y macOS.

La base SQLite, las migraciones SQL y la recuperación están descritas en
[docs/Database.es.md](docs/Database.es.md). Las dependencias están en
[docs/Dependencies.es.md](docs/Dependencies.es.md).

## SAST y cobertura

La última medición con Cobertura indica 435 pruebas funcionales aprobadas en Windows (360
portables y 75 solo de Windows; otras 3 portables solo afectan a Linux o macOS) y 12 SAST, con
85,3 % de líneas y 77,3 % de ramas cubiertas en todo el código de producción, y 93,7 % de
líneas y 84,5 % de ramas excluyendo el código de integración no comprobable (`Program.cs`,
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
- `HostsBlocker`: 98,4% líneas;
- `DnsMessage`: 93,3% líneas;
- `TrackingWorker`: 84,6% líneas.

En el código comprobable se alcanzan ambos objetivos; en todo el código de producción las líneas
superan el 80 % y las ramas quedan en el 77,3 %: el resto requiere pruebas de integración Windows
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
administrador**. El idioma (italiano, inglés, español o francés) y el tema (igual que Windows,
claro u oscuro) son preferencias personales de cada usuario de Windows y no modifican
`appsettings.json`. En **Configuración > Usuarios del equipo** se
eligen las cuentas exentas del filtro y el bloqueo del DNS cifrado de los navegadores, en la página
Protección las categorías bloqueadas también para las cuentas exentas, y el historial indica el
usuario de cada bloqueo.

### Capturas WPF

**Resumen**

![Resumen WPF](docs/screenshots/ui-dashboard.png)

**Protección e historial**

![Protección WPF](docs/screenshots/ui-protection.png)

![Historial WPF](docs/screenshots/ui-history.png)

**Configuración y mantenimiento**

![Configuración WPF](docs/screenshots/ui-settings.png)

![Usuarios del equipo WPF](docs/screenshots/ui-users.png)

![Mantenimiento WPF](docs/screenshots/ui-maintenance.png)

**Tema oscuro**

![Resumen WPF con el tema oscuro](docs/screenshots/ui-dashboard-dark.png)

## Dependencias

Los paquetes NuGet directos/transitivos y las project references se describen en
[docs/Dependencies.md](docs/Dependencies.md).

## Descargas

Cada [release](https://github.com/morettit/ParentalControl/releases) publica estos archivos, que no
requieren tener .NET instalado; los enlaces descargan los de la última, la
[2.1.0](https://github.com/morettit/ParentalControl/releases/tag/v2.1.0):

| Sistema | Archivo | Contenido |
|---|---|---|
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.exe) | Interfaz y CLI en un único archivo |
| Windows x64 | [`ParentalControl-Full-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-Full-v2.1.0-win-x64.zip) | Interfaz, CLI, configuración y textos, para extraer en una carpeta e iniciar con `ParentalControl.UI.WPF.exe` |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.exe`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.exe) | Solo la [CLI](docs/CLI.es.md), en un único archivo |
| Windows x64 | [`ParentalControl-CLI-v2.1.0-win-x64.zip`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-win-x64.zip) | La CLI con `appsettings.json` |
| Ubuntu 22.04 y posteriores, Debian 13 | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb), [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) | La [CLI para Linux](docs/CLI.es.md#linux) en un paquete, para x64 y para arm64 |
| Fedora 43 y posteriores | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm), [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) | La CLI para Linux en un paquete, para x64 y para arm64 |
| Las mismas versiones de Linux | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz), [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) | La CLI para Linux en un archivo comprimido, para x64 y para arm64 |
| macOS 15 y posteriores, vista previa | [`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz), [`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz) | La [CLI para macOS](docs/CLI.es.md#macos-vista-previa), para los Mac con Apple silicon y para los Intel |
| Todos | [`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt) | El SHA-256 de cada archivo |

El ejecutable Full extrae sus archivos en `%LOCALAPPDATA%\ParentalControl\Package\<build>` y abre
la interfaz desde allí: los inicios siguientes reutilizan la carpeta y restauran los archivos que
faltan o han cambiado, salvo `appsettings.json`, y una nueva versión elimina las carpetas de las
anteriores que ya no se usan. Al activar la protección, la aplicación se copia
en `C:\Program Files\ParentalControl` ([tarea y servicio](docs/CLI.es.md#tarea-y-servicio)).

Para verificar un archivo descargado, se compara su hash con su línea en el archivo `SHA256SUMS`
de la misma release, para la 2.1.0
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt):
en Windows con `Get-FileHash <archivo> -Algorithm SHA256`, en Linux con
`sha256sum --check --ignore-missing SHA256SUMS-v2.1.0.txt` en la carpeta de los archivos
descargados, en macOS con `shasum -a 256 <archivo>`. Desde la 2.1.0 cada archivo tiene además una
atestación de procedencia, que [GitHub CLI](https://cli.github.com/) verifica con
`gh attestation verify <archivo> --repo morettit/ParentalControl`
([atestaciones](docs/CodeSigning.es.md#atestaciones-de-procedencia)). Los ejecutables de Windows
todavía no están firmados: la primera vez Windows SmartScreen puede pedir una confirmación. Las
causas, los remedios y la firma de las releases se describen en
[Firma de código y SmartScreen](docs/CodeSigning.es.md).

Las releases se publican con una etiqueta `v<major>.<minor>.<patch>`: el workflow `Release` compila
y prueba la solución y luego ejecuta `scripts/build-release.ps1`, que también genera los mismos
archivos en local, en `release\assets`:

```powershell
.\scripts\build-release.ps1 -Tag v2.1.0
```

Con PowerShell 7 y `-Runtime linux-x64` o `-Runtime linux-arm64`, el mismo script genera en
`release/<runtime>/assets` el archivo comprimido y los paquetes `.deb` y `.rpm` de la CLI para
Linux; en un Mac, con `-Runtime osx-arm64` o `-Runtime osx-x64`, el archivo comprimido de la CLI
para macOS, con el programa firmado ad hoc. El workflow los genera en los runners de cada sistema,
cada uno después de las pruebas portables, y arranca el programa de cada archivo comprimido de la
CLI para Linux y macOS en el procesador al que está destinado; comprueba que estén todos los
archivos esperados y escribe un único `SHA256SUMS`; luego crea las atestaciones y publica la
release, si las últimas pruebas nocturnas en los Mac con Apple silicon no encontraron errores. Los
runners con Apple silicon de GitHub suelen estar ocupados durante horas: cada push prueba macOS en
los Mac Intel, y el workflow `macos-arm64.yml` repite cada noche las pruebas portables y la prueba
de sistema en los Mac con Apple silicon. Un push a una rama `port/**` que cambia cómo se genera la
release la ensaya con la versión `0.0.<número de ejecución>`, sin atestaciones y sin publicar nada.

Si existe, `.github/release-notes/<tag>.md`, escrito en los cuatro idiomas como la documentación,
precede a las notas generadas por GitHub. Con una nueva versión los enlaces a los archivos en los
README y las guías pasan a ella: una prueba comprueba que apunten a la versión de las notas más
recientes.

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

La desinstalación también deshace las directivas de los navegadores establecidas en las cuentas
filtradas.

## Visual Studio y pruebas unitarias

```powershell
dotnet restore ParentalControl.slnx
dotnet build ParentalControl.slnx -c Release
dotnet test ParentalControl.slnx -c Release
```

Las pruebas se dividen en tres proyectos: `ParentalControl.Tests` se ejecuta en Windows, Linux y
macOS; `ParentalControl.Tests.Windows` cubre lo que solo existe en Windows (interfaz WPF, launcher,
registro, sesiones y herramientas de Windows); `ParentalControl.Tests.SAST` revisa el código de
producción. En Linux y macOS se ejecutan las pruebas portables:

```bash
dotnet test src/Tests/ParentalControl.Tests.csproj -c Release
```
