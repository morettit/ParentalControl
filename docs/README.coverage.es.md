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
`src/Tests/` quedan excluidos del SAST y de la evaluación de cobertura.

## Resultado mínimo aceptable

La solución se considera correctamente probada únicamente con al menos:

- 80 % de cobertura de líneas;
- 80 % de cobertura de ramas;
- 100 % de las ramas DNS sensibles a transacción/pregunta;
- ninguna prueba crítica fallida.

El objetivo del 80 % se aplica al código de producción, no al número de pruebas.

## Base actual

Medición del 2026-12-11.

| Métrica | Resultado |
|---|---:|
| Cobertura de líneas | 86,1 % |
| Cobertura de ramas | 78,0 % |
| Líneas cubiertas | 4961 de 5760 |
| Ramas cubiertas | 1755 de 2250 |
| Métodos cubiertos | 882 de 956 (92,2 %) |
| Cobertura de líneas sin código de integración | 93,3 % |
| Cobertura de ramas sin código de integración | 83,5 % |
| Pruebas | 369 funcionales + 11 SAST |

El código de integración excluido, como en SonarCloud y Codecov, es `Program.cs`,
`App.xaml.cs`, `MainWindow.xaml.cs`, la carpeta `src/UI.WPF/Desktop/` y `WindowsRegistration.cs`.
Los adaptadores de la interfaz solo conectan ventanas, diálogos y procesos de Windows: la lógica
está en `MainViewModel` y en sus clases auxiliares, verificadas por las pruebas. Con solo las
exclusiones anteriores (`Program.cs`, `App.xaml.cs`, `WindowsRegistration.cs`) la cobertura es
del 90,1 % de las líneas y del 80,4 % de las ramas.

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 79,2 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 99,0 % |
| ParentalControl.Tracking | 91,8 % |
| ParentalControl.UI.WPF | 87,0 % |

| Componente | Cobertura de líneas |
|---|---:|
| MainViewModel | 98,7 % |
| SQLiteTrackingStore | 98,7 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,1 % |
| HostsBlocker | 98,5 % |
| DnsMessage | 93,3 % |
| TrackingWorker | 80,5 % |

El objetivo del 80 % se alcanza en las líneas en todo el código de producción y, excluyendo el
código de integración, también en las ramas; en todo el código las ramas quedan en el 78,0 %.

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
