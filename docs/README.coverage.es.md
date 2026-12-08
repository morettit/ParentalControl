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

Medición del 2026-12-08.

| Métrica | Resultado |
|---|---:|
| Cobertura de líneas | 66,97 % |
| Cobertura de ramas | 57,90 % |
| Líneas cubiertas | 1677 de 2504 |
| Ramas cubiertas | 425 de 734 |
| Métodos cubiertos | Cobertura actualizado |
| Pruebas | 151 funcionales + 11 SAST |

| Assembly | Cobertura de líneas |
|---|---:|
| ParentalControl | 39,0 % |
| ParentalControl.Configuration | 100,0 % |
| ParentalControl.Management | 76,5 % |
| ParentalControl.Tracking | 83,0 % |
| ParentalControl.UI.WPF | 71,2 % |

| Componente | Cobertura de líneas |
|---|---:|
| SQLiteTrackingStore | 100,0 % |
| TrackingRecord | 100,0 % |
| CategoryListDownloader | 98,1 % |
| HostsBlocker | 81,0 % |
| TrackingWorker | 88,2 % |

La base sigue por debajo del objetivo del 80 %.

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
