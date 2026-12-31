import nunito from '../../public/polices/nunito-latin-wght-normal.woff2' with { loader: 'dataurl' };
import { imagePdf } from './image-pdf';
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
  'tspan',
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

/** La source de chaque nom copié : la copie saute des éléments, leurs rangs ne se correspondent pas. */
const origin = new WeakMap<Element, Element>();

/** Hors du cadrage : n'entre dans aucun fichier, même invisible (le SVG garde ses textes). */
function outside(source: Element, frame: DOMRect): boolean {
  if (!(source instanceof SVGElement) || source instanceof SVGSVGElement || source.closest('defs')) return false;
  const r = source.getBoundingClientRect();
  if (source.localName === 'tspan' || (source.localName === 'text' && !source.querySelector('tspan')))
    return r.left < frame.left || r.top < frame.top || r.right > frame.right || r.bottom > frame.bottom;
  return r.right < frame.left || r.left > frame.right || r.bottom < frame.top || r.top > frame.bottom;
}

function copy(source: Element, frame: DOMRect): Element {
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
  if (source.localName === 'foreignObject') origin.set(target, source);
  if (source.localName === 'div') target.style.height = '100%';
  // Un nom sur plusieurs lignes garde ses lignes : le texte se copie au dernier niveau.
  if (['span', 'text', 'tspan'].includes(source.localName) && !source.querySelector('tspan'))
    target.textContent = source.textContent;
  else
    for (const child of Array.from(source.children)) {
      if (tags.has(child.localName) && !outside(child, frame)) target.append(copy(child, frame));
    }
  return target;
}

export type ImageFormat = 'png' | 'svg' | 'pdf';

/** Copie isolée du dessin cadré, police comprise, avec ses dimensions en pixels. */
function snapshotOf(stage: HTMLElement): { svg: SVGSVGElement; copy: Element; width: number; height: number } {
  const svg = stage.querySelector<SVGSVGElement>(':scope > svg');
  if (!svg || !stage.isConnected) throw new Error('Dessin indisponible');
  const width = svg.clientWidth;
  const height = svg.clientHeight;
  if (!width || !height || width > 8192 || height > 8192 || width * height > 16000000)
    throw new Error('Dimensions non prises en charge');
  const snapshot = copy(svg, svg.getBoundingClientRect());
  // Le SVG isolé ne partage pas les polices chargées par la page.
  const font = document.createElementNS(svg.namespaceURI, 'style');
  font.textContent = `@font-face{font-family:Nunito;font-weight:200 1000;src:url("${nunito}") format("woff2")}`;
  snapshot.prepend(font);
  snapshot.setAttribute('width', String(width));
  snapshot.setAttribute('height', String(height));
  return { svg, copy: snapshot, width, height };
}

/** Dessine la copie sur un canevas, puis la convertit. `scale` : pixels par pixel d'écran. */
async function raster(stage: HTMLElement, type: string, scale: number): Promise<{ blob: Blob; width: number; height: number }> {
  const s = snapshotOf(stage);
  const width = Math.round(s.width * scale);
  const height = Math.round(s.height * scale);
  if (scale !== 1) {
    s.copy.setAttribute('viewBox', `0 0 ${s.width} ${s.height}`);
    s.copy.setAttribute('width', String(width));
    s.copy.setAttribute('height', String(height));
    // La taille calculée à l'écran est posée en style : elle l'emporterait sur les attributs.
    (s.copy as SVGElement).style.width = width + 'px';
    (s.copy as SVGElement).style.height = height + 'px';
  }
  const background = getComputedStyle(stage).backgroundColor;
  const img = new Image();
  const canvas = document.createElement('canvas');
  try {
    img.src =
      'data:image/svg+xml;charset=utf-8,' +
      encodeURIComponent(new XMLSerializer().serializeToString(s.copy));
    await img.decode();
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext('2d');
    if (!context) throw new Error('Canvas indisponible');
    context.fillStyle = background;
    context.fillRect(0, 0, width, height);
    context.drawImage(img, 0, 0, width, height);
    const blob = await new Promise<Blob>((resolve, reject) =>
      canvas.toBlob((b) => (b ? resolve(b) : reject(new Error('Conversion impossible'))), type, 0.92),
    );
    return { blob, width, height };
  } finally {
    canvas.width = canvas.height = 0;
    img.removeAttribute('src');
  }
}

