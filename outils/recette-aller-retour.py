"""Parcours 4c sur Hydréane fictif. Emporter une copie de scénario, la modifier en file:// sans réseau, trier le retour.

Arguments facultatifs : captures PNG de la page hors ligne puis du tri.
"""
import json
import sys
from playwright.sync_api import expect
from recette_locale import ROOT, run

PROJECT = 'id-hyd-prj-itsm'
OUTSIDE = ['2025-Migration de la messagerie', 'scn-migration-messagerie', '2027-09-30', 'CT-2027-014']


def check(page, base, folder, csrf):
    headers = {'X-CSRF-TOKEN': csrf}
    post = lambda path, body=None: page.request.post(base + '/api' + path, headers=headers, data=body or {}, timeout=60000)
    sources = [('archi', 'hydreane-referentiel.xml'), ('urbanisation', 'hydreane-referentiel-urbanisation.xlsx'), ('trajectoires', 'trajectoires-prj-itsm.json')]
    entries = [dict(nature=n, path=str(ROOT / 'exemples/hydreane' / file), included=True) for n, file in sources]
    assert page.request.put(base + '/api/import/tout/sources', data=entries, headers=headers).ok
    assert post('/import/tout').ok
    state = lambda: json.loads((folder / 'referentiel.json').read_text(encoding='utf-8-sig'))
    copies = {}
    for origin in ['scn-itsm-s2', 'scn-itsm-s3']:
        answer = post(f'/scenarios/{origin}/copie')
        assert answer.ok, answer.text()
        copies[origin] = answer.json()
    before = state()

    page.goto(base + '/projets/' + PROJECT)
    card = lambda name: page.locator('.scenario').filter(has=page.get_by_role('heading', name=name, exact=True))

    def take(origin):
        c = card(copies[origin]['name'])
        with page.expect_download() as download:
            c.get_by_role('button', name='Emporter hors ligne').click()
        path = folder / f'{origin}.html'
        download.value.save_as(path)
        password = c.locator('.password').inner_text()
        c.get_by_role('button', name='Modifier', exact=True).click()
        expect(c.locator('.password')).to_have_text(password)
        c.get_by_role('button', name='Terminer').click()
        c.get_by_role('button', name="J'ai noté le mot de passe").click()
        raw = path.read_text(encoding='utf-8')
        for word in OUTSIDE + [copies[origin]['name'], copies[origin]['id'], 'Centre de services', 'Hydréane', 'Responsable test', password]:
            assert word not in raw, 'En clair : ' + word
        return path, password

    offline = page.context.browser.new_context(offline=True, viewport={'width': 1366, 'height': 900}, device_scale_factor=2, accept_downloads=True)
    away = offline.new_page()
    away.set_default_timeout(8000)
    requests, errors = [], []
    away.on('request', lambda r: requests.append(r.url))
    away.on('pageerror', lambda e: errors.append(str(e)))
    away.on('console', lambda m: errors.append(m.text) if m.type == 'error' else None)

    def unlock(path, password):
        away.goto(path.as_uri())
        away.locator('#mdp').fill('mauvais')
        away.get_by_role('button', name='Ouvrir').click()
        expect(away.locator('#etat')).to_contain_text('Mot de passe incorrect')
        # Le mot de passe se retape sans tirets ni majuscules.
        away.locator('#mdp').fill(password.lower().replace('-', ' '))
        away.get_by_role('button', name='Ouvrir').click()
        expect(away.locator('#travail')).to_be_visible()

    shown = lambda: away.evaluate("document.body.innerText + [...document.querySelectorAll('input,textarea')].map(x => x.value).join('\\n')")

    unlock(*take('scn-itsm-s3'))
    for word in OUTSIDE:
        assert word not in shown(), 'Hors périmètre : ' + word
    expect(away.get_by_text("La date dépend d'un autre projet.")).to_be_visible()

    unlock(*take('scn-itsm-s2'))
    assert copies['scn-itsm-s2']['name'] in away.locator('h1').inner_text()
    trap = 'Vu\u200b avec l’équipe\n</script><img src=x onerror=alert(1)>'
    away.get_by_label('Date prévue').first.fill('2027-05-17')
    away.get_by_label('Description').first.fill('Bascule après la clôture comptable')
    away.get_by_label('Note').first.fill(trap)
    expect(away.locator('#bilan')).to_have_text('3 champs modifiés.')
    labels = away.locator('main input:visible, main textarea').evaluate_all("all => all.map(x => x.getAttribute('aria-label')).filter(Boolean)")
    assert len(labels) == len(set(labels)), 'Champs indistincts au lecteur d’écran'
    away.set_viewport_size({'width': 1366, 'height': 700})
    away.locator('#titre').focus()
    for _ in range(len(labels)):
        away.keyboard.press('Tab')
        assert away.evaluate("(() => { const a = document.activeElement, r = a.getBoundingClientRect(), f = document.querySelector('footer');"
                             "return f.contains(a) || r.top < f.getBoundingClientRect().top - 20; })()"), 'Champ masqué par le pied'
    name = away.get_by_label('Nom · ').first
    kept = name.input_value()
    name.fill('')
    expect(name).to_have_attribute('aria-invalid', 'true')
    expect(away.get_by_role('button', name='Enregistrer le fichier de retour')).to_be_disabled()
    name.fill(kept)
    expect(away.locator('#bilan')).to_have_text('3 champs modifiés.')
    away.set_viewport_size({'width': 1366, 'height': 900})
    away.locator('#auteur').fill('Camille Terrain')
    away.evaluate('scrollTo(0, 0)')
    if len(sys.argv) > 1:
        away.screenshot(path=sys.argv[1])
    with away.expect_download() as download:
        away.get_by_role('button', name='Enregistrer le fichier de retour').click()
    back = folder / 'retour.json'
    download.value.save_as(back)
    assert 'Camille' not in back.read_text() and 'clôture' not in back.read_text()
    assert all(u.startswith(('file:', 'blob:')) for u in requests), requests
    assert not errors, errors
    assert away.evaluate('localStorage.length + sessionStorage.length') == 0
    print('Extrait chiffré, limité au scénario, modifié sans réseau. Retour chiffré.')

    copy = copies['scn-itsm-s2']
    step = copy['steps'][0]
    assert page.request.put(f"{base}/api/scenarios/{copy['id']}/etapes/{step['id']}", headers=headers, data={'description': 'Changée au bureau'}).ok
    c = card(copy['name'])
    c.locator('input[type=file]').set_input_files(back)
    table = c.get_by_role('table')
    expect(table.get_by_role('row')).to_have_count(4)
    expect(c.get_by_role('heading', name='1 conflit · 2 applicables')).to_be_visible()
    expect(c.get_by_text('Auteur déclaré, non vérifié : Camille Terrain.')).to_be_visible()
    boxes = table.get_by_role('checkbox')
    assert [boxes.nth(i).is_checked() for i in range(3)] == [False] * 3
    expect(c.get_by_role('button', name='Reprendre 0 ligne')).to_be_disabled()
    boxes.nth(1).check()
    boxes.nth(2).check()
    table.scroll_into_view_if_needed()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    for width in [768, 390]:
        page.set_viewport_size({'width': width, 'height': 900})
        box = c.locator('app-offline-panel').bounding_box()
        assert box['x'] + box['width'] <= width, f'Tri débordant à {width}'
    page.set_viewport_size({'width': 1920, 'height': 1080})
    if len(sys.argv) > 2:
        c.locator('app-offline-panel').screenshot(path=sys.argv[2])
    c.get_by_role('button', name='Reprendre 2 lignes').click()
    expect(c.get_by_text('2 lignes reprises dans le brouillon.')).to_be_visible()
    expect(c.get_by_text('2027-05-17')).to_be_visible()

    after = state()
    assert before['Objects'] == after['Objects'] and before['Relationships'] == after['Relationships']
    for key, scenario in before['Scenarios'].items():
        assert key == copy['id'] or scenario == after['Scenarios'][key], key
    saved = after['Scenarios'][copy['id']]['Steps'][0]
    assert saved['Description'] == 'Changée au bureau' and saved['Date'] == '2027-05-17'
    assert any(x.get('Note') == trap.replace('\u200b', '') for x in saved['Changes'])
    c.locator('input[type=file]').set_input_files(back)
    expect(c.get_by_role('heading', name='1 conflit · 2 déjà fait')).to_be_visible()
    back.write_text(back.read_text().replace('"data":"', '"data":"AAAA'))
    c.locator('input[type=file]').set_input_files(back)
    expect(c.get_by_role('alert')).to_contain_text("n'est pas un retour de ce scénario")
    print('Conflit laissé, deux lignes reprises, existant et autres scénarios identiques, rejeu et fichier altéré vérifiés.')


run(check, 2 if len(sys.argv) > 1 else 1)
