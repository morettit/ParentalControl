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

Medición del 2026-12-09.

| Métrica | Resultado |
|---|---:|
| Cobertura de líneas | 79,3 % |
| Cobertura de ramas | 68,5 % |
| Líneas cubiertas | 2453 de 3091 |
| Ramas cubiertas | 736 de 1073 |
| Métodos cubiertos | 379 de 439 (86,3 %) |
| Cobertura de líneas sin código de integración | 86,3 % |
| Cobertura de ramas sin código de integración | 73,6 % |
| Pruebas | 219 funcionales + 11 SAST |

El código de integración excluido, como en SonarCloud y Codecov, es `Program.cs`,
`App.xaml.cs` y `WindowsRegistration.cs`.

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 67,8 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 97,6 % |
| ParentalControl.Tracking | 89,9 % |
| ParentalControl.UI.WPF | 76,0 % |

| Componente | Cobertura de líneas |
|---|---:|
| SQLiteTrackingStore | 98,6 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,0 % |
| HostsBlocker | 97,0 % |
| DnsMessage | 93,2 % |
| TrackingWorker | 75,9 % |

El objetivo del 80 % se alcanza en las líneas del código comprobable, aún no en las ramas.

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
