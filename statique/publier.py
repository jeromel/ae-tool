"""Refonte statique, lot 0 : tables publiées au format du métamodèle fixe (décision 027), pour « tout » et « métier ».

Entrée : l'état du moteur (export JSON). Sortie : publie/tout/ et publie/metier/, chacun avec tables/*.csv et
contrats/*.json. Les règles sont celles de la 027 : correspondance des types (§2), colonnes communes (§3), relations
(§4), tables par type (§5), contrat « métier » (§6), encodage (§7). Bibliothèque standard seule.
"""
import csv
import hashlib
import io
import json
from collections import defaultdict
from pathlib import Path

VERSION_CONTRAT = "027-1"

# ------------------------------------------------------------------ §2 correspondance des types d'objets
# Type du moteur → type fixe. Les types à règle (regroupement, processus, acteur, sous-types) sont résolus par `classer`.
FIXE = {
    "zone": "*regroupement", "bloc-fonctionnel": "bloc-fonctionnel", "capacite": "capacite", "chaine-valeur": "chaine-valeur",
    "processus": "*processus", "evenement-metier": "evenement", "jonction-et": "passerelle", "jonction-ou": "passerelle",
    "role": "acteur", "acteur": "*acteur", "objet-metier": "donnee", "objet-donnees": "donnee", "artefact": "support",
    "flux-technique": "flux-technique", "application": "application", "collaboration-applicative": "application",
    "service-applicatif": "service-applicatif", "interface-applicative": "point-acces", "interface-technique": "*interface-technique",
    "noeud": "*noeud", "partage-fichiers": "partage-fichiers", "logiciel-systeme": "socle", "equipement": "*equipement",
    "profil-poste": "profil-poste", "reseau": "zone-reseau", "equipement-industriel": "equipement", "installation": "equipement",
    "reseau-distribution": "equipement", "lieu": "site", "projet": "projet", "jalon": "jalon",
}
AUTRES = [
    "plateau", "ecart", "partie-prenante", "moteur", "constat", "objectif", "resultat", "principe", "exigence", "contrainte",
    "signification", "valeur", "service-metier", "fonction-metier", "interaction-metier", "collaboration-metier",
    "interface-metier", "contrat", "representation", "produit", "ressource", "plan-action", "matiere", "traitement-applicatif",
    "interaction-applicative", "evenement-applicatif", "livrable", "autre", "service-technique", "fonction-technique",
    "traitement-technique", "interaction-technique", "evenement-technique", "collaboration-technique", "chemin",
]
FIXE.update({t: "autre" for t in AUTRES})

# Types fixes marqués Infrastructure (✱) : absents du « métier ».
MARQUES = {"flux-technique", "ip-publique", "serveur", "socle", "partage-fichiers", "profil-poste", "zone-reseau", "equipement"}
OT = {"equipement-industriel", "installation", "reseau-distribution"}

# Type fixe → table.
TABLE = {
    "zone": "zones", "quartier": "quartiers", "bloc-fonctionnel": "blocs-fonctionnels", "capacite": "capacites",
    "chaine-valeur": "chaines-valeur", "processus": "processus", "phase": "phases", "etape": "etapes", "evenement": "evenements",
    "passerelle": "passerelles", "acteur": "acteurs", "organisation": "organisations", "donnee": "donnees", "support": "supports",
    "flux": "flux", "flux-technique": "flux-techniques", "application": "applications", "service-applicatif": "services-applicatifs",
    "point-acces": "points-acces", "ip-publique": "ips-publiques", "serveur": "serveurs", "socle": "socles",
    "partage-fichiers": "partages-fichiers", "profil-poste": "profils-poste", "zone-reseau": "zones-reseau",
    "equipement": "equipements", "site": "sites", "projet": "projets", "jalon": "jalons", "autre": "autres",
}

