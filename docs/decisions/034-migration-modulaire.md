# 034 — Migration progressive du monolithe

État proposé, premier lot expérimenté sur une branche dédiée.

## Motif

Le registre 033 et l'analyse d'impact ont des besoins différents. Le premier protège des décisions et leur historique. La seconde rapproche des objets visibles pour éclairer une intervention. Un modèle de lecture transversal reste utile sans devoir modifier chaque domaine concerné.

## Dépendances

| Projet | Références directes au sein du produit |
|---|---|
| Api | Application, Core, Connectors |
| Application | Core |
| Connectors | Core |
| Core | aucune |

Le domaine historique et le format du fichier restent réunis dans Core. La requête ListDecisions passe par le port IDecisionReader. L'API conserve la lecture sous contrôle de Workspace et la traduction HTTP. La requête matérialise les lignes pendant la lecture. Les compteurs restent globaux et une question inconnue donne HTTP 400.

Dans Angular, la façade d'impact publie uniquement les résultats de la dernière sélection. Le chargement de la fiche, des relations et du métamodèle doit réussir avant l'affichage des chiffres. Une relance recharge les trois sources. Le composant de relance est générique. Les décisions de lecture restent dans impact-reading.ts.

Les tests dans frontend/tests/architecture.test.ts contrôlent les références directes classiques des projets internes et les imports relatifs du design system. Ils ne couvrent pas les alias, références MSBuild indirectes ou dépendances par réflexion.

## Étapes de migration prévues à l’origine

1. Extraire une commande du registre, par exemple acter. Définir un port d'écriture atomique implémenté par Workspace. Conserver la vérification de version, le journal et les refus d'accès. Tester deux modifications concurrentes.
2. Isoler les invariants de décision et la traduction du format historique. Tester chargement, sauvegarde et relecture d'un fichier existant avant toute évolution de schéma.
3. Étendre l'organisation Angular aux fiches projet et au portefeuille si le pilote réduit les modifications croisées. Extraire les éléments visuels réellement partagés.
4. Isoler les adaptateurs de stockage au rythme des migrations. Conserver un déploiement unique. Réévaluer le découpage physique après plusieurs cas d'usage.

Retour arrière du pilote par restauration du code précédent et reconstruction. Aucune conversion de fichier nécessaire.

## Comparer deux organisations d'agents

Sur deux copies du même commit, donner la même demande aux deux équipes avec les mêmes droits et données. Exemple proposé pour le prochain essai, « Depuis le registre, filtrer les décisions à réexaminer et conserver les compteurs globaux ». Utiliser les consignes habituelles de chaque équipe. Si possible, conserver le même modèle et le même budget. Sinon signaler ce biais.

| Mesure | Consignes par rôle | AGENTS.md commun |
|---|---|---|
| Temps jusqu'à la première version testée | à relever | à relever |
| Corrections après revue indépendante | à relever | à relever |
| Filtre, compteurs, question inconnue, accès restreint | sur 4 | sur 4 |
| Fichiers hors périmètre modifiés | à relever | à relever |
| Coût et interventions humaines | à relever | à relever |

Évaluer à l'aveugle les deux diffs avec la même grille. Une fuite de données élimine la proposition. Les fichiers Claude Code sont extérieurs au dépôt et aucune comparaison expérimentale n'a encore été réalisée.

## Pilote de qualification Archi (036)

Le parcours de simulation et d’intégration partielle sépare quatre responsabilités.

| Emplacement | Responsabilité |
|---|---|
| Core / Qualification / BatchPolicy | Arbitrer identité, homonymes, fiches archivées et contenu divergent sans écriture |
| Application / Qualification | Vérifier le brouillon, sa version, le marqueur, le périmètre et les types actifs. Préparer ou intégrer les fiches admissibles |
| Api / Storage | Implémenter les ports IQualificationStore et IArchiBatchReader. Réutiliser le connecteur ArchiMate sur un modèle de travail isolé |
| Api / Workspace | Implémenter IQualificationWriter. Sérialiser les modifications, préparer une copie, sauvegarder l’existant puis publier la copie après écriture |

AppHost assemble les adaptateurs. Les routes contrôlent la requête et traduisent les résultats en HTTP. Le projet Application dépend toujours uniquement de Core parmi les projets internes. Le test architecture.test.ts vérifie aussi les dépendances techniques directes des nouveaux répertoires Qualification.

