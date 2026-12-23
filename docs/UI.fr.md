# Interface WPF

**Langues :** [English](UI.en.md) | [Español](UI.es.md) | Français | [Italiano](UI.md)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Pages](#pages)
- [Enregistrer et appliquer les paramètres](#enregistrer-et-appliquer-les-paramètres)
- [Lecture seule et autorisations](#lecture-seule-et-autorisations)
- [Langue](#langue)
- [Thème](#thème)
- [Clavier et accessibilité](#clavier-et-accessibilité)
- [Linux et macOS](#linux-et-macos)
- [Architecture](#architecture)
- [Tests](#tests)

## Vue d'ensemble

L'interface utilise WPF sur .NET 10 et communique uniquement avec le projet
`ParentalControl.Management` : elle n'accède jamais directement à SQLite, netsh, sc.exe, au
pare-feu ou au fichier hosts.

La fenêtre comporte cinq pages, ouvertes depuis le menu latéral ou avec Ctrl+1…Ctrl+5 :

| Page | Contenu |
|---|---|
| Vue d'ensemble | état de la protection et activité des 7 derniers jours |
| Protection | catégories et sites à bloquer |
| Utilisateurs | qui est filtré : comptes exemptés, règle avec plusieurs utilisateurs et DNS sécurisé des navigateurs |
| Historique | sites bloqués, avec filtres et export |
| Paramètres | actualisation des listes, thème, valeurs avancées et maintenance de l'historique |

En bas, la barre des messages affiche le résultat de la dernière opération, avec une icône
différente pour les informations, les confirmations, les avertissements et les erreurs. Une erreur
dit ce qui a échoué et quoi faire, par exemple *La sauvegarde de l'historique a échoué. Réessayez ;
si l'erreur se reproduit, ouvrez Détails.* Le texte original de l'erreur (ce qu'a écrit la CLI ou
l'exception de .NET) n'apparaît pas dans le message : le bouton **Détails**, à droite de la barre,
ouvre la fenêtre *Détails de l'erreur*, où le texte peut être sélectionné et **Copier** copie le
message et les détails dans le presse-papiers.

**Guide**, en haut, à gauche du sélecteur de langue, et la touche F1 ouvrent ce guide sur GitHub
dans la langue de l'interface et pour la release installée (l'adresse contient `blob/vX.Y.Z/`) ; une
interface compilée depuis les sources ouvre celui de `main`. Sous Windows, l'adresse passe par
`explorer.exe` : le navigateur ne s'exécute donc jamais en tant qu'administrateur, même après
**Redémarrer en tant qu'administrateur** ; si aucun navigateur ne s'ouvre, le message donne
l'adresse.

La fenêtre s'ouvre ajustée à la zone de travail de l'écran et peut être réduite jusqu'à 980 × 560
pixels, barre de titre comprise (980 × 540 de contenu sous Linux et macOS) : les pages défilent et
les barres du bas restent visibles, même sur un portable avec la mise à l'échelle de l'écran à 125
ou 150 %.

## Pages

### Vue d'ensemble

![Vue d'ensemble WPF](screenshots/ui-dashboard.png)

Le panneau du haut résume l'état de la protection avec un titre, une icône et une couleur :

| État | Quand | Action proposée |
|---|---|---|
| Vérification de la protection | au démarrage, avant la première vérification | aucune |
| La protection n'est pas active | ni le service ni la tâche au démarrage ne sont installés | Activer la protection |
| La protection ne répond pas | installée, mais le filtre DNS local ne répond pas | Vérifier à nouveau |
| Aucun site n'est bloqué | active, mais sans catégorie active ni site ajouté à la main | Choisir quoi bloquer |
| Cet ordinateur est protégé | active, le filtre répond et quelque chose est bloqué | Actualiser |

La vérification interroge `sc.exe` et `schtasks.exe` pour savoir si la protection est installée
comme service ou comme tâche au démarrage, puis envoie une requête DNS de test au filtre local
(`127.0.0.1`, port `Tracking.DnsPort`). Quand la protection est installée, **Désactiver** est aussi
disponible et demande une confirmation.

Sous la description, le panneau indique ce que signifie l'installation : *Démarre seule avec
l'ordinateur · vérifiée à 10:32*, ou seulement *Vérifiée à 10:32* si la protection n'est pas
installée ; le mode (service ou tâche au démarrage) figure dans **Paramètres > Avancé**. Pendant
l'activation ou la désactivation de la protection, le panneau affiche l'opération (*Activation de la
protection…* ou *Désactivation de la protection…*), rappelle de confirmer l'autorisation
d'administrateur si Windows la demande (sous Linux et macOS, de s'authentifier en tant
qu'administrateur) et affiche une barre de progression sans pourcentage ; ses boutons restent
masqués jusqu'à la fin.

Si des comptes sont exemptés du filtre, le panneau le rappelle : *Votre compte est exempté du
filtre : seules les catégories bloquées pour tous s'appliquent à vous.* quand l'interface est
ouverte depuis un compte exempté, sinon *Exemptés du filtre : Maman, Papa*.

En dessous, *Activité des 7 derniers jours* affiche les sites bloqués aujourd'hui et sur 7 jours,
la catégorie la plus bloquée et les cinq derniers blocages avec l'heure relative (« il y a 5 min »).
De là, on ouvre l'historique complet ou on passe à **Bloquer un site**.

### Protection

![Protection WPF](screenshots/ui-protection.png)

À gauche, la liste des catégories, chacune avec un interrupteur Active/Désactivée ; à droite, le
détail de la catégorie sélectionnée avec ses listes de sites (une adresse http ou https par ligne).

Les catégories prédéfinies ont une clé fixe, qui est aussi la valeur enregistrée dans l'historique,
et un nom traduit dans la langue de l'interface :

| Clé | Nom | Recommandée |
|---|---|---|
| `adult` | Contenus pour adultes | oui |
| `gambling` | Jeux d'argent | oui |
| `malware` | Sites dangereux | oui |
| `fakenews` | Fausses informations | oui |
| `bypass` | Contournement du filtre (DNS chiffré, VPN, proxy et Tor) | oui |
| `social` | Réseaux sociaux | non |
| `tracking` | Télémétrie Microsoft (données d'utilisation de Windows et d'Office) | non |

Les catégories prédéfinies ne peuvent être ni renommées ni supprimées. **Ajouter une catégorie**
crée une catégorie personnalisée au nom libre : de 1 à 40 lettres, chiffres, espaces, points, traits
d'union et tirets bas, différent des autres catégories et des clés prédéfinies (y compris
`configured`, utilisée pour les sites ajoutés à la main). Une catégorie active a besoin d'au moins
une liste.

Toutes les catégories sont désactivées par défaut. **Utiliser les catégories recommandées** (et
**Choisir quoi bloquer** dans la vue d'ensemble) active les cinq catégories recommandées sans les
enregistrer : le choix ne s'applique qu'avec **Enregistrer et appliquer**. Une catégorie prédéfinie
ajoutée par une mise à jour apparaît désactivée, avec ses listes, même si le fichier des paramètres
provient d'une version antérieure.

Le détail de chaque catégorie propose aussi **Bloquer aussi pour les utilisateurs exemptés** : la
catégorie, si elle est active, est aussi bloquée pour les comptes exemptés du filtre (voir
[Utilisateurs](#utilisateurs)). L'interrupteur est désactivé par défaut.

*Sites bloqués à la main* bloque un domaine en dehors des catégories ; ses sous-domaines sont aussi
bloqués. On peut coller l'adresse complète d'une page : seul le nom du site est conservé, en
minuscules et sans doublon. Chaque site se retire avec le bouton à côté de son nom. **Bloquer ces
sites aussi pour les utilisateurs exemptés** s'applique à tous les sites ajoutés à la main.

### Utilisateurs

![Utilisateurs WPF](screenshots/ui-users.png)

La page *Qui est filtré* liste, dans le panneau *Utilisateurs de l'ordinateur*, les comptes activés
de l'ordinateur, chacun avec l'interrupteur Filtré/Exempté ; le compte qui utilise l'interface est
indiqué comme *Votre compte*. Un nouveau compte est filtré tant qu'il n'est pas exempté. Un compte
exempté qui n'existe plus reste dans la liste comme *N'est plus sur cet ordinateur* jusqu'à ce qu'il
soit filtré de nouveau, ce qui le retire des paramètres. Sous la liste, **Quand plusieurs
utilisateurs sont connectés** choisit *Filtrer selon qui utilise l'ordinateur* (par défaut) ou
*Filtrer tant qu'un utilisateur filtré est connecté*, qui, avec le changement rapide d'utilisateur,
filtre aussi les parents tant que la session d'un enfant reste ouverte. Le fonctionnement est décrit
dans [Utilisateurs filtrés](../README.fr.md#utilisateurs-filtrés).

Dans le panneau *Navigateurs*, **Verrouiller le DNS sécurisé des navigateurs pour les comptes
filtrés** (activé par défaut) désactive le DNS chiffré de Chrome, Edge, Firefox, Brave et Vivaldi
dans les comptes filtrés. Avec la protection installée, l'interrupteur est suivi des comptes où le
verrouillage s'applique déjà (ou *S'applique quand un compte filtré ouvre une session Windows*), des
navigateurs trouvés et, avec un avertissement, de ceux qui n'acceptent pas de stratégies, comme
Opera, que seule la catégorie Contournement du filtre peut arrêter
([DNS chiffré et VPN](../README.fr.md#dns-chiffré-et-vpn)). Une erreur liste les comptes où le
verrouillage n'a pas pu être appliqué.

### Historique

![Historique WPF](screenshots/ui-history.png)

La protection n'enregistre que les sites bloqués : l'historique n'a donc ni résultat ni source. Les
filtres s'appliquent immédiatement : période (24 heures, 7 jours, 30 jours ou dates personnalisées ;
des dates inversées sont échangées), recherche du site (après une courte pause dans la saisie),
catégorie et utilisateur ; **Réinitialiser les filtres**, à côté du nombre de blocages, rétablit
leurs valeurs initiales. Les résultats sont paginés par 25 lignes, avec le tableau Quand / Site /
Catégorie / Utilisateur et un panneau de détail avec le site, la catégorie, l'utilisateur et la date
complète.

L'utilisateur est le compte Windows qui utilisait l'ordinateur au moment du blocage
([ce qui est enregistré](Database.fr.md#ce-qui-est-enregistré)) ; les blocages enregistrés avant que
la protection n'enregistre l'utilisateur apparaissent comme *Non enregistré*. Le filtre liste les
utilisateurs présents dans l'historique, avec le nom le plus récent d'un compte renommé.

**Exporter en CSV** enregistre toutes les lignes correspondant aux filtres avec les colonnes
`Timestamp`, `Domain`, `Category` (clé), `CategoryName` (nom traduit) et `User` (nom de
l'utilisateur) ; les valeurs qu'un tableur interpréterait comme des formules sont neutralisées.
L'historique est lu par une connexion en lecture seule : le consulter ne crée aucune sauvegarde et
ne modifie pas la base de données.

### Paramètres

![Paramètres WPF](screenshots/ui-settings.png)

- **Général** : toutes les combien de minutes les listes sont retéléchargées (de 5 à 1440).
- **Apparence** : le thème de l'interface, personnel comme la langue ([Thème](#thème)).
- **Avancé** (section repliable) : d'abord deux lignes en lecture seule, **Mode de la protection**
  (*service Windows*, *tâche au démarrage* ou *non installée* ; *service systemd* sous Linux et
  *service launchd* sous macOS) et **Fichier des paramètres**, avec le chemin du fichier utilisé ;
  puis serveur DNS qui reçoit les requêtes autorisées (adresse IP avec un port facultatif,
  différente du filtre local), fichier de l'historique et dossier des sauvegardes avec
  **Parcourir…**, nombre de sauvegardes à conserver (de 1 à 365) et **Rétablir les valeurs par
  défaut**.

![Maintenance WPF](screenshots/ui-maintenance.png)

- **Maintenance de l'historique** : chemin, taille et date de modification de la base de données,
  puis **Vérifier l'intégrité** (`PRAGMA integrity_check`), **Créer une sauvegarde**, **Réparer**
  (migrations manquantes si la base est intègre, sinon restauration de la dernière sauvegarde
  intègre ou recréation vide, avec le résultat indiqué dans le message) et **Effacer
  l'historique**, qui demande une confirmation et, si la base de données est intègre, la sauvegarde
  d'abord. La restauration et l'effacement doivent remplacer la base, que la protection garde
  ouverte : il faut les lancer avec la protection arrêtée
  ([maintenance](Database.fr.md#maintenance)).

## Enregistrer et appliquer les paramètres

Les modifications restent dans l'interface jusqu'à leur enregistrement. Une barre en bas indique ce
qui a changé (par exemple « 2 modifications non enregistrées : serveur DNS, Jeux d'argent ») avec
deux boutons :

- **Annuler les modifications** recharge les paramètres enregistrés ;
- **Enregistrer et appliquer** (Ctrl+S) vérifie les valeurs et, si elles sont valides, enregistre.

Si une valeur n'est pas valide, rien n'est enregistré : le message explique quoi corriger et
l'interface ouvre la page et le champ à rectifier. Avant de fermer la fenêtre, d'activer ou de
désactiver la protection ou de redémarrer en tant qu'administrateur, les modifications non
enregistrées sont proposées avec **Enregistrer**, **Ne pas enregistrer** et **Annuler**.

L'enregistrement remplace `appsettings.json` de manière atomique, conserve les valeurs que
l'interface ne gère pas et garde la version précédente sous `appsettings.json.backup-<timestamp>`
(10 dernières copies). La langue n'est jamais écrite dans le fichier.

Si entre-temps le fichier a été remplacé, par exemple par une installation lancée depuis une autre
fenêtre, ou modifié par un autre programme, l'enregistrement ne l'écrase pas : l'interface recharge
les paramètres et demande de refaire les modifications. Pendant l'activation ou la désactivation de
la protection, les paramètres ne sont pas modifiables, car la CLI peut les déplacer dans le dossier
protégé.

Pendant l'enregistrement, la barre des messages indique *Enregistrement des paramètres…* ; sous
Linux et macOS, c'est le moment où s'ouvre, si nécessaire, la fenêtre d'authentification. Après
l'enregistrement, la barre suit la protection, sans redémarrage :

1. *En attente de leur application par la protection…* ;
2. *La protection a reçu les paramètres et met à jour les listes…* ;
3. *Paramètres appliqués par la protection à 10:32.*

L'interface lit `status.json`, que le service ou la tâche au démarrage écrivent à côté du fichier
des paramètres (voir [CLI.fr.md](CLI.fr.md)). Sans confirmation au bout de deux minutes, un
avertissement s'affiche ; si la protection n'est pas installée, le message rappelle que les
paramètres seront utilisés à son activation.

Après la première installation, l'interface lit et enregistre
`C:\Program Files\ParentalControl\appsettings.json`, le fichier utilisé par la protection ; avant,
elle utilise `appsettings.json` à côté de l'exécutable, que l'installation copie comme configuration
initiale. La copie installée est conservée après la suppression et n'est jamais écrasée par une
réinstallation ou une mise à jour. Le port du filtre DNS local n'est pas modifiable depuis
l'interface, car Windows n'interroge les serveurs DNS des cartes réseau que sur le port 53 : une
valeur `Tracking.DnsPort` saisie à la main est conservée.

## Lecture seule et autorisations

Seuls les administrateurs peuvent modifier le dossier installé. Si le fichier des paramètres ne peut
pas être modifié, l'interface l'ouvre en lecture seule : les champs sont désactivés et une barre
l'explique avec le bouton **Redémarrer en tant qu'administrateur**, qui rouvre l'interface via la
demande UAC dans la langue choisie.

Si le fichier des paramètres n'est pas valide (JSON mal formé ou valeur d'un mauvais type),
l'interface affiche les valeurs par défaut en lecture seule, explique le problème, avec le texte
original de l'erreur dans **Détails**, et n'écrase jamais le fichier : il faut le corriger à la main
ou restaurer une sauvegarde.

**Activer la protection** exécute `ParentalControl.exe --install-task` ; **Désactiver** exécute
`--uninstall-service` ou `--uninstall-task` selon le mode d'installation et rétablit le DNS des
cartes réseau. Les deux demandent l'élévation UAC ; la CLI doit se trouver dans le même dossier que
l'interface. Si la demande UAC est refusée, la barre des messages affiche un avertissement, pas une
erreur : *Autorisation annulée : rien n'a changé.* Si en revanche la CLI échoue, le message dit ce
qui a échoué (par exemple *La protection n'a pas été activée : l'installation a échoué.*) et
**Détails** indique la commande, son code de sortie, aussi en hexadécimal si le processus s'est
arrêté brutalement, et ce que la commande a écrit. Windows ne renvoie toutefois que le code de
sortie d'une commande exécutée en tant qu'administrateur : les détails rappellent alors que la cause
se trouve généralement dans l'Observateur d'événements, sous **Journaux Windows > Application**.

Avec les autorisations par défaut, l'historique et la vérification de la base fonctionnent aussi
sans élévation, tandis que **Créer une sauvegarde**, la restauration de **Réparer** et **Effacer
l'historique** demandent l'interface exécutée en tant qu'administrateur
([autorisations](Database.fr.md#autorisations)).

## Langue

Le sélecteur en haut propose l'italien, l'anglais britannique (`en-GB`), l'espagnol et le français.
La langue est une préférence personnelle de chaque utilisateur Windows, enregistrée dans
`%LOCALAPPDATA%\ParentalControl\ui-preferences.json` : la changer ne demande aucune autorisation et
ne modifie pas les paramètres partagés. Au démarrage, la langue est choisie dans cet ordre :

1. l'argument `--ui-language <culture>` (utilisé lors du redémarrage en tant qu'administrateur) ;
2. la préférence de l'utilisateur ;
3. `ParentalControl.Ui.Language` dans `appsettings.json`, comme valeur initiale pour les nouveaux
   utilisateurs ;
4. l'italien.

Dates et heures sont affichées en heure locale et au format de la langue choisie, le format
britannique pour l'anglais (jour/mois/année, 24 heures) ; les noms des catégories prédéfinies sont
aussi traduits.

Les versions précédentes désignaient l'anglais par `en-US`, qui est lu comme `en-GB` où qu'il
apparaisse : dans la préférence de l'utilisateur, dans `--ui-language` et dans
`ParentalControl.Ui.Language` ou `ParentalControl.Ui.Languages`, que les mises à jour ne réécrivent
pas. Seule une liste qui contient les deux codes garde `en-US` comme langue à part entière.

Les langues sont listées dans `ParentalControl.Ui.Languages` ; chaque entrée contient le code de
culture, le nom affiché et le nom du drapeau PNG. Les textes sont chargés depuis
`src/UI.Core/Localization/Locales/<culture>.json` : pour ajouter une langue, il suffit de l'entrée de
configuration et de son fichier JSON, sans recompiler. Si le fichier ou une clé manque, l'italien
est utilisé. Chaque fichier de langue peut aussi définir :

- `Name` : nom affiché dans le sélecteur ;
- `Flag` : nom d'une image locale, chemin absolu ou relatif, URI `file://` ou `pack://`.

Les métadonnées de la langue priment sur `ParentalControl.Ui.Languages`. Les images relatives sont
cherchées dans le dossier d'installation puis dans `Assets/Flags` ; si elles manquent, le globe par
défaut est utilisé.

## Thème

**Paramètres > Apparence** permet de choisir le thème de l'interface : **Comme Windows** (par
défaut), **Clair** ou **Sombre**. Comme la langue, c'est une préférence personnelle de chaque
utilisateur Windows, enregistrée dans `%LOCALAPPDATA%\ParentalControl\ui-preferences.json` : il
s'applique immédiatement, sans **Enregistrer et appliquer**, peut être changé même en lecture seule
et ne modifie pas `appsettings.json`. Au démarrage, le thème est choisi dans cet ordre :

1. l'argument `--ui-theme <system|light|dark>` (utilisé lors du redémarrage en tant
   qu'administrateur) ;
2. la préférence de l'utilisateur ;
3. **Comme Windows**.

**Comme Windows** suit le mode des applications choisi dans Windows
(**Paramètres > Personnalisation > Couleurs**), même s'il change pendant que la fenêtre est ouverte.
Avec le thème sombre, la barre de titre de la fenêtre devient sombre elle aussi.

![Vue d'ensemble WPF avec le thème sombre](screenshots/ui-dashboard-dark.png)

Les couleurs se trouvent dans `src/UI.WPF/Themes/Light.xaml` et `Themes/Dark.xaml`, avec les mêmes
clés : les styles les utilisent via `DynamicResource`, donc changer de thème remplace seulement le
dictionnaire des couleurs. Le thème sombre est composé, pas inversé : les panneaux sont plus clairs
que la page et l'accent devient un remplissage clair avec du texte sombre. Dans les deux thèmes, le
texte garde un contraste d'au moins 4,5:1, et les bordures, icônes et indicateurs de focus d'au
moins 3:1.

## Clavier et accessibilité

| Touches | Action |
|---|---|
| Ctrl+1 … Ctrl+5 | ouvre Vue d'ensemble, Protection, Utilisateurs, Historique, Paramètres |
| Ctrl+S | enregistre et applique les modifications |
| F5 | actualise l'état, ou l'historique s'il est ouvert |
| F1 | ouvre ce guide dans le navigateur |
| Entrée dans le champ du site | bloque le site |
| Échap dans les fenêtres de confirmation | annule |

- La barre des messages est une région active : les lecteurs d'écran annoncent chaque nouveau
  message sans déplacer le focus, et le bouton **Détails**, quand il est présent, suit le message.
- Les titres de page et de section sont exposés comme des en-têtes ; chaque champ est associé à son
  étiquette et son message d'erreur est lu comme texte d'aide du champ.
- Les interrupteurs sont des cases à cocher portant le nom de leur catégorie ou de leur compte ; les
  lignes du tableau, les éléments des listes et les boutons de retrait des sites ont des noms
  lisibles. Les icônes sont masquées aux lecteurs d'écran.
- Le focus clavier est toujours visible. Le texte a un contraste d'au moins 4,5:1, les bordures des
  champs et les interrupteurs d'au moins 3:1, et les états utilisent toujours une icône et du texte
  en plus de la couleur.
- Les fenêtres de confirmation et celle des détails affichent le nom de l'application dans la barre
  de titre ; la question, ou *Détails de l'erreur*, est le titre dans le corps de la fenêtre et le
  nom que les lecteurs d'écran annoncent à son ouverture.
- Dans les confirmations destructrices (désactivation, effacement de l'historique), le bouton par
  défaut est Annuler.

## Linux et macOS

Sous Linux et macOS, l'interface est `src/UI.Avalonia` : elle reproduit celle-ci avec Avalonia, sur
le même view model, avec les mêmes pages, couleurs, thèmes, langues et raccourcis. Elle arrivera
avec les paquets de la phase 5b du plan ; pour l'essayer : `dotnet run --project src/UI.Avalonia`.
Seul ce qui dépend du système change :

- la police est Inter, intégrée au programme, et les icônes sont des dessins au trait : Segoe UI
  et ses glyphes n'existent que sous Windows ;
- l'interface ne devient jamais root et ne redémarre jamais en tant qu'administrateur. Les
  paramètres installés, qui appartiennent à root, restent modifiables et une barre prévient que
  l'enregistrement demandera l'authentification d'un administrateur. **Enregistrer et appliquer**,
  **Activer la protection**, **Désactiver** et la maintenance de l'historique lancent la CLI
  située à côté de l'interface avec `pkexec` sous Linux, qui affiche la fenêtre de polkit, et avec
  la fenêtre d'authentification de macOS ; fermer la fenêtre sans s'authentifier ne change rien.
  Les paramètres d'une copie extraite de l'archive, qui appartiennent à l'utilisateur,
  s'enregistrent sans authentification ;
- les comptes sont ceux de `getent passwd` sous Linux et de `dscl` sous macOS, avec les SID
  `S-1-22-1-<uid>` ; le compte qui utilise l'interface figure toujours dans la liste ;
- seuls les comptes administrateurs peuvent lire l'historique
  ([autorisations](Database.fr.md#linux-et-macos)) ;
- les textes qui nomment Windows ont une variante pour Linux et macOS : par exemple le thème
  **Comme le système** ou **Comme macOS** au lieu de **Comme Windows** ;
- **Guide** et F1 ouvrent le guide dans le navigateur de l'utilisateur avec `xdg-open` sous Linux et
  avec `open` sous macOS ;
- sous macOS, le menu de l'application propose **Masquer ParentalControl**, **Masquer les autres**,
  **Tout afficher** et **Quitter ParentalControl** dans la langue de l'interface, avec les
  raccourcis du système (⌘H, ⌥⌘H, ⌘Q), car Avalonia les écrirait en anglais ; il n'y a pas de menu
  Services.

Avec Orca 46, les lecteurs d'écran lisent toute l'interface, sauf les nouveaux messages de la barre
du bas : sous Linux, Avalonia n'annonce pas les régions live, donc le résultat d'une action n'est
pas lu de lui-même. Avec Orca 48 et 50, les listes déroulantes n'annoncent pas la
valeur choisie, et Orca 51 ne lit pas les applications Avalonia : ce sont des limites d'Avalonia,
signalées dans [AvaloniaUI/Avalonia#22251](https://github.com/AvaloniaUI/Avalonia/issues/22251) et
[AvaloniaUI/Avalonia#22697](https://github.com/AvaloniaUI/Avalonia/issues/22697). La correction en
test, [AvaloniaUI/Avalonia#22705](https://github.com/AvaloniaUI/Avalonia/pull/22705), fait de
nouveau lire l'interface à Orca 51.

## Architecture

```mermaid
flowchart LR
    subgraph UI["ParentalControl.UI.WPF"]
        Window["MainWindow (liaisons uniquement)"]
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
    Desktop -->|dialogues, session, comptes et thème| Services
    Services --> Preferences
    Services --> TaskService
    Services --> Probe
    Services --> Query
    Services --> Maintenance
    ViewModel -->|lit| Status
    TaskService -->|"ParentalControl.exe (UAC)"| CLI["CLI"]
    Query -->|lecture seule| SQLite[("SQLite")]
    Maintenance --> SQLite
```

`MainViewModel` est découpé en fichiers partiels (paramètres, utilisateurs, thème, état de la
protection, historique, capture d'écran) et reçoit tout ce qui touche l'ordinateur via
`MainViewModelServices` : fichier des paramètres, CLI, dialogues, session Windows, comptes de
l'ordinateur, préférences, thème de Windows, sonde DNS, horloge et attentes.
`MainWindow.xaml.cs` ne contient que des liaisons : taille initiale ajustée à l'écran, fermeture,
focus, langue, barre de titre et région active.

```mermaid
sequenceDiagram
    actor Parent
    participant VM as MainViewModel
    participant File as appsettings.json
    participant Prot as Service ou tâche
    participant Etat as status.json

    Parent->>VM: Enregistrer et appliquer (Ctrl+S)
    VM->>VM: Valide les valeurs
    VM->>File: Sauvegarde et remplacement atomique
    Prot->>File: Détecte la modification
    Prot->>Etat: SettingsLoadedAt
    VM->>Etat: Lit chaque seconde (2 minutes au plus)
    Prot->>Prot: Sites et copies des listes aussitôt dans le filtre DNS
    Prot->>Prot: Nouvelles listes téléchargées ensemble, chacune à son arrivée, puis hosts
    Prot->>Etat: SettingsAppliedAt
    VM-->>Parent: Paramètres appliqués à 10:32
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

Toute la logique de l'interface se trouve dans le view model et ses classes d'aide, vérifiées par
`MainViewModelTests`, `UiCoreTests` et `UiHelperTests` avec des services simulés : aucun test n'ouvre de fenêtre,
ne lance de processus élevé, n'utilise le réseau ou le profil de l'utilisateur, et les fichiers sont
créés dans des dossiers temporaires. Un test vérifie que chaque texte utilisé par le XAML et le view
model existe dans les quatre langues et qu'aucun texte n'a de lettres accentuées abîmées par un
mauvais encodage.

Les deux thèmes sont vérifiés de la même manière : ils définissent les mêmes couleurs avec le
contraste requis, et les styles des info-bulles, des menus, du calendrier et des barres de
défilement, que les captures ne montrent pas, se construisent sans erreur.

Seuls les adaptateurs minimes vers le bureau restent exclus de la couverture, comme dans SonarCloud
et Codecov : `App.xaml.cs`, `MainWindow.xaml.cs` et le dossier `src/UI.WPF/Desktop/` ; pour
Avalonia, `Program.cs`, `App.axaml.cs`, `MainWindow.axaml.cs`, `Capture.cs` et le dossier
`src/UI.Avalonia/Desktop/`.

Les captures se régénèrent avec des données d'exemple, sans lire ni modifier l'ordinateur :

```powershell
.\ParentalControl.UI.WPF.exe --capture-ui --capture-tab <dashboard|protezione|cronologia|impostazioni|utenti|manutenzione> `
  --capture-output <fichier.png> --ui-language fr-FR [--ui-theme dark]
```

Les captures ignorent les préférences et le thème de Windows de l'ordinateur qui les génère : elles
sont claires, sauf avec `--ui-theme dark`, utilisé pour `ui-dashboard-dark.png`.

L'interface de Linux et macOS a ses propres tests dans `src/Tests.Avalonia`, qui dessinent la
fenêtre sans écran sur chaque système de la CI : chaque page dans les deux thèmes sans erreur de
binding, un nom pour chaque contrôle qui reçoit le focus, le changement de langue avec la fenêtre
ouverte, le focus sur le champ à corriger, le bouton sûr et le nom des confirmations, la fenêtre des
détails d'une erreur, les barres du bas visibles avec la fenêtre à sa taille minimale, l'attente
dans le panneau d'état et les calendriers et menus de Fluent aux couleurs des thèmes. Deux autres
tests vérifient que les thèmes ont les couleurs de WPF et que chaque texte du XAML existe dans les
quatre langues. Les captures se génèrent avec les mêmes options, y compris sur un ordinateur sans
écran :

```bash
dotnet run --project src/UI.Avalonia -c Release -- --capture-ui --capture-tab dashboard \
  --capture-output ui-dashboard.png --ui-language it-IT
```

Dans le laboratoire, `packaging/linux/lab/run_ui.sh` essaie la vraie fenêtre sur X11 avec AT-SPI et
Orca, dans WSL et dans des conteneurs d'Ubuntu 24.04, Debian 13 et Fedora 44 et 45 ; le scénario
`interface` du laboratoire macOS fait de même sur les runners avec l'API d'accessibilité de macOS.
Dans les VM de bureau d'Ubuntu 26.04 et Fedora 44, `packaging/linux/lab/hyperv/Invoke-InterfaceTest.ps1`
utilise l'interface dans la session GNOME de l'enfant comme le ferait un parent, avec la vraie
fenêtre de polkit : il la ferme, puis s'authentifie, active la protection, enregistre une
catégorie et la désactive, sans redemander le mot de passe dans les cinq minutes
d'`auth_admin_keep`.
