# WPF Interface

**Languages:** English | [Español](UI.es.md) | [Français](UI.fr.md) | [Italiano](UI.md)

## Table of contents

- [Overview](#overview)
- [Pages](#pages)
- [Saving and applying the settings](#saving-and-applying-the-settings)
- [Read-only mode and permissions](#read-only-mode-and-permissions)
- [Language](#language)
- [Theme](#theme)
- [Keyboard and accessibility](#keyboard-and-accessibility)
- [Linux and macOS](#linux-and-macos)
- [Architecture](#architecture)
- [Tests](#tests)

## Overview

The interface uses WPF on .NET 10 and communicates only with the `ParentalControl.Management`
project: it never accesses SQLite, netsh, sc.exe, the firewall or the hosts file directly.

The window has five pages, opened from the side menu or with Ctrl+1…Ctrl+5:

| Page | Content |
|---|---|
| Overview | protection state and activity of the last 7 days |
| Protection | categories and sites to block |
| Users | who is filtered: exempt accounts, the rule with several users and the browsers' secure DNS |
| History | blocked sites, with filters and export |
| Settings | list refresh, theme, advanced values and history maintenance |

At the bottom the message bar shows the result of the last operation, with a different icon for
information, confirmations, warnings and errors. An error says what failed and what to do next, for
example *The history backup failed. Try again; if it fails again, open Details.* The original text
of the error (what the CLI wrote, or the .NET exception) is not shown in the message: the
**Details** button, at the right of the bar, opens the *Error details* window, where the text can be
selected and **Copy** copies the message and the details to the clipboard.

**Guide**, at the top to the left of the language selector, and the F1 key open this guide on GitHub
in the language of the interface and for the installed release (the address contains
`blob/vX.Y.Z/`); an interface built from the sources opens the one of `main`. On Windows the address
goes through `explorer.exe`, so the browser never runs as administrator, not even after **Restart as
administrator**; when no browser opens, the message gives the address.

The window opens fitted to the work area of the screen and can be made as small as 980 × 560 pixels,
title bar included (980 × 540 of content on Linux and macOS): the pages scroll and the bars at the
bottom stay visible, also on a laptop with the display scale at 125 or 150%.

## Pages

### Overview

![WPF overview](screenshots/ui-dashboard.png)

The panel at the top summarizes the protection state with a title, an icon and a colour:

| State | When | Suggested action |
|---|---|---|
| Checking the protection | at start-up, before the first check | none |
| Protection is off | neither the service nor the startup task is installed | Turn on protection |
| Protection is not responding | installed, but the local DNS filter does not answer | Check again |
| No sites are blocked | on, but with no category on and no site added by hand | Choose what to block |
| This computer is protected | on, the filter answers and something is blocked | Refresh |

The check asks `sc.exe` and `schtasks.exe` whether the protection is installed as a service or as
a startup task, then sends a test DNS query to the local filter (`127.0.0.1`, port
`Tracking.DnsPort`). When the protection is installed, **Turn off** is available too and asks for
confirmation.

Below the description the panel says what the installation means: *Starts with the computer by
itself · checked at 10:32*, or only *Checked at 10:32* when the protection is not installed; the
mode (service or startup task) is shown in **Settings > Advanced**. While the protection is being
turned on or off, the panel shows the operation (*Turning on the protection…* or *Turning off the
protection…*), reminds you to confirm the administrator permission if Windows asks for it (on Linux
and macOS, to authenticate as an administrator) and shows a progress bar without a percentage; its
buttons stay hidden until the end.

When some accounts are exempt from the filter, the panel says so: *Your account is exempt from the
filter: only the categories blocked for everyone apply to you.* when the interface runs in an
exempt account, otherwise *Exempt from the filter: Mom, Dad*.

Below, *Activity in the last 7 days* shows the sites blocked today and in the last 7 days, the most
blocked category and the latest five blocks with a relative time ("5 min ago"). From here you open
the full history or go to **Block a site**.

### Protection

![WPF protection](screenshots/ui-protection.png)

On the left the list of categories, each with an On/Off switch; on the right the details of the
selected category with its lists of sites (one http or https address per line).

Predefined categories have a fixed key, which is also the value recorded in the history, and a name
translated into the interface language:

| Key | Name | Recommended |
|---|---|---|
| `adult` | Adult content | yes |
| `gambling` | Gambling | yes |
| `malware` | Dangerous sites | yes |
| `fakenews` | Fake news | yes |
| `bypass` | Filter bypass (encrypted DNS, VPNs, proxies and Tor) | yes |
| `social` | Social networks | no |
| `tracking` | Microsoft telemetry (Windows and Office usage data) | no |

Predefined categories cannot be renamed or removed. **Add category** creates a custom category with
a free name: 1 to 40 letters, digits, spaces, dots, hyphens and underscores, different from the
other categories and from the predefined keys (including `configured`, used for the sites added by
hand). A category that is on needs at least one list.

Every category is off by default. **Use recommended categories** (and **Choose what to block** on
the overview) turns on the five recommended categories without saving them: the choice takes
effect only with **Save and apply**. A predefined category added by an update shows up turned off,
with its lists, even when the settings file comes from an earlier version.

The details of each category also have **Block for exempt users too**: the category, when on, is
blocked for the accounts exempt from the filter as well (see [Users](#users)). The switch is
off by default.

*Sites blocked by hand* blocks a domain outside the categories; its subdomains are blocked too. You
can paste the full address of a page: only the site name is kept, in lowercase and without
duplicates. Each site is removed with the button next to its name. **Block these sites for exempt
users too** applies to every site added by hand.

### Users

![WPF users](screenshots/ui-users.png)

The *Who is filtered* page lists, in the *Computer users* panel, the enabled accounts of the
computer, each with a Filtered/Exempt switch; the account running the interface is marked *Your
account*. A new account is filtered until it is made exempt. An exempt account that no longer exists
stays in the list as *No longer on this computer* until it is filtered again, which removes it from
the settings. Below the list, **When several users are signed in** chooses *Filter according to who
is using the computer* (default) or *Filter while a filtered user is signed in*, which with fast
user switching also filters the parents while a child's session stays open. How it works is
described in [Filtered users](../README.en.md#filtered-users).

In the *Browsers* panel, **Lock browsers' secure DNS for filtered accounts** (on by default) turns
off the encrypted DNS of Chrome, Edge, Firefox, Brave and Vivaldi in filtered accounts. With the
protection installed, the switch is followed by the accounts where the lock already applies (or
*Applied when a filtered account signs in to Windows*), the browsers found and, with a warning,
those that do not accept policies, such as Opera, which only the Filter bypass category can stop
([Encrypted DNS and VPNs](../README.en.md#encrypted-dns-and-vpns)). An error lists the accounts
where the lock could not be applied.

### History

![WPF history](screenshots/ui-history.png)

The protection records only blocked sites, so the history has no outcome or source. Filters apply
immediately: period (24 hours, 7 days, 30 days or custom dates; reversed dates are swapped), site
search (after a short pause in typing), category and user; **Reset filters**, next to the number of
blocks, restores their initial values. Results come in pages of 25 rows, with the When / Site /
Category / User table and a details panel with the site, the category, the user and the full date.

The user is the Windows account that was using the computer when the block happened
([what is recorded](Database.en.md#what-is-recorded)); blocks recorded before the protection saved
the user show *Not recorded*. The filter lists the users found in the history, with the latest name
of an account that was renamed.

**Export CSV** saves every row matching the filters with the columns `Timestamp`, `Domain`,
`Category` (key), `CategoryName` (translated name) and `User` (user name); values that a
spreadsheet would interpret as formulas are neutralized. The history is read through a read-only
connection: browsing it never creates backups or modifies the database.

### Settings

![WPF settings](screenshots/ui-settings.png)

- **General**: how many minutes between list downloads (5 to 1440).
- **Appearance**: the interface theme, personal like the language ([Theme](#theme)).
- **Advanced** (collapsible section): first two read-only lines, **Protection mode** (*Windows
  service*, *startup task* or *not installed*; *systemd service* on Linux and *launchd service* on
  macOS) and **Settings file**, with the path of the settings file in use; then DNS server that
  receives the allowed requests (IP address with an optional port, different from the local filter),
  history file and backup folder with **Browse…**, number of backups to keep (1 to 365) and
  **Restore default values**.

![WPF maintenance](screenshots/ui-maintenance.png)

- **History maintenance**: path, size and modification date of the database, then **Check
  integrity** (`PRAGMA integrity_check`), **Create backup**, **Repair** (missing migrations when
  the database is intact, otherwise restore of the newest intact backup or empty re-creation, with
  the outcome in the message) and **Delete history**, which asks for confirmation and, if the
  database is intact, backs it up first. Restore and deletion must replace the database, which the
  protection keeps open: run them with the protection stopped
  ([maintenance](Database.en.md#maintenance)).

## Saving and applying the settings

Changes stay in the interface until they are saved. A bar at the bottom lists what changed (for
example "2 unsaved changes: DNS server, Gambling") with two buttons:

- **Discard changes** reloads the saved settings;
- **Save and apply** (Ctrl+S) checks the values and, when they are valid, saves.

When a value is not valid nothing is saved: the message explains what to fix and the interface
opens the page and the field to correct. Before closing the window, turning the protection on or
off or restarting as administrator, unsaved changes are offered with **Save**, **Don't save** and
**Cancel**.

Saving atomically replaces `appsettings.json`, keeps the values the interface does not manage and
keeps the previous version as `appsettings.json.backup-<timestamp>` (last 10 copies). The language
is never written to the file.

If meanwhile the file was replaced, for example by an installation started from another window, or
changed by another program, saving does not overwrite it: the interface reloads the settings and
asks to make the changes again. While the protection is being turned on or off the settings cannot
be edited, because the CLI may move them to the protected folder.

While saving, the message bar says *Saving the settings…*; on Linux and macOS this is when the
authentication window opens, if needed. After saving, the bar follows the protection, without
restarts:

1. *Waiting for the protection to apply them…*;
2. *The protection received the settings and is updating the lists…*;
3. *Settings applied by the protection at 10:32.*

The interface reads `status.json`, which the service or the startup task writes next to the
settings file (see [CLI.en.md](CLI.en.md)). Without confirmation after two minutes a warning is
shown; when the protection is not installed the message reminds that the settings will be used
once it is turned on.

After the first installation the interface reads and saves
`C:\Program Files\ParentalControl\appsettings.json`, the file used by the protection; before that it
uses `appsettings.json` next to the executable, which the installation copies as the initial
configuration. The installed copy is kept after the removal and is never overwritten by a reinstall
or an update. The local DNS filter port cannot be changed from the interface, because Windows
queries network adapter DNS servers on port 53 only: a `Tracking.DnsPort` value set by hand is
preserved.

## Read-only mode and permissions

Only administrators can change the installed folder. When the settings file cannot be changed, the
interface opens it read-only: fields are disabled and a bar explains why, with the **Restart as
administrator** button that reopens the interface through the UAC prompt in the chosen language.

When the settings file is not valid (malformed JSON or a value of the wrong type), the interface
shows the default values read-only, explains the problem, with the original text of the error under
**Details**, and never overwrites the file: fix it by hand or restore a backup.

**Turn on protection** runs `ParentalControl.exe --install-task`; **Turn off** runs
`--uninstall-service` or `--uninstall-task` depending on how it is installed and restores the
network adapters' DNS settings. Both ask for UAC elevation; the CLI must be in the same folder as
the interface. When the UAC prompt is declined, the message bar shows a warning, not an error:
*Authorisation cancelled: nothing has changed.* When the CLI fails, the message says what failed
(for example *The protection was not turned on: the installation failed.*) and **Details** gives the
command, its exit code, also in hexadecimal when the process crashed, and what the command wrote.
Windows, however, returns only the exit code of a command run as administrator: the details then say
that the cause is usually in Event Viewer, under **Windows Logs > Application**.

With the default permissions the history and the database check also work without elevation, while
**Create backup**, the restore of **Repair** and **Delete history** need the interface running as
administrator ([permissions](Database.en.md#permissions)).

## Language

The selector at the top offers Italian, British English (`en-GB`), Spanish and French. The language
is a personal preference of each Windows user, saved in
`%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: changing it needs no permission and does not
change the shared settings. At start-up the language is chosen in this order:

1. the `--ui-language <culture>` argument (used when restarting as administrator);
2. the user preference;
3. `ParentalControl.Ui.Language` in `appsettings.json`, as the initial value for new users;
4. Italian.

Dates and times are shown in local time and in the format of the chosen language, the British one
for English (day/month/year, 24-hour clock); the names of the predefined categories are translated
too.

Earlier versions named English `en-US`, which is read as `en-GB` wherever it appears: in the user
preference, in `--ui-language` and in `ParentalControl.Ui.Language` or
`ParentalControl.Ui.Languages`, which updates never rewrite. Only a list naming both codes keeps
`en-US` as a language of its own.

Languages are listed in `ParentalControl.Ui.Languages`; each entry contains the culture code, the
display name and the PNG flag name. Texts are loaded from
`src/UI.Core/Localization/Locales/<culture>.json`: adding a language only needs the configuration
entry and its JSON file, without recompiling. Missing files or keys fall back to Italian. Each
locale file can also define:

- `Name`: display name in the selector;
- `Flag`: local image name, absolute or relative path, `file://` or `pack://` URI.

Locale metadata takes precedence over `ParentalControl.Ui.Languages`. Relative images are searched
in the installation folder and then in `Assets/Flags`; missing images fall back to the default
globe.

## Theme

**Settings > Appearance** chooses the interface theme: **Same as Windows** (default), **Light** or
**Dark**. Like the language, it is a personal preference of each Windows user, saved in
`%LOCALAPPDATA%\ParentalControl\ui-preferences.json`: it applies straight away, without
**Save and apply**, can be changed in read-only mode too and does not change `appsettings.json`.
At start-up the theme is chosen in this order:

1. the `--ui-theme <system|light|dark>` argument (used when restarting as administrator);
2. the user preference;
3. **Same as Windows**.

**Same as Windows** follows the app mode chosen in Windows
(**Settings > Personalisation > Colours**), also when it changes while the window is open. With the
dark theme the title bar of the window turns dark too.

![WPF overview in the dark theme](screenshots/ui-dashboard-dark.png)

The colours are in `src/UI.WPF/Themes/Light.xaml` and `Themes/Dark.xaml`, with the same keys: the
styles use them through `DynamicResource`, so changing theme only replaces the colour dictionary.
The dark theme is composed rather than inverted: the panels are lighter than the page and the
accent becomes a light fill with dark text. In both themes text keeps a contrast of at least 4.5:1,
and borders, icons and focus indicators at least 3:1.

## Keyboard and accessibility

| Keys | Action |
|---|---|
| Ctrl+1 … Ctrl+5 | open Overview, Protection, Users, History, Settings |
| Ctrl+S | save and apply the changes |
| F5 | refresh the state, or the history when it is open |
| F1 | open this guide in the browser |
| Enter in the site field | block the site |
| Esc in confirmation windows | cancel |

- The message bar is a live region: screen readers announce every new message without moving the
  focus, and the **Details** button, when present, follows the message.
- Page and section titles are exposed as headings; every field is linked to its label and its
  error message is read as the field help text.
- Switches are check boxes named after their category or account; table rows, list items and the
  site removal buttons have readable names. Icons are hidden from screen readers.
- Keyboard focus is always visible. Text contrast is at least 4.5:1, field borders and switches at
  least 3:1, and states always use an icon and text besides colour.
- Confirmation windows and the details window show the application name in the title bar; the
  question, or *Error details*, is the heading in the body of the window and the name that screen
  readers announce when the window opens.
- In destructive confirmations (turning off, deleting the history) the default button is Cancel.

## Linux and macOS

On Linux and macOS the interface is `src/UI.Avalonia`: it replicates this one with Avalonia, on the
same view model, with the same pages, colours, themes, languages and shortcuts. It will come with
the packages of phase 5b of the plan; to try it: `dotnet run --project src/UI.Avalonia`. Only what
depends on the system changes:

- the font is Inter, built into the program, and the icons are line drawings: Segoe UI and its
  glyphs exist only on Windows;
- the interface never becomes root and never restarts as administrator. The installed settings,
  which belong to root, stay editable, and a bar warns that saving will ask an administrator to
  authenticate. **Save and apply**, **Turn on protection**, **Turn off** and the maintenance of the
  history start the CLI next to the interface with `pkexec` on Linux, which shows the polkit
  dialog, and with the authentication window of macOS; closing the window without authenticating
  changes nothing. The settings of a copy extracted from the archive, which belong to the user, are
  saved without authentication;
- the accounts are those of `getent passwd` on Linux and of `dscl` on macOS, with the SIDs
  `S-1-22-1-<uid>`; the account running the interface is always listed;
- only administrator accounts can read the history
  ([permissions](Database.en.md#linux-and-macos));
- the texts that name Windows have a variant for Linux and macOS: for example the theme
  **Same as the system** or **Same as macOS** instead of **Same as Windows**;
- **Guide** and F1 open the guide in the user's browser with `xdg-open` on Linux and with `open` on
  macOS;
- on macOS the application menu has **Hide ParentalControl**, **Hide Others**, **Show All** and
  **Quit ParentalControl** in the language of the interface, with the shortcuts of the system (⌘H,
  ⌥⌘H, ⌘Q), because Avalonia would write them in English; there is no Services menu.

With Orca 46, screen readers read the whole interface except the new messages of the bar at the
bottom: on Linux Avalonia does not announce live regions, so the outcome of an action is not read
out by itself. With Orca 48 and 50 the drop-down lists do not announce the chosen
value, and Orca 51 does not read Avalonia applications: these are limitations of Avalonia,
reported in [AvaloniaUI/Avalonia#22251](https://github.com/AvaloniaUI/Avalonia/issues/22251) and
[AvaloniaUI/Avalonia#22697](https://github.com/AvaloniaUI/Avalonia/issues/22697). The fix under
test, [AvaloniaUI/Avalonia#22705](https://github.com/AvaloniaUI/Avalonia/pull/22705), makes Orca 51
read the interface again.

## Architecture

```mermaid
flowchart LR
    subgraph UI["ParentalControl.UI.WPF"]
        Window["MainWindow (glue only)"]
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
    Desktop -->|dialogs, session, accounts and theme| Services
    Services --> Preferences
    Services --> TaskService
    Services --> Probe
    Services --> Query
    Services --> Maintenance
    ViewModel -->|reads| Status
    TaskService -->|"ParentalControl.exe (UAC)"| CLI["CLI"]
    Query -->|read-only| SQLite[("SQLite")]
    Maintenance --> SQLite
```

`MainViewModel` is split into partial files (settings, users, theme, protection state, history,
screenshot capture) and receives everything that touches the computer from
`MainViewModelServices`: settings file, CLI, dialogs, Windows session, computer accounts,
preferences, Windows theme, DNS probe, clock and waits.
`MainWindow.xaml.cs` only contains glue: initial size fitted to the screen, closing, focus,
language, title bar and live region.

```mermaid
sequenceDiagram
    actor Parent
    participant VM as MainViewModel
    participant File as appsettings.json
    participant Prot as Service or task
    participant State as status.json

    Parent->>VM: Save and apply (Ctrl+S)
    VM->>VM: Validate the values
    VM->>File: Backup and atomic replace
    Prot->>File: Detect the change
    Prot->>State: SettingsLoadedAt
    VM->>State: Read every second (2 minutes at most)
    Prot->>Prot: Sites and copies of the lists at once in the DNS filter
    Prot->>Prot: New lists downloaded side by side, each as it arrives, then hosts
    Prot->>State: SettingsAppliedAt
    VM-->>Parent: Settings applied at 10:32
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

## Tests

All interface logic lives in the view model and its helper classes, verified by
`MainViewModelTests`, `UiCoreTests` and `UiHelperTests` with fake services: no test opens windows, starts elevated
processes, uses the network or the user profile, and files are created in temporary folders. One
test checks that every text used by the XAML and the view model exists in all four languages and
that no text has accented letters damaged by a wrong encoding.

The two themes are checked the same way: they define the same colours with the required contrast,
and the styles of tooltips, menus, the calendar and scroll bars, which the screenshots do not show,
build without errors.

Only the thin desktop adapters are excluded from coverage, as in SonarCloud and Codecov:
`App.xaml.cs`, `MainWindow.xaml.cs` and the `src/UI.WPF/Desktop/` folder; for Avalonia,
`Program.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`, `Capture.cs` and the
`src/UI.Avalonia/Desktop/` folder.

Screenshots are regenerated with sample data, without reading or changing the computer:

```powershell
.\ParentalControl.UI.WPF.exe --capture-ui --capture-tab <dashboard|protezione|cronologia|impostazioni|utenti|manutenzione> `
  --capture-output <file.png> --ui-language en-GB [--ui-theme dark]
```

Screenshots ignore the preferences and the Windows theme of the computer that captures them: they
are light unless `--ui-theme dark` is passed, as for `ui-dashboard-dark.png`.

The interface of Linux and macOS has its own tests in `src/Tests.Avalonia`, which draw the window
without a screen on every system of the CI: each page in both themes without binding errors, a name
for every control that takes the focus, a change of language with the window open, the focus on a
field to correct, the safe button and the name of the confirmations, the error details window, the
bars at the bottom visible with the window at its minimum size, the wait in the state panel and the
calendars and menus of Fluent with the colours of the themes. Two more tests check that the themes
have the colours of WPF and that every text of the XAML exists in the four languages. The
screenshots are generated with the same options, also on a computer without a screen:

```bash
dotnet run --project src/UI.Avalonia -c Release -- --capture-ui --capture-tab dashboard \
  --capture-output ui-dashboard.png --ui-language it-IT
```

In the lab, `packaging/linux/lab/run_ui.sh` tries the real window on X11 with AT-SPI and Orca, in
WSL and in containers of Ubuntu 24.04, Debian 13 and Fedora 44 and 45; the `interface` scenario of
the macOS lab does the same on the runners with the accessibility API of macOS. In the desktop
VMs of Ubuntu 26.04 and Fedora 44, `packaging/linux/lab/hyperv/Invoke-InterfaceTest.ps1` uses the
interface in the GNOME session of the child as a parent would, with the real polkit dialog: it
closes the dialog, then authenticates, turns the protection on, saves a category and turns the
protection off, without a second password prompt within the five minutes of `auth_admin_keep`.
