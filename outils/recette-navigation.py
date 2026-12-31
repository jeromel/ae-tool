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
    page.get_by_label("Je suis").select_option("metier")
    page.get_by_role("link", name="Quelles applications soutiennent").click()
    page.locator("button.domain").first.click()
    drawer = page.get_by_label("Détail de la capacité")
    drawer.get_by_text("Ouvrir la fiche").click()
    page.locator(".return-path a").click()
    expect(drawer).to_be_visible()
    expect(page.locator("button.domain").first).to_have_attribute("aria-pressed", "true")
    menu.get_by_text("Accueil", exact=True).click()
    page.get_by_role("link", name="Où circule une donnée").click()
    page.get_by_label("Filtrer la liste").fill("Factures émises")
    page.get_by_text("Voir la circulation", exact=True).first.click()
    expect(page.locator("app-exchanges .route")).to_have_count(4)
    page.locator("details.exchange-list summary").click()
    page.locator("button.exchange").first.press("Enter")
    expect(page.locator(".canvas")).to_be_focused()
    page.locator("app-exchanges .endpoint a").first.click()
    page.locator(".return-path a").click()
    expect(page.locator("app-exchanges .route")).to_have_count(4)
    page.locator(".return-path a").click()
    expect(page.get_by_label("Filtrer la liste")).to_have_value("Factures émises")
    menu.get_by_text("Accueil", exact=True).click()
    page.get_by_label("Je suis").select_option("securite")
    page.get_by_role("link", name="Quels risques de sécurité").click()
    expect(page.get_by_role("tab", name="Sécurité")).to_have_attribute("aria-selected", "true")
    menu.get_by_text("Projets", exact=True).click()
    page.get_by_role("link", name="2027-Outil de gestion des services IT en SaaS").press("Enter")
    expect(page.get_by_text("4 à vérifier", exact=True).first).to_be_visible()
    page.get_by_role("link", name="Accueil des agences", exact=True).press("Enter")
    expect(page.locator("h1")).to_contain_text("Accueil des agences")
    page.locator(".return-path a").press("Enter")
    page.get_by_role("link", name="Voir les choix et les dates").press("Enter")
    expect(page.get_by_text("Solution provisoire", exact=True)).to_be_visible()
    expect(page.get_by_text("Cible à confirmer", exact=True)).to_be_visible()
    study = page.url
    page.get_by_role("link", name="RSSI · Valider", exact=False).press("Enter")
    expect(page.locator("h1")).to_contain_text("RSSI")
    page.locator(".return-path a").press("Enter")
    expect(page).to_have_url(study)
    expect(page.get_by_text("Cible à confirmer", exact=True)).to_be_visible()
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
    link.press("Enter")
    for title in ["Objectif et impacts", "Choix et calendrier", "Dossier et impacts", "Architecture par jalon", "Fiche"]:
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
