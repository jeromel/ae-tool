"""Contrôle local des échanges SOFIA. Aucune copie des messages dans les logs."""
from datetime import date
from pathlib import Path
import re


def piece(shared, folder, name):
    choices = [shared / folder / prefix / name for prefix in ("", "archives")]
    paths = [p for p in choices if p.is_file()]
    if len(paths) != 1 or not paths[0].resolve().is_relative_to(shared.resolve()):
        raise ValueError(f"{name} absent, en double ou hors périmètre")
    content = paths[0].read_text(encoding="utf-8")
    if not content.startswith("---\n") or "\n---\n" not in content[4:]:
        raise ValueError(f"En-tête absent dans {name}")
    header, body = content[4:].split("\n---\n", 1)
    meta = {}
    for line in header.splitlines():
        key, sep, value = line.partition(":")
        if not sep or key in meta or not value.strip():
            raise ValueError(f"En-tête incorrect dans {name}")
        meta[key] = value.strip()
    date.fromisoformat(meta.get("date", ""))
    if not body.strip() or meta.get("status") != "done":
        raise ValueError(f"{name} vide ou non traité")
    return meta, body


def verify(shared: Path, subject: str, roles):
    if not re.fullmatch(r"[a-z0-9]+(?:-[a-z0-9]+)*", subject):
        raise ValueError("Identifiant de mission invalide")
    feature = f"feature-{subject}.md"
    request, body = piece(shared, "features", feature)
    agents = [a.strip() for a in request.get("agents", "").split(",")]
    if len(set(agents)) != len(agents) or not set(agents) <= set(roles):
        raise ValueError("Liste de rôles absente, invalide ou dupliquée")
    if request.get("nature") != "request" or not request.get("from") or request.get("to") != agents[0] or "Recette" not in body:
        raise ValueError("Mission, premier destinataire ou recette à préciser")
    if "urbaniste" in agents and agents[0] != "urbaniste":
        raise ValueError("Solliciter l’urbaniste en premier")
    if "adr" in request:
        if not {"urbaniste", "securite"} <= set(agents):
            raise ValueError("Cadrage et revue sécurité requis pour une ADR")
        directory = shared.parents[1] / "docs/decisions"
        index = (directory / "README.md").read_text(encoding="utf-8")
        for entry in request["adr"].split(","):
            filename = entry.strip()
            if (not re.fullmatch(r"[0-9]+-[a-z0-9-]+[.]md", filename)
                    or not (directory / filename).is_file() or f"({filename})" not in index):
                raise ValueError("ADR absente ou non indexée")
    for role in agents:
        if "urbaniste" in agents and role != "urbaniste":
            note, _ = piece(shared, "notes", f"note-{role}-{subject}-coordination.md")
            if (note.get("to") != role or note.get("from") != "coordination" or note.get("nature") != "request"
                    or note.get("ref") != f"review-{subject}-urbaniste.md"):
                raise ValueError(f"Orientations non relayées à {role}")
        name = f"review-{subject}-{role}.md"
        reply, text = piece(shared, "review", name)
        if (reply.get("from") != role or reply.get("to") != "PO" or reply.get("nature") != "response"
                or reply.get("ref") != feature or reply["date"] < request["date"]):
            raise ValueError(f"Réponse mal rattachée pour {role}")
        if len(text.splitlines()) > 30:
            raise ValueError(f"Bilan trop long pour {role}")
        sections = re.split(r"^## (.+)$", text, flags=re.MULTILINE)
        values = dict(zip(sections[1::2], sections[2::2]))
        for key in ("Produced", "Decisions", "Shared notes", "Open"):
            if not values.get(key, "").strip(" \n\t-"):
                raise ValueError(f"Section {key} absente ou vide pour {role}")
    return len(agents)
