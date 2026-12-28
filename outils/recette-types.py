"""Parcours 3c sur référentiel temporaire vide. Argument facultatif : chemin de capture PNG."""
import sys
from playwright.sync_api import expect
from recette_locale import run


def check(page, base, folder, csrf):
    label = 'Entrepôt analytique'
    name = 'Historique des ventes'
    page.goto(base + '/metamodele/types')
    page.get_by_label('Libellé du nouveau type').fill(label)
    page.get_by_role('group', name='Nouveau type').get_by_role('button', name='Créer').click()
    detail = page.locator('app-type-detail')
    expect(detail.get_by_role('heading', name=label)).to_be_visible()
    detail.get_by_role('combobox', name='Forme').select_option('hexagone')
    detail.get_by_role('button', name='Base de données', exact=True).click()
    create = detail.get_by_role('link', name='Créer un objet de ce type')
    expect(create).to_have_count(0)
    detail.get_by_role('button', name='Enregistrer', exact=True).click()
    expect(create).to_be_visible()
    path = detail.locator('app-type-preview path').get_attribute('d')
    assert path == detail.locator('app-glyph-picker [aria-pressed=true] path').get_attribute('d')
    listing = detail.get_by_role('link', name='Voir les objets de ce type').get_attribute('href')
    create.press('Enter')
    expect(page.locator('#f-type option:checked')).to_have_text(label)
    expect(page.locator('app-object-form app-type-preview polygon')).to_have_count(1)
    expect(page.locator('app-object-form app-type-preview path')).to_have_attribute('d', path)
    page.locator('#f-name').fill(name)
    if len(sys.argv) > 1:
        page.screenshot(path=sys.argv[1])
    page.get_by_role('button', name="Créer l'objet", exact=True).click()
    expect(page.locator('h1', has_text=name).locator('path')).to_have_attribute('d', path)
    page.goto(base + listing)
    expect(page.get_by_label('Type', exact=True).locator('option:checked')).to_have_text(label)
    row = page.get_by_role('row').filter(has_text=name)
    expect(row).to_contain_text(label)
    expect(row.locator('svg path')).to_have_attribute('d', path)
    row.get_by_role('link', name=name).click()
    expect(page.locator('h1', has_text=name).locator('path')).to_have_attribute('d', path)
    print('Type personnalisé, forme, pictogramme, création, liste filtrée et fiche vérifiés.')


if __name__ == '__main__':
    run(check)
