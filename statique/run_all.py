#!/usr/bin/env python3
"""Refonte statique (décision 026, option A), lot 0 : construire un référentiel sans serveur.

Ordre fixe : le moteur démarre sur la boucle locale (jamais ailleurs, G7), sur un dossier vide ; chaque source déposée
est importée ; les tables calculées sont écrites dans calcule/ avec leur contrat ; le moteur s'arrête. La moindre
erreur arrête tout, avec l'étape, le fichier et la raison, et un code de sortie non nul : rien n'est publié à moitié.

Usage : python3 run_all.py --projet <dossier> --moteur <AeTool.Api.dll>

Dossier du projet :
  sources/archi/*.xml              modèles Archi (format d'échange Open Exchange)
  sources/urbanisation/*.xlsx      classeurs d'urbanisation
  sources/catalogue/*.xlsx         catalogues des données et des flux
  sources/dessins/*.drawio         dessins draw.io
  saisies/*.csv                    saisies tenues à la main (027 §8), jamais réécrites
  calcule/                         produit ici : tables internes (pas le produit publié), contrats, fraîcheur
  publie/tout/, publie/metier/      produit ici : tables du métamodèle fixe et leurs contrats (décision 027)
Sans dépendance : la bibliothèque standard de Python seule.
"""
import argparse
import csv
import datetime
import hashlib
import http.cookiejar
import io
import json
import os
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import fouille  # noqa: E402
import publier  # noqa: E402
import saisies  # noqa: E402

# Étapes d'import, dans l'ordre : (étape, dossier sous sources/, motif, route, type de contenu).
STEPS = [
    ("archi", "archi", "*.xml", "/import/archimate", "application/xml"),
    ("urbanisation", "urbanisation", "*.xlsx", "/import/urba", "application/octet-stream"),
]


class Arret(Exception):
    """Arrêt clair : l'étape et la raison, dites à l'utilisateur sans pile d'appels."""


# ------------------------------------------------------------------ moteur

class Moteur:
    """Le moteur existant (AeTool.Api), lancé pour la seule construction : boucle locale, mode ouvert, dossier jetable."""

    def __init__(self, dll: Path, travail: Path):
        self.dll, self.travail = dll, travail
        with socket.socket() as s:
            s.bind(("127.0.0.1", 0))
            self.port = s.getsockname()[1]
        self.base = f"http://127.0.0.1:{self.port}/api"
        self.journal = travail / "moteur.log"
        self.opener = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))
        self.proc = None

    def __enter__(self):
        env = dict(os.environ, ASPNETCORE_ENVIRONMENT="Development", ASPNETCORE_URLS=f"http://127.0.0.1:{self.port}")
        args = ["dotnet", str(self.dll), "--Auth:Mode=ouvert", "--Http:Autoriser=true",
                f"--DataPath={self.travail / 'referentiel.json'}"]
        try:
            self.proc = subprocess.Popen(args, cwd=self.dll.parent, env=env, stdout=open(self.journal, "wb"), stderr=subprocess.STDOUT)
        except FileNotFoundError:
            raise Arret("moteur : la commande « dotnet » est introuvable (runtime .NET 10 requis).")
        limite = time.time() + 60
        while time.time() < limite:
            if self.proc.poll() is not None:
                raise Arret("moteur : il s'est arrêté au démarrage.\n" + self.fin_du_journal())
            try:
                self.get("/auth/session")
                return self
            except (urllib.error.URLError, ConnectionError):
                time.sleep(0.5)
        raise Arret("moteur : pas de réponse après 60 s.\n" + self.fin_du_journal())

    def __exit__(self, *exc):
        if self.proc and self.proc.poll() is None:
            self.proc.terminate()
            try:
                self.proc.wait(10)
            except subprocess.TimeoutExpired:
                self.proc.kill()

    def fin_du_journal(self) -> str:
        try:
            return "\n".join(self.journal.read_text(encoding="utf-8", errors="replace").splitlines()[-15:])
        except OSError:
            return ""

    def send(self, method: str, path: str, body: bytes | None = None, content_type: str | None = None, perimetre: str | None = None):
        req = urllib.request.Request(self.base + path, data=body, method=method)
        if content_type:
            req.add_header("Content-Type", content_type)
        if perimetre:
            req.add_header("X-Perimetre", perimetre)  # mode ouvert seulement : lecture au périmètre « métier » (G3)
        try:
            with self.opener.open(req, timeout=600) as r:
                raw = r.read()
        except urllib.error.HTTPError as e:
            detail = e.read().decode("utf-8", errors="replace")
            try:
                detail = json.loads(detail).get("error", detail)
            except (ValueError, AttributeError):
                pass
            raise Arret(f"{method} {path} : erreur {e.code} : {detail[:500]}")
        return json.loads(raw) if raw else None

    def get(self, path: str):
        return self.send("GET", path)


