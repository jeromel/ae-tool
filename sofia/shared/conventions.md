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

## Conservation et clôture des missions déléguées

Conserver uniquement les échanges nécessaires et les décisions structurantes. Aucun nouveau journal de session individuel, verbatim de conversation, export du SI ou secret. Les anciens journaux restent exclus de Git. Les échanges locaux ne sont pas publiés. Seules les décisions structurantes expurgées rejoignent docs/decisions/ et son index.

1. Avant délégation, créer features/feature-{sujet}.md avec nature request, from PO ou coordination, to premier destinataire, agents (rôles séparés par des virgules), date UTC, objectif et ligne Recette. Utiliser un sujet en minuscules ASCII et tirets. Pour une décision structurante ajouter adr avec les noms des fichiers Markdown séparés par des virgules.
2. Si urbaniste intervient, le solliciter seul en premier. Attendre ses orientations puis les relayer par une note à chaque autre rôle avant conception. Pour cette note employer notes/note-{rôle}-{sujet}-coordination.md et ref review-{sujet}-urbaniste.md. Les avis suivants restent indépendants entre eux. Recueillir l’avis securite pour chaque décision d’architecture.
3. Chaque rôle répond une fois dans review/review-{sujet}-{rôle}.md avec nature response, to PO, ref feature-{sujet}.md et son bilan de 30 lignes maximum. Utiliser les quatre rubriques ci-dessous, avec « Aucun » si nécessaire. Pour une nouvelle itération, choisir un autre sujet et référencer la précédente.
4. Le coordinateur vérifie les pièces, consigne dans l’ADR les décisions structurantes et arbitrages encore ouverts, marque les échanges traités done et les archive. Le statut done indique le traitement de l’échange, sans valoir approbation des propositions. Avant clôture lancer `python3 outils/verifier-sofia.py --mission {sujet}` et corriger tout échec. Sans délégation, ne pas fabriquer de pièces.

```markdown
## Produced
- Résultat et preuve
## Decisions
- Arbitrages explicites et références
## Shared notes
- Pièces envoyées ou reçues
## Open
- Questions restantes
```
