"""Refonte statique, lot 1 : appliquer les fichiers de saisie (saisies/*.csv) au moteur, selon la décision 027 §8.

Chaque ligne passe par les routes d'écriture existantes du moteur : la publication lit ensuite son effet, comme pour une
source. Règles (027 §8) :
- colonnes de la table publiée, plus `par ; le ; action` (ajouter, modifier, retirer) ; une colonne inconnue refuse le
  fichier entier, en la nommant ; un fichier sans BOM ou séparé par « , » est lu, et c'est signalé ;
- un objet est désigné par `id`, sinon par `type` (fixe) et `nom` ; ambigu ou introuvable : la ligne est refusée ;
- ordre : par `le`, puis dans l'ordre du fichier ; deux lignes contraires sur la même cible à la même date sont refusées
  toutes les deux ;
- retirer un objet d'une autre source le masque à la publication, et c'est signalé ;
- un fichier de saisie n'est jamais réécrit ni publié.
Tout refus devient un écart (`ecarts`, avec le fichier et la ligne), jamais un arrêt : les autres lignes s'appliquent.
"""
import csv
import json
import re
import urllib.parse
from pathlib import Path

import publier

COMMUNES = ["par", "le", "action"]
DESIGNATION = ["id", "type", "nom"]
ACTIONS = {"ajouter", "modifier", "retirer"}

# Fichier → colonnes propres (en plus de la désignation et des colonnes communes), dans l'ordre d'application.
FICHIERS = {
    "objets": ["description", "cycle_de_vie", "statut_info", "proprietaire"],
    "proprietes-libres": ["cle", "valeur"],
    "autres-noms": ["autre_nom"],
    "maitres-donnees": ["application", "role"],
    "proprietes-metier": ["cle", "visible_au_metier"],
}
SENS = {
    "objets": "Objets saisis : créer (source saisie), modifier, retirer (masqué s'il vient d'une autre source).",
    "proprietes-libres": "Propriétés libres d'un objet : poser ou retirer une valeur.",
    "autres-noms": "Autres noms d'un objet (EV-05 R4).",
    "maitres-donnees": "Application maître d'une donnée (EV-23) : désigne la donnée ; application = id ou nom.",
    "proprietes-metier": "Marque 024 d'une propriété : visible_au_metier = oui (classée non infrastructure) ou non (marquée).",
}
SANS_DESIGNATION = {"proprietes-metier"}

# Type fixe → type du moteur, pour créer (027 §2 lu à l'envers) ; un type absent ne se crée pas par saisie.
VERS_MOTEUR = {
    "zone": ("zone", {"pos.niveau": "1"}), "quartier": ("zone", {"pos.niveau": "2"}), "bloc-fonctionnel": ("bloc-fonctionnel", {}),
    "capacite": ("capacite", {}), "chaine-valeur": ("chaine-valeur", {}), "processus": ("processus", {}),
    "evenement": ("evenement-metier", {}), "acteur": ("role", {}), "organisation": ("acteur", {}), "donnee": ("objet-metier", {}),
    "support": ("artefact", {}), "application": ("application", {}), "service-applicatif": ("service-applicatif", {}),
    "point-acces": ("interface-applicative", {}), "serveur": ("noeud", {}), "socle": ("logiciel-systeme", {}),
    "equipement": ("equipement", {}), "zone-reseau": ("reseau", {}), "site": ("lieu", {}), "projet": ("projet", {}),
    "jalon": ("jalon", {}),
}


def contrats():
    """Contrat de chaque fichier de saisie (contrats/saisies/), de même forme que ceux des tables publiées."""
    out = {}
    for nom, propres in FICHIERS.items():
        cols = ([] if nom in SANS_DESIGNATION else DESIGNATION) + propres + COMMUNES
        out[nom] = {"fichier": f"saisies/{nom}.csv", "sens": SENS[nom], "version": publier.VERSION_CONTRAT,
                    "format": {"separateur": ";", "encodage": "UTF-8 avec BOM", "dates": "ISO 8601", "vide": "inconnu"},
                    "colonnes": [{"nom": c, "obligatoire": c in ("le", "action")} for c in cols],
                    "actions": sorted(ACTIONS), "regles": "décision 027 §8"}
    return out


