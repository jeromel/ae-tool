# Installation

Quatre façons d'installer l'outil, de la plus simple à la plus complète. Dans tous les cas : **un dossier pour le
programme, un autre pour les données** (pour l'exécutable portable : l'exe, et `donnees\` à côté). Le premier se remplace à chaque mise à jour ; le second ne se remplace jamais.

## Ce qu'il faut

| Pour | Il faut |
|---|---|
| Construire | un SDK .NET (8, ou 10 recommandé) et Node.js 22.22.3 ou plus récent en 22, 24.15.0 ou plus récent en 24, ou 26 et plus (exigence d'Angular) |
| Exécuter sur un serveur | le runtime ASP.NET Core de la même version majeure que le SDK de construction ; sous IIS, le « Hosting Bundle » |
| Utiliser | un navigateur récent (Edge, Chrome, Firefox) |

Aucun serveur de base de données, aucun autre composant. La construction ne télécharge rien côté serveur ; côté
interface, `npm ci` télécharge les paquets Angular depuis le registre npm.

Le cadre .NET visé suit le SDK utilisé : SDK 8 donne `net8.0`, SDK 10 donne `net10.0`. L'outil est validé sur ces deux
versions. Avec un SDK plus récent, la construction avertit que la version n'a pas été validée ; les tests lancés par le
script font foi. Pour forcer le SDK 8 s'il est installé : dans `global.json`, remplacer `latestMajor` par `latestFeature`.

**Publication** (`publier.sh`, `publier.ps1`) : elle ne part que des versions figées dans `outils/versions-publication`
(aujourd'hui SDK `10.0.4xx` et Node `24`), et s'arrête sinon, en disant quoi installer. Elle s'arrête aussi sur une
faille élevée ou critique dans un paquet npm, outils de construction compris, ou si le registre npm est injoignable
([décision 021](decisions/021-publication-sur-outils-figes.md)). Elle produit aussi l'exécutable portable Windows et
son empreinte (section suivante) ; le runtime Windows vient alors de nuget.org, seule source réseau ouverte, pour ses
trois seuls paquets, signature exigée (`outils/nuget-portable.config`).

## 0. L'exécutable portable Windows (un poste, sans installation)

Un seul fichier, `ae-tool-<version>-win-x64.exe` : le runtime .NET et l'interface sont dedans, rien d'autre à installer,
aucun droit d'administrateur ([décision 022](decisions/022-application-portable-windows.md)). Il sert **un poste**, pas
un serveur.

1. Télécharger l'exe et son `.sha256` depuis les Releases du dépôt. Vérifier l'empreinte :
   `(Get-FileHash .\ae-tool-<version>-win-x64.exe).Hash` doit être celle du `.sha256` (en minuscules dans le fichier).
2. Le poser dans un dossier à soi (`Documents\ae-tool`, ou une clé USB, NTFS de préférence), puis double-cliquer.
3. L'exe n'est pas signé : SmartScreen avertit. « Informations complémentaires », puis « Exécuter quand même » ; ou
   bien, avant : clic droit sur l'exe › Propriétés › « Débloquer ».
4. Une fenêtre de console s'ouvre et dit l'adresse (`http://127.0.0.1:5080/`), le dossier des données et comment
   arrêter ; le navigateur s'ouvre sur l'adresse. **Fermer la fenêtre, ou Ctrl+C, arrête l'outil.** Ce qui est
   enregistré est déjà sur le disque.
5. Premier lancement : créer le compte administrateur avec le code d'installation, affiché dans la console et écrit
   dans `donnees\code-installation.txt`. Le référentiel est vide : « Charger l'exemple Hydréane », sur l'accueil,
   charge le jeu d'exemple fictif, modèle et classeur d'urbanisation (38 applications notées), seulement dans un
   référentiel vide ; sinon, importer un modèle Archi.

- **Port** : 5080 par défaut. S'il est pris, la console le dit et attend Entrée. Pour un autre port, un fichier
  `ae-tool.json` à côté de l'exe : `{ "port": 5081 }`, entre 1024 et 65535. C'est la seule clé admise : toute autre
  est refusée au démarrage. En ligne de commande : `--urls http://127.0.0.1:5081`.
- **Données** : `donnees\` à côté de l'exe. Mettre à jour, c'est remplacer l'exe et garder `donnees\` ; effacer les deux
  efface tout.
- **Autre poste, autre compte Windows** : le référentiel, les comptes et les vues suivent ; les secrets des sources sont
  à ressaisir et les sessions à rouvrir (DPAPI, voulu : une clé perdue ne livre pas les mots de passe).
- **Clé USB** : rien ne dépend de la lettre du lecteur. En FAT32 ou exFAT (la console le rappelle), arrêter l'outil avant
  de retirer la clé. Si un enregistrement a été coupé net, le lancement suivant l'achève quand le fichier temporaire est
  complet, et le dit dans la console ; un temporaire incomplet est laissé (`….tmp`) et signalé, sans rien remplacer.
- L'outil n'écoute que sur le poste lui-même (127.0.0.1) : personne d'autre n'y accède par le réseau.

## 1. Sur le poste de l'architecte (pilote)

```powershell
.\lancer.ps1          # Windows ; construit au premier lancement, puis démarre sur http://localhost:5080
```
```bash
./lancer.sh           # Linux, macOS, Git Bash
```

Le script reconstruit l'outil de lui-même quand la version du code change (`-Construire` pour le forcer).
Les données vont dans le dossier `donnees`, à côté du code, jamais dans le dossier de compilation. Si une version
antérieure avait rangé un référentiel dans le dossier de compilation, il est repris automatiquement au premier lancement.
L'ancien format est migré à la première lecture ; l'original est conservé à côté (`referentiel.avant-migration-v1.json`).

Au premier lancement, l'outil demande de créer le compte administrateur. Le **code d'installation** demandé est affiché
dans la console et écrit dans `donnees\code-installation.txt` ; il ne sert qu'une fois.

## 2. Sur un serveur Windows, derrière IIS

1. Sur un poste de construction : `.\publier.ps1`. Le dossier `livraison\ae-tool` et l'archive
   `livraison\ae-tool-<version>.zip` ne contiennent aucune donnée.
2. Sur le serveur : installer le « ASP.NET Core Hosting Bundle » de la version majeure utilisée pour construire.
3. Déposer le contenu de l'archive dans un dossier, par exemple `D:\Applications\ae-tool`.
4. Créer le dossier de données, par exemple `D:\Donnees\ae-tool`, et y donner les droits de modification au seul compte
   du pool d'applications.
5. Dans IIS : un site (ou une application) pointant sur le dossier du programme, pool d'applications « Aucun code
   managé », liaison **HTTPS** avec le certificat de l'entreprise.
6. Régler l'outil par des variables d'environnement du pool d'applications (ou du système) :

   | Variable | Valeur |
   |---|---|
   | `AETOOL_DataPath` | `D:\Donnees\ae-tool\referentiel.json` |
   | `AETOOL_Auth__Mode` | `local` (défaut) ou `entra` |

7. Ouvrir l'adresse du site : l'écran de premier lancement demande le code d'installation, écrit dans
   `D:\Donnees\ae-tool\code-installation.txt`.

## 3. Sur un serveur Linux, derrière un mandataire inverse

```bash
./publier.sh                                   # produit livraison/ae-tool-<version>.tar.gz
sudo mkdir -p /opt/ae-tool /var/lib/ae-tool    # programme, données
sudo tar -xzf ae-tool-<version>.tar.gz -C /opt                  # crée /opt/ae-tool
sudo useradd --system --home /var/lib/ae-tool ae-tool && sudo chown -R ae-tool: /var/lib/ae-tool && sudo chmod 700 /var/lib/ae-tool
```

Unité systemd `/etc/systemd/system/ae-tool.service` :

```ini
[Unit]
Description=Référentiel d'architecture
After=network.target

[Service]
User=ae-tool
WorkingDirectory=/opt/ae-tool
ExecStart=/usr/bin/dotnet /opt/ae-tool/AeTool.Api.dll --urls http://127.0.0.1:5080
Environment=AETOOL_DataPath=/var/lib/ae-tool/referentiel.json
Environment=AETOOL_Proxy__Trusted__0=127.0.0.1
Restart=on-failure

[Install]
WantedBy=multi-user.target
```

Le mandataire (nginx, Apache, HAProxy) porte HTTPS et transmet à `127.0.0.1:5080` avec les en-têtes `X-Forwarded-For` et
`X-Forwarded-Proto`. **Déclarer son adresse dans `AETOOL_Proxy__Trusted__0`** : sans cela l'outil ignore ces en-têtes,
ne sait pas que la connexion d'origine est chiffrée, et le cookie de session n'est pas marqué « Secure ».

Sous Linux, l'avertissement de démarrage « No XML encryptor configured » est attendu : les clés de l'application ne sont
pas chiffrées par le système comme sous Windows, elles sont protégées par les droits du dossier de données.

## Réglages

Chaque réglage se donne par variable d'environnement préfixée `AETOOL_` (les deux-points deviennent deux tirets bas), par
la ligne de commande (`--Auth:Mode=entra`), ou dans un fichier `appsettings.Production.json` du dossier du programme.
La ligne de commande l'emporte. Préférer les variables d'environnement : une mise à jour ne les efface pas.

| Réglage | Défaut | Rôle |
|---|---|---|
| `DataPath` | `data/referentiel.json` dans le dossier du programme | fichier du référentiel ; son dossier est le dossier de données. **À régler sur un serveur.** |
| `Auth:Mode` | `local` | `local` (comptes de l'outil), `entra` (Microsoft Entra ID), `ouvert` (aucune connexion ; refusé hors environnement de développement) |
| `Auth:Entra:TenantId`, `ClientId`, `ClientSecret` | | inscription d'application Entra ID (mode `entra`). `TenantId` est le **GUID** du locataire : `common`, `organizations` ou un nom de domaine empêchent de démarrer (décision 018) |
| `Auth:Entra:Administrators:0`, `:1`… | | identifiants (UPN) qui reçoivent un compte administrateur à leur première connexion, s'ils n'en ont pas encore ; à vider ensuite |
| `Auth:Entra:CreationAutomatique` | `false` | `false` : **mode strict**, seules les personnes dont un administrateur a préparé le compte entrent ; `true` : toute personne du locataire reçoit un compte au rôle `DefaultRole` (le démarrage avertit) |
| `Auth:Entra:DefaultRole` | `lecteur` | rôle des comptes créés automatiquement (seulement avec `CreationAutomatique=true`) |
| `Proxy:Trusted:0`, `:1`… | aucun | adresses IP des mandataires inverses dont les en-têtes `X-Forwarded-*` sont crus |
| `Http:Autoriser` | `false` | `true` : accepte une écoute en HTTP **sur ce poste seulement** (`localhost`, `127.0.0.1`) ; `lancer.sh` et `lancer.ps1` le passent. Sans objet sur un serveur (décision 020) |
| `Sources:Destinations:0`, `:1`… | aucune | hôtes que les sources REST peuvent joindre, sous la forme `hote` (port par défaut) ou `hote:port`. **Vide : aucune source REST n'est utilisable.** Réglage du serveur seulement, l'interface ne le modifie pas (décision 019) |
| `Storage:BackupsToKeep` | 40 | sauvegardes manuelles et d'avant opération conservées |
| `Storage:DailyBackupsToKeep` | 30 | sauvegardes quotidiennes conservées |
| `urls` | `http://localhost:5000` | adresse d'écoute de Kestrel (sans objet sous IIS) |

Au démarrage, l'outil journalise sa version et son dossier de données, et **avertit** si le dossier de données est dans
le dossier du programme.

**HTTPS obligatoire (décision 020)**. Hors environnement de développement, l'outil **refuse de démarrer** s'il écoute en
HTTP, sauf dans deux cas : un mandataire déclaré dans `Proxy:Trusted` (qui porte HTTPS), ou `Http:Autoriser=true` pour
une écoute sur le poste lui-même (`localhost`). Une écoute en HTTP sur une adresse du réseau est refusée dans tous les
cas. Les cookies de session sont toujours marqués « Secure », sauf avec `Http:Autoriser=true`. Derrière un mandataire
déclaré, une requête d'origine en `http` (`X-Forwarded-Proto: http`) reçoit une erreur 400 sur `/api` (sauf la sonde
`/api/health`). Sous IIS, les liaisons d'IIS font foi : la liaison **HTTPS** de l'étape 5 est indispensable. Une requête
reçue en HTTP par IIS reçoit, elle aussi, une erreur 400 sur `/api` (sauf la sonde), avant qu'un mot de passe ne parte
en clair.

