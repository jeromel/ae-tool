# Proposition — simplifier les scénarios et unifier l’intervention terrain

**Statut : proposition historique, direction produit partiellement ratifiée.** Sur accord explicite du propriétaire du produit, les principes « consigner sans comité, publier après validation », « pack unique au Dossier » et « auteur et date d’intervention obligatoires » sont retenus. La référence [R2](avancement.md) reste active à **0/4**, avec R2-A partiel ; [R1 est archivée](archives/avancement-r1.md). Les implémentations techniques R2-B/C/D de `fa90fc8` et `5aa3333` ne valent pas recette. Les avis urbaniste, architecte, sécurité et UX ont depuis été rendus ; la revue qualité n’a pas abouti après trois erreurs `bad gateway` et la recette humaine reste à faire. L’état courant est dans [en-cours.md](en-cours.md) et [la décision 046](decisions/046-dossier-terrain-retour-unique.md) ; les paragraphes ci-dessous conservent la proposition et ses arbitrages à leur date.

## 1. Besoin exprimé

Le besoin n’est pas de multiplier les exports, mais de suivre une intervention de bout en bout :

1. proposer une architecture dans un scénario ;
2. emporter un paquet lisible et modifiable ;
3. intervenir sur site, parfois sans comité d’architecture préalable ;
4. constater ce qui a réellement été fait, y compris lorsque cela diffère du plan ;
5. revenir avec une copie amendée, la comparer à l’existant actuel et la faire arbitrer ;
6. ne publier dans le référentiel qu’après une validation explicite.

Le cas de référence est le passage de **deux serveurs existants à trois serveurs après intervention**, avec un nouveau serveur, de nouvelles propriétés et des flux complétés ou différents.

Les personnes qui utilisent ce parcours ne sont pas nécessairement architectes d’entreprise. La navigation, le vocabulaire et les écrans doivent donc être compréhensibles sans connaître ArchiMate, TOGAF ou le fonctionnement interne des projections.

## 2. Constats sur la version initiale et corrections R2-A

Les constats de cette section décrivent la base `69dd1da`, sauf mention explicite d’une correction R2-A. Ils ne décrivent pas tous le code livré dans la PR #5.

### Deux exports répondent à deux usages, désormais nommés séparément

- **Architecture par jalon › Exporter en lecture seule (ZIP)** produit un site statique de consultation. Son périmètre repose sur les scénarios retenus et leurs voisins (`backend/src/AeTool.Core/ProjectPage.cs:154`, `backend/src/AeTool.Api/ViewExport.cs:40`).
- **Trajectoires › Constat hors ligne — champs limités** produit un extrait chiffré limité à quelques champs d’un brouillon (`backend/src/AeTool.Application/Trajectories/OfflineScenario.cs:35`).
- L’ADR 041 indique déjà que le ZIP de consultation ne convient pas à l’aller-retour modifiable (`docs/decisions/041-aller-retour-projet.md`).

Sur la base initiale, ces formats étaient présentés sans explication de leur destination. R2-A rend leurs libellés et leur contenu explicite ; le pack unique reste la cible de R2-C.

### Le constat terrain est éclaté entre plusieurs fonctions

- Le retour dans l’application normale ne couvre que le nom et, sous conditions, l’adresse IP d’un **remplacement de serveur** dans un brouillon (`backend/src/AeTool.Application/Projects/FieldReturns.cs:17`).
- Le retour hors ligne 041 couvre dates, descriptions, noms d’objets envisagés et notes, pas les propriétés techniques, les flux ou les vues.
- Le nom de l’auteur hors ligne est facultatif et seulement déclaré.
- Le retour 041 modifie le même brouillon ; il ne crée pas une copie du réalisé liée au plan initial.

### La décision de comité et le réalisé sont trop liés

P3 à P6 et le périmètre de l’export statique utilisent les scénarios **Retenu** (`backend/src/AeTool.Core/ProjectPage.cs:48`, `backend/src/AeTool.Core/ProjectPage.cs:170`). Un brouillon ou un scénario proposé peut être visible dans le Dossier tout en laissant les analyses et l’export vides.

Cela empêche de distinguer simplement :

- une solution proposée ou retenue par un comité ;
- ce qui a effectivement été constaté sur site ;
- ce qui a été publié dans l’existant.

Une intervention sans comité doit pouvoir être **consignée**. Cela ne doit pas signifier qu’elle est automatiquement retenue ou publiée.

### La copie perd le lien de provenance utile au retour

La copie actuelle reçoit de nouveaux identifiants et redevient un brouillon (`backend/src/AeTool.Application/Trajectories/ScenarioEdits.cs:189`). Le lien `StartScenarioId` sert à hériter les changements d’une variante ; il ne doit pas être détourné pour représenter un retour terrain.

