const ns = 'http://www.opengroup.org/xsd/archimate/3.0/';
const children = (parent: Element | undefined, tag: string) =>
  Array.from(parent?.children ?? []).filter(e => e.namespaceURI === ns && e.localName === tag);
const child = (parent: Element, tag: string) => children(parent, tag)[0];
const nameOf = (e: Element) => child(e, 'name')?.textContent?.trim() ?? '';
const elements = (root: Element) => children(child(root, 'elements'), 'element');

export function readArchi(source: string) {
  if (/<!DOCTYPE/i.test(source)) throw Error('Les déclarations DOCTYPE ne sont pas acceptées.');
  const root = new DOMParser().parseFromString(source, 'application/xml').documentElement;
  if (root.namespaceURI !== ns || root.localName !== 'model') throw Error('Modèle XML ArchiMate Open Exchange 3 attendu.');
  const names = new Map<string, string>();
  for (const def of children(child(root, 'propertyDefinitions'), 'propertyDefinition')) {
    const id = def.getAttribute('identifier');
    if (!id || names.has(id)) throw Error('Identifiant de propriété absent ou répété.');
    names.set(id, nameOf(def));
  }
  const seen = new Set<string>();
  const rows = elements(root).map(e => {
    const key = e.getAttribute('identifier');
    if (!key || seen.has(key)) throw Error('Identifiant d’élément absent ou répété.');
    seen.add(key);
    const properties: Record<string, string> = Object.create(null);
    for (const p of children(child(e, 'properties'), 'property')) {
      const name = names.get(p.getAttribute('propertyDefinitionRef') ?? '');
      if (name) properties[name] ??= child(p, 'value')?.textContent ?? '';
    }
    return { key, label: nameOf(e) || key, concept: e.getAttributeNS('http://www.w3.org/2001/XMLSchema-instance', 'type'), properties };
  });
  const labels = new Map(rows.map(r => [r.key, r.label]));
  function identifier(e: Element) {
    const key = e.getAttribute('identifier');
    if (!key || seen.has(key)) throw Error('Identifiant de relation ou de vue absent ou répété.');
    seen.add(key);
    return key;
  }
  const relations = children(child(root, 'relationships'), 'relationship').map(e => {
    const source = e.getAttribute('source') ?? '';
    const target = e.getAttribute('target') ?? '';
    const type = e.getAttributeNS('http://www.w3.org/2001/XMLSchema-instance', 'type') ?? '';
    const ends = (labels.get(source) || source || 'Source inconnue') + ' → ' + (labels.get(target) || target || 'Cible inconnue');
    return { key: identifier(e), label: [nameOf(e), ends, type].filter(Boolean).join(' · '), refs: source + ' ' + target };
  });
  const diagrams = children(child(root, 'views'), 'diagrams');
  const views = diagrams.flatMap(d => children(d, 'view')).map((e, i) => ({
    key: identifier(e), label: nameOf(e) || 'Vue sans nom ' + (i + 1),
  }));
  if (!rows.length && !relations.length && !views.length) throw Error('Aucun élément ArchiMate à qualifier.');
  return { root, rows, relations, views };
}

export function enrich(model: ReturnType<typeof readArchi>, name: string, values: Map<string, string>) {
  const root = model.root.cloneNode(true) as Element;
  const make = (tag: string) => root.ownerDocument.createElementNS(ns, tag);
  const defs = child(root, 'propertyDefinitions') ?? root.insertBefore(make('propertyDefinitions'), child(root, 'views') ?? null);
  const matches = children(defs, 'propertyDefinition').filter(d => nameOf(d) === name);
  if (matches.length > 1 || (matches.length && matches[0].getAttribute('type') !== 'string'))
    throw Error('Choisissez une propriété texte non ambiguë.');
  let ref = matches[0]?.getAttribute('identifier');
  if (!ref) {
    ref = 'id-' + Array.from(crypto.getRandomValues(new Uint32Array(4))).join('-');
    const def = defs.appendChild(make('propertyDefinition'));
    def.setAttribute('identifier', ref);
    def.setAttribute('type', 'string');
    def.appendChild(make('name')).textContent = name;
  }
  for (const e of elements(root)) {
    const value = values.get(e.getAttribute('identifier')!);
    if (!value) continue;
    const props = child(e, 'properties') ?? e.appendChild(make('properties'));
    const found = children(props, 'property').filter(p => p.getAttribute('propertyDefinitionRef') === ref);
    const prop = found[0] ?? props.appendChild(make('property'));
    if (found.length > 1 || children(prop, 'value').length > 1) throw Error('Plusieurs valeurs existantes pour « ' + name + ' » sur ' + nameOf(e));
    prop.setAttribute('propertyDefinitionRef', ref);
    (child(prop, 'value') ?? prop.appendChild(make('value'))).textContent = value;
  }
  return new XMLSerializer().serializeToString(root);
}
