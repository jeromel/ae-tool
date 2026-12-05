import { Component, inject, input, output, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { Api } from './api';
import { DrawioLinkSearch } from './drawio-link-search';
import { MasterCandidate, masterCandidates, masterQuestion, copyRole } from './data-master-rules';

export interface MasterCard {
  masters: { appId: string; appName: string }[];
  copies: { appId: string; appName: string; role: string | null }[];
  legacy: { text: string; exactId: string | null; exactName: string | null; proposedId: string | null; proposedName: string | null } | null;
}

/**
 * EV-23 D1 D2 (maquette de Camille §2) : les lignes « Maître » et « Copies » de la fiche d'une donnée, et la sous-ligne qui
 * désigne le maître. S'il y a déjà un autre maître, la question « remplacer ou ajouter » est posée sans réponse cochée.
 * Posé sur un <div> dans le <dl> de la fiche (display: contents), pour garder la grille des champs.
 */
@Component({
  selector: 'div[appDataMaster]',
  imports: [RouterLink, DrawioLinkSearch],
  host: { style: 'display: contents' },
  template: `
    <dt>{{ card().masters.length > 1 ? 'Maîtres' : 'Maître' }}</dt>
    <dd>
      @if (card().masters.length) {
        @for (m of card().masters; track m.appId; let last = $last) { <a [routerLink]="['/objets', m.appId]">{{ m.appName }}</a>@if (!last) { · } }
        @if (card().masters.length > 1) {
          <span class="dm-warn"><svg viewBox="0 0 16 16" width="14" height="14" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg>
            {{ card().masters.length }} applications sont déclarées maîtres</span>
          @if (canEdit()) { <button type="button" class="link" (click)="open(true)">Garder un seul maître…</button> }
        } @else if (canEdit()) { <button type="button" class="link" (click)="open(false)">Changer</button> }
      } @else if (card().legacy; as l) {
        « {{ l.text }} » <span class="muted">(saisi en texte)</span>
        @if (l.exactName) { · reconnu : {{ l.exactName }}@if (canEdit()) { <button type="button" class="link" (click)="take(l.exactId!, l.exactName)">Confirmer</button> · } }
        @else if (l.proposedName) { · <span class="muted">proposé :</span> {{ l.proposedName }} @if (canEdit()) { <button type="button" class="link" (click)="take(l.proposedId!, l.proposedName)">Prendre</button> } }
        @else { · <span class="muted">non reconnu</span> }
        @if (canEdit()) { <button type="button" class="link" (click)="open(false)">Relier à une application…</button> }
      } @else {
        <i class="muted">aucun connu</i>@if (canEdit()) { · <button type="button" class="link" (click)="open(false)">Désigner le maître…</button> }
      }
      @if (card().masters.length && card().legacy; as l) { <div class="muted small">Ancienne saisie, non reliée : « {{ l.text }} »</div> }
      @if (picking()) {
        <fieldset class="dm-pick">
          <legend>Quelle application fait foi pour « {{ dataName() }} » ?</legend>
          @for (c of candidates(); track c.id) {
            <label><input type="radio" name="dm-app" [checked]="chosen()?.id === c.id" (change)="choose(c)" /> {{ c.name }} <span class="muted small">{{ c.note }}</span></label>
          }
          @if (searching()) {
            <app-drawio-link-search [label]="dataName()" [typeKey]="appType()" typeLabel="application" (picked)="found($event.object)" (cancelled)="searching.set(false)" />
          } @else { <button type="button" class="link" (click)="searching.set(true)">Autre application…</button> }
          @if (question(); as q) {
            <div class="dm-question" role="group" [attr.aria-label]="q.text">
              <p>{{ q.text }}</p>
              <label><input type="radio" name="dm-mode" [checked]="mode() === 'remplacer'" (change)="mode.set('remplacer')" /> {{ q.replace }}</label>
              <label><input type="radio" name="dm-mode" [checked]="mode() === 'ajouter'" (change)="mode.set('ajouter')" /> {{ q.add }}</label>
            </div>
          }
          <div class="dm-actions">
            <button type="button" [disabled]="!chosen() || (question() && !mode())" (click)="save()">Enregistrer</button>
            <button type="button" class="ghost" (click)="close()">Annuler</button>
          </div>
        </fieldset>
      }
      @if (message()) { <div class="note" role="status">{{ message() }} @if (undoable()) { <button type="button" class="ghost" (click)="undo()">Défaire</button> }</div> }
    </dd>
    @if (card().copies.length) {
      <dt>Copies</dt>
      <dd>@for (c of card().copies; track c.appId; let last = $last) { <a [routerLink]="['/objets', c.appId]">{{ c.appName }}</a>@if (role(c.role); as r) { <span class="muted"> ({{ r }})</span> }@if (!last) { · } }</dd>
    }
  `,
  styles: `
    .dm-warn { color: var(--warn, #b45309); margin-left: 8px; display: inline-flex; gap: 4px; align-items: center; }
    .dm-pick { margin: 8px 0 0; border: 1px solid var(--line, #ddd); border-radius: 6px; padding: 8px 12px; display: grid; gap: 4px; }
    .dm-pick legend { font-weight: 600; padding: 0 4px; }
    .dm-pick > .link { justify-self: start; margin-left: 0; }
    .dm-question { margin-top: 6px; display: grid; gap: 2px; }
    .dm-question p { margin: 0; }
    .dm-actions { display: flex; gap: 8px; margin-top: 6px; }
    .link { background: none; border: 0; padding: 0; margin-left: 6px; color: var(--accent); font: inherit; text-decoration: underline; cursor: pointer; }
  `,
})
export class DataMaster {
  private api = inject(Api);
  dataId = input.required<string>();
  dataName = input.required<string>();
  card = input.required<MasterCard>();
  canEdit = input(false);
  appType = input<string | null>(null);
  changed = output<void>();

  picking = signal(false);
  searching = signal(false);
  keepOne = signal(false);
  candidates = signal<MasterCandidate[]>([]);
  chosen = signal<MasterCandidate | null>(null);
  mode = signal<'remplacer' | 'ajouter' | null>(null);
  message = signal('');
  undoable = signal(false);

  role(r: string | null): string | null { return copyRole(r); }

  question(): { text: string; replace: string; add: string } | null {
    return this.keepOne() ? null : masterQuestion(this.card().masters, this.chosen()?.id ?? null);
  }

  open(keepOne: boolean): void {
    this.keepOne.set(keepOne);
    this.candidates.set(masterCandidates(this.card()));
    this.chosen.set(null);
    this.mode.set(null);
    this.searching.set(false);
    this.picking.set(true);
  }

  close(): void { this.picking.set(false); }

  choose(c: MasterCandidate): void { this.chosen.set(c); this.mode.set(null); }

  found(o: { id: string; name: string }): void {
    const c = { id: o.id, name: o.name, note: 'n\'accède pas encore à la donnée : l\'accès sera créé' };
    if (!this.candidates().some((x) => x.id === c.id)) this.candidates.update((l) => [...l, c]);
    this.choose(this.candidates().find((x) => x.id === c.id)!);
    this.searching.set(false);
  }

  /** Confirmer ou prendre le maître saisi en texte : la même désignation, avec la même question s'il le faut. */
  take(id: string, name: string | null): void {
    this.open(false);
    this.choose(this.candidates().find((c) => c.id === id) ?? { id, name: name ?? id, note: '' });
    if (!this.question()) void this.save();
  }

  async save(): Promise<void> {
    const c = this.chosen();
    if (!c) return;
    const mode = this.keepOne() ? 'remplacer' : this.mode() ?? undefined;
    try {
      const r = await this.api.put(`/objects/${this.dataId()}/maitre`, { applicationId: c.id, mode, fromText: !!this.card().legacy });
      this.message.set(r.message);
      this.undoable.set(true);
      this.picking.set(false);
      this.changed.emit();
    } catch (e) {
      this.message.set(e instanceof Error ? e.message : 'La désignation a échoué.');
      this.undoable.set(false);
    }
  }

  async undo(): Promise<void> {
    try {
      await this.api.post('/plan/annulation', {});
      this.message.set('Désignation défaite : le maître d\'avant est rendu.');
    } catch (e) {
      this.message.set(e instanceof Error ? e.message : 'L\'annulation a échoué.');
    }
    this.undoable.set(false);
    this.changed.emit();
  }
}
