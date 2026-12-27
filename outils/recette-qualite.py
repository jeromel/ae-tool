"""Recette 1d sur une instance locale Hydréane avec Playwright et Chromium."""
from shutil import which
from sys import argv
from playwright.sync_api import sync_playwright, expect


def verify(page, base):
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))
    page.goto(base + '/qualite', wait_until='networkidle')
    panel = page.locator('ae-coverage')
    rows = panel.locator('tr.group')
    total = page.request.get(base + '/api/objects?limit=1').json()['total']
    expect(rows.first).to_be_in_viewport()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    assert panel.locator('.matrix').evaluate('el => el.scrollWidth <= el.clientWidth')
    for axis in ['typeLabel', 'owner', 'businessOwner', 'dataOwner']:
        panel.locator('select').first.select_option(axis)
        counts = rows.evaluate_all('rs => rs.map(r => +r.cells[1].innerText)')
        assert sum(counts) == total
        print(axis, len(counts), 'groupes', total, 'fiches')
    panel.locator('select').last.select_option(index=1)
    count = sum(rows.evaluate_all('rs => rs.map(r => +r.cells[1].innerText)'))
    assert 0 < count < total
    rows.first.locator('button').press('Enter')
    link = panel.locator('.detail a').first
    target = link.get_attribute('href')
    link.press('Enter')
    page.wait_for_url('**' + target)
    expect(page.locator('.return-path a')).to_contain_text('Qualité')
    assert not errors, errors


if __name__ == '__main__':
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        verify(browser.new_page(viewport={'width': 1920, 'height': 1080}),
               argv[1].rstrip('/') if len(argv) > 1 else 'http://127.0.0.1:5080')
