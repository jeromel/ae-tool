'use strict';
(() => {
  const $ = (id) => document.getElementById(id);
  const box = JSON.parse($('donnees').textContent);
  const bytes = (b64) => Uint8Array.from(atob(b64), (c) => c.charCodeAt(0));
  const base64 = (buffer) => { let s = ''; for (const b of new Uint8Array(buffer)) s += String.fromCharCode(b); return btoa(s); };
  const clean = (v) => (v ?? '').replace(/\r\n?/g, '\n').replace(/[\u0000-\u0008\u000B-\u001F\u007F-\u009F\u061C\u200B\u200E\u200F\u2060\uFEFF\u202A-\u202E\u2066-\u2069]/g, '').trim() || null;
  const copy = (v) => JSON.parse(JSON.stringify(v));
  const el = (tag, text, cls) => { const e = document.createElement(tag); if (text !== null && text !== undefined) e.textContent = text; if (cls) e.className = cls; return e; };
  const local = () => 'local-' + Array.from(crypto.getRandomValues(new Uint8Array(12)), (b) => b.toString(16).padStart(2, '0')).join('');
  let open = null, initial = null, saved = true;

  const say = (text, bad) => { $('etat').textContent = text; $('etat').className = bad ? 'erreur' : ''; };
  const modified = () => open && JSON.stringify(open.content) !== JSON.stringify(initial);
  const objectName = (id) => open.content.objects.find((x) => x.id === id)?.name ?? open.content.relations.find((x) => x.id === id)?.name ?? id;
  const relationName = (id) => open.content.relations.find((x) => x.id === id)?.name ?? objectName(id);
  const nodeName = (view, id) => { const n = view.nodes.find((x) => x.id === id); return n ? (n.label || objectName(n.elementId) || n.id) : id; };

  function button(parent, text, action, cls) { const b = el('button', text, cls); b.type = 'button'; b.addEventListener('click', action); parent.append(b); return b; }

  function field(parent, label, value, action, options = {}) {
    const id = 'f' + Math.random().toString(36).slice(2);
    const l = el('label', label); l.htmlFor = id;
    const i = el(options.lines ? 'textarea' : 'input');
    i.id = id; i.autocomplete = 'off'; i.spellcheck = false;
    if (options.type) i.type = options.type;
    if (options.max) i.maxLength = options.max;
    if (options.required) i.required = true;
    i.value = value ?? '';
    i.addEventListener('input', () => { action(i.value); dirty(); });
    parent.append(l, i);
    return i;
  }

  function number(parent, label, value, action) {
    const i = field(parent, label, value, (v) => { if (v !== '' && Number.isFinite(Number(v))) action(Number(v)); }, { type: 'number', required: true });
    i.step = '1';
    return i;
  }

  function select(parent, label, options, value, action) {
    const id = 's' + Math.random().toString(36).slice(2);
    const l = el('label', label); l.htmlFor = id;
    const s = el('select'); s.id = id;
    for (const o of options) { const option = el('option', o.label); option.value = o.value; s.append(option); }
    s.value = value ?? options[0]?.value ?? '';
    s.addEventListener('change', () => { action(s.value); dirty(); });
    parent.append(l, s);
    return s;
  }

  function check(parent, label, value, action) {
    const l = el('label'); const i = el('input'); i.type = 'checkbox'; i.checked = value;
    i.addEventListener('change', () => { action(i.checked); dirty(); });
    l.append(i, document.createTextNode(' ' + label)); parent.append(l); return i;
  }

  function card(parent, title, badges = []) {
    const c = el('div', null, 'carte'); const h = el('header');
    h.append(el('h3', title));
    for (const b of badges) h.append(el('span', b, 'badge'));
    c.append(h); parent.append(c); return c;
  }

  function dirty() { saved = false; updateSave(); }

  function dependencyErrors() {
    if (!open) return [];
    const c = open.content, errors = [];
    if (!clean($('auteur').value)) errors.push("Le nom de l'intervenant est obligatoire.");
    if (!$('intervention').value) errors.push("La date de l'intervention est obligatoire.");
    for (const o of c.objects) if (!o.removed && !clean(o.name)) errors.push('Un objet sans nom doit être corrigé ou retiré.');
    for (const v of c.views) if (!clean(v.name)) errors.push('Une vue sans nom doit être corrigée.');
    for (const o of c.objects.filter((x) => x.removed)) {
      if (c.relations.some((r) => !r.removed && (r.sourceId === o.id || r.targetId === o.id))) errors.push('Retirez aussi les relations qui aboutissent à « ' + o.name + ' ».');
      if (c.views.some((v) => v.nodes.some((n) => !n.removed && n.elementId === o.id))) errors.push('Retirez aussi les formes de « ' + o.name + ' » dans les vues.');
    }
    for (const r of c.relations.filter((x) => x.removed))
      if (c.views.some((v) => v.connections.some((l) => !l.removed && l.relationshipId === r.id))) errors.push('Retirez aussi les traits du flux « ' + (r.name || r.id) + ' ».');
    for (const v of c.views) {
      for (const n of v.nodes.filter((x) => x.removed))
        if (v.connections.some((l) => !l.removed && (l.sourceNodeId === n.id || l.targetNodeId === n.id))) errors.push('Retirez aussi les traits aboutissant à une forme retirée dans « ' + v.name + ' ».');
      for (const l of v.connections.filter((x) => !x.removed)) {
        if (!v.nodes.some((n) => n.id === l.sourceNodeId && !n.removed) || !v.nodes.some((n) => n.id === l.targetNodeId && !n.removed)) errors.push('Un trait de « ' + v.name + ' » a une extrémité absente.');
        if (l.relationshipId && !c.relations.some((r) => r.id === l.relationshipId && !r.removed)) errors.push('Un trait de « ' + v.name + ' » cite un flux absent ou retiré.');
      }
    }
    for (const r of c.relations.filter((x) => !x.removed)) {
      if (!c.objects.some((o) => o.id === r.sourceId && !o.removed) && !c.relations.some((x) => x.id === r.sourceId && !x.removed)) errors.push('Un flux a une source absente.');
      if (!c.objects.some((o) => o.id === r.targetId && !o.removed) && !c.relations.some((x) => x.id === r.targetId && !x.removed)) errors.push('Un flux a une destination absente.');
    }
    return [...new Set(errors)];
  }

  function updateSave() {
    if (!open) return;
    const invalid = [...document.querySelectorAll('#travail input, #travail textarea, #travail select')].some((x) => !x.disabled && !x.validity.valid);
    const errors = dependencyErrors();
    $('sortir').disabled = !modified() || invalid || errors.length > 0;
    if (document.querySelector('[data-section="points"]').classList.contains('actif')) renderPoints();
  }

  function showPage(name) {
    for (const s of document.querySelectorAll('[data-page]')) s.hidden = s.dataset.page !== name;
    for (const b of document.querySelectorAll('[data-section]')) b.classList.toggle('actif', b.dataset.section === name);
    if (name === 'points') renderPoints();
    const title = document.querySelector('[data-page="' + name + '"] h2'); if (title) { title.tabIndex = -1; title.focus(); }
  }

  function renderCalendar() {
    const root = $('calendrier-liste'); root.replaceChildren();
    for (const s of open.content.steps) {
      const c = card(root, s.order + '. ' + s.name, s.editable ? [] : ['Lecture seule']);
      if (!s.editable) { c.append(el('p', 'Cette étape ne se modifie pas dans le dossier.', 'note')); continue; }
      field(c, 'Date prévue', s.date, (v) => s.date = clean(v), { type: 'date' });
      field(c, 'Description', s.description, (v) => s.description = v, { lines: true, max: box.text });
      for (const n of s.notes) field(c, 'Note · ' + n.label, n.note, (v) => n.note = v, { lines: true, max: box.text });
    }
  }

  function definitions(typeKey, relation) {
    const types = relation ? open.content.relationTypes : open.content.objectTypes;
    const keys = types.find((x) => x.key === typeKey)?.propertyKeys ?? [];
    return open.content.properties.filter((x) => keys.includes(x.key));
  }

  function propertyEditor(parent, item, typeKey, relation) {
    parent.append(el('h4', 'Propriétés'));
    const defs = definitions(typeKey, relation);
    for (const p of item.properties) {
      const row = el('div', null, 'ligne');
      const def = open.content.properties.find((x) => x.key === p.key);
      field(row, def?.label ?? p.key, p.value, (v) => p.value = v, { lines: false, max: box.text });
      button(row, 'Retirer la propriété', () => { item.properties.splice(item.properties.indexOf(p), 1); dirty(); renderChanges(); }, 'secondaire');
      parent.append(row);
    }
    const available = defs.filter((d) => !item.properties.some((p) => p.key === d.key));
    if (available.length) {
      const row = el('div', null, 'grille'); let key = available[0].key;
      select(row, 'Ajouter une propriété', available.map((x) => ({ value: x.key, label: x.label })), key, (v) => key = v);
      button(row, 'Ajouter', () => { item.properties.push({ key, value: '' }); dirty(); renderChanges(); }, 'secondaire');
      parent.append(row);
    }
  }

  function restore(item, original, removed) { Object.assign(item, copy(original), { added: false, removed }); }

  function renderChanges() {
    const additions = $('ajouts'); additions.replaceChildren();
    const addObject = card(additions, 'Ajouter un objet', ['Nouveau']);
    const objectGrid = el('div', null, 'grille'); let objectNameValue = '', objectType = open.content.objectTypes[0]?.key ?? '', objectDescription = '';
    field(objectGrid, "Nom de l'objet", '', (v) => objectNameValue = v, { max: box.name });
    select(objectGrid, 'Type', open.content.objectTypes.map((x) => ({ value: x.key, label: x.label })), objectType, (v) => objectType = v);
    field(objectGrid, 'Description', '', (v) => objectDescription = v, { lines: true, max: box.text });
    addObject.append(objectGrid);
    const objectError = el('p', '', 'erreur');
    button(addObject, 'Ajouter cet objet', () => {
      if (!clean(objectNameValue) || !objectType) { objectError.textContent = 'Donnez un nom et un type.'; return; }
      open.content.objects.push({ id: local(), name: objectNameValue, typeKey: objectType, documentation: objectDescription, properties: [], envisioned: false, added: true, removed: false });
      dirty(); renderChanges(); renderViews();
    }, 'secondaire'); addObject.append(objectError);

    const addRelation = card(additions, 'Ajouter un flux ou une relation', ['Nouveau']);
    const relationGrid = el('div', null, 'grille');
    let relationType = open.content.relationTypes[0]?.key ?? '', relationLabel = '', relationDescription = '';
    const ends = () => [...open.content.objects.filter((x) => !x.removed).map((x) => ({ value: x.id, label: x.name })), ...open.content.relations.filter((x) => !x.removed).map((x) => ({ value: x.id, label: x.name || x.id }))];
    let source = ends()[0]?.value ?? '', target = ends()[1]?.value ?? ends()[0]?.value ?? '';
    select(relationGrid, 'Type de relation', open.content.relationTypes.map((x) => ({ value: x.key, label: x.label })), relationType, (v) => relationType = v);
    field(relationGrid, 'Libellé', '', (v) => relationLabel = v, { max: box.text });
    select(relationGrid, 'De', ends(), source, (v) => source = v);
    select(relationGrid, 'Vers', ends(), target, (v) => target = v);
    field(relationGrid, 'Description', '', (v) => relationDescription = v, { lines: true, max: box.text });
    addRelation.append(relationGrid);
    const relationError = el('p', '', 'erreur');
    button(addRelation, 'Ajouter cette relation', () => {
      if (!source || !target || source === target || !relationType) { relationError.textContent = 'Choisissez deux extrémités différentes et un type.'; return; }
      open.content.relations.push({ id: local(), typeKey: relationType, sourceId: source, targetId: target, name: relationLabel, documentation: relationDescription, properties: [], added: true, removed: false });
      dirty(); renderChanges(); renderViews();
    }, 'secondaire'); addRelation.append(relationError);

    const root = $('objets-liste'); root.replaceChildren();
    root.append(el('h3', 'Objets'));
    for (const o of open.content.objects) {
      const c = card(root, o.name || 'Objet sans nom', o.added ? ['Nouveau'] : o.removed ? ['Retiré'] : []);
      field(c, 'Nom', o.name, (v) => o.name = v, { max: box.name, required: true });
      field(c, 'Description', o.documentation, (v) => o.documentation = v, { lines: true, max: box.text });
      propertyEditor(c, o, o.typeKey, false);
      if (o.added) button(c, "Ne pas créer cet objet et ses créations liées", () => removeObject(o.id), 'danger');
      else check(c, 'Retirer cet objet dans le scénario de retour', o.removed, (v) => {
        const before = initial.objects.find((x) => x.id === o.id); restore(o, before, v); dirty(); renderChanges(); renderViews();
      });
      if (o.removed) for (const x of c.querySelectorAll('input, textarea, select, button')) if (x.type !== 'checkbox') x.disabled = true;
    }
    root.append(el('h3', 'Flux et relations'));
    for (const r of open.content.relations) {
      const c = card(root, r.name || r.id, r.added ? ['Nouveau'] : r.removed ? ['Retiré'] : []);
      c.append(el('p', objectName(r.sourceId) + ' → ' + objectName(r.targetId), 'note'));
      field(c, 'Libellé', r.name, (v) => r.name = v, { max: box.text });
      field(c, 'Description', r.documentation, (v) => r.documentation = v, { lines: true, max: box.text });
      propertyEditor(c, r, r.typeKey, true);
      if (r.added) button(c, 'Ne pas créer cette relation et ses traits liés', () => removeRelation(r.id), 'danger');
      else check(c, 'Retirer cette relation dans le scénario de retour', r.removed, (v) => {
        const before = initial.relations.find((x) => x.id === r.id); restore(r, before, v); dirty(); renderChanges(); renderViews();
      });
      if (r.removed) for (const x of c.querySelectorAll('input, textarea, select, button')) if (x.type !== 'checkbox') x.disabled = true;
    }
  }

  function removeObject(id) {
    const c = open.content;
    const relations = new Set(c.relations.filter((r) => r.added && (r.sourceId === id || r.targetId === id)).map((r) => r.id));
    c.relations = c.relations.filter((r) => !relations.has(r.id));
    for (const v of c.views) {
      const nodes = new Set(v.nodes.filter((n) => n.added && n.elementId === id).map((n) => n.id));
      v.nodes = v.nodes.filter((n) => !nodes.has(n.id));
      v.connections = v.connections.filter((l) => !l.added || !relations.has(l.relationshipId) && !nodes.has(l.sourceNodeId) && !nodes.has(l.targetNodeId));
    }
    c.objects = c.objects.filter((x) => x.id !== id); dirty(); renderChanges(); renderViews();
  }

  function removeRelation(id) {
    const c = open.content; c.relations = c.relations.filter((x) => x.id !== id);
    for (const v of c.views) v.connections = v.connections.filter((l) => !l.added || l.relationshipId !== id);
    dirty(); renderChanges(); renderViews();
  }

  function pointsText(points) { return (points ?? []).map((p) => p.x + ',' + p.y).join('; '); }
  function parsePoints(value) {
    if (!clean(value)) return [];
    const parts = value.split(';').map((x) => x.trim()).filter(Boolean);
    const points = parts.map((x) => { const m = x.match(/^(-?\d+)\s*,\s*(-?\d+)$/); if (!m) throw new Error('format'); return { x: Number(m[1]), y: Number(m[2]) }; });
    return points;
  }

  function renderViews() {
    const root = $('vues-liste'); root.replaceChildren();
    for (const v of open.content.views) {
      const c = card(root, v.name);
      field(c, 'Nom de la vue', v.name, (x) => v.name = x, { max: box.name, required: true });
      field(c, 'Description de la vue', v.documentation, (x) => v.documentation = x, { lines: true, max: box.text });
      c.append(el('h4', 'Formes'));
      for (const n of v.nodes) {
        const row = el('div', null, 'carte');
        row.append(el('p', objectName(n.elementId) + (n.added ? ' · Nouveau' : n.removed ? ' · Retiré' : ''), 'note'));
        const grid = el('div', null, 'grille');
        field(grid, 'Libellé', n.label, (x) => n.label = x, { max: box.text });
        number(grid, 'X', n.x, (x) => n.x = x); number(grid, 'Y', n.y, (x) => n.y = x);
        number(grid, 'Largeur', n.w, (x) => n.w = x); number(grid, 'Hauteur', n.h, (x) => n.h = x);
        row.append(grid);
        if (n.added) button(row, 'Retirer cette nouvelle forme et ses traits liés', () => {
          v.nodes = v.nodes.filter((x) => x.id !== n.id); v.connections = v.connections.filter((l) => !l.added || l.sourceNodeId !== n.id && l.targetNodeId !== n.id); dirty(); renderViews();
        }, 'danger');
        else check(row, 'Retirer cette forme', n.removed, (x) => {
          const before = initial.views.find((y) => y.id === v.id)?.nodes.find((y) => y.id === n.id); restore(n, before, x); dirty(); renderViews();
        });
        if (n.removed) for (const x of row.querySelectorAll('input, textarea, select, button')) if (x.type !== 'checkbox') x.disabled = true;
        c.append(row);
      }
      const objects = open.content.objects.filter((x) => !x.removed && !v.nodes.some((n) => !n.removed && n.elementId === x.id));
      if (objects.length) {
        const add = el('div', null, 'grille'); let element = objects[0].id, x = 40, y = 40, w = 120, h = 55;
        select(add, 'Objet à montrer', objects.map((o) => ({ value: o.id, label: o.name })), element, (z) => element = z);
        number(add, 'X', x, (z) => x = z); number(add, 'Y', y, (z) => y = z); number(add, 'Largeur', w, (z) => w = z); number(add, 'Hauteur', h, (z) => h = z);
        button(add, 'Ajouter la forme', () => { v.nodes.push({ id: local(), elementId: element, kind: 'Element', label: null, x, y, w, h, added: true, removed: false }); dirty(); renderViews(); }, 'secondaire');
        c.append(add);
      }
      c.append(el('h4', 'Traits'));
      for (const l of v.connections) {
        const row = el('div', null, 'carte');
        row.append(el('p', (l.relationshipId ? relationName(l.relationshipId) : 'Trait sans relation') + ' · ' + nodeName(v, l.sourceNodeId) + ' → ' + nodeName(v, l.targetNodeId), 'note'));
        field(row, 'Libellé', l.label, (x) => l.label = x, { max: box.text });
        const bending = field(row, 'Points de passage · x,y ; x,y', pointsText(l.bendpoints), (x) => {
          try { l.bendpoints = parsePoints(x); bending.setCustomValidity(''); } catch { bending.setCustomValidity('Utilisez des couples x,y séparés par des points-virgules.'); }
        });
        if (l.added) button(row, 'Retirer ce nouveau trait', () => { v.connections = v.connections.filter((x) => x.id !== l.id); dirty(); renderViews(); }, 'danger');
        else check(row, 'Retirer ce trait', l.removed, (x) => {
          const before = initial.views.find((y) => y.id === v.id)?.connections.find((y) => y.id === l.id); restore(l, before, x); dirty(); renderViews();
        });
        if (l.removed) for (const x of row.querySelectorAll('input, textarea, select, button')) if (x.type !== 'checkbox') x.disabled = true;
        c.append(row);
      }
      const relations = open.content.relations.filter((x) => !x.removed);
      const nodes = v.nodes.filter((x) => !x.removed);
      if (relations.length && nodes.length >= 2) {
        const add = el('div', null, 'grille'); let relationship = relations[0].id, source = nodes[0].id, target = nodes[1].id, label = '';
        select(add, 'Flux dessiné', relations.map((r) => ({ value: r.id, label: r.name || r.id })), relationship, (x) => relationship = x);
        select(add, 'Forme de départ', nodes.map((n) => ({ value: n.id, label: nodeName(v, n.id) })), source, (x) => source = x);
        select(add, 'Forme d’arrivée', nodes.map((n) => ({ value: n.id, label: nodeName(v, n.id) })), target, (x) => target = x);
        field(add, 'Libellé du trait', '', (x) => label = x, { max: box.text });
        button(add, 'Ajouter le trait', () => {
          if (source === target) { say('Les deux extrémités du trait doivent être différentes.', true); return; }
          v.connections.push({ id: local(), relationshipId: relationship, sourceNodeId: source, targetNodeId: target, label: clean(label), bendpoints: [], added: true, removed: false }); dirty(); renderViews();
        }, 'secondaire'); c.append(add);
      }
    }
    if (!open.content.views.length) root.append(el('p', 'Aucune vue ne touche le périmètre emporté. Les objets et flux restent modifiables.', 'note'));
  }

  function renderPoints() {
    const root = $('bilan'); root.replaceChildren();
    const c = open.content;
    const counts = [
      ['Objets ajoutés', c.objects.filter((x) => x.added).length],
      ['Relations ajoutées', c.relations.filter((x) => x.added).length],
      ['Objets ou relations retirés', c.objects.concat(c.relations).filter((x) => x.removed).length],
      ['Formes ajoutées', c.views.flatMap((v) => v.nodes).filter((x) => x.added).length],
      ['Traits ajoutés', c.views.flatMap((v) => v.connections).filter((x) => x.added).length],
    ];
    const grid = el('div', null, 'resume');
    for (const [label, count] of counts) { const d = el('div'); d.append(el('strong', count), document.createTextNode(label)); grid.append(d); }
    root.append(grid);
    const errors = dependencyErrors();
    if (errors.length) { root.append(el('h3', 'À corriger avant l’enregistrement')); const list = el('ul'); for (const e of errors) list.append(el('li', e)); root.append(list); }
    else root.append(el('p', modified() ? 'Le dossier contient des modifications. Relisez-les avant de l’enregistrer.' : 'Aucune modification architecturale pour le moment.', modified() ? '' : 'note'));
    updateSaveStateOnly();
  }

  function updateSaveStateOnly() {
    const invalid = [...document.querySelectorAll('#travail input, #travail textarea, #travail select')].some((x) => !x.disabled && !x.validity.valid);
    $('sortir').disabled = !modified() || invalid || dependencyErrors().length > 0;
  }

  function show(content) {
    open = { content, key: open.key, seal: open.seal }; initial = copy(content);
    $('titre').textContent = content.project + ' · ' + content.scenario + ' · ' + content.step;
    renderCalendar(); renderChanges(); renderViews();
    $('ouvrir').hidden = true; $('travail').hidden = false; showPage('options'); $('titre').focus(); updateSave();
  }

  for (const b of document.querySelectorAll('[data-section]')) b.addEventListener('click', () => showPage(b.dataset.section));
  for (const b of document.querySelectorAll('[data-next]')) b.addEventListener('click', () => showPage(b.dataset.next));
  $('auteur').addEventListener('input', dirty); $('intervention').addEventListener('input', dirty);

  $('ouvrir').addEventListener('submit', async (e) => {
    e.preventDefault();
    if (!globalThis.crypto?.subtle) { say('Ce navigateur ne sait pas ouvrir ce fichier. Essayez Edge, Chrome ou Firefox à jour.', true); return; }
    say('Ouverture…');
    try {
      const typed = $('mdp').value.toUpperCase().replace(/[^A-Z0-9]/g, '');
      const raw = await crypto.subtle.importKey('raw', new TextEncoder().encode(typed), 'PBKDF2', false, ['deriveKey']);
      const key = await crypto.subtle.deriveKey({ name: 'PBKDF2', hash: 'SHA-256', salt: bytes(box.salt), iterations: box.rounds }, raw, { name: 'AES-GCM', length: 256 }, false, ['decrypt']);
      const plain = await crypto.subtle.decrypt({ name: 'AES-GCM', iv: bytes(box.iv) }, key, bytes(box.data));
      open = JSON.parse(new TextDecoder().decode(plain)); $('mdp').value = ''; show(open.content);
    } catch { say('Mot de passe incorrect ou fichier abîmé.', true); }
  });

  $('sortir').addEventListener('click', async () => {
    const key = await crypto.subtle.importKey('raw', bytes(open.key), 'AES-GCM', false, ['encrypt']);
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const body = { author: clean($('auteur').value), interventionOn: $('intervention').value, content: open.content };
    const data = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, new TextEncoder().encode(JSON.stringify(body)));
    const file = new Blob([JSON.stringify({ format: 'ae-tool-retour', version: 2, seal: open.seal, iv: base64(iv), data: base64(data) })], { type: 'application/json' });
    const a = el('a'); a.href = URL.createObjectURL(file); a.download = 'retour-terrain-' + new Date().toISOString().slice(0, 16).replace(/[:T]/g, '-') + '.json'; a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000); saved = true;
    say('Fichier de retour chiffré enregistré. Rapportez-le dans le Dossier du projet.');
  });
  addEventListener('beforeunload', (e) => { if (!saved && modified()) e.preventDefault(); });
})();
