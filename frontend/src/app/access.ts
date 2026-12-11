import { Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Api } from './api';
import { Session } from './session';
import { type AccessPoint, EXPOSURES, USES, accessLine, deducedProtocol, isStale, remoteLine } from './access-model';

/**
 * Section « Accès » de la fiche d'une application (décision 023, EV-20 ; forme de Camille §2 et §12.1).
 * Une ligne par adresse ; pour une adresse interne, l'accès à distance. Une vue sans l'infrastructure ne reçoit que la
 * valeur réduite de la 025 (point 2 bis) : ni l'état de travail, ni la solution, ni la date.
 */
@Component({
  selector: 'app-access',
  template: `
    <!-- Revue de Camille (EV-22, R1) : dans une vue, une section qui n'a rien à montrer est retirée. -->
    @if (application() && (!inView() || visible().length)) {
      <section class="access" aria-labelledby="access-title">
        <h3 id="access-title">Accès</h3>
        @if (error()) {
          <div class="error" role="alert">{{ error() }}
            @if (confirm()) { <button type="button" class="ghost small" (click)="save(true)">Enregistrer quand même</button> }
          </div>
        }
        @if (!points().length && !editing()) {
          <p class="muted small">Aucune adresse connue.
            @if (canEdit()) { Par où les utilisateurs atteignent-ils cette application ? <button type="button" class="link" (click)="open(null)">Ajouter une adresse</button> }
          </p>
        }
        <ul>
          @for (p of visible(); track p.id) {
            @if (editing() === p.id) { <li><ng-container *ngTemplateOutlet="form" /></li> }
            @else {
              <li>
                @if (!p.address && !p.distance) {
                  <!-- Une interface sans adresse : elle se dit, et l'adresse se donne d'ici (Camille, EV-22 R1). -->
                  <div class="muted small">Une interface sans adresse
                    @if (canEdit()) { · <button type="button" class="link small" (click)="open(p)">Donner l'adresse</button> }
                  </div>
                } @else if (!p.address && p.distance) {
                  <!-- Décision 988234c, forme de Camille : dans un fichier exporté, l'adresse interne ne sort pas ; l'absence se dit. -->
                  @if (remote(p); as r) { <div class="small">{{ r.text }}</div> }
                  <div class="muted small">adresse interne, non reprise dans ce dossier</div>
                } @else {
                <div class="line">
                  @if (web(p)) { <a [href]="p.address" target="_blank" rel="noopener noreferrer">{{ p.address }}</a> } @else { <span>{{ p.address }}</span> }
                  @if (line(p); as l) {
                    <span class="muted small">{{ l.text }}</span>
                    @if (l.alert) { <span class="warn small"><svg class="warn-icon" viewBox="0 0 16 16" width="13" height="13" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg> {{ l.alert }}</span> }
                  }
                  @if (canEdit()) {
                    @if (removing() === p.id) {
                      <span class="small" role="group" aria-label="Confirmer le retrait">Retirer cette adresse ?
                        <button type="button" class="ghost small" (click)="remove(p)" [disabled]="busy()">Retirer</button>
                        <button type="button" class="link small" (click)="removing.set(null)">Annuler</button></span>
                    } @else {
                      <button type="button" class="link small" (click)="open(p)">Modifier</button>
                      <button type="button" class="link small" (click)="removing.set(p.id)">Retirer</button>
                    }
                  }
                </div>
                @if (remote(p); as r) { <div [class]="r.warn ? 'warn small sub' : 'muted small sub'">{{ r.text }}</div> }
                @if (p.verifiedOn) {
                  <div class="muted small sub">vérifié le {{ day(p.verifiedOn) }}@if (stale(p)) { · <span class="warn"><svg class="warn-icon" viewBox="0 0 16 16" width="13" height="13" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="currentColor" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"/></svg> plus d'un an</span> }</div>
                }
                }
              </li>
            }
          }
          @if (editing() === 'new') { <li><ng-container *ngTemplateOutlet="form" /></li> }
        </ul>
        @if (points().length && canEdit() && !editing()) { <p><button type="button" class="link" (click)="open(null)">Ajouter une adresse</button></p> }
      </section>
    }

    <ng-template #form>
      <form class="add" novalidate (submit)="submit($event)">
        <label for="acc-address">Adresse</label>
        <input id="acc-address" type="text" [value]="address()" (input)="setAddress($any($event.target).value)" placeholder="https://… ou nom d'hôte" />
        <fieldset><legend>Protocole</legend>
          @for (v of protocols; track v) { <label><input type="radio" name="acc-proto" [checked]="protocol() === v" (change)="protocol.set(v)" /> {{ v }}</label> }
        </fieldset>
        <fieldset><legend>Exposition</legend>
          @for (v of exposures; track v.key) { <label><input type="radio" name="acc-expo" [checked]="exposure() === v.key" (change)="exposure.set(v.key); error.set('')" /> {{ v.label }}</label> }
        </fieldset>
        <label for="acc-for">Pour <span class="muted small">facultatif</span></label>
        <select id="acc-for" [value]="use()" (change)="use.set($any($event.target).value)">
          <option value="">—</option>
          @for (u of uses; track u) { <option [value]="u">{{ u }}</option> }
        </select>
        @if (exposure() && exposure() !== 'internet') {
          <fieldset><legend>Accès à distance</legend>
            @for (v of states; track v.key) { <label><input type="radio" name="acc-priv" [checked]="state() === v.key" (change)="state.set(v.key)" /> {{ v.label }}</label> }
          </fieldset>
          @if (state() === 'publié' && solutions().length > 1) {
            <label for="acc-sol">Solution</label>
            <select id="acc-sol" [value]="solution()" (change)="solution.set($any($event.target).value)">
              <option value="">—</option>
              @for (s of solutions(); track s) { <option [value]="s">{{ s }}</option> }
            </select>
          }
        }
        <label for="acc-date">Vérifié le</label>
        <input id="acc-date" type="date" [value]="verified()" (input)="verified.set($any($event.target).value)" />
        <div class="buttons">
          <button type="submit" [disabled]="busy()">Enregistrer</button>
          <button type="button" class="ghost" (click)="close()">Annuler</button>
        </div>
      </form>
    </ng-template>
  `,
  imports: [NgTemplateOutlet],
  styles: [`
    .access { margin-top: 12px; }
    .access h3 { font-size: 15px; margin: 0 0 6px; }
    .access ul { list-style: none; margin: 0; padding: 0; }
    .access li { padding: 4px 0; }
    .access .line { display: flex; flex-wrap: wrap; align-items: baseline; gap: 10px; }
    .access .sub { margin-left: 16px; }
    .access .warn { color: #b45309; }
    .access .warn-icon { vertical-align: -2px; }
    .access button.link { background: none; border: 0; padding: 0; color: var(--accent); text-decoration: underline; cursor: pointer; font: inherit; }
    .access .add { display: grid; gap: 6px; max-width: 620px; margin-top: 8px; }
    .access fieldset { border: 0; padding: 0; margin: 0; display: flex; flex-wrap: wrap; gap: 14px; }
    .access legend { font-weight: 600; padding: 0; margin-bottom: 2px; }
    .access .buttons { display: flex; gap: 8px; }
  `],
})
export class Access {
  private api = inject(Api);
  objectId = input.required<string>();
  canEdit = input(false);
  changed = output<void>();

