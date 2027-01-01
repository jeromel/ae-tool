"""Contrôle local de l'aperçu et du téléchargement, sans CMDB distante."""
import csv
from playwright.sync_api import expect
from recette_locale import ROOT, run


def check(page, base, folder, csrf):
    headers = {'X-CSRF-TOKEN': csrf}
    xml = ROOT / 'exemples/hydreane/hydreane-referentiel.xml'
    api = page.request
    anonymous = page.context.browser.new_context()
    try:
        denied = anonymous.request.get(base + "/api/sources")
        assert denied.status == 401 and "no-store" in denied.headers["cache-control"]
    finally:
        anonymous.close()
    invalid = api.post(base + "/api/sources/test-export/export-preview", data="{",
                       headers={**headers, "Content-Type": "application/json"})
    assert invalid.status == 400 and "no-store" in invalid.headers["cache-control"]
    assert api.post(base + '/api/import/archimate', data=xml.read_bytes(), headers=headers).ok
    profile = dict(label='CMDB fictive', kind='fichier', sourceIsMaster=False, mapping=dict(
        idField='code', nameField='nom', typeField='categorie',
        types=[dict(sourceValue='Application', typeKey='application')],
        fields=[dict(sourceField='serie', propertyKey='cmdb:serie', label='Série')]))
    assert api.put(base + '/api/sources/test-export', data=profile, headers=headers).ok
    page.set_default_timeout(30000)
    expect.set_options(timeout=30000)
    page.goto(base + '/sources')
    panel = page.locator('app-cmdb-export')
    panel.get_by_role('button', name='Exporter un CSV pour la CMDB').click()
    panel.get_by_label('Profil cible').select_option('test-export')
    panel.get_by_label('Périmètre').select_option('current')
    panel.get_by_role('combobox', name='Projet', exact=True).select_option(label='2027-Outil de gestion des services IT en SaaS')
    expect(panel.locator('.columns input:checked')).to_have_count(1)
    expect(panel.get_by_label('code', exact=True)).to_be_checked()
    panel.get_by_label('nom', exact=True).check()
    panel.get_by_role('button', name='Prévisualiser').click()
    expect(panel.get_by_text('Profil CMDB fictive (test-export)', exact=False)).to_be_visible()
    preview = [row.locator('th,td').all_inner_texts() for row in panel.locator('tr').all()]
    assert len(preview) > 1 and preview[0] == ['code', 'nom']
    with page.expect_download() as download:
        panel.get_by_role('button', name='Télécharger le CSV').click()
    with download.value.path().open(encoding='utf-8-sig', newline='') as stream:
        rows = list(csv.reader(stream, delimiter=';'))
    assert rows[:len(preview)] == preview and all(len(row) == 2 for row in rows)
    print(f'CSV conforme, {len(rows)-1} objets, code et nom uniquement.')


if __name__ == '__main__':
    run(check)
