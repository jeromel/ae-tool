# 022 — Un exécutable portable Windows, en fichier unique, réservé au poste

**État : Acceptée** (ratifiée par le PO le 02/12/2026 ; proposée et revue le même jour, EV-19). Le PO accepte :
l'exe non signé pour cette version ; la republication à chaque correctif .NET ; le conseil BitLocker To Go ; le
téléchargement du runtime Windows depuis nuget.org **par la construction**, rien n'y étant publié (point 3) ; la
distribution par les Releases d'un dépôt GitHub public (point 10).

## Contexte

- Le PO veut, à chaque version, **un seul fichier `.exe`**, copié puis lancé d'un double-clic, sans installation, sans
  décompression à la main, sans droits d'administrateur, sans SDK ni runtime. C'est la fiche EV-19, critères W1 à W9.
- Aujourd'hui, `publier.sh` produit une archive **dépendante du cadre** : le poste doit porter le runtime ASP.NET Core
  (008). `lancer.ps1` exige le SDK.
- Un exécutable sans runtime installé doit **embarquer le runtime** (`--self-contained`). Les paquets du runtime Windows
  (`Microsoft.NETCore.App.Runtime.win-x64`, `Microsoft.AspNetCore.App.Runtime.win-x64`, hôte `win-x64`) ne sont **pas
  livrés avec le SDK**. Constaté le 02/12/2026 : le poste de l'équipe n'a que les paquets de ciblage et l'hôte
  `linux-x64`. La publication doit donc les télécharger depuis nuget.org.
- En fichier unique (`PublishSingleFile`), le code .NET se charge depuis l'exécutable, sans extraction. Seules les
  bibliothèques natives et les fichiers de contenu restent dehors, sauf si on les fait extraire dans `%TEMP%`.
  L'interface Angular (`wwwroot`, 1,2 Mo) est un fichier de contenu.
- Toutes les données vivent dans le dossier de `DataPath` : référentiel, comptes, sources, sauvegardes, et les clés sous
  `cles`. Sous Windows, les clés sont chiffrées par DPAPI, liées au compte Windows (`KeyStorage`).
- 020 : HTTP n'est permis que sur la boucle locale, avec `Http:Autoriser = true`. Une écoute HTTP sur le réseau empêche
  de démarrer.

## Décision

1. **Forme : un seul fichier, `ae-tool-<version>-win-x64.exe`.** Il est publié en `-r win-x64 --self-contained
   -p:PublishSingleFile=true`, sans compression du bundle. Il est produit par `publier.sh` et `publier.ps1` en plus de
   l'archive serveur, dans la même exécution et après les mêmes contrôles (021 : outils figés, audit « high »).
2. **Rien ne s'extrait sur le disque.**
   - Les bibliothèques natives de débogage et le module IIS (`mscordaccore`, `mscordbi`, `DiaSymReader`,
     `aspnetcorev2_inprocess`) ne sont pas livrés : l'outil n'en a pas besoin pour tourner.
   - Si la première publication montre une bibliothèque native **nécessaire**, son extraction dans `%TEMP%` n'est pas
     acceptée d'office : la sortie réelle revient à Colbert avant de choisir.
   - Pas d'`IncludeAllContentForSelfExtract`.
3. **Le runtime Windows est téléchargé depuis nuget.org à la publication**, et seulement pour ce package. Ce ne sont pas
   des dépendances au sens de la 006 : c'est le cadre .NET lui-même, de Microsoft, à la version que porte le SDK figé par
   la 021. Aucun paquet NuGet n'entre dans le code. Ce service nouveau (nuget.org, en lecture seule) est accordé par le PO le 02/12/2026. La
   publication prouve que la signature des paquets est vérifiée : un paquet altéré doit être refusé (NU3xxx).
4. **L'interface est incorporée à l'exécutable.**
   - Les fichiers de `wwwroot` deviennent des ressources incorporées, uniquement dans la publication portable.
   - Un fournisseur de fichiers écrit par nous, de quelques dizaines de lignes et sans paquet (006), les sert. Il
     s'appuie sur `UseStaticFiles` et le renvoi vers `index.html`, avec le type de contenu du cadre et une ETag.
   - Le paquet `Microsoft.Extensions.FileProviders.Embedded` est écarté (006).
