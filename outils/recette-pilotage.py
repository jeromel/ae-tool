"""Recette facultative hors réseau après npm run build dans frontend.
Nécessite Playwright Python et Chromium (système ou playwright install chromium).
"""
from pathlib import Path
from os import getenv
from shutil import which
from urllib.parse import urlparse

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[1] / "frontend/dist/frontend/browser"


def run(browser):
    page = browser.new_page(viewport={"width": 1440, "height": 1000})
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    user = dict(login="test", role="lecteur", name="Test", readScope="tout")
    vision = [
        ("Goal", "Réduire les délais de facturation"), ("Outcome", "Émettre la facture sous 48 h"),
        ("Stakeholder", "Direction clientèle"), ("Capability", "Facturation des consommations"),
        ("Constraint", "Maintenir le service pendant la bascule"), ("Assessment", "Double saisie des relevés"),
        ("Deliverable", "Connecteur de relève"), ("Gap", "Rapprochement manuel des lots"),
        ("Plateau", "Double exploitation"), ("WorkPackage", "Migration des contrats"),
    ]
    impacts = [("Métier", "Facturer les consommations"), ("Applications", "Portail clientèle"),
               ("Applications", "Gestion des contrats"), ("Données", "Relevé de compteur"),
               ("Applications", "Moteur de facturation"), ("Données", "Facture")]
    study = dict(
        project=dict(retained="Double exploitation puis bascule de la facturation"),
        scenarios=[
            dict(id="1", name="Maintien en l’état", status="Écarté", motif="Ressaisies persistantes"),
            dict(id="2", name="Passerelle temporaire", status="Retenu", role="provisoire",
                 motif="Sécuriser une clôture en parallèle"),
            dict(id="3", name="Intégration directe", status="Retenu", role="cible",
                 motif="Supprimer les doubles saisies"),
        ],
        milestones=[dict(stepId="j1", date="2027-03-01", stepName="Pilote sur un secteur",
                         scenarioName="Passerelle temporaire"),
                    dict(stepId="j2", date="2027-06-01", stepName="Bascule des contrats",
                         scenarioName="Intégration directe")],
        changes=[dict(stepId="j1", sign="+", action="Créer", element="Connecteur de relève"),
                 dict(stepId="j2", sign="−", action="Retirer", element="Fichier intermédiaire")],
        dateIssues=[], attention=[dict(code="A1", message="Vérifier le flux de relève avant le pilote.")])
    responses = {
        "api/auth/session": dict(authenticated=True, mode="local", user=user),
        "api/trajectoires/etats": [],
        "api/projects/P": dict(
            project=dict(name="Modernisation de la facturation", owner="Direction numérique"),
            properties=[dict(label="Statut", value="En étude")],
            documentation="Fiabiliser la transmission des relevés et réduire le délai entre la relève et la première facture. Le pilote porte sur un secteur avant généralisation.",
            vision=[dict(id=str(n), concept=c, name=v) for n, (c, v) in enumerate(vision)],
            impacts=[dict(object=dict(id=str(n), layerLabel=l, name=v),
                          nature="À qualifier" if n in [2, 5] else "Évolution")
                     for n, (l, v) in enumerate(impacts)]),
        "api/projects/P/page": study,
        "api/projects/adherences": dict(
            projects=[dict(id="B", name="Portail des abonnés")],
            pairs=[dict(projectA="B", projectB="P", shared=[dict(name="Portail clientèle")], linked=[])]),
    }
    requests = []

    def respond(route):
        url = urlparse(route.request.url)
        path = url.path.lstrip("/")
        if url.hostname != "localhost":
            return route.abort()
        if path.startswith("api/"):
            requests.append(path)
            return route.fulfill(json=responses.get(path, {}))
        file = (ROOT / ("index.html" if path == "projets/P/pilotage" else path)).resolve()
        if file.is_relative_to(ROOT) and file.is_file():
            return route.fulfill(path=file)
        return route.fulfill(status=404)

    page.route("**/*", respond)
    page.goto("http://localhost/projets/P/pilotage")
    expect(page.get_by_text("67 %", exact=True)).to_be_visible()
    expect(page.get_by_text("Émettre la facture sous 48 h")).to_be_visible()
    page.evaluate("document.fonts.ready")
    if folder := getenv("CAPTURES"):
        page.screenshot(path=Path(folder) / "vision.png", full_page=True)
    page.locator("summary").first.click()
    expect(page.get_by_text("Portail clientèle", exact=True)).to_be_visible()
    page.get_by_text("Choix et calendrier").click()
    expect(page.get_by_text("Bascule des contrats", exact=True)).to_be_visible()
    expect(page.get_by_text("Portail des abonnés", exact=False)).to_be_visible()
    expect(page.get_by_text("Double exploitation", exact=True)).to_be_visible()
    expect(page.get_by_text("Migration des contrats", exact=True)).to_be_visible()
    if folder:
        page.screenshot(path=Path(folder) / "etude.png", full_page=True)
    page.set_viewport_size({"width": 390, "height": 844})
    if page.evaluate("document.documentElement.scrollWidth > 390"):
        raise RuntimeError("Débordement sur téléphone")
    requests.clear()
    user["readScope"] = "metier"
    page.reload()
    expect(page.get_by_text("67 %", exact=True)).to_be_visible()
    expect(page.get_by_text("Choix et calendrier")).to_have_count(0)
    if "api/projects/P/page" in requests or "api/projects/adherences" in requests or errors:
        raise RuntimeError((requests, errors))
    print("Pilotage vérifié sur deux vues et en accès métier.")


if __name__ == "__main__":
    with sync_playwright() as pw:
        run(pw.chromium.launch(executable_path=which("chromium")))
