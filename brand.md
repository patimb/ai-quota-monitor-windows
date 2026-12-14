# brand.md : AI Control Center (Windows)

Application : AI Control Center (candidate de AI Quota Monitor, WPF .NET 10)
Version du référentiel Zorveo utilisée : skill zorveo-design (références control-center, tiers, density)
Niveau de contrôle (`tier`) : 1

## Utilisateurs et tâche principale
- Un seul utilisateur (le propriétaire) qui supervise plusieurs agents IA en parallèle.
- Tâche principale : lire l'état global en 2 secondes (quotas en haut, activité des agents dessous).

## Identité
- Couleur d'accent : cyan `#9BE4F2` (sombre uniquement, déjà utilisé par le panneau).
- Police : Segoe UI Variable (système Windows, pas de police Apple).
- Ton : français, factuel, technique ; « déduit » quand un statut n'est pas observé.
- Iconographie : glyphes Unicode texte (●, ◐, ✓, ▲, ?), jamais SF Symbols.
- Parti pris : cockpit sombre, opaque et dense, sans effet décoratif.

## Jetons (hérités de ControlCenterPanel.xaml, non modifiés)
| Rôle | Valeur |
|---|---|
| Surface panneau | `#10141D` |
| Bordure / séparateur | `#303846` / `#283141` |
| Texte principal | `#ECEEF3` |
| Texte secondaire | `#B4BECE` (≥ 4,5:1 sur la surface) |
| Accent / focus | `#9BE4F2` |
| Identité Claude | `#E9A27A` |
| Identité Codex | `#8FB8FF` |
| Identité Antigravity | `#C4A8FF` |
| Statut actif / attente / bloqué | `#6EE0A8` / `#F0C36B` / `#FF8A8A` |

Toujours : couleur d'identité accompagnée du nom de l'agent ; couleur d'état accompagnée d'un glyphe et d'un libellé.

## Matière et profondeur
`flat` : surfaces opaques, aucune ombre, aucun flou.

## Densité
`dense` : tableau de supervision, plusieurs sessions visibles à la fois.

## Appareils et entrées
Souris et clavier, Windows 11, fenêtre compacte ancrée sous les quotas.

## Exceptions assumées
- Pas de Playwright : l'application est WPF. Les contrôles du tier 1 sont adaptés (contrastes calculés, capture, navigation clavier), voir `docs/live-agent-activity-checklist.md` (14/12/2026).
