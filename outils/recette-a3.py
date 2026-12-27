"""Parcours en lecture seule sur une instance locale de démonstration Hydréane."""
import re
from pathlib import Path
from os import getenv
from shutil import which
from sys import argv
from playwright.sync_api import sync_playwright, expect


def verify(page, base):
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))
    expect.set_options(timeout=12000)
    page.set_default_timeout(12000)

    def visit(path):
        page.goto(base + path, wait_until='networkidle')
        expect(page.locator('main h1').first).to_be_visible()

    def screen(name, landmark):
        expect(landmark).to_be_in_viewport(ratio=0.95)
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth'), name
        if folder := getenv('CAPTURES'):
            page.screenshot(path=Path(folder) / f'a3-{name}.png')
        print(name, 'visible et sans débordement horizontal')

    def roundtrip(link, label):
        url = page.url
        link.press('Enter')
        back = page.locator('.return-path a')
        expect(back).to_contain_text(label)
        back.press('Enter')
        expect(page).to_have_url(url)
        expect(link).to_be_focused()

    visit('/projets')
    pair = page.locator('button.pair').filter(has_text=re.compile(r'^\s*[1-9]')).first
    expect(pair).to_be_visible()
    pair.press('Enter')
    expect(pair).to_have_attribute('aria-pressed', 'true')
    shared = page.locator('a[data-shared]').first
    screen('projets', shared)
    roundtrip(shared, 'Projets')
    expect(pair).to_have_attribute('aria-pressed', 'true')

    visit('/donnees-personnelles')
    question = page.get_by_role('button', name='Avec données personnelles')
    question.press('Enter')
    expect(question).to_have_attribute('aria-pressed', 'true')
    item = page.locator('a[data-path]').first
    screen('registre', item)
    roundtrip(item, 'Données personnelles et sensibles')
    expect(question).to_have_attribute('aria-pressed', 'true')

    visit('/portefeuille')
    row = page.locator('a[data-object]').first
    name = row.inner_text().strip()
    search = page.get_by_label('Filtrer par nom, domaine ou identifiant')
    search.fill(name)
    expect(page.locator('a[data-object]')).to_have_count(1)
    page.get_by_label('Afficher les critères C1 à C4').check()
    page.locator('th[aria-sort] button').first.press('Enter')
    expect(page.locator('th[aria-sort]').first).to_have_attribute('aria-sort', 'descending')
    rate = page.locator('a[data-assessment]').first
    screen('portefeuille', rate)
    roundtrip(row, 'Portefeuille')
    expect(search).to_have_value(name)
    expect(page.get_by_label('Afficher les critères C1 à C4')).to_be_checked()
    rate.press('Enter')
    expect(page.locator('main h1')).to_contain_text(name)
    screen('notation', page.get_by_text('Ouvrir la fiche de l’application', exact=True))
    page.locator('.return-path a').press('Enter')
    expect(rate).to_be_focused()
    expect(page.locator('th[aria-sort]')).to_have_attribute('aria-sort', 'descending')
    expect(search).to_have_value(name)
    page.get_by_role('button', name='Quadrant d’urbanisation').press('Enter')
    expect(page.get_by_role('button', name='Quadrant d’urbanisation')).to_have_attribute('aria-pressed', 'true')
    screen('quadrant', page.get_by_role('button', name='Tableau', exact=True))
    visit('/journal')
    screen('journal', page.get_by_label('Texte recherché'))
    visit('/infrastructure/acces-a-distance')
    screen('acces', page.get_by_role('button', name='À publier'))
    assert not errors, errors


if __name__ == '__main__':
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={'width': 1920, 'height': 1080}),
               argv[1].rstrip('/') if len(argv) > 1 else 'http://127.0.0.1:5080')