# ------------------------------------------------------------------ §5 colonnes, avec leur source
# (colonne, sens, source) ; source : "p:<clé>" propriété du moteur, "@<nom>" valeur calculée, None : pas de source au lot 0.
COLONNES = {
    "zones": [("ordre", "rang", "p:pos.order"), ("couleur", "#rrggbb", "p:pos.fill")],
    "quartiers": [("zone", "id de la zone", "@parent"), ("ordre", "rang", "p:pos.order"), ("couleur", "#rrggbb", "p:pos.fill")],
    "blocs-fonctionnels": [("quartier", "id du quartier", "@parent"), ("ordre", "rang", "p:pos.order")],
    "capacites": [("parent", "id de la capacité mère", "@parent"), ("niveau", "1 à 3", "p:capability.level"), ("nature", "", "p:capacite.nature")],
    "chaines-valeur": [],
    "processus": [("declencheur", "", None), ("resultat", "", None), ("automatique", "oui, non", "p:processus.automatique")],
    "phases": [("processus", "id du processus", "@parent"), ("ordre", "rang", None)],
    "etapes": [("processus", "id du processus de tête", "@tete"), ("phase", "id de la phase", "@phase"), ("ordre", "rang", None),
               ("automatique", "oui, non", "p:processus.automatique"), ("automatique_libelle", "", "p:processus.automatique.libelle")],
    "evenements": [("processus", "id du processus", "@parent"), ("nature", "début, fin, intermédiaire", "@nature_evenement"), ("declencheur", "", None)],
    "passerelles": [("processus", "id du processus", "@parent"), ("nature", "parallèle, exclusive", "@nature_passerelle")],
    "acteurs": [("nature", "rôle, usager, partenaire", "@nature_acteur"), ("organisation", "id de l'organisation", "@parent")],
    "organisations": [("parent", "id de l'organisation mère", "@parent"), ("niveau", "direction, service, équipe", None)],
    "donnees": [("categorie", "", "p:data.category"), ("classification", "", "p:classification.defaultLevel"),
                ("sensibilite", "", "p:data.sensitivity"), ("personnelles", "oui, non", "p:data.personal"), ("duree_conservation", "", None),
                ("pivot", "", "p:data.pivot"), ("data_owner", "", "p:data.owner"), ("data_steward", "", "p:data.steward")],
    "supports": [("nature", "fichier, base, message", "p:asset.subtype")],
    "flux": [("de", "id de l'application d'origine", "@de"), ("vers", "id de l'application cible", "@vers"), ("nature", "", "p:flow.kind"),
             ("protocole", "", "p:connect.protocol"), ("chiffrement", "", "p:security.encryption"), ("frequence", "", "p:flow.frequency"),
             ("mode", "", "p:flow.mode"), ("ordre", "", "p:flow.order"), ("dependances", "", "p:flow.dependencies")],
    "applications": [("code", "pivot avec le classeur", "p:urbanisation.id"), ("editeur", "", "p:vendor.name"), ("origine", "", "p:asset.origin"),
                     ("criticite", "", None), ("domaine", "IT, OT", "p:app.zone"), ("besoin", "oui, non", None),
                     ("responsable_metier", "", "p:org.owner"), ("responsable_si", "", "p:org.support"), ("support", "", None)],
    "services-applicatifs": [("application", "id de l'application", "@application")],
    "points-acces": [("application", "id de l'application", "@application"), ("adresse", "", "p:adresse"), ("protocole", "", "p:connect.protocol"),
                     ("exposition", "", "p:exposition"), ("pour", "", "p:pour"), ("verifie_le", "date", "p:verifie-le"),
                     ("acces_prive", "publié, à publier, non concerné", "p:acces-prive"), ("acces_prive_solution", "", "p:acces-prive.solution")],
    "sites": [],
    "projets": [("code", "", "p:project.id"), ("statut", "", "p:project.status"), ("nature", "", "p:wp.type"), ("debut", "date", None), ("fin", "date", None)],
    "jalons": [("scenario", "id du scénario", None), ("ordre", "rang", None), ("date", "date", None), ("statut", "", None)],
    "autres": [("couche_source", "couche du moteur", "@couche"), ("infrastructure", "oui, non", "@infra")],
    "flux-techniques": [("etape_technique", "", "p:tech.step"), ("format", "", "p:tech.format"), ("orchestration", "", "p:tech.orchestration"),
                        ("zone", "", "p:tech.zone"), ("compte_service", "", "p:tech.account"), ("supervision", "", "p:tech.monitoring")],
    "ips-publiques": [("adresse", "", "p:adresse-ip")],
    "serveurs": [("nature", "physique, virtuel, conteneur", None), ("environnement", "", None), ("site", "nom du site", "@site"),
                 ("code", "", "p:asset.code"), ("perimetre_run", "", "p:run.perimeter")],
    "socles": [("categorie", "", None), ("editeur", "", "p:vendor.name"), ("produit", "", None), ("version", "", "p:product.version"),
               ("fin_support", "date", None), ("fin_support_source", "", None)],
    "partages-fichiers": [("serveur", "id du serveur", None), ("site", "nom du site", "@site")],
    "profils-poste": [("population", "", None), ("nombre_postes", "entier", None)],
    "zones-reseau": [("vlan", "", "p:vlan.id")],
    "equipements": [("nature", "", None), ("domaine", "IT, OT", "@domaine"), ("site", "nom du site", "@site"), ("code", "", "p:asset.code"), ("sous_type", "", "p:asset.subtype")],
}
# Tables de la 027 dont la source arrive avec un autre lot : publiées vides, avec leur contrat, pour que le format soit entier.
PLUS_TARD = {
    "taches": ([("etape", "id de l'étape", None), ("ordre", "rang", None), ("nature", "contrôle, vérification, saisie, autre", None)], None),
    "attributs": ([("donnee", "", None), ("nature", "", None), ("personnel", "oui, non", None), ("sensibilite", "", None),
                   ("application_source", "", None), ("table_source", "", None), ("champ_source", "", None)], None),
    "notations": ([("application", "", None), ("critere", "", None), ("sous_critere", "", None), ("note", "", None),
                   ("reference", "", None), ("qui", "", None), ("le", "date", None)], "lot 4 (portefeuille)"),
    "decisions": ([("application", "", None), ("verdict", "tolérer, investir, migrer, éliminer", None), ("justification", "", None),
                   ("enjeu_patrimonial", "", None), ("besoin", "", None), ("le", "date", None)], "lot 4 (portefeuille)"),
    "scenarios": ([("projet", "", None), ("hypothese", "", None), ("statut", "", None), ("part_de_scenario", "", None),
                   ("part_de_jalon", "", None)], "lot 5 (trajectoires)"),
    "changements": ([("jalon", "", None), ("action", "créer, modifier, retirer", None), ("cible_objet", "", None), ("cible_relation", "", None),
                     ("remplace_par", "", None), ("propriete", "", None), ("valeur", "", None), ("nom_nouveau", "", None),
                     ("note", "", None)], "lot 5 (trajectoires)"),
    "vues": ([("origine", "générée, draw.io, Archi", None), ("fichier", "", None), ("page", "", None), ("auteur", "", None),
              ("date", "date", None), ("jalon", "", None)], "lot 3 (schémas)"),
    "correspondances": ([("fichier", "", None), ("page", "", None), ("forme", "", None), ("mot", "", None), ("decision", "", None),
                         ("objet", "", None), ("aussi_autre", "", None), ("par", "", None), ("le", "date", None)], None),
}
TABLES_MARQUEES = {TABLE[t] for t in MARQUES}
COLONNES_MARQUEES = {"points-acces": {"acces_prive", "acces_prive_solution", "verifie_le"}}

