# Sécurité : auto-évaluation

[Exigence de confidentialité élevée](decisions/038-confidentialite-poste.md) — le stockage standard reste lisible hors du volume protégé. Le [pilote chiffré](stockage-protege.md) est réservé aux données fictives.

Ce document dit ce que l'outil protège, comment, et ce qui reste à la charge de l'exploitant. C'est une auto-évaluation
faite pendant le développement : **elle ne remplace ni une homologation par la DSI et le RSSI, ni un test d'intrusion.**
Chaque mesure citée renvoie au code qui la porte et, quand il existe, au test qui la vérifie.

## 1. Ce qu'il y a à protéger

| Bien | Pourquoi il compte |
|---|---|
| Le référentiel | c'est la cartographie du SI, informatique et industriel : applications, flux, protocoles, serveurs, réseaux, zones. Entre de mauvaises mains, c'est un plan d'attaque. **Classé en diffusion restreinte** (PO, 02/12/2026). Avec EV-20 (décision 023), il porte aussi la carte d'exposition : adresses publiques, IP, protocole. Les sauvegardes, les exports complets et le dossier de données de l'exécutable portable (décision 022) ont le même classement. L'export zippé d'une vue sans infrastructure ne contient pas les adresses internes, que la fouille cherche (023, précision du 11/12/2026). |
| Les comptes | un compte administrateur donne tout le référentiel et le droit de le modifier |
| Les secrets des sources externes | le compte de lecture de la CMDB |
| Le journal | il fonde la confiance dans le référentiel : qui a changé quoi |

Hypothèses du pilote : l'outil est sur le réseau interne, derrière HTTPS, pour quelques dizaines de personnes de la DSI.
**Il n'a aucune connexion vers les systèmes industriels** et n'écrit dans aucun système tiers.

## 2. Mesures en place

### Authentification

