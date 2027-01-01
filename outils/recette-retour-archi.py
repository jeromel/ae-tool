"""Retour d'une seule vue dans le référentiel fictif local, avec classement étranger."""
from xml.etree import ElementTree as ET
from playwright.sync_api import expect
from recette_locale import ROOT, run


def check(page, base, folder, csrf):
    api = page.request
    page.set_default_timeout(60000)
    expect.set_options(timeout=60000)
    xml = ROOT / 'exemples/hydreane/hydreane-referentiel.xml'
    assert api.post(base + '/api/import/archimate', data=xml.read_bytes(),
                    headers={'X-CSRF-TOKEN': csrf}).ok
    export = base + '/api/export/archimate'
    before = ET.fromstring(api.get(export).body())
    one = ET.fromstring(api.get(export + '?diagram=id-hyd-v-itsm').body())
    ns = one.tag.split('}')[0] + '}'
    ET.register_namespace('', ns[1:-1])
    ET.register_namespace('xsi', 'http://www.w3.org/2001/XMLSchema-instance')
    one.find('.//' + ns + 'view/' + ns + 'name').text = 'Vue de retour fictive'
    tree = ET.SubElement(one, ns + 'organizations')
    ET.SubElement(ET.SubElement(tree, ns + 'item'), ns + 'label').text = 'Classement étranger'
    file = folder / 'vue.xml'
    ET.ElementTree(one).write(file, encoding='utf-8')
    page.goto(base + '/imports')
    option = page.get_by_role('checkbox', name='Modèle complet uniquement')
    expect(option).not_to_be_checked()
    upload = page.locator('label').filter(has_text='Choisir le fichier XML').locator('input')
    option.check()
    page.once('dialog', lambda dialog: dialog.dismiss())
    upload.set_input_files(file)
    expect(option).not_to_be_checked()
    with page.expect_response(base + '/api/import/archimate') as response:
        upload.set_input_files(file)
    assert response.value.ok
    after = ET.fromstring(api.get(export).body())
    for tag in ['element', 'relationship', 'view']:
        def identifiers(model):
            return {e.attrib['identifier'] for e in model.iter(ns + tag)}
        assert identifiers(before) and identifiers(before) == identifiers(after), tag
    assert after.find(".//" + ns + "view[@identifier='id-hyd-v-itsm']/" + ns + "name").text == 'Vue de retour fictive'
    assert ET.tostring(before.find(ns + 'organizations')) == ET.tostring(after.find(ns + 'organizations'))
    # Le remplacement volontaire ne vaut que pour le fichier sélectionné.
    label = after.find('.//' + ns + 'organizations//' + ns + 'label')
    label.text = 'Nouveau classement fictif'
    ET.ElementTree(after).write(file, encoding='utf-8')
    option.check()
    page.once('dialog', lambda dialog: dialog.accept())
    with page.expect_response(base + '/api/import/archimate?replaceFolders=true') as accepted:
        upload.set_input_files(file)
    assert accepted.value.ok
    expect(option).not_to_be_checked()
    updated = ET.fromstring(api.get(export).body())
    assert updated.find('.//' + ns + 'organizations//' + ns + 'label').text == label.text
    print('Vue modifiée, identifiants et classement conservés, remplacement explicite vérifié.')


if __name__ == '__main__':
    run(check)