Il manque une provenance distincte : scénario d’origine, export d’origine, empreinte de départ, auteur, date d’intervention et fichier de retour.

### La lecture est trop technique et peu uniforme

- Les intitulés P2 à P6 exposent la structure interne de la page plutôt que la question de l’utilisateur (`frontend/src/app/pages/project-sheet.ts:102`).
- P4 demande de composer plusieurs couches avant de comprendre le dessin ; le SVG et ses petits textes ne remplacent pas une liste lisible.
- Sur la base initiale, P6 pouvait rester muet ou déclarer des contrôles vérifiés sans scénario retenu. R2-A affiche désormais « non calculé pour ce scénario » et ne calcule P6 que sur des étapes retenues projetées.
- Le projet expose plusieurs onglets proches — Objectif et impacts, Choix et calendrier, Dossier et impacts, Architecture par jalon, Avis, Fiche (`frontend/src/app/pages/project-header.ts:20`).
- Les cartes, pastilles, tableaux, boutons et retours de Chaînes et processus ne sont pas réutilisés de manière uniforme dans le pilotage et la page projet.

## 3. Cible proposée : un dossier, un pack, des états explicites

### Un point d’entrée principal

Dans **Dossier et impacts**, une section **Intervention terrain** regroupe :

- **Préparer le paquet** ;
- **Emporter le pack d’intervention** ;
- **Rapporter le constat terrain** ;
- **Comparer prévu, constaté et existant** ;
- **Demander une publication**, action distincte et soumise aux droits.

**Architecture par jalon** reste une page d’analyse en lecture. Son export statique ne doit plus être l’action principale du parcours. Pour éviter une régression, il peut être conservé comme action secondaire **Publier une lecture**, hors du pack d’intervention, après arbitrage du PO.

### Le contenu du pack

Le pack contient seulement le périmètre nécessaire :

- l’existant au départ et la projection du scénario prévu, en lecture ;
- une copie modifiable **Constat terrain** ;
- les objets, relations, propriétés, flux, vues et positions nécessaires à l’intervention, avec leurs identifiants stables et leur provenance ;
- les voisins indispensables à la compréhension, sans exporter tout le référentiel ;
- les métadonnées d’origine : projet, scénario, étape, export, empreinte de départ, auteur déclaré et date d’intervention.

Sur place, la personne peut consulter le prévu, annoter le réel, compléter des propriétés et des flux, modifier une vue et ajouter un serveur avec une identité nouvelle. L’exemple Hydréane doit permettre de passer de VM-FACT-01 et VM-FIN-01 à ces deux serveurs plus VM-FACT-03, sans supprimer ni renommer silencieusement VM-FACT-02 du plan.

Le pack ne permet ni publication directe, ni contournement de la source maître, ni transformation d’une absence en suppression.

### Le retour crée un brouillon lié, sans écraser le plan

Au réimport, l’outil crée un **constat terrain en brouillon**, lié au scénario initial par une provenance dédiée. Il présente trois colonnes :

1. **Prévu** ;
2. **Constaté sur site** ;
3. **Existant actuel**.

Chaque ligne est conforme, modifiée, ajoutée, retirée, déjà présente, en conflit ou impossible à appliquer. Rien n’est coché par défaut. Les conflits sont arbitrés individuellement. Le plan initial et l’existant restent intacts tant qu’une validation séparée n’a pas eu lieu.

## 4. Gouvernance et confidentialité

Les principes de consignation, de validation et d’identification de l’intervention sont ratifiés. Les exigences de droits, de chiffrement et de qualification restent à faire valider dans le cadrage architectural et sécurité.

- **Consigner sans comité** : autorisé pour créer un brouillon de constat. C’est nécessaire pour ne pas perdre le terrain.
- **Retenir une solution ou publier dans l’existant** : reste soumis aux rôles et à la validation prévus. Une régularisation ultérieure ne réécrit pas l’historique du constat.
- **Auteur et date obligatoires** pour enregistrer un retour. L’auteur reste déclaré, non vérifié hors ligne ; une identité anonyme ne suffit pas.
- **Droits côté serveur** sur l’export, la lecture du pack, le retour, les compteurs, les recherches et la publication.
- **Chiffrement et sceau d’origine**, durée de validité, canaux séparés pour le fichier et le mot de passe, contrôle des fichiers temporaires et absence de copie serveur du retour.
- **Données fictives uniquement** jusqu’à l’avis du RSSI et la qualification des échanges réels. S3 et S4 restent des chantiers distincts.

Le PO a retenu la conduite à tenir en urgence : enregistrement immédiat du constat dans un brouillon, puis validation différée ; la publication sans validation est exclue.

## 5. Simplification de l’expérience

### Navigation

Proposition à faire valider par l’UX :

