# Couverture du cahier des charges

> **Photographie historique de la version 0.15.0.** Pour statuer sur la livraison, utiliser le [tableau actuel](avancement.md) et la [matrice de preuves](matrice-produit.md).
>
> Depuis cet état, les avis d’architecture (EF-24, 2d), la fraîcheur par propriétaire (EF-53, 1d) et le registre des décisions (EF-54, 4b) ont été vérifiés sur les parcours convenus. La réouverture d’un filtre est vérifiée en 1c. Le choix de tout attribut reste partiel (EF-03).

État de la version 0.15.0 face à chaque exigence du cahier des charges (révision du 13 novembre 2026).
**Couvert** : fait et vérifié par un test ou par la recette dans un navigateur. **Partiel** : une partie manque, elle est nommée.
**Non fait** : rien n'existe. **À la DSI** : ne relève pas du code.

## Où en sont les lots

| Lot | État | Ce qui reste |
|---|---|---|
| 1, référentiel | **Livré**, avec une dérogation et trois exigences partielles | base relationnelle (ET-04, dérogation maintenue par la décision 011) ; filtres enregistrés (EF-03) ; export Excel (EF-04) ; fraîcheur par propriétaire (EF-53) |
| 2, CMDB et projets | **Livré** sur données fictives | raccordement à la CMDB réelle, suivi en S4 |
| 3, modélisation | **Livré** | ouverture dans Archi d'une vue composée, à essayer |
| 4, trajectoires | Vérifié sur données fictives, [suivi](avancement.md) | scénarios, steps, journal des décisions (EF-30 à 36, EF-54) |

## Besoins exprimés après le cahier des charges (15 novembre 2026)

