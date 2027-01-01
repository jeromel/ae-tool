"""Contrôle de la référence R2 active et de la référence R1 archivée."""
from hashlib import sha256
from pathlib import Path
import json

EMPREINTE_R1 = "84861825e82f8f3eed77ce6176a2507f97b52cc6de7ea77b75e20418872b76c7"
EMPREINTE_R2 = "2d792823a0bcb00143cf1740dce32e6ddec06b2641ebfa3fe771837f6be84ff3"


def tableau(section):
    return [[c.strip() for c in ligne.strip("|").split("|")]
            for ligne in section.splitlines() if ligne.startswith("|")][2:]


def verifier_r1(texte):
    resume = tableau(texte.split("## Critères de fin R1")[0])
    jalons = tableau(texte.split("## Critères de fin R1")[1].split("## Gestion")[0])
    historique = tableau(texte.split("## Historique des points de contrôle")[1])
    perimetre = [[r[0] for r in resume], [r[:2] for r in jalons]]
    empreinte = sha256(json.dumps(perimetre, ensure_ascii=False).encode()).hexdigest()
    if empreinte != EMPREINTE_R1:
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
        raise ValueError("Actualiser le bilan R1 et le dernier point de contrôle.")
    return f"{bilan} · Architecture {resume[4][1]} · Sécurité {resume[5][1]}"


def verifier(texte):
    resume = tableau(texte.split("## Critères de fin R2")[0])
    jalons = tableau(texte.split("## Critères de fin R2")[1].split("## Correspondance R1 → R2")[0])
    historique = tableau(texte.split("## Historique des points de contrôle")[1])
    perimetre = [[r[0] for r in resume], [r[:2] for r in jalons]]
    empreinte = sha256(json.dumps(perimetre, ensure_ascii=False).encode()).hexdigest()
    if empreinte != EMPREINTE_R2:
        raise ValueError("Périmètre R2 modifié. Obtenir un arbitrage explicite du PO et actualiser son empreinte.")
    for identifiant, _, etat, preuve in jalons:
        if etat not in ("Vérifié", "Partiel", "À vérifier") or not preuve:
            raise ValueError(f"{identifiant} exige un état valide et une preuve ou un écart.")
    scores = []
    for nom, compteur, _ in resume:
        prefixe = nom.split(" · ")[0]
        etats = [r[2] for r in jalons if r[0].startswith(prefixe)]
        if not etats:
            raise ValueError(f"Aucun jalon rattaché à {nom}")
        score = etats.count("Vérifié")
        if compteur != f"{score}/{len(etats)}":
            raise ValueError(f"Compteur incohérent pour {nom}")
        scores.append((score, len(etats)))
    produit = f"{sum(score for score, _ in scores[:4])}/{sum(total for _, total in scores[:4])}"
    clos = sum(score == total for score, total in scores[:4])
    bilan = f"Produit · {produit} jalons vérifiés, {clos}/4 lots entièrement clos"
    if bilan not in texte or historique[-1][2:] != [produit, resume[4][1], resume[5][1]]:
        raise ValueError("Actualiser le bilan R2 et le dernier point de contrôle.")
    return f"{bilan} · Architecture {resume[4][1]} · Sécurité {resume[5][1]}"


if __name__ == "__main__":
    racine = Path(__file__).resolve().parents[1]
    verifier_r1((racine / "docs/archives/avancement-r1.md").read_text(encoding="utf-8"))
    print(verifier((racine / "docs/avancement.md").read_text(encoding="utf-8")))
