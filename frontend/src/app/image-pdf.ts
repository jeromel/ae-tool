/** PDF d'une page A4 qui porte une seule image JPEG, centrée. Écrit à la main : aucune dépendance (décision 006). */
export function imagePdf(jpeg: Uint8Array, width: number, height: number): Uint8Array {
  const [pw, ph] = width >= height ? [842, 595] : [595, 842];
  const margin = 28;
  const scale = Math.min((pw - 2 * margin) / width, (ph - 2 * margin) / height);
  const [w, h] = [width * scale, height * scale];
  const n = (v: number) => v.toFixed(2);
  const draw = `q ${n(w)} 0 0 ${n(h)} ${n((pw - w) / 2)} ${n((ph - h) / 2)} cm /I Do Q`;
  const encoder = new TextEncoder();
  const parts: Uint8Array[] = [];
  const offsets: number[] = [];
  let length = 0;
  const add = (p: string | Uint8Array) => {
    const bytes = typeof p === 'string' ? encoder.encode(p) : p;
    parts.push(bytes);
    length += bytes.length;
  };
  const object = (id: number, ...content: (string | Uint8Array)[]) => {
    offsets[id] = length;
    add(`${id} 0 obj\n`);
    content.forEach(add);
    add('\nendobj\n');
  };
  add('%PDF-1.4\n');
  object(1, '<</Type/Catalog/Pages 2 0 R>>');
  object(2, '<</Type/Pages/Kids[3 0 R]/Count 1>>');
  object(3, `<</Type/Page/Parent 2 0 R/MediaBox[0 0 ${pw} ${ph}]/Resources<</XObject<</I 4 0 R>>>>/Contents 5 0 R>>`);
  object(4, `<</Type/XObject/Subtype/Image/Width ${width}/Height ${height}/ColorSpace/DeviceRGB/BitsPerComponent 8/Filter/DCTDecode/Length ${jpeg.length}>>\nstream\n`, jpeg, '\nendstream');
  object(5, `<</Length ${draw.length}>>\nstream\n${draw}\nendstream`);
  const xref = length;
  add(`xref\n0 6\n0000000000 65535 f \n${offsets.slice(1).map((o) => String(o).padStart(10, '0') + ' 00000 n \n').join('')}trailer\n<</Size 6/Root 1 0 R>>\nstartxref\n${xref}\n%%EOF\n`);
  const out = new Uint8Array(length);
  let at = 0;
  for (const p of parts) { out.set(p, at); at += p.length; }
  return out;
}
