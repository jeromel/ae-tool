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
import datetime
import gzip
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
    "relations": ["de", "vers", "statut_info"],
    "etapes-et-taches": ["etape", "ordre", "nom", "nature"],
    "reclassements": ["nouveau_type"],
    "correspondances": ["fichier", "page", "forme", "mot", "decision", "objet", "aussi_autre"],
    "proprietes-libres": ["cle", "valeur"],
    "autres-noms": ["autre_nom"],
    "maitres-donnees": ["application", "role"],
    "proprietes-metier": ["cle", "visible_au_metier"],
}
SENS = {
    "objets": "Objets saisis : créer (source saisie), modifier, retirer (masqué s'il vient d'une autre source).",
    "correspondances": "Décision sur une ligne de source à rapprocher (catalogue : forme = code de la ligne ; dessin : page et "
                       "forme) : lier (objet = id ou nom d'un seul objet), créer, ignorer. Lue par l'import, avant les autres saisies.",
    "etapes-et-taches": "Tâches d'une étape : etape = id ou nom d'une seule étape ; ajouter (à ordre, sinon à la fin), "
                        "modifier le libellé (nom), retirer ; une tâche se désigne par id, ou par etape et ordre.",
    "reclassements": "Type fixe corrigé : acteur ou organisation (à la publication), partage de fichiers (route du catalogue), "
                     "autre type (dans le moteur) ; retirer : rendu à la matrice de transcodification.",
    "relations": "Relations saisies : type fixe (027 §4) ; de et vers = id, ou nom d'un seul objet ; retirer par id ou type, de, vers.",
    "proprietes-libres": "Propriétés libres d'un objet : poser ou retirer une valeur.",
    "autres-noms": "Autres noms d'un objet (EV-05 R4).",
    "maitres-donnees": "Application maître d'une donnée (EV-23) : désigne la donnée ; application = id ou nom.",
    "proprietes-metier": "Marque 024 d'une propriété : visible_au_metier = oui (classée non infrastructure) ou non (marquée).",
}
SANS_DESIGNATION = {"proprietes-metier", "correspondances"}
# Lues par un import, pas appliquées avec les autres saisies.
LUES_PAR_IMPORT = {"correspondances"}
# Colonnes de désignation propres à un fichier (sinon DESIGNATION) : une relation se désigne par id, ou par type, de et vers.
DESIGNATION_DE = {"relations": ["id", "type"], "etapes-et-taches": ["id"]}


