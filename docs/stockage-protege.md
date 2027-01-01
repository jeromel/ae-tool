# Pilote de stockage protégé sur poste individuel

**Données fictives uniquement.** Ce pilote de la [décision 038](decisions/038-confidentialite-poste.md) est facultatif. Le démarrage ne convertit aucun dossier existant. Une commande séparée réalise la migration hors ligne. L’installation standard conserve son fonctionnement et ses fichiers lisibles. Un seul processus peut écrire dans le dossier.
**Passage au schéma 18 (provenance et reçus des dossiers de terrain, après le schéma 17 du constat de publication).** Conserver une copie complète du dossier et les moyens de récupération avant la mise à jour. Le pilote protégé refuse les fichiers de schéma incompatible. Pour les essais, repartir d’un dossier fictif compatible. Restaurer la copie avec son ancienne version du logiciel en cas de retour arrière. Les saisies postérieures à la copie seront perdues. Les reçus d’usage unique sont conservés lors d’une restauration dans la version courante.


## Périmètre

| Support | Traitement |
|---|---|
| referentiel.ae | Instantané authentifié et chiffré du graphe et du journal réunis |
| Sauvegardes .json.gz.ae | Compression en mémoire puis protection liée au nom du fichier. Garder son nom lors du téléchargement |
| Temporaires de ces écritures | Seul le contenu déjà protégé passe par le remplacement atomique |
| Données annexes | Comptes, profils et résultats de sources, configuration et rapports de lots, ateliers et historiques de dessin sont protégés par fichier. Leurs noms, tailles et dates restent visibles. |
| Hors dossier | Les fichiers échangés, les publications, les traces externes et les fichiers d’import restent à sécuriser séparément. |

Le pilote utilise ASP.NET Core Data Protection avec une finalité distincte pour les sauvegardes. Le trousseau dédié doit rester hors du dossier de données et hors de toute racine web ou synchronisation. Sous Windows, DPAPI le lie au compte. Hors Windows, les clés sur disque restent en clair et dépendent des permissions et du chiffrement du volume. La copie des clés et du dossier ensemble peut suffire à lire les données. Un processus exécuté sous le compte autorisé peut accéder au contenu.

## Contrôle des droits à l’ouverture du pilote

Le contrôle s’applique au stockage protégé sur poste individuel, y compris au transfert depuis ou vers un dossier protégé. Il laisse les droits en place. En cas de refus, conserver les fichiers et faire vérifier les permissions par l’exploitation. Ne pas supprimer le repère ni réinitialiser le stockage. Le stockage standard ne bénéficie pas de ce contrôle.

- Sous Windows, le contrôle porte sur les dossiers des données et des clés, leur contenu, le dossier du repère, le repère concerné, son temporaire et son verrou. Le propriétaire et les autorisations sont vérifiés par identifiant de sécurité. Le pilote accepte le compte courant, SYSTEM et les administrateurs locaux. Les entrées spéciales CREATOR OWNER et OWNER RIGHTS sont tolérées pour un propriétaire vérifié. Toute autorisation à un autre compte ou groupe, même héritée ou compensée par un refus, peut bloquer le démarrage. Faire confirmer cette liste par le RSSI avant déploiement.
- Sous Unix, réserver les trois dossiers au compte d’exécution (mode 700). Un dossier créé en 755 peut désormais empêcher l’ouverture. Faire contrôler aussi le propriétaire. Le mode seul ne prouve pas son identité.
- Le contrôle a lieu à l’ouverture. Il ne surveille pas en continu les changements de permissions. Vérifier également les répertoires parents, le chiffrement du volume, les copies et les emplacements synchronisés.

## Premier essai

