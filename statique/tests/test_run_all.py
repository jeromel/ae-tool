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
        self.assertEqual(sorted(p.name for p in self.projet.iterdir()), ["calcule", "sources"], "aucun reste de construction")


if __name__ == "__main__":
    unittest.main()