class Saisies:
    def __init__(self, moteur, etat: dict, projet: Path):
        self.m, self.projet = moteur, projet
        self.ecarts = []  # [regle, gravite, objet, detail, ligne_a_copier, fichier_saisie]
        self.masques = set()
        self.recharger(etat)

    def recharger(self, etat):
        self.etat = etat
        self.mo = publier.Modele(etat)
        self.fixe = {i: publier.classer(self.mo, o) for i, o in self.mo.objets.items()}

    def ecart(self, regle, gravite, fichier, numero, detail, ligne="", objet=""):
        nom = fichier if "." in fichier else f"{fichier}.csv"
        self.ecarts.append([regle, gravite, objet, f"ligne {numero} : {detail}" if numero else detail, ligne, f"saisies/{nom}"])

    # ---------------------------------------------------------------- lecture
    def lire(self, nom: str):
        chemin = self.projet / "saisies" / f"{nom}.csv"
        if not chemin.exists():
            return []
        brut = chemin.read_bytes()
        if not brut.startswith(b"\xef\xbb\xbf"):
            self.ecart("saisie-sans-bom", "information", nom, 0, "fichier sans BOM : lu en UTF-8")
        texte = brut.decode("utf-8-sig", errors="replace")
        premiere = texte.splitlines()[0] if texte else ""
        sep = ";"
        if ";" not in premiere and "," in premiere:
            sep = ","
            self.ecart("saisie-virgule", "information", nom, 0, "séparateur « , » : lu, le format attendu est « ; »")
        rangees = list(csv.reader(texte.splitlines(), delimiter=sep))
        if not rangees:
            return []
        entete = [c.strip() for c in rangees[0]]
        permises = ([] if nom in SANS_DESIGNATION else DESIGNATION) + FICHIERS[nom] + COMMUNES
        inconnues = [c for c in entete if c not in permises]
        if inconnues:
            self.ecart("saisie-colonne-inconnue", "erreur", nom, 0,
                       f"colonne inconnue « {', '.join(inconnues)} » : fichier entier refusé (colonnes permises : {' ; '.join(permises)})")
            return []
        lignes = []
        for numero, r in enumerate(rangees[1:], 2):
            if not any(c.strip() for c in r):
                continue
            v = {c: (r[k].strip() if k < len(r) else "") for k, c in enumerate(entete)}
            copie = sep.join(r)
            if v.get("action") not in ACTIONS:
                self.ecart("saisie-action", "erreur", nom, numero, f"action « {v.get('action', '')} » : ajouter, modifier ou retirer", copie)
                continue
            if not re.fullmatch(r"\d{4}-\d{2}-\d{2}(T[\d:]{5,8})?", v.get("le", "")):
                self.ecart("saisie-date", "erreur", nom, numero, f"date « {v.get('le', '')} » : ISO 8601 attendue (2026-12-07)", copie)
                continue
            lignes.append((numero, v, copie))
        # Ordre (027 §8.3) : par date, puis dans l'ordre du fichier (le tri est stable).
        lignes.sort(key=lambda x: x[1]["le"])
        return lignes

    def cible(self, nom, v):
        """Ce que vise une ligne : l'objet, et pour les fichiers à plusieurs valeurs par objet, la clé, le nom ou l'application."""
        if nom == "proprietes-metier":
            return ("cle", v.get("cle", ""))
        objet = ("id", v["id"]) if v.get("id") else ("nom", v.get("type", ""), (v.get("nom", "")).casefold())
        precision = {"proprietes-libres": "cle", "autres-noms": "autre_nom", "maitres-donnees": "application"}.get(nom)
        return objet + ((v.get(precision, "").casefold(),) if precision else ())

    def contraires(self, nom, lignes):
        """Deux lignes sur la même cible, à la même date, qui ne disent pas la même chose : refusées toutes les deux."""
        groupes = {}
        for numero, v, copie in lignes:
            groupes.setdefault((self.cible(nom, v), v["le"]), []).append((numero, v, copie))
        refus = set()
        for (_, le), g in groupes.items():
            # La même chose dite deux fois n'est pas contraire ; seul l'auteur peut différer.
            if len({tuple(sorted((k, x) for k, x in v.items() if k != "par")) for _, v, _ in g}) == 1:
                continue
            for numero, _, copie in g:
                refus.add(numero)
                self.ecart("saisie-contraire", "erreur", nom, numero, f"lignes contraires sur la même cible le {le} : toutes refusées", copie)
        return [x for x in lignes if x[0] not in refus]

    # ---------------------------------------------------------------- désignation
    def designer(self, nom, numero, v, copie, types=None):
        if v.get("id"):
            if v["id"] in self.fixe:
                return v["id"]
            self.ecart("saisie-introuvable", "erreur", nom, numero, f"id « {v['id']} » introuvable", copie)
            return None
        t, n = v.get("type", ""), v.get("nom", "")
        if not t or not n:
            self.ecart("saisie-designation", "erreur", nom, numero, "ni id, ni type et nom", copie)
            return None
        trouves = [i for i, f in self.fixe.items() if f == t and self.mo.objets.get(i, {}).get("Name", "").casefold() == n.casefold()
                   and i not in self.masques]
        if len(trouves) == 1:
            return trouves[0]
        self.ecart("saisie-ambigue" if trouves else "saisie-introuvable", "erreur", nom, numero,
                   f"{t} « {n} » : {len(trouves)} objets portent ce nom" if trouves else f"aucun {t} ne s'appelle « {n} »", copie)
        return None

    def application(self, nom, numero, valeur, copie):
        if valeur in self.fixe and self.fixe[valeur] == "application":
            return valeur
        return self.designer(nom, numero, {"type": "application", "nom": valeur}, copie)

    # ---------------------------------------------------------------- application
    def appeler(self, nom, numero, copie, methode, route, corps=None, objet=""):
        try:
            self.m.send(methode, route, None if corps is None else json.dumps(corps).encode(), "application/json")
            return True
        except Exception as e:  # le moteur refuse (maîtrise 017, valeur invalide…) : la ligne l'est, avec sa raison
            self.ecart("saisie-refusee-par-le-moteur", "erreur", nom, numero, str(e).split(" : ", 2)[-1], copie, objet)
            return False

    def proprietes(self, i):
        return [dict(Key=p["Key"], Value=p.get("Value")) for p in self.mo.objets[i].get("Properties", [])]

    def poser(self, nom, numero, copie, i, changements: dict, corps=None):
        props = [p for p in self.proprietes(i) if p["Key"] not in changements]
        props += [{"Key": k, "Value": x} for k, x in changements.items() if x not in (None, "")]
        return self.appeler(nom, numero, copie, "PUT", f"/objects/{i}", dict(corps or {}, properties=props), i)

    def objets(self, numero, v, copie):
        nom = "objets"
        champs = {"lifecycle.state": v.get("cycle_de_vie"), "info.status": v.get("statut_info")}
        if v["action"] == "ajouter":
            if v.get("type") not in VERS_MOTEUR:
                self.ecart("saisie-type", "erreur", nom, numero, f"type « {v.get('type')} » : ne se crée pas par saisie", copie)
                return
            if not v.get("nom"):
                self.ecart("saisie-designation", "erreur", nom, numero, "nom obligatoire pour ajouter", copie)
                return
            if any(f == v["type"] and self.mo.objets.get(i, {}).get("Name", "").casefold() == v["nom"].casefold() for i, f in self.fixe.items()):
                self.ecart("saisie-doublon", "erreur", nom, numero, f"{v['type']} « {v['nom']} » existe déjà : utiliser modifier", copie)
                return
            moteur, defaut = VERS_MOTEUR[v["type"]]
            props = [{"Key": k, "Value": x} for k, x in dict(defaut, **{k: x for k, x in champs.items() if x}).items()]
            self.appeler(nom, numero, copie, "POST", "/objects", {"name": v["nom"], "typeKey": moteur, "documentation": v.get("description") or None,
                                                               "owner": v.get("proprietaire") or None, "properties": props})
            return
        i = self.designer(nom, numero, v, copie)
        if not i:
            return
        if v["action"] == "retirer":
            if self.mo.objets[i].get("Source") == "saisie":
                self.appeler(nom, numero, copie, "DELETE", f"/objects/{i}", objet=i)
            else:
                self.masques.add(i)
                self.ecart("saisie-masque", "avertissement", nom, numero,
                           f"« {self.mo.objets[i]['Name']} » vient de {self.mo.objets[i].get('Source')} : masqué, à retirer dans sa source", copie, i)
            return
        corps = {}
        if v.get("description"):
            corps["documentation"] = v["description"]
        if v.get("proprietaire"):
            corps["owner"] = v["proprietaire"]
        if v.get("id") and v.get("nom") and v["nom"] != self.mo.objets[i]["Name"]:
            corps["name"] = v["nom"]
        self.poser(nom, numero, copie, i, {k: x for k, x in champs.items() if x}, corps)

    def proprietes_libres(self, numero, v, copie):
        nom = "proprietes-libres"
        i = self.designer(nom, numero, v, copie)
        if not i:
            return
        if not v.get("cle"):
            self.ecart("saisie-cle", "erreur", nom, numero, "clé obligatoire", copie)
            return
        if v["action"] != "retirer" and not v.get("valeur"):
            self.ecart("saisie-valeur", "erreur", nom, numero, "valeur obligatoire pour ajouter ou modifier", copie)
            return
        if v["action"] != "retirer" and not any(d["Key"] == v["cle"] for d in self.etat["Metamodel"]["PropertyDefinitions"]):
            # Propriété nouvelle : déclarée au métamodèle, jamais classée (024), pour qu'on puisse la classer ensuite.
            if not self.appeler(nom, numero, copie, "POST", "/metamodel/properties", {"key": v["cle"], "label": v["cle"]}, i):
                return
            self.recharger(self.m.get("/export/json"))
        self.poser(nom, numero, copie, i, {v["cle"]: None if v["action"] == "retirer" else v["valeur"]})

    def autres_noms(self, numero, v, copie):
        nom = "autres-noms"
        i = self.designer(nom, numero, v, copie)
        if not i or not v.get("autre_nom"):
            if i:
                self.ecart("saisie-valeur", "erreur", nom, numero, "autre_nom obligatoire", copie)
            return
        if v["action"] == "retirer":
            self.appeler(nom, numero, copie, "POST", f"/objects/{i}/autres-noms/retrait", {"name": v["autre_nom"]}, i)
            return
        # La route de R4 : un objet venu d'Archi l'accepte, et un nom déjà connu ne change rien.
        self.appeler(nom, numero, copie, "POST", f"/objects/{i}/autres-noms", {"name": v["autre_nom"]}, i)

    def maitres(self, numero, v, copie):
        nom = "maitres-donnees"
        i = self.designer(nom, numero, v, copie)
        if not i:
            return
        if self.fixe[i] != "donnee":
            self.ecart("saisie-type", "erreur", nom, numero, f"« {self.mo.objets[i]['Name']} » n'est pas une donnée", copie, i)
            return
        app = self.application(nom, numero, v.get("application", ""), copie)
        if not app:
            return
        if v["action"] == "retirer":
            self.appeler(nom, numero, copie, "DELETE", f"/objects/{i}/maitre/{app}", objet=i)
        else:
            self.appeler(nom, numero, copie, "PUT", f"/objects/{i}/maitre",
                         {"applicationId": app, "mode": "remplacer" if v["action"] == "modifier" else "ajouter"}, i)

    def marques(self, numero, v, copie):
        nom = "proprietes-metier"
        cle, visible = v.get("cle", ""), v.get("visible_au_metier", "")
        definition = next((d for d in self.etat["Metamodel"]["PropertyDefinitions"] if d["Key"] == cle), None)
        if definition is None:
            self.ecart("saisie-introuvable", "erreur", nom, numero, f"propriété « {cle} » inconnue du métamodèle", copie)
            return
        if v["action"] != "retirer" and visible not in ("oui", "non"):
            self.ecart("saisie-valeur", "erreur", nom, numero, "visible_au_metier : oui ou non", copie)
            return
        corps = {k[0].lower() + k[1:]: x for k, x in definition.items()}
        # Retirer la classe la remet « jamais classée », ce que la route ne sait pas faire : on marque, c'est le défaut fermé.
        corps["infrastructure"] = visible == "non" or v["action"] == "retirer"
        self.appeler(nom, numero, copie, "PUT", f"/metamodel/properties?key={urllib.parse.quote(cle)}", corps)

    def inconnus(self):
        dossier = self.projet / "saisies"
        for f in sorted(dossier.glob("*")) if dossier.is_dir() else []:
            if f.is_file() and f.stem not in FICHIERS:
                self.ecart("saisie-fichier-inconnu", "erreur", f.stem, 0,
                           f"fichier non lu : les saisies connues sont {', '.join(sorted(FICHIERS))}")

    def appliquer(self):
        self.inconnus()
        faire = {"objets": self.objets, "proprietes-libres": self.proprietes_libres, "autres-noms": self.autres_noms,
                 "maitres-donnees": self.maitres, "proprietes-metier": self.marques}
        for nom in FICHIERS:
            lignes = self.contraires(nom, self.lire(nom))
            for numero, v, copie in lignes:
                faire[nom](numero, v, copie)
                # L'état relu après chaque fichier suffit, sauf pour les objets : une ligne peut viser l'objet créé juste avant.
                if nom == "objets":
                    self.recharger(self.m.get("/export/json"))
            self.recharger(self.m.get("/export/json"))
        return self.etat


def qualite(ecarts):
    from collections import Counter
    n = Counter((e[0], e[1]) for e in ecarts)
    return [[r, g, c] for (r, g), c in sorted(n.items())]

