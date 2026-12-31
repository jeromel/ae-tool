"""Contrôle structurel des contrats Codex du projet (Python 3.11+)."""
from pathlib import Path
import argparse
import subprocess
from controle_mission import verify
import tomllib

root = Path(__file__).resolve().parents[1]
registry = (root / "sofia/sofia.md").read_text(encoding="utf-8")
errors = []
roles = ("urbaniste", "architecte", "ux", "dev", "qualite", "securite")
def check_model(role, config):
    model = config.get("model")
    effort = config.get("model_reasoning_effort")
    if model not in ("gpt-6.2-sol", "gpt-6.3-astra") or effort not in ("low", "medium", "high"):
        errors.append(f"Réglage de modèle invalide pour {role}")
    if f"| {role} | {model} | {effort} |" not in registry.splitlines():
        errors.append(f"Modèle ou niveau différent du routage SOFIA pour {role}")


check_model("Coordination technique", tomllib.loads((root / ".codex/config.toml").read_text(encoding="utf-8")))
for name in roles:
    agent = tomllib.loads((root / f".codex/agents/{name}.toml").read_text(encoding="utf-8"))
    check_model(name, agent)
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
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--mission", help="Sujet de la mission déléguée à clôturer")
args = parser.parse_args()
if args.mission is not None:
    try:
        count = verify(root / "sofia/shared", args.mission, roles)
        print(f"Clôture vérifiée pour {count} rôle(s) déclaré(s).")
    except (ValueError, OSError) as exc:
        errors.append(str(exc))
if errors:
    raise SystemExit("\n".join(errors))
print(f"{len(roles)} profils et coordination vérifiés, échanges et sessions exclus de Git.")
