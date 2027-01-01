# 044 · Fiabilité des échanges et du constat

Application des décisions 037 à 043 après l’audit de d0057d1. Quatre lots inchangés. Choix techniques à confirmer en recette, sans homologation des données réelles.

## 2d · Comparer et appliquer la même source

Un rapport correspond à une révision du profil de lecture, indépendante des secrets. Changer la source, son mappage ou ressaisir le secret invalide le rapport. La version est contrôlée au retour d’une lecture et à l’application sous le verrou du profil. L’attente réseau reste hors verrou. Le comptage des postes vérifie aussi que ses réglages n’ont pas changé.

Un rapport ancien sans révision doit être recalculé. Sur un profil antérieur, enregistrer le profil pour conserver sa révision entre deux démarrages. Les fichiers restent atomiques séparément, sans transaction globale.

## Traçabilité SOFIA

- L’urbaniste a demandé le contrôle de la source jusqu’à l’écriture, la séparation des rôles et la limitation des extraits avant les travaux.
- Le développement a retenu une révision technique indépendante de la provenance métier. La sécurité a demandé d’étendre le contrôle au comptage des postes.
- Les avis détaillés restent sur le bus privé. Les preuves et le point de reprise sont dans [le relais](../en-cours.md).

## 1c · Restituer les propriétés répétées

Une fiche conserve une ligne. Pour garder les cellules directement utilisables dans un tableur, chaque occurrence après la première ajoute une colonne en fin de tableau, par exemple « usage [2] ». Un suffixe _ évite les collisions avec des clés existantes. Les colonnes à valeur unique restent simples. Ce choix évite d’imposer un décodage JSON. Les consommateurs à gabarit fixe doivent accepter des colonnes supplémentaires. Aucun changement de format pour les profils CMDB.

## 4c · Emporter un brouillon

Les libellés, titres de notes et champs des objets envisagés excluent aussi les futurs noms des autres projets. Les textes saisis restent à relire avant transmission. Le rappel sur le terrain distingue demande, ouverture et vérification d’un flux. L’échéance limite le retour, pas la lecture. Le mot de passe est masqué à l’ouverture. Aucun ajout automatique de machine ou de flux depuis les notes.

## 4d · Distinguer les interventions locales

Sur proposition de l’architecte, les identités locales du créateur, du dernier intervenant sur le plan et du décideur sont séparées de la dernière écriture. L’étape conserve déjà son publieur. Une redirection technique après fusion de projets n’est pas une rédaction. Le contributeur qui reprend des lignes hors ligne intervient sur le plan, sans attester l’identité de l’auteur distant. Les intervenants intermédiaires restent dans le journal. Ce contrôle signale les cumuls connus, sans imposer une séparation des rôles.

Attributions facultatives, absentes des historiques et neutralisées à l’import et à la copie. Le JSON d’échange les exclut, contrairement à la sauvegarde. Un retour à un ancien binaire peut les perdre. Conserver une sauvegarde protégée avant retour arrière. Ne pas réinterpréter un ancien journal.

L’application recalcule et valide la publication et son jeton sous le verrou de Workspace avant toute sauvegarde. L’API traduit les refus. Le jour civil suit le registre des décisions (Europe/Paris, repli UTC si la zone est indisponible). À confirmer pour un autre site.

## S3 et S4 · Limiter la portée des conclusions

Sans mesures, la recette Windows signale des preuves incomplètes. Le rapport du ZIP indique le nombre de réponses et la page contrôlées. Les correspondances à relire ne prouvent ni une fuite ni son absence. Les postes Windows et les outils externes restent à qualifier. Les échanges réels demeurent soumis à l’avis du RSSI.

## 3d · Export SVG

Une ligne tronquée ne doit pas redevenir lisible quand le destinataire ouvre le SVG dans un éditeur. Les lignes coupées par le cadre ou leur boîte sont omises. Le PNG et le PDF gardent le rendu matriciel. Vérification dans Chromium sur un nom lisible, une ligne hors champ et une ligne tronquée.

## Relecture

Après interruption de la première revue sécurité, une seconde lecture indépendante a vérifié la protection du comptage, le retrait des attributions locales du JSON, les libellés SVG et les noms de projets dans l’extrait. Le contrôle automatique des pièces SOFIA a réussi pour les quatre rôles. Le réglage de la hauteur des lignes SVG a ensuite été affiné et vérifié par la coordination dans Chromium. Les éditeurs tiers restent à éprouver.

### Application à l’export occasionnel CMDB · S4

Le jeton de l’aperçu inclut la révision du profil source, y compris le remplacement du secret. Un réglage de comptage seul ne change pas cette révision. Au téléchargement, la vérification de la source entoure le recalcul dans le référentiel, dans le même ordre de verrouillage que les imports. Le CSV ne résout jamais implicitement une propriété multivaluée en prenant sa première valeur.

La projection globale est refusée pour les trois routes CSV. L’utilisateur choisit explicitement l’étape du projet dans l’assistant pour une cible ou un écart. La politique HTTP de non-conservation des sources ne protège pas la copie téléchargée. Voir la [recette CMDB](../recette-cmdb.md).
