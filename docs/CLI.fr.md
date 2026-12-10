# CLI

**Langues :** [English](CLI.en.md) | [Español](CLI.es.md) | Français | [Italiano](CLI.md)

## Sommaire

- [Vue d'ensemble](#vue-densemble)
- [Commandes](#commandes)
- [Protection](#protection)
- [Tâche et service](#tache-et-service)
- [Base de données](#base-de-données)
- [Sortie et codes](#sortie-et-codes)
- [Exemples](#exemples)

## Vue d'ensemble

La CLI utilise le même noyau que l'interface WPF complète.

## Commandes

| Commande | Description | Privilège |
|---|---|---|
| `--help` | Affiche l'aide | Aucun |
| `--status` | Affiche l'état | Aucun |
| `--block-now` | Applique les listes | Administrateur |
| `--unblock-now` | Supprime les blocages | Administrateur |
| `--integrity-check` | Vérifie SQLite | Aucun |
| `--backup-db` | Sauvegarde SQLite | Aucun |
| `--repair-db` | Répare ou restaure SQLite | Aucun |
| `--reset-db --yes` | Recrée SQLite | Aucun |
| `--install-task` | Crée la tâche au démarrage | Administrateur |
| `--uninstall-task` | Supprime la tâche | Administrateur |
| `--install-service` | Installe le service | Administrateur |
| `--uninstall-service` | Supprime le service | Administrateur |

## Protection

`--block-now` charge les listes, met à jour hosts et affiche le nombre de domaines bloqués. Une
source impossible à télécharger et sans copie en cache est ignorée : les autres catégories sont
quand même appliquées. Sans élévation, la commande se termine avec le code `5`.
`--unblock-now` supprime uniquement les entrées gérées.

La CLI lit `appsettings.json` à côté de l'exécutable ; les clés absentes conservent les valeurs
par défaut intégrées à l'exécutable.

## Tâche et service

La tâche démarre au boot avec SYSTEM.
Les commandes service installent ou suppriment le service Windows.
Les deux commandes d'installation copient d'abord l'application dans
`C:\Program Files\ParentalControl`. L'interface active la protection en exécutant
`--install-task` et la désactive avec `--uninstall-service` si elle est installée comme service,
sinon avec `--uninstall-task`, toujours avec une demande d'élévation UAC.

La tâche et le service relisent `C:\Program Files\ParentalControl\appsettings.json` quelques
secondes après chaque enregistrement : inutile de les réinstaller ou de les redémarrer, sauf pour
modifier `Tracking.DnsPort`. Une réinstallation met à jour l'application mais conserve le fichier
de paramètres existant.

À côté du fichier des paramètres, la tâche ou le service écrivent `status.json` : quand ils ont lu
les paramètres, quand ils ont fini de les appliquer, quand ils ont mis à jour les listes et combien
de domaines ils bloquent. L'interface l'utilise pour confirmer qu'un enregistrement est en vigueur.
Le fichier est purement informatif : une erreur d'écriture n'arrête pas la protection et les
réinstallations ne le copient pas.

## Base de données

`--integrity-check`, `--backup-db`, `--repair-db` et `--reset-db --yes` utilisent le service
SQLite partagé avec l'interface. `--repair-db` essaie la sauvegarde la plus récente qui passe le
contrôle d'intégrité (puis les plus anciennes si elle est endommagée), recrée une base vide si
aucune n'est valide et affiche la récupération appliquée.

Si la base est utilisée ou inaccessible (par exemple pendant l'exécution du service), la commande
écrit la raison sur stderr et se termine avec le code `1` sans s'interrompre sur une exception.

## Sortie et codes

- `0` succès;
- `1` opération échouée;
- `2` confirmation ou entrée invalide;
- `5` privilège administrateur requis.

## Exemples

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