| Besoin | Priorité | Lot | État | Précision |
|---|---|---|---|---|
| EV-01 Importer des schémas draw.io | 0 | 3 | Couvert (0.10.0), schémas BPMN (0.11.0) | fichiers `.drawio` (pages compressées ou non), formes ArchiMate de draw.io traduites par la matrice de transcodification, autres formes rapprochées du référentiel par leur libellé ; schéma conservé comme vue |
| EV-02 Dessiner dans l'outil avec draw.io intégré, à partir des objets du référentiel | 1 | 3 | Couvert par équivalence ([040](decisions/040-dessin-dans-l-outil.md)) | éditeur draw.io hébergé avec l'outil (aucun appel extérieur), bibliothèque de formes tirée du référentiel ; répond à EF-60, 62, 65, 67 |
| EV-04 Catalogue des données et des flux : où vit une donnée, par où elle passe | 1 | 2 | Couvert (0.15.0) | import du catalogue rapproché du référentiel ; parcours d'une donnée sur quatre bandes (données, applications et flux applicatifs, chaîne technique, hébergement) plus les profils de poste ; partages de fichiers ; comptage des postes de la CMDB par profil ; contrôles de cohérence ; registre des données personnelles ; une seule règle « flux de données » (`DataFlowRule`, 0.15.16) lue par l'espace Flux, le parcours et les contrôles : une extrémité d'un concept applicatif, protocole attendu hors fonctions. Preuve : test « règle « flux de données » » (étapes exclues, service et partage inclus, mêmes flux pour les trois lecteurs) ; 0.15.44 (anomalie du 28/11) : le parcours d'un objet métier suit les objets de données qui le réalisent, la fiche aussi ; « Voir le parcours » n'est proposé que là où il a un sens (pas sur un processus) ; test d'API fiche → parcours |
| EV-03 Étapes de transition et scénarios des projets, SI vu à chaque étape | 2 | 4 | Incrément 1 livré (0.13.0) : scénarios, étapes, changements sur toutes les couches, objets envisagés, SI projeté dans tous les écrans ; incréments 2 à 6 à venir | dessin des étapes et des scénarios par les chefs de projet et architectes ; vue du SI à une étape choisie ; scénarios par étape ; reprend EF-30 à 36 |
| EV-06 Voir l'entreprise par chaîne de valeur et par processus, couche au choix, étapes touchées par un objet | 2 | 3 | Partiel, première livraison réduite (0.15.30 à 0.15.32) | écran « Chaînes et processus » : étapes dans l'ordre du modèle, colonne « Toute la chaîne », chaînes sans étapes sans flèche ; couches capacités, processus (descente dans les sous-capacités), applications, serveurs (règle `HostedApplications`), projets ; étapes touchées par un serveur, une application ou un projet, avec le chemin (index inverse de la grille, `StepGrid`) ; panneau d'une étape ; processus découpés en étapes (qui, données avec le sens, applications) ; processus hors chaîne ; couleurs des domaines ; sans couche serveurs pour le lecteur « métier ». Preuve : tests C1 à C9 sur Hydréane. **Reporté** (arbitrage du 27/11) : couches « qui » et « données » au niveau de la chaîne, impact depuis une donnée, deux couches ensemble. Petit écran (une carte par étape), Échap et squelette de chargement en 0.15.33 ; C10 testé (réglages indépendants dans l'adresse). Reprise selon la revue de Camille du 27/11, §4.1 et §4.2, en 0.15.34 : une chaîne à la fois en onglets, « Hors chaîne » en dernier onglet, onglets marqués « ● N étapes » et première chaîne touchée ouverte d'office ; capacités toujours sous les chevrons, couche « Aucune » par défaut ; une ligne de noms dédoublonnés par couche, indirects regroupés et dépliables ; chevrons à pointe franche et flèche entre étapes. Preuve : tests de `chains-reading` (onglet ouvert, couches, dédoublonnage) et captures sur banc neuf. En 0.15.35 (§4.3, §4.5) : ligne « Touchée par » supprimée, « via » dans le chevron touché, porteur de l'impact encadré dans la ligne ; écran d'un processus `/processus/:id` (étapes ou une colonne, qui, données avec le sens, applications, « Fait partie de » cliquable vers la chaîne, une carte par étape sous 640 px), atteint depuis la couche Processus, le panneau d'étape, l'onglet Hors chaîne et la fiche (« Voir les étapes ») ; section « Processus par étapes » retirée de la page des chaînes. Preuve : test du cœur sur Hydréane (`StepGrid.Process`), tests de `chains-reading`, captures. En 0.15.36 (§4.4, §4.6) : légende limitée aux domaines de la chaîne affichée, en texte discret sous elle ; panneau d'étape à une ligne par objet, « Analyser l'impact » à droite. Preuve : test de `chainDomains`, captures. **À valider** : rendu de la reprise par Camille (§4.1 à §4.6). En 0.15.37 (note de Haussman du 28/11, §1 et §2) : CH10 résolu dans le jeu Hydréane (« Détecter et réparer les fuites » découpée en « Détecter les fuites » et « Réparer les fuites », une étape chacune) ; `capacite.nature` posée sur les 9 capacités de premier niveau, « Hors chaîne » distingue les 4 processus de support des 3 trous de patrimoine (C8) ; DICT Express hébergé chez son éditeur (§4 bis), l'infrastructure de la DICT n'est plus vide. Preuve : tests du jeu Hydréane mis à jour, captures. En 0.15.38 (seconde reprise, P1 : `review-chaines-0.15.36-camille` E1 à E4, E9, E10) : noms insécables, séparateur collé au nom, cadre du porteur entier ; colonnes égales, chevrons de hauteur fixe, « ● touchée · via … » en bande sous le chevron ; impression des étapes, de la couche et des groupes dépliés, liens d'action masqués ; menu replié d'office sous 640 px sur tous les écrans ; impact hors chaîne (résumé, onglet ouvert, étape et chemin par processus touché, `StepGrid.TouchedOffChainSteps`) ; applications d'une sous-capacité ou d'un service directes ; sens des données en toutes lettres (CH8). Preuve : test du cœur (VM-SIG-01 → DICT › Localiser via ATLAS SIG), tests de `chains-reading`, captures sur banc sans empattement à 1440 et 390 px et en impression ; 0.15.39 (seconde reprise, P2 : E5 à E7, E11, E12, R1 à R3 de `review-rendu-0.15.37-0.15.38-camille`) : onglets sur une ligne, listes déroulantes « Chaîne » et « Couche » sous 640 px ; colonnes d'une chaîne sans étapes dans l'ordre alphabétique français (`Text.Order`, la globalisation invariante triait au code de caractère) ; en tête du processus, « Ouvrir la carte » sur la ligne de la place, capacité et domaine (hors chaîne), « Rend le service », « Déclenché par » ; données en deux lignes « Lit » et « Écrit » ; chevrons du processus identiques à ceux de la chaîne ; « Rattacher » et « Renseigner » réservés à qui peut modifier ; « · » rattaché au nom qui précède ; marges d'impression 15 mm. Preuve : test du cœur (DICT : service, capacité et domaine, événement ; Épurer avant Valoriser), tests de `chains-reading`, captures en contributeur et en lecteur, PDF ; 0.15.40 (P3 : E8, R4, C13 à l'impression) : domaine choisi en gras, anneau de focus des couches au clavier seulement, « Serveur » au lieu de « Nœud » dans le résumé d'impact, intitulés de ligne du processus alignés sur les valeurs, « Toute la chaîne » à la hauteur des chevrons ; chaîne et processus imprimés en A4 paysage sur une seule sorte de page (en-tête compris, le portefeuille en profite), chevron qui grandit plutôt que de laisser déborder un nom ; « Non renseigné » en italique. Preuve : test de `impactTypeLabel`, PDF paysage, impression émulée étroite ; 0.15.41 (R5) : le « · » colle à la fin d'un nom encadré sur deux lignes, le cadre du porteur devient un contour ligne par ligne ; 0.15.42 (R5, forme de Camille) : le porteur est surligné (fond, texte en couleur d'accent, souligné à l'impression), d'un seul passage sur deux lignes, le cadre réservé à l'objet désigné ; 0.15.43 (EV-06 point 3, avant la séance DICT) : ligne « Serveurs » sur l'écran d'un processus, serveur le plus proche de chaque application, « hébergé chez l'éditeur » pour une application SaaS (`asset.origin`), « Non renseigné » sinon, rien pour le lecteur « métier » hors le bandeau d'accès. Preuve : tests du cœur (C16 DICT, cas mixte, C17), captures technique et métier, PDF paysage (C18) ; 0.15.45 : impact hors chaîne lu dans les colonnes calculées, service applicatif compris (I1, I2) ; 0.15.46 à 0.15.48 (revue de navigation du 28/11) : balayage de chaque route et de chaque lien sur trois profils, test d'API qui ouvre chaque écran avec un objet de chaque type, test des liens vers les routes, page introuvable, actions de la fiche selon le type et un nom par destination (inventaire de Camille), « Serveur » au lieu de « Nœud » |
| EV-09 Des écrans qui se présentent comme des diapositives (thème, Chaînes et processus) | 2 | 3 | Partiel, 0.15.49 livrée en deux commits, à recetter | Bloc 1 (`3eb3690`) : thème de la planche de Camille sur toute l'application (jetons `--dom-1` à `--dom-9` et `--dom-N-sur`, couleurs en dur passées en variables, Nunito servi localement et réversible par `--police` (décision 016), `--echelle`, touche F, page introuvable) ; N9 libellés des propriétés. Bloc 2 : `/chaines` en diapositive (nature et points d'avancement, titre, réglages en pastilles, ← → entre chaînes, chevrons numérotés, étape touchée en accent et les autres estompées, capacités en cartes pastel à barre vive, applications en pastilles et porteurs en jaune doux, tuile d'impact « X touche N étapes sur M », « Pour toute la chaîne » en pointillés, diapositive d'une étape avec ← → et Échap, tiroir « + N ») ; `/processus/:id` en cartes par étape (qui, Entre, Sort, « lu » et « écrit » au survol, application, Tourne sur : nuage chez l'éditeur ou serveur, dessinés en CSS ; bande Démarre / Produit ; domaine en pastille) ; feuille `slides.css` ; 390 px et impression paysage. T4 : ▸ ▾ ⚠ ✓ dessinés en CSS (absents de Nunito et des polices de repli du banc), ⇄ → ↔ ; T5 : vues en mode « Lisible » aux couleurs du thème par couche (`archi-layer.ts`, concept ArchiMate servi par la vue), Nunito et graisses 800/600, mesure des noms dans la police du thème ; « Comme dans Archi » inchangé ; trois jaunes hors règle passés en accent ou en `--warn`. Témoin de construction : version **et** empreinte des sources de l'interface (`build.sh`, `lancer.sh`), un changement de sources sans changement de version reconstruit. Preuve : tests de `archi-layer` (3), 111/111 côté interface, 420/420 côté serveur ; captures `captures-livraison-0.15.49/b1` à `b15` (1920, 1440, 390 px, impression) prises sur un build d'empreinte vérifiée. **À valider** : P1 à 3 mètres sur un vidéoprojecteur, P3 avec un visiteur réel, P4 jugement du PO ; rendu par Camille ; `build.ps1` et `lancer.ps1` (empreinte) non exécutés, pas de PowerShell sur le banc. **Non fait** : P6 (référentiel), accueil, carte des capacités, impact et parcours en diapositive (lots suivants) |
| EV-14 Instruire un projet d'outil en partant du processus : créer et modifier un processus dans la vue en couloirs (lot 3, tranche 1a) | 2 | 3 | Partiel, tranche 1a livrée en local (`871320b` à `b63fbe6`), à recetter | plan de création (`CreationPlan`) : reconnaissance par le nom puis par les autres noms (`ae.alias`), états reconnu / à choisir / nouveau, type fixé par la place, une écriture, journal, objets « Proposé » ; API de simulation (n'écrit rien) et d'application (422 tant qu'une ligne est à choisir), complétion ; tiroir « Ajouter ou modifier une étape » sous la vue en couloirs (« + » entre deux colonnes, clic sur une colonne, position, phase, acteurs, application ou service, données lues et écrites, tâches, automatique), marque de chaque valeur et bilan ; rupture jamais déplacée en silence ; « Nouveau processus » (nom, capacité) puis vue vide ; donnée lue « lu : » sur la bande Données hors flèche entrante. Preuve : 7 tests du moteur dont l'aller-retour du formulaire prérempli sur toutes les étapes d'Hydréane (rien ne change), test d'API (droits, 422), tests de `step-form` et `readData` ; recette dans un navigateur sur référentiel vide et sur le DICT à 1920 et 1440, 38 vues parcourues sans erreur (`captures-livraison-lot3-1a`). **À valider** : rendu par Camille (tiroir, « Nouveau processus » sans maquette). **Non fait** : tranche 1b (collage d'une liste), saisie directe dans les cases, déplacement et suppression d'étapes, déclaration des ruptures |

