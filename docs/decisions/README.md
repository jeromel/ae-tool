# Décisions d'architecture

Chaque décision structurante de l'outil est consignée ici : le contexte, ce qui a été décidé, ce que cela entraîne,
et ce qui a été écarté. Une décision ne se modifie pas : on en écrit une nouvelle qui la remplace.

| N° | Décision | État |
|---|---|---|
| [001](001-metamodele-propre.md) | Un métamodèle propre à l'outil ; ArchiMate devient un format d'échange | Remplacée par la 017 |
| [002](002-roles-fonctionnels.md) | Les cas d'usage se branchent sur des rôles fonctionnels, pas sur des types | Acceptée |
| [003](003-authentification-et-roles.md) | Comptes locaux ou Entra ID ; les habilitations sont gérées dans l'outil | Acceptée |
| [004](004-stockage-fichier.md) | Stockage par fichier pour le pilote ; base SQL différée | Remplacée par la 011 |
| [005](005-sources-externes.md) | Sources externes : un moteur de rapprochement, des adaptateurs en lecture seule | Acceptée |
| [006](006-aucune-dependance-tierce.md) | Aucune dépendance tierce côté serveur | Acceptée |
| [007](007-vues-par-cas-d-usage.md) | Des vues générées par cas d'usage plutôt que des dessins importés | Acceptée |
| [008](008-cadre-dotnet-suit-le-sdk.md) | Le cadre .NET visé suit le SDK de construction ; .NET 10 pour un serveur | Acceptée ; pour la publication, choix du SDK remplacé par la 021 |
| [009](009-catalogue-donnees-flux.md) | Catalogue des données et des flux : deux niveaux de flux, sous-types par propriété, postes comptés par profil | Acceptée |
| [010](010-rapprochement-dessins-par-proprietes.md) | Rapprochement des dessins : les autres noms et l'identifiant de l'outil sont des propriétés | Acceptée |
| [011](011-stockage-fichier-generalisation.md) | Le stockage par fichier est conservé pour la généralisation ; remplace la 004 | Acceptée |
| [012](012-acces-reserve-a-des-personnes-nommees.md) | Données sensibles : des personnes nommées, un périmètre de lecture selon le besoin d'en connaître | Acceptée |
| [013](013-description-openapi-generee-sans-paquet.md) | La description OpenAPI est produite par l'outil à partir de ses routes, sans paquet ; cible : API publique de lecture | Acceptée |
| [014](014-maitre-juge-objet-par-objet.md) | Le maître se juge objet par objet ; un objet revenu d'Archi devient un objet d'Archi | Cible 017. Règle encore appliquée à la publication selon 042 |
| [015](015-relation-revenue-d-archi.md) | Une relation revenue d'Archi devient une relation d'Archi ; nom et description au compte rendu du premier retour | Point 1 remplacé par la 017 |
| [016](016-derogation-police-nunito.md) | Dérogation à la 006 : la police Nunito, un fichier OFL servi par l'outil, aucun appel externe | Acceptée |
| [017](017-outil-maitre-transpositions.md) | L'outil est maître de son référentiel ; Archi devient une transposition parmi d'autres ; remplace la 001 et la 014 | Acceptée sur le principe |
| [018](018-identite-entra-immuable-et-mode-strict.md) | Identité Entra ID par l'identifiant immuable dans un locataire fixé ; refus des personnes non habilitées par défaut | Acceptée |
| [019](019-destinations-des-sources-rest-fixees-par-le-serveur.md) | Sources REST : destinations fixées par le serveur, secret lié à sa destination, réponses bornées | Acceptée |
| [020](020-https-obligatoire-http-sur-autorisation.md) | HTTPS obligatoire hors du poste ; HTTP local seulement sur autorisation explicite | Acceptée |
| [021](021-publication-sur-outils-figes.md) | Publication sur outils figés, arrêtée par une faille élevée ; remplace un point de la 008 pour la publication | Acceptée |
| [022](022-application-portable-windows.md) | Exécutable portable Windows en fichier unique : interface incorporée, rien d'extrait, 127.0.0.1, données à côté, clé USB, runtime téléchargé à la construction, Releases GitHub publiques, sans signature | Acceptée |
| [023](023-points-d-acces-des-applications.md) | Points d'accès : interfaces applicatives pour les adresses, interfaces techniques pour les IP publiques (infrastructure) ; vues transverses fermées au périmètre « métier » | Acceptée |
| [024](024-proprietes-d-infrastructure-au-perimetre-metier.md) | Propriétés d'infrastructure : marque dans le métamodèle, valeurs retirées par la projection « métier » ; propriétés importées signalées tant qu'elles ne sont pas classées | Acceptée |
| [025](025-valeur-derivee-au-perimetre-metier.md) | Valeur tirée de l'infrastructure au périmètre « métier » : seulement si une décision la nomme ; l'échéance de support (date et état), jamais le socle | Acceptée |
| [026](026-essai-agregation-par-scripts-et-sites-statiques.md) | Refonte sur branche : tables publiées sous contrat (data product), deux sites statiques « tout » et « métier » ; moteur existant puis Python par module ; le site « métier » construit depuis sa seule table, fouillé par un test | Acceptée, amendée par la 029 |
| [027](027-contrat-des-tables-publiees.md) | Contrat des tables publiées (« tout » et « métier ») et correspondance des types du moteur avec le métamodèle fixe ; type « Autre » pour ne rien perdre ; propriétés non classées absentes du « métier » | Proposée, restreinte par la 029 (§8 abandonné) |
| [028](028-construction-en-un-geste.md) | Construire en un geste : tout construire, corriger sur un écran du site « tout » ; une veille sans port prend le fichier de saisie, l'ajoute et relance ; « Corriger » sur le poste du PO, « Proposer une correction » sur les sites diffusés ; dbt écarté | Abandonnée (029) |
| [029](029-recentrage-application-et-points-de-vue.md) | Recentrage : l'application reste le lieu de saisie ; cinq points de vue, une définition et deux sorties (« voir en tant que », dossier statique) ; reprise choisie de la branche de refonte ; métamodèle fixe plus tard ; connecteurs dans l'application, « Tout importer » | Acceptée (écran de composition reporté) |
| [030](030-import-bpmn-drawio-dans-le-referentiel.md) | Un processus dessiné en BPMN dans draw.io se charge dans le référentiel : étapes, enchaînements avec condition, passerelles (jonctions), couloirs, données ; l'ordre accepte les branches | Acceptée |
| [031](031-vue-projet-une-page.md) | Vue d'un projet sur une page : verdict et motif d'un scénario (provisoire et cible déduits), jalon après un autre projet, VPN en chemin traversé par association, points d'attention et écarts aux principes calculés sur le SI projeté ; cartographie par couche ; diffusion restreinte | Acceptée |
| [032](032-liens-a-traiter-et-tableaux-de-bord.md) | Tranche 1 du plan du 10/12 : propriété « lien » (https cliquable, chemin local copié, jamais servi, case d'export par lien), réglages du métamodèle (origines, protocoles, marque « annuaire ») ; page « À traiter » (« Revu le » à part, domaine déduit, départ du référent) ; tableaux de bord I1 à I4 en SVG, même calcul, lus par la vue | Acceptée |
| [033](033-registre-des-decisions.md) | Registre des décisions d'architecture, lot 1 : enregistrement à part, fermé à toute vue par construction ; statuts piste, rapportée, actée, remplacée, annulée ; suivi et réexamen (maintenir, remplacer, annuler, clôturer) ; droits sur les rôles existants ; version de concurrence ; schéma 13 avec garde contre un schéma plus récent ; scénarios : « cible déduite, à confirmer » dans 031b, intention explicite au lot 2 | Acceptée |
| [034](034-migration-modulaire.md) | Migration progressive du monolithe | Pilote |
| [035](035-referentiel-navigation.md) | Référentiel, navigation et lisibilité des pages | Pilote |
| [036](036-qualification-echanges.md) | Qualification progressive Archi et draw.io, BPMN et échanges CMDB | Orientation validée |
| [037](037-coordination-sofia.md) | SOFIA, cadrage préalable, nombre d’agents et conservation minimale | Acceptée |
| [038](038-confidentialite-poste.md) | Confidentialité élevée sur poste bureautique et interopérabilité | Exigence adoptée, solution à éprouver |
| [039](039-avis-d-architecture-et-comparaison-planifiee.md) | Avis d'architecture distinct de la décision, dans le dossier du projet ; comparaison planifiée des sources, sans application | Acceptée. Parcours 2d vérifié sur données fictives |
| [040](040-dessin-dans-l-outil.md) | Dessin dans l'outil et échange de fichiers à la place d'un éditeur draw.io intégré (EV-02) | Acceptée |
| [041](041-aller-retour-projet.md) | Emporter un scénario en brouillon, le modifier hors ligne et trier le retour | Acceptée |
| [042](042-publication-du-realise.md) | Constater le réalisé d'une étape et le publier dans l'existant | Acceptée |
| [043](043-retour-a-un-ancien-etat.md) | Signaler le retour d'un ancien dossier avec son ancien trousseau | Acceptée |
| [044](044-fiabilite.md) | Fiabilité des échanges et du constat | Mise en œuvre, recette externe en attente |
| [045](045-pack-intervention-reference-r2.md) | Un pack d’intervention unique au Dossier ; référence R2 et archivage de R1 | Direction produit acceptée ; précisée par la 046 |
| [046](046-dossier-terrain-retour-unique.md) | Dossier de terrain chiffré enrichi, voisins directs et retour à usage unique | Acceptée pour données fictives ; implémentation réalisée, revue qualité non réalisée après erreurs de passerelle et recette à faire |
