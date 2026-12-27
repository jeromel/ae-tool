# Recette produit

> Les campagnes de recette P0, P1 et P2 alimentent le [suivi des quatre lots](avancement.md). Elles ne changent pas leur nombre.

Une case cochée correspond à une vérification effectuée. Les cas ouverts restent à démontrer.

## P0 — Stockage protégé sur poste

- [x] [Pilote isolé](stockage-protege.md) du référentiel, journal et sauvegardes. Essais de mauvaise clé, altération, restauration et téléchargement.
- [x] Protéger les annexes internes et refuser un ancien instantané face à un inventaire récent. Le téléchargement de sauvegarde reste limité au graphe et au journal.
- [x] Transfert hors ligne, rotation par copie, refus de cible incomplète, reprise X.509 entre profils Linux et [mesures synthétiques](stockage-protege.md).
- [x] [Banc sur graphe fictif](stockage-protege.md#banc-de-qualification-sur-graphe-fictif) de 6 et 50 Mo sous Linux, trois essais par taille, contrôle de l’archive avant fusion et relecture après restauration.
- [ ] Avant données sensibles, éprouver le secours sur un autre PC, détecter un retour simultané du dossier et du trousseau, mesurer sur poste témoin et vérifier les échanges tiers selon [038](decisions/038-confidentialite-poste.md).

## P0 — Une seule fiche par serveur

Avant correction, le chargement du serveur CMDB MAT-01 puis de l’objet Archi id-srv produisait deux fiches SRV-APP-01 au lieu d’une.

- [x] Suspendre l’import XML classique avant d’écrire les objets quand une fiche correspond. Exiger une décision explicite.
- [x] Relier les deux identités. Recharger le XML puis relire le CSV. Conserver une fiche serveur et son code matériel, huit objets au total dans le modèle de test.
- [x] Retrouver id-srv sur l’élément et dans les relations de l’export XML.
- [x] Permettre deux homonymes distincts et bloquer une collision d’identifiants ou un rattachement devenu incompatible.
- [x] Qualité du référentiel — détecter les noms ou alias communs de même type, comparer les références et les liens. Recherche par code matériel et ouverture de fiche vérifiées dans Chromium à 1 920 × 1 080 sur une copie Hydréane avec un homonyme ajouté.
- [x] Fusion Archi et source tabulaire unique après aperçu administrateur. Test automatisé des relations, vues, propriétés, conflits, aperçu périmé et réimport. Confirmation, rechargement et annulation via API vérifiés sur une copie Hydréane dans Chromium.
- [x] Rediriger les impacts et changements prévus dans un scénario indépendant en brouillon. Projection du nouveau nom et du flux vérifiée par test. Sur copie Hydréane avec scénario de test, vérifier dans Chromium la liste des usages de SRV-DC-01 et la confirmation, puis contrôler les identifiants dans l’export JSON et annuler via API.
- [x] Trois instances, noms divergents sans alias, report, choix explicite entre deux impacts, conservation des références et annulation. Recette API et parcours Chromium sur données fictives.
- [x] Recette API draw.io et import en masse. Une version ambiguë reste à décider. Refus de reprendre une autre ligne, un fichier modifié ou un lot périmé. Chromium a ouvert le fichier initial, puis affiché le refus 409 après rejeu du lot sans changer le dessin.

Preuves reproductibles dans les tests [du connecteur](../backend/tests/AeTool.Tests/ArchiPendingTests.cs), [de l’API](../backend/tests/AeTool.Tests/SourcesApiTests.cs) et [des décisions côté interface](../frontend/tests/archi-identity.test.ts). Parcours également joué dans Chromium sur une base isolée. Aucun test sur une CMDB de production.

## P1 — Parcours Hydréane vérifiés en 1920 × 1080

- [x] Direction et chef de projet — partir d’un objectif, comparer les options et identifier la décision attendue.
- [x] Métier — suivre une donnée du processus aux applications et retrouver son responsable.
- [x] RSSI — partir d’un service exposé et retrouver les processus concernés et les personnes à prévenir.
- [x] Exploitation — dupliquer un serveur dans un scénario, contrôler les applications et les ports sur les flux.
- [x] Architecte — réconcilier le retour terrain, vérifier les écarts et retrouver l’historique.
- [x] Architecture backend — vérifier les dépendances entre domaine, cas d’usage et adaptateurs sur ces parcours.

### Rejouer les parcours

Sur une **copie jetable locale** en mode ouvert, charger dans cet ordre le XML Hydréane, le catalogue des données et flux puis les trajectoires PRJ-ITSM. Avec Playwright Python et Chromium installés, exécuter `python3 outils/recette-p1.py http://127.0.0.1:5080 --copie-jetable`. Adapter le port. Le script ajoute un brouillon et une écriture au journal. La variable facultative `CAPTURES` désigne un dossier existant réservé aux données fictives.

| Parcours | Résultat observé |
|---|---|
| Direction | Continuité des incidents → PRJ-ITSM → objectif de dix accusés sur dix → relais interne en mars puis cible de septembre à confirmer. La DSI doit décider de la mise en service. |
| Métier | Calculer les factures → Facture → Factures émises → circulation. Direction clientèle est responsable. Un accès seul ne prouve aucun sens de flux. |
| RSSI | DICT Express est exposé en HTTPS. La fiche désigne l’astreinte DPT et le RSSI. L’impact mène au traitement des déclarations de travaux. Le rôle métier lié au processus ne vaut pas consigne d’alerte. |
| Exploitation | VM-FACT-01 → VM-FACT-02. ONDINE et flux vers VM-FIN-01 sur TCP 1433, avec distinction des ports inconnus. |
| Architecte | Correction du nom et ajout de 192.0.2.9 sur la projection, puis relecture de l’historique après rafraîchissement. |

Les profils de navigation en mode ouvert ne prouvent aucun droit. Les tests API en authentification locale vérifient les rôles, le refus des constats périmés et les champs protégés. La qualification P0 reste nécessaire avant tout usage sensible.

### Dépendances contrôlées

Les adaptateurs HTTP appellent les cas d’usage de `Application/Projects` et `Application/Trajectories` pour la vision, le remplacement et le retour. Le domaine calcule la projection et les liens. Les endpoints de lecture existants utilisent aussi directement ProjectPage, StepGrid, LineageReader, SpaceReader et Analyzer dans Core. La séparation reste partielle, notamment pour la sérialisation JSON des modèles. Les contrôles de `frontend/tests/architecture.test.ts` vérifient les références internes et recherchent les dépendances techniques interdites dans les parcours concernés.

## P2 — Livraison

- [x] Rejouer la suite complète sur données fictives. Sous Linux, 733 tests backend, 254 tests frontend et sept scripts Chromium réussis. Les 28 tests de vues et tableaux de bord ont été rejoués après renforcement des assertions sur le ZIP.
- [x] Vérifier la [sauvegarde et la restauration](exploitation.md#3-restaurer), puis relire l’état enregistré.
- [x] Documenter les limites de la version et les vérifications sur poste restant à effectuer.

### Rejouer la qualification

Depuis la racine avec les dépendances installées, compiler l’interface et exécuter les tests sans filtre.

```sh
(cd frontend && npm run test:unit && npm run build)
dotnet run --project backend/tests/AeTool.Tests -c Release
```

Le contrôle des sources et les exemples supposent une sortie .NET sous le dépôt. Une copie des binaires dans un dossier temporaire extérieur ne suffit pas pour ces tests.

Les scripts Chromium `recette-impact.py` et `recette-pilotage.py` utilisent des réponses simulées. Les autres scripts dans `outils/` utilisent des serveurs locaux jetables. Employer une copie Hydréane pour la navigation, les écoutes, la qualification et le P1, et une instance vide distincte pour `recette-session-archi.py`.

### Contrôles de reprise

| Situation | Résultat attendu et vérifié |
|---|---|
| Archive standard téléchargée par un administrateur | Réouverture depuis un dossier vide sur le même hôte. L’objet et son historique reviennent à la date de la copie. |
| Lecteur, contributeur, valideur | Refus HTTP 403 pour la liste, la création, le téléchargement et la restauration. |
| Retour terrain suivi d’une correction puis d’une restauration | Nom et adresse IP sauvegardés retrouvés après relecture du disque. Les deux constats restent au journal. La saisie périmée est refusée et le serveur réel reste intact. |
| Archive illisible ou schéma futur | Refus de la restauration. Le référentiel courant reste disponible. |
| Pilote protégé | Sur le même hôte, vérification de la réouverture, de la restauration, de la rotation et des refus en cas de clé incorrecte ou d’altération. |

### Limites de livraison

- Le rapport `fouille.txt` localise les correspondances à relire sans recopier la valeur ou l’origine retirée. Le contrôle automatique ne dispense pas de relire les textes libres avant diffusion.
- Écart à arbitrer par le responsable produit au regard de la [décision 026 §4](decisions/026-essai-agregation-par-scripts-et-sites-statiques.md). Le détail des valeurs ignorées reste en mémoire pendant le contrôle. Seuls le nombre et les emplacements sont fournis au destinataire pour éviter d’identifier une fiche hors périmètre. Aucun second rapport nominatif n’est enregistré.
- Les essais utilisent les exemples et des données synthétiques. Les contrôles facultatifs sur un export Archi réel ou un ancien référentiel d’entreprise ne sont pas inclus.
- La compilation Windows native, le secours sur un second poste et les mesures sur le matériel cible restent à confirmer. Le [pilote de stockage protégé](stockage-protege.md) reste réservé aux données fictives.
- Une archive du référentiel ne sauvegarde ni les comptes, ni les profils de sources, ni les clés. Les exports destinés à des tiers nécessitent leurs propres mesures de protection.

## 1c — Retrouver une sélection et l’exporter

Dans **Référentiel → Tous les objets**, choisir une couche, un type, un état de validation ou rechercher un nom ou une valeur. **Enregistrer le filtre** télécharge un fichier JSON que l’on peut renommer. **Ouvrir un filtre** relit ces quatre critères et interroge le référentiel actuel avec les droits de la session. Le fichier ne contient aucun résultat. Il reste lisible en clair et la recherche peut être sensible. Conserver les fichiers dans un emplacement protégé et les supprimer après usage.

Un lecteur autorisé à voir tout le référentiel peut exporter les résultats de l’existant en CSV ou en Excel. La sélection comprend tous les objets répondant aux critères au moment du téléchargement, même au-delà des 300 lignes affichées. Sans critère, le fichier couvre tous les objets actifs. Les colonnes de propriétés proviennent uniquement des objets retenus. Les cellules Excel sont du texte pour conserver notamment les zéros initiaux. Le CSV neutralise les valeurs susceptibles d’être interprétées comme des formules.

- [x] Sur une copie locale Hydréane en mode ouvert, lancer `python3 outils/recette-exports.py http://127.0.0.1:5080` avec Chromium, Playwright et openpyxl. Comparer les identifiants des deux fichiers à la liste complète puis aux résultats après réouverture du filtre. Refuser un fichier incompatible sans changer la sélection.
- [x] Sous authentification locale, contrôler les réponses 401 sans session et 403 en accès métier, puis les seuls en-têtes fixes sur une sélection vide en lecture complète. Voir `ScopeTests` et `XlsxWriterTests`.

## 1d — Répartir les fiches à revoir

Dans **Qualité**, choisir un regroupement puis éventuellement un type. Ouvrir une ligne pour retrouver les fiches. Chaque fiche active visible compte une fois dans chaque regroupement. Le tableau interactif est disponible dans l’application hors aperçu et publication statique.

- La documentation doit contenir du texte. La complétude des champs obligatoires se calcule sur les seules fiches ayant au moins un champ exigé par le métamodèle. Elle mesure la présence des valeurs. La conformité reste contrôlée séparément.
- La fraîcheur mesure la part des revues des douze derniers mois, seuil inclus, parmi les revues datées au plus tard aujourd’hui. Les dates absentes et futures sont comptées séparément. Un tiret indique un dénominateur nul. Le rappel « À traiter » conserve sa propre règle sur la date d’entrée.
- Le responsable applicatif et le propriétaire des données sont deux champs distincts. Pour le propriétaire métier, les organisations sont reconnues par nom ou alias et, pour les applications et processus, par affectation directe. Une contradiction ou une ambiguïté reste à clarifier. Un texte non résolu reste visible.

Sur une copie locale Hydréane en mode ouvert, lancer `python3 outils/recette-qualite.py http://127.0.0.1:5080`. La recette compare chaque total à la liste, filtre un type et ouvre une fiche au clavier. Les cas limites sont dans QualityCoverageTests et coverage.test.ts.
