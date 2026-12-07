"""Test de fouille G3 (026 point 4, 027 §6) : rien d'infrastructure dans le jeu « métier ».

Depuis publie/tout, il établit les chaînes retirées au « métier » :
- identifiants, noms et autres noms des objets d'infrastructure, identifiants des relations qui y aboutissent ;
- valeurs des propriétés marquées (024) et des colonnes retirées au « métier ».
Il cherche chacune dans chaque octet du dossier « métier » (tables, contrats, et plus tard les pages), en clair, échappée en
HTML, encodée en URL et échappée en JSON. Il ignore les chaînes de moins de 4 caractères, les noms d'objets gardés
(homonymes) et les valeurs écrites aussi dans un texte gardé, hors de l'infrastructure.
"""

import csv
import html
import json
import urllib.parse
from pathlib import Path

import publier


def _lire(p: Path):
    if not p.is_file():
        return [], []
    r = list(csv.reader(p.read_text(encoding="utf-8-sig").splitlines(), delimiter=";"))
    return (r[0], r[1:]) if r else ([], [])


def secrets(tout: Path) -> dict:
    """{chaîne : ce qu'elle est}, depuis les tables « tout »."""
    t = tout / "tables"
    entete, objets = _lire(t / "objets.csv")
    c = {k: entete.index(k) for k in ("id", "type", "nom")}
    retires = {r[c["id"]] for r in objets if r[c["type"]] in publier.MARQUES}
    e, autres = _lire(t / "autres.csv")
    if e:
        retires |= {r[0] for r in autres if r[e.index("infrastructure")] == "oui"}
    for nom in publier.TABLES_MARQUEES:
        retires |= {r[0] for r in _lire(t / f"{nom}.csv")[1]}
    noms = {r[c["id"]]: r[c["nom"]] for r in objets}
    gardes = {r[c["nom"]] for r in objets if r[c["id"]] not in retires}
    out = {i: f"identifiant de « {noms.get(i, i)} »" for i in retires}
    out.update({noms[i]: "nom d'un objet d'infrastructure" for i in retires if i in noms and noms[i] not in gardes})
    for i, a in _lire(t / "autres-noms.csv")[1]:
        if i in retires and a not in gardes:
            out[a] = f"autre nom de « {noms.get(i, i)} »"
    e, rels = _lire(t / "relations.csv")
    if e:
        de, vers = e.index("de"), e.index("vers")
        out.update({r[0]: "identifiant d'une relation d'infrastructure" for r in rels if r[de] in retires or r[vers] in retires})
    # Valeurs marquées : celles des tables retirées (serveurs, équipements…), des colonnes retirées et des propriétés
    # libres marquées. Une valeur qui existe aussi en clair hors de l'infrastructure (cellule d'un objet gardé, hors colonne
    # retirée et hors propriété marquée) n'est pas un secret.
    claires, valeurs = set(), {}
    for f in sorted(t.glob("*.csv")):
        e, rangees = _lire(f)
        if not e:
            continue
        retirees = publier.COLONNES_MARQUEES.get(f.stem, set())
        for r in rangees:
            for k, v in zip(e[1:], r[1:]):
                if f.stem in publier.TABLES_MARQUEES or k in retirees:
                    valeurs[v] = f"valeur retirée {f.stem}.{k}"
                elif f.stem == "proprietes-libres" and k == "valeur" and r[3] == "oui":
                    valeurs[v] = f"valeur marquée « {r[1]} »"
                elif r[0] not in retires:
                    claires.add(v)
    # Une valeur (pas un nom) écrite aussi dans un texte gardé n'est pas un secret : « Oracle », éditeur d'un socle, est
    # aussi dans le protocole « Oracle Net » d'un flux applicatif et dans une description. Les noms restent stricts : le nom
    # d'un serveur cité dans une description gardée est une fuite.
    texte_clair = "\n".join(claires)
    out.update({v: q for v, q in valeurs.items() if v not in gardes and v not in texte_clair})
    return {k: v for k, v in out.items() if len(k) >= 4}


def formes(s: str) -> set:
    return {s, html.escape(s, quote=True), urllib.parse.quote(s), urllib.parse.quote_plus(s), json.dumps(s)[1:-1]}


def fouiller(tout: Path, metier: Path) -> list:
    """Les fuites trouvées : [(fichier, chaîne, ce qu'elle est)], vide si le jeu « métier » est propre."""
    cherches = secrets(tout)
    fuites = []
    for f in sorted(p for p in metier.rglob("*") if p.is_file()):
        texte = f.read_bytes().decode("utf-8", errors="replace")
        for s, quoi in sorted(cherches.items()):
            if any(x in texte for x in formes(s)):
                fuites.append((str(f.relative_to(metier)), s, quoi))
    return fuites
