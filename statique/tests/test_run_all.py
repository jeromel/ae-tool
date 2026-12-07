"""Tests de run_all.py (bibliothèque standard seule) : python3 -m unittest discover -s statique/tests

Les tests avec le moteur ne tournent que si AETOOL_MOTEUR désigne AeTool.Api.dll (sinon ils sont ignorés, et le disent).
"""
import json
import os
import shutil
import sys
import tempfile
import unittest
from pathlib import Path

ICI = Path(__file__).resolve().parent
sys.path.insert(0, str(ICI.parent))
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
        tout = self.tables("tout")
        marques = {r[0]: r[2] for r in tout["objets"][1] if r[1] in run_all.publier.MARQUES}
        autres = dict(zip(*[[r[0] for r in tout["autres"][1]], [r[-1] for r in tout["autres"][1]]]))
        noms_obj = {r[0]: r[2] for r in tout["objets"][1]}
        marques.update({i: noms_obj[i] for i, infra in autres.items() if infra == "oui"})
        self.assertGreater(len(marques), 50, "le jeu Hydréane doit avoir de l'infrastructure")
        gardes = {r[2] for r in tout["objets"][1] if r[0] not in marques}
        metier = self.publie / "metier"
        self.assertEqual(sorted(run_all.publier.TABLES_MARQUEES & {p.stem for p in (metier / "tables").glob("*.csv")}), [])
        texte = "\n".join(p.read_text(encoding="utf-8") for p in sorted((metier / "tables").glob("*.csv")))
        for i, nom in marques.items():
            self.assertNotIn(i, texte, f"identifiant d'infrastructure au métier : {nom}")
            if len(nom) >= 4 and nom not in gardes:
                self.assertNotIn(nom, texte, f"nom d'infrastructure au métier : {nom}")
        entete_pa = lire(metier / "tables" / "points-acces.csv")[0]
        for c in ("acces_prive", "acces_prive_solution", "verifie_le"):
            self.assertNotIn(c, entete_pa)
        self.assertIn("acces_distance", entete_pa)
        self.assertEqual(lire(metier / "tables" / "proprietes-libres.csv")[1], [], "aucune propriété classée : aucune ne passe")

    def test_proprietes_libres_au_metier_seulement_classees_visibles(self):
        etat = {"Metamodel": {"ObjectTypes": [{"Key": "application", "LayerKey": "applicative", "Roles": ["application"]}],
                              "RelationshipTypes": [], "PropertyDefinitions": [
                                  {"Key": "visible", "Infrastructure": False}, {"Key": "marquee", "Infrastructure": True},
                                  {"Key": "jamais", "Infrastructure": None}]},
                "Objects": {"a": {"Id": "a", "TypeKey": "application", "Name": "CRM", "Properties": [
                    {"Key": k, "Value": "V-" + k} for k in ("visible", "marquee", "jamais", "vlan.id")]}},
                "Relationships": {}}
        with tempfile.TemporaryDirectory() as d:
            run_all.publier.publier(etat, {}, Path(d))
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


if __name__ == "__main__":
    unittest.main()
