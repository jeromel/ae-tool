# Essayer l’outil protégé sur Windows, puis sur un second poste

Ce guide sert au jalon S3 du [suivi](avancement.md). Il demande deux postes Windows et environ trente minutes, sans compter la construction. **Données fictives seulement** : le script les crée lui-même et n’ouvre jamais votre dossier `donnees`.

Le second poste peut être celui d’un collègue. À défaut, une autre session Windows sur le même poste donne un premier résultat, en passant aussi par une clé USB. Le script le remarque et cela ne suffit pas à clore S3.

## Avant de commencer

- Demander l’accord de la DSI **pour les deux postes** s’ils sont gérés par l’entreprise : le script lance un programme non signé, ajoute un certificat fictif au magasin personnel du compte et passe par une clé USB.
- Fermer AE Tool s’il tourne.
- Préparer un dossier avec trois fichiers côte à côte : `ae-tool-…-win-x64.exe`, son `.sha256` et `recette-windows.ps1`. Les deux premiers sont produits par `.\publier.ps1` dans `livraison\`, sur n’importe quel poste de développement qui a les versions de `outils\versions-publication`. Le script est dans `outils\`.

Placer ce dossier dans votre profil et non à la racine de `C:\`, où d’autres comptes peuvent souvent modifier les fichiers. Pour ouvrir le bon endroit, coller ces lignes dans une fenêtre PowerShell normale, pas « en tant qu’administrateur » et pas dans l’éditeur ISE :

```powershell
mkdir "$env:LOCALAPPDATA\Essai-AeTool" -Force
explorer "$env:LOCALAPPDATA\Essai-AeTool"
cd "$env:LOCALAPPDATA\Essai-AeTool"
```

Copier les trois fichiers dans la fenêtre qui s’ouvre. Garder la fenêtre PowerShell pour la suite. Si Windows refuse de lancer le script, taper `Set-ExecutionPolicy -Scope Process RemoteSigned -Force`, qui ne vaut que pour cette fenêtre, puis `Unblock-File .\recette-windows.ps1`. Si une règle de l’entreprise l’interdit encore, s’arrêter là et le signaler : c’est un résultat utile.

## 1. Premier poste

```powershell
.\recette-windows.ps1 -Etape Poste1
```

Le script fait tout seul la plus grande partie. Il vous demande trois choses.

1. **Le code d’installation**, affiché juste au-dessus. Le recopier.
2. **Un mot de passe temporaire**, affiché juste au-dessus. Le recopier.
3. **Un mot de passe pour le fichier de secours**, au choix, 12 caractères au moins. Le retenir pour le second poste. Ne pas reprendre un vrai mot de passe.

Pendant l’essai, l’outil écrit parfois « fermez cette fenêtre » ou « relancez l’outil ». Ne rien faire : le script s’en charge.

**Mesures de temps et de mémoire.** Elles demandent le code source, le SDK .NET et Node.js. Sur un poste qui les a, lancer plutôt `.\outils\recette-windows.ps1 -Etape Poste1 -Mesures` depuis le dossier du dépôt. Compter plusieurs minutes et environ 3 Gio de mémoire libre.

## 2. Transporter

À la fin, le script affiche l’emplacement du **colis** et du **fichier de secours**. Ils sont dans un dossier que l’Explorateur masque. Pour l’ouvrir :

```powershell
explorer "$env:LOCALAPPDATA\AeTool-Recette-Poste1"
```

- Sur une clé USB : le dossier `colis` et les trois fichiers du départ.
- Sur un autre support : `secours\secours.pfx`. En usage réel, le colis et le secours réunis suffisent à lire les données si le mot de passe est connu.

## 3. Second poste

Refaire les lignes de « Avant de commencer », puis copier dans le dossier ouvert les trois fichiers, le dossier `colis` et `secours.pfx`.

```powershell
.\recette-windows.ps1 -Etape Poste2 -Colis .\colis -Secours .\secours.pfx
```

Le script demande seulement le mot de passe du fichier de secours.

## 4. Lire le résultat

Sans `-Mesures`, le verdict indique désormais **PREUVES INCOMPLETES** si aucun autre écart ne prime. Le verdict CONFORME porte uniquement sur les contrôles exécutés. Pour qualifier S3, joindre les mesures à 6 et 50 Mo, vérifier les seuils avec l’exploitation et confronter les résultats des deux postes.

| Verdict | Que faire |
|---|---|
| CONFORME | Transmettre les deux fichiers `resultat-poste1.json` et `resultat-poste2.json` |
| PREUVES INCOMPLETES | Les transmettre aussi. Les lignes `NON ESSAYE` disent ce qu’il reste à prouver autrement |
| ECARTS | Les transmettre aussi. Chaque ligne `ECART` dit quel contrôle n’a pas donné le résultat attendu |
| INTERROMPU | Copier le résultat ailleurs, lancer `Nettoyer`, puis recommencer une fois. Si cela se répète, transmettre le résultat et la dernière ligne rouge, en masquant les noms de dossiers |

Ces fichiers ne contiennent ni nom de poste, ni compte, ni chemin. Ils disent en revanche si le disque est chiffré et quelle version de Windows tourne : les transmettre dans la conversation de travail, **jamais dans le dépôt, qui est public**. Ne transmettre ni le colis, ni le fichier de secours, ni une capture montrant un mot de passe.

## 5. Nettoyer

Sur chaque poste, après avoir copié le résultat :

```powershell
.\recette-windows.ps1 -Etape Nettoyer
```

Le script montre chaque dossier et attend `oui` avant de l’effacer avec son certificat fictif. Si `-Dossier` a servi à l’essai, le redonner ici. Effacer ensuite le dossier `Essai-AeTool` de chaque poste et les copies des clés USB, puis fermer la fenêtre.

## Ce que l’essai contrôle

| Sur le premier poste | Sur le second poste |
|---|---|
| Disque local, BitLocker, dossier hors OneDrive, droits des dossiers | Mêmes contrôles, et poste différent du premier |
| Aucun nom lisible sur le disque, clés liées au compte Windows | Colis arrivé intact, puis refusé sans le secours |
| Cinq arrêts brutaux du programme pendant des enregistrements | Outil fermé jusqu’à la confirmation sur la machine |
| Fichier altéré refusé, ancien dossier remis détecté, reprise et revue des comptes | Objets, liens, journal, comptes et sauvegardes retrouvés |
| Renouvellement des clés avec certificat, anciennes clés refusées | Lecteur limité à la lecture, compte retiré toujours refusé |
| Temps et mémoire à 6 et 50 Mo, sur demande | Sauvegarde du premier poste restaurée |

## Ce qu’il ne contrôle pas

- Une vraie coupure de courant.
- La connexion avec un vrai annuaire Microsoft, le fonctionnement en service Windows ou derrière IIS.
- Les écrans : le script parle directement à l’outil. Ouvrir ensuite l’application dans Edge reste utile.
- La ressaisie des secrets des sources, couverte par les tests automatiques.
- Les seuils acceptables de temps et de mémoire. Ils sont à fixer par le propriétaire du produit et l’exploitation à partir des mesures.
- Les permissions propres à votre installation réelle. Le démarrage du [stockage protégé](stockage-protege.md) contrôle désormais les dossiers de la recette. Vérifier aussi les parents et le profil avec l’exploitation.

Sur une copie de développement isolée sous Windows, exécuter `dotnet run --project backend/tests/AeTool.Tests -c Release -- --domaine Storage,Continuite`. Vérifier que la ligne « S3 Windows » est présente et réussie. Le test ajoute une autorisation à un identifiant sans utilisateur dans ses seuls dossiers temporaires. Il attend un refus puis une réouverture après retrait. Le test Unix ne valide pas cette vérification Windows.

Le script a été essayé sous Linux avec PowerShell 7, sur ses parties communes. **Rien n’est encore prouvé sous Windows.**