**Destinations des sources REST (décision 019)**. Une source REST ne peut joindre qu'un hôte listé dans
`Sources:Destinations`, par exemple `AETOOL_Sources__Destinations__0=cmdb.exemple.fr`. Le contrôle se fait à
l'enregistrement de la source et à chaque lecture. Au moment de la connexion, l'adresse réellement jointe est
contrôlée elle aussi : la boucle locale, le lien local (dont `169.254.169.254`), les adresses non spécifiées et de
diffusion sont toujours refusées, même pour un hôte listé. Les réseaux privés sont permis, puisque c'est la liste qui
les ouvre, hôte par hôte. Seule exception : `localhost`, s'il est listé, pour les essais. Un hôte refusé donne « Cette
adresse n'est pas autorisée sur ce serveur… », sans jamais l'adresse IP résolue.

Les sources REST sont jointes **en direct** : le proxy sortant du serveur (`HTTPS_PROXY`, proxy Windows) est ignoré pour
elles. Le serveur doit donc pouvoir ouvrir la connexion vers l'hôte de la source ; une source joignable seulement par un
proxy n'est pas prise en charge. Si l'adresse d'un proxy figure dans `Sources:Destinations`, retirez-la.

Si l'adresse d'une source change d'hôte, de port ou de schéma, le mot de passe ou le jeton enregistré est effacé : il
est à ressaisir.

