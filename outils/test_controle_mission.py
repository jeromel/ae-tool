"""Recette synthétique, sans accès aux échanges du projet."""
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from controle_mission import verify


class MissionTests(unittest.TestCase):
    def setUp(self):
        temp = TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.shared = Path(temp.name) / "sofia/shared"
        self.roles = ("urbaniste", "securite")
        self.request = self.write("features/feature-test.md", "PO", "urbaniste",
                                  "agents: urbaniste, securite", "Recette de test")
        self.note = self.write("notes/note-securite-test-coordination.md", "coordination", "securite",
                               "ref: review-test-urbaniste.md", "Orientations")
        for role in self.roles:
            self.reply = self.write(f"review/archives/review-test-{role}.md", role, "PO",
                                    "ref: feature-test.md", "## Produced\nTest\n## Decisions\nAucun\n"
                                    "## Shared notes\nMission\n## Open\nAucun")

    def write(self, name, sender, to, meta, body):
        path = self.shared / name
        path.parent.mkdir(parents=True, exist_ok=True)
        nature = "response" if to == "PO" else "request"
        path.write_text(f"---\nfrom: {sender}\nto: {to}\nnature: {nature}\nstatus: done\n"
                        f"date: 2026-01-01\n{meta}\n---\n{body}\n", encoding="utf-8")
        return path

    def test_complete(self):
        self.assertEqual(verify(self.shared, "test", self.roles), 2)

    def test_missing_relay(self):
        self.note.unlink()
        with self.assertRaises(ValueError):
            verify(self.shared, "test", self.roles)

    def test_incomplete(self):
        original = self.reply.read_text(encoding="utf-8")
        for key in ("## Decisions", "## Produced", "## Shared notes", "## Open", "done", "feature-test.md"):
            with self.subTest(key=key), self.assertRaises(ValueError):
                self.reply.write_text(original.replace(key, "absent"), encoding="utf-8")
                verify(self.shared, "test", self.roles)

    def test_missing_reply(self):
        self.reply.unlink()
        with self.assertRaises(ValueError):
            verify(self.shared, "test", self.roles)


if __name__ == "__main__":
    unittest.main()
