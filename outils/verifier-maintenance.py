"""Contrôle du lot de maintenance A2, distinct du suivi produit."""
from pathlib import Path
import re

docs = Path(__file__).resolve().parents[1] / "docs"
plan = (docs / "maintenance.md").read_text(encoding="utf-8")
rows = re.findall(r"^\| (\d+) · [^|]+\| ([^|]+?) \|", plan, re.MULTILINE)
if [number for number, _ in rows] != list("12345678"):
    raise SystemExit("Huit actions numérotées de 1 à 8 sont attendues dans maintenance.md.")
for number, state in rows:
    if state not in {"À faire", "En cours", "Vérifiée", "Bloquée", "Abandonnée"}:
        raise SystemExit(f"État inconnu pour l’action {number} ({state}).")

card = (docs / "carte-du-code.md").read_text(encoding="utf-8")
for link in re.findall(r"\]\(([^)#]+)(?:#[^)]*)?\)", plan + "\n" + card):
    if "://" not in link and not (docs / link).exists():
        raise SystemExit(f"Lien local manquant depuis docs/ ({link})")

runner = (docs.parent / "backend/tests/AeTool.Tests/Program.cs").read_text(encoding="utf-8")
domains = set(re.findall(r'Domain\("([^"]+)"', runner))
routes = re.findall(r"^\| (\d|Transversal) · .*?\| ([^|]+?) · (\d{3}) \|$", card, re.MULTILINE)
if not set("1234").issubset({lot for lot, _, _ in routes}):
    raise SystemExit("La carte doit couvrir les quatre lots produit.")
for _, tests, adr in routes:
    if missing := set(tests.split(", ")) - domains:
        raise SystemExit(f"Domaines de test inconnus {sorted(missing)}")
    if not any((docs / "decisions").glob(f"{adr}-*.md")):
        raise SystemExit(f"ADR {adr} introuvable")

done = sum(state == "Vérifiée" for _, state in rows)
print(f"Maintenance A2 · {done}/8 actions déclarées vérifiées · {len(routes)} parcours référencés")