5. **Le mode portable est une marque de publication, pas un argument.**
   - La publication portable pose une métadonnée d'assemblage, et la publication serveur ne la pose jamais.
   - Valeurs par défaut du mode portable, toujours écrasables par la ligne de commande :
     - écoute sur `http://127.0.0.1:5080` ;
     - `Http:Autoriser=true` ;
     - `DataPath` = `donnees\referentiel.json` à côté de l'exe (`AppContext.BaseDirectory`) ;
     - ouverture du navigateur une fois l'écoute prête.
   - Le port, et lui seul, peut se changer par un `ae-tool.json` facultatif à côté de l'exe, qui ne contient qu'un champ
     `port`. Ce n'est pas une configuration générale : `Auth`, `Proxy` et `Sources` ne s'y règlent pas.
   - Port déjà pris : un message clair, et non la pile d'appels de Kestrel.
6. **Arrêt : la fenêtre de console reste visible.**
   - La fermer, ou faire Ctrl+C, arrête l'outil.
   - Le code de première connexion s'y affiche. Le mode d'authentification reste `local` (018 n'est pas touchée).
   - Pas de bouton « Quitter » dans l'interface : une route qui arrête le serveur serait une surface de plus, pour un
     confort de plus.
   - W7 ne repose pas sur l'arrêt : chaque enregistrement est déjà sur le disque (point 8).
7. **Données et exemple.**
   - Le dossier `donnees\` est créé à côté de l'exe au premier lancement. Le référentiel y est vide.
   - Mettre à jour, c'est remplacer l'exe et garder `donnees\`. Effacer l'exe et `donnees\` efface tout.
   - Hydréane est une ressource incorporée, importable depuis l'interface (« Charger l'exemple »), par le chemin
     d'import existant.
   - DPAPI reste. Sur un autre poste ou un autre compte, le référentiel, les comptes et les vues suivent. Les **secrets
     des sources** sont à ressaisir et les sessions à rouvrir. C'est voulu : une clé USB perdue ne livre pas les mots de
     passe.
   - L'avertissement « données dans le dossier du code » (`Hosting.Announce`) ne s'applique pas en mode portable :
     `donnees\` y est attendu à côté de l'exe.
8. **Clé USB (W8, W9).**
   - Rien ne dépend de la lettre du lecteur. Les chemins absolus sont calculés au démarrage et ne sont jamais
     enregistrés.
   - DPAPI est liée au compte, pas au chemin.
   - Toutes les écritures du dossier de données passent par une seule écriture atomique, qui vide le fichier sur le
     disque avant le remplacement : comptes, sources et code de première connexion compris. Aujourd'hui, seuls certains
     fichiers le font.
9. **Pas de signature de code** pour cette version.
   - Le SHA-256 de l'exe figure dans la note de version.
   - L'exe téléchargé porte la marque « venu d'Internet » : SmartScreen avertit. On passe par « Informations
     complémentaires, Exécuter quand même », ou en débloquant l'exe dans ses Propriétés.
   - Si l'essai sous Windows montre un blocage par la politique de l'entreprise (AppLocker, WDAC, exécution depuis un
     support amovible), ou un faux positif d'antivirus, la signature fera l'objet d'une décision à part (certificat,
     coût, service), à soumettre au PO.
10. **Distribution : les Releases du dépôt GitHub, public** (PO, 02/12/2026). L'exe est téléchargeable par tous.
   - Une Release par version, étiquette `v<version>` sur le commit publié, avec l'exe et son `.sha256` joints. Le texte
     de la Release reprend la note de version : runtime embarqué, empreinte, « exe non signé ».
   - L'exe est construit sur le poste de publication par `publier.sh`, après les contrôles de la 021. Ni GitHub
     Packages, qui est un registre de paquets, ni construction par GitHub Actions, qui serait un service de construction
     non accepté.
   - Seul le PO déclenche une Release, ou Emmett sur son mot donné en session.
   - L'exe ne contient aucune donnée : référentiel vide, Hydréane fictif, aucun secret. Un test de garde le vérifie.
   - L'empreinte prouve que l'exe n'a pas été abîmé, pas qu'il n'a pas été remplacé depuis le compte. D'où la double
     authentification sur le compte, et des Releases immuables si le dépôt l'offre.

## Conséquences

- **Le runtime embarqué n'est pas mis à jour par Windows Update.** Chaque correctif de sécurité du runtime .NET demande
  de republier l'exe. L'exposition est réduite (boucle locale seulement), mais pas nulle. La note de version cite la
  version du runtime embarqué.
- Taille de l'ordre de 70 à 100 Mo, sans compression : à mesurer à la première publication. Ce n'est pas un fichier
  qu'on envoie par courriel. Il se transmet par un partage ou une clé.
- W5 tient par deux remparts : l'écoute par défaut sur `127.0.0.1`, et la 020, qui refuse de démarrer en HTTP sur une
  adresse réseau, même si `--urls` est changé en ligne de commande. Le pare-feu Windows ne demande rien.
- La publication serveur ne change pas : pas de ressources incorporées, pas de marque portable, `wwwroot` sur le disque.
- Tests :
  - un test de garde lit les scripts : exe autonome et en fichier unique, sans compression ni extraction, produit
    après l'audit ;
  - des tests unitaires vérifient que :
    - les valeurs par défaut du mode portable n'existent **que** sous la marque ;
    - `ae-tool.json` ne règle que le port ;
    - le fournisseur incorporé sert `index.html`, les fichiers et le renvoi, et ne sert rien hors de ses ressources ;
    - le navigateur ne s'ouvre qu'en mode portable ;
  - un test vérifie qu'aucune écriture du dossier de données ne contourne l'écriture atomique ; il est rouge si l'on
    réintroduit un `File.Move` direct.
  - W1 à W9 ne se prouvent que sous Windows, en recette par le PO.
- Clé en FAT32 ou exFAT : sans journal, le remplacement n'y est pas atomique. Il faut arrêter l'outil avant de retirer
  la clé. NTFS est conseillé.
- `docs/installation.md` et `docs/securite.md` gagnent une section « exécutable portable ». Il n'y a plus de
  `LISEZMOI.txt` livré à côté : le même texte s'affiche dans la console au démarrage, en quelques lignes (adresse,
  dossier des données, comment arrêter).

## Écarté

- **Un zip qui contient un dossier et un lanceur `ae-tool.cmd`** : c'était la première forme proposée. Le PO veut un
  seul `.exe` (02/12/2026).
- **Extraire bibliothèques ou contenu dans `%TEMP%`** (`IncludeNativeLibrariesForSelfExtract`,
  `IncludeAllContentForSelfExtract`) : cela laisse des traces hors du dossier (DSI prudente), et les antivirus et les
  politiques d'entreprise surveillent ces extractions. Seul un besoin mesuré le ferait reconsidérer (point 2).
- **Extraire l'interface à côté au premier lancement** : ce n'est plus un fichier unique, et deux versions de
  l'interface peuvent se mêler après une mise à jour.
- **Compression du bundle** : elle réduit la taille de moitié environ, mais elle ralentit le démarrage, surtout
  depuis une clé, et un exécutable compressé ressemble davantage, pour un antivirus, à un logiciel malveillant.
- **`Microsoft.Extensions.FileProviders.Embedded`** : c'est un paquet NuGet (006), pour quelques dizaines de lignes.
- **Détection du mode portable par un argument ou par le nom du fichier** : un double-clic ne passe pas d'argument, et
  un nom de fichier se change.
- **Bouton « Quitter » dans l'interface** : voir le point 6.
- **Compilation native (AOT)** : ASP.NET Core n'y est que partiellement pris en charge (réflexion, sérialisation). Il
  faut une chaîne C++ sous Windows, et la compilation croisée depuis Linux est impossible.
- **Élagage** (`PublishTrimmed`) : non pris en charge pour ASP.NET Core sans travail d'annotation.
- **Installateur (MSI, MSIX)** et **package dépendant du cadre** : contraires à W1.
- **Données dans `%LOCALAPPDATA%`** : elles ne s'emporteraient plus et ne s'effaceraient plus d'un geste (W4).
- **Retirer DPAPI pour que les secrets voyagent** : une clé perdue livrerait les mots de passe des sources.
- **Port choisi au hasard** : les marque-pages et les sessions du navigateur seraient perdus à chaque lancement.