/** SVG vectoriel. Les noms deviennent du texte SVG : beaucoup de logiciels de dessin ignorent le HTML embarqué. */
function vector(stage: HTMLElement): Blob {
  const s = snapshotOf(stage);
  const frame = s.svg.getBoundingClientRect();
  const ns = 'http://www.w3.org/2000/svg';
  Array.from(s.copy.querySelectorAll('foreignObject')).forEach((box) => {
    const source = origin.get(box)!;
    const bounds = source.getBoundingClientRect();
    const matrix = (source as unknown as SVGGraphicsElement).getScreenCTM()?.inverse();
    const lines = document.createElementNS(ns, 'g');
    for (const span of Array.from(source.querySelectorAll('span'))) {
      const r = span.getBoundingClientRect();
      // Un éditeur SVG pourrait révéler des lignes rognées par la fenêtre.
      // Une ligne nowrap peut avoir de l’encre hors de sa hauteur CSS. Vérifier la boîte de ligne, pas scrollHeight.
      if (!matrix || !r.width || !r.height || !span.textContent?.trim() ||
          span.scrollWidth > span.clientWidth || parseFloat(getComputedStyle(span).lineHeight) > span.clientHeight + 0.5 ||
          r.left < bounds.left - 0.5 || r.top < bounds.top - 0.5 ||
          r.right > bounds.right + 0.5 || r.bottom > bounds.bottom + 0.5 ||
          r.left < frame.left || r.top < frame.top || r.right > frame.right || r.bottom > frame.bottom) continue;
      const css = getComputedStyle(span);
      const size = parseFloat(css.fontSize);
      const at = new DOMPoint(r.left, r.top + r.height / 2).matrixTransform(matrix);
      const text = document.createElementNS(ns, 'text');
      text.setAttribute('x', at.x.toFixed(2));
      text.setAttribute('y', (at.y + size * 0.35).toFixed(2));
      text.setAttribute('font-size', String(size));
      text.setAttribute('font-weight', css.fontWeight);
      text.setAttribute('font-family', css.fontFamily);
      text.setAttribute('fill', css.color);
      text.textContent = span.textContent;
      lines.append(text);
    }
    box.replaceWith(lines);
  });
  const background = document.createElementNS(ns, 'rect');
  background.setAttribute('width', '100%');
  background.setAttribute('height', '100%');
  background.setAttribute('fill', getComputedStyle(stage).backgroundColor);
  s.copy.querySelector('style')!.after(background);
  s.copy.setAttribute('viewBox', `0 0 ${s.width} ${s.height}`);
  return new Blob([new XMLSerializer().serializeToString(s.copy)], { type: 'image/svg+xml' });
}

export async function diagramImage(stage: HTMLElement, format: ImageFormat): Promise<Blob> {
  if (format === 'svg') return vector(stage);
  if (format === 'png') return (await raster(stage, 'image/png', 1)).blob;
  const { clientWidth: w, clientHeight: h } = stage;
  // Deux fois la taille d'écran pour une impression nette, sans dépasser ce qu'un canevas accepte.
  const image = await raster(stage, 'image/jpeg', w * h * 4 <= 16000000 ? 2 : 1);
  const bytes = imagePdf(new Uint8Array(await image.blob.arrayBuffer()), image.width, image.height);
  return new Blob([bytes as BlobPart], { type: 'application/pdf' });
}

export function downloadImage(blob: Blob, format: ImageFormat): void {
  const url = URL.createObjectURL(blob);
  try {
    const link = document.createElement('a');
    link.download = 'diagramme.' + format;
    link.href = url;
    link.click();
  } finally {
    setTimeout(() => URL.revokeObjectURL(url), 1000);
  }
}
