# Interfaz WPF

**Idiomas:** [English](UI.en.md) | Español | [Français](UI.fr.md) | [Italiano](UI.md)

## Índice

- [Descripción general](#descripción-general)
- [Idioma](#idioma)
- [Idioma](#idioma)
- [Pantallas](#pantallas)
- [Flujo operativo](#flujo-operativo)
- [Componentes UML](#componentes-uml)
- [Clases UML](#clases-uml)
- [Diagrama BPMN](#diagrama-bpmn)
- [Permisos](#permisos)

## Descripción general

La UI WPF usa .NET 10 y se comunica con `ParentalControl.Management`.
No accede directamente a SQLite, netsh, sc.exe, firewall o hosts.

## Idioma

La barra superior permite elegir italiano, inglés, español y francés.
La selección se guarda en `ParentalControl.Ui.Language` dentro de `appsettings.json`.
Los idiomas se configuran en `ParentalControl.Ui.Languages` del mismo archivo.
Cada entrada contiene el código cultural, el nombre mostrado y el nombre del
PNG de bandera. Los textos se cargan desde
`src/UI.WPF/Localization/Locales/<cultura>.json`; añadir un idioma solo requiere
una entrada de configuración y su archivo JSON, sin recompilar el código WPF.
Los archivos o claves que falten usan italiano como respaldo.

Cada archivo `Localization/Locales/<cultura>.json` puede definir:

- `Name`: nombre mostrado en el selector;
- `Flag`: nombre de imagen local, ruta absoluta/relativa, URI `file://` o URI `pack://`.

Los metadatos del idioma prevalecen sobre `ParentalControl.Ui.Languages`
en `appsettings.json`. Las imágenes relativas se buscan primero en el directorio
de instalación y después en `Assets/Flags`; si no existen, se usa el globo.

## Pantallas

### Validación de entradas

Los campos muestran errores en línea y bloquean el guardado hasta que sean válidos:

- nombre de categoría;
- URL HTTP/HTTPS;
- dominio válido;
- número entero dentro del rango;
- rutas absolutas;
- DNS upstream escrito como dirección IP con puerto opcional (`1.1.1.1` o `1.1.1.1:53`),
  distinto del propio proxy local.

Los mensajes de validación están traducidos en todos los idiomas disponibles.

- estado protección/tarea;
- integrity check;
- backup;
- repair: restaura la copia válida más reciente o recrea una base vacía e indica qué hizo;
- reset;
- instalar/eliminar tarea: se ejecutan `ParentalControl.exe --install-task` y
  `--uninstall-task` con la solicitud UAC; la CLI debe estar en la misma carpeta que la UI y
  copia la aplicación en `C:\Program Files\ParentalControl` antes de crear la tarea SYSTEM.

Mientras un comando se ejecuta, su botón queda deshabilitado; cualquier error se muestra en la
barra de estado. La configuración se guarda reemplazando `appsettings.json` de forma atómica; el
archivo anterior se conserva como `appsettings.json.backup-<fecha>` (últimas 10 copias).

### Archivo de configuración y aplicación inmediata

- Tras la primera instalación, incluso sin volver a abrir la interfaz, la UI lee y guarda
  `C:\Program Files\ParentalControl\appsettings.json`, el archivo que usa el servicio; antes usa
  `appsettings.json` junto al ejecutable, que la instalación copia como configuración inicial. La
  copia instalada se conserva al eliminar la tarea y nunca se sobrescribe al reinstalar o
  actualizar.
- Solo los administradores pueden modificar la carpeta instalada: sin elevación el guardado se
  rechaza y la barra de estado pide ejecutar la interfaz como administrador.
- El servicio aplica el archivo guardado en pocos segundos, sin reiniciar. Las listas se
  descargan de nuevo solo si cambian dominios, categorías o la gestión del archivo hosts; idioma,
  DNS upstream y seguimiento no requieren descargas.
- El puerto del proxy DNS local no se puede cambiar desde la interfaz: Windows consulta los
  servidores DNS de los adaptadores solo en el puerto 53. Un valor `Tracking.DnsPort` escrito a
  mano en el archivo se conserva al guardar.

## Capturas de pantalla

### Panel principal
![Panel WPF](screenshots/ui-dashboard.png)

### Protección
![Protección WPF](screenshots/ui-protection.png)

### Configuración
![Configuración WPF](screenshots/ui-settings.png)

### Base de datos
![Base de datos WPF](screenshots/ui-database.png)

### Historial
![Historial WPF](screenshots/ui-history.png)

La página muestra un resumen de eventos, dominios distintos y categorías principales.
Hay filtros por periodo, dominio, categoría, origen y resultado.
Los resultados están paginados y al seleccionar una fila se muestran los detalles.
El historial filtrado se puede exportar a CSV: la exportación contiene todas las filas que cumplen
los filtros y neutraliza los valores que una hoja de cálculo interpretaría como fórmulas. El
historial se lee con una conexión de solo lectura, por lo que consultarlo no crea copias ni
modifica la base.

## Flujo operativo

```mermaid
sequenceDiagram
    actor Admin
    participant UI as WPF
    participant VM as MainViewModel
    participant MGMT as Management
    participant DB as SQLite

    Admin->>UI: Selecciona acción
    UI->>VM: Ejecuta comando
    VM->>MGMT: Llama al servicio
    MGMT->>DB: Integrity/Backup/Reset
    MGMT-->>VM: Devuelve resultado
    VM-->>UI: Actualiza StatusText
```

## Componentes UML

```mermaid
flowchart LR
    Window["MainWindow"] --> ViewModel["MainViewModel"]
    ViewModel --> Maintenance["TrackingMaintenanceService"]
    ViewModel --> Query["TrackingQueryService"]
    ViewModel --> TaskService["TaskSchedulerService"]
    Maintenance --> Recovery["SQLiteRecoveryService"]
    Query -->|solo lectura| Store["SQLite"]
    TaskService --> Windows["ParentalControl.exe --install-task (UAC)"]
```

## Clases UML

```mermaid
classDiagram
    class MainWindow
    class MainViewModel
    class TrackingMaintenanceService
    class TrackingQueryService
    class TaskSchedulerService
    class SQLiteRecoveryService

    MainWindow --> MainViewModel
    MainViewModel --> TrackingMaintenanceService
    MainViewModel --> TrackingQueryService
    MainViewModel --> TaskSchedulerService
    TrackingMaintenanceService --> SQLiteRecoveryService
```

## Diagrama BPMN

```mermaid
flowchart TD
    Start(["Abre UI"]) --> Action{"Elección"}
    Action --> Elevated{"¿Administrativo?"}
    Elevated -->|Sí| UAC["Solicita elevación"]
    Elevated -->|No| Execute["Ejecuta"]
    UAC --> Execute
    Execute --> Result{"¿Éxito?"}
    Result -->|Sí| Update["Muestra éxito"]
    Result -->|No| Error["Muestra error"]
```

## Permisos

Tarea, servicio, DNS, firewall, hosts y reset protegido requieren elevación.
