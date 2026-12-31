"""Recette Chromium de la disposition d'une vue ArchiMate fictive."""
from playwright.sync_api import expect

from recette_locale import run


XML = """<model xmlns="http://www.opengroup.org/xsd/archimate/3.0/"
    xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" identifier="id-recette">
  <name>Recette disposition</name>
  <elements>
    <element identifier="id-portail" xsi:type="ApplicationComponent"><name>Portail fictif</name></element>
    <element identifier="id-service" xsi:type="ApplicationComponent"><name>Service fictif</name></element>
  </elements>
  <relationships>
    <relationship identifier="id-flux" xsi:type="Flow" source="id-portail" target="id-service">
      <name>Flux fictif</name>
    </relationship>
  </relationships>
  <views><diagrams><view identifier="id-disposition" xsi:type="Diagram">
    <name>Disposition fictive</name>
    <node identifier="id-a" x="30" y="40" w="210" h="100" elementRef="id-portail" xsi:type="Element"/>
    <node identifier="id-b" x="470" y="40" w="210" h="100" elementRef="id-service" xsi:type="Element"/>
    <connection identifier="id-lien" relationshipRef="id-flux" source="id-a" target="id-b" xsi:type="Relationship"/>
  </view></diagrams></views>
</model>"""


def drag(page, locator, dx, dy):
    expect(locator).to_be_in_viewport()
    box = locator.bounding_box()
    x = box['x'] + box['width'] / 2
    y = box['y'] + box['height'] / 2
    page.mouse.move(x, y)
    page.mouse.down()
    page.mouse.move(x + dx, y + dy, steps=5)
    page.mouse.up()


def check(page, base, _folder, csrf):
    imported = page.request.post(base + '/api/import/archimate', data=XML.encode(),
                                 headers={'X-CSRF-TOKEN': csrf})
    assert imported.ok, imported.text()
    diagram_url = base + '/api/diagrams/id-disposition'
    page.goto(base + '/vues/id-disposition')
    drawing = page.get_by_role('img', name='Disposition fictive')
    card = drawing.locator('g.node:has([title="Application : Portail fictif"]) rect.body')
    other = drawing.locator('g.node:has([title="Application : Service fictif"]) rect.body')
    wire = drawing.locator('g.wire.flow:not(.top) > path')
    grips = drawing.locator('rect.grip')
    toolbar = page.get_by_role('toolbar', name='Réorganiser la vue')
    save = toolbar.get_by_role('button', name='Enregistrer', exact=True)
    reset = toolbar.get_by_role('button', name="Revenir à la disposition d'origine")
    attributes = ('x', 'y', 'width', 'height')

    def geometry(shape):
        expect(shape).to_be_visible()
        return tuple(shape.get_attribute(name) for name in attributes)

    def expect_geometry(shape, values):
        for name, value in zip(attributes, values):
            expect(shape).to_have_attribute(name, value)

    def edit():
        settings = page.locator('details.menu')
        if settings.get_attribute('open') is None:
            settings.locator('summary').click()
        settings.get_by_role('button', name='Réorganiser', exact=True).click()
        expect(toolbar).to_be_visible()
        settings.locator('summary').click()
        expect(grips).to_have_count(2)
        expect(save).to_be_disabled()

    def stored_layout():
        response = page.request.get(diagram_url)
        assert response.ok, response.text()
        return response.json().get('layout')

    initial = geometry(card)
    other_initial = geometry(other)
    expect(wire).to_have_count(1)
    initial_wire = wire.get_attribute('d')

    edit()
    expect(reset).to_have_count(0)
    drag(page, card, 90, 75)
    expect(save).to_be_enabled()
    moved = geometry(card)
    assert moved[:2] != initial[:2] and moved[2:] == initial[2:], (initial, moved)
    assert wire.get_attribute('d') != initial_wire

    grip_x = float(moved[0]) + float(moved[2]) - 6
    grip = grips.and_(drawing.locator(f'rect[x="{grip_x:g}"]'))
    drag(page, grip, 70, 55)
    resized = geometry(card)
    assert resized[:2] == moved[:2], (moved, resized)
    assert float(resized[2]) > float(moved[2]) and float(resized[3]) > float(moved[3]), (moved, resized)
    expect_geometry(other, other_initial)
    resized_wire = wire.get_attribute('d')

    toolbar.get_by_role('button', name='Annuler', exact=True).click()
    expect(toolbar).to_have_count(0)
    expect_geometry(card, initial)
    expect(wire).to_have_attribute('d', initial_wire)
    assert stored_layout() is None

    edit()
    drag(page, card, 90, 75)
    expect_geometry(card, moved)
    drag(page, grip, 70, 55)
    expect_geometry(card, resized)
    with page.expect_response(lambda r: r.url == diagram_url + '/layout' and r.request.method == 'PUT') as saved:
        save.click()
    assert saved.value.ok
    expect(toolbar).to_have_count(0)
    page.reload()
    expect_geometry(card, resized)
    expect_geometry(other, other_initial)
    expect(wire).to_have_attribute('d', resized_wire)
    assert stored_layout()['count'] == 1

    edit()
    expect(reset).to_be_visible()
    page.once('dialog', lambda dialog: dialog.accept())
    with page.expect_response(lambda r: r.url == diagram_url + '/layout' and r.request.method == 'DELETE') as reset_done:
        reset.click()
    assert reset_done.value.ok
    expect(toolbar).to_have_count(0)
    expect_geometry(card, initial)
    page.reload()
    expect_geometry(card, initial)
    expect_geometry(other, other_initial)
    expect(wire).to_have_attribute('d', initial_wire)
    assert stored_layout() is None
    print('Déplacement, redimensionnement, annulation, enregistrement, rechargement et retour à l’origine vérifiés.')


if __name__ == '__main__':
    run(check)
