"""PNG du cadre courant sur données fictives. Nécessite Chromium, Playwright et Pillow."""
from io import BytesIO
from pathlib import Path
import sys
from PIL import Image, ImageChops, ImageStat
from playwright.sync_api import expect
from recette_locale import ROOT, run


def check(page, base, folder, csrf):
    headers = {'X-CSRF-TOKEN': csrf}
    xml = ROOT / 'exemples/hydreane/hydreane-referentiel.xml'
    assert page.request.post(base + '/api/import/archimate', data=xml.read_bytes(), headers=headers).ok
    page.goto(base + '/vues/id-hyd-v-itsm', wait_until='networkidle')
    stage = page.locator('app-diagram-view .stage > svg')
    expect(stage.locator('g.node').first).to_be_visible()
    page.evaluate('document.fonts.ready')
    menu = page.locator('summary').filter(has_text='Réglages avancés')
    button = page.get_by_role('button', name='Exporter le cadrage en PNG')
    calls = []
    page.on('request', lambda request: calls.append(request.url) if request.url.startswith('http') else None)
    downloads = []
    page.on('download', lambda download: downloads.append(download))

    def capture():
        frame = Image.open(BytesIO(stage.screenshot())).convert('RGB')
        menu.click()
        with page.expect_download(timeout=6000) as pending:
            button.click()
        menu.click()
        item = pending.value
        assert item.suggested_filename == 'diagramme.png'
        image = Image.open(item.path())
        assert image.format == 'PNG' and image.size == frame.size
        assert not any(key in image.info for key in ('Description', 'Comment', 'Title', 'exif'))
        assert not calls, calls
        # Comparer la première carte, textes compris, hors grille et commandes du lecteur.
        origin = stage.bounding_box()
        box = stage.locator('g.node').first.bounding_box()
        x, y = round(box['x'] - origin['x']), round(box['y'] - origin['y'])
        region = (x, y, x + round(box['width']), y + round(box['height']))
        diff = ImageChops.difference(frame.crop(region), image.convert('RGB').crop(region))
        assert max(ImageStat.Stat(diff).mean) < 14, ImageStat.Stat(diff).mean
        return image.convert('RGB')

    first = capture()
    if len(sys.argv) > 1:
        downloads[0].save_as(Path(sys.argv[1]))
    page.get_by_role('button', name='Zoom avant').click()
    second = capture()
    assert ImageChops.difference(first, second).getbbox()
    menu.click()
    # Le parent reste visible, mais cette ligne supplémentaire dépasse entièrement du cadre.
    stage.locator('foreignObject span').first.evaluate("""span => {
        const hidden = span.cloneNode(true);
        hidden.textContent = 'LIGNE-PRIVEE-HORS-CADRE';
        Object.assign(hidden.style, {position:'absolute', top:'-10000px'});
        span.parentElement.append(hidden);
        const clipped = span.cloneNode(true);
        clipped.textContent = 'TEXTE-TRONQUE-PRIVE';
        Object.assign(clipped.style, {position:'absolute', width:'4px', overflow:'hidden'});
        span.parentElement.append(clipped);
    }""")
    with page.expect_download() as vector:
        page.get_by_role('button', name='En SVG', exact=True).click()
    svg = vector.value.path().read_text()
    assert 'LIGNE-PRIVEE-HORS-CADRE' not in svg, 'ligne hors cadre'
    assert 'TEXTE-TRONQUE-PRIVE' not in svg, 'texte tronqué'
    assert 'Supervision' in svg, 'libellé visible absent'
    page.evaluate('() => { HTMLCanvasElement.prototype.toBlob = callback => callback(null) }')
    button.click()
    expect(page.get_by_role('alert').filter(has_text='Image indisponible')).to_be_visible()
    assert len(downloads) == 3 and not calls
    print('PNG local, dimensions, rendu, zoom et échec sans fichier vérifiés.')


if __name__ == '__main__':
    run(check)
