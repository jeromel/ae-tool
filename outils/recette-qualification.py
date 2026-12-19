"""Recette sur une démo Hydréane vierge et jetable. Crée une fiche et une vue."""
from pathlib import Path
from os import getenv
from shutil import which
from sys import argv
from xml.etree import ElementTree

from playwright.sync_api import expect, sync_playwright


root = Path(__file__).resolve().parents[1] / 'exemples' / 'hydreane'


def profile(page):
    panel = page.locator('app-qualification')
    panel.locator('input[type=file]').set_input_files(root / 'qualification.json')
    return panel


def verify(page, base):
    page.goto(base + '/import-drawio')
    page.locator('main input[type=file]').first.set_input_files(root / 'qualification.drawio')
    preview = page.locator("app-bpmn-preview")
    for label in ("Conforme ?", "Oui", "Non", "Facture envoyée"):
        expect(preview).to_contain_text(label)
    if folder := getenv("CAPTURES"):
        page.screenshot(path=Path(folder) / "bpmn.png")
    page.locator('app-qualification summary').click()
    rows = profile(page).locator('tr')
    expect(rows.filter(has_text='Vérifier la facture')).to_contain_text('Comptabilité')
    expect(rows.filter(has_text='VM-FACT-01').locator('button')).to_be_disabled()
    rows.filter(has_text='VM-FACT-ARCHIVE').locator('button').click()
    expect(page.locator('main')).to_contain_text('Création préparée')
    page.get_by_label('Nom de la session').fill('Reprise facturation')
    page.get_by_text('Enregistrer la session', exact=True).click()
    expect(page.get_by_text('Version enregistrée · 1')).to_be_visible()

    def resume():
        page.reload()
        page.get_by_text('Mes sessions de dessin', exact=True).click()
        page.get_by_text('Reprendre Reprise facturation · v1').click()
        expect(page.locator('app-qualification summary')).to_contain_text('3 correspondances')

    resume()
    expect(page.locator('tr[data-key="hyd-qualification/vm-new"] .di-act')).to_have_value('créer')
    page.locator('app-qualification summary').click()
    if folder := getenv('CAPTURES'):
        page.screenshot(path=Path(folder) / 'session-dessin.png')
    page.get_by_text('Les garder en dessin', exact=True).click()
    with page.expect_response('**/api/import/drawio') as response:
        page.get_by_role('button', name='Importer', exact=True).click()
    assert response.value.json()['counts']['Objets']['added'] == 1

    resume()
    expect(page.get_by_text('décision(s) à revoir après réanalyse', exact=False)).to_be_visible()
    expect(page.get_by_role('button', name='Importer', exact=True)).to_be_disabled()
    page.goto(base + '/imports')
    page.locator('app-archi summary').click()
    model = page.get_by_label('Modèle à préqualifier')
    model.set_input_files(root / 'hydreane-referentiel.xml')
    profile(page).locator('tr').filter(has_text='Base FINEO').locator('button').click()
    with page.expect_download() as download:
        page.get_by_text('Télécharger la copie XML').click()
    copy = download.value.path()
    xml = ElementTree.parse(copy)
    values = xml.findall(".//*[@identifier='id-base-fineo']/{*}properties/{*}property/{*}value")
    assert {'base-donnees', 'TCP 1433'} <= {v.text for v in values}
    page.once('dialog', lambda dialog: dialog.accept())
    model.set_input_files(copy)
    hidden = page.get_by_label('Masquer les types déjà marqués')
    hidden.check()
    page.get_by_text('Rechercher et qualifier manuellement').click()
    page.get_by_placeholder('Nom, concept ou identifiant').fill('id-base-fineo')
    target = page.locator('app-archi select[aria-label="Type de Base FINEO"]')
    expect(target).to_have_count(0)
    hidden.uncheck()
    target.select_option('base-donnees')
    page.get_by_role('button', name='Retenir', exact=True).click()
    expect(page.get_by_text('Télécharger la copie XML')).to_be_enabled()


if __name__ == '__main__':
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={'width': 1920, 'height': 1080}), argv[1].rstrip('/'))
        print('Qualification draw.io et Archi vérifiée.')
