# Une fiche, plusieurs représentations

Sur la fiche « Historique régional », le dessinateur a choisi un losange jaune dans draw.io. L’administrateur a défini une ellipse bleue pour son type « Entrepôt analytique ». Un valideur a choisi un hexagone pour cette fiche seulement.

| Dessin d’origine | Selon le métamodèle, avec réglage individuel | Après retour au visuel du type |
|---|---|---|
| ![Losange jaune](visuels-3c/dessin.png) | ![Hexagone bleu avec pictogramme de base de données](visuels-3c/individuel.png) | ![Ellipse bleue avec le même pictogramme](visuels-3c/type.png) |

## Comment le reproduire

1. Dans **Administration → Métamodèle → Types d’objets**, choisir la forme, le pictogramme et les couleurs, puis enregistrer.
2. Sur la fiche, ouvrir **Réglages avancés** avec un compte habilité. Une forme individuelle laisse les autres attributs hérités du type. **Revenir au visuel du type** efface tous les réglages individuels de cette fiche.
3. Dans **Vues → Réglages avancés → Rendu**, choisir **Selon le métamodèle** pour voir la forme effective de la carte. Choisir **Dessin d’origine** pour retrouver la géométrie importée. Dans ce dernier mode, le réglage **Couleurs** ne change que la palette.

Les zones et gabarits ronds conservent leur logique propre. AE Tool traduit les formes reconnues de draw.io et ne reproduit pas toutes les bibliothèques de dessin. Les anciens imports qui ont perdu la forme ou la couleur doivent être réimportés depuis leur source avec vérification des rapprochements. Un changement de mode ne peut pas récupérer une donnée absente.

## Recette reproductible

Avec .NET 10, Python, Chromium, Playwright et les dépendances Angular installées, exécuter depuis la racine sur des données fictives.

```sh
dotnet build backend/src/AeTool.Api -c Release
(cd frontend && npm run build)
python3 outils/recette-types.py
python3 outils/recette-ecoutes.py --isole
```

La première commande Python accepte trois arguments facultatifs dans l’ordre suivant. Le chemin PNG du formulaire, celui du diagramme ArchiMate, puis le dossier des trois captures draw.io. La seconde recette importe le XML, le classeur d’urbanisation et les trajectoires Hydréane dans un dossier temporaire et vérifie le port affiché sur le flux et sur la fiche du récepteur.
