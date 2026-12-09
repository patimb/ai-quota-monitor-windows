# AI Control Center — Candidate Windows

Branche `ai-control-center/windows-candidate`. Le commit `b36630f` conserve le checkout local de départ, au-dessus de `c09bc19`. Les fichiers locaux, leurs empreintes et le diff initial sont archivés dans `D:/AI/prism/quota-monitor-backup-20261209`. Le dossier de sortie `D:/AI/prism/AI-Control-Center-Windows-candidate` contient le binaire et les captures WPF.

## Essai à côté du moniteur en service

- Lancer `AIQuotaMonitor.exe` depuis le dossier candidat en conservant le marqueur `candidate.mode`, ou utiliser explicitement `--candidate`. La candidate a une instance et un profil de données propres. Elle désactive ses commandes de démarrage à la connexion Windows.
- Ouvrir le panneau avec le chevron. Le bouton PRISM Media ouvre la télécommande en fenêtre Edge. Le menu contextuel propose la tâche existante uniquement quand le serveur PRISM Media est indisponible.
- Le cache et l’instantané privé sont dans `%LOCALAPPDATA%/AI Quota Monitor Candidate/control-center`. L’instantané est une lecture autorisée de la Page Atlas du 9 décembre 2026. Aucune actualisation automatique de la Page ni écriture GitHub ne sont configurées.

## Vérification et retour arrière

`AIQuotaMonitor.exe --capture-control-center <dossier>` ouvre la fenêtre WPF réelle, laisse aboutir les premières lectures, teste l’ouverture et la fermeture du panneau et le basculement du mode d’affichage, puis écrit les captures et `capture-results.json`. L’option `--check-media-window` déclenche aussi l’ouverture Edge, sans démarrer PRISM Media.

Pour interrompre l’essai, utiliser **Quit** dans le menu de la candidate, ou arrêter uniquement le processus dont le chemin d’exécution correspond au dossier candidat. L’exécutable en service, son dossier de chargement, son profil et sa tâche restent à leur emplacement. Le rollback des sources consiste à repartir du commit `b36630f` sur la branche de travail. Le checkout initial et sa sauvegarde vérifiée restent disponibles. N’utiliser le mécanisme historique `DeployLocal` qu’après une décision distincte de déploiement.
