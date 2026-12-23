# Interfaz WPF

**Idiomas:** [English](UI.en.md) | Español | [Français](UI.fr.md) | [Italiano](UI.md)

## Índice

- [Resumen](#resumen)
- [Páginas](#páginas)
- [Guardar y aplicar la configuración](#guardar-y-aplicar-la-configuración)
- [Solo lectura y permisos](#solo-lectura-y-permisos)
- [Idioma](#idioma)
- [Tema](#tema)
- [Teclado y accesibilidad](#teclado-y-accesibilidad)
- [Linux y macOS](#linux-y-macos)
- [Arquitectura](#arquitectura)
- [Pruebas](#pruebas)

## Resumen

La interfaz usa WPF sobre .NET 10 y se comunica solo con el proyecto `ParentalControl.Management`:
nunca accede directamente a SQLite, netsh, sc.exe, el firewall o el archivo hosts.

La ventana tiene cinco páginas, que se abren desde el menú lateral o con Ctrl+1…Ctrl+5:

| Página | Contenido |
|---|---|
| Resumen | estado de la protección y actividad de los últimos 7 días |
| Protección | categorías y sitios que bloquear |
| Usuarios | a quién se filtra: cuentas exentas, regla con varios usuarios y DNS seguro de los navegadores |
| Historial | sitios bloqueados, con filtros y exportación |
| Configuración | actualización de las listas, tema, valores avanzados y mantenimiento del historial |

Abajo, la barra de mensajes muestra el resultado de la última operación, con un icono distinto para
información, confirmaciones, avisos y errores. Un error dice qué ha fallado y qué hacer, por ejemplo
*La copia de seguridad del historial falló. Vuelve a intentarlo; si vuelve a fallar, abre Detalles.*
El texto original del error (lo que escribió la CLI o la excepción de .NET) no aparece en el
mensaje: el botón **Detalles**, a la derecha de la barra, abre la ventana *Detalles del error*,
donde el texto se puede seleccionar y **Copiar** copia al portapapeles el mensaje y los detalles.

**Guía**, arriba, a la izquierda del selector de idioma, y la tecla F1 abren esta guía en GitHub en
el idioma de la interfaz y para la release instalada (la dirección contiene `blob/vX.Y.Z/`); una
interfaz compilada desde el código fuente abre la de `main`. En Windows la dirección pasa por
`explorer.exe`, así que el navegador nunca se ejecuta como administrador, ni siquiera después de
**Reiniciar como administrador**; si no se abre ningún navegador, el mensaje indica la dirección.

La ventana se abre ajustada al área de trabajo de la pantalla y se puede reducir hasta 980 × 560
píxeles, barra de título incluida (980 × 540 de contenido en Linux y macOS): las páginas se
desplazan y las barras inferiores siguen visibles también en un portátil con la escala de la
pantalla al 125 o al 150 %.

## Páginas

### Resumen

![Resumen WPF](screenshots/ui-dashboard.png)

El panel superior resume el estado de la protección con un título, un icono y un color:

| Estado | Cuándo | Acción propuesta |
|---|---|---|
| Comprobando la protección | al iniciar, antes de la primera comprobación | ninguna |
| La protección no está activa | no están instalados ni el servicio ni la tarea de inicio | Activar la protección |
| La protección no responde | está instalada, pero el filtro DNS local no responde | Volver a comprobar |
| No se bloquea ningún sitio | está activa, pero sin categorías activas ni sitios añadidos a mano | Elegir qué bloquear |
| Este equipo está protegido | está activa, el filtro responde y hay algo que bloquear | Actualizar |

La comprobación consulta `sc.exe` y `schtasks.exe` para saber si la protección está instalada como
servicio o como tarea de inicio y después envía una consulta DNS de prueba al filtro local
(`127.0.0.1`, puerto `Tracking.DnsPort`). Cuando la protección está instalada también aparece
**Desactivar**, que pide confirmación.

Debajo de la descripción, el panel indica qué supone la instalación: *Se inicia sola con el equipo ·
comprobada a las 10:32*, o solo *Comprobada a las 10:32* si la protección no está instalada; el modo
(servicio o tarea de inicio) se indica en **Configuración > Avanzado**. Mientras se activa o
desactiva la protección, el panel muestra la operación (*Activando la protección…* o *Desactivando
la protección…*), recuerda confirmar el permiso de administrador si Windows lo pide (en Linux y
macOS, autenticarse como administrador) y muestra una barra de progreso sin porcentaje; sus botones
permanecen ocultos hasta el final.

Si algunas cuentas están exentas del filtro, el panel lo recuerda: *Tu cuenta está exenta del
filtro: para ti solo valen las categorías bloqueadas para todos.* cuando la interfaz se abre desde
una cuenta exenta y, si no, *Exentos del filtro: Mamá, Papá*.

Debajo, *Actividad de los últimos 7 días* muestra los sitios bloqueados hoy y en los últimos 7 días,
la categoría más bloqueada y los cinco últimos bloqueos con la hora relativa ("hace 5 min"). Desde
aquí se abre el historial completo o se pasa a **Bloquear un sitio**.

### Protección

![Protección WPF](screenshots/ui-protection.png)

A la izquierda, la lista de categorías, cada una con un interruptor Activa/Desactivada; a la
derecha, el detalle de la categoría seleccionada con sus listas de sitios (una dirección http o
https por línea).

Las categorías predefinidas tienen una clave fija, que también es el valor registrado en el
historial, y un nombre traducido al idioma de la interfaz:

| Clave | Nombre | Recomendada |
|---|---|---|
| `adult` | Contenido para adultos | sí |
| `gambling` | Juegos de azar | sí |
| `malware` | Sitios peligrosos | sí |
| `fakenews` | Noticias falsas | sí |
| `bypass` | Elusión del filtro (DNS cifrado, VPN, proxy y Tor) | sí |
| `social` | Redes sociales | no |
| `tracking` | Telemetría de Microsoft (datos de uso de Windows y Office) | no |

Las categorías predefinidas no se pueden renombrar ni quitar. **Añadir categoría** crea una
categoría personalizada con un nombre libre: de 1 a 40 letras, números, espacios, puntos, guiones y
guiones bajos, distinto del de las demás categorías y de las claves predefinidas (incluida
`configured`, usada para los sitios añadidos a mano). Una categoría activa necesita al menos una
lista.

Todas las categorías están desactivadas de forma predeterminada. **Usar las categorías
recomendadas** (y **Elegir qué bloquear** en el resumen) activa las cinco categorías recomendadas
sin guardarlas: la elección solo se aplica con **Guardar y aplicar**. Una categoría predefinida
añadida por una actualización aparece desactivada, con sus listas, aunque el archivo de
configuración sea de una versión anterior.

El detalle de cada categoría incluye también **Bloquear también para los usuarios exentos**: la
categoría, si está activa, se bloquea también para las cuentas exentas del filtro (ver
[Usuarios](#usuarios)). El interruptor está desactivado de forma predeterminada.

*Sitios bloqueados a mano* bloquea un dominio fuera de las categorías; también se bloquean sus
subdominios. Se puede pegar la dirección completa de una página: solo se conserva el nombre del
sitio, en minúsculas y sin duplicados. Cada sitio se quita con el botón junto a su nombre.
**Bloquear estos sitios también para los usuarios exentos** se aplica a todos los sitios añadidos a
mano.

### Usuarios

![Usuarios WPF](screenshots/ui-users.png)

La página *A quién se filtra* enumera, en el panel *Usuarios del equipo*, las cuentas habilitadas
del equipo, cada una con el interruptor Filtrado/Exento; la cuenta que usa la interfaz aparece como
*Tu cuenta*. Una cuenta nueva se filtra hasta que se declara exenta. Una cuenta exenta que ya no
existe sigue en la lista como *Ya no está en este equipo* hasta que se vuelve a filtrar, lo que la
quita de la configuración. Debajo de la lista, **Cuando hay varios usuarios conectados** elige
*Filtrar según quién usa el equipo* (predeterminado) o *Filtrar mientras haya un usuario filtrado
conectado*, que con el cambio rápido de usuario filtra también a los padres mientras la sesión de un
hijo siga abierta. El funcionamiento se describe en
[Usuarios filtrados](../README.es.md#usuarios-filtrados).

En el panel *Navegadores*, **Bloquear el DNS seguro de los navegadores en las cuentas filtradas**
(activado de forma predeterminada) desactiva el DNS cifrado de Chrome, Edge, Firefox, Brave y
Vivaldi en las cuentas filtradas. Con la protección instalada, bajo el interruptor aparecen las
cuentas en las que el bloqueo ya se aplica (o *Se aplica cuando una cuenta filtrada inicia sesión en
Windows*), los navegadores encontrados y, con un aviso, los que no aceptan directivas, como Opera,
que solo se detienen con la categoría Elusión del filtro
([DNS cifrado y VPN](../README.es.md#dns-cifrado-y-vpn)). Un error enumera las cuentas en las que el
bloqueo no se pudo aplicar.

### Historial

![Historial WPF](screenshots/ui-history.png)

La protección solo registra los sitios bloqueados, así que el historial no tiene resultado ni
origen. Los filtros se aplican al instante: período (24 horas, 7 días, 30 días o fechas
personalizadas; las fechas invertidas se intercambian), búsqueda del sitio (tras una breve pausa al
escribir), categoría y usuario; **Restablecer filtros**, junto al número de bloqueos, los devuelve a
sus valores iniciales. Los resultados se dividen en páginas de 25 filas, con la tabla Cuándo / Sitio
/ Categoría / Usuario y un panel de detalle con el sitio, la categoría, el usuario y la fecha
completa.

El usuario es la cuenta de Windows que usaba el equipo en el momento del bloqueo
([qué se registra](Database.es.md#qué-se-registra)); los bloqueos registrados antes de que la
protección guardara el usuario aparecen como *No registrado*. El filtro enumera los usuarios
presentes en el historial, con el nombre más reciente si una cuenta cambió de nombre.

**Exportar CSV** guarda todas las filas que coinciden con los filtros con las columnas `Timestamp`,
`Domain`, `Category` (clave), `CategoryName` (nombre traducido) y `User` (nombre del usuario); los
valores que una hoja de cálculo interpretaría como fórmulas se neutralizan. El historial se lee con
una conexión de solo lectura: consultarlo no crea copias de seguridad ni modifica la base de datos.

### Configuración

![Configuración WPF](screenshots/ui-settings.png)

- **General**: cada cuántos minutos se vuelven a descargar las listas (de 5 a 1440).
- **Apariencia**: el tema de la interfaz, personal como el idioma ([Tema](#tema)).
- **Avanzado** (sección plegable): primero dos líneas de solo lectura, **Modo de la protección**
  (*servicio de Windows*, *tarea de inicio* o *no instalada*; *servicio de systemd* en Linux y
  *servicio de launchd* en macOS) y **Archivo de configuración**, con la ruta del archivo en uso;
  después, servidor DNS que recibe las solicitudes permitidas (dirección IP con puerto opcional,
  distinta del filtro local), archivo del historial y carpeta de copias de seguridad con
  **Examinar…**, número de copias que conservar (de 1 a 365) y **Restablecer valores
  predeterminados**.

![Mantenimiento WPF](screenshots/ui-maintenance.png)

- **Mantenimiento del historial**: ruta, tamaño y fecha de modificación de la base de datos, y
  después **Comprobar integridad** (`PRAGMA integrity_check`), **Crear copia de seguridad**,
  **Reparar** (migraciones pendientes si la base está íntegra; si no, restauración de la última
  copia íntegra o recreación vacía, con el resultado indicado en el mensaje) y **Borrar
  historial**, que pide confirmación y, si la base de datos está íntegra, antes crea una copia de
  seguridad. La restauración y el borrado deben sustituir la base, que la protección mantiene
  abierta: hay que ejecutarlos con la protección detenida
  ([mantenimiento](Database.es.md#mantenimiento)).

## Guardar y aplicar la configuración

Los cambios se quedan en la interfaz hasta que se guardan. Una barra inferior indica qué ha cambiado
(por ejemplo "2 cambios sin guardar: servidor DNS, Juegos de azar") con dos botones:

- **Descartar cambios** vuelve a cargar la configuración guardada;
- **Guardar y aplicar** (Ctrl+S) comprueba los valores y, si son válidos, guarda.

Si un valor no es válido no se guarda nada: el mensaje explica qué corregir y la interfaz abre la
página y el campo que hay que arreglar. Antes de cerrar la ventana, activar o desactivar la
protección o reiniciar como administrador, los cambios sin guardar se ofrecen con **Guardar**,
**No guardar** y **Cancelar**.

Al guardar se sustituye `appsettings.json` de forma atómica, se conservan los valores que la
interfaz no gestiona y la versión anterior se guarda como `appsettings.json.backup-<timestamp>`
(últimas 10 copias). El idioma nunca se escribe en el archivo.

Si mientras tanto el archivo ha sido sustituido, por ejemplo por una instalación iniciada desde otra
ventana, o modificado por otro programa, el guardado no lo sobrescribe: la interfaz vuelve a cargar
la configuración y pide repetir los cambios. Mientras se activa o desactiva la protección la
configuración no se puede modificar, porque la CLI puede moverla a la carpeta protegida.

Mientras se guarda, la barra de mensajes dice *Guardando la configuración…*; en Linux y macOS es el
momento en que se abre, si hace falta, la ventana de autenticación. Después de guardar, la barra
sigue a la protección, sin reinicios:

1. *Esperando a que la protección la aplique…*;
2. *La protección ha recibido la configuración y está actualizando las listas…*;
3. *La protección aplicó la configuración a las 10:32.*

La interfaz lee `status.json`, que el servicio o la tarea de inicio escriben junto al archivo de
configuración (ver [CLI.es.md](CLI.es.md)). Si no hay confirmación tras dos minutos aparece un
aviso; si la protección no está instalada, el mensaje recuerda que la configuración se usará cuando
se active.

Tras la primera instalación, la interfaz lee y guarda
`C:\Program Files\ParentalControl\appsettings.json`, el archivo que usa la protección; antes usa
`appsettings.json` junto al ejecutable, que la instalación copia como configuración inicial. La
copia instalada se conserva tras la eliminación y ninguna reinstalación o actualización la
sobrescribe. El puerto del filtro DNS local no se puede cambiar desde la interfaz, porque Windows
consulta los servidores DNS de los adaptadores de red solo en el puerto 53: un valor
`Tracking.DnsPort` escrito a mano se conserva.

## Solo lectura y permisos

Solo los administradores pueden modificar la carpeta instalada. Si el archivo de configuración no
se puede modificar, la interfaz lo abre en solo lectura: los campos se desactivan y una barra lo
explica con el botón **Reiniciar como administrador**, que vuelve a abrir la interfaz mediante la
solicitud UAC con el idioma elegido.

Si el archivo de configuración no es válido (JSON mal formado o un valor del tipo incorrecto), la
interfaz muestra los valores predeterminados en solo lectura, explica el problema, con el texto
original del error en **Detalles**, y nunca sobrescribe el archivo: hay que corregirlo a mano o
restaurar una copia de seguridad.

**Activar la protección** ejecuta `ParentalControl.exe --install-task`; **Desactivar** ejecuta
`--uninstall-service` o `--uninstall-task` según cómo esté instalada y restaura el DNS de los
adaptadores de red. Ambos piden elevación UAC; la CLI debe estar en la misma carpeta que la
interfaz. Si se rechaza la solicitud UAC, la barra de mensajes muestra un aviso, no un error:
*Autorización cancelada: no ha cambiado nada.* Si en cambio la CLI falla, el mensaje dice qué ha
fallado (por ejemplo *La protección no se activó: la instalación falló.*) y **Detalles** indica el
comando, su código de salida, también en hexadecimal si el proceso terminó de forma anómala, y lo
que escribió el comando. Sin embargo, Windows solo devuelve el código de salida de un comando
ejecutado como administrador: los detalles recuerdan entonces que la causa suele estar en el Visor
de eventos, en **Registros de Windows > Aplicación**.

Con los permisos predeterminados el historial y la comprobación de la base también funcionan sin
elevación, mientras que **Crear copia de seguridad**, la restauración de **Reparar** y **Borrar
historial** requieren la interfaz ejecutada como administrador
([permisos](Database.es.md#permisos)).

## Idioma

El selector superior ofrece italiano, inglés británico (`en-GB`), español y francés. El idioma es
una preferencia personal de cada usuario de Windows, guardada en
`%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: cambiarlo no requiere permisos y no modifica
la configuración compartida. Al iniciar, el idioma se elige en este orden:

1. el argumento `--ui-language <cultura>` (usado al reiniciar como administrador);
2. la preferencia del usuario;
3. `ParentalControl.Ui.Language` en `appsettings.json`, como valor inicial para usuarios nuevos;
4. italiano.

Las fechas y horas se muestran en hora local y en el formato del idioma elegido, el británico para
el inglés (día/mes/año, 24 horas); los nombres de las categorías predefinidas también se traducen.

Las versiones anteriores indicaban el inglés con `en-US`, que se lee como `en-GB` dondequiera que
aparezca: en la preferencia del usuario, en `--ui-language` y en `ParentalControl.Ui.Language` o
`ParentalControl.Ui.Languages`, que las actualizaciones no reescriben. Solo una lista que contiene
ambos códigos mantiene `en-US` como idioma propio.

Los idiomas se enumeran en `ParentalControl.Ui.Languages`; cada entrada contiene el código de
cultura, el nombre visible y el nombre de la bandera PNG. Los textos se cargan desde
`src/UI.Core/Localization/Locales/<cultura>.json`: para añadir un idioma bastan la entrada de
configuración y su archivo JSON, sin recompilar. Si falta el archivo o una clave se usa el italiano.
Cada archivo de idioma también puede definir:

- `Name`: nombre visible en el selector;
- `Flag`: nombre de una imagen local, ruta absoluta o relativa, URI `file://` o `pack://`.

Los metadatos del idioma prevalecen sobre `ParentalControl.Ui.Languages`. Las imágenes relativas se
buscan en la carpeta de instalación y después en `Assets/Flags`; si faltan se usa el globo
predeterminado.

## Tema

En **Configuración > Apariencia** se elige el tema de la interfaz: **Igual que Windows**
(predeterminado), **Claro** u **Oscuro**. Como el idioma, es una preferencia personal de cada
usuario de Windows, guardada en `%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: se aplica al
momento, sin **Guardar y aplicar**, se puede cambiar también en solo lectura y no modifica
`appsettings.json`. Al iniciar, el tema se elige en este orden:

1. el argumento `--ui-theme <system|light|dark>` (usado al reiniciar como administrador);
2. la preferencia del usuario;
3. **Igual que Windows**.

**Igual que Windows** sigue el modo de las aplicaciones elegido en Windows
(**Configuración > Personalización > Colores**), también cuando cambia con la ventana abierta. Con
el tema oscuro también la barra de título de la ventana se vuelve oscura.

![Resumen WPF con el tema oscuro](screenshots/ui-dashboard-dark.png)

Los colores están en `src/UI.WPF/Themes/Light.xaml` y `Themes/Dark.xaml`, con las mismas claves:
los estilos los usan mediante `DynamicResource`, así que cambiar de tema solo sustituye el
diccionario de colores. El tema oscuro está compuesto, no invertido: los paneles son más claros que
la página y el acento pasa a ser un relleno claro con texto oscuro. En ambos temas el texto tiene un
contraste de al menos 4,5:1, y los bordes, iconos e indicadores de foco de al menos 3:1.

## Teclado y accesibilidad

| Teclas | Acción |
|---|---|
| Ctrl+1 … Ctrl+5 | abre Resumen, Protección, Usuarios, Historial, Configuración |
| Ctrl+S | guarda y aplica los cambios |
| F5 | actualiza el estado, o el historial si está abierto |
| F1 | abre esta guía en el navegador |
| Intro en el campo del sitio | bloquea el sitio |
| Esc en las ventanas de confirmación | cancela |

- La barra de mensajes es una región activa: los lectores de pantalla anuncian cada mensaje nuevo
  sin mover el foco, y el botón **Detalles**, cuando aparece, sigue al mensaje.
- Los títulos de página y de sección se exponen como encabezados; cada campo está asociado a su
  etiqueta y su mensaje de error se lee como texto de ayuda del campo.
- Los interruptores son casillas con el nombre de su categoría o cuenta; las filas de la tabla, los
  elementos de las listas y los botones para quitar sitios tienen nombres legibles. Los iconos se
  ocultan a los lectores de pantalla.
- El foco del teclado siempre es visible. El texto tiene un contraste de al menos 4,5:1, los bordes
  de los campos y los interruptores de al menos 3:1, y los estados siempre usan icono y texto además
  del color.
- Las ventanas de confirmación y la de detalles muestran el nombre de la aplicación en la barra de
  título; la pregunta, o *Detalles del error*, es el título en el cuerpo de la ventana y el nombre
  que los lectores de pantalla anuncian cuando la ventana se abre.
- En las confirmaciones destructivas (desactivar, borrar el historial) el botón predeterminado es
  Cancelar.

## Linux y macOS

En Linux y macOS la interfaz es `src/UI.Avalonia`: reproduce esta con Avalonia, sobre el mismo
view model, con las mismas páginas, colores, temas, idiomas y atajos. Llegará con los paquetes de
la fase 5b del plan; para probarla: `dotnet run --project src/UI.Avalonia`. Solo cambia lo que
depende del sistema:

- la fuente es Inter, incluida en el programa, y los iconos son dibujos de línea: Segoe UI y sus
  glifos solo existen en Windows;
- la interfaz nunca pasa a ser root ni se reinicia como administrador. La configuración instalada,
  de root, sigue siendo editable y una barra avisa de que al guardar se pedirá la autenticación de
  un administrador. **Guardar y aplicar**, **Activar la protección**, **Desactivar** y el
  mantenimiento del historial inician la CLI que está junto a la interfaz con `pkexec` en Linux,
  que muestra el diálogo de polkit, y con la ventana de credenciales de macOS; cerrar la ventana
  sin autenticarse no cambia nada. La configuración de una copia extraída del archivo, que
  pertenece al usuario, se guarda sin autenticación;
- las cuentas son las de `getent passwd` en Linux y de `dscl` en macOS, con los SID
  `S-1-22-1-<uid>`; la cuenta que usa la interfaz siempre aparece en la lista;
- solo las cuentas de administrador pueden leer el historial
  ([permisos](Database.es.md#linux-y-macos));
- los textos que nombran Windows tienen una variante para Linux y macOS: por ejemplo el tema
  **Igual que el sistema** o **Igual que macOS** en lugar de **Igual que Windows**;
- **Guía** y F1 abren la guía en el navegador del usuario con `xdg-open` en Linux y con `open` en
  macOS;
- en macOS el menú de la aplicación tiene **Ocultar ParentalControl**, **Ocultar otros**, **Mostrar
  todo** y **Salir de ParentalControl** en el idioma de la interfaz, con los atajos del sistema (⌘H,
  ⌥⌘H, ⌘Q), porque Avalonia los escribiría en inglés; no hay menú Servicios.

Con Orca 46 los lectores de pantalla leen toda la interfaz, salvo los nuevos mensajes de la barra
inferior: en Linux Avalonia no anuncia las regiones vivas, así que el resultado de una acción no
se lee por sí solo. Con Orca 48 y 50 las listas desplegables no anuncian el valor
elegido, y Orca 51 no lee las aplicaciones Avalonia: son limitaciones de Avalonia, notificadas en
[AvaloniaUI/Avalonia#22251](https://github.com/AvaloniaUI/Avalonia/issues/22251) y
[AvaloniaUI/Avalonia#22697](https://github.com/AvaloniaUI/Avalonia/issues/22697). La corrección en
prueba [AvaloniaUI/Avalonia#22705](https://github.com/AvaloniaUI/Avalonia/pull/22705) hace que
Orca 51 vuelva a leer la interfaz.

## Arquitectura

```mermaid
flowchart LR
    subgraph UI["ParentalControl.UI.WPF"]
        Window["MainWindow (solo conexiones)"]
        Desktop["Desktop/<br/>WpfUserDialogs · WindowsDesktopSession<br/>WindowsUserAccounts · ConfirmationDialog · DetailsDialog<br/>WindowsThemeService · WindowTitleBar<br/>DesktopComposition"]
    end

    subgraph Core["ParentalControl.UI.Core"]
        ViewModel["MainViewModel<br/>Settings · Protection · History · Theme"]
        Services["MainViewModelServices"]
        Preferences["UserPreferences"]
    end

    subgraph Management["ParentalControl.Management"]
        TaskService["TaskSchedulerService"]
        Probe["DnsProbe"]
        Status["ServiceStatusFile"]
        Query["TrackingQueryService"]
        Maintenance["TrackingMaintenanceService"]
    end

    Window --> ViewModel
    ViewModel --> Services
    Desktop -->|diálogos, sesión, cuentas y tema| Services
    Services --> Preferences
    Services --> TaskService
    Services --> Probe
    Services --> Query
    Services --> Maintenance
    ViewModel -->|lee| Status
    TaskService -->|"ParentalControl.exe (UAC)"| CLI["CLI"]
    Query -->|solo lectura| SQLite[("SQLite")]
    Maintenance --> SQLite
```

`MainViewModel` se divide en archivos parciales (configuración, usuarios, tema, estado de la
protección, historial, captura de pantallas) y recibe todo lo que toca el equipo desde
`MainViewModelServices`: archivo de configuración, CLI, diálogos, sesión de Windows, cuentas del
equipo, preferencias, tema de Windows, sonda DNS, reloj y esperas.
`MainWindow.xaml.cs` solo contiene conexiones: tamaño inicial ajustado a la pantalla, cierre, foco,
idioma, barra de título y región activa.

```mermaid
sequenceDiagram
    actor Padre
    participant VM as MainViewModel
    participant File as appsettings.json
    participant Prot as Servicio o tarea
    participant Estado as status.json

    Padre->>VM: Guardar y aplicar (Ctrl+S)
    VM->>VM: Valida los valores
    VM->>File: Copia de seguridad y sustitución atómica
    Prot->>File: Detecta el cambio
    Prot->>Estado: SettingsLoadedAt
    VM->>Estado: Lee cada segundo (2 minutos como máximo)
    Prot->>Prot: Sitios y copias de las listas en seguida en el filtro DNS
    Prot->>Prot: Listas nuevas descargadas a la vez, cada una al llegar, luego hosts
    Prot->>Estado: SettingsAppliedAt
    VM-->>Padre: Configuración aplicada a las 10:32
```

```mermaid
classDiagram
    class MainViewModel {
        +SelectedPageIndex
        +ProtectionState
        +HasUnsavedChanges
        +CanEditSettings
        +SaveSettingsCommand
        +DiscardChangesCommand
        +ActivateProtectionCommand
        +DeactivateProtectionCommand
        +ConfirmPendingChanges()
        +InitializeAsync()
    }
    class MainViewModelServices
    class IUserDialogs
    class IDesktopSession
    class IUserAccounts
    class IThemeService
    class UserPreferences
    class CategorySettingViewModel
    class UserAccountViewModel
    class SettingsSnapshot
    class CategoryCatalog

    MainViewModel --> MainViewModelServices
    MainViewModelServices --> IUserDialogs
    MainViewModelServices --> IDesktopSession
    MainViewModelServices --> IUserAccounts
    MainViewModelServices --> IThemeService
    MainViewModelServices --> UserPreferences
    MainViewModel --> CategorySettingViewModel
    MainViewModel --> UserAccountViewModel
    MainViewModel --> SettingsSnapshot
    CategorySettingViewModel --> CategoryCatalog
```

## Pruebas

Toda la lógica de la interfaz está en el view model y en sus clases auxiliares, verificadas por
`MainViewModelTests`, `UiCoreTests` y `UiHelperTests` con servicios simulados: ninguna prueba abre ventanas, inicia
procesos elevados, usa la red o el perfil del usuario, y los archivos se crean en carpetas
temporales. Una prueba comprueba que cada texto usado por el XAML y el view model existe en los
cuatro idiomas y que ningún texto tiene letras acentuadas dañadas por una codificación incorrecta.

Los dos temas se comprueban de la misma forma: definen los mismos colores con el contraste exigido,
y los estilos de las descripciones emergentes, los menús, el calendario y las barras de
desplazamiento, que las capturas no muestran, se construyen sin errores.

Solo quedan fuera de la cobertura, como en SonarCloud y Codecov, los adaptadores mínimos hacia el
escritorio: `App.xaml.cs`, `MainWindow.xaml.cs` y la carpeta `src/UI.WPF/Desktop/`; para Avalonia,
`Program.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`, `Capture.cs` y la carpeta
`src/UI.Avalonia/Desktop/`.

Las capturas se regeneran con datos de ejemplo, sin leer ni modificar el equipo:

```powershell
.\ParentalControl.UI.WPF.exe --capture-ui --capture-tab <dashboard|protezione|cronologia|impostazioni|utenti|manutenzione> `
  --capture-output <archivo.png> --ui-language es-ES [--ui-theme dark]
```

Las capturas ignoran las preferencias y el tema de Windows del equipo que las genera: son claras
salvo con `--ui-theme dark`, usado para `ui-dashboard-dark.png`.

La interfaz de Linux y macOS tiene sus propias pruebas en `src/Tests.Avalonia`, que dibujan la
ventana sin pantalla en todos los sistemas del CI: cada página en los dos temas sin errores de
binding, un nombre para cada control que recibe el foco, el cambio de idioma con la ventana abierta,
el foco en el campo que hay que corregir, el botón seguro y el nombre de las confirmaciones, la
ventana de detalles de un error, las barras inferiores visibles con la ventana en su tamaño mínimo,
la espera en el panel de estado y los calendarios y menús de Fluent con los colores de los temas.
Otras dos pruebas comprueban que los temas tengan los colores de WPF y que cada texto del XAML
exista en los cuatro idiomas. Las capturas se generan con las mismas opciones, también en un equipo
sin pantalla:

```bash
dotnet run --project src/UI.Avalonia -c Release -- --capture-ui --capture-tab dashboard \
  --capture-output ui-dashboard.png --ui-language it-IT
```

En el laboratorio, `packaging/linux/lab/run_ui.sh` prueba la ventana real en X11 con AT-SPI y Orca,
en WSL y en contenedores de Ubuntu 24.04, Debian 13 y Fedora 44 y 45; el escenario `interface` del
laboratorio de macOS hace lo mismo en los runners con la API de accesibilidad de macOS. En las
VM de escritorio de Ubuntu 26.04 y Fedora 44, `packaging/linux/lab/hyperv/Invoke-InterfaceTest.ps1`
usa la interfaz en la sesión GNOME del hijo como lo haría un padre, con la ventana real de
polkit: la cierra, luego se autentica, activa la protección, guarda una categoría y la
desactiva, sin pedir otra vez la contraseña en los cinco minutos de `auth_admin_keep`.