## Exigences fonctionnelles

| Exigence | État | Précision |
|---|---|---|
| EF-01 Créer, modifier, archiver un objet | Couvert | fiche d'objet et « Nouvel objet » ; ce qui vient d'Archi se modifie dans Archi |
| EF-02 Relier par une relation autorisée | Couvert | couples source → cible contrôlés par le serveur |
| EF-03 Rechercher, filtrer sur tout attribut, enregistrer un filtre | Partiel | recherche par nom sans accents, filtres par couche, type et état, questions prêtes par espace, adresse partageable ; **manquent** le filtre sur un attribut quelconque et l'enregistrement d'un filtre |
| EF-04 Import et export en masse, CSV ou Excel | Partiel | export CSV ; import CSV ou Excel par les sources externes, avec rapprochement ; **manque** l'export Excel |
| EF-05 Propriétaire, source, dernière mise à jour | Couvert | sur la fiche |
| EF-10 Fiche par application | Couvert | attributs portés par des propriétés du métamodèle, reprises du classeur |
| EF-11 Notation selon la grille paramétrée | Partiel | criticité métier, critères C1 à C4, preuves ; **manque** la séparation « qui note quoi » entre métiers et DSI |
| EF-12 Décision de comité, date, instance | Partiel | décision retenue ; **manquent** la date et l'instance (l'historique donne la date de saisie) |
| EF-13 Signaler les risques | Partiel | portés par les propriétés du classeur et par la règle de garde ; pas d'alerte dédiée |
| EF-14 Liste, matrice valeur et technique, par échéance | Partiel | liste et quadrant ; **manque** la restitution par échéance |
| EF-20 Fiche projet saisie ou synchronisée | Partiel | un projet est un objet : saisi, ou importé d'Archi ; synchronisation par fichier seulement |
| EF-21 Objets impactés et nature de l'impact | Couvert | |
| EF-22 Adhérences | Couvert | objets partagés et objets directement liés |
| EF-23 Matrice des adhérences | Couvert | |
| EF-24 Avis d'architecture | Non fait | |
| EF-30 à EF-36 Scénarios et steps | Parcours principal couvert | jalons 4a à 4d du [suivi](avancement.md), détail de chaque exigence à revoir pour la clôture de version |
| EF-40 Accueil par profil | Couvert | questions et chiffres selon le profil choisi |
| EF-41 Matrices croisées | Couvert | par relation ou par imbrication dans une vue |
| EF-42 Graphe de dépendances navigable | Partiel | relations navigables et analyse d'impact à profondeur réglable ; pas de dessin de graphe |
| EF-43 Analyse d'impact amont et aval | Couvert | |
| EF-44 Export de toute vue en CSV, Excel, PDF | Partiel | objets en CSV, vue au format ArchiMate ; ni Excel ni PDF |
| EF-50 Annuaire d'entreprise et quatre rôles | Couvert, **à valider** | comptes locaux vérifiés ; Entra ID écrit mais jamais essayé sur un locataire. Écarts : les rôles sont gérés dans l'outil et non par groupes Entra (décision 003) ; pas de compte local de secours en mode Entra |
| EF-51 Circuit de validation | Couvert | |
| EF-52 Historique : qui, quand, avant, après | Couvert | |
| EF-53 Complétude et fraîcheur par type et par propriétaire | Partiel | complétude et conformité par type ; **manquent** la fraîcheur et la ventilation par propriétaire |
| EF-54 Journal des décisions d'architecture | Non fait | lot 4 |
| EF-60, 62, 65, 66, 67 Édition graphique, export d'image | Couvert | réorganisation des vues : déplacer, redimensionner, organisation automatique, disposition gardée aux réimports et exportée vers Archi ; vue créée et composée dans l'outil, alignement, ajouts d'une étape, exports PNG, SVG et PDF ; EV-02 par équivalence (040) |
| EF-61 Un objet, plusieurs diagrammes | Couvert en lecture | |
| EF-63 Visuel du type, visuel propre à l'élément | Couvert | |
| EF-64 Colorer selon un attribut | Couvert | calques |
| EF-68 Conversion d'un diagramme vers Archi | Couvert | export d'une vue |
| EF-69 Règle de repli pour un type sans équivalent | Couvert | concept de repli et propriété marqueur, réglables dans la matrice |

