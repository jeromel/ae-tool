"""Parcours 4d sur Hydréane fictif. Décider, constater, publier, annuler, puis réimporter sans double ni perte.

Arguments facultatifs : captures PNG de l'aperçu, du constat publié et de la décision du comité.
"""
import json
import sys
import xml.etree.ElementTree as ET
from playwright.sync_api import expect
from recette_locale import ROOT, run

PROJECT = 'id-hyd-prj-itsm'
CSIT = 'id-b20d5caa5f315ca7962cf6ca7722eca0'
NS = 'http://www.opengroup.org/xsd/archimate/3.0/'


def check(page, base, folder, csrf):
    headers = {'X-CSRF-TOKEN': csrf}
    api = lambda method, path, body=None: getattr(page.request, method)(base + '/api' + path, headers=headers, data=body or {}, timeout=60000)
    files = [('archi', 'hydreane-referentiel.xml'), ('urbanisation', 'hydreane-referentiel-urbanisation.xlsx'),
             ('catalogue', 'hydreane-catalogue-donnees-flux.xlsx'), ('trajectoires', 'trajectoires-prj-itsm.json')]
    entries = [dict(nature=n, path=str(ROOT / 'exemples/hydreane' / f), included=True) for n, f in files]
    assert api('put', '/import/tout/sources', entries).ok
    assert api('post', '/import/tout').ok
    state = lambda: json.loads((folder / 'referentiel.json').read_text(encoding='utf-8-sig'))
    active = lambda s: ({k for k, o in s['Objects'].items() if not o['Archived']}, {k for k, r in s['Relationships'].items() if not r['Archived']})
    value = lambda x, key: next((p['Value'] for p in x['Properties'] if p['Key'] == key), None)
    shot = lambda n, target: target.screenshot(path=sys.argv[n]) if len(sys.argv) > n else None
    errors = []
    page.on('pageerror', lambda e: errors.append(str(e)))

    # 1. Une étape retenue : un écart d'objet, un écart de flux, le reste comme prévu.
    before = state()
    page.goto(base + '/projets/' + PROJECT)
    card = lambda name: page.locator('.scenario').filter(has=page.get_by_role('heading', name=name))
    plan = card('S2 ·')
    row = lambda name: plan.get_by_role('row').filter(has=page.get_by_text(name)).first

    def publish(first):
        plan.get_by_role('button', name='Constater et publier').click()
        expect(plan.get_by_role('heading', name="Qu'est-ce qui a vraiment été fait ?")).to_be_focused()
        expect(plan.get_by_role('button', name="Voir l'effet exact")).to_be_disabled()
        assert plan.get_by_role('radio').evaluate_all('all => all.every(x => !x.checked)'), 'Réponse donnée d’avance'
        plan.get_by_label('Réalisé le').fill('2026-05-04')
        vpn = row('Ajout de « VPN site à site »')
        vpn.get_by_label('Autrement').check()
        vpn.get_by_label('Nom', exact=False).first.fill('VPN Novadesk')
        vpn.get_by_label("Motif de l'écart").fill('Nom retenu par l’exploitant')
        flow = row('export des collaborateurs')
        flow.get_by_label('Autrement').check()
        flow.locator('select').first.select_option('HTTPS')
        plan.get_by_role('button', name='Marquer le reste comme prévu').click()
        plan.get_by_role('button', name="Voir l'effet exact").click()
        expect(plan.get_by_text('1 point à corriger avant de publier')).to_be_visible()
        expect(flow.get_by_text("Donnez le motif de l'écart.")).to_be_visible()
        flow.get_by_label("Motif de l'écart").fill('Le fournisseur impose HTTPS')
        plan.get_by_role('button', name="Voir l'effet exact").click()
        expect(plan.get_by_text('10 écritures dans l’existant · 2 corrections à faire dans l’outil d’origine')).to_be_focused()
        assert state()['Objects'] == before['Objects'], 'L’aperçu a écrit'
        if first:
            assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
            shot(1, plan.locator('app-publication-panel').first)
            for width in [768, 390]:
                page.set_viewport_size({'width': width, 'height': 900})
                box = plan.locator('app-publication-panel').first.bounding_box()
                assert box['x'] + box['width'] <= width, f'Constat débordant à {width}'
                fields = plan.locator('app-publication-panel').first.locator('input:visible, select:visible')
                assert fields.evaluate_all(f'all => all.every(x => {{ const b = x.getBoundingClientRect(); return b.left >= 0 && b.right <= {width}; }})'), f'Champ hors écran à {width}'
            page.set_viewport_size({'width': 1920, 'height': 1080})
            # Quitter demande confirmation : refuser garde les réponses.
            asked = []
            page.once('dialog', lambda d: (asked.append(d.message), d.dismiss()))
            plan.get_by_role('button', name='Fermer sans publier').click()
            page.once('dialog', lambda d: (asked.append(d.message), d.dismiss()))
            page.get_by_role('link', name='Projets', exact=True).first.click()
            page.once('dialog', lambda d: (asked.append(d.message), d.dismiss()))
            page.get_by_role('button', name='Se déconnecter').click()
            assert len(asked) == 3 and page.url.endswith(PROJECT), asked
            # Rien n'a bougé : la session répond toujours et l'état projeté n'est pas mémorisé.
            page.once('dialog', lambda d: (asked.append(d.message), d.dismiss()))
            plan.get_by_role('link', name='Voir le SI à cette étape').first.click()
            assert len(asked) == 4 and page.evaluate('Object.values(sessionStorage).every(x => !x.includes("stepId"))'), asked
            assert page.evaluate("fetch('/api/auth/session').then(r => r.json()).then(s => s.authenticated)"), 'session fermée'
            expect(vpn.get_by_label('Autrement')).to_be_checked()
        plan.get_by_role('button', name='Publier dans l’existant').click()
        expect(plan.get_by_role('heading', name='Livrée · réalisée le 04/05/2026')).to_be_visible()

    publish(True)
    after = state()
    vpn = after['Objects']['env-itsm-vpn']
    assert (vpn['Name'], vpn['Source'], vpn['ValidationStatus']) == ('VPN Novadesk', 'saisie', 'Validé')
    assert value(after['Relationships']['chg-itsm-s2-collab'], 'connect.protocol') == 'HTTPS'
    assert value(after['Objects'][CSIT], 'vendor.name') is None, 'Champ tenu par Archi écrit ici'
    expect(plan.get_by_text('Mise à jour attendue')).to_be_visible()
    expect(plan.get_by_text('2 à faire sur 2')).to_be_visible()
    shot(2, plan.locator('app-publication-panel').first)
    print('Écart d’objet et écart de flux publiés, deux corrections laissées à Archi.')

    # 2. Annuler rend l'état d'avant, puis la même publication repasse. Un rejeu est refusé.
    plan.get_by_role('button', name='Annuler la publication').click()
    expect(plan.get_by_role('button', name='Constater et publier')).to_be_visible()
    back = state()
    for part in ['Objects', 'Relationships', 'Scenarios']:
        assert back[part] == before[part], part + ' différent après annulation'
    publish(False)
    again = api('post', '/scenarios/scn-itsm-s2/etapes/etp-itsm-s2-j1/publication', {'on': '2026-05-04', 'lines': [], 'token': 'x'})
    assert again.status == 409, again.status
    history = api('get', '/objects/env-itsm-vpn/history').json()
    assert history[0]['action'] == 'Objet créé' and any(c['after'] == 'VPN Novadesk' for c in history[0]['changes'])
    print('Annulation exacte, seconde publication réussie, rejeu refusé, historique sur la fiche.')

    # 3. J2 : le flux local d'envoi est retiré.
    s3 = card('S3 ·')
    s3.get_by_role('button', name='Constater et publier').click()
    expect(s3.get_by_text('Cette étape devait suivre')).to_be_visible()
    s3.get_by_label('Réalisé le').fill('2026-06-01')
    s3.get_by_role('button', name='Marquer le reste comme prévu').click()
    s3.get_by_role('button', name="Voir l'effet exact").click()
    s3.get_by_role('button', name='Publier dans l’existant').click()
    expect(s3.get_by_role('heading', name='Livrée · réalisée le 01/06/2026')).to_be_visible()
    now = state()['Relationships']
    assert now['chg-itsm-s2-envoi']['Archived'] and not now['chg-itsm-s3-envoi']['Archived']

    # 4. Un scénario proposé : décision du comité, puis flux du catalogue modifié et objet local retiré.
    catalog = next(r for r in now.values() if r['Source'] == 'catalogue' and r['TypeKey'] == 'flux' and not r['Archived'])
    server = api('post', '/objects', {'name': 'SRV-FICTIF-RETRAIT', 'typeKey': 'application'}).json()['id']
    draft = api('post', f'/projects/{PROJECT}/scenarios', {'name': 'Nettoyage fictif'}).json()
    changes = f"/scenarios/{draft['id']}/etapes/{draft['steps'][0]['id']}/changements"
    assert api('post', changes, {'op': 'modification', 'elementId': catalog['Id'], 'set': [{'key': 'connect.protocol', 'value': 'SFTP'}]}).ok
    assert api('post', changes, {'op': 'retrait', 'elementId': server}).ok
    assert api('put', f"/scenarios/{draft['id']}", {'status': 'Proposé'}).ok
    page.reload()
    plan = card('Nettoyage fictif')
    expect(plan.get_by_role('button', name='Constater et publier')).to_have_count(0)
    plan.get_by_role('button', name='Consigner la décision du comité').click()
    plan.get_by_label('Retenu').check()
    plan.get_by_label('Motif').fill('Le flux en clair doit disparaître')
    save = plan.get_by_role('button', name='Enregistrer la décision')
    expect(save).to_be_disabled()
    plan.get_by_label("J'atteste que cette décision").check()
    shot(3, plan.locator('app-verdict-panel'))
    save.click()
    plan.get_by_role('button', name='Constater et publier').click()
    plan.get_by_label('Réalisé le').fill('2026-06-02')
    plan.get_by_role('button', name='Marquer le reste comme prévu').click()
    plan.get_by_role('button', name="Voir l'effet exact").click()
    plan.get_by_role('button', name='Publier dans l’existant').click()
    expect(plan.get_by_role('heading', name='Livrée · réalisée le 02/06/2026')).to_be_visible()
    now = state()
    assert value(now['Relationships'][catalog['Id']], 'connect.protocol') == 'SFTP' and now['Objects'][server]['Archived']
    print('Décision attestée, flux du catalogue modifié et objet local retiré.')

    # Deux fiches de même nom se distinguent, et l'aperçu dit laquelle est reprise. Un flux non prévu garde son explication.
    twins = [api('post', '/objects', {'name': 'Portail fictif', 'typeKey': 'application'}).json()['id'] for _ in range(2)]
    draft = api('post', f'/projects/{PROJECT}/scenarios', {'name': 'Homonymes fictifs'}).json()
    changes = f"/scenarios/{draft['id']}/etapes/{draft['steps'][0]['id']}/changements"
    planned = api('post', f"/scenarios/{draft['id']}/envisages", {'name': 'Portail fictif', 'typeKey': 'application'}).json()['envisioned'][0]['id']
    assert api('post', changes, {'op': 'ajout', 'elementId': planned}).ok
    assert api('post', '/relationships', {'typeKey': 'flux', 'sourceId': twins[0], 'targetId': CSIT}).ok
    assert api('put', f"/scenarios/{draft['id']}", {'status': 'Proposé'}).ok
    token = api('get', f"/scenarios/{draft['id']}/verdict").json()['token']
    assert api('post', f"/scenarios/{draft['id']}/verdict", {'verdict': 'Retenu', 'reason': 'Essai', 'attested': True, 'token': token}).ok
    page.reload()
    plan = card('Homonymes fictifs')
    plan.get_by_role('button', name='Constater et publier').click()
    plan.get_by_label('Réalisé le').fill('2026-06-03')
    plan.get_by_role('button', name='Marquer le reste comme prévu').click()
    plan.get_by_role('button', name='Ajouter un flux non prévu').click()
    for label, text in [('Objet de départ', 'PAIE RH'), ('Objet d\'arrivée', 'MARCHÉS+')]:
        plan.get_by_label(label).fill(text)
        plan.locator('.results button').first.click()
        expect(plan.get_by_role('button', name='Changer').last).to_be_focused()
    plan.get_by_label('Nom du flux').fill('contrôle fictif')
    plan.get_by_label("Pourquoi n'était-il pas prévu").fill('Ajouté par l’exploitant')
    plan.get_by_role('button', name="Voir l'effet exact").click()
    question = plan.get_by_label('Une fiche « Portail fictif » existe déjà')
    expect(question).to_be_visible()
    options = question.locator('option').all_inner_texts()
    assert len(set(options)) == 4, options
    question.select_option('=' + twins[0])
    plan.get_by_role('button', name="Voir l'effet exact").click()
    expect(plan.get_by_text('fiche existante reprise, aucune nouvelle fiche')).to_be_visible()
    plan.get_by_role('button', name='Publier dans l’existant').click()
    expect(plan.get_by_text('Ajouté par l’exploitant')).to_be_visible()
    # Un motif d'un seul mot, présent partout dans l'outil, ne bloque pas l'export de la vue Projet.
    draft = api('post', f'/projects/{PROJECT}/scenarios', {'name': 'Report fictif'}).json()
    step = f"/scenarios/{draft['id']}/etapes/{draft['steps'][0]['id']}"
    change = api('post', step + '/changements', {'op': 'modification', 'elementId': CSIT, 'newName': 'Autre nom'}).json()['steps'][0]['changes'][0]['id']
    assert api('put', f"/scenarios/{draft['id']}", {'status': 'Proposé'}).ok
    token = api('get', f"/scenarios/{draft['id']}/verdict").json()['token']
    assert api('post', f"/scenarios/{draft['id']}/verdict", {'verdict': 'Retenu', 'reason': 'Essai', 'attested': True, 'token': token}).ok
    sheet = {'on': '2026-06-04', 'lines': [{'changeId': change, 'verdict': 'non réalisé', 'reason': 'Serveur'}]}
    sheet['token'] = api('post', step + '/publication/apercu', sheet).json()['token']
    assert api('post', step + '/publication', sheet).ok
    done = api('post', '/apercu/export', {'pointDeVue': 'projet', 'projet': PROJECT})
    assert done.ok, done.text()
    now = state()
    print('Homonymes distingués, fiche reprise annoncée, flux non prévu expliqué.')

    # 5. Réimports : le modèle complété par l'outil, avec l'éditeur saisi dans Archi, puis trajectoires et catalogue.
    counted = active(now)
    exported = page.request.get(base + '/api/export/archimate')
    assert exported.ok
    ET.register_namespace('', NS)
    ET.register_namespace('xsi', 'http://www.w3.org/2001/XMLSchema-instance')
    root = ET.fromstring(exported.body())
    q = lambda name: f'{{{NS}}}{name}'
    names = {d.findtext(q('name')): d.get('identifier') for d in root.iter(q('propertyDefinition'))}
    element = next(e for e in root.iter(q('element')) if e.get('identifier') == CSIT)
    bag = element.find(q('properties'))
    if bag is None:
        bag = ET.SubElement(element, q('properties'))
    for key, text in [('vendor.name', 'Novadesk'), ('contrat', 'CT-2027-014 (Novadesk)')]:
        if key not in names:
            definitions = root.find(q('propertyDefinitions'))
            names[key] = 'propid-recette-' + key.replace('.', '-')
            d = ET.SubElement(definitions, q('propertyDefinition'), identifier=names[key], type='string')
            ET.SubElement(d, q('name')).text = key
        p = ET.SubElement(bag, q('property'), propertyDefinitionRef=names[key])
        ET.SubElement(p, q('value')).text = text
    sent = page.request.post(base + '/api/import/archimate', data=ET.tostring(root, encoding='utf-8'), headers=headers, timeout=60000)
    assert sent.ok, sent.text()
    assert active(state()) == counted, 'Double ou perte au retour d’Archi'
    page.reload()
    plan = card('S2 ·')
    plan.get_by_role('button', name='Voir le constat').click()
    expect(plan.get_by_text('0 à faire sur 2')).to_be_visible()
    expect(plan.get_by_text('Mise à jour attendue')).to_have_count(0)
    keep = [dict(nature=n, path=str(ROOT / 'exemples/hydreane' / f), included=n in ('catalogue', 'trajectoires')) for n, f in files]
    assert api('put', '/import/tout/sources', keep).ok
    assert api('post', '/import/tout').ok
    final = state()
    assert active(final) == counted, 'Double ou perte au retour du catalogue'
    assert final['Scenarios']['scn-itsm-s2']['Steps'][0]['Status'] == 'Livrée', 'Publication défaite par le fichier'

    # Session expirée pendant une saisie : la connexion s'ouvre sans poser une question devenue inutile.
    draft = api('post', f'/projects/{PROJECT}/scenarios', {'name': 'Expiration fictive'}).json()
    assert api('put', f"/scenarios/{draft['id']}", {'status': 'Proposé'}).ok
    page.goto(base + '/projets/' + PROJECT)
    plan = card('Expiration fictive')
    plan.get_by_role('button', name='Consigner la décision du comité').click()
    plan.get_by_label('Retenu').check()
    plan.get_by_label('Motif').fill('Saisie en cours')
    plan.get_by_label('J\'atteste').check()
    questions = []
    page.on('dialog', lambda d: (questions.append(d.message), d.dismiss()))
    page.context.clear_cookies()
    plan.get_by_role('button', name='Enregistrer la décision').click()
    page.wait_for_url('**/connexion')
    assert not questions, questions
    assert not errors, errors
    print('Retours d’Archi, du catalogue et des trajectoires sans double ni perte. Les deux corrections sont portées.')


if __name__ == '__main__':
    run(check, scale=2)
