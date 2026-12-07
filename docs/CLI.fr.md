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

`--block-now` charge les listes et met à jour hosts.
`--unblock-now` supprime uniquement les entrées gérées.

## Tâche et service

La tâche démarre au boot avec SYSTEM.
Les commandes service installent ou suppriment le service Windows.

## Base de données

`--integrity-check`, `--backup-db`, `--repair-db` et `--reset-db --yes` utilisent le service
SQLite partagé avec l'interface.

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