## Interfaces

| Système | État | Précision |
|---|---|---|
| Archi | Couvert | import rejouable, export, aller-retour sans perte vérifié sur le modèle réel |
| CMDB par API REST | Partiel, **à valider** | lecture par l'API (client générique réglable) et rapprochement par identifiant écrits et testés contre un serveur simulé ; jamais essayés sur une CMDB réelle ; déclenchement manuel, pas de synchronisation planifiée |
| Outil de gestion de projet | Par fichier | export CSV ou Excel rapproché comme toute source |
| Annuaire | Partiel | flux « authorization code » avec PKCE et lecture de l'identité sur Graph ; pas de lecture des groupes |
| API de l'outil | Partiel | l'interface n'utilise que l'API REST ; **manque** sa description OpenAPI |

## Exigences techniques

| Exigence | État | Précision |
|---|---|---|
| ET-01 .NET à support long, OpenAPI, Angular supporté | Couvert | .NET 10 et Angular 22 ; description OpenAPI 3.1 produite par l'outil, `GET /api/openapi.json` (décision 013) : 121 opérations avec leur rôle minimal ; preuve : tests « Description OpenAPI » (chaque route décrite, rôle identique à la table des habilitations). Réponses non typées tant qu'une route ne déclare pas `Produces<T>()` |
| ET-02 Un module par domaine | Couvert | |
| ET-03 Cœur indépendant | Couvert | |
| ET-04 Base relationnelle | **Dérogation** | dérogation maintenue, seuils suivis (décision 011, qui remplace la 004) : stockage par fichier conservé pour la généralisation ; l'administrateur suit les quatre seuils de révision |
| ET-05 Pas de composant lourd | Couvert | un processus, un dossier |
| ET-10 Spécifications et tests dans Git | Couvert | |
| ET-11 Tests automatisés | Couvert | 492 tests du serveur et 140 de l'interface (0.15.50) ; les scripts échouent si un test échoue ; pas de chaîne d'intégration continue |
| ET-12 Analyse statique et formatage | Partiel | avertissements du compilateur bloquants ; pas de règle de formatage automatisée |
| ET-13 Revue par une seconde personne | **À la DSI** | le code a été produit avec une IA : la revue humaine reste entièrement à faire |
| ET-14 Documentation minimale | Couvert | prise en main, architecture, décisions, exploitation, installation, sécurité |
| ET-20 Registre des dépendances | Couvert | aucune dépendance tierce côté serveur (décision 006) |
| ET-21 Bibliothèque tierce isolée | Sans objet | aucune bibliothèque de diagrammes : le rendu est écrit dans l'outil |
| ET-22 Versions verrouillées, SBOM | Couvert | `package-lock.json` ; nomenclature CycloneDX régénérable |
| ET-23 Recherche de vulnérabilités | Partiel | faite à chaque livraison par le script, sur tous les paquets npm (construction comprise) : une faille élevée ou critique la bloque (décision 021) ; le contrôle hebdomadaire est un geste d'exploitation. Au 14 novembre 2026 : aucune faille connue |
| ET-24 Mises à jour planifiées | À la DSI | une montée de version .NET ne demande aucune modification du code (décision 008) |
| ET-30 Hébergement interne | Couvert | aucune donnée ne sort |
| ET-31 Aucun flux vers l'OT | Couvert | |
| ET-32 Authentification unique, rôles, journalisation | Couvert, à valider | voir EF-50 |
| ET-33 Chiffrement, secrets, OWASP ASVS | Partiel | 0.15.50 (SEC-01, neuf constats corrigés, `securite.md`) : HTTPS imposé hors du poste (décision 020) ; destinations des sources REST fixées par le serveur et adresse jointe contrôlée, secret lié à sa destination, réponses bornées (019) ; identité Entra par identifiant immuable, mode strict (018) ; lecture XML bornée ; secrets hors du code ; auto-évaluation seulement, Entra réel et IIS non recettés |
| ET-34 Homologation | À la DSI | |