- **Dossier** : objectif, acteurs, impacts et intervention ;
- **Scénarios** : liste, détail, décision, constat et retour ;
- **Architecture** : comparaison par jalon, en lecture ;
- **Fiche** : propriétés et relations du projet.

Les adresses actuelles restent utilisables pendant la transition. **Avis** rejoint un espace Décisions plutôt qu’un onglet isolé. Chaque écran affiche une seule action principale et, si nécessaire, une phrase **Prochaine étape**, avec le rôle requis.

### Lecture d’Architecture par jalon

- Remplacer les codes P2 à P6 par des questions : **Options**, **Calendrier**, **Cartographie**, **Changements**, **Points à vérifier**.
- Ouvrir par défaut sur une liste **Ce qui change** et un seul jalon.
- Proposer une couche à la fois dans la vue simple ; réserver le choix multiple à un mode **Cartographie avancée**.
- Donner toujours un équivalent textuel au dessin et ouvrir le détail d’un objet depuis sa carte ou sa ligne.
- Afficher « non calculé », « inconnu », « accès limité » ou « aucune anomalie détectée » selon le cas, jamais un panneau muet ambigu.
- Vérifier la lisibilité à 1920 × 1080 avec des utilisateurs non architectes.

### Composants communs

Réutiliser les mêmes en-têtes, cartes, pastilles, boutons, icônes, tableaux, espaces et retours que Chaînes et processus. Les tailles de texte du tableau de bord et des légendes doivent rester lisibles à distance normale d’écran ; les petits textes de SVG ne portent pas une information essentielle sans équivalent.

## 6. Découpage retenu en nouveaux lots

La référence **R2** est créée sur accord explicite du PO. Chaque lot compte pour un jalon de réception, sans sous-jalon inventé. R1 et ses seize jalons sont conservés dans [son archive](archives/avancement-r1.md) ; ils ne ferment aucun jalon R2.

| Lot R2 | Contenu | Preuve de réception attendue |
|---|---|---|
| **R2-A · Comprendre** | Pack Hydréane complet, parcours guidé, vocabulaire des statuts, messages « non calculé » et distinction des exports. Le jeu, les messages, les libellés et le guide sont livrés ; la recette par un utilisateur reste à faire. | Un utilisateur retrouve seul les scénarios, leur statut, la prochaine action et le contenu de chaque export. |
| **R2-B · Simplifier** | Navigation du projet, vue simple de P2 à P6, équivalent textuel, composants et typographie communs. | Parcours réussi à 1920 × 1080 par des personnes non architectes, clavier et retour conservés. |
| **R2-C · Intervenir** | Pack unique enrichi, consultation hors ligne, copie modifiable, propriétés, flux, vues et identités nouvelles. | Cas deux → trois serveurs réalisé hors ligne puis retour créé en brouillon, sans écriture dans l’existant. |
| **R2-D · Consolider** | Provenance, comparaison à trois colonnes, conflits, droits, validation et publication séparée. | Prévu, constaté et existant comparés ligne par ligne ; refus sans mutation ; publication uniquement après validation. |

La qualification avec de vrais utilisateurs, la revue urbaniste puis sécurité et les essais sur poste font partie des critères de chaque lot. Elles ne sont pas remplacées par des tests automatisés.

## 7. Arbitrages du PO

1. **Retenu** : consigner sans comité dans un brouillon, puis publier après validation.
2. **Retenu** : le pack d’intervention a son point d’entrée dans le Dossier ; l’export statique devient secondaire.
3. **Retenu** : le nom de l’auteur et la date d’intervention sont obligatoires pour tout retour. Hors ligne, l’auteur reste déclaré et non vérifié.
4. **À prototyper** : la navigation cible est confiée à l’UX avant toute modification Angular transverse.
5. **Retenu** : R2 et sa correspondance avec R1 sont créées, notamment pour les anciens jalons 4c et 4d. Le suivi actif est **0/4 produit**, avec **3/3 architecture**, **2/4 sécurité** et **A2 5/8** repris comme compteurs transverses ou distincts. R1 conserve son historique **16/16**, **3/3**, **2/4**.

## 8. Limites historiques de cette proposition

À sa rédaction initiale, aucun sous-agent urbaniste, sécurité, UX ou qualité indépendant n’avait été mobilisé. L’urbaniste, l’architecte, la sécurité et l’UX ont ensuite rendu des avis séparés. La revue qualité demandée sur `fa90fc8` n’a pas abouti après trois erreurs `bad gateway` : elle reste ouverte et n’a pas été simulée. Cette note demeure une synthèse de coordination à partir du besoin du PO et du code ; elle ne constitue ni une revue, ni un avis sécurité, ni une contre-vérification qualité, ni une recette utilisateur.

Le jeu et le guide associés sont dans [Démonstration guidée — scénarios et intervention terrain](../exemples/hydreane/demo-scenarios.md).
