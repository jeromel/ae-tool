# 039 — Avis d'architecture et comparaison planifiée

**État : Acceptée** par le propriétaire du produit (PO) le 27/12/2026, avec les arbitrages en fin de page. Construction commencée. Cadrage urbaniste, puis avis architecte et securite rendus séparément.

## Contexte

Le jalon 2d attend un avis d'architecture sur les projets (EF-24 : « alignement urbanisation, risques, réserves, décision ») et une synchronisation planifiée de la CMDB dont les écarts sont « signalés, jamais corrigés en silence ». La [décision 005](005-sources-externes.md) impose déjà une application explicite.

## Partie 1 · Avis d'architecture

**Un enregistrement distinct du registre des décisions.** L'avis éclaire, la décision du comité tranche et peut s'en écarter. Une décision se corrige, un avis rendu est figé. Écartée : une quatrième nature dans le [registre 033](033-registre-des-decisions.md), qui mêlerait les deux et demanderait la même montée de schéma.

- **Contenu.** Projet, scénario examiné ou projet entier, alignement et justification, risques, réserves (condition, qui la lève, échéance), motif, verdict : favorable, favorable avec réserves, défavorable, ne peut pas se prononcer. L'outil ne calcule ni le verdict ni l'alignement.
- **Cycle.** Brouillon, puis rendu, remplacé ou abandonné. Un contributeur prépare, un valideur rend avec attestation. Un seul avis rendu par couple projet et scénario. Un avis rendu ne se modifie pas et rien n'est supprimé.
- **Règles au rendu.** « Avec réserves » exige au moins une réserve, « favorable » n'en a aucune, « défavorable » exige un motif, « ne peut pas se prononcer » exige les pièces manquantes.
- **Serveur seul maître** du statut, des auteurs, des dates, de la version et de l'empreinte. Rendre exige la version de l'avis et un jeton opaque du dossier que le valideur a lus, sinon 409. Le mode ouvert, sans comptes, ne peut pas rendre d'avis.
- **Même personne pour préparer et rendre.** Une mention non masquable le dit.
- **Provenance.** « Préparé avec un agent » est une déclaration, conservée après le rendu. L'outil n'embarque aucune IA et ne transmet rien à un agent.
- **« Le dossier a changé depuis ».** Une empreinte par section : projet, scénario et étapes, impacts, adhérences, points d'attention s'ils sont calculés. Le bandeau nomme la section, sans dire quoi. Les propriétés de la CMDB et les échéances de support en sont exclues. L'empreinte n'est jamais servie. Un valideur maintient l'avis avec un motif, ou en rend un nouveau.
- **Points d'attention.** Ils n'existent que pour un scénario « Retenu ». Pour les autres, afficher « non calculé pour ce scénario », jamais « rien à signaler ».
- **Fermeture.** Lecture à partir de contributeur. Fermé au lecteur, aux vues, aux aperçus, aux exports et à la publication statique, par une règle déclarée dans `AccessRules` et `ScopeContext.IsClosed`. Ne jamais recopier les avis dans `ReadScope.Project` sans valeur réduite au sens de la [025](025-valeur-derivee-au-perimetre-metier.md).
- **Journal.** Ni texte, ni verdict, ni identifiant du projet. L'historique vit dans l'avis.
- **Écran.** Onglet « Avis » du dossier du projet. Impression de cette page seule, avec état, version et « Diffusion restreinte ». Jamais dans la page projet exportable.
- **Schéma 15 → 16**, sans transformation. Un exécutable plus ancien ouvre le fichier en lecture seule. Revenir en arrière restaure la copie d'avant migration et perd toute saisie postérieure, avis compris.

**Suite.** Le lien vers la décision du comité est porté par la décision, qui cite l'avis. L'import futur d'un avis ne créera qu'un brouillon : texte inerte, taille bornée, verdict proposé jamais présélectionné. Aucun extrait réel vers un agent externe sans accord écrit du RSSI et preuves de la [038](038-confidentialite-poste.md). Données fictives jusque-là.

| Lot | Contenu | Fichiers principaux |
|---|---|---|
| L1 | Cœur, schéma 16, empreinte, blocage des fusions de fiches citées. Ne pas publier seul | `AeTool.Core` : `Opinions`, `IOpinionBook`, `OpinionBasis`, `Model`, `Upgrade`, `IdentityMerge` |
| L2 | Cas d'usage, routes `/api/avis`, droits, fermeture | `AeTool.Application/Opinions`, `Workspace`, `OpinionEndpoints`, `AccessRules`, `ScopeContext` |
| L3 | Écran et impression | `frontend/src/app/features/opinions`, `app.routes.ts`, `project-header.ts` |
| L4 | Décision du comité liée à l'avis, saisie minimale au registre | `Decisions`, `ChangeDecision`, `features/opinions` |

