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
| 3 | 🟠 HAUTE | src/Management/TaskSchedulerService.cs | 33-116 | L'interface créait la tâche SYSTEM directement avec `schtasks`, en pointant vers l'exécutable du dossier de lancement (ou vers l'interface elle-même) et en contournant le déploiement protégé du résultat 1. | 8/10 |
| 4 | 🟡 MOYENNE | src/Windows/ProcessRunner.cs, src/Management/SystemTools.cs | 20-48, 7-21 | `netsh`, `sc`, `schtasks`, `powershell`, `icacls` et `ipconfig` étaient lancés par leur nom : Windows cherche aussi dans le dossier de l'application et le dossier de travail (CWE-427), donc une exécution élevée depuis un dossier de téléchargement pouvait lancer un binaire malveillant. | 7/10 |
| 5 | 🟡 MOYENNE | src/Tracking/TrackingWorker.cs | 90-107, 308-560 | Déni de service du proxy DNS local : un client TCP fermant au milieu d'un message provoquait une boucle CPU infinie ; les requêtes UDP étaient servies une par une sans délai d'attente vers l'amont, donc une seule réponse perdue bloquait toutes les résolutions du PC. | 9/10 |
| 6 | 🟢 FAIBLE | src/UI.WPF/MainViewModel.cs | 957-966 | L'export CSV écrivait des noms de domaine issus des requêtes DNS sans neutraliser les formules des tableurs (CSV injection, CWE-1236). | 8/10 |
| 7 | 🟢 FAIBLE | src/Windows/FirewallBlocker.cs | 13-43 | Les noms de règles lus dans l'ancien fichier d'état sous ProgramData arrivaient à `netsh` sans filtrage des guillemets (argument injection). | 6/10 |

## Corrections appliquées

1. L'installation copie l'application dans `C:\Program Files\ParentalControl` avant l'enregistrement.
2. Le transfert UDP utilise une socket connectée par requête et valide l'identifiant/la question.
   Une réponse invalide retourne SERVFAIL.
3. Le transfert TCP valide la réponse upstream avant de la retourner.
4. Les tests DNS couvrent les identifiants correspondants/divergents, les questions divergentes
   et SERVFAIL. Les tests ne remplacent pas une revue SAST.
5. L'interface installe et supprime la tâche en exécutant `ParentalControl.exe --install-task` et
   `--uninstall-task` avec élévation UAC : le déploiement protégé est toujours appliqué et
   l'interface ne planifie jamais son propre exécutable.
6. Les outils système sont toujours lancés depuis `%SystemRoot%\System32` via
   `SystemTools.Resolve` ; les sorties standard et d'erreur sont lues en parallèle.
7. Les lectures TCP utilisent `ReceiveExactlyAsync` et un délai par connexion ; chaque requête UDP
   est traitée indépendamment avec un délai vers l'amont qui retourne SERVFAIL ; les erreurs
   inattendues n'arrêtent plus le listener.
8. Les valeurs CSV commençant par `=`, `+`, `-`, `@`, tabulation ou retour chariot sont préfixées
   par `'`.
9. Seuls les noms de règle avec le préfixe de l'application et sans guillemets sont transmis à
   `netsh`.

## Recommandations résiduelles

- Exécuter uniquement depuis un dossier protégé contre les modifications standard.
- Préférer DNS-over-TLS ou DNS-over-HTTPS.
- Bloquer les DoH publics directs et le fallback UDP/53.
- Répéter la revue après toute modification de l'installer ou du listener DNS.
