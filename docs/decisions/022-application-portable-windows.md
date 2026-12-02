# 022 — Une application portable Windows, autonome, réservée au poste

**État : Proposée** (02/12/2026, EV-19, demande du PO). Points soumis au PO : le téléchargement du runtime Windows
depuis nuget.org à la publication (point 3) et l'absence de signature (point 7).

## Contexte

- Le PO veut, à chaque version, un package Windows lancé sans installation, sans droits d'administrateur, sans SDK ni
  runtime (fiche EV-19, critères W1 à W7).
- Aujourd'hui, `publier.sh` produit une archive **dépendante du cadre** : le poste doit porter le runtime ASP.NET Core
  (008). `lancer.ps1` exige le SDK.
- Un exécutable sans runtime installé doit **embarquer le runtime** (publication autonome, `--self-contained`). Les
  paquets du runtime Windows (`Microsoft.NETCore.App.Runtime.win-x64`, `Microsoft.AspNetCore.App.Runtime.win-x64`,
  hôte `win-x64`) ne sont **pas livrés avec le SDK** : constaté le 02/12/2026, le poste de l'équipe n'a que les
  paquets de ciblage et l'hôte `linux-x64`. La publication doit les télécharger depuis nuget.org.
- Les données vivent toutes dans le dossier de `DataPath` (référentiel, comptes, sources, sauvegardes, clés sous
  `cles`), écrites par remplacement atomique (`AtomicFile`). Sous Windows, les clés sont chiffrées par DPAPI, liées au
  compte Windows (`KeyStorage`).
- 020 : HTTP permis seulement sur la boucle locale, avec `Http:Autoriser = true` ; une écoute HTTP sur le réseau
  empêche de démarrer.

## Décision

1. **Forme : un dossier autonome dans un zip**, `ae-tool-<version>-win-x64.zip`, produit par `publier.sh` et
   `publier.ps1` en plus de l'archive serveur, sur la même exécution, après les mêmes contrôles (021 : outils figés,
   audit « high »). Contenu :
   ```
   ae-tool-<version>-win-x64\
     ae-tool.cmd        lanceur : c'est lui qu'on double-clique
     LISEZMOI.txt       lancer, arrêter, où sont les données, mettre à jour, effacer
     exemples\          hydreane-referentiel.xml, chargé à la demande (le référentiel est vide au premier lancement)
     app\               AeTool.Api.exe, runtime .NET, wwwroot
     donnees\           créé au premier lancement
   ```
   Publication `-r win-x64 --self-contained`, sans fichier unique, sans élagage, sans compilation native.
