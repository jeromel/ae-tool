"""Recette P1 sur copie locale jetable Hydréane. Ajoute un scénario et un retour terrain."""
from os import getenv
from pathlib import Path
from shutil import which
from sys import argv
from uuid import uuid4
from urllib.parse import urlparse
from playwright.sync_api import expect, sync_playwright


def verify(p, base):
    errors = []
    p.on('pageerror', lambda e: errors.append(str(e)))
    expect.set_options(timeout=12000)

    def save(name):
        if folder := getenv("CAPTURES"):
            p.evaluate("document.fonts.ready")
            p.screenshot(path=Path(folder) / f"p1-{name}.png")

    def hit(label):
        p.get_by_text(label, exact=True).first.press("Enter")

    def click(label):
        p.get_by_text(label, exact=True).first.click()

    def check(*facts):
        for fact in facts:
            expect(p.locator("body")).to_contain_text(fact)

    def back(label):
        p.go_back()
        check(label)

    def start(profile):
        p.goto(base + "/", wait_until="networkidle")
        p.locator("select").last.select_option(label=profile)

    start("Direction et DSI")
    hit("Tous les objets")
    goal='Continuer à traiter les incidents pendant la migration'
    hit(goal)
    hit("2027-Outil de gestion des services IT en SaaS")
    hit("Objectif et impacts")
    check(goal, "10 tickets tests sur 10 reçus et confirmés", "DSI · Décider de la mise en service")
    save("direction-objectif")
    hit("Choix et calendrier")
    check("01/03/2027","30/09/2027","Fin de la migration")
    save("direction")
    click("Comparer les solutions et leurs motifs (3)")
    check("écarté","retenu provisoire","cible déduite")
    save("direction-options")
    hit('Objectif et impacts')
    check(goal)
    start("Métier")
    hit("Tous les objets")
    hit("Calculer les factures")
    check("Écrit")
    hit("Facture")
    hit("Factures émises")
    check("Est écrit par","Mon Espace Eau","RECOUVR","Ancienne facturation")
    save("metier-source")
    hit("Voir la circulation")
    check("Direction clientèle")
    save("metier-responsable")
    back("Factures émises")
    back("Facture")
    back("Calculer les factures")
    start("RSSI et sécurité")
    click("Quels risques de sécurité examiner ?")
    check("3 applications sont exposées")
    hit("Voir les 63 applications")
    click("DICT Express")
    check("HTTPS · internet · usagers", "astreinte DPT et le RSSI via le centre de services")
    save("rssi-exposition")
    hit("Analyser l'impact")
    proc="Traitement d'une déclaration de travaux"
    check(proc,"Métier (21)")
    save("rssi")
    hit(proc)
    check("Chef de projet travaux")
    save("rssi-processus")
    hit("Chef de projet travaux")
    check("Salarié")
    back(proc)
    back("Métier (21)")
    back("HTTPS · internet · usagers")

    p.goto(base + '/projets/id-hyd-prj-itsm', wait_until="networkidle")
    title = 'Bascule facturation ' + uuid4().hex[:6]
    click("Nouveau scénario")
    p.get_by_label("Nom du scénario", exact=True).fill(title)
    click('Créer')
    s = p.locator('.scenario').filter(has_text=title)
    s.get_by_text("Modifier", exact=True).click()
    s.get_by_text("Dupliquer un serveur").first.click()
    s.locator('app-duplicate-server select').first.select_option(label="VM-FACT-01")
    s.get_by_label('Nom du nouveau serveur').fill('VM-FACT-02')
    s.get_by_text('Prévoir le remplacement').click()
    table = s.get_by_role('table', name="Comparaison des serveurs")
    for server in ("VM-FACT-01", "VM-FACT-02"):
        expect(table).to_contain_text(server + " → VM-FIN-01")
    expect(table.get_by_text("Port de destination · TCP 1433", exact=True)).to_have_count(2)
    expect(table).to_contain_text("ONDINE")
    expect(table).to_contain_text("Non renseigné")
    table.scroll_into_view_if_needed()
    save('exploitation')
    s.get_by_text("Fermer la comparaison").click()
    s.get_by_text("Examiner le retour terrain").click()
    s.get_by_label("Nom constaté").fill("VM-FACT-02B")
    s.get_by_label("Propriété à vérifier").select_option("adresse-ip")
    s.get_by_label("Valeur constatée").fill("192.0.2.9")
    s.get_by_text('Appliquer les écarts au scénario').click()
    expect(s.get_by_label("Nom constaté")).to_have_value("VM-FACT-02B")
    expect(s).to_contain_text("Remplaçant prévu · VM-FACT-02B")
    p.reload(wait_until='networkidle')
    s.get_by_text("Examiner le retour terrain").click()
    panel = s.locator('app-field-return')
    expect(panel).to_contain_text('Nom · VM-FACT-02 → VM-FACT-02B')
    expect(panel).to_contain_text('192.0.2.9')
    panel.scroll_into_view_if_needed()
    save('architecte')
    assert not errors, errors


if __name__ == "__main__":
    if len(argv) != 3 or argv[2] != "--copie-jetable" or urlparse(argv[1]).hostname not in ("127.0.0.1", "localhost"):
        raise SystemExit("Usage : python3 outils/recette-p1.py http://127.0.0.1:5080 --copie-jetable")
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={"width": 1920, "height": 1080}), argv[1].rstrip('/'))
        browser.close()
        print("P1 · cinq parcours vérifiés")
