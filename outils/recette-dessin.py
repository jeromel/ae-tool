"""Recette Chromium : composer une vue dans l'outil, la relier, l'aligner, la voir à une étape et l'exporter. Données fictives."""
from pathlib import Path
import re
import sys
import zipfile
import xml.etree.ElementTree as ET
from playwright.sync_api import expect
from recette_locale import ROOT, run

SHOTS = Path(sys.argv[1]) if len(sys.argv) > 1 else None


def check(page, base, folder, csrf):
    headers = {'X-CSRF-TOKEN': csrf}
    api = page.request
    problems = []
    page.on('pageerror', lambda e: problems.append(str(e)))

    def shot(name):
        if SHOTS:
            page.wait_for_timeout(250)
            page.screenshot(path=SHOTS / (name + '.png'))

    def post(path, body):
        r = api.post(base + '/api' + path, headers=headers, data=body)
        assert r.ok, (path, r.status, r.text())
        return r.json()

    xml = ROOT / 'exemples/hydreane/hydreane-referentiel.xml'
    assert api.post(base + '/api/import/archimate', data=xml.read_bytes(), headers=headers).ok
    page.goto(base + '/vues')
    page.get_by_role('button', name='Nouvelle vue').click()
    page.get_by_label('Nom de la nouvelle vue').fill('Atelier fictif')
    page.keyboard.press('Enter')
    page.wait_for_url('**/vues/id-*')
    url = page.url
    view_id = url.rsplit('/', 1)[1]
    panel = page.locator('app-compose-panel')
    expect(panel.get_by_role('heading', name='Composer la vue')).to_be_visible()
    stage = page.locator('app-diagram-view .stage')

    def view():
        return api.get(f'{base}/api/diagrams/{view_id}').json()

    def saved():
        return page.expect_response(lambda r: r.url.endswith('/layout') and r.request.method == 'PUT' and r.ok)

    # EF-60 : déposer un objet connu, par le bouton puis en le glissant.
    search = panel.get_by_label('Chercher un objet à ajouter')
    search.fill('CRM Usagers')
    panel.get_by_role('button', name='Ajouter CRM Usagers').click()
    expect(stage.locator('g.node')).to_have_count(1)
    search.fill('Base FINEO')
    panel.locator('li[draggable]').first.drag_to(stage, target_position={'x': 900, 'y': 500})
    expect(stage.locator('g.node')).to_have_count(2)
    assert all(n['parentId'] is None for n in view()['nodes'])

    # EF-60 : un objet créé dans le dessin entre au référentiel ; un nom déjà pris est signalé avant.
    panel.get_by_text('Créer un objet absent du référentiel').click()
    form = panel.locator('details form')
    form.get_by_label('Nom').fill('fineo')
    expect(form.get_by_role('alert')).to_contain_text('Ce nom existe déjà')
    form.get_by_label('Nom').fill('Portail fictif')
    expect(form.get_by_role('alert')).to_have_count(0)
    app_type = next(o for o in api.get(base + '/api/objects?q=CRM%20Usagers').json()['items'] if o['name'] == 'CRM Usagers')['typeKey']
    form.get_by_label('Type').select_option(app_type)
    form.get_by_role('button', name='Créer et ajouter').click()
    expect(stage.locator('g.node')).to_have_count(3)
    created = api.get(base + '/api/objects?q=Portail%20fictif').json()['items']
    assert len(created) == 1 and created[0]['typeKey'] == app_type

    # EF-62 : seuls les types permis par le métamodèle sont proposés.
    nodes = {n['name']: n for n in view()['nodes']}
    panel.get_by_role('combobox', name='De', exact=True).select_option(nodes['Portail fictif']['id'])
    panel.get_by_role('combobox', name='Vers', exact=True).select_option(nodes['CRM Usagers']['id'])
    choice = panel.get_by_role('combobox', name='Nouvelle relation')
    expect(choice).to_be_visible()
    rules = api.get(f"{base}/api/objects/{created[0]['id']}/allowed-relations").json()['outgoing']
    permitted = {r['typeKey'] for r in rules if r['anyType'] or app_type in r['objectTypes']}
    offered = {v for v in choice.locator('option').evaluate_all('o => o.map(x => x.value)') if v}
    assert offered == permitted and offered, (offered, permitted)
    choice.select_option('flux')
    panel.get_by_label('Nom, facultatif').fill('Demandes fictives')
    panel.get_by_role('button', name='Créer la relation et la tracer').click()
    expect(panel.get_by_text('déjà montrée')).to_be_visible()
    link = next(c for c in view()['connections'] if c['name'] == 'Demandes fictives')
    assert (link['sourceNodeId'], link['targetNodeId']) == (nodes['Portail fictif']['id'], nodes['CRM Usagers']['id'])
    shot('composer')

    # EF-65 : alignement au clavier et à la souris, imbrication, déplacement, organisation automatique.
    def shape(name):
        return stage.get_by_role('button', name='Forme ' + name)
    for name in nodes:
        shape(name).focus()
        page.keyboard.press('Space')
        expect(shape(name)).to_have_attribute('aria-pressed', 'true')
    with saved():
        page.get_by_role('button', name='À gauche', exact=True).click()
    assert len({n['x'] for n in view()['nodes']}) == 1, view()['nodes']
    with saved():
        page.get_by_role('button', name='Annuler le déplacement').click()
    back = {n['name']: (n['x'], n['y']) for n in view()['nodes']}
    assert back == {k: (n['x'], n['y']) for k, n in nodes.items()}, back
    expect(page.get_by_role('button', name='Annuler le déplacement')).to_be_disabled()
    y = {n['name']: n['y'] for n in view()['nodes']}['Base FINEO']
    shape('Base FINEO').focus()
    with saved():
        page.keyboard.press('ArrowDown')
    assert {n['name']: n['y'] for n in view()['nodes']}['Base FINEO'] == y + 10
    box = shape('Base FINEO').bounding_box()
    page.mouse.move(box['x'] + 20, box['y'] + 10)
    page.mouse.down()
    page.mouse.move(box['x'] + 320, box['y'] + 60, steps=5)
    with saved():
        page.mouse.up()
    assert {n['name']: n['x'] for n in view()['nodes']}['Base FINEO'] > nodes['CRM Usagers']['x'] + 100
    expect(shape('CRM Usagers')).to_have_attribute('aria-pressed', 'true')
    stage.click(position={'x': 700, 'y': 60})
    expect(shape('CRM Usagers')).to_have_attribute('aria-pressed', 'false')
    shape('CRM Usagers').click(modifiers=['Shift'])
    expect(shape('CRM Usagers')).to_have_attribute('aria-pressed', 'true')
    shape('CRM Usagers').click(modifiers=['Shift'])
    expect(shape('CRM Usagers')).to_have_attribute('aria-pressed', 'false')
    shape('Portail fictif').click()
    expect(panel.get_by_label('Forme', exact=True)).to_have_value(nodes['Portail fictif']['id'])
    panel.get_by_role('combobox', name='Rangée dans').select_option(nodes['Base FINEO']['id'])
    expect(panel.get_by_text('Forme rangée.')).to_be_visible()
    assert next(n for n in view()['nodes'] if n['name'] == 'Portail fictif')['parentId'] == nodes['Base FINEO']['id']
    shot('imbriquer')
    panel.get_by_role('combobox', name='Rangée dans').select_option('')
    expect(panel.get_by_text('sortie de son cadre')).to_be_visible()
    with saved():
        page.get_by_role('button', name='Organiser automatiquement').click()
    kept = {n['name']: (n['x'], n['y'], n['w'], n['h']) for n in view()['nodes']}
    page.get_by_role('button', name='Terminer').click()
    expect(panel).to_have_count(0)
    page.reload()
    expect(stage.locator('g.node')).to_have_count(3)
    assert {n['name']: (n['x'], n['y'], n['w'], n['h']) for n in view()['nodes']} == kept

    # Dix flèches rapprochées comptent pour dix ; le nom du flux part sous sa pastille.
    page.get_by_role('button', name='Composer').click()
    shape('Base FINEO').focus()
    for _ in range(10):
        page.keyboard.press('ArrowDown')
    page.get_by_role('button', name='Terminer').click()
    expect(panel).to_have_count(0)
    moved = {n['name']: n['y'] for n in view()['nodes']}['Base FINEO']
    assert moved == kept['Base FINEO'][1] + 100, (moved, kept['Base FINEO'])
    page.locator('.stage .pastille').first.click()

    # EF-67 : PNG, SVG et PDF du cadrage, sans appel réseau.
    calls = []
    page.on('request', lambda r: calls.append(r.url) if r.url.startswith('http') else None)
    menu = page.locator('summary').filter(has_text='Réglages avancés')
    files = {}
    for button, name in (('Exporter le cadrage en PNG', 'png'), ('En SVG', 'svg'), ('En PDF (A4)', 'pdf')):
        menu.click()
        with page.expect_download(timeout=8000) as pending:
            page.get_by_role('button', name=button).click()
        menu.click()
        assert pending.value.suggested_filename == 'diagramme.' + name
        files[name] = Path(pending.value.path()).read_bytes()
        if SHOTS:
            pending.value.save_as(SHOTS / ('export.' + name))
    assert not calls, calls
    assert files['png'][:4] == b'\x89PNG' and files['pdf'][:5] == b'%PDF-' and b'/Count 1' in files['pdf']
    svg = ET.fromstring(files['svg'])
    text = ' '.join(''.join(t.itertext()) for t in svg.iter('{http://www.w3.org/2000/svg}text'))
    for word in ('Portail', 'fictif', 'CRM', 'FINEO'):
        assert word in text, text
    raw = files['svg'].decode()
    label = next(t for t in svg.iter('{http://www.w3.org/2000/svg}tspan') if 'Demandes' in (t.text or ''))
    assert float(label.get('y')) > 10, 'nom du flux sur sa pastille'
    assert 'foreignObject' not in raw and '<script' not in raw
    assert not re.search(r'(?:href|src)="http', raw) and 'id-' not in raw, 'adresse ou identifiant interne'

    # Une forme hors du cadrage n'entre dans aucun fichier.
    page.wait_for_function("() => { const n = [...document.querySelectorAll('app-diagram-view g.node')].length; return n === 3 }")
    far = [n for n in view()['nodes'] if n['name'] == 'Base FINEO'][0]
    assert api.put(f'{base}/api/diagrams/{view_id}/layout', headers=headers, data=dict(boxes={far['id']: dict(x=9000, y=9000, w=180, h=60)})).ok
    page.reload()
    expect(stage.locator('g.node')).to_have_count(3)
    page.wait_for_timeout(300)
    menu.click()
    with page.expect_download(timeout=8000) as pending:
        page.get_by_role('button', name='En SVG').click()
    menu.click()
    framed = Path(pending.value.path()).read_text(encoding='utf-8')
    names = ('FINEO' in framed, 'CRM' in framed)
    assert names == (False, True), names
    assert api.put(f'{base}/api/diagrams/{view_id}/layout', headers=headers, data=dict(boxes={far['id']: {k: far[k] for k in 'xywh'}})).ok

    # EF-66 : la même vue à une étape de scénario, avec les ajouts.
    project = post('/objects', dict(typeKey='projet', name='Projet fictif'))['id']
    scenario = post(f'/projects/{project}/scenarios', dict(name='Cible fictive'))
    sid = scenario['id']
    scenario = post(f'/scenarios/{sid}/etapes', dict(name='Étape 1'))
    step = scenario['steps'][0]['id']
    crm, fineo = nodes['CRM Usagers']['elementId'], nodes['Base FINEO']['elementId']
    scenario = post(f'/scenarios/{sid}/envisages', dict(typeKey=app_type, name='Service ajouté'))
    added = scenario['envisioned'][0]['id']
    changes = f'/scenarios/{sid}/etapes/{step}/changements'
    post(changes, dict(op='ajout', target='relation', relation=dict(typeKey='flux', sourceId=crm, targetId=added)))
    post(changes, dict(op='retrait', target='objet', elementId=fineo))
    page.evaluate("([s,e]) => sessionStorage.setItem('ae.etat', JSON.stringify({scenarioId:s, stepId:e, label:'Étape 1'}))", [sid, step])
    page.reload()
    expect(stage.locator('g.node')).to_have_count(4)
    expect(stage.locator('g.node[data-mark="ajouté"]')).to_have_count(1)
    expect(stage.locator('g.node[data-mark="retiré"]')).to_have_count(1)
    expect(page.locator('.legend')).to_contain_text('ajouté à cette étape')
    expect(page.get_by_role('button', name='Composer')).to_have_count(0)
    shot('etape')
    page.locator('summary').filter(has_text='Réglages avancés').click()
    page.get_by_role('button', name='Réorganiser', exact=True).click()
    page.locator('summary').filter(has_text='Réglages avancés').click()
    page.get_by_role('button', name='Organiser automatiquement').click()
    with saved():
        page.get_by_role('button', name='Enregistrer', exact=True).click()
    expect(page.get_by_role('toolbar', name='Réorganiser la vue')).to_have_count(0)
    page.evaluate("sessionStorage.removeItem('ae.etat')")

    # Une vue d'Archi garde son maître ; un lecteur ne compose pas.
    page.goto(base + '/vues/id-hyd-v-itsm')
    expect(stage.locator('g.node').first).to_be_visible()
    expect(page.get_by_role('button', name='Composer')).to_have_count(0)
    user = post('/users', dict(login='lise', name='Lise Test', role='lecteur', readScope='tout'))
    other = page.context.browser.new_context(viewport={'width': 1920, 'height': 1080})
    lise = other.request
    token = lise.get(base + '/api/auth/session').json()['csrfToken']
    assert lise.post(base + '/api/auth/login', headers={'X-CSRF-TOKEN': token}, data=dict(login='lise', password=user['temporaryPassword'])).ok
    token = lise.get(base + '/api/auth/session').json()['csrfToken']
    assert lise.post(base + '/api/auth/password', headers={'X-CSRF-TOKEN': token}, data=dict(current=user['temporaryPassword'], next='Lecture-fictive-2026!')).ok
    reader = other.new_page()
    reader.goto(url)
    expect(reader.locator('app-diagram-view g.node')).to_have_count(3)
    expect(reader.get_by_role('button', name='Composer')).to_have_count(0)
    reader.locator('summary').filter(has_text='Réglages avancés').click()
    with reader.expect_download(timeout=8000) as pending:
        reader.get_by_role('button', name='Exporter le cadrage en PNG').click()
    assert Path(pending.value.path()).read_bytes()[:4] == b'\x89PNG'
    reader.goto(base + '/vues')
    expect(reader.get_by_role('button', name='Nouvelle vue')).to_have_count(0)
    other.close()

    # Paquet autonome au périmètre métier : mêmes exports, sans serveur, sans composition.
    package = api.post(base + '/api/apercu/export', headers=headers, data=dict(pointDeVue='metier'), timeout=90000)
    assert package.ok, package.text()
    (folder / 'vue.zip').write_bytes(package.body())
    with zipfile.ZipFile(folder / 'vue.zip') as archive:
        archive.extractall(folder / 'paquet')
    index = next((folder / 'paquet').rglob('index.html'))
    alone = page.context.browser.new_context(viewport={'width': 1920, 'height': 1080}).new_page()
    network = []
    alone.on('request', lambda r: network.append(r.url) if r.url.startswith('http') else None)
    alone.goto(f'{index.as_uri()}#/vues/{view_id}')
    expect(alone.locator('app-diagram-view g.node').first).to_be_visible()
    expect(alone.get_by_role('button', name='Composer')).to_have_count(0)
    for button, magic in (('Exporter le cadrage en PNG', b'\x89PNG'), ('En SVG', b'<svg'), ('En PDF (A4)', b'%PDF')):
        alone.locator('summary').filter(has_text='Réglages avancés').click()
        with alone.expect_download(timeout=8000) as pending:
            alone.get_by_role('button', name=button).click()
        alone.locator('summary').filter(has_text='Réglages avancés').click()
        assert Path(pending.value.path()).read_bytes()[:4] == magic
    assert not network, network
    alone.context.close()

    # Archiver la vue garde les objets.
    page.goto(url)
    page.get_by_role('button', name='Composer').click()
    panel.get_by_role('button', name='Archiver cette vue…').click()
    panel.get_by_role('button', name='Archiver', exact=True).click()
    page.wait_for_url('**/vues')
    assert api.get(f"{base}/api/objects/{created[0]['id']}").ok
    assert not problems, problems
    print('Vue composée, objets et relations créés, alignement, imbrication, étape de scénario, PNG, SVG, PDF, paquet autonome et droits vérifiés.')


if __name__ == '__main__':
    run(check, 2 if SHOTS else 1)
