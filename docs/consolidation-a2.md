# A2 · Rendre l’export CMDB plus facile à modifier sans fragiliser les contrôles

**Pilote terminé · trois actions vérifiées.** Un seul lot technique rattaché à A2. Les quatre lots produit, les seize jalons et les compteurs du [suivi](avancement.md) restent inchangés. Le 3/3 constate la livraison des critères A1 à A3. Il ne mesure pas la qualité globale du code. Les notes sur dix évoquées en discussion ne constituent pas une mesure de référence.

## Pourquoi commencer ici

À la révision `1ae0b5b`, [CmdbExport](../backend/src/AeTool.Application/Sources/CmdbExport.cs) prépare déjà les données. [La route HTTP](../backend/src/AeTool.Api/Endpoints/CmdbExportEndpoints.cs) enchaîne encore la vérification de révision, le recalcul, la comparaison du jeton et la journalisation. Un changement de règle peut donc toucher simultanément le métier et le transport. Le gain recherché est concret. Pouvoir vérifier hors serveur qu’un aperçu périmé ne produit ni fichier ni journal de succès, et qu’un export accepté est tracé une seule fois.

Conserver le monolithe, le stockage, l’API, les formats, les droits et le fonctionnement sur poste courant. Données fictives uniquement. S3 et S4 gardent leurs propres recettes et leur priorité pour toute mise en service. Ce travail ne les valide pas.

## Trois actions dans l’ordre

| Action | État | Responsable et périmètre | Preuve de fin |
|---|---|---|---|
| CSV-1 · Établir le comportement actuel | Vérifiée · `a4a7b82` | Qualité, tests SourcesApi et VueProjet. Inventorier les cas déjà couverts et ajouter uniquement les manques. | Succès avec une seule trace, refus sans trace de succès après changement de secret ou de données exportées, refus en projection, propriété répétée après la ligne 20. Citer les tests et les lacunes. |
| CSV-2 · Isoler la décision d’export | Vérifiée · `7d7cbb7` | Développement, Application/Sources et CmdbExportEndpoints. Examiner le précédent ActDecision. Déplacer la règle de validation et la préparation de la trace dans le cas d’usage. | Tests sans HTTP ni disque pour acceptation et refus. Le métier ne dépend ni de Workspace ni d’ASP.NET. Même ordre de verrous source puis référentiel, contrôle et écriture atomiques. Aucun secret ni contenu de cellule ajouté au journal. |
| CSV-3 · Vérifier le gain | Vérifiée · `7d7cbb7` | Revue indépendante qualité et sécurité. Contrôler le diff, les tests de frontières et la recette Chromium. | Rejouer CSV-1. Vérifier que la route délègue la décision, que le fichier correspond à l’aperçu et que droits et non-conservation sont inchangés. Documenter le gain ou proposer le retrait du changement isolé. |

**Budget proposé** — deux séances de réalisation au maximum, puis une revue courte. Une seule équipe écrit à la fois. Après CSV-1, arrêter si les règles sont déjà testables isolément ou si le coût dépasse cette enveloppe. Si une migration, une modification du contrat public ou un élargissement des droits paraît nécessaire, suspendre et soumettre le choix au propriétaire. Tout défaut de confidentialité constaté doit être signalé immédiatement.

**Critère de clôture** — une règle d’acceptation peut être modifiée et testée dans la couche application sans changer le contrôleur. Comparer les tests avant et après et vérifier les garanties existantes. En cas d’arrêt anticipé, garder les tests utiles et consigner le motif sans déclarer les actions restantes réalisées.

Ne pas généraliser automatiquement à CreationPlan, Workspace, DrawioImporter ou au Repository partagé. Leur taille seule ne justifie aucune refonte. Réexaminer un autre parcours lors d’une évolution réelle si une règle dupliquée, une régression ou un couplage coûteux est démontré. Toute extension demande un arbitrage distinct.

## Bilan CSV-1

Dans `SourcesApiTests.cs`, les tests « CSV-1 » et « S4 CSV » partent d’un jeton renseigné, puis changent respectivement le nom du même objet et le secret du profil. Ils exigent un refus 409 sans pièce jointe ni trace de succès, puis une seule trace après téléchargement actualisé. Le test S4 vérifie aussi le refus en projection. Dans `ProjectPageTests.cs`, le contrôle de propriété répétée à la ligne 21 s’exécute désormais même sans Hydréane.

## Bilan CSV-2 et CSV-3

**Décision de clôture.** Conserver [DownloadCmdbCsv](../backend/src/AeTool.Application/Sources/DownloadCmdbCsv.cs). Avant le pilote, tester la décision exigeait un serveur HTTP. Le test CSV-2 de ProjectPageTests exerce désormais en mémoire le refus sans jeton, une révision ou une cellule modifiée, le projet vide et le succès. Il vérifie le contenu exact du fichier et l’unique trace, sans valeur de cellule ni secret. Les droits, les verrous et la traduction en réponse HTTP restent dans les adaptateurs. Aucun changement de format ni de déploiement.

L’urbaniste et la sécurité ont cadré CSV-2. Les revues indépendantes qualité et sécurité de CSV-3 ont confirmé le gain. Après la remarque qualité, le test compare le CSV complet au lieu de sa seule longueur. Le test de frontières surveille la comparaison du jeton, la génération du fichier et la journalisation dans la route. Il complète la revue sans garantir à lui seul la séparation des responsabilités.

Deux séances de réalisation et une revue courte réalisées. Consommation de tokens indisponible. Aucun autre parcours engagé. Pour toute extension, repartir d’une difficulté concrète et soumettre son coût au propriétaire.

## Relais Claude, Codex ou autre équipe

Suivre [la reprise](reprise.md) et [la coordination](equipes.md). Sur la révision commune, exécuter `python3 outils/mission.py A2 --mode recette` pour CSV-1 ou CSV-3, et `--mode realisation` pour CSV-2. Joindre ce mandat à la sortie du générateur après accord du propriétaire.

> Traite uniquement l’action autorisée de docs/consolidation-a2.md. Vérifie le SHA de départ et les fichiers réservés. Respecte AGENTS.md et SOFIA. Avant conception, recueille les orientations de l’urbaniste et la revue des risques par la sécurité. Sépare réalisation et revue. Réutilise les preuves existantes. En cas de limite, arrête-toi à un état reproductible et indique le prochain test précis. Ne change aucun compteur.

Contrôles selon l’action, depuis la racine, avec les prérequis de la [recette CMDB](recette-cmdb.md) pour Chromium.

~~~sh
dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine VueProjet,SourcesApi
(cd frontend && node --test tests/architecture.test.ts tests/cmdb-export.test.ts)
python3 outils/recette-csv-cmdb.py
python3 outils/verifier-avancement.py
git diff --check
~~~

L’intégrateur actualise ici l’état de l’action et dans [la note de reprise](en-cours.md) le relais succinct. Indiquer action, branche et SHA testé, fichiers réservés ou libérés, preuves, limites, coût observé si disponible et prochaine commande. Conserver les échanges privés dans SOFIA et les décisions structurantes expurgées dans les ADR.
