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
`src/Tests/`, `src/Tests.Windows/` y `src/Tests.SAST/` quedan excluidos del SAST y de la evaluación de cobertura.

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
| Cobertura de líneas | 85,3 % |
| Cobertura de ramas | 77,3 % |
| Líneas cubiertas | 5383 de 6306 |
| Ramas cubiertas | 1937 de 2504 |
| Métodos cubiertos | 973 de 1061 (91,7 %) |
| Cobertura de líneas sin código de integración | 93,7 % |
| Cobertura de ramas sin código de integración | 84,5 % |
| Pruebas | 363 portables (3 solo para Linux y macOS) + 75 de Windows + 12 SAST |

El código de integración excluido, como en SonarCloud y Codecov, es `Program.cs`
de la CLI y del launcher, `App.xaml.cs`, `MainWindow.xaml.cs`, la carpeta `src/UI.WPF/Desktop/` y
`WindowsRegistration.cs`.
Los adaptadores de la interfaz solo conectan ventanas, diálogos y procesos de Windows: la lógica
está en `MainViewModel` y en sus clases auxiliares, verificadas por las pruebas. Con solo las
exclusiones anteriores (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`) la cobertura es
del 90,0 % de las líneas y del 80,6 % de las ramas. Sin su `Program.cs`, el launcher de la
release Full está cubierto al 93,4 %.

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 79,0 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Launcher | 60,0 % |
| ParentalControl.Management | 95,2 % |
| ParentalControl.Tracking | 92,8 % |
| ParentalControl.UI.Core | 96,5 % |
| ParentalControl.UI.WPF | 16,3 % |

`ParentalControl.UI.WPF` contiene ahora solo la conexión con WPF (ventanas, diálogos,
convertidores), en gran parte excluida de la cobertura: el view model y la lógica de la interfaz
están en `ParentalControl.UI.Core`.

| Componente | Cobertura de líneas |
|---|---:|
| MainViewModel | 98,7 % |
| SQLiteTrackingStore | 98,7 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,1 % |
| HostsBlocker | 98,4 % |
| DnsMessage | 93,3 % |
| TrackingWorker | 84,6 % |

El objetivo del 80 % se alcanza en las líneas en todo el código de producción y, excluyendo el
código de integración, también en las ramas; en todo el código las ramas quedan en el 77,3 %.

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
