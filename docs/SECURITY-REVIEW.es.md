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

## Correcciones aplicadas

1. La instalación copia la aplicación a `C:\Program Files\ParentalControl` antes del registro.
2. El reenvío UDP usa una socket conectada por consulta y valida ID/pregunta.
   Una respuesta inválida devuelve SERVFAIL.
3. El reenvío TCP valida la respuesta upstream antes de entregarla al cliente.
4. Las pruebas DNS cubren IDs coincidentes/divergentes, preguntas divergentes y SERVFAIL.
   Las pruebas no sustituyen una revisión SAST.

## Recomendaciones residuales

- Ejecutar solo desde una carpeta protegida contra usuarios estándar.
- Preferir DNS-over-TLS o DNS-over-HTTPS.
- Bloquear DoH públicos directos y fallback UDP/53.
- Repetir la revisión tras modificar el instalador o listener DNS.
