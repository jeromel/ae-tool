"""Recette facultative hors réseau après npm run build dans frontend.
Nécessite Playwright Python et Chromium (système ou playwright install chromium).
"""
from pathlib import Path
from shutil import which
from urllib.parse import parse_qs, urlparse

from playwright.sync_api import expect, sync_playwright

ROOT = Path(__file__).resolve().parents[1] / "frontend/dist/frontend/browser"


def run(browser):
    page = browser.new_page()
    errors = []
    page.on("pageerror", lambda error: errors.append(str(error)))
    user = dict(login="test", role="lecteur", name="Test", readScope="tout")
    rows = [{"direction": "aval", "id": "B", "name": "Résultat B", "typeKey": "other",
             "depth": 1, "layer": "l", "via": "sert", "from": ["A"]}]
    responses = {
        "api/auth/session": dict(authenticated=True, mode="local", user=user),
        "api/metamodel": dict(
            objectTypes=[dict(key="other", layerKey="l", label="Test")],
            layers=[dict(key="l", label="Couche", order=1)],
        ),
        "api/objects/A": dict(brief=dict(id="A", typeKey="other", name="Sujet")),
        "api/analysis/impact/A": rows,
        "api/trajectoires/etats": [],
    }
    depths = []
    fail = False

    def respond(route):
        url = urlparse(route.request.url)
        path = url.path.lstrip("/")
        if url.hostname != "localhost":
            return route.abort()
        if path.startswith("api/"):
            if path == "api/analysis/impact/A":
                depths.append(parse_qs(url.query)["depth"][0])
            if fail and path == "api/analysis/impact/A":
                return route.fulfill(status=500, json={})
            return route.fulfill(json=responses.get(path, {}))
        file = (ROOT / ("index.html" if path == "impact" else path)).resolve()
        if file.is_relative_to(ROOT) and file.is_file():
            return route.fulfill(path=file)
        return route.fulfill(status=404)

    page.route("**/*", respond)
    page.goto("http://localhost/impact?objet=A")
    empty = page.get_by_text("Aucun objet lié visible")
    expect(empty).to_have_count(1)
    expect(page.get_by_text("Résultat B")).to_be_visible()
    page.get_by_label("Distance").select_option("1")
    expect(empty).to_have_text("Aucun objet lié visible dans ce sens jusqu’à 1 relation.")

    expect(page.locator(".card").filter(has=page.get_by_role("heading", name="Ce dont il dépend")).get_by_text("Aucun objet lié visible")).to_have_count(1)
    if depths[-1] != "1":
        raise RuntimeError(depths)

    types = responses["api/metamodel"]["objectTypes"]
    types.extend([dict(key="server", layerKey="l", roles=["infrastructure"]),
                  dict(key="app", layerKey="l", roles=["application"])])
    responses["api/objects/A"]["brief"]["typeKey"] = "server"
    rows.append({**rows[0], "id": "C", "name": "Application C", "typeKey": "app", "depth": 2, "from": ["B"]})
    page.reload()
    expect(page.get_by_text("Aucune application à afficher dans ce tableau")).to_be_visible()
    page.locator("details.others summary").click()
    expect(page.get_by_text("Application C", exact=True)).to_be_visible()
    responses["api/objects/A"]["brief"]["typeKey"] = "other"
    user["readScope"] = "metier"
    rows.clear()
    page.reload()
    expect(empty).to_have_count(2)
    expect(page.get_by_text("Dépendances techniques non affichées")).to_be_visible()

    fail = True
    page.reload()
    retry = page.get_by_role("button", name="Réessayer")
    expect(retry).to_be_visible()
    expect(empty).to_have_count(0)
    expect(page.locator(".stats")).to_have_count(0)
    fail = False
    retry.click()
    expect(empty).to_have_count(2)
    if errors:
        raise RuntimeError(errors)
    print("Impact vérifié en accès complet, métier et après relance.")


if __name__ == "__main__":
    with sync_playwright() as pw:
        run(pw.chromium.launch(executable_path=which("chromium")))
