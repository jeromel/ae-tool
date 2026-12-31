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