| Mesure | Détail | Code | Test |
|---|---|---|---|
| Mots de passe hachés | PBKDF2, HMAC-SHA512, 100 000 itérations, sel aléatoire de 128 bits par mot de passe (`PasswordHasher` d'ASP.NET Core) | `Auth/AuthService.cs` | `AuthTests` |
| Longueur minimale | 12 caractères, 128 au plus, différent de l'identifiant | `Auth/AuthService.cs` | `AuthTests` |
| Verrouillage | 5 échecs de suite bloquent le compte 15 minutes | `Auth/AuthService.cs` | `AuthTests` |
| Limitation de débit | 10 tentatives par minute et par adresse sur la connexion et le premier lancement | `Auth/AuthSetup.cs` | `AuthTests` |
| Pas d'indice sur l'existence d'un compte | même message et même temps de calcul pour un identifiant inconnu et pour un mot de passe faux | `Auth/AuthService.cs` | `AuthTests` |
| Premier lancement protégé | le premier compte ne se crée qu'avec un code à usage unique, lisible seulement sur le serveur | `Auth/SetupCode.cs` | `AuthTests` |
| Mot de passe temporaire | un compte créé ou réinitialisé doit changer son mot de passe avant toute autre action | `Auth/AuthSetup.cs` | `AuthTests` |
| Connexion d'entreprise | Microsoft Entra ID, flux « authorization code » avec PKCE ; le jeton d'accès n'est pas conservé | `Auth/AuthSetup.cs`, `Auth/EntraDirectory.cs` | transformations testées ; **flux réel non essayé** |

### Session et requêtes

| Mesure | Détail | Code |
|---|---|---|
| Cookie de session | `HttpOnly`, `SameSite=Strict`, `Secure` dès que la connexion est en HTTPS ; il disparaît à la fermeture du navigateur, et la session expire après 8 heures d'inactivité | `Auth/AuthSetup.cs` |
| Révocation immédiate | le compte est relu à chaque requête : désactivation ou changement de rôle prennent effet tout de suite | `Auth/AuthSetup.cs` |
| Falsification de requête (CSRF) | jeton exigé dans un en-tête sur toute écriture de l'API | `Auth/AuthSetup.cs` |
| En-têtes | politique de contenu `default-src 'self'` sans script en ligne, `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: same-origin` ; HSTS sur toute réponse HTTPS | `Auth/AuthSetup.cs`, `Hosting.cs` |
| Mandataire inverse | les en-têtes `X-Forwarded-*` ne sont crus que venant des adresses déclarées | `Hosting.cs` |

### Habilitations

- Quatre rôles : lecteur, contributeur, valideur, administrateur.
- **Une seule table** fixe le rôle minimal de chaque route (`Auth/AccessRules.cs`, testée ligne à ligne par `AccessRulesTests`).
  Elle est appliquée à chaque requête, avant d'atteindre la route : une écriture ajoutée sans y être prévue est
  réservée aux administrateurs. Une lecture ajoutée est ouverte à tout compte connecté : la déclarer si elle est sensible.
- Rien n'est lisible sans session, hormis la page de connexion et la sonde `/api/health`, qui ne dit rien du contenu.
- L'interface masque ce que le rôle n'autorise pas ; **le contrôle qui fait foi est celui du serveur.**
- Le circuit de validation ne se contourne pas : l'état d'un objet ne se change que par les routes dédiées, et une
  modification de fond par un contributeur renvoie un objet validé à l'état « proposé » (`Core/Validation.cs`, `ValidationTests`).

### Données reçues

| Entrée | Mesure | Code |
|---|---|---|
| Fichier Archi, classeur Excel | toute déclaration DOCTYPE est refusée, aucune ressource externe n'est résolue | `Connectors/SafeXml.cs` |
| Tout envoi de fichier | 100 Mo au plus ; 100 000 lignes au plus pour un CSV ou un classeur | `AppHost.cs`, `Connectors/Tabular.cs` |
| Corps des requêtes de connexion et de gestion des comptes | 16 ko au plus | `Auth/AuthSetup.cs` |
| Nom de sauvegarde à télécharger ou restaurer | comparé à un motif strict ; aucun chemin fourni n'est jamais ouvert | `Storage/BackupStore.cs` |
| Valeurs saisies | contrôlées par le serveur contre le métamodèle : type, liste de valeurs, couple source et cible d'une relation | `Core/Conformity.cs`, `Endpoints/ObjectEndpoints.cs` |
| Données maîtrisées ailleurs | nom, description et propriétés venus d'Archi ou d'une source externe : le serveur refuse de les modifier et les conserve si une demande les omet | `Core/Mastery.cs` |
| Affichage | Angular échappe tout texte affiché ; le code n'injecte jamais de HTML brut | interface |

Il n'y a ni base SQL ni interpréteur de commandes : les injections correspondantes sont sans objet.

### Secrets

- Le secret d'une source externe est chiffré au repos par la protection de données d'ASP.NET Core ; les clés sont dans
  `cles/`, elles-mêmes chiffrées par DPAPI sous Windows (`KeyStorage.cs`, `Sources/SourceStore.cs`).
- Il n'est **jamais renvoyé** par l'API, qui dit seulement s'il est défini, ni écrit dans un journal (`SourcesApiTests`).
- Le client API REST ne fait que des lectures, refuse une adresse en HTTP hors de la machine locale, ne suit aucune
  redirection ni aucun lien de page suivante vers un autre hôte (`Connectors/RestSourceClient.cs`, `RestSourceClientTests`).
- Le secret de l'application Entra ID se donne par variable d'environnement ; l'outil ne l'écrit nulle part.

### Traçabilité et intégrité

- Journal en ajout seul, écrit avant le référentiel, avec l'avant et l'après de chaque champ (`Storage/JournalFile.cs`, `Core/History.cs`).
- Connexions, connexions refusées sur un compte existant, et opérations sur les comptes y figurent ; jamais un mot de
  passe ni un hachage. Une tentative sur un identifiant inconnu n'est pas journalisée : ce champ reçoit trop souvent, par
  erreur, un mot de passe.
- Écritures atomiques : une coupure ne laisse jamais un fichier tronqué (`Storage/AtomicFile.cs`).
- Sauvegarde automatique avant toute opération risquée, restauration réversible (voir [exploitation.md](exploitation.md)).

### Chaîne logicielle

- Serveur : aucune dépendance en dehors du runtime .NET, corrigé par Microsoft (décision 006).
- Interface : les seuls paquets livrés sont ceux d'Angular et leurs dépendances directes, listés dans
  [nomenclature/interface.cdx.json](nomenclature/interface.cdx.json) (format CycloneDX), régénérable par
  `node outils/nomenclature.mjs` depuis `frontend/`.
- Aucune ressource n'est chargée depuis Internet par le navigateur : ni police, ni script, ni feuille de style.

### Exécutable portable (décision 022, EV-19)

- **Origine du runtime.**
  - Le runtime Windows embarqué vient de nuget.org, et de nulle part ailleurs. Ce sont trois paquets seulement (cadre
    .NET, ASP.NET Core, hôte win-x64), par correspondance de source (`outils/nuget-portable.config`).
  - **Signature exigée** (`require`) : seul le certificat de dépôt de nuget.org est reconnu, pour des paquets dont
    Microsoft est propriétaire.
  - Un paquet altéré est refusé (NU3008). Un paquet non signé l'est aussi (NU3004) ; le mode par défaut l'aurait
    accepté. Essais réels du 03/12/2026.
  - Ce fichier ne sert qu'à la publication de l'exe. La publication serveur reste hors réseau.
- **Expiration du certificat de dépôt nuget.org** le 18/05/2027. Ensuite, la publication échoue (NU3xxx) tant que la
  nouvelle empreinte n'est pas ajoutée, selon la procédure écrite dans le fichier. L'échec est sûr : rien ne se publie
  avec un paquet non vérifié.
- **Contenu de l'exe.**
  - Un seul fichier, sans extraction sur le disque. L'interface est servie depuis les ressources
    (`EmbeddedWebRoot`) : seules les ressources `wwwroot/…` exactement nommées existent, aucun parcours de chemin.
  - Aucune donnée ni aucun secret incorporés, hors l'exemple fictif Hydréane, vérifié par une garde sur le projet.
  - Aucun chemin de la machine de construction (`PathMap`). Ni module IIS ni `web.config`.
  - L'empreinte `.sha256` est jointe.
- **Écoute** sur `127.0.0.1` seulement : l'outil n'est pas joignable depuis le réseau. Le port est le seul réglage
  (`ae-tool.json`).
- **L'exemple Hydréane** (`POST /api/import/exemple`) :
  - réservé à l'administrateur ;
  - refusé (409) si le référentiel contient un objet actif, pour qu'il ne se mêle jamais à des données réelles ;
  - absent (404) hors de l'exe portable.
- **Clés.** Sous Windows, les clés de protection des données (session, secrets des sources) sont chiffrées par DPAPI
  pour le compte qui lance l'exe (`KeyStorage`). Elles ne suivent pas une copie de `donnees\` sur un autre poste ou
  un autre compte : il faut alors se reconnecter et ressaisir les secrets des sources.
- **Écritures.** Toutes les écritures du dossier de données passent par `AtomicFile`, avec vidage sur disque avant
  remplacement, sauf les clés, écrites par le cadre. Le remplacement n'est atomique que sur NTFS. Sur FAT32 ou exFAT,
  formats courants des clés USB, voir les risques résiduels.
- **Exe non signé** : SmartScreen avertit au premier lancement. L'empreinte prouve l'intégrité du transfert, pas
  l'origine.

## 3. Risques résiduels

| Risque | Niveau | Ce qu'il faut faire |
|---|---|---|
| Exposition en HTTP : mots de passe et sessions en clair | élevé si ignoré | **HTTPS obligatoire** hors du poste local ; l'outil avertit au démarrage s'il écoute en clair sur le réseau |
| Pas de second facteur en mode `local` | moyen | préférer le mode `entra`, qui hérite de l'authentification forte de l'entreprise ; sinon réserver l'accès au réseau interne |
| Mode `entra` jamais essayé sur un locataire réel | moyen | le valider en recette : connexion, rôle par défaut, administrateurs désignés, déconnexion |
| Exécutable portable remplacé dans une Release (compte GitHub compromis) | faible | double authentification, Releases immuables si offertes, empreinte citée dans le texte de la Release ; seule une signature prouverait l'origine (décision à part, si l'essai Windows l'exige) |
| Données au repos non chiffrées par l'outil | moyen | chiffrer le volume (BitLocker, LUKS) et limiter les droits du dossier de données au compte de service ; exécutable portable sur clé USB : chiffrer la clé (BitLocker To Go), conseil de la documentation, non imposé par l'outil (PO, 02/12/2026). DPAPI ne chiffre que les clés, pas le référentiel |
| Sauvegardes de l'outil sur le même disque que les données | moyen | sauvegarde quotidienne du dossier entier par l'infrastructure, hors du serveur |
| Cadre .NET 8 non maintenu depuis le 10 novembre 2026 | moyen si utilisé | construire et héberger sur .NET 10 (décision 008) ; appliquer les correctifs mensuels du runtime |
| Pas de test d'intrusion ni de revue externe du code | moyen | à prévoir avant d'ouvrir l'outil au-delà de l'équipe d'architecture |
| Un administrateur peut tout exporter | accepté | peu d'administrateurs, nommés ; l'export complet est une lecture, il n'est pas journalisé |
| Journal modifiable par qui a la main sur le serveur | accepté | droits du dossier ; copie quotidienne hors du serveur |
| Décompression sans plafond (draw.io, xlsx) : un fichier piégé de quelques Mo pouvait saturer la mémoire ; l'import draw.io est ouvert au contributeur | **corrigé en 0.15.4** | `DecompressionBudget` : 50 Mo décompressés par fichier, cumulés sur toutes ses parties (pages, fichiers du classeur) ; 7 tests sur fichiers piégés (`DecompressionTests`) ; vérifié le 26/11/2026 |
| XML non compressé chargé en mémoire en entier (export Archi, dessin draw.io en clair) : jusqu'à 100 Mo reçus, plusieurs fois cette taille en mémoire | moyen, à mesurer | limite de 100 Mo par requête (`AppHost.cs`) ; mesurer la mémoire sur un fichier de 100 Mo avant ouverture hors de l'équipe d'architecture |
| Mode Entra ID : toute personne du locataire qui se connecte reçoit un compte lecteur et voit tout le référentiel, OT compris | **élevé tant que le réglage n'est pas fait** | affectation des utilisateurs obligatoire sur l'application Entra ID, groupe nommé (décision 012) ; constaté le 26/11/2026  mode strict par défaut (décision 018), corrigé dans `71091fd` : voir SEC-01 point 5 ci-dessous |
| Tout lecteur voit tout le référentiel, infrastructure et OT compris | élevé jusqu'à la livraison du périmètre « métier » | périmètre de lecture par compte, filtré par le serveur (décision 012) ; le cloisonnement entre métiers est différé |
| Noms de serveurs montrés à un tiers (séance projetée, ligne Serveurs de `/processus/:id`, 0.15.43) : un nom de serveur suffit à orienter une reconnaissance | accepté par le PO le 28/11/2026 | l'API de l'écran ne sert que l'identifiant, le nom et l'application « via » (`StepGrid.ProcessServers`) : aucune version, vérifié le 28/11/2026 sur `45d3617`. Les versions logicielles restent sur la carte du serveur, **à un clic** : chaque nom est un lien vers `/objets/{id}`. Ne pas cliquer un serveur pendant une projection ; un lecteur « métier » ne reçoit pas la ligne (C9). Toute version ajoutée plus tard à cet écran ou à `/chaines` repasse par une décision de sécurité |
| Code produit par une IA, jamais relu par un humain (ET-13) | élevé | revue humaine des lots 1 à 3 (authentification, entrées hostiles, stockage) avant toute ouverture |
| Stockage par fichier, une seule instance | accepté pour le pilote | pas de haute disponibilité ; base SQL avant généralisation (décision 004) |
| Exe portable sur clé FAT32 ou exFAT : une coupure pendant un remplacement de fichier peut laisser `donnees\` sans le fichier à jour | moyen | le fichier temporaire est vidé sur disque avant le remplacement ; au démarrage, l'outil achève un remplacement interrompu à partir d'un temporaire complet et lisible ; la bannière signale ce format de volume ; arrêter l'outil avant de retirer la clé (`installation.md`) ; formater la clé en NTFS si possible |
| « Tout importer » (029 §5, 0.15.53) : l'application lit un chemin choisi par l'administrateur, et `GET /api/import/tout/fichier/{n}` en renvoie le contenu. Sur un serveur, un compte administrateur volé lit alors tout fichier lisible par le service : clés de protection des données, comptes, sauvegardes, configuration. Un chemin `\\serveur\…` fait aussi s'authentifier le service auprès de ce serveur | **corrigé dans c259a88** (10/12/2026) | gardes en place, un test chacune : refuser tout chemin situé dans le dossier de données ; n'accepter que l'extension de la nature (`.xml`, `.archimate`, `.xlsx`, `.drawio`, `.csv`) ; sur un serveur, n'accepter que les chemins sous une racine déclarée dans la configuration (`ImportAll:Racine`), partages compris. Le poste du PO reste sans racine imposée. Sans racine, un chemin `\\hôte\…` est encore résolu : risque accepté sur le poste du PO seul |
| Serveur d'essai du PO exposé à internet (`/outil-AE/`, HTTPS, certificat public ; demande du PO du 08/12/2026, a7e1645) : en mode `local`, le mot de passe seul protège l'accès, sans second facteur | faible avec Hydréane seul (jeu fictif) ; **élevé avec des données réelles** | `ImportAll:Racine` posée sur ce serveur ; session longue (ménage M4) bornée à 7 jours sur un serveur. Avant d'y mettre des données réelles : accès restreint par nginx (liste d'adresses ou authentification en amont). Question posée au PO le 10/12/2026 |
| Cache de paquets de la machine de publication : un paquet déjà présent dans le cache n'est pas revérifié | faible | la publication de l'exe restaure dans un dossier de paquets à elle, peuplé seulement sous `require` |
| Chaîne de construction npm | faible | les paquets de construction ne sont pas livrés ; construire sur un poste maîtrisé, avec `npm ci` (versions figées par `package-lock.json`) |

### Durcissement SEC-01 (revue indépendante, demande du PO du 02/12/2026)

Constats faits sur la 0.15.49 (Colbert, 02/12/2026). **Aucun n'est corrigé à cette date.** Un constat ne passe à
« corrigé » qu'avec la version, le test de non-régression qui le vérifie et la date de vérification.

| # | Risque et cause | Niveau | Décision | État |
|---|---|---|---|---|
| 1 | SSRF : un profil REST peut viser toute adresse HTTPS, boucle locale, métadonnées d'hébergeur ou service interne compris ; un nom permis peut se résoudre vers une adresse interne (`RestSourceClient.Validate` ne contrôle que le schéma) | moyen (administrateur seulement) | 019 | **corrigé** dans `110a3fa`, livré en 0.15.50 : `Sources:Destinations` en configuration seulement (vide = fermé, entrée illisible = démarrage refusé, sans port = port par défaut seul), contrôlée à l'enregistrement et à chaque appel ; adresse contrôlée à la connexion (`ConnectCallback`) : boucle locale, lien local et non spécifiée refusées, privé permis pour un hôte listé ; un nom à plusieurs adresses ne joint que les permises, et le serveur avertit (hôte nommé, sans l'adresse) quand un hôte listé se résout aussi vers une adresse interdite (`415ee2f`) ; jamais l'adresse dans un message ; 4 tests, rouges règles neutralisées (sans la règle, la connexion vers 127.0.0.1 part réellement). **Complété** le 27/12/2026, pas encore livré : avec un proxy sortant sur le serveur, le contrôle portait sur l'adresse du proxy et non sur celle de la source ; les sources REST sont désormais jointes en direct (`UseProxy = false`), 3 tests rouges avant. Reste : aucune vraie CMDB, aucun DNS réel, proxy Windows non essayé, IPv6 essayé au niveau de la règle seulement |
| 2 | Secret envoyé à une nouvelle destination : changer l'adresse d'une source garde le secret (`SourceStore.Put`, secret `null` = inchangé) | moyen | 019 | **corrigé** dans `09a33e9`, livré en 0.15.50 : secret lié à l'origine (schéma, hôte, port), effacé à l'enregistrement si elle change sans ressaisie, avec un avis (S4) et une ligne au journal ; en second rempart, `Secret()` ne rend rien pour une autre origine ; secrets antérieurs liés au chargement à l'origine qu'ils servent ; deux tests, rouges règles neutralisées. Reste : avis S4 non vu à l'écran (recette) |
| 3 | Réponse REST lue entière en mémoire, sans plafond, avec ou sans `Content-Length` (`GetPageAsync`) | moyen | 019 | **corrigé** dans `09a33e9`, livré en 0.15.50 : lecture en flux, 20 Mo par page comptés sur les octets lus, `MaxResponseContentBufferSize` en second rempart ; test sur `Content-Length` annoncé, absent et mensonger, rouge règle neutralisée |
| 4 | Compte Entra reconnu par l'UPN, qui change et se réattribue : un UPN réattribué hérite du compte ; locataire non contrôlé (`common` accepté) | élevé en mode Entra | 018 | **corrigé** dans `71091fd` et `b19d375`, livré en 0.15.50 : tenant GUID obligatoire, compte retrouvé par l'identifiant d'objet, UPN réattribué refusé (test isolé, rouge sur l'ancienne logique à « Denied » attendu, « None » obtenu) ; motif du refus porté par un code, plus par le texte. Reste : flux réel jamais essayé sur un tenant (S3) |
| 5 | Toute personne du locataire reçoit un compte (`SignInEntra`) ; seule barrière : un réglage d'Entra ID que l'outil ne vérifie pas | élevé en mode Entra | 018 | **corrigé** dans `71091fd`, livré en 0.15.50 : mode strict par défaut, refus journalisé avec UPN et identifiant, `CreationAutomatique` explicite avec avertissement ; test « SEC-01 point 5 », rouge sur l'ancienne logique. Reste : flux réel jamais essayé sur un tenant |
| 6 | Cookies `Secure` seulement si la requête arrive en HTTPS vue du processus (`SameAsRequest`) ; HTTP sur le réseau seulement averti | élevé si mal installé | 020 | **corrigé** dans `d058f3a`, livré en 0.15.50 : démarrage refusé en HTTP hors Development sans `Http:Autoriser` (boucle locale seulement) ni mandataire déclaré ; cookies `Always` sauf HTTP autorisé ou Development ; `/api` en http derrière le mandataire refusé, sauf `/api/health` ; tests `HostingTests`. **Reste** : sous IIS, le contrôle de démarrage est sauté (les liaisons d'IIS font foi). Depuis `09a33e9`, `/api` hors HTTPS répond 400 sous IIS (sauf `/api/health`), testé : la panne se voit dès le premier appel. Une tentative de connexion sur une liaison HTTP seule peut encore envoyer un mot de passe en clair. Jamais essayé sous IIS |
| 7 | XML reçu sans plafond de taille, de profondeur ni de nombre d'éléments (`SafeXml`) ; la lecture des vues Archi est récursive (`ArchimateExchange.ReadNode`) : une vue imbriquée sur 100 000 niveaux tuait le processus (dépassement de pile, code 134, constaté par Emmett sur l'ancien code) ; draw.io imbrique aussi par l'attribut `parent` | moyen (import draw.io ouvert au contributeur) | pas d'ADR | **corrigé** dans `4088522`, livré en 0.15.50 : 100 Mo lus, 64 niveaux (XML et `parent` draw.io, boucle refusée), un million d'éléments ; `XmlLimitsTests` (9), rouges sur l'ancien code ; Hydréane lu et importé ; sorties d'Emmett du 02/12/2026, non rejouées par Colbert. Reste : aucun autre export Archi réel essayé |
| 8 | Publication : seules les failles critiques des paquets livrés bloquent ; outils de construction non examinés ; SDK non figé (`rollForward = latestMajor`) | faible (0 faille mesurée le 02/12/2026) | 021 | **corrigé** dans `a0e15c9`, livré en 0.15.50 : `outils/versions-publication` (SDK 10.0.4xx, Node 24) vérifié avant toute chose ; `npm audit --audit-level=high` sur tous les paquets ; 4 tests de garde des scripts, rouges sur les anciens ; publication réelle : 0 faille, refus sous Node 22 (sorties d'Emmett, 02/12/2026). Reste : `publier.ps1` jamais exécuté (pas de PowerShell sur le poste), à essayer sous Windows |
| 9 | Périmètre « métier » : le garde vérifie qu'une requête est passée **une fois** par la lecture filtrée, pas qu'elle n'a lu **que** par elle ; le balayage de test ne couvre que les GET | faible (balayage en place, routes d'écriture fermées au lecteur) | pas d'ADR | **corrigé** dans `b0ccc1a` et `a6a5533`, livré en 0.15.50 : `ReadCurrent` et `Project` lèvent une erreur (403) sous le périmètre « métier » ; `/api/plan` fermé au lecteur « métier », le plan relit l'existant ; toute route ouverte au lecteur est un GET balayé ou figure dans une liste nommée ; `ScopeTests` (« SEC-01 point 9 »), rouges sur l'ancien code ; sorties d'Emmett du 02/12/2026, non rejouées par Colbert. Aucune fuite trouvée : la complétion était lue hors filtre, mais ne servait pas d'infrastructure |

## 4. Avant la mise en service

- [ ] HTTPS en place ; aucun avertissement au démarrage.
- [ ] Dossier de données hors du dossier du programme, accessible au seul compte de service, sur un volume chiffré.
- [ ] Sauvegarde quotidienne du dossier de données par l'infrastructure ; un essai de restauration fait.
- [ ] Runtime .NET 10 à jour de ses correctifs.
- [ ] Mode d'authentification choisi ; s'il s'agit d'Entra ID, recette faite sur le locataire.
- [ ] Deux administrateurs nommés au moins, pour ne pas dépendre d'une seule personne.
- [ ] `code-installation.txt` absent du dossier de données (il disparaît à la création du premier compte).
- [ ] Sonde `/api/health` branchée sur la supervision.
- [x] Plafond de décompression en place à l'import draw.io et xlsx, avec un test sur un fichier piégé (0.15.4).
- [ ] Mémoire mesurée à l'import d'un XML non compressé de 100 Mo (export Archi, dessin draw.io).
- [ ] Revue humaine faite (ET-13) sur l'authentification, la lecture des fichiers reçus et le stockage.
- [ ] Avis du RSSI sur la sensibilité du référentiel et sur le compte de lecture de la CMDB, et confirmation du chiffrement : le chiffrement du volume suffit pour l'instant (arbitrage du 26/11/2026) ; un chiffrement des fichiers par l'outil serait une décision à part.
- [ ] Mode Entra ID : affectation des utilisateurs obligatoire sur l'application, affectée à un groupe de personnes approuvées (décision 012).
- [x] SEC-01 : les neuf constats corrigés, chacun avec son test, sorties réelles dans la note de livraison (02/12/2026, livré en 0.15.50).
- [ ] Exécutable portable (022) : clé USB chiffrée (BitLocker To Go) ; runtime embarqué republié à chaque correctif .NET (accepté par le PO le 02/12/2026) ; exe non signé accepté pour la première version.
- [ ] Distribution de l'exécutable portable (022, PO, 02/12/2026) : les Releases du dépôt GitHub sont **publiques et téléchargeables par tous** ; l'exe ne contient ni donnée ni secret (test de garde) ; chaque exe a son `.sha256` joint et cité dans la Release ; double authentification active sur le compte GitHub qui publie ; Releases immuables si le dépôt l'offre. Rappel : l'empreinte prouve l'intégrité du transfert, pas l'origine (pas de signature dans cette version).
- [ ] SEC-01 : essais sous Windows (`publier.ps1`, `lancer.ps1`, IIS), sur un tenant Entra réel (S3) et contre la CMDB réelle.