# Propriétés lues par une colonne, ou de dessin (§1 point 5) : elles ne vont pas dans proprietes-libres.
# PropertyDefinition.DefaultInfrastructure (024 point 3, sans asset.code).
DEFAUT_INFRA = {"vlan.id", "asset.subtype", "product.version", "run.perimeter", "adresse-ip"}
DESSIN = {"processus.icone", "pos.niveau", "pos.order", "pos.fill"}
CONSOMMEES = DESSIN | {"ae.alias", "lifecycle.state", "info.status", "data.role", "processus.taches"} | {
    src[2:] for cols in COLONNES.values() for _, _, src in cols if src and src.startswith("p:")}

COMMUNES_OBJETS = [("id", "identifiant stable"), ("type", "type fixe"), ("nom", "nom"), ("description", "texte"),
                   ("cycle_de_vie", "état de cycle de vie"), ("statut_info", "constaté, à confirmer, à définir"),
                   ("source", "archi, urba, catalogue, drawio, saisie"), ("id_source", "identifiant dans la source"),
                   ("type_source", "type du moteur"), ("date_source", "date de la source, ISO"), ("proprietaire", "qui la tient")]
COMMUNES_RELATIONS = [("id", "identifiant stable"), ("type", "relation fixe"), ("de", "objets.id"), ("vers", "objets.id"),
                      ("statut_info", "constaté, à confirmer, à définir"), ("source", ""), ("id_source", ""),
                      ("type_source", "type de relation du moteur"), ("date_source", "date de la source, ISO")]
TABLES_RELATIONS = {
    "relations-suit": ([("condition", "", None), ("rupture", "oui, non", "p:rupture"), ("rupture_raison", "", "p:rupture.raison"),
                        ("rupture_nature", "", "p:rupture.nature"), ("rupture_de", "", "p:rupture.de"), ("rupture_vers", "", "p:rupture.vers")], "suit"),
    "relations-tient": ([("role", "maître, relais, consommateur", "@role")], "tient"),
    "relations-lit-produit": ([("sens", "lecture, écriture, les deux", "@sens")], "lit-produit"),
    "relations-realise": ([("ordre", "rang", "p:trace.order")], "realise"),
}
CONSOMMEES |= {"rupture", "rupture.raison", "rupture.nature", "rupture.de", "rupture.vers", "trace.order", "flow.kind",
               "connect.protocol", "security.encryption"}


def h(*parts) -> str:
    return "id-" + hashlib.sha256("\x1f".join(str(p) for p in parts).encode()).hexdigest()[:32]


class Modele:
    """L'état du moteur, lu une fois : index, rôles, décomposition."""

    def __init__(self, etat: dict):
        m = etat["Metamodel"]
        self.types = {t["Key"]: t for t in m["ObjectTypes"]}
        self.decomp = {r["Key"] for r in m["RelationshipTypes"] if "decomposition" in (r.get("Roles") or [])}
        self.seq = {r["Key"] for r in m["RelationshipTypes"] if "enchainement" in (r.get("Roles") or [])}
        self.objets = {k: o for k, o in etat["Objects"].items() if not o.get("Archived")}
        self.relations = {k: r for k, r in etat["Relationships"].items() if not r.get("Archived")}
        self.enfants, self.parents = defaultdict(list), defaultdict(list)
        self.entrants, self.sortants = defaultdict(list), defaultdict(list)
        for r in self.relations.values():
            self.sortants[r["SourceId"]].append(r)
            self.entrants[r["TargetId"]].append(r)
            if r["TypeKey"] in self.decomp:
                self.enfants[r["SourceId"]].append(r["TargetId"])
                self.parents[r["TargetId"]].append(r["SourceId"])

    def prop(self, o, cle):
        return next((p.get("Value") for p in o.get("Properties", []) if p["Key"] == cle), None)

    def de_type(self, ids, *types):
        return [i for i in ids if i in self.objets and self.objets[i]["TypeKey"] in types]

    def infra_type(self, key):
        t = self.types.get(key)
        return bool(t) and (t["LayerKey"] == "technique" or "infrastructure" in (t.get("Roles") or []))


