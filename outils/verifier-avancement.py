"""Contrôle du périmètre et des compteurs de la référence R1."""
from hashlib import sha256
from pathlib import Path
import json

EMPREINTE = "84861825e82f8f3eed77ce6176a2507f97b52cc6de7ea77b75e20418872b76c7"


def tableau(section):
    return [[c.strip() for c in ligne.strip("|").split("|")]
            for ligne in section.splitlines() if ligne.startswith("|")][2:]


def verifier(texte):
    resume = tableau(texte.split("## Critères de fin R1")[0])
    jalons = tableau(texte.split("## Critères de fin R1")[1].split("## Gestion")[0])
    historique = tableau(texte.split("## Historique des points de contrôle")[1])
    perimetre = [[r[0] for r in resume], [r[:2] for r in jalons]]
    empreinte = sha256(json.dumps(perimetre, ensure_ascii=False).encode()).hexdigest()
    if empreinte != EMPREINTE:
        raise ValueError("Périmètre R1 modifié. Conserver les lots et critères d’origine.")
    for identifiant, _, etat, preuve in jalons:
        if etat not in ("Vérifié", "Partiel", "À vérifier") or not preuve:
            raise ValueError(f"{identifiant} exige un état valide et une preuve ou un écart.")
    scores = []
    for nom, compteur, _ in resume:
        etats = [r[2] for r in jalons if r[0].startswith(nom[0])]
        score = etats.count("Vérifié")
        if compteur != f"{score}/{len(etats)}":
            raise ValueError(f"Compteur incohérent pour {nom}")
        scores.append(score)
    produit = f"{sum(scores[:4])}/16"
    bilan = f"Produit · {produit} jalons vérifiés, {scores[:4].count(4)}/4 lots entièrement clos"
    if bilan not in texte or historique[-1][2:] != [produit, resume[4][1], resume[5][1]]:
        raise ValueError("Actualiser le bilan et le dernier point de contrôle.")
    return f"R1 · {bilan} · Architecture {resume[4][1]} · Sécurité {resume[5][1]}"


if __name__ == "__main__":
    chemin = Path(__file__).resolve().parents[1] / "docs/avancement.md"
    print(verifier(chemin.read_text(encoding="utf-8")))