### HTTPS sans IIS ni mandataire

Kestrel peut porter le certificat lui-même, par les réglages standard d'ASP.NET Core :

```
--urls https://0.0.0.0:443
AETOOL_Kestrel__Certificates__Default__Path=/chemin/certificat.pfx
AETOOL_Kestrel__Certificates__Default__Password=…
```

### Connexion par Microsoft Entra ID

1. Dans Entra ID, inscrire une application « web », avec l'adresse de redirection `https://<adresse de l'outil>/signin-entra`,
   une clé secrète, et l'autorisation déléguée `User.Read` de Microsoft Graph.
2. Régler `Auth:Mode=entra`, `Auth:Entra:TenantId`, `ClientId`, `ClientSecret`, et au moins un identifiant dans
   `Auth:Entra:Administrators`.
3. Le serveur doit pouvoir joindre `login.microsoftonline.com` et `graph.microsoft.com`.

Les rôles restent gérés dans l'outil : Entra ID dit qui est la personne, l'administrateur de l'outil dit ce qu'elle peut faire.

**Qui entre (décision 018)**. Par défaut, mode strict : une personne entre si un administrateur a préparé son compte
(Administration › Utilisateurs › Ajouter, avec son UPN), ou si elle figure dans `Auth:Entra:Administrators`. Les autres
voient « Vous n'avez pas encore de compte dans l'outil » ; leur tentative est inscrite au journal, avec leur UPN, pour
que l'administrateur puisse préparer le compte.

**Comptes rattachés**. L'outil reconnaît une personne par son identifiant Entra immuable, pas par son UPN, qui change et
peut être redonné à quelqu'un d'autre. Un compte préparé, ou créé avant cette règle (décision 018), est « non rattaché » jusqu'à
la première connexion de la personne : la liste des comptes le signale. **Désactivez le compte d'une personne partie
tant qu'il est « non rattaché »** : son UPN pourrait être donné à une nouvelle recrue avant. Une fois rattaché, un
compte ne passe jamais à une autre personne ; un changement d'UPN est suivi et inscrit au journal.

**Réserver l'accès à des personnes nommées (décision 012)**. Recommandé en plus du mode strict : Entra ID refuse alors
les personnes non approuvées avant qu'elles atteignent l'outil. Indispensable avec `CreationAutomatique=true`, sans quoi
toute personne du locataire qui se connecte reçoit un compte.
1. Dans Entra ID › Applications d'entreprise › l'application de l'outil › Propriétés : **« Affectation obligatoire ? » = Oui**
   (« Assignment required? » = Yes).
2. Créer un groupe de sécurité des personnes approuvées (par exemple « Outil d'architecture – utilisateurs ») et l'affecter à
   l'application (Utilisateurs et groupes › Ajouter). Seuls ses membres peuvent alors se connecter ; les autres reçoivent un
   refus d'Entra ID, avant d'atteindre l'outil.
3. Revoir la liste des membres à chaque ouverture à une nouvelle population, et au moins une fois par an, avec la liste des
   comptes de l'outil (Administration › Utilisateurs).

**Accès en lecture d'un lecteur**. Un compte lecteur est créé « sans l'infrastructure » : il ne voit ni les serveurs, ni
les réseaux, ni les équipements, ni les flux techniques (décision 012, point 2). L'administrateur ouvre « tout le
référentiel » compte par compte, dans Administration › Utilisateurs. Contributeurs, valideurs et administrateurs voient
tout.

**Ce mode n'a pas pu être essayé sur un locataire réel pendant le développement : le valider en recette avant de s'y fier.**

## Mettre à jour

1. Sauvegarder (menu Administration › Sauvegardes › « Sauvegarder maintenant »), ou copier le dossier de données.
2. Arrêter l'application.
3. Remplacer le contenu du dossier du programme par la nouvelle livraison. **Ne pas toucher au dossier de données.**
4. Redémarrer. Si le format des données a évolué, la migration se fait à la première lecture, après copie de l'original
   (`referentiel.avant-migration-v<n>.json`).
5. Vérifier `https://<adresse>/api/health` : la version annoncée est la nouvelle.