def classer(mo: Modele, o) -> str:
    """Type fixe d'un objet du moteur (§2)."""
    t, f = o["TypeKey"], FIXE.get(o["TypeKey"])
    if f is None:
        raise KeyError(f"type du moteur sans ligne de correspondance (027 §2) : {t}")
    if f == "*regroupement":
        niveau = (mo.prop(o, "pos.niveau") or "").strip()
        if niveau == "1":
            return "zone"
        if niveau == "2":
            return "quartier"
        return "zone" if mo.de_type(mo.enfants[o["Id"]], "zone") else "quartier"
    if f == "*processus":
        parents = mo.de_type(mo.parents[o["Id"]], "processus")
        enfants = mo.de_type(mo.enfants[o["Id"]], "processus")
        return "processus" if not parents else ("phase" if enfants else "etape")
    if f == "*acteur":
        decompose = bool(mo.de_type(mo.enfants[o["Id"]], "acteur", "role"))
        possede = any(mo.objets.get(r["TargetId"], {}).get("TypeKey") == "application" for r in mo.sortants[o["Id"]])
        return "organisation" if decompose or possede else "acteur"
    if f == "*interface-technique":
        return "ip-publique" if mo.prop(o, "adresse-ip") else "autre"
    if f == "*noeud":
        return "partage-fichiers" if (mo.prop(o, "asset.subtype") or "").strip().lower() == "partage de fichiers" else "serveur"
    if f == "*equipement":
        return "profil-poste" if (mo.prop(o, "asset.subtype") or "").strip().lower() == "profil de poste" else "equipement"
    return f


def marque(mo: Modele, o, fixe: str) -> bool:
    return fixe in MARQUES or (fixe == "autre" and mo.infra_type(o["TypeKey"]))


# ------------------------------------------------------------------ §4 relations
def relation_fixe_sens(moteur: str, de: str, vers: str) -> tuple:
    """(relation fixe, inversée ?) : le sens d'ArchiMate peut être l'inverse de celui du §4 (application affectée à son
    bloc, donnée associée à son flux) ; on essaie alors l'autre sens, sauf pour un enchaînement, dont le sens compte."""
    t = relation_fixe(moteur, de, vers)
    if t.endswith(":inverse"):
        return t[:-8], True
    if t in ("lien",) and moteur not in ("declenchement", "flux"):
        r = relation_fixe(moteur, vers, de)
        if r != "lien" and not r.endswith(":inverse"):
            return r, True
    return t, False


def relation_fixe(moteur: str, de: str, vers: str) -> str:
    dec = moteur in ("composition", "agregation")
    if dec and (de, vers) in {("zone", "quartier"), ("quartier", "bloc-fonctionnel")}:
        return "contient"
    if dec and (de, vers) in {("capacite", "capacite"), ("organisation", "organisation")}:
        return "se-decompose"
    if dec and (de, vers) in {("processus", "phase"), ("processus", "etape"), ("phase", "etape")}:
        return "se-compose"
    if dec and (de, vers) == ("chaine-valeur", "processus"):
        return "enchaine"
    if moteur in ("composition", "agregation", "affectation") and (de, vers) == ("bloc-fonctionnel", "application"):
        return "range"
    if moteur == "composition" and (de, vers) == ("application", "point-acces"):
        return "a-pour-acces"
    if moteur in ("composition", "realisation") and (de, vers) == ("application", "service-applicatif"):
        return "expose"
    if moteur in ("declenchement", "flux") and (
            (de in ("etape", "evenement", "passerelle") and vers in ("etape", "evenement", "passerelle")) or (de, vers) == ("processus", "processus")):
        return "suit"
    if moteur == "acces" and (de, vers) == ("application", "donnee"):
        return "tient"
    if moteur == "acces" and de in ("etape", "phase", "processus") and vers == "donnee":
        return "lit-produit"
    if moteur == "affectation" and de in ("acteur", "organisation") and vers in ("etape", "processus"):
        return "intervient"
    if moteur == "service" and de in ("application", "service-applicatif") and vers in ("etape", "processus"):
        return "outil"
    if moteur in ("service", "realisation") and de in ("application", "processus") and vers == "capacite":
        return "sert"
    if moteur == "realisation" and (de, vers) == ("flux-technique", "flux"):
        return "realise"
    if moteur == "realisation" and (de, vers) == ("support", "donnee"):
        return "materialise"
    if moteur == "association" and (de, vers) == ("flux", "donnee"):
        return "porte"
    # Lecture ArchiMate (ratifiée par Colbert, 027 §4) : le serveur et le socle « servent » l'application.
    if moteur == "service" and (de, vers) == ("serveur", "application"):
        return "heberge"
    if moteur == "service" and (de, vers) == ("socle", "application"):
        return "repose-sur:inverse"
    if moteur in ("affectation", "realisation", "composition", "agregation"):
        if (de, vers) == ("serveur", "application"):
            return "heberge"
        if (de, vers) == ("serveur", "socle"):
            return "porte-socle"
        if (de, vers) == ("application", "socle"):
            return "repose-sur"
        if (de, vers) == ("partage-fichiers", "support"):
            return "stocke"
    if moteur == "service" and (de, vers) == ("ip-publique", "point-acces"):
        return "utilise-ip"
    if moteur == "affectation" and (de, vers) == ("profil-poste", "application"):
        return "accede"
    # 027 §4, tranché à la recette du lot 0 (07/12).
    if (de, vers) == ("projet", "capacite"):
        return "sert"
    if moteur in ("affectation", "agregation") and de == "site" and vers in ("serveur", "equipement", "partage-fichiers"):
        return "*site"  # pas de relation : la colonne site du serveur ou de l'équipement
    # Hydréane relie la zone réseau par une association : acceptée avec l'agrégation et la composition.
    if moteur in ("agregation", "composition", "association") and de in ("serveur", "equipement") and vers == "zone-reseau":
        return "dans-zone"
    return "lien"


