# CLI

**Langues :** [English](CLI.en.md) | [Español](CLI.es.md) | Français | [Italiano](CLI.md)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Commandes](#commandes)
- [Protection](#protection)
- [Tâche et service](#tâche-et-service)
- [Base de données](#base-de-données)
- [Enregistrer les paramètres](#enregistrer-les-paramètres)
- [Linux](#linux)
- [macOS (préversion)](#macos-préversion)
- [Sortie et codes](#sortie-et-codes)
- [Exemples](#exemples)

## Vue d'ensemble

La CLI utilise le même noyau que l'interface WPF complète. Elle fonctionne aussi
sous [Linux](#linux) et, en préversion, sous [macOS](#macos-préversion).

## Commandes

| Commande | Description | Privilège |
|---|---|---|
| `--help` | Affiche l'aide | Aucun |
| `--status` | Affiche l'état | Aucun |
| `--block-now` | Applique les listes | Administrateur |
| `--unblock-now` | Supprime les blocages | Administrateur |
| `--integrity-check` | Vérifie l'intégrité de la base | Aucun |
| `--backup-db` | Crée une sauvegarde de la base | Administrateur |
| `--repair-db` | Répare la base ou la restaure depuis une sauvegarde | Administrateur |
| `--reset-db --yes` | Vide l'historique en recréant la base | Administrateur |
| `--save-settings <file> --expected-sha256 <hash>` | Remplace les paramètres par un fichier vérifié | Administrateur |
| `--install-task` | Crée la tâche au démarrage | Administrateur |
| `--uninstall-task` | Supprime la tâche et annule les stratégies des navigateurs | Administrateur |
| `--install-service` | Installe le service | Administrateur |
| `--uninstall-service` | Supprime le service et annule les stratégies des navigateurs | Administrateur |

## Protection

`--block-now` charge les listes, met à jour hosts et affiche le nombre de domaines bloqués. Une
source impossible à télécharger et sans copie en cache est ignorée : les autres catégories sont
quand même appliquées. Avec des comptes exemptés du filtre, le fichier hosts ne reçoit que les
catégories bloquées pour tous et, s'il n'y en a aucune, les entrées gérées sont retirées : le
fichier hosts s'applique à tous les comptes, tandis que la protection installée bloque les autres
catégories ([utilisateurs filtrés](../README.fr.md#utilisateurs-filtrés)). Sans élévation, la
commande se termine avec le code `5`.
`--unblock-now` supprime uniquement les entrées gérées.

La CLI lit `appsettings.json` à côté de l'exécutable ; les clés absentes conservent les valeurs
par défaut intégrées à l'exécutable.

## Tâche et service

La tâche démarre au boot avec SYSTEM.
Les commandes service installent ou suppriment le service Windows.
Les deux commandes d'installation copient d'abord l'application dans
`C:\Program Files\ParentalControl`. Depuis une compilation en plusieurs fichiers, elles copient
le dossier de l'exécutable, sans les fichiers que la protection écrit pendant son exécution.
Depuis les exécutables en un seul fichier d'une [release](../README.fr.md#téléchargement), elles
copient seulement l'exécutable, installé sous le nom `ParentalControl.exe`, et les fichiers de la
release placés à côté : l'interface, les textes et un `appsettings.json` avec la section
`ParentalControl`. Les autres fichiers du même dossier, par exemple Téléchargements, restent où
ils sont. L'interface active la protection en exécutant
`--install-task` et la désactive avec `--uninstall-service` si elle est installée comme service,
sinon avec `--uninstall-task`, toujours avec une demande d'élévation UAC.

Les commandes de suppression attendent la fin de la protection, rétablissent le DNS des cartes
réseau, suppriment les règles du pare-feu et annulent les stratégies des navigateurs définies dans
les comptes filtrés, en rétablissant les valeurs et autorisations précédentes
([DNS chiffré et VPN](../README.fr.md#dns-chiffré-et-vpn)) : le profil d'un compte non connecté est
chargé le temps du nettoyage. Elles affichent le nombre de comptes nettoyés et listent par SID ceux
dont le profil n'a pas pu être modifié : leurs stratégies restent sous
`HKEY_USERS\<SID>\Software\Policies` et dans `browser-policies.json`, afin qu'une suppression
ultérieure puisse réessayer.

La tâche et le service relisent `C:\Program Files\ParentalControl\appsettings.json` quelques
secondes après chaque enregistrement : inutile de les réinstaller ou de les redémarrer, sauf pour
modifier `Tracking.DnsPort`. Une réinstallation met à jour l'application mais conserve le fichier
de paramètres existant : pour passer à une nouvelle version, on supprime la protection puis on
l'installe avec le nouvel exécutable, ou on la désactive et la réactive depuis la nouvelle
interface.

À côté du fichier des paramètres, la tâche ou le service écrivent `status.json` : quand ils ont lu
les paramètres, quand ils ont fini de les appliquer, quand ils ont mis à jour les listes, combien
de domaines ils bloquent et dans quels comptes les stratégies des navigateurs sont en vigueur.
L'interface l'utilise pour confirmer qu'un enregistrement est en vigueur. Le fichier est purement
informatif : une erreur d'écriture n'arrête pas la protection et les réinstallations ne le copient
pas. Dans le même dossier, `browser-policies.json` note ce que la protection a modifié dans les
profils des comptes, pour pouvoir l'annuler ; les réinstallations conservent aussi ce fichier.

## Base de données

Les commandes agissent sur la base indiquée par `Tracking.DatabasePath` dans le `appsettings.json`
situé à côté de l'exécutable ; leur fonctionnement est décrit dans
[Database.fr.md](Database.fr.md#maintenance).

- `--integrity-check` exécute `PRAGMA integrity_check` en lecture seule et affiche
  `Database integrity: OK` (code `0`) ou `Database integrity: INVALID` (code `1`). Si la base
  n'existe pas, elle est créée vide.
- `--backup-db` crée une copie cohérente avec `SqliteConnection.BackupDatabase` dans
  `Tracking.BackupDirectory`, conserve les `Tracking.BackupCount` sauvegardes les plus récentes et
  affiche le chemin de la copie.
- `--repair-db` crée la base si elle manque ; si elle est intègre, applique seulement les
  migrations manquantes ; si elle est endommagée, restaure la sauvegarde intègre la plus récente,
  en essayant les précédentes si besoin, ou à défaut la recrée vide. Affiche la récupération
  appliquée.
- `--reset-db --yes` crée une sauvegarde si la base est intègre, puis supprime la base, `-wal` et
  `-shm` et la recrée vide. Sans `--yes`, se termine avec le code `2` sans rien toucher.

Avec les chemins par défaut, les fichiers de la base appartiennent à la protection (SYSTEM) : la
rotation des sauvegardes, les migrations ainsi que la restauration, la recréation ou l'effacement
de la base demandent un terminal élevé. Vérification, sauvegarde et réparation d'une base intègre
fonctionnent aussi pendant que la protection s'exécute ; restauration et effacement échouent en
revanche tant que la protection garde la base ouverte. En cas d'erreur (base utilisée ou
autorisations insuffisantes), la commande écrit la raison sur stderr, suggère d'arrêter le service
ou la tâche et de réessayer depuis un terminal élevé, et se termine avec le code `1` sans
s'interrompre sur une exception.

## Enregistrer les paramètres

`--save-settings <file> --expected-sha256 <hash>` remplace les paramètres lus par la CLI par le
contenu de `<file>`. Elle sert aux interfaces qui ne peuvent pas écrire les paramètres installés :
sur Linux et macOS ils appartiennent à root, et l'interface lancera la CLI en demandant le mot de
passe d'un administrateur. Avant d'écrire, la commande :

1. se termine avec le code `5` sans privilèges d'administrateur (root sur Linux et macOS) ;
2. refuse un lien symbolique et un fichier de plus de 1 Mio ;
3. vérifie que le fichier est un JSON valide, avec l'objet `ParentalControl` et des valeurs des
   types attendus, tels que la protection les lit : sinon elle se termine avec le code `2` ;
4. compare le SHA-256 des paramètres actuels avec `<hash>`, vide si le fichier n'existe pas : s'ils
   ont changé après leur lecture par l'interface, elle se termine avec le code `3` et n'écrit rien.

Elle enregistre ensuite comme l'interface : une copie de sauvegarde datée (les dix plus récentes
sont conservées) et le remplacement atomique du fichier, lisible par tous les utilisateurs (`0644`)
sur Linux et macOS. Les messages ne citent jamais le contenu du fichier reçu. La protection en
cours d'exécution applique les nouveaux paramètres en quelques secondes.

## Linux

Depuis la version 2.1.0, chaque [release](../README.fr.md#téléchargement) publie la CLI pour
Ubuntu 22.04 et suivantes, Debian 13 et Fedora 43 et suivantes, en x64 et arm64. Les fichiers de la 2.1.0 :

| Contenu | x64 | arm64 |
|---|---|---|
| Archive avec l'exécutable, la bibliothèque SQLite, les paramètres et la licence | [`ParentalControl-CLI-v2.1.0-linux-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-x64.tar.gz) | [`ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-linux-arm64.tar.gz) |
| Paquet pour Ubuntu et Debian | [`parentalcontrol-cli_2.1.0-1_amd64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_amd64.deb) | [`parentalcontrol-cli_2.1.0-1_arm64.deb`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli_2.1.0-1_arm64.deb) |
| Paquet pour Fedora | [`parentalcontrol-cli-2.1.0-1.x86_64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.x86_64.rpm) | [`parentalcontrol-cli-2.1.0-1.aarch64.rpm`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/parentalcontrol-cli-2.1.0-1.aarch64.rpm) |

Le paquet installe le programme dans `/opt/parentalcontrol`, la commande `parentalcontrol`,
l'unité systemd et les paramètres dans `/etc/parentalcontrol/appsettings.json`, mais n'active pas
la protection : comme sous Windows, ce sont les parents qui l'activent.

```bash
sudo apt install ./parentalcontrol-cli_2.1.0-1_amd64.deb    # Ubuntu et Debian
sudo dnf install ./parentalcontrol-cli-2.1.0-1.x86_64.rpm   # Fedora
sudo parentalcontrol --install-service
```

Les paquets ne sont pas signés : on les vérifie avec
[`SHA256SUMS-v2.1.0.txt`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/SHA256SUMS-v2.1.0.txt)
et avec les attestations de la release ([Téléchargement](../README.fr.md#téléchargement)). Fedora 45, qui contrôle les signatures
des paquets RPM, les installe avec `dnf` en avertissant qu'il a sauté les contrôles OpenPGP, alors
que `rpm -i` les refuse.

Depuis l'archive, extraite sans privilèges :

```bash
tar -xzf ParentalControl-CLI-v2.1.0-linux-x64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-linux-x64/ParentalControl --install-service
```

`--install-service`, comme `--install-task`, qui fait la même chose sous Linux :

1. copie le programme dans `/opt/parentalcontrol`, où seul root peut écrire, et les paramètres
   dans `/etc/parentalcontrol` s'ils manquent, lisibles par tous (`0644`) ; installé depuis
   l'archive, il ajoute la commande `parentalcontrol` dans `/usr/local/bin` ;
2. enregistre et démarre l'unité `parentalcontrol.service`, qui démarre avec l'ordinateur et
   redémarre si elle s'arrête ;
3. charge la table `inet parentalcontrol` de nftables : les requêtes DNS (port 53) de tous les
   comptes sauf root vont au filtre, à l'écoute sur `127.0.0.1:5300` (`Tracking.DnsPort`), et le
   DNS sur TLS (port 853) est refusé ; le service recharge la table à chaque démarrage ;
4. désactive le DNS sécurisé des navigateurs avec leurs stratégies système : Chrome, Chromium,
   aussi en snap, Edge, Brave, Vivaldi et Firefox, aussi en Flatpak ; Opera et les navigateurs
   Chromium de Flatpak n'ont pas ces stratégies, et `status.json` les liste ;
5. vérifie que le filtre répond dans les 30 secondes ; sinon il se termine avec le code `1` et
   indique le journal à consulter.

`--uninstall-service` (ou `--uninstall-task`) arrête et désactive l'unité et retire la table de
nftables, les stratégies des navigateurs et les lignes de `/etc/hosts` : le programme, la
commande, les paramètres et l'historique restent. La suppression du paquet exécute d'abord
`--uninstall-service` : `sudo apt remove parentalcontrol-cli` garde les paramètres et
l'historique, `sudo apt purge parentalcontrol-cli` les supprime avec les listes téléchargées et
`sudo dnf remove parentalcontrol-cli` garde l'historique et met de côté les paramètres modifiés
dans `appsettings.json.rpmsave`. Une mise à jour du paquet garde les paramètres et redémarre la
protection active avec le nouveau programme.

| Quoi | Où |
|---|---|
| Programme | `/opt/parentalcontrol/ParentalControl` |
| Paramètres | `/etc/parentalcontrol/appsettings.json` |
| État, historique et sauvegardes | `/var/lib/parentalcontrol` |
| Listes téléchargées | `/var/cache/parentalcontrol/lists` |
| Journal | `journalctl -u parentalcontrol.service` |

Les autres commandes fonctionnent comme sous Windows, avec `sudo` à la place d'un terminal
administrateur : l'historique et les paramètres appartiennent à root. `--repair-db` et
`--reset-db` arrêtent la protection le temps de l'opération puis la redémarrent.

PowerShell 7 produit les mêmes fichiers en local : le script télécharge nfpm, vérifie son SHA-256
et les écrit dans `release/linux-x64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime linux-x64   # ou linux-arm64
```

## macOS (préversion)

Depuis la version 2.1.0, chaque [release](../README.fr.md#téléchargement) publie en préversion la
CLI pour macOS 15 et suivants, sur les Mac Apple silicon (arm64) et Intel (x64) : l'archive avec
l'exécutable, la bibliothèque SQLite, les paramètres et la licence, pour la 2.1.0
[`ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz)
pour les Mac Apple silicon et
[`ParentalControl-CLI-v2.1.0-macos-x64.tar.gz`](https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-x64.tar.gz)
pour les Mac Intel. Le programme et la bibliothèque ont une signature ad
hoc, sans certificat, comme Apple silicon l'exige de tout programme, mais Apple ne les a pas
notariés : une archive téléchargée avec un navigateur est mise en quarantaine et macOS peut bloquer
le programme qui en est extrait. Une archive téléchargée avec `curl` n'est pas en quarantaine :

```bash
curl -LO https://github.com/morettit/ParentalControl/releases/download/v2.1.0/ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
tar -xzf ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz
sudo ./ParentalControl-CLI-v2.1.0-macos-arm64/ParentalControl --install-service
```

Téléchargée avec un navigateur, l'archive doit d'abord sortir de la quarantaine :
`xattr -d com.apple.quarantine ParentalControl-CLI-v2.1.0-macos-arm64.tar.gz`. C'est une
préversion : les tests automatiques tournent sur les Mac virtuels de GitHub avec macOS 15 et 26,
sur les Mac Intel à chaque modification et sur les Mac Apple silicon chaque nuit et à chaque
release, pas encore sur un vrai Mac ; si vous l'essayez, racontez comment cela s'est
passé avec le formulaire
[Essai sur macOS](https://github.com/morettit/ParentalControl/issues/new?template=macos.yml).

`--install-service`, comme `--install-task`, qui fait la même chose sous macOS :

1. copie le programme et la bibliothèque SQLite dans `/Library/Application Support/ParentalControl`,
   où seul root peut écrire, et les paramètres s'ils manquent, lisibles par tous (`0644`) ; ajoute
   la commande `parentalcontrol` dans `/usr/local/bin` ;
2. enregistre et démarre le daemon launchd `io.github.morettit.parentalcontrol`, qui démarre avec
   l'ordinateur et redémarre s'il s'arrête ;
3. note les serveurs DNS de chaque service réseau, y compris les services désactivés, et les
   remplace par `127.0.0.1` : le filtre écoute sur le port 53 (`Tracking.DnsPort`), le seul que
   macOS sait utiliser ; le daemon vérifie de nouveau chaque minute, pour les services ajoutés
   ensuite, comme un iPhone ou un adaptateur USB, et pour ceux modifiés à la main. Contrairement à
   Linux, le DNS sur TLS n'est pas refusé : la catégorie `bypass` bloque les noms des services
   connus ;
4. désactive le DNS sécurisé de Firefox par ses préférences système et prépare le profil
   `ParentalControl-Browsers.mobileconfig`, qui le désactive dans Chrome, Edge, Chromium, Brave et
   Vivaldi. macOS ne laisse pas un programme installer un profil : un parent l'ouvre avec
   `open "/Library/Application Support/ParentalControl/ParentalControl-Browsers.mobileconfig"` et
   l'approuve une fois dans Réglages Système > Général > Gestion des appareils ; tant qu'il manque,
   `status.json` range ces navigateurs parmi les navigateurs non gérés, avec Opera ;
5. vérifie que le filtre répond dans les 30 secondes ; sinon, il se termine avec le code `1` et
   indique le journal à consulter.

Seul le compte devant l'écran est pris en compte : avec le changement rapide d'utilisateur, les
autres comptes restent connectés en arrière-plan et ne comptent pas, donc `AnySession` fonctionne
comme `ActiveSession`.

`--uninstall-service` (ou `--uninstall-task`) arrête et supprime le daemon, rend à chaque service
réseau ses serveurs DNS, ou ceux du DHCP, rétablit les préférences de Firefox et retire le profil
préparé et les lignes de `/etc/hosts` : le programme, la commande, les paramètres et l'historique
restent. Un profil déjà approuvé reste jusqu'à ce qu'un parent le supprime dans Réglages Système >
Général > Gestion des appareils, comme le rappelle la commande.

| Quoi | Où |
|---|---|
| Programme, paramètres et état | `/Library/Application Support/ParentalControl` |
| Historique et sauvegardes, réservés à root et au groupe admin | `data` et `backups` dans le même dossier |
| Listes téléchargées | `lists` dans le même dossier |
| Daemon | `/Library/LaunchDaemons/io.github.morettit.parentalcontrol.plist` |
| Journal | `/Library/Logs/ParentalControl/service.log`, que le daemon fait tourner lui-même (cinq fichiers de 1 Mo) ; `output.log` garde les erreurs du démarrage |

Les autres commandes fonctionnent comme sous Linux, avec `sudo`. `--repair-db` et `--reset-db`
arrêtent la protection le temps de l'opération puis la redémarrent.

PowerShell 7 produit la même archive en local sur un Mac, car `codesign` signe le programme et la
bibliothèque : le script l'écrit dans `release/osx-arm64/assets`.

```powershell
./scripts/build-release.ps1 -Tag v2.1.0 -Runtime osx-arm64   # ou osx-x64
```

## Sortie et codes

- `0` succès;
- `1` opération échouée;
- `2` confirmation ou entrée invalide;
- `3` paramètres modifiés après leur lecture (`--save-settings`);
- `5` privilège administrateur requis.

## Exemples

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
