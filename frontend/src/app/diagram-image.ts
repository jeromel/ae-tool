import nunito from '../../public/polices/nunito-latin-wght-normal.woff2' with { loader: 'dataurl' };
/** Copie locale du dessin déjà projeté. Aucun accès au référentiel, aux panneaux ou aux infobulles. */
const styles = [
  'display',
  'visibility',
  'opacity',
  'color',
  'fill',
  'fill-opacity',
  'stroke',
  'stroke-opacity',
  'stroke-width',
  'stroke-dasharray',
  'stroke-linecap',
  'stroke-linejoin',
  'vector-effect',
  'paint-order',
  'text-anchor',
  'dominant-baseline',
  'font-size',
  'font-weight',
  'font-style',
  'font-family',
  'line-height',
  'letter-spacing',
  'text-align',
  'white-space',
  'text-overflow',
  'overflow',
  'flex-direction',
  'align-items',
  'justify-content',
  'max-width',
];
const tags = new Set([
  'svg',
  'defs',
  'marker',
  'path',
  'g',
  'rect',
  'circle',
  'ellipse',
  'polygon',
  'line',
  'text',
  'foreignObject',
  'div',
  'span',
]);
const attributes = new Set([
  'x',
  'y',
  'x1',
  'y1',
  'x2',
  'y2',
  'width',
  'height',
  'viewBox',
  'transform',
  'cx',
  'cy',
  'r',
  'rx',
  'ry',
  'points',
  'd',
  'refX',
  'refY',
  'markerWidth',
  'markerHeight',
  'markerUnits',
  'orient',
]);

function copy(source: Element): Element {
  const target = document.createElementNS(source.namespaceURI, source.localName) as
    SVGElement | HTMLElement;
  for (const { name, value } of Array.from(source.attributes)) {
    if (
      attributes.has(name) ||
      (name === 'id' && /^m-[a-z-]+$/.test(value)) ||
      (/^marker-(start|end)$/.test(name) && /^url\(#m-[a-z-]+\)$/.test(value))
    )
      target.setAttribute(name, value);
  }
  const css = getComputedStyle(source);
  for (const key of styles) {
    const value = css.getPropertyValue(key);
    if (value && !/url\s*\(/i.test(value)) target.style.setProperty(key, value);
  }
  if (source.localName === 'div') target.style.height = '100%';
  if (source.localName === 'span' || source.localName === 'text')
    target.textContent = source.textContent;
  else
    for (const child of Array.from(source.children)) {
      if (tags.has(child.localName)) target.append(copy(child));
    }
  return target;
}

export async function diagramPng(stage: HTMLElement): Promise<Blob> {
  const svg = stage.querySelector<SVGSVGElement>(':scope > svg');
  if (!svg || !stage.isConnected) throw new Error('Dessin indisponible');
  const width = svg.clientWidth;
  const height = svg.clientHeight;
  if (!width || !height || width > 8192 || height > 8192 || width * height > 16000000)
    throw new Error('Dimensions non prises en charge');
  const snapshot = copy(svg);
  // Le SVG isolé ne partage pas les polices chargées par la page.
  const font = document.createElementNS(svg.namespaceURI, "style");
  font.textContent = `@font-face{font-family:Nunito;font-weight:200 1000;src:url("${nunito}") format("woff2")}`;
  snapshot.prepend(font);
  snapshot.setAttribute('width', String(width));
  snapshot.setAttribute('height', String(height));
  const background = getComputedStyle(stage).backgroundColor;
  const img = new Image();
  const canvas = document.createElement('canvas');
  try {
    img.src =
      'data:image/svg+xml;charset=utf-8,' +
      encodeURIComponent(new XMLSerializer().serializeToString(snapshot));
    await img.decode();
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d');
    if (!context) throw new Error('Canvas indisponible');
    context.fillStyle = background;
    context.fillRect(0, 0, width, height);
    context.drawImage(img, 0, 0);
    return await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob(
        (blob) => (blob ? resolve(blob) : reject(new Error('Conversion impossible'))),
        'image/png',
      ),
    );
  } finally {
    canvas.width = canvas.height = 0;
    img.removeAttribute('src');
  }
}

export function downloadPng(blob: Blob): void {
  const url = URL.createObjectURL(blob);
  try {
    const link = document.createElement('a');
    link.download = 'diagramme.png';
    link.href = url;
    link.click();
  } finally {
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