# ------------------------------------------------------------------ construction des lignes
def lignes(etat: dict, dates: dict, masques=frozenset(), forces=None) -> dict:
    """Toutes les tables « tout », en mémoire : {table: (colonnes, lignes, clé, marquée par ligne)}."""
    mo = Modele(etat)
    fixe = {i: (forces or {}).get(i) or classer(mo, o) for i, o in mo.objets.items()}
    # Fusion des données (§2) : un objet de données qui réalise un objet métier devient un autre nom de celui-ci.
    alias_de = {}
    for r in mo.relations.values():
        s, c = mo.objets.get(r["SourceId"]), mo.objets.get(r["TargetId"])
        if r["TypeKey"] == "realisation" and s and c and s["TypeKey"] == "objet-donnees" and c["TypeKey"] == "objet-metier":
            alias_de.setdefault(s["Id"], c["Id"])
    canon = lambda i: alias_de.get(i, i)  # noqa: E731
    # La relation flux devient un objet (§2).
    flux = {i: r for i, r in mo.relations.items() if r["TypeKey"] == "flux" and i not in masques
            and fixe.get(r["SourceId"]) == "application" and fixe.get(r["TargetId"]) == "application"}
    fixe.update({i: "flux" for i in flux})
    infra = {i: marque(mo, mo.objets[i], f) if i in mo.objets else False for i, f in fixe.items()}
    # Site d'un serveur ou d'un équipement (027 §4) : le nom du site qui le contient, le premier dans l'ordre des noms.
    site_de = {}
    for r in sorted(mo.relations.values(), key=lambda r: mo.objets.get(r["SourceId"], {}).get("Name", "")):
        de, vers = r["SourceId"], r["TargetId"]
        if fixe.get(de) and fixe.get(vers) and relation_fixe(r["TypeKey"], fixe[de], fixe[vers]) == "*site":
            site_de.setdefault(vers, mo.objets[de]["Name"])

    definitions = {d["Key"]: d.get("Infrastructure") for d in etat["Metamodel"]["PropertyDefinitions"]}

    def marquee(cle):
        """Marque effective de la 024 : celle posée, sinon le défaut du moteur (PropertyDefinition.DefaultInfrastructure)."""
        posee = definitions.get(cle)
        return posee if posee is not None else cle in DEFAUT_INFRA

    def date(o):
        return dates.get(o.get("Source"), "")

    def p(o, cle):
        v = mo.prop(o, cle)
        return v if v not in ("",) else None

    def calc(nom, o):
        i = o["Id"]
        parents = [canon(x) for x in mo.parents[i] if x in fixe]
        if nom == "parent":
            voulu = {"quartier": "zone", "bloc-fonctionnel": "quartier", "capacite": "capacite", "phase": "processus",
                     "evenement": "processus", "passerelle": "processus", "acteur": "organisation", "organisation": "organisation"}[fixe[i]]
            return next((x for x in sorted(parents) if fixe.get(x) == voulu), None)
        if nom in ("tete", "phase"):
            x, chemin = i, []
            while True:
                ps = sorted(y for y in mo.parents[x] if fixe.get(y) in ("processus", "phase"))
                if not ps:
                    break
                x = ps[0]
                chemin.append(x)
            if nom == "phase":
                return next((y for y in chemin if fixe[y] == "phase"), None)
            return next((y for y in reversed(chemin) if fixe[y] == "processus"), None)
        if nom == "nature_evenement":
            avant = any(r["TypeKey"] in mo.seq for r in mo.entrants[i])
            apres = any(r["TypeKey"] in mo.seq for r in mo.sortants[i])
            return "intermédiaire" if avant and apres else "début" if apres else "fin" if avant else None
        if nom == "nature_passerelle":
            return "parallèle" if o["TypeKey"] == "jonction-et" else "exclusive"
        if nom == "nature_acteur":
            return "rôle" if o["TypeKey"] == "role" else "usager"
        if nom == "application":
            return next((x for x in sorted(parents + [r["SourceId"] for r in mo.entrants[i] if r["TypeKey"] == "composition"])
                         if fixe.get(x) == "application"), None)
        if nom == "couche":
            return mo.types.get(o["TypeKey"], {}).get("LayerKey")
        if nom == "infra":
            return "oui" if infra[i] else "non"
        if nom == "site":
            return site_de.get(i)
        if nom == "domaine":
            return "OT" if o["TypeKey"] in OT else None
        raise KeyError(nom)

    def valeur(src, o):
        if src is None:
            return None
        return p(o, src[2:]) if src.startswith("p:") else calc(src[1:], o)

    out = {}
    objets, par_table, alias, libres = [], defaultdict(list), [], []
    for i, o in mo.objets.items():
        if i in masques:
            continue  # retiré par une saisie, venu d'une autre source (027 §8.4) : masqué, signalé dans les écarts
        if i in alias_de:
            alias.append(([canon(i), o["Name"]], infra[canon(i)]))
            continue
        f = fixe[i]
        objets.append(([i, f, o["Name"], o.get("Documentation"), p(o, "lifecycle.state"), p(o, "info.status"), o.get("Source"),
                        i, o["TypeKey"], date(o), o.get("Owner")], infra[i]))
        t = TABLE[f]
        par_table[t].append(([i] + [valeur(src, o) for _, _, src in COLONNES[t]], infra[i]))
        for a in (p(o, "ae.alias") or "").split(";"):
            if a.strip():
                alias.append(([i, a.strip()], infra[i]))
        for pr in o.get("Properties", []):
            if pr["Key"] not in CONSOMMEES and pr["Key"] not in DESSIN and pr.get("Value") not in (None, ""):
                libres.append(([i, pr["Key"], pr["Value"]], infra[i] or marquee(pr["Key"])))
    for i, r in flux.items():
        objets.append(([i, "flux", r.get("Name") or "", r.get("Documentation"), None, None, r.get("Source"), i, "flux",
                        dates.get(r.get("Source"), ""), None], False))
        par_table["flux"].append(([i] + [r["SourceId"] if src == "@de" else r["TargetId"] if src == "@vers" else valeur(src, r)
                                         for _, _, src in COLONNES["flux"]], False))

    rels, par_rel = [], defaultdict(list)
    for i, r in mo.relations.items():
        if i in flux or i in masques:
            continue
        de, vers = canon(r["SourceId"]), canon(r["TargetId"])
        if de not in fixe or vers not in fixe or de in masques or vers in masques:
            continue
        if de == vers and r["TypeKey"] == "realisation" and r["SourceId"] in alias_de:
            continue  # objet de données fusionné dans son objet métier : la relation est devenue l'autre nom
        t, inverse = relation_fixe_sens(r["TypeKey"], fixe[de], fixe[vers])
        if t == "*site":
            continue  # devenue la colonne site
        if inverse:
            de, vers = vers, de
        m = infra.get(de, False) or infra.get(vers, False)
        rels.append(([i, t, de, vers, p(r, "info.status"), r.get("Source"), i, r["TypeKey"], dates.get(r.get("Source"), "")], m))
        for table, (cols, fixe_rel) in TABLES_RELATIONS.items():
            if t == fixe_rel:
                vals = []
                for _, _, src in cols:
                    if src == "@role":
                        vals.append((p(r, "data.role") or "").lower() or None)
                    elif src == "@sens":
                        vals.append({"read": "lecture", "write": "écriture", "readwrite": "les deux"}.get(r.get("AccessType") or "", None))
                    else:
                        vals.append(valeur(src, r))
                par_rel[table].append(([i] + vals, m))
        for pr in r.get("Properties", []):
            if pr["Key"] not in CONSOMMEES and pr.get("Value") not in (None, ""):
                libres.append(([i, pr["Key"], pr["Value"]], m or marquee(pr["Key"])))

    out["objets"] = (COMMUNES_OBJETS, objets, ["id"])
    out["relations"] = (COMMUNES_RELATIONS, rels, ["id"])
    for t, cols in COLONNES.items():
        out[t] = ([("id", "objets.id")] + [(c, s) for c, s, _ in cols], par_table[t], ["id"])
    for t, (cols, _) in PLUS_TARD.items():
        out[t] = ([("id", "identifiant stable")] + [(c, s) for c, s, _ in cols], [], ["id"])
    # Tâches : une ligne par tâche de l'étape, dans l'ordre (processus.taches, une par ligne).
    taches = []
    for i, o in mo.objets.items():
        if fixe[i] == "etape":
            for rang, tache in enumerate([x.strip() for x in (p(o, "processus.taches") or "").splitlines() if x.strip()], 1):
                taches.append(([h("tache", i, rang), i, rang, None], infra[i]))
                # La tâche est un objet (027 §1.1, §5) : son libellé est dans objets.nom.
                objets.append(([h("tache", i, rang), "tache", tache, None, None, None, o.get("Source"), f"{i}#{rang}",
                                "processus.taches", date(o), None], infra[i]))
    out["taches"] = (out["taches"][0], taches, ["id"])
    # Attributs (catalogue, onglet Attributs) : une ligne par attribut, dans l'ordre de l'onglet. La donnée fusionnée
    # dans un objet métier y porte ses attributs ; l'application source se désigne par son id (nom ou code reconnu).
    apps = defaultdict(set)
    for i, o in mo.objets.items():
        if fixe[i] == "application" and i not in masques:
            for n in (o.get("Name"), p(o, "asset.code")):
                if n:
                    apps[n.strip().casefold()].add(i)
    oui_non = lambda v: {"oui": "oui", "non": "non"}.get((v or "").strip().casefold())  # noqa: E731
    attributs = []
    for d, liste in sorted((etat.get("DataAttributes") or {}).items()):
        if d not in mo.objets or d in masques:
            continue
        donnee = canon(d)
        for rang, a in enumerate(liste, 1):
            source = apps.get((a.get("SourceApplication") or "").strip().casefold(), set())
            objets.append(([h("attribut", d, rang), "attribut", a.get("Name") or "", a.get("Comment"), None, None, "catalogue",
                            f"{d}#{rang}", "attribut", dates.get("catalogue", ""), None], infra[donnee]))
            attributs.append(([h("attribut", d, rang), donnee, a.get("Nature"), oui_non(a.get("Personal")), a.get("Sensitivity"),
                               next(iter(source)) if len(source) == 1 else None, a.get("SourceTable"), a.get("SourceField")], infra[donnee]))
    out["attributs"] = (out["attributs"][0], attributs, ["id"])
    for t, (cols, _) in TABLES_RELATIONS.items():
        out[t] = ([("id", "relations.id")] + [(c, s) for c, s, _ in cols], par_rel[t], ["id"])
    out["autres-noms"] = ([("id", "objets.id"), ("autre_nom", "autre nom retenu")], alias, ["id", "autre_nom"])
    out["proprietes-libres"] = ([("id", "objets.id ou relations.id"), ("cle", "clé de la propriété"), ("valeur", ""),
                                 ("infrastructure", "oui, non")], [(v + ["oui" if m else "non"], m) for v, m in libres], ["id", "cle"])
    return out


