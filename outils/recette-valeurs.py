"""Contrôle des cellules CSV et Excel après import XML, sur une base temporaire."""
import csv
from io import BytesIO, StringIO
import xml.etree.ElementTree as ET
from openpyxl import load_workbook
from recette_locale import ROOT, run


def check(page, base, folder, csrf):
    root = ET.parse(ROOT / 'exemples/hydreane/hydreane-referentiel.xml').getroot()
    ns = root.tag.split('}')[0] + '}'
    properties = next(p for p in root.iter(ns + 'properties')
                      if any(v.text == 'pilotage' for v in p.iter(ns + 'value')))
    original = next(p for p in properties if p.findtext(ns + 'value') == 'pilotage')
    second = ET.SubElement(properties, original.tag, original.attrib)
    ET.SubElement(second, ns + 'value').text = 'EssaiAuditBeta'
    api = page.request
    assert api.post(base + '/api/import/archimate', data=ET.tostring(root),
                    headers={'X-CSRF-TOKEN': csrf}).ok
    query = '?q=EssaiAuditBeta'
    assert api.get(base + '/api/objects' + query).json()['total'] == 1
    exports = []
    for ext in ('csv', 'xlsx'):
        response = api.get(base + '/api/export/objects.' + ext + query)
        assert response.ok
        if ext == 'csv':
            rows = list(csv.reader(StringIO(response.body().decode('utf-8-sig')), delimiter=';'))
        else:
            rows = list(load_workbook(BytesIO(response.body())).active.values)
        header, row = rows
        first = header[row.index('pilotage')]
        assert header[row.index('EssaiAuditBeta')] == first + ' [2]'
        exports.append((row[0], first))
    assert exports[0] == exports[1]
    print('Même fiche et deux occurrences de la propriété en CSV et Excel.')


if __name__ == '__main__':
    run(check)
