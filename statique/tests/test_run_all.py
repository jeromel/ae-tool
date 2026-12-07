"""Tests de run_all.py (bibliothèque standard seule) : python3 -m unittest discover -s statique/tests

Les tests avec le moteur ne tournent que si AETOOL_MOTEUR désigne AeTool.Api.dll (sinon ils sont ignorés, et le disent).
"""
import csv
import html
import json
import os
import shutil
import sys
import tempfile
import unittest
import urllib.parse
from collections import Counter
from pathlib import Path

ICI = Path(__file__).resolve().parent
sys.path.insert(0, str(ICI.parent))
import fouille  # noqa: E402
import run_all  # noqa: E402

EXEMPLES = ICI.parent.parent / "exemples" / "hydreane"


class Tables(unittest.TestCase):
    def test_csv_trie_bom_point_virgule_vide_inconnu_et_contrat(self):
        with tempfile.TemporaryDirectory() as d:
            d = Path(d)
            (d / "tables").mkdir()
            (d / "contrats").mkdir()
            run_all.ecrire_table(d, "essai", [("id", "identifiant"), ("nom", "nom")], [["b", None], ["a", "Écluse ; nord"]], ["id"], "essai")
            texte = (d / "tables" / "essai.csv").read_bytes().decode("utf-8")
            self.assertTrue(texte.startswith("﻿id;nom\r\n"), texte)
            self.assertEqual(texte.splitlines()[1:], ['a;"Écluse ; nord"', "b;"])
            contrat = json.loads((d / "contrats" / "essai.json").read_text(encoding="utf-8"))
            self.assertEqual(contrat["cle"], ["id"])
            self.assertEqual([c["nom"] for c in contrat["colonnes"]], ["id", "nom"])
            self.assertEqual(contrat["lignes"], 2)


class ArretClair(unittest.TestCase):
    def test_sans_moteur_ni_sources(self):
        with tempfile.TemporaryDirectory() as d:
            with self.assertRaisesRegex(run_all.Arret, "introuvable"):
                run_all.construire(Path(d), Path(d) / "absent.dll")
            (Path(d) / "moteur.dll").write_bytes(b"")
            with self.assertRaisesRegex(run_all.Arret, "pas de dossier sources"):
                run_all.construire(Path(d), Path(d) / "moteur.dll")
            (Path(d) / "sources").mkdir()
            with self.assertRaisesRegex(run_all.Arret, "aucune source"):
                run_all.construire(Path(d), Path(d) / "moteur.dll")


@unittest.skipUnless(os.environ.get("AETOOL_MOTEUR"), "AETOOL_MOTEUR non défini : tests avec le moteur ignorés")
class AvecLeMoteur(unittest.TestCase):
    def setUp(self):
        self.projet = Path(tempfile.mkdtemp(prefix="projet-"))
        (self.projet / "sources" / "archi").mkdir(parents=True)
        shutil.copy(EXEMPLES / "hydreane-referentiel.xml", self.projet / "sources" / "archi")
        self.moteur = Path(os.environ["AETOOL_MOTEUR"])

    def tearDown(self):
        shutil.rmtree(self.projet)

    def test_deux_constructions_donnent_les_memes_tables(self):
        premiere = run_all.construire(self.projet, self.moteur)
        avant = {p.name: p.read_bytes() for p in (premiere / "tables").iterdir()}
        run_all.construire(self.projet, self.moteur)
        apres = {p.name: p.read_bytes() for p in (premiere / "tables").iterdir()}
        self.assertEqual(sorted(avant), sorted(apres))
        for nom in avant:
            self.assertEqual(avant[nom], apres[nom], nom)
        self.assertGreater(avant["objets.csv"].count(b"\n"), 500)

    def test_une_source_illisible_arrete_tout_et_garde_le_calcul_precedent(self):
        run_all.construire(self.projet, self.moteur)
        objets = (self.projet / "calcule" / "tables" / "objets.csv").read_bytes()
        (self.projet / "sources" / "archi" / "zz.xml").write_text("<pas du xml", encoding="utf-8")
        with self.assertRaisesRegex(run_all.Arret, r"étape archi, fichier sources/archi/zz.xml : .*xml-invalide"):
            run_all.construire(self.projet, self.moteur)
        self.assertEqual(objets, (self.projet / "calcule" / "tables" / "objets.csv").read_bytes())
        self.assertEqual(sorted(p.name for p in self.projet.iterdir()), ["calcule", "publie", "sources"], "aucun reste de construction")


def lire(chemin: Path):
    """En-tête et lignes d'une table publiée, en vérifiant l'encodage de la 027 §7 (BOM, LF)."""
    brut = chemin.read_bytes()
    assert brut.startswith("\ufeff".encode()), f"{chemin.name} : pas de BOM"
    assert b"\r\n" not in brut, f"{chemin.name} : fin de ligne CRLF"
    import csv
    rangees = list(csv.reader(brut.decode("utf-8-sig").splitlines(), delimiter=";"))
    return rangees[0], rangees[1:]


