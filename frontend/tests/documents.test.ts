import { test } from 'node:test';
import assert from 'node:assert/strict';
import { isLocal, isWeb, kindOf, parseLinks, proposedLabel, siteOf } from '../src/app/documents-model.ts';

// Même format que DocumentLinks (C#) : « Libellé | adresse », puis « | exporté » quand la case est cochée.
test('liens : une ligne par lien, libellé facultatif, case « exporté »', () => {
  const l = parseLinks('Dossier v3 | https://x.sharepoint.com/sites/a/Dossier%20v3.docx | exporté\nhttps://intranet.local/regle\nContrat | C:\\Contrats\\editeur.pdf');
  assert.deepEqual(l.map((x) => [x.label, x.exported]), [['Dossier v3', true], ['', false], ['Contrat', false]]);
  assert.equal(l[1].address, 'https://intranet.local/regle');
});

test('liens : seuls https et http sont cliquables ; un chemin du poste se copie ; javascript: n\'est ni l\'un ni l\'autre', () => {
  assert.ok(isWeb('https://x.sharepoint.com/a.xlsx') && isWeb('http://intranet/page'));
  assert.ok(!isWeb('javascript:alert(1)') && !isWeb('data:text/html,x') && !isWeb('C:\\a.xlsx'));
  assert.ok(isLocal('C:\\Docs\\a.xlsx') && isLocal('\\\\serveur\\partage\\a.docx') && isLocal('file:///C:/a.pdf'));
  assert.ok(!isLocal('javascript:alert(1)'));
});

test('liens : genre en mots, site déduit, libellé proposé', () => {
  assert.equal(kindOf('https://x.sharepoint.com/sites/a/Plan%20de%20charge.xlsx'), 'Excel');
  assert.equal(kindOf('https://intranet.local/regle'), 'page');
  assert.equal(siteOf('https://hydreane.sharepoint.com/sites/a/b.docx'), 'SharePoint');
  assert.equal(siteOf('https://hydreane-my.sharepoint.com/personal/b.docx'), 'OneDrive');
  assert.equal(siteOf('\\\\srv\\p\\a.docx'), 'fichier du poste');
  assert.equal(proposedLabel('https://x.sharepoint.com/sites/a/Dossier%20d%27architecture_v3.docx'), "Dossier d'architecture v3");
});