def designation(nom):
    return [] if nom in SANS_DESIGNATION else DESIGNATION_DE.get(nom, DESIGNATION)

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
        cols = designation(nom) + propres + COMMUNES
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
        self.appliquees = []  # décisions de correspondances.csv appliquées par un import : la table publiée correspondances
        self.surcharges = {}  # id -> {"Name", "Documentation", "props": {clé: valeur ou None}} : la saisie l'emporte sur Archi (027 §8.4)
        self.forces = {}  # id -> type fixe imposé à la publication (acteur ou organisation, 027 §2)
        self.recharger(etat)

    def recharger(self, etat):
        self.surcharger(etat)
        self.etat = etat
        self.mo = publier.Modele(etat)
        self.fixe = {i: self.forces.get(i) or publier.classer(self.mo, o) for i, o in self.mo.objets.items()}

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
        permises = designation(nom) + FICHIERS[nom] + COMMUNES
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
        if nom == "correspondances":
            return ("forme", v.get("fichier", "").casefold(), v.get("page", ""), v.get("forme", ""))
        if nom == "etapes-et-taches":
            return ("id", v["id"]) if v.get("id") else ("tache", v.get("etape", "").casefold(), v.get("ordre", ""))
        if nom == "relations":
            return ("id", v["id"]) if v.get("id") else ("rel", v.get("type", ""), v.get("de", "").casefold(), v.get("vers", "").casefold())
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

    # ---------------------------------------------------------------- la saisie l'emporte sur la source (027 §8.4, 017 §1)
    MODIFIABLES = {"saisie", "urba"}  # comme Mastery.Editable du moteur

    def maitre(self, o, cle):
        """Source qui tient cette propriété de cet objet (même lecture que Mastery.MasterOfProperty), None si saisie ici."""
        d = next((x for x in self.etat["Metamodel"]["PropertyDefinitions"] if x["Key"] == cle), None)
        source = (d.get("Source") or "saisie") if d else ("archi" if o.get("Source") == "archi" else None)
        if source == "archi" and o.get("Source") != "archi":
            return None
        return None if source is None or source in self.MODIFIABLES else source

    def surcharger(self, etat):
        for i, sur in self.surcharges.items():
            o = etat["Objects"].get(i)
            if o is None:
                continue
            for champ in ("Name", "Documentation"):
                if champ in sur:
                    o[champ] = sur[champ]
            o["Properties"] = [p for p in o.get("Properties", []) if p["Key"] not in sur["props"]] + \
                              [{"Key": k, "Value": x} for k, x in sur["props"].items() if x not in (None, "")]

    def reporter_dans_le_moteur(self):
        """Les surcharges passent dans l'état du moteur de construction (dossier jetable), par une sauvegarde restaurée : les
        réponses précalculées des pages les montrent comme publie/. Ni le code du moteur ni la source ne changent."""
        if not self.surcharges or not hasattr(self.m, "travail"):
            return
        etat = self.m.get("/export/json")
        self.surcharger(etat)
        dossier = self.m.travail / "sauvegardes"
        dossier.mkdir(exist_ok=True)
        nom = "referentiel-" + datetime.datetime.now(datetime.timezone.utc).strftime("%Y%m%d-%H%M%S") + "-saisies.json.gz"
        with gzip.open(dossier / nom, "wb") as f:
            f.write(json.dumps(etat, ensure_ascii=False).encode("utf-8"))
        self.m.send("POST", f"/admin/backups/{nom}/restore", b"", "application/json")
        self.recharger(self.m.get("/export/json"))

    def poser(self, nom, numero, copie, i, changements: dict, corps=None):
        o = self.mo.objets[i]
        corps, changements, sur = dict(corps or {}), dict(changements), {}
        if o.get("Source") == "archi":
            for champ, cle in (("name", "Name"), ("documentation", "Documentation")):
                if champ in corps:
                    sur[cle] = corps.pop(champ)
        props_sur = {}
        for k in list(changements):
            m = self.maitre(o, k)
            if m == "archi":
                props_sur[k] = changements.pop(k)
            elif m:
                changements.pop(k)
                self.ecart("saisie-source-fait-foi", "erreur", nom, numero,
                           f"« {k} » est tenue par la source « {m} », qui fait foi : à modifier dans cette source", copie, i)
        if sur or props_sur:
            entree = self.surcharges.setdefault(i, {"props": {}})
            entree.update(sur)
            entree["props"].update(props_sur)
            self.ecart("saisie-remplace-la-source", "avertissement", nom, numero,
                       f"« {o['Name']} » : remplace ce que dit Archi ({', '.join(list(sur) + list(props_sur))}) ; à reporter dans la source", copie, i)
            self.surcharger(self.etat)
            self.recharger(self.etat)
        if not changements and not corps:
            return True
        # Une propriété tenue ailleurs n'est pas renvoyée : le moteur la garde (Mastery.Keep).
        props = [p for p in self.proprietes(i) if p["Key"] not in changements and self.maitre(o, p["Key"]) is None]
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

    def extremite(self, nom, numero, valeur, copie):
        """De ou vers : un id, sinon le nom d'un seul objet, tous types confondus ; ambigu ou introuvable : refusé."""
        if valeur in self.fixe:
            return valeur
        trouves = [i for i in self.fixe if self.mo.objets.get(i, {}).get("Name", "").casefold() == valeur.casefold() and i not in self.masques]
        if len(trouves) == 1:
            return trouves[0]
        self.ecart("saisie-ambigue" if trouves else "saisie-introuvable", "erreur", nom, numero,
                   f"« {valeur} » : {len(trouves)} objets portent ce nom (donner l'id)" if trouves else f"aucun objet « {valeur} »", copie)
        return None

    def ecriture_moteur(self, fixe_rel, de, vers):
        """(type du moteur, inversé ?) le plus fréquent dans le référentiel pour cette relation fixe entre ces types fixes."""
        from collections import Counter
        vu = Counter()
        for r in self.mo.relations.values():
            a, b = r["SourceId"], r["TargetId"]
            if a not in self.fixe or b not in self.fixe:
                continue
            t, inv = publier.relation_fixe_sens(r["TypeKey"], self.fixe[a], self.fixe[b])
            ends = (self.fixe[b], self.fixe[a]) if inv else (self.fixe[a], self.fixe[b])
            if t == fixe_rel and ends == (de, vers):
                vu[(r["TypeKey"], inv)] += 1
        if vu:
            return sorted(vu.items(), key=lambda x: (-x[1], x[0]))[0][0]
        for moteur in ("composition", "agregation", "affectation", "realisation", "service", "acces", "declenchement", "association"):
            t, inv = publier.relation_fixe_sens(moteur, de, vers)
            if t == fixe_rel:
                return moteur, inv
        return None

    def relations(self, numero, v, copie):
        nom = "relations"
        if v["action"] == "ajouter":
            de, vers = self.extremite(nom, numero, v.get("de", ""), copie), self.extremite(nom, numero, v.get("vers", ""), copie)
            if not de or not vers:
                return
            ecriture = self.ecriture_moteur(v.get("type", ""), self.fixe[de], self.fixe[vers])
            if ecriture is None:
                self.ecart("saisie-type", "erreur", nom, numero,
                           f"relation « {v.get('type')} » impossible de {self.fixe[de]} vers {self.fixe[vers]} (027 §4)", copie, de)
                return
            moteur, inverse = ecriture
            source, cible = (vers, de) if inverse else (de, vers)
            try:
                cree = self.m.send("POST", "/relationships", json.dumps({"typeKey": moteur, "sourceId": source, "targetId": cible}).encode(), "application/json")
            except Exception as e:
                self.ecart("saisie-refusee-par-le-moteur", "erreur", nom, numero, str(e).split(" : ", 2)[-1], copie, de)
                return
            if v.get("statut_info") and cree:
                self.appeler(nom, numero, copie, "PUT", f"/relationships/{cree['id']}",
                             {"properties": [{"key": "info.status", "value": v["statut_info"]}]}, de)
            return
        i = self.relation(nom, numero, v, copie)
        if not i:
            return
        r = self.mo.relations[i]
        if v["action"] == "retirer":
            if r.get("Source") == "saisie":
                self.appeler(nom, numero, copie, "DELETE", f"/relationships/{i}", objet=r["SourceId"])
            else:
                self.masques.add(i)
                self.ecart("saisie-masque", "avertissement", nom, numero,
                           f"relation venue de {r.get('Source')} : masquée, à retirer dans sa source", copie, r["SourceId"])
            return
        props = [{"key": p["Key"], "value": p.get("Value")} for p in r.get("Properties", []) if p["Key"] != "info.status"]
        if v.get("statut_info"):
            props.append({"key": "info.status", "value": v["statut_info"]})
        self.appeler(nom, numero, copie, "PUT", f"/relationships/{i}", {"properties": props}, r["SourceId"])

    def relation(self, nom, numero, v, copie):
        if v.get("id"):
            if v["id"] in self.mo.relations:
                return v["id"]
            self.ecart("saisie-introuvable", "erreur", nom, numero, f"relation « {v['id']} » introuvable", copie)
            return None
        de, vers = self.extremite(nom, numero, v.get("de", ""), copie), self.extremite(nom, numero, v.get("vers", ""), copie)
        if not de or not vers:
            return None
        trouves = []
        for i, r in self.mo.relations.items():
            a, b = r["SourceId"], r["TargetId"]
            if {a, b} != {de, vers} or a not in self.fixe or b not in self.fixe:
                continue
            t, inv = publier.relation_fixe_sens(r["TypeKey"], self.fixe[a], self.fixe[b])
            if t == v.get("type") and ((b, a) if inv else (a, b)) == (de, vers):
                trouves.append(i)
        if len(trouves) == 1:
            return trouves[0]
        self.ecart("saisie-ambigue" if trouves else "saisie-introuvable", "erreur", nom, numero,
                   f"{len(trouves)} relations « {v.get('type')} » de « {v.get('de')} » vers « {v.get('vers')} » (donner l'id)" if trouves
                   else f"aucune relation « {v.get('type')} » de « {v.get('de')} » vers « {v.get('vers')} »", copie)
        return None

    def reclassements(self, numero, v, copie):
        nom = "reclassements"
        i = self.designer(nom, numero, v, copie)
        if not i:
            return
        if v["action"] == "retirer":
            self.forces.pop(i, None)
            self.appeler(nom, numero, copie, "POST", "/metamodel/transcoding/rendre", {"kind": "objet", "id": i}, i)
            return
        voulu, actuel = v.get("nouveau_type", ""), self.fixe[i]
        if voulu == actuel:
            return
        if {voulu, actuel} == {"acteur", "organisation"}:
            self.forces[i] = voulu
        elif voulu == "partage-fichiers" and actuel == "serveur":
            try:
                r = self.m.send("POST", "/catalogue/partages/reclasser", json.dumps({"ids": [i]}).encode(), "application/json") or {}
            except Exception as e:
                self.ecart("saisie-refusee-par-le-moteur", "erreur", nom, numero, str(e).split(" : ", 2)[-1], copie, i)
                return
            if not (r.get("moved") or r.get("reclassified") or r.get("count")):
                self.ecart("saisie-refusee-par-le-moteur", "erreur", nom, numero,
                           "le moteur ne reclasse en partage qu'un nœud dont le nom commence par « Partage »", copie, i)
        elif voulu in VERS_MOTEUR:
            self.appeler(nom, numero, copie, "PUT", f"/objects/{i}", {"typeKey": VERS_MOTEUR[voulu][0]}, i)
        else:
            self.ecart("saisie-type", "erreur", nom, numero, f"type « {voulu} » : pas un reclassement possible", copie, i)

    def taches_de(self, i):
        return [x.strip() for x in (next((p["Value"] for p in self.proprietes(i) if p["Key"] == "processus.taches"), "") or "").splitlines()
                if x.strip()]

    def etapes_et_taches(self, numero, v, copie):
        nom = "etapes-et-taches"
        if v.get("nature"):
            self.ecart("saisie-non-portee", "avertissement", nom, numero, "nature : pas encore portée par le moteur, ignorée", copie)
        if v.get("id"):
            trouve = next(((i, r) for i, t in self.fixe.items() if t == "etape"
                           for r in range(1, len(self.taches_de(i)) + 1) if publier.h("tache", i, r) == v["id"]), None)
            if not trouve:
                self.ecart("saisie-introuvable", "erreur", nom, numero, f"tâche « {v['id']} » introuvable", copie)
                return
            etape, rang = trouve
        else:
            valeur = v.get("etape", "")
            etapes = [i for i, t in self.fixe.items() if t == "etape" and i not in self.masques
                      and (i == valeur or self.mo.objets[i].get("Name", "").casefold() == valeur.casefold())]
            if len(etapes) != 1:
                self.ecart("saisie-ambigue" if etapes else "saisie-introuvable", "erreur", nom, numero,
                           f"« {valeur} » : {len(etapes)} étapes portent ce nom (donner l'id)" if etapes else f"aucune étape « {valeur} »", copie)
                return
            etape = etapes[0]
            try:
                rang = int(v["ordre"]) if v.get("ordre") else None
            except ValueError:
                self.ecart("saisie-valeur", "erreur", nom, numero, f"ordre « {v['ordre']} » : un entier attendu", copie, etape)
                return
        taches = self.taches_de(etape)
        if v["action"] == "ajouter":
            if not v.get("nom"):
                self.ecart("saisie-valeur", "erreur", nom, numero, "nom : le libellé de la tâche manque", copie, etape)
                return
            taches.insert(len(taches) if rang is None else max(rang - 1, 0), v["nom"].strip())
        else:
            if rang is None or not 1 <= rang <= len(taches):
                self.ecart("saisie-introuvable", "erreur", nom, numero, f"l'étape a {len(taches)} tâches : pas de tâche {rang}", copie, etape)
                return
            if v["action"] == "retirer":
                del taches[rang - 1]
            elif v.get("nom"):
                taches[rang - 1] = v["nom"].strip()
        self.poser(nom, numero, copie, etape, {"processus.taches": "\n".join(taches)})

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

    # ---------------------------------------------------------------- imports à rapprocher (027 §8, G5)
    @staticmethod
    def certaine(item) -> bool:
        """Proposition qu'on applique sans geste : un seul candidat, ou une création sans nom proche. Le moteur ne marque
        pas l'incertitude : on la lit sur les candidats et le motif (nom proche, à choisir, rapproché, à vérifier, externe)."""
        motif = item.get("reason") or ""
        if item.get("kind") == "externe" or any(w in motif for w in ("proche", "à choisir", "rapproché", "à vérifier")):
            return False
        if item.get("proposal") == "lier":
            return len(item.get("candidates") or []) == 1
        return item.get("proposal") in ("créer", "dessin")

    def correspondances(self):
        if not hasattr(self, "_corresp"):
            self._corresp = {}
            for numero, v, copie in self.contraires("correspondances", self.lire("correspondances")):
                cle = (v.get("fichier", "").casefold(), v.get("page", ""), v.get("forme", ""))
                if v["action"] == "retirer":
                    self._corresp.pop(cle, None)
                elif v.get("decision") not in ("lier", "créer", "ignorer", "garder comme dessin"):
                    self.ecart("saisie-valeur", "erreur", "correspondances", numero, "decision : lier, créer, ignorer ou garder comme dessin", copie)
                else:
                    self._corresp[cle] = (numero, v, copie)
        return self._corresp

    def catalogue(self, fichier: Path, nom_fichier: str):
        """Import du catalogue : propositions certaines appliquées, incertaines ignorées et mises « à décider » (G5), sauf
        décision saisie dans correspondances.csv."""
        import base64
        contenu = fichier.read_bytes()
        analyse = self.m.send("POST", f"/import/catalogue/analyse?name={urllib.parse.quote(fichier.name)}", contenu, "application/octet-stream")
        decisions = {}
        for item in analyse.get("items", []):
            saisie = self.correspondances().get((nom_fichier.casefold(), "", item["code"]))
            if saisie:
                numero, v, copie = saisie
                if v["decision"] == "lier":
                    cible = self.extremite("correspondances", numero, v.get("objet", ""), copie)
                    if not cible:
                        decisions[item["code"]] = {"action": "ignorer"}
                        continue
                    decisions[item["code"]] = {"action": "lier", "targetId": cible}
                else:
                    decisions[item["code"]] = {"action": "créer" if v["decision"] == "créer" else "ignorer"}
                self.appliquees.append((nom_fichier, "", item["code"], item.get("label"), v["decision"],
                                        decisions[item["code"]].get("targetId"), None, v.get("par"), v.get("le")))
            elif self.certaine(item):
                decisions[item["code"]] = {"action": item["proposal"], "targetId": item.get("targetId")}
            else:
                decisions[item["code"]] = {"action": "ignorer"}
                proposee = item.get("targetId") or ""
                self.ecarts.append(["a-decider-catalogue", "avertissement", proposee,
                                    f"{item['code']} « {item.get('label')} » : {item.get('reason')} ; non importé, à décider",
                                    self.a_copier(nom_fichier, "", item["code"], item.get("label"), item.get("proposal"), proposee, "",
                                                  "<qui>", "<date>", "ajouter"),
                                    "saisies/correspondances.csv"])
        rapport = self.m.send("POST", "/import/catalogue", json.dumps({"name": fichier.name, "content": base64.b64encode(contenu).decode(),
                                                                       "decisions": decisions}).encode(), "application/json") or {}
        return rapport

    @staticmethod
    def a_copier(*champs) -> str:
        return ";".join(str(c or "").replace(";", ",").replace("\n", " ") for c in champs)

    def dessin(self, fichier: Path, nom_fichier: str):
        """Import d'un dessin draw.io : formes d'abord (certaines appliquées, nom proche gardé comme dessin et « à décider »,
        sauf décision saisie), puis flèches, recalculées par le moteur avec ces choix. Version d'une page : la suggestion du
        moteur (plus de la moitié reprise)."""
        import base64
        contenu = base64.b64encode(fichier.read_bytes()).decode()
        corps = lambda d: json.dumps({"name": fichier.name, "content": contenu, "decisions": d}).encode()
        analyse = self.m.send("POST", "/import/drawio/analyse/choix", corps({}), "application/json")
        decisions = {}
        for genre in ("objet", "relation"):
            if genre == "relation":
                analyse = self.m.send("POST", "/import/drawio/analyse/choix", corps(decisions), "application/json")
            for item in [i for i in analyse.get("items", []) if i.get("kind") == genre]:
                page, forme = item.get("page") or "", item["key"].split("/", 1)[-1]
                saisie = self.correspondances().get((nom_fichier.casefold(), page, forme))
                if saisie:
                    numero, v, copie = saisie
                    d = {"action": "dessin"}
                    if v["decision"] == "lier":
                        cible = self.extremite("correspondances", numero, v.get("objet", ""), copie)
                        if cible:
                            d = {"action": "lier", "targetId": cible, "keepAlias": genre == "objet", "alsoOther": v.get("aussi_autre") == "oui"}
                    elif v["decision"] == "créer":
                        if item.get("typeKey"):
                            d = {"action": "créer", "typeKey": item["typeKey"]}
                        else:
                            self.ecart("saisie-type", "erreur", "correspondances", numero,
                                       "créer : la forme n'a pas de concept ArchiMate ; la lier, ou la garder comme dessin", copie)
                    decisions[item["key"]] = d
                    self.appliquees.append((nom_fichier, page, forme, item.get("label"), v["decision"], d.get("targetId"),
                                            v.get("aussi_autre") or None, v.get("par"), v.get("le")))
                elif self.certaine(item):
                    decisions[item["key"]] = {"action": item["proposal"], "targetId": item.get("targetId"), "typeKey": item.get("typeKey")}
                else:
                    decisions[item["key"]] = {"action": "dessin"}
                    proposee = item.get("targetId") or next((x["id"] for x in (item.get("candidates") or []) + (item.get("suggestions") or [])), "")
                    self.ecarts.append(["a-decider-dessin", "avertissement", proposee,
                                        f"{page}, forme {forme} « {item.get('label')} » : {item.get('reason')} ; gardée comme dessin, à décider",
                                        self.a_copier(nom_fichier, page, forme, item.get("label"), "lier" if proposee else "créer", proposee, "",
                                                      "<qui>", "<date>", "ajouter"), "saisies/correspondances.csv"])
        return self.m.send("POST", "/import/drawio", corps(decisions), "application/json") or {}

    def appliquer(self):
        self.inconnus()
        faire = {"objets": self.objets, "relations": self.relations, "etapes-et-taches": self.etapes_et_taches, "reclassements": self.reclassements, "proprietes-libres": self.proprietes_libres, "autres-noms": self.autres_noms,
                 "maitres-donnees": self.maitres, "proprietes-metier": self.marques}
        for nom in FICHIERS:
            if nom in LUES_PAR_IMPORT:
                continue
            lignes = self.contraires(nom, self.lire(nom))
            for numero, v, copie in lignes:
                faire[nom](numero, v, copie)
                # L'état relu après chaque fichier suffit, sauf pour les objets : une ligne peut viser l'objet créé juste avant.
                if nom in ("objets", "relations", "etapes-et-taches"):
                    self.recharger(self.m.get("/export/json"))
            self.recharger(self.m.get("/export/json"))
        self.reporter_dans_le_moteur()
        return self.etat


def qualite(ecarts):
    from collections import Counter
    n = Counter((e[0], e[1]) for e in ecarts)
    return [[r, g, c] for (r, g), c in sorted(n.items())]

