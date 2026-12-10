import { Component, computed, inject, input, output, signal } from '@angular/core';
import { Api } from './api';
import { DocumentLink, isLocal, isWeb, kindOf, parseLinks, proposedLabel, siteOf } from './documents-model';

/**
 * Section « Documents » de la fiche (décision 032 §1 ; forme de Camille, revue des cas d'usage manquants §2).
 * Un lien web s'ouvre dans un nouvel onglet ; un chemin du poste se copie ; l'outil ne sert jamais un fichier.
 */
@Component({
  selector: 'app-documents',
  template: `
    @if (links().length || canEdit()) {
      <section class="docs" aria-labelledby="docs-title">
        <h3 id="docs-title">Documents</h3>
        @if (error()) { <div class="error" role="alert">{{ error() }}</div> }
        @if (!links().length) {
          <p class="muted small">Aucun document · @if (!adding()) { <button type="button" class="link" (click)="open()">Ajouter un document</button> }</p>
        } @else {
          <ul>
            @for (l of shown(); track l.address) {
              <li>
                @if (web(l)) {
                  <a [href]="l.address" target="_blank" rel="noopener noreferrer" [title]="l.address">{{ l.label || l.address }}
                    <svg viewBox="0 0 12 12" width="11" height="11" aria-hidden="true"><path d="M4 2h6v6M10 2L3 9" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linecap="round"/></svg>
                  </a>
                  <span class="muted small">{{ kind(l) }} · {{ site(l) }}</span>
                } @else {
                  <span [title]="localHint">{{ l.label || l.address }}</span>
                  <span class="muted small">{{ kind(l) }} · fichier du poste</span>
                  <button type="button" class="ghost small" (click)="copy(l)" [title]="localHint">{{ copied() === l.address ? 'Chemin copié' : 'Copier le chemin' }}</button>
                }
                @if (canEdit()) {
                  @if (web(l)) {
                    <label class="small"><input type="checkbox" [checked]="l.exported" (change)="toggle(l, $any($event.target).checked)" [disabled]="busy()" /> visible dans les vues exportées</label>
                  }
                  <button type="button" class="x" (click)="remove(l)" [disabled]="busy()" [attr.aria-label]="'Retirer le document « ' + (l.label || l.address) + ' »'" title="Retirer ce document">
                    <svg viewBox="0 0 16 16" width="12" height="12" aria-hidden="true"><path d="M4 4l8 8M12 4l-8 8" stroke="currentColor" stroke-width="1.8" stroke-linecap="round"/></svg>
                  </button>
                }
              </li>
            }
          </ul>
          @if (hidden() > 0) { <p class="small">et {{ hidden() }} autre{{ hidden() > 1 ? 's' : '' }} · <button type="button" class="link" (click)="all.set(true)">voir</button></p> }
          <p class="muted small">Les documents s'ouvrent dans leur outil, avec vos droits.</p>
          @if (canEdit() && !adding()) { <p><button type="button" class="link" (click)="open()">Ajouter un document</button></p> }
        }
        @if (adding()) {
          <form class="add" novalidate (submit)="save($event)">
            <label for="doc-address">Adresse</label>
            <input id="doc-address" type="text" [value]="address()" (input)="setAddress($any($event.target).value)" placeholder="https://… ou C:\\…" />
            <label for="doc-label">Libellé</label>
            <input id="doc-label" type="text" [value]="label()" (input)="setLabel($any($event.target).value)" />
            <label class="small"><input type="checkbox" [checked]="exported()" (change)="exported.set($any($event.target).checked)" [disabled]="local()" />
              visible dans les vues exportées</label>
            @if (local()) { <p class="muted small">{{ localHint }}</p> }
            <div class="buttons">
              <button type="submit" [disabled]="busy()">Enregistrer</button>
              <button type="button" class="ghost" (click)="adding.set(false)">Annuler</button>
            </div>
          </form>
        }
      </section>
    }
  `,
  styles: [`
    .docs { margin-top: 12px; }
    .docs h3 { font-size: 15px; margin: 0 0 6px; }
    .docs ul { list-style: none; margin: 0; padding: 0; }
    .docs li { display: flex; flex-wrap: wrap; align-items: center; gap: 10px; padding: 3px 0; }
    .docs .x { background: none; border: 0; padding: 2px; cursor: pointer; color: var(--muted, #666); }
    .docs button.link { background: none; border: 0; padding: 0; color: var(--accent); text-decoration: underline; cursor: pointer; font: inherit; }
    .docs .add { display: grid; gap: 6px; max-width: 620px; margin-top: 8px; }
    .docs .buttons { display: flex; gap: 8px; }
  `],
})
export class Documents {
  private api = inject(Api);
  objectId = input.required<string>();
  value = input<string | null | undefined>();
  canEdit = input(false);
  changed = output<void>();

  readonly localHint = 'Un navigateur n\'ouvre pas un fichier du poste depuis une page. Copiez le chemin, ou déposez le fichier sur un partage.';
  links = computed(() => parseLinks(this.value()));
  all = signal(false);
  shown = computed(() => (this.all() ? this.links() : this.links().slice(0, 5)));
  hidden = computed(() => this.links().length - this.shown().length);

  adding = signal(false);
  address = signal('');
  label = signal('');
  exported = signal(false);
  local = computed(() => isLocal(this.address()));
  busy = signal(false);
  error = signal('');
  copied = signal('');
  private labelTouched = false;

  web(l: DocumentLink): boolean { return isWeb(l.address); }
  kind(l: DocumentLink): string { return kindOf(l.address); }
  site(l: DocumentLink): string { return siteOf(l.address); }

  open(): void {
    this.adding.set(true);
    this.address.set(''); this.label.set(''); this.exported.set(false); this.error.set('');
    this.labelTouched = false;
  }

  setLabel(v: string): void {
    this.label.set(v);
    this.labelTouched = true;
  }

  setAddress(v: string): void {
    this.address.set(v);
    if (!this.labelTouched || !this.label()) this.label.set(proposedLabel(v));
  }

  async copy(l: DocumentLink): Promise<void> {
    try { await navigator.clipboard.writeText(l.address); this.copied.set(l.address); } catch { this.copied.set(''); }
  }

  async save(e: Event): Promise<void> {
    e.preventDefault();
    await this.run(() => this.api.post(`/objects/${this.objectId()}/documents`, { address: this.address(), label: this.label(), exported: this.exported() && !this.local() }), true);
  }

  toggle(l: DocumentLink, exported: boolean): Promise<void> {
    return this.run(() => this.api.post(`/objects/${this.objectId()}/documents/export`, { address: l.address, exported }));
  }

  remove(l: DocumentLink): Promise<void> {
    return this.run(() => this.api.post(`/objects/${this.objectId()}/documents/retrait`, { address: l.address, exported: false }));
  }

  private async run(call: () => Promise<unknown>, closing = false): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await call();
      if (closing) this.adding.set(false);
      this.changed.emit();
    } catch (err) {
      this.error.set((err as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
