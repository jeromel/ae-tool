"""Parcours 3c sur référentiel temporaire vide. Arguments facultatifs : captures PNG du formulaire puis du diagramme."""
from base64 import b64encode
import sys
from pathlib import Path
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
    key = page.locator('#f-type').input_value()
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
    headers = {'X-CSRF-TOKEN': csrf}
    xml = """<model xmlns="http://www.opengroup.org/xsd/archimate/3.0/" xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" identifier="id-exemple">
      <name>Ventes</name>
      <elements>
        <element identifier="id-ventes" xsi:type="ApplicationComponent"><name>Gestion commerciale</name></element>
        <element identifier="id-historique" xsi:type="SystemSoftware"><name>Historique régional</name></element>
      </elements>
      <relationships><relationship identifier="id-flux" xsi:type="Flow" source="id-ventes" target="id-historique"><name>Ventes</name>
        <properties><property propertyDefinitionRef="prop-port"><value>TCP 15432</value></property></properties>
      </relationship></relationships>
      <propertyDefinitions><propertyDefinition identifier="prop-port" type="string"><name>flow.destination-port</name></propertyDefinition></propertyDefinitions>
      <views><diagrams><view identifier="id-analyse" xsi:type="Diagram"><name>Analyse des ventes</name>
        <node identifier="id-a" x="30" y="40" w="210" h="82" elementRef="id-ventes" xsi:type="Element"/>
        <node identifier="id-b" x="390" y="40" w="210" h="82" elementRef="id-historique" xsi:type="Element"/>
        <connection identifier="id-lien" relationshipRef="id-flux" source="id-a" target="id-b" xsi:type="Relationship"/>
      </view></diagrams></views>
    </model>"""
    assert page.request.post(base + '/api/import/archimate', data=xml.encode(), headers=headers).ok
    assert page.request.put(base + '/api/objects/id-historique', data={'typeKey':key}, headers=headers).ok
    page.goto(base + '/vues/id-analyse')
    page.locator('summary').filter(has_text='Réglages avancés').click()
    rendering = page.get_by_role('combobox', name='Rendu')
    rendering.select_option('types')
    node = page.locator('g.node').filter(has_text='Historique')
    expect(node.locator('polygon.body')).to_be_visible()
    expect(node.locator('path.glyph')).to_have_attribute('d', path)
    page.locator('summary').filter(has_text='Réglages avancés').click()
    expect(page.locator('text.tagtext')).to_contain_text('TCP 15432')
    if len(sys.argv) > 2:
        page.screenshot(path=sys.argv[2])
    page.locator('summary').filter(has_text='Réglages avancés').click()
    rendering.select_option('soigne')
    expect(node.locator('rect.body')).to_be_visible()
    rendering.select_option('exact')
    colors = page.get_by_role('combobox', name='Couleurs')
    colors.select_option('diagramme')
    rendering.select_option('types')
    expect(node.locator('polygon.body')).to_be_visible()
    rendering.select_option('exact')
    expect(colors).to_have_value('diagramme')
    model = page.request.get(base + '/api/metamodel').json()
    item = next(t for t in model['objectTypes'] if t['key'] == key)
    item['visual']['shape'] = 'ellipse'
    item['visual']['fill'] = '#e0edff'
    assert page.request.put(base + '/api/metamodel/object-types/' + key, data=item, headers=headers).ok
    page.reload()
    page.locator('summary').filter(has_text='Réglages avancés').click()
    rendering.select_option('types')
    expect(node.locator('ellipse.body')).to_have_css('fill', 'rgb(224, 237, 255)')
    expect(node.locator('path.glyph')).to_have_attribute('d', path)
    print('Diagramme ArchiMate requalifié et retour au rendu lisible vérifiés.')
    # Même objet, trois représentations distinctes. La source et le type restent intacts.
    page.goto(base + '/objets/id-historique')
    settings = page.locator('details.advanced')
    settings.locator('summary').click()
    shape = settings.get_by_label('Forme de cet élément')
    expect(shape).to_have_value('ellipse')
    with page.expect_response(lambda r: r.request.method == 'PUT' and '/objects/id-historique' in r.url) as saved:
        shape.select_option('hexagone')
    assert saved.value.ok
    expect(settings.get_by_text('Revenir au visuel du type')).to_be_visible()

    drawing = """<mxfile><diagram id="regional" name="Rapport régional"><mxGraphModel><root>
      <mxCell id="0"/><mxCell id="1" parent="0"/>
      <mxCell id="rapport" value="Historique régional" style="rhombus;fillColor=#ffd966;strokeColor=#987100;" vertex="1" parent="1">
        <mxGeometry x="40" y="40" width="220" height="100" as="geometry"/>
      </mxCell></root></mxGraphModel></diagram></mxfile>"""
    payload = dict(name='ventes.drawio', content=b64encode(drawing.encode()).decode(),
                   decisions={'regional/rapport': dict(action='lier', targetId='id-historique', typeKey=key)})
    response = page.request.post(base + '/api/import/drawio', data=payload, headers=headers)
    assert response.ok, response.status
    diagram = page.request.get(base + '/api/diagrams/drawio-regional?visuel=diagramme')
    assert diagram.ok, response.text()
    assert diagram.json()['nodes'][0]['elementId'] == 'id-historique', response.text()
    page.goto(base + '/vues/drawio-regional')
    menu = page.locator('summary').filter(has_text='Réglages avancés')
    menu.click()
    rendering.select_option('exact')
    def capture(file):
        if len(sys.argv) > 3:
            root = Path(sys.argv[3])
            root.mkdir(parents=True, exist_ok=True)
            node.screenshot(path=root / (file + '.png'))

    polygon = node.locator('polygon.body')
    expect(polygon).to_have_css('fill', 'rgb(255, 217, 102)')
    assert len(polygon.get_attribute('points').split()) == 4
    capture('dessin')
    colors.select_option('metamodele')
    expect(polygon).to_have_css("fill", "rgb(224, 237, 255)")
    assert len(polygon.get_attribute("points").split()) == 4
    colors.select_option("diagramme")
    expect(polygon).to_have_css("fill", "rgb(255, 217, 102)")
    rendering.select_option('types')
    expect(polygon).to_have_css('fill', 'rgb(224, 237, 255)')
    assert len(polygon.get_attribute('points').split()) == 6
    capture('individuel')
    expect(node.locator('path.glyph')).to_have_attribute('d', path)
    page.goto(base + '/objets/id-historique')
    settings.locator('summary').click()
    settings.get_by_text('Revenir au visuel du type').click()
    expect(shape).to_have_value('ellipse')
    page.goto(base + '/vues/drawio-regional')
    menu.click()
    rendering.select_option('types')
    expect(node.locator('ellipse.body')).to_have_css('fill', 'rgb(224, 237, 255)')
    capture('type')
    rendering.select_option('exact')
    expect(polygon).to_have_css('fill', 'rgb(255, 217, 102)')
    print('draw.io · losange source, hexagone individuel, retour à l’ellipse du type et dessin original vérifiés.')


if __name__ == '__main__':
    run(check)
