'use strict';
(() => {
  const $ = (id) => document.getElementById(id);
  const box = JSON.parse($('donnees').textContent);
  const bytes = (b64) => Uint8Array.from(atob(b64), (c) => c.charCodeAt(0));
  const base64 = (buffer) => { let s = ''; for (const b of new Uint8Array(buffer)) s += String.fromCharCode(b); return btoa(s); };
  // Même nettoyage que le serveur : un collage peut apporter des caractères invisibles.
  const clean = (v) => v.replace(/\r\n?/g, '\n').replace(/[\u0000-\u0008\u000B-\u001F\u007F-\u009F\u061C\u200B\u200E\u200F\u2060\uFEFF\u202A-\u202E\u2066-\u2069]/g, '').trim() || null;
  const inputs = new Map();
  let open = null, saved = true;

  const say = (text, bad) => { $('etat').textContent = text; $('etat').className = bad ? 'erreur' : ''; };
  // Tout texte de l'extrait passe par textContent ou value : il n'est jamais lu comme du HTML.
  const el = (tag, text, cls) => { const e = document.createElement(tag); if (text) e.textContent = text; if (cls) e.className = cls; return e; };

  function field(f, parent, long) {
    const id = 'c' + inputs.size, date = f.key.endsWith(':date');
    const label = el('label', long ? f.owner + ' · ' + f.label : f.label);
    label.htmlFor = id;
    const input = el(f.lines ? 'textarea' : 'input');
    const name = f.key.endsWith(':nom');
    input.id = id;
    input.autocomplete = 'off';
    input.spellcheck = false;
    // Plusieurs champs ont le même libellé : le lecteur d'écran annonce aussi l'élément.
    input.setAttribute('aria-label', f.label + ' · ' + f.owner);
    if (date) { input.type = 'date'; input.max = '9999-12-31'; }
    else input.maxLength = Math.max(name ? box.name : box.text, (f.value ?? '').length);
    input.value = f.value ?? '';
    input.addEventListener('input', () => { saved = false; input.classList.toggle('modifie', clean(input.value) !== f.value); count(); });
    inputs.set(f.key, { f, input, name });
    const fault = el('p', '', 'erreur');
    fault.id = id + 'e'; fault.hidden = true;
    parent.append(label, input, fault);
  }

  const edited = () => [...inputs.values()].filter((x) => clean(x.input.value) !== x.f.value);

  function count() {
    const list = edited();
    let empty = false;
    for (const x of inputs.values()) {
      const bad = x.name && !clean(x.input.value) ? 'Le nom est obligatoire.' : x.input.validity.valid ? '' : 'Cette date est incomplète ou hors limites.';
      const fault = $(x.input.id + 'e');
      fault.textContent = bad; fault.hidden = !bad;
      if (bad) { x.input.setAttribute('aria-invalid', 'true'); x.input.setAttribute('aria-describedby', fault.id); empty = true; }
      else { x.input.removeAttribute('aria-invalid'); x.input.removeAttribute('aria-describedby'); }
    }
    $('sortir').disabled = !list.length || empty;
    $('bilan').textContent = empty ? 'Un nom ou une date est incomplet.'
      : !list.length ? 'Aucune modification.' : list.length + (list.length > 1 ? ' champs modifiés.' : ' champ modifié.');
  }

  function show(c) {
    $('titre').textContent = c.project + ' · ' + c.scenario;
    for (const s of c.steps) {
      const part = el('section');
      part.append(el('h2', s.name));
      if (s.elsewhere) part.append(el('p', "La date dépend d'un autre projet.", 'muet'));
      if (!s.fields.length) part.append(el('p', 'Étape ' + s.status.toLowerCase() + ', en lecture seule.', 'muet'));
      for (const f of s.fields) field(f, part);
      const list = el('ul');
      for (const x of s.changes) { const li = el('li', x.label); if (x.note) field(x.note, li); list.append(li); }
      if (s.changes.length) part.append(el('h3', 'Changements prévus'), list);
      $('contenu').append(part);
    }
    if (c.objects.length) {
      const part = el('section');
      part.append(el('h2', 'Objets envisagés'));
      for (const f of c.objects) field(f, part, true);
      $('contenu').append(part);
    }
    $('ouvrir').hidden = true;
    $('travail').hidden = false;
    $('titre').focus();
  }

  $('ouvrir').addEventListener('submit', async (e) => {
    e.preventDefault();
    if (!globalThis.crypto?.subtle) { say("Ce navigateur ne sait pas ouvrir ce fichier. Essayez Edge, Chrome ou Firefox à jour.", true); return; }
    say('Ouverture…');
    try {
      const typed = $('mdp').value.toUpperCase().replace(/[^A-Z0-9]/g, '');
      const raw = await crypto.subtle.importKey('raw', new TextEncoder().encode(typed), 'PBKDF2', false, ['deriveKey']);
      const key = await crypto.subtle.deriveKey({ name: 'PBKDF2', hash: 'SHA-256', salt: bytes(box.salt), iterations: box.rounds }, raw,
        { name: 'AES-GCM', length: 256 }, false, ['decrypt']);
      const plain = await crypto.subtle.decrypt({ name: 'AES-GCM', iv: bytes(box.iv) }, key, bytes(box.data));
      open = JSON.parse(new TextDecoder().decode(plain));
      $('mdp').value = '';
      show(open.content);
    } catch { say('Mot de passe incorrect ou fichier abîmé.', true); }
  });

  $('sortir').addEventListener('click', async () => {
    const key = await crypto.subtle.importKey('raw', bytes(open.key), 'AES-GCM', false, ['encrypt']);
    const iv = crypto.getRandomValues(new Uint8Array(12));
    const body = { author: clean($('auteur').value), values: edited().map((x) => ({ key: x.f.key, value: clean(x.input.value) })) };
    const data = await crypto.subtle.encrypt({ name: 'AES-GCM', iv }, key, new TextEncoder().encode(JSON.stringify(body)));
    const file = new Blob([JSON.stringify({ format: 'ae-tool-retour', version: 1, seal: open.seal, iv: base64(iv), data: base64(data) })], { type: 'application/json' });
    const a = el('a');
    a.href = URL.createObjectURL(file);
    a.download = 'retour-scenario-' + new Date().toISOString().slice(0, 16).replace(/[:T]/g, '-') + '.json';
    a.click();
    setTimeout(() => URL.revokeObjectURL(a.href), 10000);
    saved = true;
    $('bilan').textContent = body.values.length + ' modification(s) dans le fichier de retour, chiffré.';
  });
  addEventListener('beforeunload', (e) => { if (!saved && edited().length) e.preventDefault(); });
})();
