# Informe de pruebas y cobertura

**Idiomas:** [English](README.coverage.en.md) | Español | [Français](README.coverage.fr.md) | [Italiano](README.coverage.md)

## Índice

- [Alcance](#alcance)
- [Resultado mínimo aceptable](#resultado-mínimo-aceptable)
- [Base actual](#base-actual)
- [Informes](#informes)
- [Comandos de cobertura](#comandos-de-cobertura)

## Alcance

La cobertura mide únicamente el código fuente de producción. Los archivos bajo
`src/Tests/`, `src/Tests.Windows/`, `src/Tests.Avalonia/` y `src/Tests.SAST/` quedan excluidos del SAST y de la evaluación de cobertura.

## Resultado mínimo aceptable

La solución se considera correctamente probada únicamente con al menos:

- 80 % de cobertura de líneas;
- 80 % de cobertura de ramas;
- 100 % de las ramas DNS sensibles a transacción/pregunta;
- ninguna prueba crítica fallida.

El objetivo del 80 % se aplica al código de producción, no al número de pruebas.

## Base actual

Medición del 2026-12-20.

| Métrica | Resultado |
|---|---:|
| Cobertura de líneas | 86,0 % |
| Cobertura de ramas | 77,5 % |
| Líneas cubiertas | 5493 de 6386 |
| Ramas cubiertas | 1972 de 2544 |
| Métodos cubiertos | 1004 de 1098 (91,4 %) |
| Cobertura de líneas sin código de integración | 93,5 % |
| Cobertura de ramas sin código de integración | 84,6 % |
| Pruebas | 379 portables (3 solo para Linux y macOS) + 84 de Windows + 12 SAST |

El código de integración excluido, como en SonarCloud y Codecov, es `Program.cs`
de la CLI y del launcher, `App.xaml.cs`, `MainWindow.xaml.cs`, la carpeta `src/UI.WPF/Desktop/` y
`WindowsRegistration.cs`; para Linux, `LinuxRegistration.cs`, `LogindUserSessions.cs` y
`UnixUserNames.cs`; para macOS, `MacRegistration.cs` y `MacConsoleSessions.cs`. Conectan los
comandos con las herramientas del sistema y llaman a libsystemd, a la biblioteca C y al framework
System Configuration.
Para la interfaz Avalonia de Linux y macOS se excluyen `Program.cs`, `App.axaml.cs`,
`MainWindow.axaml.cs`, `Capture.cs` y la carpeta `src/UI.Avalonia/Desktop/`, como sus
equivalentes WPF, junto con el XAML que Avalonia compila.
SonarCloud también recibe los informes de las pruebas portables ejecutadas en Linux y macOS: el
código que solo se ejecuta en esos sistemas cuenta como cubierto, como en Codecov, que recibe un
informe por sistema.
Los adaptadores de la interfaz solo conectan ventanas, diálogos y procesos de Windows: la lógica
está en `MainViewModel` y en sus clases auxiliares, verificadas por las pruebas. Con solo las
exclusiones anteriores (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`) la cobertura es
del 89,8 % de las líneas y del 80,5 % de las ramas. Sin su `Program.cs`, el launcher de la
release Full está cubierto al 93,4 %.

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 81,6 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Launcher | 60,0 % |
| ParentalControl.Management | 94,4 % |
| ParentalControl.Tracking | 92,7 % |
| ParentalControl.UI.Core | 96,9 % |
| ParentalControl.UI.WPF | 16,0 % |

`ParentalControl.UI.WPF` contiene ahora solo la conexión con WPF (ventanas, diálogos,
convertidores), en gran parte excluida de la cobertura: el view model y la lógica de la interfaz
están en `ParentalControl.UI.Core`.

| Componente | Cobertura de líneas |
|---|---:|
| MainViewModel | 98,8 % |
| SQLiteTrackingStore | 98,8 % |
| SQLiteRecoveryService | 95,4 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,1 % |
| HostsBlocker | 98,5 % |
| DnsMessage | 93,4 % |
| TrackingWorker | 84,2 % |

El objetivo del 80 % se alcanza en las líneas en todo el código de producción y, excluyendo el
código de integración, también en las ramas; en todo el código las ramas quedan en el 77,5 %.

## Informes

- [Informe HTML](coverage/index.html)
- [Cobertura XML](coverage/Cobertura.xml)
- [Resumen de texto](coverage/Summary.txt)

## Comandos de cobertura

```powershell
dotnet test ParentalControl.slnx -c Release `
  --collect:"XPlat Code Coverage" `
  --results-directory TestResults

reportgenerator `
  -reports:"TestResults/**/coverage.cobertura.xml" `
  -targetdir:"docs/coverage" `
  -reporttypes:"Cobertura;Html;TextSummary"
```

Revisión de seguridad: [SECURITY-REVIEW.es.md](SECURITY-REVIEW.es.md)
