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

Medición del 2026-12-10.

| Métrica | Resultado |
|---|---:|
| Cobertura de líneas | 81,0 % |
| Cobertura de ramas | 68,9 % |
| Líneas cubiertas | 2683 de 3311 |
| Ramas cubiertas | 780 de 1131 |
| Métodos cubiertos | 405 de 467 (86,7 %) |
| Cobertura de líneas sin código de integración | 87,0 % |
| Cobertura de ramas sin código de integración | 73,3 % |
| Pruebas | 231 funcionales + 11 SAST |

El código de integración excluido, como en SonarCloud y Codecov, es `Program.cs`,
`App.xaml.cs` y `WindowsRegistration.cs`.

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 74,7 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 97,8 % |
| ParentalControl.Tracking | 90,2 % |
| ParentalControl.UI.WPF | 76,1 % |

| Componente | Cobertura de líneas |
|---|---:|
| SQLiteTrackingStore | 98,6 % |
| SQLiteRecoveryService | 95,3 % |
| BlocklistComposer | 100,0 % |
| CategoryListDownloader | 99,0 % |
| HostsBlocker | 97,1 % |
| DnsMessage | 93,2 % |
| TrackingWorker | 79,1 % |

El objetivo del 80 % se alcanza en las líneas, ahora también en todo el código de producción; aún no en las ramas.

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
