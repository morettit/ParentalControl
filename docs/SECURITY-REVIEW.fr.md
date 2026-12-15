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
   Depuis les exécutables en un seul fichier d'une release, elle copie seulement l'exécutable et
   les fichiers de la release placés à côté, jamais d'autres fichiers du même dossier, et ne
   remplace pas les paramètres déjà installés.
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

## Écritures dans les profils utilisateur

Pour désactiver le DNS chiffré des navigateurs, la protection, qui s'exécute en tant que SYSTEM,
écrit dans les profils des comptes filtrés sous `HKEY_USERS\<SID>\Software\Policies`
([DNS chiffré et VPN](../README.fr.md#dns-chiffré-et-vpn)). Ces écritures sont limitées ainsi :

- uniquement les valeurs fixes de la liste intégrée à `BrowserPolicies` : aucune donnée lue dans
  des fichiers, sur le réseau ou auprès des utilisateurs n'atteint le registre ;
- uniquement les profils avec un SID de compte (`S-1-5-21-…` ou `S-1-12-1-…`), jamais `.DEFAULT`,
  les clés `_Classes` ni des chemins composés ;
- les clés créées reçoivent une ACL protégée, sans héritage : contrôle total pour SYSTEM et les
  administrateurs, lecture seule pour le compte, `RESTRICTED` et les applications ; le compte ne
  peut ni les modifier ni les supprimer ;
- les clés des stratégies qui existaient déjà, par exemple créées par le compte, passent à la
  protection avec la même ACL ; leurs autorisations précédentes sont notées et rétablies lors de
  l'annulation ;
- la protection active les privilèges de sauvegarde, de restauration et de prise de possession de
  SYSTEM : un compte ne peut donc pas l'exclure des clés de son profil en modifiant leurs
  autorisations ;
- `browser-policies.json`, dans le dossier protégé, note les valeurs précédentes et les clés
  créées : l'annulation ne rétablit que les valeurs qui ont encore la valeur de la protection et ne
  supprime que les clés restées vides ;
- la désinstallation charge les profils des comptes non connectés avec les privilèges de
  sauvegarde et de restauration de l'administrateur et les décharge aussitôt après.

## Recommandations résiduelles

- Exécuter uniquement depuis un dossier protégé contre les modifications standard.
- Préférer DNS-over-TLS ou DNS-over-HTTPS.
- Bloquer avec le pare-feu ou une stratégie gérée les serveurs DoH joignables uniquement par
  adresse IP et le fallback UDP/53 : les stratégies des navigateurs et la catégorie Contournement du
  filtre couvrent les navigateurs gérés et les noms connus.
- Utiliser des comptes standard pour les enfants : un administrateur peut modifier ou supprimer les
  stratégies.
- Activer et désactiver la protection depuis un compte que l'enfant n'utilise pas : l'interface
  exécute en tant qu'administrateur la CLI placée à côté d'elle, qui avec le zip extrait ou
  l'exécutable Full se trouve dans un dossier de ce compte
  (`%LOCALAPPDATA%\ParentalControl\Package` pour l'exécutable Full, rétabli à chaque démarrage).
  Les exécutables ne sont pas encore signés ([signature du code](CodeSigning.fr.md)).
- Répéter la revue après toute modification de l'installer ou du listener DNS.