# ------------------------------------------------------------------ tables

def iso(d: str | None) -> str:
    """Date ISO à la seconde, ou vide (inconnu)."""
    return (d or "")[:19]


def ecrire_table(dossier: Path, nom: str, colonnes: list, lignes: list, cle: list, sens: str):
    """CSV pour Excel en français : « ; », UTF-8 avec BOM, lignes triées par la clé, vide = inconnu. Et son contrat."""
    noms = [c[0] for c in colonnes]
    lignes = sorted(lignes, key=lambda l: [str(l[noms.index(k)] or "") for k in cle])
    tampon = io.StringIO()
    w = csv.writer(tampon, delimiter=";", lineterminator="\r\n")
    w.writerow([c[0] for c in colonnes])
    w.writerows([["" if v is None else v for v in l] for l in lignes])
    (dossier / "tables" / f"{nom}.csv").write_text("﻿" + tampon.getvalue(), encoding="utf-8")
    contrat = {
        "table": nom, "sens": sens, "statut": "interne (calcule/), pas le produit publié",
        "format": {"separateur": ";", "encodage": "UTF-8 avec BOM", "dates": "ISO 8601", "vide": "inconnu", "tri": cle},
        "cle": cle, "colonnes": [{"nom": c[0], "sens": c[1]} for c in colonnes], "lignes": len(lignes),
    }
    (dossier / "contrats" / f"{nom}.json").write_text(json.dumps(contrat, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


ALIAS = "ae.alias"  # CreationPlan.AliasProperty : autres noms, séparés par « ; »


def tables(etat: dict, sortie: Path):
    objets = [o for o in etat.get("Objects", {}).values() if not o.get("Archived")]
    relations = [r for r in etat.get("Relationships", {}).values() if not r.get("Archived")]
    ecrire_table(sortie, "objets", [
        ("id", "identifiant stable"), ("type", "clé du type du moteur"), ("nom", "nom"), ("description", "documentation"),
        ("source", "archi, urba, catalogue, drawio, saisie"), ("type_origine", "concept ArchiMate d'origine"),
        ("statut_validation", "Brouillon, Proposé, Validé"), ("proprietaire", "qui la tient"),
    ], [[o["Id"], o["TypeKey"], o["Name"], o.get("Documentation"), o.get("Source"), o.get("ArchimateType"),
         o.get("ValidationStatus"), o.get("Owner")] for o in objets], ["id"],
        "Champs communs de tout objet actif. La date de la source est dans fraicheur (l'heure d'import ne se publie pas : elle changerait à chaque construction).")
    ecrire_table(sortie, "relations", [
        ("id", "identifiant stable"), ("type", "clé du type de relation du moteur"), ("origine", "id de l'objet d'origine"),
        ("cible", "id de l'objet cible"), ("nom", "nom"), ("acces", "read, write, readwrite, access"),
        ("source", "archi, urba, catalogue, drawio, saisie"), ("type_origine", "concept ArchiMate d'origine"),
    ], [[r["Id"], r["TypeKey"], r["SourceId"], r["TargetId"], r.get("Name"), r.get("AccessType"), r.get("Source"),
         r.get("ArchimateType")] for r in relations], ["id"], "Relations actives entre objets actifs ou non.")
    props = [["objet", o["Id"], p["Key"], p.get("Value")] for o in objets for p in o.get("Properties", []) if p["Key"] != ALIAS]
    props += [["relation", r["Id"], p["Key"], p.get("Value")] for r in relations for p in r.get("Properties", [])]
    ecrire_table(sortie, "proprietes", [
        ("porte_sur", "objet ou relation"), ("id", "identifiant de l'objet ou de la relation"), ("cle", "clé de la propriété"),
        ("valeur", "une valeur par cellule"),
    ], props, ["porte_sur", "id", "cle"], "Propriétés en format long, interprétées ou non.")
    alias = [[o["Id"], a.strip()] for o in objets for p in o.get("Properties", []) if p["Key"] == ALIAS
             for a in (p.get("Value") or "").split(";") if a.strip()]
    ecrire_table(sortie, "autres-noms", [("id", "identifiant de l'objet"), ("autre_nom", "un autre nom retenu (R4)")],
                 alias, ["id", "autre_nom"], "Autres noms des objets.")
    return len(objets), len(relations)


# ------------------------------------------------------------------ construction

def construire(projet: Path, dll: Path) -> Path:
    if not dll.is_file():
        raise Arret(f"moteur : {dll} introuvable (construire AeTool.Api, ou --moteur).")
    sources = projet / "sources"
    if not sources.is_dir():
        raise Arret(f"projet : pas de dossier sources/ dans {projet}.")
    fichiers = [(etape, f, route, ct) for etape, sous, motif, route, ct in STEPS for f in sorted((sources / sous).glob(motif))]
    if not fichiers:
        raise Arret("projet : aucune source déposée (sources/archi/*.xml, sources/urbanisation/*.xlsx, sources/catalogue/*.xlsx, sources/dessins/*.drawio).")

    sortie = projet / "calcule"
    neuf = Path(tempfile.mkdtemp(prefix="calcule-", dir=projet))
    neuf_publie = Path(tempfile.mkdtemp(prefix="publie-", dir=projet))
    try:
        (neuf / "tables").mkdir()
        (neuf / "contrats").mkdir()
        fraicheur, anomalies = [], []
        with tempfile.TemporaryDirectory(prefix="moteur-", dir=projet) as travail, Moteur(dll, Path(travail)) as m:
            for etape, f, route, ct in fichiers:
                print(f"  {etape} : {f.name}", flush=True)
                nom = str(f.relative_to(projet)).replace(os.sep, "/")
                try:
                    rapport = m.send("POST", route, f.read_bytes(), ct) or {}
                except Arret as e:
                    raise Arret(f"étape {etape}, fichier {nom} : {e}")
                # Le moteur dit ses erreurs dans le rapport d'import, pas par le code HTTP : on les lit.
                for a in rapport.get("anomalies") or []:
                    if a.get("severity") == "erreur":
                        raise Arret(f"étape {etape}, fichier {nom} : {a.get('message')} ({a.get('code')})")
                    anomalies.append([etape, nom, a.get("severity"), a.get("code"), a.get("message"), a.get("ref")])
                stat = f.stat()
                fraicheur.append([etape, nom,
                                  datetime.datetime.fromtimestamp(stat.st_mtime, datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S"),
                                  hashlib.sha256(f.read_bytes()).hexdigest(), stat.st_size])
            # Catalogue puis dessins (027 §8, G5) : propositions certaines appliquées, incertaines « à décider » sauf
            # décision saisie dans correspondances.csv. Les dessins viennent après : ils se rapprochent aussi du catalogue.
            s = saisies.Saisies(m, m.get("/export/json"), projet)
            for etape, motif, faire in (("catalogue", "catalogue/*.xlsx", s.catalogue), ("drawio", "dessins/*.drawio", s.dessin)):
                for f in sorted(sources.glob(motif)):
                    print(f"  {etape} : {f.name}", flush=True)
                    nom = str(f.relative_to(projet)).replace(os.sep, "/")
                    s.recharger(m.get("/export/json"))
                    try:
                        rapport = faire(f, f.name)
                    except Arret as e:
                        raise Arret(f"étape {etape}, fichier {nom} : {e}")
                    for a in rapport.get("anomalies") or []:
                        if a.get("severity") == "erreur":
                            raise Arret(f"étape {etape}, fichier {nom} : {a.get('message')} ({a.get('code')})")
                        anomalies.append([etape, nom, a.get("severity"), a.get("code"), a.get("message"), a.get("ref")])
                    stat = f.stat()
                    fraicheur.append([etape, nom, datetime.datetime.fromtimestamp(stat.st_mtime, datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S"),
                                      hashlib.sha256(f.read_bytes()).hexdigest(), stat.st_size])
            # Saisies (027 §8) : après les sources, avant la lecture de l'état ; elles ne sont jamais réécrites.
            s.recharger(m.get("/export/json"))
            etat = s.appliquer()
            # G3 : le jeu « métier » se construit sur la projection « métier » du moteur (012, 024), lue à part.
            etat_metier = m.send("GET", "/construction/etat", perimetre="metier")
            for f in sorted((projet / "saisies").glob("*.csv")) if (projet / "saisies").is_dir() else []:
                print(f"  saisie : {f.name}", flush=True)
                stat = f.stat()
                fraicheur.append(["saisie", str(f.relative_to(projet)).replace(os.sep, "/"),
                                  datetime.datetime.fromtimestamp(stat.st_mtime, datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%S"),
                                  hashlib.sha256(f.read_bytes()).hexdigest(), stat.st_size])
        n_obj, n_rel = tables(etat, neuf)
        ecrire_table(neuf, "fraicheur", [
            ("etape", "étape d'import"), ("fichier", "chemin sous le projet"), ("date_source", "date du fichier, ISO, UTC"),
            ("empreinte", "SHA-256 du fichier"), ("octets", "taille"),
        ], fraicheur, ["fichier"], "Ce que reflètent les tables : chaque source et sa date.")
        ecrire_table(neuf, "anomalies-import", [
            ("etape", "étape d'import"), ("fichier", "chemin sous le projet"), ("gravite", "avertissement ou information"),
            ("code", "code de l'anomalie"), ("message", "en clair"), ("ref", "élément de la source concerné"),
        ], anomalies, ["fichier", "code", "ref", "message"], "Anomalies non bloquantes des imports ; une erreur arrête la construction.")
        # Tables publiées (027) : date de chaque source = la plus récente de ses fichiers.
        etiquette = {"archi": "archi", "urbanisation": "urba", "saisie": "saisie", "catalogue": "catalogue", "drawio": "drawio"}
        dates = {}
        for etape, _, date, _, _ in fraicheur:
            dates[etiquette[etape]] = max(dates.get(etiquette[etape], ""), date)
        try:
            publier.publier(etat, dates, neuf_publie, s.masques, s.ecarts, saisies.contrats(), s.forces, s.appliquees, etat_metier)
        except KeyError as e:
            raise Arret(f"publication : {e.args[0]}")
        # G3 : le test de fouille passe sur chaque construction ; une fuite arrête tout, et rien n'est remplacé.
        fuites = fouille.fouiller(neuf_publie / "tout", neuf_publie / "metier")
        if fuites:
            raise Arret("publication : le jeu « métier » contient de l'infrastructure (G3) :\n"
                        + "\n".join(f"  {f} : « {s} » ({q})" for f, s, q in fuites[:20]))
        # Les dossiers précédents ne sont remplacés qu'une fois tout réussi.
        for ancien, nouveau in ((sortie, neuf), (projet / "publie", neuf_publie)):
            if ancien.exists():
                shutil.rmtree(ancien)
            nouveau.rename(ancien)
        print(f"  tables : {n_obj} objets, {n_rel} relations -> {sortie}")
        return sortie
    finally:
        for reste in (neuf, neuf_publie):
            if reste.exists():
                shutil.rmtree(reste)


def main(argv=None) -> int:
    p = argparse.ArgumentParser(description="Construire les tables d'un référentiel sans serveur (refonte statique).")
    p.add_argument("--projet", required=True, type=Path)
    p.add_argument("--moteur", required=True, type=Path, help="chemin de AeTool.Api.dll")
    a = p.parse_args(argv)
    try:
        construire(a.projet.resolve(), a.moteur.resolve())
    except Arret as e:
        print(f"ARRÊT : {e}", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    sys.exit(main())