## Partie 2 · Comparaison planifiée

- **Compare, n'applique jamais.** Ni le référentiel ni l'historique des objets ne changent.
- **Réglage par source API**, éteint au départ, hebdomadaire ou quotidien, par l'administrateur, avec un compte de lecture dédié. Une source fichier n'est pas planifiée.
- **Service dans le processus de l'API**, horloge remplaçable, une source à la fois, plafonds de volume et de durée. Une exception sur une source n'arrête ni l'hôte ni les autres. Après une longue absence, une seule lecture de rattrapage. L'application portable compare tant qu'elle est ouverte.
- **État dans un fichier séparé**, hors profil de source et hors référentiel. Il suit le transfert vers le stockage protégé.
- **Rapport inchangé** : il garde son identifiant, donc les choix en cours. Rapport changé : nouvel identifiant.
- **Lecture vide ou incomplète** : « à vérifier », le rapport valable reste.
- **Échec** : refus d'accès ou réglage invalide, arrêt immédiat ; panne passagère, nouvel essai au plus tard le lendemain, arrêt après trois. L'arrêt survit au redémarrage et vaut pour les sources de même origine et même compte. La reprise est un geste de l'administrateur.
- **Visibilité** : une ligne par source dans « À traiter », pour l'administrateur seulement, et l'état sur la page de la source. Passages journalisés sous une identité système. Messages d'une liste fermée. Pas de courriel.

| Lot | Contenu |
|---|---|
| P1 | Règle d'échéance pure, fichier d'état, transfert de stockage |
| P2 | Service, dépôt conservateur dans `SourceService`, nature de l'échec typée |
| P3 | Route, écran de la source, « À traiter » |

Écartés : application automatique, planificateur Windows, commande séparée, courriel, fréquence horaire. Retirer le service et son fichier suffit à revenir en arrière.

## Projets par API

Le client générique est prouvé par simulation avec le type projet. Planner demande OAuth et des liens de page que ce client ne gère pas. Pour Gouti, commencer par l'import de fichier. Ces raccordements réels sont suivis à part.

## Confidentialité, selon la 038

| Point | Avis | Comparaison planifiée |
|---|---|---|
| Finalité et données minimales | Éclairer un comité. Textes saisis et empreintes, aucune copie du SI | Signaler les écarts. Dernier rapport par source et état du passage |
| Lecteurs | Contributeur et au-dessus | Administrateur |
| Copies et durées | Référentiel et ses sauvegardes, impressions à la charge du porteur | Dossier de données, 90 jours |
| Responsable | Valideur nommé | Administrateur, un responsable par source |
| Risque résiduel | Impression diffusée, provenance déclarée sans preuve | Compte de source aux droits réduits, faux disparus dans le rapport |
| Coût sur poste | Calcul de l'empreinte à la lecture de l'avis, à mesurer | Une lecture par semaine, plafonnée |

Les essais d'interopérabilité et de poste de la 038 restent dus avant toute donnée réelle.

## Recette

- Lecteur, vue, aperçu et export ne reçoivent rien de l'avis, vérifié par des marqueurs fictifs dans toutes les sorties.
- Un contributeur ne peut pas rendre. Statut et auteur envoyés par le client sont sans effet. Un avis rendu n'est plus modifiable.
- Une propriété reprise de la CMDB ne déclenche pas « le dossier a changé », une étape ou un impact modifié si.
- Trois échéances manquées donnent une lecture. Un refus d'accès arrête la planification. Référentiel identique après un passage.
- « Échec », « source vide » et « aucun écart » sont trois messages différents.

## Arbitrages du PO, rendus le 27/12/2026

| Question | Décision |
|---|---|
| Qui prépare et qui rend l'avis ? | Une personne ou un agent prépare, une personne rend toujours l'avis |
| La même personne peut-elle préparer et rendre ? | Oui, avec mention visible |
| Le lecteur voit-il l'avis ? | Non pour commencer |
| Schéma 16 et dossiers du pilote de [stockage protégé](../stockage-protege.md) | Rupture acceptée et à documenter, ce pilote est réservé aux données fictives |
| Comparaison planifiée | Hebdomadaire conseillée, éteinte au départ, 200 Mo et 30 minutes par passage, rapports gardés 90 jours |
| Source qui plafonne ses pages sans annoncer de total | Un appel de vérification de plus par lecture |
| Raccordements réels de Planner et Gouti | Suivis à part, après 2d |