## Données

| Exigence | État | Précision |
|---|---|---|
| ED-01 Export complet | Couvert | JSON : objets, relations, métamodèle, historique |
| ED-02 Export ArchiMate | Couvert | export complet ; export B « Pas encore dans Archi » (0.15.25) : objets validés créés ici et leurs relations, objets d'Archi cités par identifiant, type et nom, sans dossiers ni vues ; la liste se vide au réimport du modèle maître. Preuve : tests « pas encore dans Archi » (fusion simulée puis réimport). **À valider** : fusion avec Archi réel, les deux cases cochées et décochées |
| ED-03 Identifiants stables | Couvert | |
| ED-04 Source maître, donnée synchronisée non modifiable | Couvert | l'écran grise le champ et nomme son maître ; le serveur refuse la modification. Décision 014 (0.15.17) : le maître se juge objet par objet (une propriété déclarée par Archi se saisit sur un objet créé ici), un objet revenu d'Archi devient un objet d'Archi, le compte rendu d'import liste chaque valeur saisie ici remplacée ou effacée. Preuve : tests « décision 014 » (import) et « propriété déclarée par Archi sur un objet créé ici » (maîtrise). Décision 015 (0.15.23) : une relation revenue d'Archi devient une relation d'Archi, catalogue compris ; nom et description au compte rendu du premier retour. Preuve : tests « décision 015 » et aller-retour Hydréane. **À valider** : non essayé avec Archi réel |
| ED-05 Propriétaire nommé | Partiel | champ « Responsable », non obligatoire |
| ED-06 Test de réversibilité | Couvert | fait le 14 novembre 2026 : export complet, démarrage d'une instance vierge sur ce fichier, état identique |
| ED-07 Accès restreint aux données sensibles | Partiel | décision 012 : périmètre de lecture « sans l'infrastructure » (couche technique et rôle infrastructure, OT compris), par défaut pour tout lecteur, ouvert compte par compte par l'administrateur ; filtre appliqué dans `Workspace.Read`, état projeté compris ; scénarios, trajectoires, comptes rendus d'import et exports complets fermés à ce périmètre. Preuve : tests « Périmètre de lecture « métier » » (balayage des 54 routes de lecture sur Hydréane, existant et état projeté ; toute lecture servie sans le filtre est relevée) ; le parcours n'annonce au lecteur « métier » aucune lacune ni aucun compteur qui ne tienne qu'à son accès (0.15.15, recette R8, test « le parcours n'annonce aucune lacune… ») ; même règle sur la cohérence du catalogue, les questions « reliées à rien » et « utilisées par aucune application », la colonne « Sans relation » et les données personnelles (0.15.21, tests « périmètre métier : la cohérence du catalogue… » et « …une application ou une donnée qui a perdu une relation… »). **Non fait** : les propriétés qui décrivent l'infrastructure sur un objet métier ou applicatif (hébergement, base de données, produit et version) restent lisibles (recette R9, arbitrage PO 27/11, règle de reconnaissance attendue de Colbert). **À valider** : le réglage Entra ID « affectation obligatoire » (`installation.md`) n'a pas été essayé sur un locataire réel. Cloisonnement entre métiers : différé (décision 012, point 4) |
| ED-08 Clause SaaS | Sans objet | |