@unittest.skipUnless(os.environ.get("AETOOL_MOTEUR"), "AETOOL_MOTEUR non défini : tests avec le moteur ignorés")
class Publication(unittest.TestCase):
    """Décision 027 sur Hydréane (Archi et classeur) : contrats, correspondance, fouille G3, déterminisme."""

    @classmethod
    def setUpClass(cls):
        cls.projet = Path(tempfile.mkdtemp(prefix="projet-"))
        for sous, f in (("archi", "hydreane-referentiel.xml"), ("urbanisation", "hydreane-referentiel-urbanisation.xlsx")):
            (cls.projet / "sources" / sous).mkdir(parents=True)
            shutil.copy(EXEMPLES / f, cls.projet / "sources" / sous)
        run_all.construire(cls.projet, Path(os.environ["AETOOL_MOTEUR"]))
        cls.publie = cls.projet / "publie"

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.projet)

    def tables(self, perimetre):
        return {p.stem: lire(p) for p in sorted((self.publie / perimetre / "tables").glob("*.csv"))}

    def test_chaque_table_respecte_son_contrat(self):
        for perimetre in ("tout", "metier"):
            tables = self.tables(perimetre)
            contrats = {p.stem for p in (self.publie / perimetre / "contrats").glob("*.json")}
            self.assertEqual(contrats, set(tables), perimetre + " : une table sans contrat, ou l'inverse")
            objets = {r[0] for r in tables["objets"][1]}
            relations = {r[0] for r in tables["relations"][1]}
            for nom, (entete, rangees) in tables.items():
                contrat = json.loads((self.publie / perimetre / "contrats" / f"{nom}.json").read_text(encoding="utf-8"))
                self.assertEqual(entete, [c["nom"] for c in contrat["colonnes"]], f"{perimetre}/{nom} : colonnes")
                cle = [entete.index(k) for k in contrat["cle"]]
                cles = [tuple(r[k] for k in cle) for r in rangees]
                self.assertEqual(len(cles), len(set(cles)), f"{perimetre}/{nom} : clé en double")
                self.assertEqual(cles, sorted(cles), f"{perimetre}/{nom} : lignes non triées par la clé")
                for r in rangees:
                    self.assertEqual(len(r), len(entete), f"{perimetre}/{nom} : ligne de longueur fausse")
                if nom in run_all.publier.COLONNES or nom == "autres-noms":
                    self.assertTrue({r[0] for r in rangees} <= objets, f"{perimetre}/{nom} : id hors de objets")
                if nom.startswith("relations-"):
                    self.assertTrue({r[0] for r in rangees} <= relations, f"{perimetre}/{nom} : id hors de relations")
            for r in tables["relations"][1]:
                self.assertIn(r[2], objets, f"{perimetre} : relation {r[0]}, « de » absent")
                self.assertIn(r[3], objets, f"{perimetre} : relation {r[0]}, « vers » absent")

    def test_tout_type_du_moteur_a_sa_ligne_de_correspondance(self):
        with tempfile.TemporaryDirectory() as d, run_all.Moteur(Path(os.environ["AETOOL_MOTEUR"]), Path(d)) as m:
            types = {t["key"] for t in m.get("/metamodel")["objectTypes"]}
        self.assertEqual(sorted(types - set(run_all.publier.FIXE)), [], "types du moteur sans ligne (027 §2)")

    def test_g3_le_jeu_metier_ne_contient_rien_d_infrastructure(self):
        cherches = fouille.secrets(self.publie / "tout")
        quoi = Counter(q.split(" ")[0] for q in cherches.values())
        self.assertGreater(quoi["identifiant"], 100, "le jeu Hydréane doit avoir de l'infrastructure")
        self.assertGreater(quoi["nom"], 50)
        self.assertGreaterEqual(quoi["valeur"], 2, "valeurs des tables retirées (socles.editeur…)")
        self.assertEqual(fouille.fouiller(self.publie / "tout", self.publie / "metier"), [])
        metier = self.publie / "metier"
        self.assertEqual(sorted(run_all.publier.TABLES_MARQUEES & {p.stem for p in (metier / "tables").glob("*.csv")}), [])
        entete_pa = lire(metier / "tables" / "points-acces.csv")[0]
        for c in ("acces_prive", "acces_prive_solution", "verifie_le"):
            self.assertNotIn(c, entete_pa)
        self.assertIn("acces_distance", entete_pa)
        self.assertEqual(lire(metier / "tables" / "proprietes-libres.csv")[1], [], "aucune propriété classée : aucune ne passe")

    def test_g3_la_fouille_est_rouge_sur_le_jeu_complet_et_sous_chaque_forme(self):
        with tempfile.TemporaryDirectory() as d:
            faux = Path(d) / "metier"
            shutil.copytree(self.publie / "tout", faux)
            fuites = fouille.fouiller(self.publie / "tout", faux)
            self.assertGreater(len({s for _, s, _ in fuites}), 150, "construit depuis « tout », le « métier » doit être rouge")
            nom = next(s for s, q in fouille.secrets(self.publie / "tout").items() if q.startswith("nom") and " " in s)
            for forme in (html.escape(nom), urllib.parse.quote(nom), json.dumps(nom)):
                propre = Path(d) / "propre"
                shutil.rmtree(propre, ignore_errors=True)
                shutil.copytree(self.publie / "metier", propre)
                (propre / "page.html").write_text(f"<p>{forme}</p>", encoding="utf-8")
                self.assertEqual([s for _, s, _ in fouille.fouiller(self.publie / "tout", propre)], [nom], forme)

    def test_g3_le_metier_ne_se_construit_que_sur_la_projection_du_moteur(self):
        etat = {"Metamodel": {"ObjectTypes": [{"Key": "application", "LayerKey": "applicative", "Roles": ["application"]},
                                              {"Key": "noeud", "LayerKey": "technique", "Roles": []}],
                              "RelationshipTypes": [], "PropertyDefinitions": []},
                "Objects": {"a": {"Id": "a", "TypeKey": "application", "Name": "CRM", "Properties": []},
                            "s": {"Id": "s", "TypeKey": "noeud", "Name": "SRV-CRM-01", "Properties": []}},
                "Relationships": {}}
        projete = json.loads(json.dumps(etat))
        del projete["Objects"]["s"]
        marque = json.loads(json.dumps(projete))
        marque["Objects"]["a"]["Properties"] = [{"Key": "vlan.id", "Value": "VLAN-42"}]
        for metier, attendu in ((None, "pas d'état"), (etat, "SRV-CRM-01"), (marque, "vlan.id")):
            with tempfile.TemporaryDirectory() as d, self.assertRaises(KeyError) as e:
                run_all.publier.publier(etat, {}, Path(d), etat_metier=metier)
            self.assertIn(attendu, str(e.exception))
            self.assertIn("G3", str(e.exception))
        with tempfile.TemporaryDirectory() as d:
            run_all.publier.publier(etat, {}, Path(d), etat_metier=projete)
            self.assertEqual([r[2] for r in lire(Path(d) / "metier" / "tables" / "objets.csv")[1]], ["CRM"])

    def test_proprietes_libres_au_metier_seulement_classees_visibles(self):
        etat = {"Metamodel": {"ObjectTypes": [{"Key": "application", "LayerKey": "applicative", "Roles": ["application"]}],
                              "RelationshipTypes": [], "PropertyDefinitions": [
                                  {"Key": "visible", "Infrastructure": False}, {"Key": "marquee", "Infrastructure": True},
                                  {"Key": "jamais", "Infrastructure": None}]},
                "Objects": {"a": {"Id": "a", "TypeKey": "application", "Name": "CRM", "Properties": [
                    {"Key": k, "Value": "V-" + k} for k in ("visible", "marquee", "jamais", "vlan.id")]}},
                "Relationships": {}}
        with tempfile.TemporaryDirectory() as d:
            metier = json.loads(json.dumps(etat))
            metier["Objects"]["a"]["Properties"] = [x for x in metier["Objects"]["a"]["Properties"] if x["Key"] in ("visible", "jamais")]
            run_all.publier.publier(etat, {}, Path(d), etat_metier=metier)
            metier = lire(Path(d) / "metier" / "tables" / "proprietes-libres.csv")[1]
            tout = lire(Path(d) / "tout" / "tables" / "proprietes-libres.csv")[1]
        self.assertEqual([r[1] for r in metier], ["visible"])
        self.assertEqual({r[1]: r[3] for r in tout}, {"visible": "non", "marquee": "oui", "jamais": "non"})

    def test_relations_fixes_de_la_027_sur_hydreane(self):
        from collections import Counter
        tout = self.tables("tout")
        types = {r[0]: r[1] for r in tout["objets"][1]}
        par = Counter((r[1], types[r[2]], types[r[3]]) for r in tout["relations"][1])
        for attendu in [("sert", "projet", "capacite"), ("dans-zone", "serveur", "zone-reseau"), ("dans-zone", "equipement", "zone-reseau"),
                        ("range", "bloc-fonctionnel", "application"),
                        ("repose-sur", "application", "socle"), ("porte", "flux", "donnee"), ("heberge", "serveur", "application")]:
            self.assertGreater(par[attendu], 0, attendu)
        liens = {(d, v) for (t, d, v) in par if t == "lien"}
        self.assertFalse([k for k in par if k[1] == "site" and k[2] in ("serveur", "equipement", "partage-fichiers")], "site : plus de relation")
        entete, rangees = tout["partages-fichiers"]
        self.assertTrue(any(r[entete.index("site")] for r in rangees), "partages-fichiers.site rempli")
        self.assertIn(("capacite", "chaine-valeur"), liens)
        entete, rangees = tout["serveurs"]
        self.assertGreater(sum(1 for r in rangees if r[entete.index("site")]), 10, "serveurs.site rempli")
        entete, rangees = tout["equipements"]
        self.assertGreater(sum(1 for r in rangees if r[entete.index("site")]), 10, "equipements.site rempli")

    def test_deux_passages_donnent_des_fichiers_identiques(self):
        avant = {p.relative_to(self.publie): p.read_bytes() for p in self.publie.rglob("*") if p.is_file()}
        run_all.construire(self.projet, Path(os.environ["AETOOL_MOTEUR"]))
        apres = {p.relative_to(self.publie): p.read_bytes() for p in self.publie.rglob("*") if p.is_file()}
        self.assertEqual(sorted(avant), sorted(apres))
        for k in avant:
            self.assertEqual(avant[k], apres[k], str(k))


