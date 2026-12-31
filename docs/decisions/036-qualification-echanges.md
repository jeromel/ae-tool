# 036 — Qualification progressive et échanges avec les outils du SI

**Statut** — Orientation validée. Mise en œuvre à suivre. Complète les décisions 005, 030 et 035.

## Qui fait foi ?

- Une CMDB alimente régulièrement ae-tool en lecture seule. La source faisant foi dépend de la propriété. Conserver l’identité interne, les identifiants par instance source, les valeurs originales, les catégories complètes, les correspondances champ à champ et la version des transformations.
- Pour préparer un changement, exporter ponctuellement un CSV selon un profil cible, depuis une sélection ou un projet (existant, cible ou écarts). Prévisualiser les champs et anomalies, limiter le périmètre et journaliser le lot. Un export ne prouve ni la création en CMDB ni le déploiement.
- Archi et draw.io servent à dessiner à la demande. Conserver la version exportée pour comparer au retour le dessin modifié et le référentiel courant. Signaler les conflits. Un processus garde une seule source de dessin selon la décision 030.

## Un atelier commun à Archi et draw.io

Conserver le modèle original et les propositions hors du référentiel jusqu’à validation. Distinguer trois questions pour chaque occurrence.

1. **Que représente la forme dans le fichier ?** Conserver fichier, page, identifiant, bibliothèque, style, libellé, propriétés et liens. Pour le BPMN draw.io, préserver participants, couloirs, tâches, événements, passerelles, données, ordre, conditions et distinction entre séquence et message. Signaler les interprétations incertaines.
2. **Quel type du métamodèle proposer ?** Les règles du profil combinent concept, nom, propriété ou groupe de propriétés (toutes ou au moins une), contexte et relations. Afficher les valeurs qui justifient chaque proposition. Une couleur ou un rectangle seul ne suffit pas. En cas de contradiction, présenter les alternatives. Les types et les conventions restent configurables.
3. **Quel objet désigne cette occurrence ?** Proposer séparément le rattachement à une fiche existante, la création, le maintien en dessin seul ou la mise en attente. Plusieurs occurrences peuvent désigner une même fiche. Un nom identique ne suffit pas pour fusionner.

Permettre de corriger, valider par lot, intégrer une sélection et reprendre plus tard. Distinguer qualification et intégration. Conserver les liens en attente si une extrémité manque. Préserver les validations au rechargement et signaler les indices modifiés. Proposer une simulation avant de généraliser une correction en règle.

## Cas de recette

| Entrée | Résultat attendu avec un profil configuré pour cet exemple |
|---|---|
| Tâche BPMN « Vérifier la facture » dans le couloir Comptabilité | Proposer l’étape et son rôle, conserver la condition de sortie et le sens des liens |
| Forme ArchiMate Application Component, nom LIB-PDF, propriété nature = bibliothèque | Proposer Bibliothèque et expliquer les indices |
| Rectangle, environnement = PRD et catégorie = VM | Proposer Machine virtuelle selon la règle combinée, montrer la fiche CMDB candidate séparément |
| Rectangle sans indice ou légende | Permettre de conserver le dessin sans créer d’objet |
| Deux vues du même élément identifié, importées en deux sessions | Une fiche liée aux deux occurrences, sans doublon |
| Réimport après changement contradictoire de type | Montrer l’écart et conserver la qualification validée jusqu’à arbitrage |
