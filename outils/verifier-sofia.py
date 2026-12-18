"""Contrôle structurel des contrats Codex du projet (Python 3.11+)."""
from pathlib import Path
import subprocess
import tomllib

root = Path(__file__).resolve().parents[1]
registry = (root / "sofia/sofia.md").read_text(encoding="utf-8")
errors = []
roles = ("urbaniste", "architecte", "ux", "dev", "qualite", "securite")
for name in roles:
    agent = tomllib.loads((root / f".codex/agents/{name}.toml").read_text(encoding="utf-8"))
    route = (root / f"sofia/{name}/AGENTS.md").read_text(encoding="utf-8")
    if agent["name"] != name or not agent["description"].strip():
        errors.append(f"Identité incohérente pour {name}")
    for path in (f"shared/orga/personas/persona-{name}.md",
                 f"shared/orga/contextes/contexte-{name}-ae-tool.md"):
        if (not (root / "sofia" / path).is_file() or path not in registry
                or any("sofia/" + path not in s for s in (route, agent["developer_instructions"]))):
            errors.append(f"Routage incomplet pour {path}")
private = [f"sofia/{name}/sessions" for name in roles]
private += [f"sofia/shared/{kind}" for kind in ("notes", "review", "features")]
for path in private:
    if subprocess.run(["git", "check-ignore", "-q", path + "/trace.md"], cwd=root).returncode:
        errors.append(f"Exclusion Git manquante pour {path}")
    if subprocess.check_output(["git", "ls-files", "--", path], cwd=root):
        errors.append(f"Trace déjà indexée dans {path}")
if errors:
    raise SystemExit("\n".join(errors))
print(f"{len(roles)} profils vérifiés, échanges et sessions exclus de Git.")