BOM = "\ufeff"


class SaisiesSansMoteur(unittest.TestCase):
    def etat(self):
        app = lambda i, n: {"Id": i, "TypeKey": "application", "Name": n, "Properties": [], "Source": "archi"}  # noqa: E731
        return {"Metamodel": {"ObjectTypes": [{"Key": "application", "LayerKey": "applicative", "Roles": ["application"]}],
                              "RelationshipTypes": [], "PropertyDefinitions": []},
                "Objects": {"a": app("a", "CRM"), "b": app("b", "crm"), "c": app("c", "Flotte")}, "Relationships": {}}

    def test_etapes_et_taches_ajouter_modifier_retirer(self):
        proc = lambda i, n, t="": {"Id": i, "TypeKey": "processus", "Name": n, "Source": "urbanisation",  # noqa: E731
                                   "Properties": [{"Key": "processus.taches", "Value": t}] if t else []}
        etat = {"Metamodel": {"ObjectTypes": [{"Key": "processus", "LayerKey": "metier", "Roles": []}],
                              "RelationshipTypes": [{"Key": "composition", "Roles": ["decomposition"]}], "PropertyDefinitions": []},
                "Objects": {"p": proc("p", "Relève"), "e": proc("e", "Relever", "Lecture\nPhoto\nSignalement")},
                "Relationships": {"r": {"Id": "r", "TypeKey": "composition", "SourceId": "p", "TargetId": "e"}}}

        class Faux:
            def send(self, methode, route, corps, _):
                etat["Objects"][route.rsplit("/", 1)[-1]]["Properties"] = json.loads(corps)["properties"]
        s = run_all.saisies.Saisies(Faux(), etat, Path("."))
        lignes = [{"etape": "relever", "ordre": "2", "nom": "Lecture et photo", "action": "modifier"},
                  {"etape": "Relever", "ordre": "1", "action": "retirer"},
                  {"etape": "e", "nom": "Clôture", "action": "ajouter"},
                  {"etape": "Relever", "ordre": "1", "nom": "Préparer", "action": "ajouter"},
                  {"etape": "Relever", "ordre": "9", "action": "retirer"},
                  {"etape": "Relève", "nom": "X", "action": "ajouter"}]
        for n, v in enumerate(lignes, 2):
            s.etapes_et_taches(n, v, "copie")
            s.recharger(etat)
        self.assertEqual(s.taches_de("e"), ["Préparer", "Lecture et photo", "Signalement", "Clôture"])
        self.assertEqual([e[3] for e in s.ecarts], ["ligne 6 : l'étape a 4 tâches : pas de tâche 9", "ligne 7 : aucune étape « Relève »"])

    def test_designation_ambigue_ou_introuvable_refusee_sans_deviner(self):
        s = run_all.saisies.Saisies(None, self.etat(), Path("."))
        self.assertIsNone(s.designer("objets", 3, {"type": "application", "nom": "Crm"}, "x"))
        self.assertIsNone(s.designer("objets", 4, {"type": "application", "nom": "Absente"}, "y"))
        self.assertEqual(s.designer("objets", 5, {"type": "application", "nom": "FLOTTE"}, "z"), "c")
        self.assertEqual([(e[0], e[3]) for e in s.ecarts], [
            ("saisie-ambigue", "ligne 3 : application « Crm » : 2 objets portent ce nom"),
            ("saisie-introuvable", "ligne 4 : aucun application ne s'appelle « Absente »")])

    def test_colonne_inconnue_refuse_le_fichier_et_la_nomme(self):
        with tempfile.TemporaryDirectory() as d:
            (Path(d) / "saisies").mkdir()
            (Path(d) / "saisies" / "objets.csv").write_text(BOM + "type;nom;couleur;par;le;action\napplication;X;bleu;A;2026-12-01;ajouter\n", encoding="utf-8")
            s = run_all.saisies.Saisies(None, self.etat(), Path(d))
            self.assertEqual(s.lire("objets"), [])
            self.assertIn("« couleur »", s.ecarts[0][3])
            self.assertEqual(s.ecarts[0][0], "saisie-colonne-inconnue")

    def test_ordre_par_date_puis_fichier_et_lignes_contraires(self):
        with tempfile.TemporaryDirectory() as d:
            (Path(d) / "saisies").mkdir()
            (Path(d) / "saisies" / "proprietes-libres.csv").write_text(BOM + "\n".join([
                "id;cle;valeur;par;le;action",
                "a;note;tard;A;2026-12-05;modifier",
                "a;note;tot;A;2026-12-01;ajouter",
                "c;note;un;A;2026-12-03;modifier",
                "c;note;deux;B;2026-12-03;modifier",
                "c;autre;ok;B;2026-12-03;modifier"]) + "\n", encoding="utf-8")
            s = run_all.saisies.Saisies(None, self.etat(), Path(d))
            lignes = s.contraires("proprietes-libres", s.lire("proprietes-libres"))
            self.assertEqual([n for n, _, _ in lignes], [3, 6, 2], "par date, puis ordre du fichier ; les contraires retirées")
            self.assertEqual(sorted(e[3][:7] for e in s.ecarts if e[0] == "saisie-contraire"), ["ligne 4", "ligne 5"])


