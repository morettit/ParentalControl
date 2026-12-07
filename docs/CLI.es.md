# CLI

**Idiomas:** [English](CLI.en.md) | Español | [Français](CLI.fr.md) | [Italiano](CLI.md)

## Índice

- [Descripción general](#descripción-general)
- [Comandos](#comandos)
- [Protección](#protección)
- [Tarea y servicio](#tarea-y-servicio)
- [Base de datos](#base-de-datos)
- [Salida y códigos](#salida-y-códigos)
- [Ejemplos](#ejemplos)

## Descripción general

La CLI usa el mismo núcleo que el paquete completo con UI WPF.

## Comandos

| Comando | Descripción | Privilegio |
|---|---|---|
| `--help` | Muestra ayuda | Ninguno |
| `--status` | Muestra estado | Ninguno |
| `--block-now` | Aplica blocklists | Administrador |
| `--unblock-now` | Elimina bloqueos | Administrador |
| `--integrity-check` | Verifica SQLite | Ninguno |
| `--backup-db` | Crea backup SQLite | Ninguno |
| `--repair-db` | Repara o restaura SQLite | Ninguno |
| `--reset-db --yes` | Recrea SQLite | Ninguno |
| `--install-task` | Crea tarea de inicio | Administrador |
| `--uninstall-task` | Elimina tarea | Administrador |
| `--install-service` | Instala servicio | Administrador |
| `--uninstall-service` | Elimina servicio | Administrador |

## Protección

`--block-now` carga listas y actualiza hosts.
`--unblock-now` elimina solo entradas gestionadas.

## Tarea y servicio

La tarea inicia como SYSTEM.
Los comandos de servicio instalan o eliminan el servicio Windows.

## Base de datos

`--integrity-check`, `--backup-db`, `--repair-db` y `--reset-db --yes` usan el servicio
SQLite compartido con la UI.

## Salida y códigos

- `0` éxito;
- `1` operación fallida;
- `2` confirmación o entrada inválida;
- `5` privilegio administrador requerido.

## Ejemplos

```powershell
.\ParentalControl.exe --status
.\ParentalControl.exe --integrity-check
.\ParentalControl.exe --backup-db
.\ParentalControl.exe --install-task
.\ParentalControl.exe --reset-db --yes
```