2. **Le lanceur porte les réglages, en clair** (comme `lancer.ps1`, 020 point 4) : écoute sur `http://127.0.0.1:<port>`
   (5080 par défaut, modifiable en tête du fichier), `DataPath` = `donnees\referentiel.json` à côté du lanceur,
   `Http:Autoriser=true`, ouverture du navigateur. La fenêtre de console reste ouverte : la fermer, ou Ctrl+C, arrête
   l'outil. Le mode d'authentification reste celui par défaut, `local` (018 n'est pas touchée) : le code de première
   connexion s'affiche dans cette fenêtre.
3. **Le runtime Windows est téléchargé depuis nuget.org à la publication**, et seulement pour ce package. Ce ne sont pas
   des dépendances au sens de la 006 : c'est le cadre .NET lui-même, de Microsoft, à la version que porte le SDK figé
   par la 021. Aucun paquet NuGet n'entre dans le code. Le service nouveau (nuget.org) est soumis à l'accord du PO.
4. **Ouverture du navigateur par l'outil**, une fois l'écoute prête, sur un réglage explicite (`Navigateur:Ouvrir`),
   jamais par défaut : un serveur ne lance pas de navigateur.
5. **Données** : dans `donnees\`, à côté de `app\`. Mettre à jour = remplacer `app\` (et le lanceur), garder
   `donnees\`. Effacer le dossier efface tout. La protection DPAPI reste : copié sur un autre poste ou un autre compte,
   le référentiel, les comptes et les vues suivent ; les **secrets des sources** ne se déchiffrent plus et sont à
   ressaisir, et les sessions sont à rouvrir. C'est voulu : un dossier copié ou une clé USB perdue ne livrent pas les
   mots de passe des sources.
6. **Clé USB (W8)** : rien ne dépend de la lettre du lecteur. Le lanceur résout ses chemins à chaque lancement
   (`%~dp0`). Les chemins absolus ne sont calculés qu'au démarrage, jamais enregistrés dans les données. DPAPI est liée
   au compte Windows, pas au chemin : même poste et même compte, une autre lettre ne change rien. Sur un autre poste,
   c'est le cas de la copie (point 5). Toutes les écritures du dossier de données vident le fichier sur le disque avant
   le remplacement (`Storage.AtomicFile`). Les comptes et les sources passent aussi par là : aujourd'hui, ils ne le
   vident pas. `LISEZMOI.txt` dit d'arrêter l'outil avant de retirer la clé.
7. **Pas de signature de code** pour cette version. Le SHA-256 du zip figure dans la note de version. `LISEZMOI.txt`
   dit comment débloquer le zip (Propriétés, « Débloquer ») avant de l'extraire. Si l'essai sous Windows montre un
   blocage par la politique de l'entreprise (AppLocker, WDAC), la signature fera l'objet d'une décision à part (certificat,
   coût, service), à soumettre au PO.

## Conséquences

- **Le runtime embarqué n'est pas mis à jour par Windows Update.** Chaque correctif de sécurité du runtime .NET demande de
  republier le package. L'exposition est réduite (écoute sur la boucle locale seulement), mais pas nulle. La note de
  version cite la version du runtime embarqué.
- Taille de l'ordre de 100 Mo une fois extrait (runtime compris) : à mesurer à la première publication.
- W5 (« pas joignable du réseau ») repose sur deux remparts : l'adresse `127.0.0.1` du lanceur, et la 020, qui refuse de
  démarrer en HTTP sur une adresse réseau même si l'on modifie le lanceur. Le pare-feu Windows ne demande rien, puisque
  rien n'écoute sur le réseau.
- W7 : chaque enregistrement est déjà écrit sur disque par remplacement atomique. Un arrêt, même brutal, ne perd que
  ce qui n'était pas encore enregistré.
- Tests : un test de garde, voisin de celui de la 021, lit les scripts et le lanceur. Il échoue si le package n'est plus
  autonome, si le lanceur écoute ailleurs que sur `127.0.0.1`, si `Http:Autoriser` ou `DataPath` disparaissent, ou si le
  package échappe aux contrôles de la 021. Un test unitaire vérifie que le navigateur ne s'ouvre que sur le réglage
  explicite. W1 à W7 ne se prouvent que sous Windows, en recette.
- Clé formatée en FAT32 ou exFAT : sans journal, le remplacement n'y est pas atomique. Retirer la clé pendant une
  écriture peut abîmer le fichier. La parade, c'est l'arrêt avant le retrait. NTFS est conseillé, sans être exigé.
- Une politique d'entreprise peut interdire d'exécuter depuis un support amovible. Comme pour la signature, rien ne la
  contourne : à essayer sur le poste du PO.
- `docs/installation.md` et `docs/securite.md` gagnent une section « application portable ».

## Écarté

- **Exécutable en fichier unique** (`PublishSingleFile`) : il extrait des bibliothèques natives dans `%TEMP%`, hors du
  dossier, et cela gêne les antivirus et les politiques d'entreprise. Il n'apporte rien quand le zip est déjà un seul
  fichier à transmettre.
- **Compilation native (AOT)** : ASP.NET Core n'y est que partiellement pris en charge (réflexion, sérialisation). Il
  faut une chaîne C++ sous Windows, et la compilation croisée depuis Linux est impossible.
- **Élagage** (`PublishTrimmed`) : non pris en charge pour ASP.NET Core sans travail d'annotation. Le gain en taille
  ne vaut pas le risque de casse silencieuse.
- **Installateur (MSI, MSIX)** : contraire au besoin (sans installation, sans droits d'administrateur).
- **Package dépendant du cadre, avec le runtime à installer** : contraire à W1.
- **Données dans `%LOCALAPPDATA%`** : le dossier ne s'emporterait plus, et ne s'effacerait plus d'un geste (W4, DSI
  prudente).
- **Retirer DPAPI pour que les secrets voyagent** : un dossier copié livrerait les mots de passe des sources en clair.
- **Port choisi au hasard** : l'adresse changerait à chaque lancement, et les marque-pages comme les sessions du
  navigateur seraient perdus. Port fixe, avec un message clair s'il est pris.
