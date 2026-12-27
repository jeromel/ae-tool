"""1c sur une copie locale Hydréane. Dépendances Python : playwright, openpyxl."""
import csv
import json
from shutil import which
from sys import argv
from openpyxl import load_workbook
from playwright.sync_api import sync_playwright, expect


def verify(page, base):
    url = base + '/referentiel'
    page.goto(url, wait_until='networkidle')
    links = page.locator('a[data-object]')
    search = page.get_by_label('Nom ou valeur de propriété')

    def download(label):
        with page.expect_download() as event:
            page.get_by_role('button', name=label, exact=True).click()
        return event.value.path()

    def compare(expected):
        with download('Exporter en CSV').open(encoding='utf-8-sig', newline='') as stream:
            header, *rows = csv.reader(stream, delimiter=';')
        with download('Exporter en Excel').open('rb') as stream:
            book = load_workbook(stream, read_only=True)
            columns, *values = book.active.values
            book.close()
        assert list(columns) == header
        assert [r[0] for r in rows] == [r[0] for r in values]
        assert len(rows) == len(expected) and {r[0] for r in rows} == expected
        print(len(rows), 'objets vérifiés dans les deux exports')

    all_items = page.request.get(base + '/api/objects?limit=10000').json()['items']
    assert len(all_items) > links.count()
    compare({r['id'] for r in all_items})
    search.fill('factur')
    page.wait_for_url('**/*q=factur*')
    page.wait_for_load_state('networkidle')
    expect(page.get_by_role('button', name='Exporter en CSV')).to_be_enabled()
    ids = set(links.evaluate_all('(links) => links.map(a => a.dataset.object)'))
    assert 1 < len(ids) < 300
    saved = download('Enregistrer le filtre')
    assert json.loads(saved.read_text()) == dict(version=1, q='factur', type='', layer='', status='')
    page.goto(url, wait_until='networkidle')
    expect(search).to_have_value('')

    def reopen(content):
        with page.expect_file_chooser() as picker:
            page.get_by_role('button', name='Ouvrir un filtre').click()
        picker.value.set_files(dict(name='filtre.json', mimeType='application/json', buffer=content))

    reopen(saved.read_bytes())
    expect(search).to_have_value('factur')
    expect(links).to_have_count(len(ids))
    compare(ids)
    reopen(b'{"version":2}')
    expect(page.get_by_role('alert').filter(has_text='incompatible')).to_be_visible()
    expect(search).to_have_value('factur')
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')


if __name__ == '__main__':
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={'width': 1920, 'height': 1080}),
               argv[1].rstrip('/') if len(argv) > 1 else 'http://127.0.0.1:5080')