SENS = {"objets": "Tout objet, colonnes communes (027 §3).", "relations": "Toute relation, colonnes communes (027 §3, §4).",
        "autres-noms": "Autres noms, et identifiants fusionnés (027 §2).", "proprietes-libres": "Propriétés sans colonne (027 §1 point 4)."}


def ecrire(dossier: Path, nom: str, colonnes, rangees, cle, perimetre: str, origine: str | None = None):
    ecrire_dans(dossier / "tables", dossier / "contrats", nom, colonnes, rangees, cle, perimetre, origine)


def ecrire_dans(tables: Path, contrats: Path, nom: str, colonnes, rangees, cle, perimetre: str, origine: str | None = None):
    noms = [c[0] for c in colonnes]
    rangees = sorted(rangees, key=lambda l: [str(l[noms.index(k)] if l[noms.index(k)] is not None else "") for k in cle])
    tampon = io.StringIO()
    w = csv.writer(tampon, delimiter=";", lineterminator="\n")
    w.writerow(noms)
    w.writerows([["" if v is None else v for v in l] for l in rangees])
    (tables / f"{nom}.csv").write_text("﻿" + tampon.getvalue(), encoding="utf-8", newline="")
    contrat = {"table": nom, "perimetre": perimetre, "version": VERSION_CONTRAT, "sens": SENS.get(nom, ""),
               "format": {"separateur": ";", "encodage": "UTF-8 avec BOM", "fin_de_ligne": "LF", "dates": "ISO 8601",
                          "booleens": "oui, non", "vide": "inconnu", "tri": cle},
               "cle": cle, "colonnes": [{"nom": c, "sens": s} for c, s in colonnes]}
    if origine:
        contrat["a_venir"] = f"source au {origine} : table vide jusque-là"
    (contrats / f"{nom}.json").write_text(json.dumps(contrat, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")


ECARTS = [("regle", "code de la règle"), ("gravite", "erreur, avertissement, information"), ("objet", "objets.id, ou vide"),
          ("detail", "en clair, avec la ligne du fichier de saisie"), ("ligne_a_copier", "la ligne telle que saisie"),
          ("fichier_saisie", "chemin du fichier de saisie")]
QUALITE = [("regle", "code de la règle"), ("gravite", ""), ("nombre", "entier")]


def garde_metier(etat_metier: dict):
    """G3 (026 point 4) : le jeu « métier » se construit sur la projection « métier » du moteur, jamais sur l'état complet.
    Un objet d'infrastructure ou une valeur marquée (024) dans l'état reçu dit que la projection manque : arrêt."""
    mo = Modele(etat_metier)
    posees = {d["Key"]: d.get("Infrastructure") for d in etat_metier["Metamodel"]["PropertyDefinitions"]}
    for o in list(mo.objets.values()) + list(mo.relations.values()):
        if o.get("TypeKey") in mo.types and mo.infra_type(o["TypeKey"]):
            raise KeyError(f"jeu « métier » : l'état reçu contient l'objet d'infrastructure « {o.get('Name')} » : ce n'est pas la projection « métier » du moteur (G3)")
        for pr in o.get("Properties") or []:
            if posees.get(pr["Key"]) is True or (posees.get(pr["Key"]) is None and pr["Key"] in DEFAUT_INFRA):
                raise KeyError(f"jeu « métier » : l'état reçu porte la propriété marquée « {pr['Key']} » : ce n'est pas la projection « métier » du moteur (G3)")


def publier(etat: dict, dates: dict, sortie: Path, masques=frozenset(), ecarts=(), contrats_saisies=None, forces=None, correspondances=(),
            etat_metier: dict | None = None):
    """Écrit publie/tout depuis `etat`, et publie/metier depuis `etat_metier` seul, la projection « métier » du moteur (G3).
    `sortie` doit être vide."""
    if etat_metier is None:
        raise KeyError("jeu « métier » : pas d'état au périmètre « métier » ; il ne se construit jamais depuis l'état complet (G3)")
    garde_metier(etat_metier)
    par_perimetre = {"tout": lignes(etat, dates, masques, forces), "metier": lignes(etat_metier, dates, masques, forces)}
    for tables in par_perimetre.values():
        # Correspondances (027 §5) : les décisions saisies, appliquées par un import. Au « métier », celles d'un objet qu'il garde.
        cols, _, cle = tables["correspondances"]
        tables["correspondances"] = (cols, [([h("corresp", f, p, fo), f, p, fo, mot, dec, obj, aussi, par, le], False)
                                            for f, p, fo, mot, dec, obj, aussi, par, le in correspondances], cle)
    visibles = {d["Key"]: d.get("Infrastructure") for d in etat_metier["Metamodel"]["PropertyDefinitions"]}
    tables_metier = par_perimetre["metier"]
    absents = {v[0] for v, m in tables_metier["objets"][1] if m}
    absents_rel = {v[0] for v, m in tables_metier["relations"][1] if m or v[2] in absents or v[3] in absents}
    gardes = {v[0] for v, m in tables_metier["objets"][1] if not m}
    for perimetre in ("tout", "metier"):
        d = sortie / perimetre
        (d / "tables").mkdir(parents=True)
        (d / "contrats").mkdir()
        for nom, (cols, rangees, cle) in sorted(par_perimetre[perimetre].items()):
            origine = PLUS_TARD.get(nom, (None, None))[1]
            if perimetre == "tout":
                ecrire(d, nom, cols, [v for v, _ in rangees], cle, perimetre, origine)
                continue
            if nom in TABLES_MARQUEES:
                continue
            gardees = []
            for v, m in rangees:
                if m or v[0] in absents or v[0] in absents_rel:
                    continue
                if nom == "correspondances" and v[6] and v[6] not in gardes:
                    continue
                if nom == "relations" and (v[2] in absents or v[3] in absents):
                    continue
                gardees.append(v)
            if nom == "proprietes-libres":
                # 027 §1 point 4 : au « métier », seules les propriétés classées non infrastructure (024, marque false).
                # Jamais classée (null) ou marquée : elle ne passe pas (défaut fermé).
                gardees = [v for v in gardees if visibles.get(v[1]) is False]
            retirees = set(COLONNES_MARQUEES.get(nom, set()))
            if nom in ("autres", "proprietes-libres"):
                retirees.add("infrastructure")
            idx = [k for k, c in enumerate(cols) if c[0] not in retirees]
            cols2 = [cols[k] for k in idx]
            gardees = [[v[k] for k in idx] for v in gardees]
            if nom == "points-acces":
                cols2 = cols2 + [("acces_distance", "par l'accès privé, non accessible à distance ; vide si exposé sur internet (025)")]
                gardees = [v + [None] for v in gardees]
            ecrire(d, nom, cols2, gardees, cle, perimetre, origine)
    # Tables calculées (027 §5) : écarts et qualité. Au « métier », seuls les écarts d'un objet qu'il contient.
    from collections import Counter
    for perimetre in ("tout", "metier"):
        d = sortie / perimetre
        (d / "calcule").mkdir()
        (d / "contrats" / "calcule").mkdir()
        if perimetre == "metier":
            liste = [list(e) for e in ecarts if e[2] and e[2] in gardes]
        else:
            liste = [list(e) for e in ecarts]
        compte = Counter((e[0], e[1]) for e in liste)
        for nom, cols, rangees, cle in (("ecarts", ECARTS, liste, ["fichier_saisie", "regle", "detail"]),
                                        ("qualite", QUALITE, [[r, g, n] for (r, g), n in compte.items()], ["regle", "gravite"])):
            ecrire_dans(d / "calcule", d / "contrats" / "calcule", nom, cols, rangees, cle, perimetre)
    if contrats_saisies:
        (sortie / "tout" / "contrats" / "saisies").mkdir()
        for nom, c in contrats_saisies.items():
            (sortie / "tout" / "contrats" / "saisies" / f"{nom}.json").write_text(json.dumps(c, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
