# Revue Security et SAST

**Langues :** [English](SECURITY-REVIEW.en.md) | [Español](SECURITY-REVIEW.es.md) | Français | [Italiano](SECURITY-REVIEW.md)

## Périmètre

La revue SAST évalue uniquement le code source de production. Les projets de test et fixtures
sous `src/Tests/` sont exclus des résultats et de la severité.

## Résultats

| # | Sévérité | Fichier | Lignes | Vulnérabilité | Confiance |
|---|----------|---------|--------|---------------|-----------|
| 1 | 🟠 HAUTE | src/Windows/WindowsRegistration.cs | 18-21, 62-67, 174-217 | Le binaire pouvait démarrer comme SYSTEM depuis un répertoire modifiable par l'utilisateur. | 8/10 |
| 2 | 🟡 MOYENNE | src/Tracking/TrackingWorker.cs | 288-312, 206-285 | Les réponses DNS UDP/TCP n'étaient pas corrélées à l'identifiant/question ni validées avant l'envoi. | 9/10 |

## Corrections appliquées

1. L'installation copie l'application dans `C:\Program Files\ParentalControl` avant l'enregistrement.
2. Le transfert UDP utilise une socket connectée par requête et valide l'identifiant/la question.
   Une réponse invalide retourne SERVFAIL.
3. Le transfert TCP valide la réponse upstream avant de la retourner.
4. Les tests DNS couvrent les identifiants correspondants/divergents, les questions divergentes
   et SERVFAIL. Les tests ne remplacent pas une revue SAST.

## Recommandations résiduelles

- Exécuter uniquement depuis un dossier protégé contre les modifications standard.
- Préférer DNS-over-TLS ou DNS-over-HTTPS.
- Bloquer les DoH publics directs et le fallback UDP/53.
- Répéter la revue après toute modification de l'installer ou du listener DNS.
