# Maintenance du monolithe · A2

**Périmètre validé · huit actions.** Base Git `9abc239`. Ce lot technique suit la [consolidation CSV](consolidation-a2.md). Le [suivi des quatre lots produit](avancement.md) reste distinct. Ce compteur mesure des résultats vérifiés, sans prétendre mesurer un niveau général de DDD ou de SOLID.

## Feuille de route

| Action | État | Dépend de | Responsable SOFIA et périmètre | Critère de fin et preuve |
|---|---|---|---|---|
| 1 · Cartographier les domaines | Vérifiée | — | Urbaniste et architecte · parcours des quatre lots | [Carte du code](carte-du-code.md) avec dépendances réelles, règles, adaptateurs, tests et ADR. Liens locaux contrôlés. |
| 2 · Renforcer les frontières hexagonales | Vérifiée | 1 | Développement · modification des couches du métamodèle | Cas d’usage testable en mémoire, règle indépendante de HTTP. Doublon après nettoyage refusé, ordre valide conservé et refus sans mutation ni journal de succès. Rejouer Metamodel, MetamodelApi, AccessRules, Scope et Views. |
| 3 · Réduire les responsabilités de Workspace et Repository | Vérifiée | 2 | Architecte et développement · registre des décisions | Déplacer le traitement métier de Workspace.Enact vers ActDecision en réutilisant le port de transaction. Isoler la règle de statut des avis de Repository.OpinionProject. Conserver verrouillage, reprise et format. Tester concurrence, avis remplacé et échec d’écriture dans Registre. |
| 4 · Isoler les règles d’import et de rapprochement | Vérifiée | 1 | Développement · rapprochement des identités Archi | Isoler le choix des candidats et la validation des réponses de la lecture XML. Tester en mémoire homonyme, réponse périmée et rejeu sans doublon. Rejouer Import, ImportAll et ArchiPending. |
| 5 · Consolider les agrégats et invariants DDD | Vérifiée | 3, 4 | Architecte et développement · cohérence du métamodèle | Comparer l’édition des couches et l’import JSON. Établir la frontière de validation et partager les règles communes. Prouver qu’une clé ambiguë ou une couche référencée manquante ne produit aucune écriture partielle. Documenter les différences intentionnelles. |
| 6 · Appliquer SOLID aux responsabilités complexes | À faire | 5 | Développement · parcours de création | Dans CreationPlan, suivre le renommage et le retrait d’une étape partagée. Séparer une responsabilité indépendante si elle impose des modifications couplées. Prouver la conservation des usages et le refus sans mutation. Vérifier les tests du parcours avant et après. |
| 7 · Automatiser les contrôles d’architecture | À faire | 2 à 6 | Qualité · [tests de frontières](../frontend/tests/architecture.test.ts) et [tests backend](../backend/tests/AeTool.Tests) | Contrôler le sens des références et empêcher la réintroduction des règles extraites dans HTTP ou le stockage. Montrer un échec provoqué sur une copie de test puis un passage sur le code livré. |
| 8 · Revue contradictoire finale | À faire | 1 à 7 | Qualité et sécurité indépendantes de la réalisation | Rejouer les preuves sur la révision intégrée, relire les droits et formats, retrouver une règle depuis la carte sans historique de conversation. Consigner défauts, limites, coût et verdict. Aucun défaut bloquant ouvert sur ce périmètre. |

## Règles de réalisation

- Privilégier une décision métier, ses tests et sa documentation. Garder les noms du domaine et regrouper les fichiers qui évoluent ensemble, dans leur couche respective. La [carte](carte-du-code.md) donne les conventions et les exemples.
- Une action est vérifiée après preuve et revue. Un blocage ou un abandon reste visible. Une anomalie ne change pas le dénominateur. Une substitution de cible, une extension ou une dispense requiert l’arbitrage du propriétaire.
- Commencer par un cas observable et son coût de maintenance. Si la modification demande une migration des données, une rupture de contrat ou une refonte transversale, arrêter avant ce changement et soumettre le coût. Pas de service supplémentaire, de déplacement massif ou d’interface créée par principe.
- Préserver les données existantes, l’interopérabilité, la confidentialité sur poste courant et les droits. Employer des données fictives. Suivre les ADR [034](decisions/034-migration-modulaire.md), [037](decisions/037-coordination-sofia.md) et [038](decisions/038-confidentialite-poste.md).

## Reprise par Claude, Codex ou une autre équipe

Suivre [le guide de reprise](reprise.md), puis [la coordination interéquipes](equipes.md). Lire `AGENTS.md`. Depuis la révision commune, exécuter `python3 outils/mission.py A2 --mode realisation` ou `--mode recette`. Le générateur décrit le jalon initial. Joindre le mandat suivant pour préciser l’action interne.

> Reprendre la première action disponible dans docs/maintenance.md après lecture de docs/en-cours.md. Vérifier les dépendances, le SHA et les fichiers réservés. Solliciter l’urbaniste avant conception, relayer ses orientations, demander la revue sécurité et séparer réalisation et vérification. Partir de la carte, reproduire le problème, livrer le changement minimal et ses tests. Mettre à jour la carte si les points d’entrée changent. Transmettre le SHA, les commandes, les résultats, les limites et le prochain geste. Ne pas modifier le suivi produit.

L’intégrateur maintient le tableau ci-dessus et [le relais de session](en-cours.md). Les échanges SOFIA restent privés. Relancer `python3 outils/verifier-maintenance.py` et `python3 outils/verifier-avancement.py` avant livraison.
