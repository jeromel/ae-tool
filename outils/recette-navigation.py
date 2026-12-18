"""Parcours en lecture seule sur le jeu Hydréane chargé dans une instance locale.
Exécuter avec Playwright Python et Chromium. L'instance doit être en mode ouvert.
"""
from shutil import which
from sys import argv
from playwright.sync_api import sync_playwright, expect


def verify(page, base):
    errors = []
    page.on("pageerror", lambda e: errors.append(str(e)))
    page.goto(base + "/")
    menu = page.get_by_role("navigation", name="Navigation principale")
    menu.get_by_text("Tous les objets", exact=True).click()
    page.get_by_label("Type", exact=True).select_option("projet")
    query = page.get_by_label("Nom ou valeur de propriété")
    query.fill("ITSM")
    link = page.locator('[data-object="id-hyd-prj-itsm"]')
    expect(link).to_be_visible()
    page.wait_for_url("**/referentiel?*ITSM*")
    address = page.url
    link.click()
    tabs = page.get_by_role("navigation", name="Projet", exact=True)
    expect(tabs.locator('[aria-current="page"]')).to_have_text("Fiche")
    page.locator(".return-path a").click()
    expect(page).to_have_url(address)
    expect(query).to_have_value("ITSM")
    expect(link).to_be_focused()
    link.click()
    for title in ["Pilotage", "Dossier et impacts", "Architecture par jalon", "Fiche"]:
        tabs.get_by_text(title, exact=True).click()
        expect(tabs.locator('[aria-current="page"]')).to_have_text(title)
    page.get_by_role("link", name="Analyser l'impact", exact=True).click()
    page.get_by_label("Distance").select_option("2")
    page.wait_for_url("**/impact?*distance=2*")
    page.reload()
    expect(page.get_by_label("Distance")).to_have_value("2")
    page.locator(".stat b a").click()
    expect(tabs).to_be_visible()
    menu.get_by_text("Applications", exact=True).click()
    search = page.get_by_label("Filtrer la liste")
    search.fill("ATLAS")
    page.wait_for_url("**/applications?*ATLAS*")
    page.locator("main table td a").first.click()
    page.locator(".return-path a").click()
    expect(search).to_have_value("ATLAS")
    if errors:
        raise RuntimeError(errors)
    print("Navigation vérifiée, filtres, focus, projet, impact et retour à la liste.")


if __name__ == "__main__":
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which("chromium"))
        verify(browser.new_page(viewport={"width": 1920, "height": 1080}),
               argv[1].rstrip("/") if len(argv) > 1 else "http://127.0.0.1:5080")
