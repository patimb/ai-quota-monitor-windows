# Live Agent Activity : checklist Zorveo (tier 1, adaptée WPF), 14/12/2026

Application : AI Control Center (candidate Windows). `brand.md` et `design.config.json` créés à la racine (absents avant). Les quotas et les onglets existants ne sont pas modifiés : un onglet « Activité live » est ajouté en dernier dans le panneau AI Control Center, sous les quotas.

## Niveau 0 (8 lignes)
- [x] Brief / `brand.md` lu ou créé : créé, jetons hérités de `ControlCenterPanel.xaml`.
- [x] Une action principale claire : lire l'état des sessions ; seule action secondaire : copier le jeton MCP.
- [x] Jetons utilisés : aucune couleur hors tableau de `brand.md` (identités agents ajoutées et documentées).
- [x] Contraste AA calculé sur `#10141D` : texte `#ECEEF3` 15,9:1, secondaire `#B4BECE` 9,8:1, étiquettes `#8D99AD` 6,4:1, Claude `#E9A27A` 8,7:1, Codex `#8FB8FF` 9,2:1, Antigravity `#C4A8FF` 9,1:1, actif `#6EE0A8` 11,3:1, attente `#F0C36B` 11,2:1, bloqué `#FF8A8A` 8,1:1.
- [x] Focus visible et clavier : la liste (ScrollViewer) et le bouton sont tabulables ; onglets au focus cyan existant. Non testé avec un lecteur d'écran ; chaque ligne porte un `AutomationProperties.Name`.
- [x] Clair et sombre : sombre uniquement (déclaré), comme le reste du panneau.
- [~] États : vide (message), chargement (« lecture en cours »), erreur de lecture avalée sans crash. Pas d'état d'erreur visible dédié.
- [x] Aucun effet sans rôle : surfaces opaques, aucun flou ni ombre, aucun mouvement.

## Ajouts niveau 1 (adaptés, Playwright non applicable à WPF)
- Statut jamais par la couleur seule : glyphe + libellé (● Actif, ◐ En attente, ✓ Terminé, ▲ Bloqué, ? Inconnu), « (déduit) » quand non observé ; agent toujours nommé.
- Pas de débordement horizontal : toutes les lignes en `TextBlock` tronqué avec infobulle du texte complet.
- Texte lisible à 200 % : non vérifié (taille WPF fixe, comme le reste de l'application).
- Mouvement réduit : aucune animation.
- Capture locale non versionnée (contient des instructions réelles) : `docs/live-activity-window.png`.