Le stockage des sessions est indépendant du schéma du référentiel. La version détecte les écritures concurrentes et ne constitue pas un historique des versions. Comme le reste du stockage local, cette implémentation suppose un seul processus écrivain. La simulation et l’intégration utilisent la même politique. Une intégration relit l’état courant, les conflits éventuels restent hors du lot créé. Le journal de l’import et le référentiel suivent les garanties habituelles du stockage, dont une écriture du journal avant le fichier principal.

Ce pilote ne migre pas les anciens imports ni les autres services du monolithe. Le port de lecture retourne des données matérialisées et la politique métier reste indépendante du format XML. La lecture en mémoire et la copie du référentiel sous verrou privilégient la cohérence. Mesurer ce coût avant de relever les limites.

### Application au registre · acter un arbitrage (R1, A2)

Le valideur atteste un arbitrage sur une version précise. Depuis l’action 3
du [lot de maintenance](../maintenance.md), ActDecision et ChangeDecision utilisent
le même port IDecisionTransaction. Dans le rappel exécuté sous verrou, ActDecision
recherche la version attendue puis demande au registre d’acter avec l’horloge fournie.
Workspace gère la copie de travail, la sauvegarde, le journal et la reprise.
L’avis détermine lui-même si son statut permet de citer son projet. Le registre
vérifie que ce projet est lié à la décision. Une citation existante peut survivre au
remplacement d’un avis. Une nouvelle citation exige un avis rendu.
La création déjà actée partage
l'attestation et la règle de suivi en conservant son historique initial.