  readonly protocols = ['HTTPS', 'HTTP', 'autre'];
  readonly exposures = EXPOSURES;
  readonly uses = USES;
  readonly states = [{ key: 'publié', label: 'publiée' }, { key: 'à publier', label: 'à publier' }, { key: 'non concerné', label: 'non concernée' }];

  application = signal(false);
  points = signal<AccessPoint[]>([]);
  private session = inject(Session);
  /** Une vue (aperçu, lecteur métier, dossier exporté) : on n'y montre que ce qui dit quelque chose. */
  inView = computed(() => this.session.business() || !!this.session.statique());
  visible = computed(() => this.inView() ? this.points().filter((p) => !!p.address || !!p.distance) : this.points());
  solutions = signal<string[]>([]);
  editing = signal<string | null>(null);
  address = signal('');
  protocol = signal('');
  exposure = signal('');
  use = signal('');
  state = signal('');
  solution = signal('');
  verified = signal(today());
  busy = signal(false);
  error = signal('');
  confirm = signal(false);
  removing = signal<string | null>(null);

  constructor() {
    effect(() => { this.load(this.objectId()); });
  }

  web(p: AccessPoint): boolean { return /^https?:\/\//.test(p.address ?? ''); }
  line(p: AccessPoint) { return accessLine(p); }
  remote(p: AccessPoint) { return remoteLine(p); }
  stale(p: AccessPoint): boolean { return isStale(p.verifiedOn, new Date()); }
  day(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }

  async load(id: string): Promise<void> {
    try {
      const r = await this.api.get<{ application: boolean; points: AccessPoint[]; solutions: string[] }>(`/objects/${id}/acces`);
      this.application.set(r.application);
      this.points.set(r.points);
      this.solutions.set(r.solutions ?? []);
    } catch { this.application.set(false); }
  }

  open(p: AccessPoint | null): void {
    this.error.set(''); this.confirm.set(false);
    this.editing.set(p?.id ?? 'new');
    this.address.set(p?.address ?? '');
    this.protocol.set(p?.protocol ?? '');
    this.exposure.set(p?.exposure ?? '');
    this.use.set(p?.for ?? '');
    this.state.set(p?.privateAccess ?? '');
    this.solution.set(p?.solution ?? '');
    this.verified.set(today());
  }

  close(): void { this.editing.set(null); this.error.set(''); this.confirm.set(false); }

  setAddress(v: string): void {
    this.address.set(v);
    const p = deducedProtocol(v);
    if (p) this.protocol.set(p);
  }

  submit(e: Event): void { e.preventDefault(); this.save(false); }

  async save(force: boolean): Promise<void> {
    const sols = this.solutions();
    // Une seule solution réglée : elle est posée d'office (forme de Camille, Q7).
    const solution = this.state() === 'publié' ? (sols.length === 1 ? sols[0] : this.solution()) : '';
    const editing = this.editing();
    await this.run(() => this.api.post(`/objects/${this.objectId()}/acces`, {
      pointId: editing === 'new' ? null : editing, address: this.address(), protocol: this.protocol(), exposure: this.exposure(), for: this.use(),
      privateAccess: this.exposure() === 'internet' ? '' : this.state(), solution, verifiedOn: this.verified(), force,
    }), true);
  }

  remove(p: AccessPoint): Promise<void> {
    this.removing.set(null);
    return this.run(() => this.api.post(`/objects/${this.objectId()}/acces/retrait`, { pointId: p.id }));
  }

  private async run(call: () => Promise<unknown>, closing = false): Promise<void> {
    this.busy.set(true); this.error.set(''); this.confirm.set(false);
    try {
      await call();
      if (closing) this.editing.set(null);
      await this.load(this.objectId());
      this.changed.emit();
    } catch (err) {
      const message = (err as Error).message;
      this.error.set(message);
      this.confirm.set(message.startsWith('Déjà déclarée pour'));
    } finally {
      this.busy.set(false);
    }
  }
}

function today(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
}