@unittest.skipUnless(os.environ.get("AETOOL_MOTEUR"), "AETOOL_MOTEUR non défini : tests avec le moteur ignorés")
class SaisiesAvecLeMoteur(unittest.TestCase):
    """027 §8 sur Hydréane : création, masque, refus du moteur, marque visible au métier, autre nom, maître, rien réécrit."""

    @classmethod
    def setUpClass(cls):
        cls.projet = Path(tempfile.mkdtemp(prefix="projet-"))
        (cls.projet / "sources" / "archi").mkdir(parents=True)
        shutil.copy(EXEMPLES / "hydreane-referentiel.xml", cls.projet / "sources" / "archi")
        s = cls.projet / "saisies"
        s.mkdir()
        (s / "objets.csv").write_text(BOM + "\n".join([
            "type;nom;description;cycle_de_vie;statut_info;proprietaire;par;le;action",
            "application;Portail travaux;Suivi des chantiers;en projet;à confirmer;DSI;J. Martin;2026-12-01;ajouter",
            "application;Flotte;;;;;J. Martin;2026-12-03;retirer",
            "application;CRM Usagers;;;constaté;;J. Martin;2026-12-02;modifier",
            "application;ONDINE;Facturation des abonnés (saisie);;;;J. Martin;2026-12-04;modifier"]) + "\n", encoding="utf-8")
        (s / "proprietes-libres.csv").write_text(BOM + "type;nom;cle;valeur;par;le;action\napplication;Portail travaux;note.salle;B204;J. Martin;2026-12-05;ajouter\n", encoding="utf-8")
        (s / "autres-noms.csv").write_text("type,nom,autre_nom,par,le,action\napplication,CRM Usagers,Relation usagers,J. Martin,2026-12-05,ajouter\n", encoding="utf-8")
        (s / "maitres-donnees.csv").write_text(BOM + "type;nom;application;role;par;le;action\ndonnee;Abonné;CRM Usagers;;J. Martin;2026-12-05;ajouter\n", encoding="utf-8")
        (s / "proprietes-metier.csv").write_text(BOM + "cle;visible_au_metier;par;le;action\nnote.salle;oui;J. Martin;2026-12-06;modifier\n", encoding="utf-8")
        (s / "relations.csv").write_text(BOM + "\n".join([
            "id;type;de;vers;statut_info;par;le;action",
            ";range;Services informatiques;Portail travaux;à confirmer;J. Martin;2026-12-05;ajouter",
            ";range;Relève et télérelève;CAPTA;;J. Martin;2026-12-05;retirer",
            ";range;Services informatiques;Inconnue;;J. Martin;2026-12-05;ajouter",
            ";tient;Services informatiques;Portail travaux;;J. Martin;2026-12-05;ajouter"]) + "\n", encoding="utf-8")
        (s / "reclassements.csv").write_text(BOM + "\n".join([
            "type;nom;nouveau_type;par;le;action",
            "acteur;Fournisseur;organisation;J. Martin;2026-12-05;modifier",
            "serveur;Partage Exploitation;partage-fichiers;J. Martin;2026-12-05;modifier",
            "autre;Information des autorités;application;J. Martin;2026-12-05;modifier",
            "acteur;Salarié;flux;J. Martin;2026-12-05;modifier"]) + "\n", encoding="utf-8")
        (cls.projet / "sources" / "catalogue").mkdir()
        shutil.copy(EXEMPLES / "hydreane-catalogue-donnees-flux.xlsx", cls.projet / "sources" / "catalogue")
        (cls.projet / "sources" / "dessins").mkdir()
        for d in ("facturation-cible.drawio", "hydreane-facturation-saas.drawio"):
            shutil.copy(EXEMPLES / d, cls.projet / "sources" / "dessins")
        (s / "correspondances.csv").write_text(BOM + "fichier;page;forme;mot;decision;objet;aussi_autre;par;le;action\n"
                                              "hydreane-catalogue-donnees-flux.xlsx;;DO-003;;créer;;;J. Martin;2026-12-06;ajouter\n"
                                              "facturation-cible.drawio;Facturation cible;kQ7vR2xN9pLm4sT8wYb1-1;;lier;ONDINE;;J. Martin;2026-12-06;ajouter\n",
                                              encoding="utf-8")
        (s / "etapes-et-taches.csv").write_text(BOM + "\n".join([
            "id;etape;ordre;nom;nature;par;le;action",
            ";Relever sur le terrain;2;Lecture et photo du compteur;;J. Martin;2026-12-05;modifier",
            ";Relever sur le terrain;1;;;J. Martin;2026-12-06;retirer",
            ";Relever sur le terrain;;Clôture de la tournée;;J. Martin;2026-12-06;ajouter",
            ";Inexistante;;Rien;;J. Martin;2026-12-06;ajouter"]) + "\n", encoding="utf-8")
        cls.avant = {f.name: f.read_bytes() for f in s.iterdir()}
        run_all.construire(cls.projet, Path(os.environ["AETOOL_MOTEUR"]))
        cls.publie = cls.projet / "publie"
        cls.lignes_ecarts = lire(cls.publie / "tout" / "calcule" / "ecarts.csv")[1]

    @classmethod
    def tearDownClass(cls):
        shutil.rmtree(cls.projet)

    def objets(self, perimetre="tout"):
        e, r = lire(self.publie / perimetre / "tables" / "objets.csv")
        return {x[e.index("nom")]: dict(zip(e, x)) for x in r}

    def test_creation_masque_et_refus_du_moteur(self):
        o = self.objets()
        self.assertEqual((o["Portail travaux"]["source"], o["Portail travaux"]["cycle_de_vie"], o["Portail travaux"]["statut_info"]),
                         ("saisie", "en projet", "à confirmer"))
        self.assertNotIn("Flotte", o, "objet d'Archi retiré par saisie : masqué")
        regles = [(x[0], x[5]) for x in self.lignes_ecarts]
        self.assertIn(("saisie-masque", "saisies/objets.csv"), regles)
        self.assertIn(("saisie-source-fait-foi", "saisies/objets.csv"), regles, "info.status : tenue par le catalogue, qui fait foi (027 §8.4)")
        self.assertEqual(o["ONDINE"]["description"], "Facturation des abonnés (saisie)", "la saisie l'emporte sur Archi")
        self.assertTrue(any("« ONDINE » : remplace ce que dit Archi (documentation) ; à reporter dans la source" in x[3] for x in self.lignes_ecarts))
        self.assertIn(("saisie-virgule", "saisies/autres-noms.csv"), regles)
        self.assertIn(("saisie-sans-bom", "saisies/autres-noms.csv"), regles)

    def test_autre_nom_maitre_et_marque_visible_au_metier(self):
        o = self.objets()
        noms = lire(self.publie / "tout" / "tables" / "autres-noms.csv")[1]
        self.assertIn([o["CRM Usagers"]["id"], "Relation usagers"], noms)
        tient = {x[0]: x[1] for x in lire(self.publie / "tout" / "tables" / "relations-tient.csv")[1]}
        rel = [x for x in lire(self.publie / "tout" / "tables" / "relations.csv")[1]
               if x[1] == "tient" and x[2] == o["CRM Usagers"]["id"] and x[3] == o["Abonné"]["id"]]
        self.assertIn("maître", [tient.get(x[0]) for x in rel])
        metier = lire(self.publie / "metier" / "tables" / "proprietes-libres.csv")[1]
        self.assertIn([o["Portail travaux"]["id"], "note.salle", "B204"], metier)

    def test_relations_saisies(self):
        o = self.objets()
        rel = lire(self.publie / "tout" / "tables" / "relations.csv")
        e = rel[0]
        rangs = {(x[e.index("de")], x[e.index("vers")]): x for x in rel[1] if x[e.index("type")] == "range"}
        cree = rangs.get((o["Services informatiques"]["id"], o["Portail travaux"]["id"]))
        self.assertIsNotNone(cree, "range ajoutée, écrite comme dans le référentiel")
        self.assertEqual((cree[e.index("source")], cree[e.index("statut_info")]), ("saisie", "à confirmer"))
        # Écrite dans le moteur comme Hydréane écrit range : affectation, de l'application vers le bloc.
        interne = {x[0]: x for x in csv.reader(
            (self.projet / "calcule" / "tables" / "relations.csv").read_text(encoding="utf-8-sig").splitlines()[1:], delimiter=";")}
        self.assertEqual(interne[cree[0]][1:4], ["affectation", o["Portail travaux"]["id"], o["Services informatiques"]["id"]])
        self.assertNotIn((o["Relève et télérelève"]["id"], o["CAPTA"]["id"]), rangs, "relation d'Archi retirée : masquée")
        details = [x[3] for x in self.lignes_ecarts if x[5] == "saisies/relations.csv"]
        self.assertTrue(any("relation venue de archi : masquée" in d for d in details), details)
        self.assertTrue(any("aucun objet « Inconnue »" in d for d in details), details)
        self.assertTrue(any("relation « tient » impossible de bloc-fonctionnel vers application" in d for d in details), details)

    def test_reclassements(self):
        o = self.objets()
        e, r = lire(self.publie / "tout" / "tables" / "objets.csv")
        types = {(x[e.index("nom")], x[e.index("type_source")]): x[e.index("type")] for x in r}
        self.assertEqual(types[("Fournisseur", "acteur")], "organisation", "acteur → organisation, à la publication")
        self.assertEqual(o["Partage Exploitation"]["type"], "partage-fichiers", "route du catalogue")
        self.assertEqual(o["Information des autorités"]["type"], "application", "changement de type dans le moteur")
        self.assertNotIn("flux", {t for (n, _), t in types.items() if n == "Salarié"}, "reclassement impossible : rien ne change")
        self.assertTrue(any("type « flux » : pas un reclassement possible" in x[3] for x in self.lignes_ecarts))

    def test_catalogue_certain_applique_incertain_a_decider_sauf_decision_saisie(self):
        a_decider = [x for x in self.lignes_ecarts if x[0] == "a-decider-catalogue"]
        self.assertEqual(len(a_decider), 18, "19 propositions incertaines dans Hydréane, dont une décidée")
        self.assertFalse([x for x in a_decider if "DO-003" in x[3]], "DO-003 décidée par saisie")
        do5 = next(x for x in a_decider if "DO-005" in x[3])
        self.assertTrue(do5[4].startswith("hydreane-catalogue-donnees-flux.xlsx;;DO-005;Référentiel ouvrages réseau;créer;"), do5[4])
        self.assertIn("Factures abonnés", self.objets(), "DO-003 créée")
        self.assertNotIn("Référentiel ouvrages réseau", self.objets(), "DO-005 non importée")
        self.assertEqual(len(lire(self.publie / "tout" / "tables" / "flux-techniques.csv")[1]), 11, "flux techniques certains")
        corr = lire(self.publie / "tout" / "tables" / "correspondances.csv")[1]
        self.assertEqual(sorted(x[3:6] for x in corr), [["DO-003", "Factures abonnés", "créer"],
                                                        ["kQ7vR2xN9pLm4sT8wYb1-1", "Ondine (à décommissionner)", "lier"]])

    def test_attributs_du_catalogue(self):
        e, r = lire(self.publie / "tout" / "tables" / "attributs.csv")
        self.assertEqual(len(r), 63, "87 attributs, dont 24 de données non importées (à décider)")
        ids = {x[0] for x in lire(self.publie / "tout" / "tables" / "objets.csv")[1]}
        self.assertTrue(all(x[e.index("donnee")] in ids for x in r), "chaque attribut désigne une donnée publiée")
        self.assertEqual(sum(1 for x in r if x[e.index("application_source")] in ids), 63, "application source reconnue, par son id")
        self.assertEqual({x[e.index("personnel")] for x in r}, {"oui", "non"})

    def test_taches_et_attributs_sont_des_objets_avec_leur_libelle(self):
        e, r = lire(self.publie / "tout" / "tables" / "objets.csv")
        noms = {x[0]: (x[e.index("type")], x[e.index("nom")]) for x in r}
        for table, genre in (("taches", "tache"), ("attributs", "attribut")):
            lignes = lire(self.publie / "tout" / "tables" / f"{table}.csv")[1]
            self.assertTrue(lignes, table)
            sans = [x[0] for x in lignes if noms.get(x[0], ("", ""))[0] != genre or not noms[x[0]][1]]
            self.assertEqual(sans, [], f"{table} : chaque ligne a son objet, libellé dans nom (027 §5)")

    def test_etapes_et_taches_d_une_etape_d_archi_l_emportent_avec_avertissement(self):
        e, r = lire(self.publie / "tout" / "tables" / "objets.csv")
        noms = {x[0]: x[e.index("nom")] for x in r}
        etape = next(x[0] for x in r if x[e.index("type")] == "etape" and x[e.index("nom")] == "Relever sur le terrain")
        et, t = lire(self.publie / "tout" / "tables" / "taches.csv")
        taches = [noms[x[0]] for x in sorted((x for x in t if x[et.index("etape")] == etape), key=lambda x: int(x[et.index("ordre")]))]
        self.assertEqual(taches, ["Lecture et photo du compteur", "Photo en cas de doute", "Signalement d'anomalie", "Clôture de la tournée"])
        details = [x[3] for x in self.lignes_ecarts if x[5] == "saisies/etapes-et-taches.csv"]
        self.assertEqual(sum("remplace ce que dit Archi" in d for d in details), 3, details)
        self.assertTrue(any("aucune étape « Inexistante »" in d for d in details), details)
        q = (self.publie / "tout" / "calcule" / "qualite.csv").read_text(encoding="utf-8-sig")
        self.assertIn("saisie-remplace-la-source;avertissement;4", q, "compté dans qualite.csv, détail dans les écarts")

    def test_la_saisie_est_dans_les_reponses_du_moteur(self):
        """Les pages lisent les réponses du moteur : la saisie doit y être, pas seulement dans publie/."""
        with tempfile.TemporaryDirectory() as d:
            d = Path(d)
            (d / "saisies").mkdir()
            (d / "saisies" / "objets.csv").write_text(BOM + "type;nom;description;cycle_de_vie;statut_info;proprietaire;par;le;action\n"
                                                     "application;ONDINE;Décrite par saisie;;;;J. Martin;2026-12-04;modifier\n", encoding="utf-8")
            with run_all.Moteur(Path(os.environ["AETOOL_MOTEUR"]), d) as m:
                m.send("POST", "/import/archimate", (EXEMPLES / "hydreane-referentiel.xml").read_bytes(), "application/xml")
                s = run_all.saisies.Saisies(m, m.get("/export/json"), d)
                s.appliquer()
                i = next(k for k, o in s.mo.objets.items() if o["Name"] == "ONDINE")
                fiche = m.get(f"/objects/{i}")
                self.assertIn("Décrite par saisie", json.dumps(fiche, ensure_ascii=False), sorted(fiche))
                self.assertEqual(m.get("/export/json")["Objects"][i]["Source"], "archi", "l'objet reste d'Archi")

    def test_dessins_certain_applique_nom_proche_a_decider_sauf_decision_saisie(self):
        a_decider = [x for x in self.lignes_ecarts if x[0] == "a-decider-dessin"]
        self.assertEqual(len(a_decider), 6, "7 formes ou flèches incertaines dans ces deux dessins, dont une décidée")
        self.assertFalse([x for x in a_decider if "kQ7vR2xN9pLm4sT8wYb1-1" in x[3]], "forme décidée par saisie")
        crm = next(x for x in a_decider if "« CRM »" in x[3])
        self.assertTrue(crm[4].startswith("facturation-cible.drawio;Facturation cible;kQ7vR2xN9pLm4sT8wYb1-3;CRM;lier;id-"), crm[4])
        e, r = lire(self.publie / "tout" / "tables" / "autres-noms.csv")
        self.assertIn("Ondine (à décommissionner)", [x[e.index("autre_nom")] for x in r], "le libellé lié devient un autre nom (EV-05 R4)")
        interne = (self.projet / "calcule" / "tables" / "relations.csv").read_text(encoding="utf-8-sig")
        self.assertEqual(interne.count(";drawio;"), 4, "relations absentes du référentiel : créées")

    def test_z_deux_passages_avec_saisies_et_catalogue_identiques(self):
        avant = {p.relative_to(self.publie): p.read_bytes() for p in self.publie.rglob("*") if p.is_file()}
        run_all.construire(self.projet, Path(os.environ["AETOOL_MOTEUR"]))
        apres = {p.relative_to(self.publie): p.read_bytes() for p in self.publie.rglob("*") if p.is_file()}
        self.assertEqual(sorted(avant), sorted(apres))
        self.assertEqual([k for k in avant if avant[k] != apres[k]], [])

    def test_saisies_jamais_reecrites_ni_publiees(self):
        apres = {f.name: f.read_bytes() for f in (self.projet / "saisies").iterdir()}
        self.assertEqual(self.avant, apres)
        for p in self.publie.rglob("*.csv"):
            if p.parent.name == "tables":
                entete = lire(p)[0]
                self.assertFalse({"par", "le", "action"} <= set(entete), f"{p} : une saisie publiée telle quelle")
                if "par" not in entete:  # seule une table dont le contrat porte « par » dit qui a décidé (correspondances)
                    self.assertNotIn("J. Martin", p.read_text(encoding="utf-8"), f"{p} : une saisie publiée telle quelle")
        self.assertTrue((self.publie / "tout" / "contrats" / "saisies" / "objets.json").exists())


if __name__ == "__main__":
    unittest.main()
