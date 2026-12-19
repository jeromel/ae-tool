"""Recette en lecture seule sur une instance locale ouverte avec les exemples actualisés."""
from os import getenv
from pathlib import Path
from shutil import which
from sys import argv
from playwright.sync_api import expect, sync_playwright


def verify(page, base):
    errors = []
    page.on("pageerror", lambda e: errors.append(str(e)))

    def capture(name):
        if folder := getenv("CAPTURES"):
            page.evaluate("document.fonts.ready")
            page.screenshot(path=Path(folder) / (name + ".png"))

    page.goto(base + "/parcours/id-base-fineo")
    pill = page.locator("g.pill").filter(has_text="TCP 1433")
    expect(pill).to_be_visible()
    pill.click()
    expect(page.locator(".lin-aside")).to_contain_text("Port de destination")
    capture("port-schema")
    page.goto(base + "/flux?question=applications&filtre=Base%20FINEO")
    expect(page.locator("main table")).to_contain_text("TCP 1433")
    capture("ae-flux")
    page.get_by_role("link", name="Base FINEO", exact=True).first.click()
    expect(page.locator("h1")).to_contain_text("Base FINEO")
    expect(page.locator("main")).to_contain_text("TCP 1433")
    capture("ae-port")
    page.get_by_role("button", name="Modifier", exact=True).first.click()
    expect(page.get_by_label("Ports d’écoute", exact=False).first).to_have_value("TCP 1433")
    page.goto(base + "/flux?question=serveurs")
    expect(page.locator("main table")).to_contain_text("VM-FIN-01")
    capture("ae-serveurs")
    page.goto(base + "/projets/id-hyd-prj-itsm/page")
    expect(page.locator("table.changes")).to_contain_text("Flux ·")
    expect(page.locator("table.changes app-element-type svg").first).to_be_visible()
    page.locator("table.changes").scroll_into_view_if_needed()
    capture("ae-changements")
    page.goto(base + "/metamodele/reglages")
    expect(page.get_by_label("Propriété des ports d’écoute", exact=False)).to_have_value("app.listening-ports")
    capture("ae-reglages")
    if errors:
        raise RuntimeError(errors)
    print("Récepteur, saisie, flux serveur, changements typés et réglage vérifiés.")


if __name__ == "__main__":
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which("chromium"))
        verify(browser.new_page(viewport={"width": 1920, "height": 1080}),
               argv[1].rstrip("/") if len(argv) > 1 else "http://127.0.0.1:5080")