Le registre applique le résultat au fichier existant. Le commentaire reste dans
l'historique de la décision. Le contrôle HTTP et le journal général conservent
leurs contrats. Aucune migration de données. Le [guide de reprise après erreur](../exploitation.md#4-journal) explique comment contrôler la version enregistrée. Le retour arrière sur refus métier
ne garantit pas l'atomicité entre journal et fichier en cas de panne disque.

### Application au registre · consulter les décisions (R1, A2)

Pour retrouver les décisions d’un objet, la route entre dans Workspace.ReadCurrent
avant de valider la question. Un aperçu reste fermé, même si la question est
inconnue. Une seule date de Paris est utilisée sous le verrou.

DecisionReader applique le tri et les règles de recherche du domaine, y compris
la recherche sur le nom des objets liés. Il fournit à ListDecisions des lignes
détachées, les questions applicables et deux indicateurs de correspondance.
Les liens, documents et commentaires restent hors du port. La réponse HTTP
conserve uniquement les lignes sélectionnées, les compteurs globaux et la date.

Ce choix trie le registre entier même pour une recherche sélective. Mesurer le
coût sur un registre volumineux avant toute optimisation.

### Application au registre · ouvrir une fiche (A2)

Le contributeur retrouve le suivi, les documents et les corrections d’une décision
dans une même version. Workspace.ReadCurrent contrôle le périmètre et protège
la copie du suivi, des liens, des événements et des changements avant la
sérialisation HTTP. La fiche distingue un objet archivé d’un objet absent.
Les décisions liées fournissent uniquement leur identifiant et leur sujet.

Le GET /api/decisions/{id} omet désormais decision.creationToken. Cette valeur
technique reste dans le fichier pour que le rejeu du formulaire retrouve la
décision créée. Les clients externes doivent conserver leur propre jeton de
création. Aucun changement de schéma. Les commandes historiques
sont décrites ci-dessous.

### Vérification d’A2 sur les parcours engagés

La séparation se vérifie par les responsabilités et les dépendances. Le graphe
en mémoire reste commun aux parcours qui le consultent. Le fichier existant
reste lisible sans migration. Aucune nouvelle exigence de déploiement.

| Parcours | Règle et cas d’usage | Adaptation et preuve |
|---|---|---|
| Registre | DecisionRegister vérifie les transitions via IDecisionBook. ChangeDecision coordonne création, correction, signalement, maintien, clôture, remplacement et annulation. | Workspace et DecisionBook isolent les écritures. DecisionTests vérifie concurrence, rejeux, corrections, historique et reprise sur incident. |
| Projet et portefeuille | PlanningRules contrôle nature, criticité et preuves. PlanningCommands applique et journalise les changements. | ProjectEndpoints et PortfolioEndpoints traduisent les résultats. ProjectPageTests exerce les refus sans serveur. |
| Trajectoires | TrajectoryChangePolicy prépare les changements. ScenarioEdits contrôle les modifications et ServerReplacement porte la règle de duplication. | TrajectoryTests vérifie les copies profondes, les liens hérités et la relecture après trois demandes refusées. |
| Retour terrain | FieldReturns compare les versions et vérifie les champs modifiables. | FieldVersions conserve le calcul historique du jeton côté infrastructure. FieldReturnTests vérifie le refus du rejeu. |
| Groupes et origines | DynamicGroups valide les règles, GroupMembership contrôle le périmètre et détache les règles. OriginReview fournit les observations en lecture seule. | GroupTests et OriginTests vérifient les refus et la stabilité des résultats après modification. |
| Qualification, catalogue et impact | BatchPolicy, LineageReader, Analyzer et ProjectPage travaillent sur les données en mémoire. | Le contrôle des vues et la persistance restent dans les adaptateurs. QualificationTests, CatalogueTests, AnalysisTests et ProjectPageTests couvrent ces parcours. |

Les commandes du registre utilisent une copie des décisions consultées. Une
correction identique, un second signalement ou un jeton rejoué rendent la
réponse précédente sans sauvegarde. En cas de panne du fichier principal, la
décision en mémoire reprend sa version précédente. Le stockage JSON conserve
la trace déjà écrite dans le journal séparé pour que l’action suivante soit
enregistrée au bon rang. Une telle trace indique une tentative. Pour connaître
l’état effectif, consulter la version et l’historique de la décision.

Les contrôles de dépendances complètent les tests fonctionnels. Ils ne prouvent
pas une séparation physique de toutes les classes du monolithe. Lors de l’ajout
d’une propriété mutable aux scénarios, objets ou relations, adapter aussi la
copie profonde et son test.

## Rapprochement des identités Archi · Maintenance A2, action 4

L’importateur habilité décide si une fiche du référentiel et un élément du modèle représentent le même actif. Le nom ou un alias normalisé et le type permettent une proposition, même unique. Seul un choix explicite crée un rattachement.

[ArchiMatching](../../backend/src/AeTool.Core/ArchiMatching.cs) calcule en mémoire un refus, une demande de décision ou des correspondances validées. Le connecteur fournit le calcul du jeton à partir du XML, des propositions et des liens existants. La validation recalcule ces éléments avant écriture. Le connecteur traduit ensuite les identifiants et journalise les choix. Aucun changement de format du référentiel. Les types C# IdentityCandidate, IdentityQuestion, IdentityAnswers et IdentityReview passent dans AeTool.Core, avec les mêmes champs JSON.

Le bilan groupé conserve le motif de blocage. Les candidats et le jeton restent réservés au parcours individuel. Les anciens fichiers et sauvegardes peuvent encore contenir une revue. La durée de conservation reste à définir avec l’exploitation et le RSSI.

## Cohérence des couches

Maintenance A2, action 5. L’administrateur peut modifier les couches ou charger un métamodèle complet. Les deux opérations utilisent [LayerRules](../../backend/src/AeTool.Core/Catalogue/LayerRules.cs). La liste doit contenir au moins une couche. Clé et libellé sont obligatoires. Les clés sont sensibles à la casse et uniques après retrait des espaces de bord. Chaque type, même archivé, doit référencer une couche existante.

| Comportement | Édition | Import d’un fichier |
|---|---|---|
| Espaces en bord de clé | Retirés avant enregistrement | Refus pour éviter de renommer une clé référencée |
| Libellé et ordre | Libellé nettoyé et ordre de la liste | Libellé et valeur Order du format actuel conservés |
| Couche utilisée absente | Conflit HTTP 409 avec le référentiel | Fichier incohérent, HTTP 400. La référence doit être explicite avant désérialisation |
| Types utilisés omis | Les types restent en place | Copies archivées dans le candidat, contrôlées avant remplacement |

Le contrôle du fichier V1 précède la fusion avec les couches par défaut. La migration interne des extensions de propriétés seules reste possible. L’ouverture des référentiels locaux ne change pas.

[ImportMetamodel](../../backend/src/AeTool.Application/Catalogue/ImportMetamodel.cs) reçoit un candidat détaché. Seuls les indicateurs d’archivage des copies changent. Les listes et visuels partagés restent en lecture seule pendant la validation. Le contrôle de la matrice précède le remplacement et le journal de succès. Une sauvegarde de précaution peut avoir été créée à l’entrée de Workspace.Write, y compris en cas de refus. Elle reste soumise à la rotation habituelle.
