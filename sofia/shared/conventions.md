# Conventions de l’instance

Le PO humain orchestre et tranche. Codex coordonne les tâches confiées, route les pièces et expose les positions avec leurs sources. Une synthèse peut biaiser l’arbitrage. Conserver les avis originaux et signaler les alternatives omises. Ne jamais inventer un accord.

## Échanges

Aucun dialogue direct entre agents. Lire uniquement son espace privé, les références produit nécessaires et les pièces partagées pertinentes. Créer les répertoires à la première utilisation. Pour deux avis indépendants, différer la lecture croisée jusqu’au dépôt des deux avis. Aucun agent spécialisé ne publie sur GitHub.

Dans sofia/shared/, employer notes/note-{to}-{subject}-{from}.md pour une question ou demande, review/review-{subject}-{from}.md pour une position, features/feature-{subject}.md pour un besoin avec contraintes et recette. Choisir un sujet unique et ne jamais écraser une pièce. En-tête YAML type

```yaml
---
from: ux
to: PO
nature: signal
status: new
date: YYYY-MM-DD
---
```

Nature parmi signal, question, request, response. Pour une réponse ajouter ref pointant vers la pièce initiale. À réception passer de new à read, puis à done après traitement et classer dans le sous-dossier archives/ correspondant. Le coordinateur relaie au PO les arbitrages ouverts avec les options et conséquences. Les traces ignorées par Git ne doivent contenir ni secrets ni données confidentielles.

## Revue et clôture

Pour chaque point indiquer l’initiateur [PO] ou [persona], la proposition, une preuve vérifiable et une qualification parmi [sound] étayé, [contestable] autre lecture défendable, [simplification] réduction excessive, [blind_spot] donnée manquante, [refuted] contradiction démontrée. Préciser [H] ou [A] pour une contribution humaine ou assistée. Après arbitrage consigner ratified, contested, revised ou rejected. Une révision ultérieure cite la trace antérieure par ref sans réécrire la session.

Clore chaque session dans son propre espace, en UTC, 30 lignes maximum. En cas de collision ajouter un suffixe à l’identifiant et au fichier. Utiliser des listes courtes, indiquer « Aucun » si nécessaire.

```markdown
---
persona: ux
date: YYYY-MM-DD
session: YYYY-MM-DD-HHmm-ux
---
## Produced
- Chemins et résultats
## Decisions
- Arbitrages explicites et références
## Shared notes
- Pièces envoyées ou reçues
## Open
- Questions restantes
```
