# Instance AE Tool

[SOFIA v0.3.8](https://oxynoe.io/sofia/v0.3.8/) · 6 assistants et un orchestrateur humain, le propriétaire du produit (PO).
L’instance réside dans sofia/ pour cohabiter avec le produit et les consignes Claude Code externes.

| Persona | Quand la solliciter | Espace et contexte |
|---|---|---|
| [urbaniste](shared/orga/personas/persona-urbaniste.md) | Cadrer les arbitrages DSI et métiers | [urbaniste/](shared/orga/contextes/contexte-urbaniste-ae-tool.md) |
| [architecte](shared/orga/personas/persona-architecte.md) | Examiner les frontières du domaine et les contrats | [architecte/](shared/orga/contextes/contexte-architecte-ae-tool.md) |
| [ux](shared/orga/personas/persona-ux.md) | Concevoir les parcours Angular et les états de restitution | [ux/](shared/orga/contextes/contexte-ux-ae-tool.md) |
| [dev](shared/orga/personas/persona-dev.md) | Implémenter une tranche Angular ou .NET avec ses tests | [dev/](shared/orga/contextes/contexte-dev-ae-tool.md) |
| [qualite](shared/orga/personas/persona-qualite.md) | Contre-vérifier les scénarios et les régressions | [qualite/](shared/orga/contextes/contexte-qualite-ae-tool.md) |
| [securite](shared/orga/personas/persona-securite.md) | Contrôler la confidentialité et les droits | [securite/](shared/orga/contextes/contexte-securite-ae-tool.md) |

## Démarrer

Ouvrir la racine du dépôt comme projet de confiance dans Codex. Les profils TOML de .codex/agents/ renvoient aux mêmes contrats que les espaces individuels. Si le client ne découvre pas les profils, transmettre à chaque sous-agent neuf son fichier sofia/<rôle>/AGENTS.md et la mission. Ne pas importer les conversations des autres rôles.

Exemple de demande au coordinateur

> Fais examiner séparément par ux et qualite le message affiché quand Impact ne trouve aucune dépendance. Utilise seulement le code et les tests. Présente les points de désaccord avant toute modification.

Le PO peut ensuite demander une correction à dev et une vérification indépendante à qualite. Pour un arbitrage de portefeuille commencer par urbaniste. Pour une évolution de l’API impliquer architecte. Pour les droits et publications solliciter securite.

## Limites du portage

Les profils sont des consignes chargées à la demande. L’isolation des espaces est conventionnelle dans un checkout partagé. Pour une séparation technique, fournir à chaque agent une copie limitée au produit autorisé, à son espace et au bus commun. Les fichiers ignorés restent lisibles localement et ne suivent pas un clone. Conserver les traces utiles dans un stockage privé avant de changer de machine.

Le code produit est une ressource commune consultable. Seul le périmètre attribué au développeur devient son espace d’écriture temporaire. Cette adaptation ne reproduit pas le runtime Claude Code. Les règles de [coordination](shared/conventions.md) complètent le routage.

## Contrôle local

Depuis la racine Git, lancer `python3 outils/verifier-sofia.py` avec Python 3.11 ou supérieur. Ce contrôle vérifie les contrats, les liens et les exclusions Git. Il ne garantit ni le respect du rôle ni une isolation technique.
