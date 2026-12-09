# Revisión Security y SAST

**Idiomas:** [English](SECURITY-REVIEW.en.md) | Español | [Français](SECURITY-REVIEW.fr.md) | [Italiano](SECURITY-REVIEW.md)

## Alcance

La revisión SAST evalúa únicamente el código fuente de producción. Los proyectos y fixtures de
prueba bajo `src/Tests/` quedan excluidos de hallazgos y severidad.

## Hallazgos

| # | Severidad | Archivo | Líneas | Vulnerabilidad | Confianza |
|---|-----------|---------|--------|----------------|-----------|
| 1 | 🟠 ALTA | src/Windows/WindowsRegistration.cs | 18-21, 62-67, 174-217 | El ejecutable podía iniciar como SYSTEM desde una carpeta modificable por el usuario. | 8/10 |
| 2 | 🟡 MEDIA | src/Tracking/TrackingWorker.cs | 288-312, 206-285 | Las respuestas DNS UDP/TCP no se correlacionaban con el ID/pregunta ni se validaban antes del reenvío. | 9/10 |
| 3 | 🟠 ALTA | src/Management/TaskSchedulerService.cs | 33-116 | La UI creaba la tarea SYSTEM directamente con `schtasks`, apuntando al ejecutable de la carpeta de inicio (o a la propia UI) y eludiendo el despliegue protegido del hallazgo 1. | 8/10 |
| 4 | 🟡 MEDIA | src/Windows/ProcessRunner.cs, src/Management/SystemTools.cs | 20-48, 7-21 | `netsh`, `sc`, `schtasks`, `powershell`, `icacls` e `ipconfig` se iniciaban por nombre: Windows también busca en la carpeta de la aplicación y en la de trabajo (CWE-427), así que una ejecución elevada desde una carpeta de descargas podía iniciar un binario malicioso. | 7/10 |
| 5 | 🟡 MEDIA | src/Tracking/TrackingWorker.cs | 90-107, 308-560 | Denegación de servicio del proxy DNS local: un cliente TCP que cerraba a mitad de mensaje provocaba un bucle infinito de CPU; las consultas UDP se atendían de una en una sin timeout hacia el upstream, así que una sola respuesta perdida bloqueaba todas las resoluciones del PC. | 9/10 |
| 6 | 🟢 BAJA | src/UI.WPF/MainViewModel.cs | 957-966 | La exportación CSV escribía nombres de dominio procedentes de consultas DNS sin neutralizar fórmulas de hojas de cálculo (CSV injection, CWE-1236). | 8/10 |
| 7 | 🟢 BAJA | src/Windows/FirewallBlocker.cs | 13-43 | Los nombres de reglas leídos del archivo de estado heredado en ProgramData llegaban a `netsh` sin filtrar comillas (argument injection). | 6/10 |

## Correcciones aplicadas

1. La instalación copia la aplicación a `C:\Program Files\ParentalControl` antes del registro.
2. El reenvío UDP usa una socket conectada por consulta y valida ID/pregunta.
   Una respuesta inválida devuelve SERVFAIL.
3. El reenvío TCP valida la respuesta upstream antes de entregarla al cliente.
4. Las pruebas DNS cubren IDs coincidentes/divergentes, preguntas divergentes y SERVFAIL.
   Las pruebas no sustituyen una revisión SAST.
5. La UI instala y elimina la tarea ejecutando `ParentalControl.exe --install-task` y
   `--uninstall-task` con elevación UAC: el despliegue protegido siempre se aplica y la UI nunca
   programa su propio ejecutable.
6. Las herramientas del sistema se inician siempre desde `%SystemRoot%\System32` mediante
   `SystemTools.Resolve`; la salida estándar y de error se leen en paralelo.
7. Las lecturas TCP usan `ReceiveExactlyAsync` y un timeout por conexión; cada consulta UDP se
   gestiona de forma independiente con un timeout hacia el upstream que devuelve SERVFAIL; los
   errores inesperados ya no detienen el listener.
8. Los valores CSV que empiezan por `=`, `+`, `-`, `@`, tabulación o retorno de carro se
   preceden de `'`.
9. Solo los nombres de regla con el prefijo de la aplicación y sin comillas llegan a `netsh`.

## Recomendaciones residuales

- Ejecutar solo desde una carpeta protegida contra usuarios estándar.
- Preferir DNS-over-TLS o DNS-over-HTTPS.
- Bloquear DoH públicos directos y fallback UDP/53.
- Repetir la revisión tras modificar el instalador o listener DNS.
