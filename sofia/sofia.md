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

## Choix du modèle

La configuration du projet fixe le défaut du coordinateur technique. Les six profils de `.codex/agents/` fixent les autres défauts. Le PO humain conserve les arbitrages.

| Mission | Modèle | Raisonnement |
|---|---|---|
| Coordination technique | gpt-6.3-astra | high |
| urbaniste | gpt-6.3-astra | high |
| architecte | gpt-6.3-astra | high |
| securite | gpt-6.3-astra | high |
| ux | gpt-6.3-astra | medium |
| dev | gpt-6.2-sol | medium |
| qualite | gpt-6.2-sol | medium |

### Ajustement par mission

- **Faible** (`gpt-6.2-sol`, `low`) pour une recherche ciblée, une mise à jour documentaire ou une correction mécanique. Garder le rôle correspondant au sujet.
- **Moyen** (`medium`) pour le développement Angular ou .NET courant, les tests et les parcours UX. Utiliser le modèle du profil.
- **Fort** (`gpt-6.3-astra`, `high`) dès le départ pour la revue de code indépendante, une évolution du métamodèle, les frontières DDD, la consolidation multisource, les droits ou une migration à risque.

Si une hypothèse est invalidée et que le niveau courant ne permet pas de résoudre le problème, monter d’un niveau pour le point bloquant. Transmettre le test en échec, les faits établis et les fichiers concernés. Une panne réseau ou une dépendance absente relève de l’environnement. Après résolution, reprendre le niveau normal pour les tâches suivantes. Si le client impose un nouveau lancement, libérer le créneau précédent et transmettre le contexte minimal au remplaçant.

Vérifier la disponibilité au lancement. Si le modèle demandé manque, préférer un modèle disponible de capacité comparable au même niveau, sinon hériter du parent et signaler la limite. Respecter les réglages explicites de la session. Ces consignes guident la coordination et ne modifient pas un agent déjà lancé.

### Nombre maximal d’agents actifs, coordinateur compris

| Travail | Plafond | Exemple |
|---|---:|---|
| Correction simple | 1 | Le coordinateur corrige puis vérifie séparément |
| Fonctionnalité classique | 2 | Développement puis revue indépendante dans le même créneau |
| Fonctionnalité transverse | 3 | UX et développement sur des périmètres séparés |
| Décision majeure | 4 | Architecture, urbanisme et sécurité si nécessaire |

Ne mobiliser que les compétences utiles. Sérialiser les missions qui partagent les mêmes fichiers. Un plafond ne constitue pas un objectif de consommation.

## Démarrer

Pour une équipe utilisant un autre fournisseur, suivre [la coordination interéquipes](../docs/equipes.md). Les contrats de rôle et les critères de fin restent communs. Les références aux modèles et aux profils TOML ci-dessus sont propres à Codex.

Ouvrir la racine du dépôt comme projet de confiance dans Codex. Les profils TOML de .codex/agents/ renvoient aux mêmes contrats que les espaces individuels. Si le client ne découvre pas les profils, transmettre à chaque sous-agent neuf son fichier sofia/<rôle>/AGENTS.md et la mission. Ne pas importer les conversations des autres rôles.

Exemple de demande au coordinateur

> Fais examiner séparément par ux et qualite le message affiché quand Impact ne trouve aucune dépendance. Utilise seulement le code et les tests. Présente les points de désaccord avant toute modification.

Le PO peut ensuite demander une correction à dev et une vérification indépendante à qualite. Pour un arbitrage de portefeuille commencer par urbaniste. Pour une évolution de l’API impliquer architecte. Pour les droits et publications solliciter securite.

## Limites du portage

Les profils sont des consignes chargées à la demande. L’isolation des espaces est conventionnelle dans un checkout partagé. Pour une séparation technique, fournir à chaque agent une copie limitée au produit autorisé, à son espace et au bus commun. Les fichiers ignorés restent lisibles localement et ne suivent pas un clone. Conserver les traces utiles dans un stockage privé avant de changer de machine.

Le code produit est une ressource commune consultable. Seul le périmètre attribué au développeur devient son espace d’écriture temporaire. Cette adaptation ne reproduit pas le runtime Claude Code. Les règles de [coordination](shared/conventions.md) complètent le routage.

## Contrôle local

Depuis la racine Git, lancer `python3 outils/verifier-sofia.py` avec Python 3.11 ou supérieur. Ce contrôle vérifie les contrats, les liens et les exclusions Git. Il ne garantit ni le respect du rôle ni une isolation technique.

Pour les missions déléguées, suivre la [clôture](shared/conventions.md#conservation-et-clôture-des-missions-déléguées) et lancer `python3 outils/verifier-sofia.py --mission SUJET`. Le contrôle vérifie les pièces déclarées. Il ne prouve ni leur exhaustivité, ni la chronologie réelle des interventions, ni la sécurité du produit.