## Exploitation

| Exigence | État | Précision |
|---|---|---|
| EX-01, 02, 06, 07, 08 Organisation | À la DSI | |
| EX-03 Environnements séparés, déploiement reproductible | Partiel | scripts de livraison ; pas de chaîne automatisée |
| EX-04 Sauvegarde quotidienne, restauration testée | Couvert | sauvegardes de l'outil et procédure ; la sauvegarde du dossier par l'infrastructure reste à mettre en place |
| EX-05 Supervision | Partiel | sonde de disponibilité ; les rapprochements étant manuels, il n'y a pas d'échec de synchronisation à superviser |

## Recette technique demandée par le cahier des charges

| Contrôle | Résultat |
|---|---|
| Import rejoué sans doublon | vérifié par les tests, sur le modèle Archi réel |
| Export complet puis réimport | vérifié le 14 novembre 2026 |
| Restauration de sauvegarde | vérifiée dans un navigateur : la restauration rend l'état d'avant l'opération |
| Fichier piégé à l'import (draw.io, xlsx) | refusé au-delà de 50 Mo décompressés, plafond cumulé sur tout le fichier : vérifié par les tests sur des fichiers fabriqués (0.15.4) ; revue humaine à faire (ET-13) |
| Rapport de vulnérabilités | `npm audit` : aucune faille connue au 14 novembre 2026 ; serveur sans dépendance tierce |
