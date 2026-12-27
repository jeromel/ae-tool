"""Contrôles locaux de la mission portable, sans dépôt distant."""
from pathlib import Path
import tempfile
import unittest

from mission import ROOT, git, overlaps, snapshot


class MissionTests(unittest.TestCase):
    def test_suivi(self):
        _, rows = snapshot(ROOT)
        self.assertEqual(len(rows), 23)
        self.assertIn('2d', rows)

    def test_branches(self):
        with tempfile.TemporaryDirectory() as folder:
            root = Path(folder)
            git(root, 'init', '-q', '-b', 'base')
            git(root, 'config', 'user.name', 'Test')
            git(root, 'config', 'user.email', 'test@example.invalid')
            git(root, 'config', 'commit.gpgsign', 'false')

            def save(path, text):
                (root / path).write_text(text, encoding='utf-8')
                git(root, 'add', '-A')
                git(root, 'commit', '-qm', text)

            save('fichier commun', 'base')
            git(root, 'switch', '-qc', 'realisation')
            save('fichier commun', 'modifié')
            git(root, 'switch', '-qc', 'recette', 'base')
            save('test', 'ajout')
            self.assertEqual(overlaps(root, 'realisation', 'recette'), [])
            (root / 'fichier commun').rename(root / 'renommé')
            save('test', 'suite')
            self.assertEqual(overlaps(root, 'realisation', 'recette'), [b'fichier commun'])


if __name__ == '__main__':
    unittest.main()
