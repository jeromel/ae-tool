import { test } from 'node:test';
import assert from 'node:assert/strict';
import { align, frames, labels, relationsTo, shapeAt } from '../src/app/features/drawing/model.ts';
import { imagePdf } from '../src/app/image-pdf.ts';

const s = (id: string, x: number, y: number, w = 100, h = 50, parentId: string | null = null) => ({ id, name: id, x, y, w, h, parentId });

test('Aligner déplace les formes choisies et leur contenu, pas les autres', () => {
  const all = [s('a', 0, 0), s('b', 40, 100), s('b1', 50, 110, 20, 20, 'b'), s('c', 90, 200)];
  assert.deepEqual(align(all, new Set(['a', 'b']), 'gauche'), { b: { x: 0, y: 100, w: 100, h: 50 }, b1: { x: 10, y: 110, w: 20, h: 20 } });
  assert.deepEqual(align(all, new Set(['a']), 'gauche'), {});
});

test('Une forme choisie avec son cadre suit le cadre, une seule fois', () => {
  const all = [s('a', 0, 0), s('b', 40, 100), s('b1', 50, 110, 20, 20, 'b')];
  assert.equal(align(all, new Set(['a', 'b', 'b1']), 'gauche')['b1'].x, 10);
});

test('Centrer et répartir : même axe, même espace, extrémités en place', () => {
  assert.equal(align([s('a', 0, 0), s('b', 200, 40, 60, 90)], new Set(['a', 'b']), 'ligne')['b'].y, -20);
  const spread = align([s('a', 0, 0), s('c', 400, 0), s('b', 110, 0)], new Set(['a', 'b', 'c']), 'repartir-x');
  assert.deepEqual(spread, { b: { x: 200, y: 0, w: 100, h: 50 } });
  assert.deepEqual(align([s('a', 0, 0), s('b', 110, 0)], new Set(['a', 'b']), 'repartir-x'), {});
});

test('Déposer vise la plus petite forme ; ranger exclut la forme et son contenu', () => {
  const all = [s('a', 0, 0, 300, 300), s('b', 20, 40, 100, 50, 'a'), s('c', 500, 0)];
  assert.equal(shapeAt(all, 30, 50)?.id, 'b');
  assert.equal(shapeAt(all, 200, 200)?.id, 'a');
  assert.equal(shapeAt(all, 450, 20), null);
  assert.deepEqual(frames(all, 'a').map((f) => f.id), ['c']);
});

test('Seules les relations permises vers ce type sont proposées', () => {
  const rules = [{ typeKey: 'f', label: 'F', anyType: false, objectTypes: ['x'] }, { typeKey: 'g', label: 'G', anyType: true, objectTypes: [] }];
  assert.deepEqual(relationsTo(rules, 'y').map((r) => r.typeKey), ['g']);
  assert.deepEqual([...labels([{ id: '1', name: 'A' }, { id: '2', name: 'A' }]).values()], ['A', 'A (2)']);
});

test('Le PDF porte une page A4 orientée selon le dessin et une table de positions exacte', () => {
  for (const [w, h, box] of [[200, 100, '842 595'], [100, 200, '595 842']] as const) {
    const pdf = imagePdf(new Uint8Array([0xff, 0xd8, 0xff, 0xd9]), w, h);
    const text = Buffer.from(pdf).toString('latin1');
    assert.match(text, new RegExp(`MediaBox\\[0 0 ${box}\\]`));
    const start = Number(/startxref\n(\d+)/.exec(text)![1]);
    assert.equal(text.slice(start, start + 4), 'xref');
    [...text.slice(start).matchAll(/^(\d{10}) 00000 n/gm)].forEach((m, i) => assert.ok(text.slice(Number(m[1])).startsWith(`${i + 1} 0 obj`)));
  }
});
