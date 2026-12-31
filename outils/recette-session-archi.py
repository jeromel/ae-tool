"""Recette sur une démo vide et jetable en mode ouvert. Crée une session et une fiche."""
from pathlib import Path
from shutil import which
from sys import argv
from playwright.sync_api import expect, sync_playwright

root = Path(__file__).resolve().parents[1] / 'exemples' / 'hydreane'


def verify(page, base):
    page.goto(base + '/imports')
    page.locator('app-archi summary').first.click()
    page.get_by_label('Modèle à préqualifier').set_input_files(root / 'hydreane-referentiel.xml')
    panel = page.locator('app-qualification')
    panel.locator('input[type=file]').set_input_files(root / 'qualification.json')
    panel.locator('tr').filter(has_text='Base FINEO').locator('button').click()
    page.get_by_label('Inclure Base FINEO').uncheck()
    for title, key in [('Relations', 'id-flux-base-fineo'), ('Vues', 'id-hyd-v-itsm')]:
        picker = page.locator(f'app-archi-picker[title="{title}"]')
        picker.locator('summary').click()
        picker.get_by_role('searchbox').fill(key)
        picker.locator('label.item input').first.check()
    page.get_by_label('Nom de la session').fill('Facturation')
    page.get_by_text('Enregistrer la session', exact=True).click()
    expect(page.get_by_text('Version enregistrée · 1')).to_be_visible()
    page.reload()
    page.locator('app-archi summary').first.click()
    page.get_by_text('Sessions enregistrées', exact=True).click()
    page.get_by_text('Reprendre Facturation', exact=True).click()
    expect(panel.locator('tr').filter(has_text='Base FINEO')).to_have_count(1)
    expect(page.get_by_label('Inclure Base FINEO')).not_to_be_checked()
    expect(page.get_by_text('Relations · 1 sur', exact=False)).to_be_visible()
    expect(page.get_by_text('Vues · 1 sur', exact=False)).to_be_visible()
    page.get_by_label('Inclure Base FINEO').check()
    page.get_by_text('Enregistrer la session', exact=True).click()
    expect(page.get_by_text('Version enregistrée · 2')).to_be_visible()
    page.get_by_text('Simuler le lot', exact=True).click()
    expect(page.get_by_text('Simulation · 1 ajout(s)')).to_be_visible()
    apply = page.get_by_text('Intégrer le lot validé', exact=True)
    apply.click()
    expect(page.get_by_text('Dernière intégration · 1 ajout(s)')).to_be_visible()
    apply.click()
    expect(page.get_by_text('Dernière intégration · 0 ajout(s), 1 élément(s) inchangé(s), 0 conflit(s), 2 en attente')).to_be_visible()


if __name__ == '__main__':
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={'width': 1920, 'height': 1080}), argv[1].rstrip('/'))
        print('Reprise, simulation, intégration et rejeu vérifiés.')
