# Où modifier AE Tool ?

Partir de la décision à modifier. Lire la règle, puis le cas d’usage qui l’applique. Ouvrir la route pour le contrat HTTP et le test pour les effets attendus. Cette carte décrit le code en place et ses frontières encore partagées. Les [huit actions de maintenance](maintenance.md) indiquent les travaux prévus.

## Exemple · Un administrateur réordonne les couches

1. Le [paramétrage Angular](../frontend/src/app/pages/metamodel/layers-tab.ts) envoie la liste ordonnée. Le client ne décide pas si une couche est utilisée.
2. [MetamodelEndpoints](../backend/src/AeTool.Api/Endpoints/MetamodelEndpoints.cs) traite `PUT /api/metamodel/layers`. [AccessRules](../backend/src/AeTool.Api/Auth/AccessRules.cs) réserve l’écriture à l’administrateur.
3. [ReplaceLayers](../backend/src/AeTool.Application/Catalogue/ReplaceLayers.cs) appelle [LayerRules](../backend/src/AeTool.Core/Catalogue/LayerRules.cs). La règle retire les espaces, conserve la casse, refuse les clés vides ou en double et protège les couches référencées. Le cas d’usage remplace la liste et journalise uniquement en cas de succès.
4. [Workspace](../backend/src/AeTool.Api/Workspace.cs) porte la transaction. La route renvoie 400 pour une liste invalide, 409 pour une couche utilisée et 200 pour la liste acceptée.
5. Pour changer la règle, commencer par [MetamodelTests](../backend/tests/AeTool.Tests/MetamodelTests.cs). Pour le contrat, lire [MetamodelApiTests](../backend/tests/AeTool.Tests/MetamodelApiTests.cs). Pour `POST /api/metamodel/import`, [ImportMetamodel](../backend/src/AeTool.Application/Catalogue/ImportMetamodel.cs) conserve sur des copies les types utilisés absents du fichier, vérifie les couches avec la même règle puis contrôle la matrice. Voir les [différences entre édition et import](decisions/034-migration-modulaire.md#cohérence-des-couches).

## Exemple · Un valideur acte une décision

1. [DecisionEndpoints](../backend/src/AeTool.Api/Endpoints/DecisionEndpoints.cs) traite l’accès et la réponse HTTP. [ActDecision](../backend/src/AeTool.Application/Decisions/ActDecision.cs) passe par le même [port de transaction](../backend/src/AeTool.Application/Decisions/IDecisionTransaction.cs) que les autres commandes du registre.
2. [Workspace](../backend/src/AeTool.Api/Workspace.cs) exécute la commande sur une copie de travail sous verrou. [DecisionRegister](../backend/src/AeTool.Core/Decisions.cs) vérifie la version avant l’attestation. [DecisionEnactment](../backend/src/AeTool.Core/DecisionEnactment.cs) détermine le suivi à ouvrir.
3. Pour une citation, consulter [ArchitectureOpinion.ProjectForCitation](../backend/src/AeTool.Core/Opinions.cs) pour le statut et `DecisionRegister.OpinionProblem` pour le lien au projet. La donnée persistée reste identique.
4. Rejouer [DecisionTests](../backend/tests/AeTool.Tests/DecisionTests.cs) avec `--domaine Registre,Avis,AccessRules,Scope`. Distinguer une tentative déjà inscrite dans le journal séparé d’une décision effectivement enregistrée. Voir [ADR 034](decisions/034-migration-modulaire.md).

## Qui dépend de qui ?

Les flèches représentent les références de projets .NET. Les appels métier entre objets du SI sont décrits dans le référentiel lui-même.

~~~text
Angular ── HTTP ──► Api ──► Application ──► Core
                     ├────► Connectors ───► Core
                     └────────────────────► Core
~~~

- **Core** porte les concepts, les règles et le modèle partagé. Dans [Model.cs](../backend/src/AeTool.Core/Model.cs), Repository regroupe des collections mutables communes à plusieurs domaines. Ces domaines restent logiques et ne disposent pas chacun d’un stockage isolé.
- **Application** organise les cas d’usage par domaine. Pour le registre, [ChangeDecision](../backend/src/AeTool.Application/Decisions/ChangeDecision.cs) utilise un port transactionnel implémenté par Workspace. Pour les couches, la transaction fournit directement le modèle en mémoire.
- **Api** assemble les composants, vérifie les accès et réalise les écritures. **Connectors** lit et écrit les formats externes. Pour Archi, [ArchiIdentity](../backend/src/AeTool.Connectors/ArchiIdentity.cs) prépare les fiches, calcule le jeton et traduit les identifiants XML après validation par [ArchiMatching](../backend/src/AeTool.Core/ArchiMatching.cs).
- **Angular** organise les écrans dans [pages](../frontend/src/app/pages), les parcours dans [features](../frontend/src/app/features) et les composants génériques dans [design-system](../frontend/src/app/design-system). Partir du [routeur](../frontend/src/app/app.routes.ts) pour retrouver un écran.

## Parcours des quatre lots

Chaque ligne fournit un point de départ. Le dernier champ associe le nom exact du domaine à passer à `--domaine` et la décision à lire dans [les ADR](decisions/README.md).

| Lot et question | Données et règle | Cas d’usage ou adaptateur | Test · ADR |
|---|---|---|---|
| 1 · Qui maîtrise ce champ ? | Origine et autorité, [Mastery](../backend/src/AeTool.Core/Mastery.cs) | [OriginReview](../backend/src/AeTool.Application/Origins/OriginReview.cs), [route](../backend/src/AeTool.Api/Endpoints/OriginEndpoints.cs) | Origins · 036 |
| 1 · Quelle sélection exporter ? | Colonnes et propriétés, [ObjectTable](../backend/src/AeTool.Application/Catalogue/ObjectTable.cs) | [ExchangeEndpoints](../backend/src/AeTool.Api/Endpoints/ExchangeEndpoints.cs) | Export · 038 |
| 2 · Quels postes appartiennent à ce groupe ? | Critères et exceptions, [DynamicGroups](../backend/src/AeTool.Core/DynamicGroups.cs) | [GroupMembership](../backend/src/AeTool.Application/Groups/GroupMembership.cs), [route](../backend/src/AeTool.Api/Endpoints/GroupEndpoints.cs) | Groups · 034 |
| 2 · Peut-on remettre ce CSV à la CMDB ? | Profil, colonnes et aperçu, [CmdbExport](../backend/src/AeTool.Application/Sources/CmdbExport.cs) | [DownloadCmdbCsv](../backend/src/AeTool.Application/Sources/DownloadCmdbCsv.cs), [route](../backend/src/AeTool.Api/Endpoints/CmdbExportEndpoints.cs) | SourcesApi · 044 |
| 2 · Peut-on comparer les notes en comité ? | Impacts et preuves, [PlanningRules](../backend/src/AeTool.Core/PlanningRules.cs) | [PlanningCommands](../backend/src/AeTool.Application/Projects/PlanningCommands.cs), [portefeuille](../frontend/src/app/pages/portfolio.ts) | VueProjet · 031 |
| 2 · Que calcule-t-on pour un scénario ? | États et messages, [sheetNotices](../frontend/src/app/project-sheet-model.ts) | [Architecture par jalon](../frontend/src/app/pages/project-sheet.ts), [Choix et calendrier](../frontend/src/app/features/pilotage/dashboard.ts) | [project-sheet.test.ts](../frontend/tests/project-sheet.test.ts) · 039, 045 |
| 2 · Qui peut acter une décision ? | Décision et avis, [DecisionEnactment](../backend/src/AeTool.Core/DecisionEnactment.cs) | [ActDecision](../backend/src/AeTool.Application/Decisions/ActDecision.cs), [DecisionBook](../backend/src/AeTool.Api/DecisionBook.cs) | Registre · 033 |
| 2 · Quel avis conserver ? | Version de l’avis, [Opinions](../backend/src/AeTool.Core/Opinions.cs) | [OpinionReview](../backend/src/AeTool.Application/Opinions/OpinionReview.cs), [route](../backend/src/AeTool.Api/Endpoints/OpinionEndpoints.cs) | Avis · 039 |
| 3 · Que faire d’un retour Archi ? | [Rapprochement](../backend/src/AeTool.Core/ArchiMatching.cs) et [ArchimateExchange](../backend/src/AeTool.Connectors/ArchimateExchange.cs) | [Retour contrôlé](../backend/src/AeTool.Application/Qualification/ArchiReturn.cs), [import classique](../frontend/src/app/pages/imports.ts) | Import, ImportAll, ArchiPending · 017 |
| 3 · Comment modifier un dessin ? | Occurrences et liens, [EditDrawing](../backend/src/AeTool.Application/Drawings/EditDrawing.cs) | [Route](../backend/src/AeTool.Api/Endpoints/DrawingEndpoints.cs), [retour draw.io](../backend/src/AeTool.Application/Qualification/DrawingReturn.cs) | Composition, Drawio · 040 |
| 4 · Que rapporter du terrain ? | Périmètre et comparaison, [FieldPack](../backend/src/AeTool.Application/Trajectories/FieldPack.cs), [FieldScenario](../backend/src/AeTool.Application/Trajectories/FieldScenario.cs) | [FieldOfflineEndpoints](../backend/src/AeTool.Api/Endpoints/FieldOfflineEndpoints.cs), [OfflineFile](../backend/src/AeTool.Api/Offline/OfflineFile.cs), [panneau Angular](../frontend/src/app/features/trajectories/offline-panel.ts) | Terrain, HorsLigne, InterventionDataset · 041, 046 |
| 4 · Quel constat ciblé sur un remplacement ? | Correction d’un champ, [FieldReturns](../backend/src/AeTool.Application/Projects/FieldReturns.cs) | [FieldReturnEndpoints](../backend/src/AeTool.Api/Endpoints/FieldReturnEndpoints.cs) | FieldReturn · 041 |
| 4 · Peut-on publier le réalisé ? | Changements et dépendances, [StepPublishing](../backend/src/AeTool.Application/Trajectories/StepPublishing.cs) | [PublicationEndpoints](../backend/src/AeTool.Api/Endpoints/PublicationEndpoints.cs) | Realise, Publication, Terrain · 042, 046 |
| Transversal · Peut-on rouvrir le dossier ? | État connu, [ContinuityRule](../backend/src/AeTool.Application/Continuity/ContinuityRule.cs) | [LastKnownState](../backend/src/AeTool.Api/Storage/LastKnownState.cs), [stockage](stockage-protege.md) | Continuite, Storage · 043 |

## Où ranger les artefacts ?

| Besoin | Emplacement et règle de maintenance |
|---|---|
| Modifier une règle | Ranger le nouveau fichier auprès du domaine concerné. Nommer la décision ou l’action. Garder HTTP, accès disque et formats externes dans les adaptateurs. Déplacer un fichier existant lorsque le changement le justifie. |
| Prouver un comportement | Tests .NET dans [AeTool.Tests](../backend/tests/AeTool.Tests), domaines déclarés dans [Program.cs](../backend/tests/AeTool.Tests/Program.cs). Tests Angular dans [frontend/tests](../frontend/tests). Recettes automatisées et contrôles dans [outils](../outils). |
| Expliquer une décision durable | ADR numérotée ou amendement dans [decisions](decisions). Actualiser cette carte si le point d’entrée change. Pour un parcours utilisateur, mettre à jour le [guide](prise-en-main.md) et sa recette. |
| Reproduire un cas | Petites données fictives dans les tests. Démonstration transverse dans [Hydréane](../exemples/hydreane). Conserver les fichiers clients, copies, secrets et journaux réels hors du dépôt. |
| Transmettre le travail | [Suivi produit](avancement.md), [lot de maintenance](maintenance.md) et [reprise immédiate](en-cours.md) ont chacun une fonction distincte. Garder les échanges privés dans SOFIA. Ne pas versionner les sorties de compilation. |

Depuis la racine, remplacer les domaines par ceux de la ligne concernée.

~~~sh
dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine Metamodel,MetamodelApi,AccessRules,Scope,Views
(cd frontend && node --test tests/architecture.test.ts)
~~~

Pour la recette fonctionnelle, partir de la [recette produit](recette-produit.md), puis des recettes [CMDB](recette-cmdb.md), [vues](recette-vues.md) ou [Windows](recette-windows.md) selon le parcours.