Exécutable portable : fermer la fenêtre de l'outil, remplacer l'exe par le nouveau, garder `donnees\`, relancer.

Passage à la 0.15.13 : les comptes **lecteurs déjà créés** passent « sans l'infrastructure » (décision 012). Pour rendre à
l'un d'eux tout le référentiel, Administration › Utilisateurs › Accès en lecture.

Passage à la 0.15.50 (SEC-01, durcissement de sécurité) :
- **les sources REST existantes** : déclarer leur hôte dans `Sources:Destinations` **avant** la mise à jour, sinon
  elles sont refusées. Vérifiez aussi l'adresse de vos sources après la mise à jour : un secret enregistré auparavant
  est lié à l'adresse qu'il servait à ce moment-là ;
- **HTTPS** : un serveur en HTTP sans mandataire déclaré ne démarre plus (voir « HTTPS obligatoire ») ;
- **Entra** : `TenantId` doit être le GUID du locataire, et seules les personnes dont le compte est préparé entrent,
  sauf avec `CreationAutomatique=true`.

Revenir en arrière : remettre l'ancienne livraison **et** l'ancien fichier (la copie d'avant migration, renommée
`referentiel.json`). Une version ancienne ne sait pas lire un format plus récent.

## Vérifier l'installation

- `GET /api/health` répond `{"status":"ok","version":"…"}` sans connexion.
- La page d'accueil demande une connexion ; après connexion, Administration › Sauvegardes montre le dossier de données attendu.
- Le journal de démarrage ne contient aucun des deux avertissements cités plus haut.
