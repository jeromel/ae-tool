# 018 — Identité Entra ID : l'identifiant immuable dans un locataire fixé ; refus des personnes non habilitées

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée le 02/12/2026, chantier SEC-01, points 4 et 5 de la demande du PO,
`shared/notes/note-durcissement-securite-haussman.md`). Complète la [003](003-authentification-et-roles.md) et le
point 1 de la [012](012-acces-reserve-a-des-personnes-nommees.md), qui restent valables.

## Contexte

Constats sur le code de la 0.15.49 :

- **Un compte Entra est reconnu par son `userPrincipalName`** (`EntraDirectory.ParseGraph`, `AuthService.SignInEntra` :
  `u.Login == profile.Login`). Or l'UPN change (changement de nom, de domaine) et se réattribue : l'UPN d'une personne
  partie peut être donné à une nouvelle recrue, qui hérite alors du compte, du rôle et du périmètre de lecture de la
  première. Il en va de même de la liste `Auth:Entra:Administrators`, comparée à l'UPN.
- **Le locataire n'est pas contrôlé** : `Auth:Entra:TenantId` doit seulement être non vide. Réglé sur `common` ou
  `organizations` (valeurs courantes des exemples Microsoft), il ouvre la connexion à tout compte Microsoft de
  n'importe quelle organisation.
- **Toute personne du locataire qui se connecte reçoit un compte** au rôle `Auth:Entra:DefaultRole`. La 012 reporte la
  protection sur un réglage d'Entra ID (affectation obligatoire), que l'outil ne vérifie pas : s'il manque, rien ne le
  signale.
- Microsoft Graph `/me` renvoie déjà `id`, l'identifiant d'objet (`oid`) de la personne dans le locataire qui a émis le
  jeton : immuable, jamais réattribué. Il est lu, puis jeté.

## Décision

1. **Le locataire est un GUID.** `Auth:Entra:TenantId` doit être un GUID ; `common`, `organizations`, `consumers` ou un
   nom de domaine empêchent de démarrer, avec un message. Le jeton n'étant émis que par ce locataire, le couple
   (locataire configuré, `id` de Graph) identifie la personne. Pas de lecture du jeton d'identité : il faudrait le
   décoder et le vérifier sans bibliothèque (décision 006), pour une information que la configuration donne déjà.
2. **Un compte Entra porte `EntraTenantId` et `EntraObjectId`**, et c'est par eux qu'il est retrouvé. L'UPN devient un
   simple libellé, mis à jour à chaque connexion (changement journalisé).
3. **Rattachement des comptes existants, une seule fois.** À la connexion, si aucun compte ne porte ce couple :
   - un compte Entra **non rattaché** (pas d'`EntraObjectId`) dont l'UPN correspond est rattaché, et le journal le dit
     (« Compte rattaché à l'identifiant Entra … ») ; c'est le cas des comptes créés avant cette version et des comptes
     préparés par un administrateur ;
   - un compte **déjà rattaché à un autre identifiant** dont l'UPN correspond n'est jamais repris : la connexion est
     refusée et journalisée (« UPN déjà rattaché à une autre personne »). C'est le cas de l'UPN réattribué.
4. **Mode strict par défaut.** Une personne sans compte (ni rattaché, ni préparé, ni désignée administrateur par la
   configuration) est refusée ; le refus est journalisé avec son UPN et son identifiant, pour qu'un administrateur puisse
   préparer le compte. L'ancien comportement (compte créé au rôle par défaut) ne reste possible que par un réglage
   explicite, `Auth:Entra:CreationAutomatique = true`, qui fait avertir le démarrage. `DefaultRole` ne sert qu'avec ce
   réglage.
5. **Administrateurs désignés par la configuration** : la liste reste comparée à l'UPN, mais seulement pour créer un
   compte qui n'existe pas encore. Une fois rattaché, le compte ne dépend plus de la liste ; on recommande de la vider
   après la première connexion des administrateurs.

## Conséquences

- **Le mode `local` n'est pas touché** (question du PO, 02/12/2026) : `Auth:Mode` choisit un seul mode par installation ;
  en `local`, identifiant et mot de passe comme avant, sans inscription libre (premier compte par code à usage unique,
  les suivants par un administrateur). C'est le mode d'un poste ou d'un utilisateur seul. En `entra`, la connexion par
  mot de passe reste fermée, comptes locaux compris (`AuthService.Login`).
- Contrôle d'usage S3 : une personne qui avait un compte se reconnecte avec les mêmes droits ; seul le premier passage
  écrit le rattachement.
- Risque résiduel accepté : **entre la mise à jour et la première connexion d'une personne**, son UPN reste la clé de
  rattachement. Si l'UPN est réattribué dans cet intervalle, la nouvelle personne hérite du compte. Parade : l'écran des
  comptes montre « non rattaché » ; l'administrateur désactive ceux des personnes parties.
- Mode strict : l'affectation obligatoire dans Entra ID (012) reste recommandée, mais n'est plus la seule barrière.
- Code : `EntraDirectory`, `AuthService.SignInEntra`, `AuthSettings`, `UserAccount` (deux champs), l'écran des comptes
  (mention « non rattaché »). Aucune dépendance.
- Tests : couple trouvé ; rattachement unique ; UPN réattribué refusé ; UPN changé mis à jour ; locataire non GUID refusé
  au démarrage ; mode strict refuse, mode explicite crée ; administrateur désigné créé. **Le flux réel reste à recetter
  sur un locataire** (risque résiduel déjà inscrit).

## Écarté

- **Lire `oid` et `tid` dans le jeton d'identité** : décodage et vérification de signature faits main, pour une
  information déjà sûre par le locataire fixé et Graph.
- **Faire du mode strict une option désactivée par défaut** : la demande du PO est un refus des non-habilités ; un
  défaut ouvert reproduit le risque de la 012.
- **Migration en masse par un script qui interroge Graph** : il faudrait un droit d'application sur l'annuaire
  (`User.Read.All`), demande d'autorisation supplémentaire auprès de l'équipe Entra, pour gagner seulement l'intervalle
  du point 3.
