import { ArchiIdentityPanel } from '../features/qualification/archi-identity-panel';
import { fileContent, type IdentityChoices, type IdentityReview, type ImportResult } from '../features/qualification/archi-identity';
import { Session } from '../session';
import { ArchiReturn } from '../features/qualification/archi-return';
import { Archi } from '../features/qualification/archi';
import { Component, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { groupOverwrites, overwritesTitle, sectionReading } from '../import-report';
import { Api } from '../api';

@Component({
  imports: [ArchiIdentityPanel, ArchiReturn, Archi, DatePipe, RouterLink],
  template: `
    <h1>Imports et exports</h1>
    <p class="lead">Avant de créer des fiches, vérifiez les rapprochements proposés avec le référentiel.</p>
    @if (error()) { <div class="error">{{ error() }}</div> }
    <div class="card all">
      <div class="tools" style="margin: 0">
        <div>
          <h2 style="margin: 0">Tout importer</h2>
          <p class="muted small" style="margin: 4px 0 0">Lit les fichiers réglés sur l'écran <a routerLink="/sources" fragment="tout-importer">Sources</a>, dans l'ordre,
            puis ouvre ce qui reste à décider. S'arrête à la première erreur bloquante et garde ce qui a été importé avant.</p>
        </div>
        <button type="button" (click)="runAll()" [disabled]="busy() || returnBusy()">Tout importer</button>
      </div>
    </div>
    @if (all(); as run) {
      <div class="card" id="compte-rendu" tabindex="-1">
        <h2>Compte rendu de « Tout importer » <span class="muted small">· {{ run.at | date: 'dd/MM/yyyy HH:mm' }}, {{ run.user }}</span></h2>
        @if (run.stopped) { <div class="error" role="alert"><b>Arrêté :</b> {{ run.stopped }}. Ce qui précède est importé ; la suite n'a pas été lancée.</div> }
        @for (s of run.sections; track s.index) {
          @let reading = sectionReading(s);
          <section class="part">
            <h3>{{ s.index + 1 }}. {{ s.label }}
              <span class="chip" [class.ok]="reading.tone === 'ok'" [class.bad]="reading.tone === 'bad'" [class.info]="reading.tone === 'info'" [class.warn]="reading.tone === 'warn'">{{ reading.status }}</span></h3>
            @if (s.path) { <div class="muted small path">{{ s.path }}</div> }
            @if (s.error) { <div class="error">{{ s.error }}</div> }
            @for (n of reading.notes; track $index) { <div class="note small" [class.warn-note]="s.truncated">{{ n }}</div> }
            @if (s.truncated && decideLink(s); as link) { <p class="small" style="margin: 4px 0"><a [routerLink]="link.path" [queryParams]="link.query">Ouvrir le rapport de la source</a> pour voir pourquoi.</p> }
            @if (s.status === 'à décider') { <p class="small" style="margin: 4px 0">Dessin non importé : ses formes douteuses se décident d'abord, une fois, sur son écran. La suite a continué.</p> }
            @if (s.report; as r) {
              @if (entries(r.counts).length) {
                <table class="counts">
                  <tr><th>Catégorie</th><th class="num">Ajoutés</th><th class="num">Modifiés</th><th class="num">Inchangés</th><th class="num">Archivés</th></tr>
                  @for (c of entries(r.counts); track c[0]) {
                    <tr><td>{{ c[0] }}</td><td class="num">{{ c[1].added }}</td><td class="num">{{ c[1].updated }}</td><td class="num">{{ c[1].unchanged }}</td><td class="num">{{ c[1].archived }}</td></tr>
                  }
                </table>
              }
              @if (r.anomalies.length) {
                <details><summary>{{ r.anomalies.length }} anomalie(s), dont {{ errors(r) }} erreur(s)</summary>
                  @for (a of r.anomalies.slice(0, 50); track $index) { <div class="small" [class.error]="a.severity === 'erreur'">{{ a.code }} : {{ a.message }}</div> }
                  @if (r.anomalies.length > 50) { <div class="small muted">… et {{ r.anomalies.length - 50 }} autre(s), dans le rapport ci-dessous.</div> }
                </details>
              }
            }
            @if (s.reconciliation; as c) {
              <p class="small">Rapprochement : @for (k of entries(c); track k[0]; let last = $last) { {{ k[1] }} {{ k[0] }}{{ last ? '.' : ',' }} } Rien n'est écrit sans votre décision.</p>
            }
            @if (s.toDecideTotal > 0) {
              <div class="decide">
                <b>{{ s.toDecideTotal }} cas à décider</b>
                @if (decideLink(s); as link) { <a class="btn" [routerLink]="link.path" [queryParams]="link.query">Ouvrir les cas à décider</a> }
                @else if (s.nature === 'catalogue' || s.nature === 'drawio') {
                  <span class="muted">Relancez « Tout importer » pour reprendre ce compte rendu.</span>
                }
                <ul class="small">
                  @for (d of s.toDecide.slice(0, 8); track $index) { <li>@if (s.nature !== 'drawio') { <b>{{ d.ref }}</b> } {{ d.label }} <span class="muted">· {{ d.reason }}</span></li> }
                  @if (s.toDecideTotal > 8) { <li class="muted">… et {{ s.toDecideTotal - 8 }} autre(s).</li> }
                </ul>
              </div>
            } @else if (s.status === 'importé') { <p class="small muted">{{ reading.nothing }}</p> }
          </section>
        }
      </div>
    }
    @if (!api.etat && !session.statique() && !session.apercu() && !session.business()) {
      <app-archi-return [importing]="busy()" (working)="returnBusy.set($event)" (applied)="pending.set(null); confirmed.set(false); refresh()" />
    }
    <app-archi />
    @if (pending(); as p) {
      <app-archi-identity-panel [review]="p.review" [filename]="p.file.name" [busy]="busy() || returnBusy()"
        (confirm)="resolve($event)" (cancel)="pending.set(null)" />
    }
    @if (confirmed()) { <p class="note" role="status">Décisions enregistrées et modèle importé. Consultez le compte rendu ci-dessous.</p> }
    <div class="row">
      <div class="card">
        <h2>Modèle Archi</h2>
        <p class="note small">L’import classique peut écraser les valeurs du référentiel, même celles écartées dans le retour contrôlé. Pour choisir les champs à appliquer, utilisez uniquement le panneau de retour ci-dessus.</p>
        <p class="muted small">Dans Archi : Fichier › Exporter › Modèle au format d'échange Open Group (.xml).</p>
        <p class="small">Les objets, relations et vues absents restent actifs. Pour choisir les retraits, utilisez le retour contrôlé.</p>
        <label class="small"><input type="checkbox" #folders [disabled]="busy() || returnBusy()" /> Modèle complet uniquement · remplacer le classement Archi existant</label>
        <p class="muted small">Laissez cette case vide pour une vue ou un extrait. Un nouveau classement peut modifier les impacts projet déduits.</p>
        <label class="btn">Choisir le fichier XML<input type="file" [disabled]="busy() || returnBusy()" accept=".xml" hidden (change)="run('/import/archimate', $event, folders)" /></label>
      </div>
      <div class="card">
        <h2>Classeur d'urbanisation</h2>
        <p class="muted small">Classeur Excel : référentiel consolidé, grille des preuves, preuves de notation. À importer après le modèle Archi pour le rapprochement par nom.</p>
        <label class="btn">Choisir le fichier XLSX<input type="file" [disabled]="busy() || returnBusy()" accept=".xlsx" hidden (change)="run('/import/urba', $event)" /></label>
      </div>
      <div class="card">
        <h2>Catalogue des données et des flux</h2>
        <p class="muted small">Classeur Excel des applications, objets de données, flux et chaînes techniques. Chaque ligne est rapprochée du référentiel avant tout import.</p>
        <a class="btn" routerLink="/import-catalogue">Importer le catalogue</a>
      </div>
      <div class="card">
        <h2>Dessin draw.io</h2>
        <p class="muted small">Chaque page devient une vue ; les formes sont rapprochées des objets du référentiel, forme par forme, avant tout import.</p>
        <a class="btn" routerLink="/import-drawio">Importer un dessin</a>
      </div>
      <div class="card">
        <h2>Exports</h2>
        <p><a [href]="api.url('/export/archimate')">Référentiel au format d'échange ArchiMate</a> <span class="muted small">(réimportable dans Archi)</span></p>
        <p class="small">Pour reporter dans Archi ce qui a été créé ici, voir <a routerLink="/validations" fragment="archi-title">À valider › Pas encore dans Archi</a>.</p>
        <p><a [href]="api.url('/export/json')">Référentiel complet en JSON</a> <span class="muted small">(réversibilité : tout l'état de l'outil)</span></p>
        <p><a [href]="api.url('/export/objects.csv')">Objets et propriétés en CSV</a></p>
        <p style="margin-bottom: 0"><a [href]="api.url('/metamodel/export')">Métamodèle en JSON</a></p>
      </div>
    </div>
    @if (busy()) { <div class="note">Import en cours…</div> }
    @for (r of reports(); track $index) {
      <div class="card">
        <h2>{{ r.source }} <span class="muted small">· {{ r.at | date: 'dd/MM/yyyy HH:mm' }}</span></h2>
        <table style="max-width: 760px">
          <tr><th>Catégorie</th><th class="num">Ajoutés</th><th class="num">Modifiés</th><th class="num">Inchangés</th><th class="num">Archivés</th></tr>
          @for (c of entries(r.counts); track c[0]) {
            <tr><td>{{ c[0] }}</td><td class="num">{{ c[1].added }}</td><td class="num">{{ c[1].updated }}</td><td class="num">{{ c[1].unchanged }}</td><td class="num">{{ c[1].archived }}</td></tr>
          }
        </table>
        @for (n of r.notes.slice(0, 6); track $index) { <div class="small muted" style="margin-top: 6px">{{ n }}</div> }
        @if (r.notes.length > 6) { <div class="small muted">… et {{ r.notes.length - 6 }} autre(s) note(s).</div> }
        <!-- Décisions 014 et 015 : Archi gagne, et on prévient. Libellés et forme : revue de Camille (§6, 27/11). -->
        @if (r.overwrites?.length) {
          <h2 style="margin-top: 14px">{{ overwritesTitle(r.overwrites.length) }}</h2>
          <p class="small" style="margin-top: 0">Votre valeur n'est pas perdue : la voici. Pour la garder, saisissez-la dans Archi puis réimportez.</p>
          <div class="scroll" style="max-height: 260px">
            <table>
              <tr><th>Objet</th><th>Champ</th><th>Valeur saisie ici</th><th>Valeur d'Archi</th></tr>
              @for (g of groupOverwrites(r.overwrites); track g.objectId) {
                @for (o of g.lines; track $index; let first = $first) {
                  <tr>
                    @if (first) { <td [attr.rowspan]="g.lines.length"><a [routerLink]="['/objets', g.objectId]">{{ g.objectName }}</a></td> }
                    <td>{{ o.label }}</td><td>{{ o.before }}</td>
                    <td>@if (o.after === null) { <i class="muted">effacée</i> } @else { {{ o.after }} }</td>
                  </tr>
                }
              }
            </table>
          </div>
        }
        <h2 style="margin-top: 14px">{{ r.anomalies.length }} anomalie(s)</h2>
        <div class="scroll" style="max-height: 260px">
          <table>
            @for (a of r.anomalies; track $index) {
              <tr><td style="width: 110px"><span class="chip" [class.bad]="a.severity === 'erreur'" [class.warn]="a.severity !== 'erreur'">{{ a.severity }}</span></td>
                <td style="width: 190px">{{ a.code }}</td><td>{{ a.message }}</td><td class="muted small">{{ a.ref }}</td></tr>
            }
          </table>
        </div>
      </div>
    }
    <div class="card">
      <div class="tools">
        <h2 style="margin: 0">Dernières opérations d'import</h2>
        <a routerLink="/journal">Tout le journal</a>
      </div>
      <div class="scroll" style="max-height: 300px">
        <table>
          @for (j of journal(); track $index) {
            <tr><td class="muted" style="width: 120px">{{ j.at | date: 'dd/MM HH:mm:ss' }}</td><td style="width: 110px">{{ j.user }}</td><td style="width: 220px">{{ j.action }}</td>
              <td class="small muted" style="overflow-wrap: anywhere">{{ (j.detail ?? '').slice(0, 220) }}</td></tr>
          } @empty { <tr><td class="muted">Aucun import pour l'instant.</td></tr> }
        </table>
      </div>
    </div>
  `,
  styles: `
    .all .tools { align-items: flex-start; justify-content: space-between; }
    .part { border-top: 1px solid var(--line); padding: 10px 0 4px; }
    .part h3 { margin: 0 0 4px; display: flex; gap: 8px; align-items: center; }
    .path { overflow-wrap: anywhere; margin-bottom: 6px; }
    .counts { max-width: 760px; margin: 6px 0; }
    .warn-note { background: var(--warn-soft); color: var(--warn); }
    .decide { margin-top: 8px; }
    .decide .btn { margin-left: 10px; }
    .decide ul { margin: 6px 0 0; }
  `,
})
export class ImportsPage {
  api = inject(Api);
  readonly session = inject(Session);
  reports = signal<any[]>([]);
  readonly overwritesTitle = overwritesTitle;
  readonly groupOverwrites = groupOverwrites;
  readonly sectionReading = sectionReading;
  journal = signal<any[]>([]);
  busy = signal(false);
  readonly returnBusy = signal(false);
  error = signal('');

  all = signal<any | null>(null);

  constructor() {
    this.refresh();
    this.api.get('/import/tout').then((r) => this.all.set(r ?? null)).catch(() => undefined);
  }

  errors(r: any): number {
    return r.anomalies.filter((a: any) => a.severity === 'erreur').length;
  }

  /** Où se décident les cas : l'écran d'import du catalogue ou de draw.io, sur le fichier de la ligne ; la page d'une source externe. */
  decideLink(s: any): { path: string[]; query: Record<string, string> } | null {
    if ((s.nature === 'catalogue' || s.nature === 'drawio') && !s.resumeToken) return null;
    if (s.nature === 'catalogue') return { path: ['/import-catalogue'], query: { tout: String(s.index), reprise: s.resumeToken } };
    if (s.nature === 'drawio') return { path: ['/import-drawio'], query: { tout: String(s.index), reprise: s.resumeToken } };
    if (s.nature === 'source' && s.sourceKey) return { path: ['/sources', s.sourceKey], query: { onglet: 'rapprochement' } };
    return null;
  }

  readonly pending = signal<{file: File; review: IdentityReview; replaceFolders: boolean} | null>(null);
  readonly confirmed = signal(false);

  async resolve(choices: IdentityChoices) {
    const p = this.pending();
    if (!p || this.busy() || this.returnBusy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const report = await this.api.post<ImportResult>('/import/archimate/resolve', {
        content: await fileContent(p.file), token: p.review.token, choices, replaceFolders: p.replaceFolders
      });
      this.pending.set(report.identityReview ? {...p, review:report.identityReview} : null);
      this.confirmed.set(!report.identityReview);
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
      this.refresh();
    }
  }

  async runAll(): Promise<void> {
    this.pending.set(null);
    this.confirmed.set(false);
    this.busy.set(true);
    this.error.set('');
    try {
      this.all.set(await this.api.post('/import/tout', {}));
      setTimeout(() => document.getElementById('compte-rendu')?.focus());
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      this.busy.set(false);
      this.refresh();
    }
  }

  refresh(): void {
    this.api.get('/import/reports').then((r) => this.reports.set(r));
    // Le journal est paginé et filtrable : seules les opérations d'import intéressent cette page.
    this.api.get('/journal?kind=import&limit=30').then((j) => this.journal.set(j.items));
  }

  entries(counts: Record<string, any>): [string, any][] {
    return Object.entries(counts);
  }

  async run(path: string, event: Event, folders?: HTMLInputElement): Promise<void> {
    const input = event.target as HTMLInputElement;
    const file = input.files?.[0];
    if (!file) return;
    const replaceFolders = folders?.checked === true;
    if (folders) folders.checked = false;
    if (replaceFolders && !confirm('Remplacer le classement Archi avec « ' + file.name + ' » ? Les impacts déduits peuvent changer. Annulez pour un extrait.')) {
      input.value = '';
      return;
    }
    this.busy.set(true);
    this.error.set('');
    try {
      this.pending.set(null);
      this.confirmed.set(false);
      const report = await this.api.upload<ImportResult>(replaceFolders ? path + '?replaceFolders=true' : path, file);
      if (report.identityReview) {
        this.pending.set({file, review:report.identityReview, replaceFolders});
        setTimeout(() => document.getElementById('identities')?.scrollIntoView({block:'center'}));
      }
    } catch (e) {
      this.error.set((e as Error).message);
    } finally {
      input.value = '';
      this.busy.set(false);
      this.refresh();
    }
  }
}