Sur un volume chiffré, préparer deux répertoires locaux vides, disjoints et privés, sans liens symboliques. Restreindre les deux au compte d’exécution (sous Unix, mode 700). Sous Windows, un dossier créé à la racine de `C:\` est souvent modifiable par les autres comptes du poste : retirer l’héritage des droits, ou choisir un dossier de son profil local. Pour un essai guidé et automatisé, suivre [la recette Windows](recette-windows.md). Utiliser un profil de lancement dédié, une écoute locale et l’authentification nominative habituelle. Exemple de paramètres pour Windows, à ajouter à la commande de démarrage de l’API.

```text
--DataPath=C:\AE-Test\donnees\referentiel.ae
--Storage:KeyDirectory=C:\AE-Test\cles-pilote
--Storage:InitializeProtected=true
```

Le premier code d’installation en mode local est affiché sur la console interactive uniquement. Ne pas rediriger la sortie de cette première exécution. Le dossier contient un marqueur v2. Le précédent pilote v1 est refusé pour éviter de confondre des fichiers annexes lisibles avec des fichiers protégés.

Dès le deuxième démarrage, retirer le dernier paramètre. Conserver les deux chemins absolus. Ne jamais réinitialiser pour contourner une erreur. Vérifier la mention « Pilote sur données fictives » dans **Sauvegardes**. Ajouter un objet fictif, sauvegarder, relancer et restaurer. Le contenu métier des échanges autorisés reste dans les formats habituels. Les exports sont à protéger séparément.

## Reprise et limites

- Conserver une copie cohérente hors ligne, application arrêtée, avec le marqueur caché `.ae-protected`, le fichier principal et les sauvegardes. Sécuriser le trousseau séparément. Prévoir aussi les autres données de l’application selon le [guide d’exploitation](exploitation.md).
- Un fichier principal absent, altéré ou de schéma incompatible bloque l’ouverture. Après interruption, préserver tous les fichiers, y compris les temporaires. Reprendre une copie complète vérifiée dans un autre dossier isolé. Un enregistrement coupé s'achève à la réouverture, seulement si le temporaire est exactement celui de l'inventaire. Le pilote ne sait pas recréer le dossier à partir du seul téléchargement.
- Un inventaire authentifié dans le dossier des clés contrôle les fichiers actifs au redémarrage. Remplacer un fichier par une ancienne copie valide sans remettre aussi l’inventaire bloque l’ouverture. Remettre ensemble les deux dossiers à une date antérieure ferme l’outil, voir ci-dessous. L’historique est authentifié en bloc. Chaque ajout réécrit le graphe et le journal, y compris lors des connexions.
- Le trousseau se crée uniquement à l’initialisation. La rotation automatique est désactivée à la réouverture. La rotation hors ligne et le secours par certificat doivent encore être qualifiés sur les postes cibles. Aucun engagement de récupération après perte du compte ou des clés.
- Avant déploiement, exécuter la recette complète de la décision 038, dont la reprise sur un second poste et les mesures de mémoire et de latence à 6 et 50 Mo. Les essais dans deux répertoires d’une même machine ne couvrent pas ces situations.

## L’outil est fermé au démarrage

L’outil garde un repère du dernier état connu dans le profil local du compte qui le lance (`%LOCALAPPDATA%\AeTool\reperes` sous Windows, `~/.local/share/AeTool/reperes` sous Linux). Exclure ce dossier des sauvegardes du dossier de données : remis en même temps, il ne sert plus. Pour un service sans profil, préciser un dossier local avec `--Storage:WitnessDirectory`. Si le dossier ouvert ne fait pas suite à ce repère, le navigateur affiche « Consultation suspendue » et la fenêtre de l’outil donne les dates et la marche à suivre.

1. **Chercher l’état récent.** S’il existe, arrêter l’outil, remettre le dossier et le trousseau récents, relancer. C’est tout.
2. **Sinon, reprendre l’ancien.** Outil arrêté, dans une fenêtre et sans rediriger la sortie, avec les mêmes réglages que d’habitude, mode de connexion compris.

```powershell
dotnet AeTool.Api.dll --reprendre-etat --DataPath=C:\Donnees\referentiel.ae --Storage:KeyDirectory=C:\Cles --Raison=restauration --Administrateur=IDENTIFIANT
```

Sans `--Raison`, la commande montre les dates et ne change rien. Elle affiche un mot de passe temporaire pour cet administrateur, qui entre seul. Il confirme ou désactive ensuite chaque compte dans **Utilisateurs**, ressaisit les secrets des sources et reprogramme les comparaisons.

- **Nouveau poste, dossier déplacé ou copie de travail** : `--Raison=nouveau-poste` ou `--Raison=copie` suffit. Si la copie est plus ancienne que le dernier travail, ajouter `--Administrateur`.
- **Coupure de courant** : si le profil et le dossier sont sur deux disques, l’outil peut se fermer à tort. Utiliser `--Raison=panne` avec `--Administrateur`.
- **Personne ne sait pourquoi** : `--Raison=inconnu`. L’outil reste fermé. Ne rien effacer et prévenir le responsable sécurité.
- **Transfert refusé vers un emplacement déjà utilisé** : la source n’est pas la suite de ce qu’il a connu. Choisir un autre dossier.
- **Annuaire Microsoft, dossier repris sans aucun compte** : personne n’est à désigner. Vérifier d’abord les administrateurs de la configuration et la création automatique, car une personne retirée pourrait rentrer.
- **Ancien emplacement après un transfert** : le retirer ou l’archiver. Il s’ouvre encore, sans alerte.
- **Pas détecté** : le retour en arrière de toute la machine ou du profil, et l’action d’une personne qui dispose du compte d’exécution.

Dans le dossier des clés, `cles-ecartees-*` garde les anciennes clés de session. Les supprimer une fois la reprise vérifiée.

## Migrer ou renouveler le trousseau hors ligne

Arrêter le service et conserver une sauvegarde indépendante. Préparer deux répertoires cibles privés, vides et disjoints de la source et du trousseau précédent. Ne pas utiliser de jonctions ou de liens. Le transfert exige les comptes, un administrateur actif et un journal lisible. Vérifier les fichiers inconnus ou temporaires avant de relancer. Avec une API publiée, exécuter par exemple sous PowerShell, en adaptant les chemins absolus.

```powershell
dotnet AeTool.Api.dll --transfer-storage --Source=C:\Ancien\referentiel.json --DataPath=C:\Nouveau\referentiel.ae --Storage:KeyDirectory=C:\ClesNouvelles
```

Pour renouveler les clés d’un pilote protégé, utiliser le chemin du fichier source `referentiel.ae` et ajouter `--SourceStorage:KeyDirectory=C:\ClesAnciennes`. Une destination neuve génère un autre trousseau. Le transfert conserve les archives sans appliquer de quota. Les quotas normaux s’appliquent aux sauvegardes suivantes.

Pour une récupération indépendante du compte, configurer au transfert et aux démarrages suivants `--Storage:Certificate=EMPREINTE` avec l’empreinte du certificat RSA approuvé dans le magasin personnel de l’utilisateur, clé privée accessible. Ajouter `--SourceStorage:Certificate=ANCIENNE_EMPREINTE` pour ouvrir une source déjà liée à un certificat. Prévoir un secours indépendant de la clé privée sous contrôle de l’exploitation. Ne jamais placer le secret ou le fichier de clé privée dans les arguments, dans le dossier du référentiel ou dans les traces.

La cible ne devient utilisable qu’après relecture du référentiel, des annexes et de chaque sauvegarde. En cas d’échec, conserver la source, isoler la destination incomplète et recommencer vers deux dossiers neufs. Après succès, lancer avec les chemins cibles sans option d’initialisation. Vérifier les comptes et les accès, ressaisir les secrets des connecteurs, valider la lecture des dessins et éprouver la restauration avant de retirer les anciens supports. La migration ne supprime pas les copies en clair d’origine.

## Mesure indicative en environnement Linux

Essai ponctuel sur un texte synthétique répétitif. Les durées incluent la réouverture et la lecture, puis pour la restauration la lecture de l’archive et la réécriture du référentiel. Le pic est celui du processus sur la séquence de tests. Une reprise avec le certificat de test dans un second profil Linux a réussi après refus sans le certificat.

| Charge ajoutée | Écriture | Ouverture | Restauration | Pic mémoire |
|---|---:|---:|---:|---:|
| 6 Mio | 186 ms | 408 ms | 201 ms | 164 Mio |
| 50 Mio | 1 595 ms | 809 ms | 451 ms | 1 189 Mio |

Mesurer à nouveau sur un graphe représentatif et sur le poste bureautique cible. Les deux profils utilisaient le même hôte Linux et le même compte système.

## Banc de qualification sur graphe fictif

Depuis la racine du dépôt, sur un poste disposant du SDK .NET et de Node.js du projet, lancer la commande suivante. Aucun serveur ni fichier de l’entreprise n’est nécessaire.

```powershell
node outils/banc-poste.mjs
```

Utiliser le compte habituel sans élévation. Avant l’essai, vérifier que le dossier temporaire du compte est privé, sur un volume local chiffré et hors synchronisation. Fermer les traitements lourds et conserver une marge de plusieurs Gio de mémoire et d’espace disque. Le banc n’accepte aucun chemin. Il crée un dossier temporaire neuf par essai, avec deux sous-dossiers distincts pour les données et le trousseau. Il les supprime à la fin, y compris en cas d’erreur gérée. Après un arrêt brutal, vérifier les éventuels résidus `ae-banc-*` du compte avant de retirer uniquement ceux de l’essai terminé.

La commande compile le projet de tests en Release et lance trois processus successifs par taille. La progression va sur la sortie d’erreur. La sortie standard contient deux lignes JSON agrégées. Vérifier le code de sortie zéro, les deux tailles et `verified: true` sur chacune. En cas d’échec, écarter toute série partielle. Pour transmettre les résultats, conserver uniquement ces lignes et le profil technique général du poste, sans son nom, chemin de compte ni trousseau.

- `seed` fixe le générateur. `bytes` représente la taille du JSON UTF-8 initial en mémoire, en octets décimaux. Le dernier objet et ses liens peuvent dépasser légèrement la cible. `encryptedBytes` mesure le fichier principal après protection. Les compteurs décrivent l’état initial.
- `openMs` mesure la réouverture après création, y compris le contrôle du stockage et le chargement dans l’espace de travail. Le cache du système peut déjà être chaud.
- `backupMs` couvre la sauvegarde manuelle et sa trace. Le banc vérifie séparément le contenu de l’archive avant la fusion des journaux.
- `writeMs` mesure la première modification d’un flux avec sauvegarde quotidienne et journalisation. Une réouverture contrôle la nouvelle cible.
- `restoreMs` comprend la copie de précaution et la restauration. Le banc rouvre ensuite les données, compare les objets et relations avec leurs propriétés, contrôle les entrées antérieures et les trois événements attendus. Les relectures de vérification sont hors chronométrage.
- Les durées donnent minimum, médiane et maximum. `peakBytes` donne le plus haut pic de mémoire résidente des trois processus. Il inclut la génération, le graphe de référence, l’archive et les relectures. Il ne représente pas la consommation habituelle de l’application.

La charge est un graphe d’applications avec relations de flux, versions, ports et journal. Elle ne modélise ni les dessins, ni les imports concurrents, ni le coût du navigateur. Les seuils restent à fixer avec l’exploitation. Ce test local ne valide ni le secours sur un second poste, ni les comptes et secrets, ni le retour en arrière de toute la machine.

### Résultats de référence du banc

Linux, deux processeurs logiques alloués, limite mémoire de 8 Gio, SDK .NET 10.0.405, Node 24.22.3, graine 3801. Trois essais par taille. Durées en millisecondes, médiane suivie de l’intervalle observé.

| Octets JSON | Objets | Flux | Journal | Ouverture | Copie | Écriture | Restauration | Pic en Mio |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 6000227 | 5024 | 10045 | 1005 | 447 (428–649) | 164 (150–265) | 114 (113–171) | 299 (288–406) | 312 |
| 50000598 | 41700 | 83397 | 8340 | 2007 (1956–2952) | 792 (661–934) | 595 (566–631) | 1105 (1092–1175) | 2075 |

### Comparaison après optimisation de la lecture

Le pilote lit directement le tampon déchiffré sans construire l’arbre JSON complet. Il exige une version de schéma explicite, unique et compatible. Les règles de mise à niveau du métamodèle restent communes aux deux lectures. Le tampon est effacé après usage, même en cas d’erreur. Les objets déjà chargés restent accessibles à la session autorisée.

En version 2, chaque lecture de l’instantané contrôle les octets contre l’inventaire chargé à l’ouverture. Substituer une ancienne copie du fichier principal après le démarrage provoque un refus. Remettre ensemble le dossier et le trousseau à un état antérieur est traité par la [décision 043](decisions/043-retour-a-un-ancien-etat.md).

Nouvelle comparaison sur le même hôte Linux avec le même banc, d’abord au commit `856bfa5`, puis avec la lecture optimisée. Trois processus par taille et par version. Les volumes, la graine et les effectifs sont identiques aux références ci-dessus. Durées médianes en millisecondes et intervalles observés. Pic maximal en Mio.

| Graphe | Lecture | Ouverture | Copie | Écriture | Restauration | Pic |
|---|---|---:|---:|---:|---:|---:|
| 6 Mo | Initiale | 560 (361–770) | 153 (125–207) | 147 (129–150) | 354 (336–429) | 270 |
| 6 Mo | Optimisée | 349 (225–578) | 175 (128–333) | 137 (111–174) | 425 (290–567) | 240 |
| 50 Mo | Initiale | 1793 (1622–1817) | 585 (578–637) | 593 (588–612) | 1055 (1053–1171) | 2087 |
| 50 Mo | Optimisée | 1382 (1279–1651) | 613 (612–700) | 561 (554–611) | 1162 (1090–1235) | 1500 |

Les deux tailles ouvrent plus vite en médiane et le processus consomme moins au pic. Les médianes de copie et de restauration ont augmenté sur ces séries courtes. Ces mesures ne suffisent pas à attribuer ces écarts à une cause précise. Les seuils sur poste Windows et la durée jusqu’à la première consultation restent à mesurer.
