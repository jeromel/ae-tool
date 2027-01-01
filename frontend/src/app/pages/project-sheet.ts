import { ElementType } from '../design-system/molecules/element-type';
import { ProjectHeader } from './project-header';
import { Component, computed, DestroyRef, effect, inject, input, signal } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { Api } from '../api';
import { Session } from '../session';
import {
  BANDS, STATIC_EXPORT_HELP, STATIC_EXPORT_LABEL, byDate, calculatedPointGroups, changeRows, changesTsv, frDay, layerCount, layout,
  scene, sheetNotices, shortCode, shortLabel, timeline, verdict, type Scene, type SheetPage, type SheetScenario,
} from '../project-sheet-model';

/**
 * 031b : la page d'un projet, sur une feuille (maquette de Camille, 10/12). P1 l'en-tête ; P2 les scénarios et P3 la
 * frise ; P4 la cartographie des impacts par couche ; P5 les changements et P6 les points d'attention. Elle se lit, ne
 * s'édite pas, et s'imprime en A3 paysage, les jalons de P4 côte à côte.
 */
@Component({
  imports: [ElementType, ProjectHeader, RouterLink, NgTemplateOutlet],
  styles: [`
    .sheet { max-width: 1400px; font-size: .92rem; }
    .restricted { display: none; font-weight: 800; letter-spacing: .08em; font-size: .8rem; }
    .statique .restricted { display: block; }
    .p1 { border-bottom: 1px solid var(--line-fort); padding-bottom: 8px; margin-bottom: 10px; }
    .p1 .line { display: flex; justify-content: space-between; align-items: baseline; gap: 16px; }
    .p1 .meta { color: var(--muted); white-space: nowrap; }
    .p1 .unset { color: var(--muted); font-style: italic; opacity: .8; }
    .p1 .doc { display: -webkit-box; -webkit-line-clamp: 3; -webkit-box-orient: vertical; overflow: hidden; margin: 4px 0; }
    .p1 .retained { font-weight: 700; margin: 4px 0 0; }
    .p1 .retained.none { color: var(--muted); font-weight: 400; }
    .row { display: grid; grid-template-columns: 55fr 45fr; gap: 18px; margin-bottom: 12px; }
    h2 { font-size: 1rem; margin: 0 0 6px; }
    h2 .code { color: var(--muted); font-weight: 600; margin-right: 6px; }
    .scn { margin-bottom: 6px; }
    .scn .head { display: flex; justify-content: space-between; gap: 10px; }
    .scn .motif { color: var(--muted); white-space: nowrap; overflow: hidden; text-overflow: ellipsis; }
    .pill { border-radius: 999px; padding: 1px 9px; font-size: .78rem; font-weight: 700; white-space: nowrap; border: 1px solid var(--ink); }
    .pill.cible { background: var(--ink); color: var(--card); }
    .pill.provisoire { background: var(--card); color: var(--ink); }
    .pill.ecarte { background: var(--line); color: var(--muted); border-color: var(--line-fort); }
    svg text { font-family: var(--display); }
    .frise { max-width: 100%; height: auto; display: block; }
    .p4 .controls { display: flex; flex-wrap: wrap; gap: 14px; align-items: center; margin-bottom: 4px; }
    .p4 .legend { color: var(--muted); font-size: .8rem; margin-bottom: 6px; }
    .seg { display: inline-flex; border: 1px solid var(--line-fort); border-radius: 999px; overflow: hidden; }
    .seg button { border: 0; background: var(--card); padding: 3px 12px; cursor: pointer; font: inherit; color: var(--ink); }
    .seg button[aria-pressed=true] { background: var(--ink); color: var(--card); font-weight: 700; }
    .map { width: 100%; height: auto; border: 1px solid var(--line); border-radius: 6px; }
    .print-maps { display: none; }
    table.changes { width: 100%; border-collapse: collapse; font-size: .85rem; }
    table.changes th { text-align: left; color: var(--muted); font-weight: 600; border-bottom: 1px solid var(--line-fort); }
    table.changes td { padding: 2px 6px 2px 0; vertical-align: top; }
    table.changes td.act { white-space: nowrap; }
    .s-added { color: var(--ok); font-weight: 700; } .s-modified { color: var(--warn); font-weight: 700; } .s-removed { color: var(--bad); font-weight: 700; }
    .copy { font-size: .8rem; margin-left: 8px; background: none; border: 0; color: var(--accent); cursor: pointer; text-decoration: underline; }
    .points { list-style: none; padding: 0; margin: 0; }
    .points li { margin-bottom: 4px; display: flex; gap: 6px; }
    .points .gap { width: 14px; flex: none; }
    .checked { color: var(--muted); border-top: 1px solid var(--line-fort); padding-top: 4px; margin-top: 6px; }
    .foot { display: none; }
    .print-only-inline { display: none; }
    .warn-date { color: var(--warn); }
    @media print {
      .sheet { max-width: none; font-size: 9pt; }
      .restricted { display: block; }
      /* La coupe à trois lignes (-webkit-box) ne se fragmente pas à l'impression : une hauteur bornée la remplace. */
      .p1 .doc { display: block; max-height: 3.9em; }
      .screen-map, .p4 .controls .seg { display: none !important; }
      .print-maps { display: flex; gap: 6mm; }
      .print-maps figure { flex: 1; margin: 0; }
      .print-maps figcaption { font-weight: 700; font-size: 8pt; margin-bottom: 2px; }
      .p4 .controls { display: none; }
      .print-only-inline { display: inline; }
      .foot { display: flex; justify-content: space-between; font-size: 8pt; border-top: 1px solid var(--line-fort); margin-top: 6px; padding-top: 2px; }
      /* Une feuille : le contenu se resserre plutôt que de passer à la page suivante. */
      .sheet { zoom: .82; }
      .row { gap: 6mm; margin-bottom: 3mm; }
      table.changes td { padding: 0 4px 0 0; }
    }
  `],
  template: `
    @if (error()) { <p class="error">{{ error() }}</p> }
    @if (page(); as p) {
      <div class="sheet" [class.statique]="!!session.statique()">
        <app-project-header active="page" [id]="p.project.id" [name]="p.project.name">
          <button type="button" class="btn ghost" (click)="print()">Imprimer (A3)</button>
          @if (canExport()) { <button type="button" class="btn ghost" (click)="exportZip()" [disabled]="busy()" [title]="staticExportHelp">{{ staticExportLabel }}</button> }
        </app-project-header>
        @if (canExport()) { <p class="muted small no-print">{{ staticExportHelp }}</p> }
        @if (exportError()) { <p class="error no-print">{{ exportError() }}</p> }

        <!-- P1 -->
        <header class="p1">
          <div class="restricted">DIFFUSION RESTREINTE</div>
          <div class="line">
            <span class="meta">{{ meta() }}@if (missing()) { <span class="unset">{{ meta() ? ' · ' : '' }}{{ missing() }}</span> }</span>
          </div>
          @if (p.project.documentation) { <p class="doc" [title]="p.project.documentation">{{ p.project.documentation }}</p> }
          <p class="retained" [class.none]="noneRetained()">{{ noneRetained() ? 'Aucun scénario retenu : P3 à P6 sont non calculés. Proposez un scénario dans Trajectoires, puis faites-le retenir par un valideur ou un administrateur.' : p.project.retained }}</p>
        </header>

        <div class="row">
          <!-- P2 -->
          <section>
            <h2><span class="code">P2</span>Scénarios étudiés</h2>
            @for (s of p.scenarios; track s.id) {
              <div class="scn">
                <div class="head">
                  <span><b>{{ code(s.name) }}</b> {{ label(s.name) }}</span>
                  <span class="pill" [class]="pillClass(s)">{{ verdictOf(s) }}</span>
                </div>
                <div class="muted small">{{ span(s) }}</div>
                @if (s.motif) { <div class="motif small" [title]="s.motif">Motif : {{ s.motif }}</div> }
                @if (s.touchedNames.length) { <div class="motif small" [title]="s.touchedNames.join(', ')">Touchait : {{ s.touchedNames.join(', ') }}</div> }
              </div>
            } @empty { <p class="muted">Aucun scénario proposé, retenu ou écarté. Les brouillons se consultent dans Trajectoires.</p> }
          </section>

          <!-- P3 -->
          <section>
            <h2><span class="code">P3</span>Trajectoire</h2>
            @if (notices().timeline; as notice) { <p class="muted">{{ notice }}</p> }
            @else if (frise(); as t) {
              <svg class="frise" [attr.width]="t.width + 40" [attr.viewBox]="'0 0 ' + (t.width + 40) + ' 160'" role="img" aria-label="Frise des jalons et des scénarios retenus">
                <g transform="translate(20,0)">
                  @for (m of t.milestones; track m.stepId; let i = $index) {
                    <g class="ms" (click)="selectStep(m.stepId)" style="cursor: pointer">
                      <polygon [attr.points]="diamond(m.x, 22)" [attr.fill]="selectedStep() === m.stepId ? 'var(--ink)' : 'var(--card)'" stroke="var(--ink)" stroke-width="1.5" />
                      <text [attr.x]="m.x + (i === t.milestones.length - 1 ? -10 : 10)" y="18" font-size="16" font-weight="700" fill="var(--ink)" [attr.text-anchor]="i === t.milestones.length - 1 ? 'end' : null">{{ m.code }}</text>
                      <text [attr.x]="m.x + (i === t.milestones.length - 1 ? -10 : 10)" y="35" font-size="14" fill="var(--ink)" [attr.text-anchor]="i === t.milestones.length - 1 ? 'end' : null"><title>{{ m.label }}</title>{{ clipText(m.label, 22) }}</text>
                      <text [attr.x]="m.x + (i === t.milestones.length - 1 ? -10 : 10)" y="49" font-size="14" fill="var(--muted)" [attr.text-anchor]="i === t.milestones.length - 1 ? 'end' : null">{{ day(m.date) }}</text>
                      @if (m.after) {
                        <line [attr.x1]="m.x" y1="30" [attr.x2]="m.x" y2="128" stroke="var(--muted)" stroke-dasharray="3 3" />
                        <text [attr.x]="m.x - 4" y="124" font-size="11" fill="var(--muted)" text-anchor="end"><title>{{ m.after }}</title>{{ clipText(m.after, 46) }}</text>
                      }
                    </g>
                  }
                  @for (b of t.bars; track b.code; let i = $index) {
                    <g>
                      <title>{{ b.code }} : {{ b.verdict }}</title>
                      <line [attr.x1]="b.from" [attr.y1]="72 + i * 22" [attr.x2]="b.to - (b.arrow ? 8 : 0)" [attr.y2]="72 + i * 22" stroke="var(--ink)" stroke-width="3" />
                      @if (b.arrow) { <polygon [attr.points]="arrowHead(b.to, 72 + i * 22)" fill="var(--ink)" /> }
                      @else { <line [attr.x1]="b.to" [attr.y1]="66 + i * 22" [attr.x2]="b.to" [attr.y2]="78 + i * 22" stroke="var(--ink)" stroke-width="2" /> }
                      <line [attr.x1]="b.from" [attr.y1]="66 + i * 22" [attr.x2]="b.from" [attr.y2]="78 + i * 22" stroke="var(--ink)" stroke-width="2" />
                      <text [attr.x]="b.from + 6" [attr.y]="67 + i * 22" font-size="14" font-weight="700" fill="var(--ink)">{{ b.code }}</text>
                    </g>
                  }
                  <line x1="0" y1="136" [attr.x2]="t.width" y2="136" stroke="var(--line-fort)" />
                  @for (mo of t.months; track $index) {
                    <line [attr.x1]="mo.x" y1="133" [attr.x2]="mo.x" y2="139" stroke="var(--line-fort)" />
                    @if ($index % 2 === 0) { <text [attr.x]="mo.x + 2" y="157" font-size="13" fill="var(--muted)">{{ mo.label }}</text> }
                  }
                </g>
              </svg>
            }
            @for (i of p.dateIssues; track $index) { <p class="warn-date small">{{ i.message }}</p> }
          </section>
        </div>

        <!-- P4 -->
        <section class="p4">
          <h2><span class="code">P4</span>Impacts</h2>
          @if (notices().impacts; as notice) { <p class="muted">{{ notice }}</p> } @else {
          <div class="controls">
            @for (b of bands(); track b.key) {
              <label><input type="checkbox" [checked]="checked().has(b.key)" (change)="toggle(b.key)" /> {{ b.label }} ({{ count(b.key) }})</label>
            }
            <span class="seg" role="group" aria-label="Jalon affiché">
              @for (st of orderedStates(); track st.stepId) {
                <button type="button" [attr.aria-pressed]="selectedStep() === st.stepId" (click)="selectStep(st.stepId)">À {{ code(st.stepName) }}</button>
              }
            </span>
          </div>
          <div class="legend">+ ajouté · ~ modifié · − retiré · noir (J1) : ajouté par le projet à un jalon précédent · gris : inchangé, voisin · pointillé : couche non cochée
            @if (hiddenNote()) { <span class="print-only-inline"> · Non imprimé : {{ hiddenNote() }}</span> }
          </div>
          @if (current(); as sc) {
            <div class="screen-map">
              <ng-container *ngTemplateOutlet="map; context: { $implicit: sc }" />
            </div>
          }
          <div class="print-maps">
            @for (pm of printScenes(); track pm.stepId) {
              <figure>
                <figcaption>À {{ code(pm.stepName) }} · {{ label(pm.stepName) }} · {{ day(pm.date) }}</figcaption>
                <ng-container *ngTemplateOutlet="map; context: { $implicit: pm.scene }" />
              </figure>
            }
          </div>
          }
        </section>

        <ng-template #map let-sc>
          <svg class="map" [attr.viewBox]="'0 0 ' + sc.width + ' ' + sc.height" role="img" aria-label="Cartographie des impacts">
            <defs>
              <marker id="pp-arrow" viewBox="0 0 10 10" refX="9" refY="5" markerWidth="7" markerHeight="7" orient="auto-start-reverse">
                <path d="M0,0 L10,5 L0,10 z" fill="context-stroke" />
              </marker>
            </defs>
            @for (b of sc.bands; track b.key; let i = $index) {
              @if (i > 0) { <line x1="0" [attr.y1]="b.y" [attr.x2]="sc.width" [attr.y2]="b.y" stroke="var(--line-fort)" /> }
              @for (w of bandWords(b.label); track $index) {
                <text x="8" [attr.y]="b.y + 18 + $index * 15" font-size="13" font-weight="700" fill="var(--muted)">{{ w }}</text>
              }
            }
            @for (z of sc.zones; track $index; let i = $index) {
              @if (i > 0) { <line [attr.x1]="z.x - 11" [attr.y1]="z.y + 6" [attr.x2]="z.x - 11" [attr.y2]="z.y + z.h - 6" stroke="var(--muted)" stroke-dasharray="1 4" /> }
              <text [attr.x]="z.x" [attr.y]="z.y + 18" font-size="12" font-style="italic" fill="var(--muted)">{{ z.label }}</text>
            }
            @if (sc.dataY !== null) { <text [attr.x]="sc.zones[0]?.x ?? 110" [attr.y]="sc.dataY - 4" font-size="12" font-style="italic" fill="var(--muted)">Données</text> }
            @for (e of sc.edges; track e.id) {
              <g>
                <title>{{ e.sign ? e.sign + ' ' : '' }}{{ e.name || 'relation' }}</title>
                <line [attr.x1]="e.x1" [attr.y1]="e.y1" [attr.x2]="e.x2" [attr.y2]="e.y2"
                      [attr.stroke]="stroke(e.tone)" [attr.stroke-width]="e.tone === 'added' ? 2.6 : e.kind === 'via' ? 1 : 1.3"
                      [attr.stroke-dasharray]="e.kind === 'via' || e.ghost ? '4 3' : null"
                      [attr.marker-end]="e.kind === 'flow' ? 'url(#pp-arrow)' : null" />
                @if (e.sign) {
                  <text [attr.x]="(e.x1 + e.x2) / 2 + 3" [attr.y]="(e.y1 + e.y2) / 2 - 3" font-size="12" font-weight="800" [attr.fill]="stroke(e.tone)">{{ e.sign }}</text>
                }
                @if (e.tone === 'removed') {
                  <line [attr.x1]="(e.x1 + e.x2) / 2 - 6" [attr.y1]="(e.y1 + e.y2) / 2 - 6" [attr.x2]="(e.x1 + e.x2) / 2 + 6" [attr.y2]="(e.y1 + e.y2) / 2 + 6" [attr.stroke]="stroke(e.tone)" stroke-width="2" />
                }
              </g>
            }
            @for (b of sc.boxes; track b.id) {
              <g>
                <title>{{ b.name }}{{ b.note ? ' · ' + b.note : '' }}</title>
                <rect [attr.x]="b.x" [attr.y]="b.y" [attr.width]="b.w" [attr.height]="b.h" rx="5"
                      [attr.fill]="b.ghost ? 'var(--card)' : fill(b.tone)" [attr.stroke]="stroke(b.tone)"
                      [attr.stroke-width]="b.tone === 'added' ? 2.6 : 1.2" [attr.stroke-dasharray]="b.ghost ? '4 3' : null" />
                <text [attr.x]="b.x + 7" [attr.y]="b.y + (b.note || b.since ? 17 : 25)" font-size="12.5" [attr.fill]="textColor(b.tone)"
                      [attr.text-decoration]="b.tone === 'removed' ? 'line-through' : null" [attr.font-weight]="b.sign ? 700 : 400">{{ b.sign ? b.sign + ' ' : '' }}{{ b.label }}</text>
                @if (b.note || b.since) {
                  <text [attr.x]="b.x + 7" [attr.y]="b.y + 33" font-size="10.5" fill="var(--muted)">{{ b.since ? '(' + b.since + ')' : '' }}{{ b.note && b.since ? ' ' : '' }}{{ short(b.note) }}</text>
                }
              </g>
            }
          </svg>
        </ng-template>

        <div class="row">
          <!-- P5 -->
          <section>
            <h2><span class="code">P5</span>Changements@if (!notices().changes) { ({{ p.changes.length }}) }
              @if (!notices().changes) { <button type="button" class="copy no-print" (click)="copy()">{{ copied() ? 'Copié' : 'Copier' }}</button> }</h2>
            @if (notices().changes; as notice) { <p class="muted">{{ notice }}</p> } @else {
            <table class="changes">
              <thead><tr><th>Jalon</th><th>Action</th><th>Type</th><th>Élément</th><th>Scénario</th></tr></thead>
              <tbody>
                @for (r of rows(); track r.changeId) {
                  <tr>
                    <td>{{ r.milestone }}</td>
                    <td class="act" [class]="'act ' + signClass(r.sign)">{{ r.sign }} {{ r.word }}</td>
                    <td><app-element-type [label]="r.typeLabel" [concept]="r.concept" /></td>
                    <td>@if (r.elementId && !session.statique()) { <a [routerLink]="['/objets', r.elementId]">{{ r.element }}</a> } @else { {{ r.element }} }</td>
                    <td>{{ r.scenario }}</td>
                  </tr>
                }
              </tbody>
            </table>
            }
          </section>

          <!-- P6 -->
          <section>
            <h2><span class="code">P6</span>Points d'attention</h2>
            @if (notices().attention; as notice) { <p class="muted">{{ notice }}</p> }
            @else if (points(); as g) {
              <ul class="points">
                @for (l of g.anomalies; track $index) {
                  <li>
                    <svg class="gap" viewBox="0 0 16 14" width="14" height="13" role="img" aria-label="Anomalie"><polygon points="8,0 16,14 0,14" fill="var(--warn)" /><rect x="7.2" y="4.5" width="1.6" height="5" fill="var(--card)" /><rect x="7.2" y="10.6" width="1.6" height="1.6" fill="var(--card)" /></svg>
                    <span><b>Écart aux principes</b> ({{ l.steps }}) : {{ l.text }}</span>
                  </li>
                }
                @for (l of g.borders; track $index) { <li><span class="gap"></span><span><b>{{ borderWord(l.code) }}</b> ({{ l.steps }}) : {{ l.text }}</span></li> }
                @for (l of g.personal; track $index) { <li><span class="gap"></span><span><b>Données personnelles</b> ({{ l.steps }}) : {{ l.text }}</span></li> }
              </ul>
              @if (g.checked.length) { <p class="checked small">Vérifié, sans point : {{ g.checked.join(' ; ') }}.</p> }
            }
          </section>
        </div>

        <div class="foot">
          <span>DIFFUSION RESTREINTE · extrait du référentiel le {{ today() }} · {{ p.project.code ?? p.project.name }} · point de vue Projet</span>
          <span>1 / 1</span>
        </div>
      </div>
    }
  `,
})
export class ProjectSheet {
  private api = inject(Api);
  session = inject(Session);
  id = input.required<string>();
  page = signal<SheetPage | null>(null);
  error = signal('');
  exportError = signal('');
  busy = signal(false);
  copied = signal(false);
  checked = signal<Set<string>>(new Set(['applications']));
  selectedStep = signal('');
  readonly staticExportLabel = STATIC_EXPORT_LABEL;
  readonly staticExportHelp = STATIC_EXPORT_HELP;
  notices = computed(() => sheetNotices(this.page()));

  /** Au site « métier », pas de case Infrastructure (maquette Q1). */
  bands = computed(() => BANDS.filter((b) => !(b.key === 'infrastructure' && this.session.business())));
  canExport = computed(() => !this.session.statique() && !this.session.apercu() && !this.session.business());
  noneRetained = computed(() => !(this.page()?.scenarios ?? []).some((s) => s.status === 'Retenu'));
  meta = computed(() => {
    const p = this.page()?.project as (SheetPage['project'] & { owner?: string | null }) | undefined;
    return p ? [p.code, p.owner, p.status].filter((x) => !!x).join(' · ') : '';
  });
  /** R3 : ce que l'en-tête ne sait pas se dit, en gris (Hydréane ne porte pas les dates d'un projet). */
  missing = computed(() => {
    const p = this.page()?.project as { owner?: string | null } | undefined;
    if (!p) return '';
    return p.owner ? 'dates non renseignées' : 'responsable et dates non renseignés';
  });
  orderedStates = computed(() => {
    const p = this.page();
    if (!p) return [];
    const order = byDate(p.milestones).map((m) => m.stepId);
    return [...p.states].sort((a, b) => order.indexOf(a.stepId) - order.indexOf(b.stepId));
  });
  private flowTypes = computed(() => new Set((this.page() as (SheetPage & { flowTypes?: string[] }) | null)?.flowTypes ?? ['flux']));
  private lay = computed(() => layout(this.orderedStates()));
  /** « ~ modifié » dit ce qui change, par les libellés des propriétés (R2) : « éditeur et contrat ». */
  private notes = computed(() => {
    const m = new Map<string, Map<string, string>>();
    for (const c of this.page()?.changes ?? []) {
      if (!c.elementId || !c.what) continue;
      const byStep = m.get(c.stepId) ?? new Map<string, string>();
      byStep.set(c.elementId, c.what);
      m.set(c.stepId, byStep);
    }
    return m;
  });
  private sceneAt(i: number): Scene {
    const st = this.orderedStates();
    return scene(st, i, this.checked(), this.flowTypes(), this.lay(), this.notes().get(st[i]?.stepId) ?? new Map());
  }
  current = computed(() => {
    const i = this.orderedStates().findIndex((s) => s.stepId === this.selectedStep());
    return i < 0 ? null : this.sceneAt(i);
  });
  printScenes = computed(() => {
    const ms = this.page()?.milestones ?? [];
    return this.orderedStates().map((st, i) => ({ stepId: st.stepId, stepName: st.stepName, date: ms.find((m) => m.stepId === st.stepId)?.date ?? null, scene: this.sceneAt(i) }));
  });
  hiddenNote = computed(() => this.current()?.hidden.map((h) => `${h.label} (${h.count})`).join(', ') ?? '');
  frise = computed(() => { const p = this.page(); return p ? timeline(p.milestones, p.scenarios, 400) : null; });
  rows = computed(() => { const p = this.page(); return p ? changeRows(p.changes, p.milestones) : []; });
  points = computed(() => calculatedPointGroups(this.page()));

  constructor() {
    // Une feuille A3 paysage (maquette §1), le temps que la page est ouverte. Une page nommée (@page a3 + page:) coupait la
    // feuille en deux sous Chromium ; le format de page global, posé ici et retiré au départ, ne coupe pas.
    const a3 = document.createElement('style');
    a3.textContent = '@page { size: A3 landscape; margin: 10mm; }';
    document.head.appendChild(a3);
    inject(DestroyRef).onDestroy(() => a3.remove());
    effect(() => {
      const id = this.id();
      this.api.get<SheetPage>(`/projects/${encodeURIComponent(id)}/page`).then((p) => {
        this.page.set(p);
        this.selectedStep.set(this.orderedStates()[0]?.stepId ?? '');
      }).catch((e) => this.error.set(e?.error?.error ?? 'Page du projet indisponible.'));
    });
  }

  code = shortCode;
  label = shortLabel;
  day = frDay;
  verdictOf = verdict;
  today(): string { return this.session.statique()?.date ?? new Date().toLocaleDateString('fr-FR'); }
  count(band: string): number { return layerCount(this.orderedStates().find((s) => s.stepId === this.selectedStep()), band); }
  toggle(band: string): void { this.checked.update((s) => { const n = new Set(s); n.has(band) ? n.delete(band) : n.add(band); return n; }); }
  selectStep(stepId: string): void { if (this.orderedStates().some((s) => s.stepId === stepId)) this.selectedStep.set(stepId); }
  pillClass(s: SheetScenario): string { return 'pill ' + (s.role === 'cible' ? 'cible' : s.role === 'provisoire' ? 'provisoire' : s.status === 'Écarté' ? 'ecarte' : ''); }
  span(s: SheetScenario): string {
    const parts = [s.startLabel ?? ''];
    if (s.until) parts.push(`jusqu'à « ${s.until.stepName ?? s.until.scenarioName} »${s.until.date ? ' (' + frDay(s.until.date) + ')' : ''}`);
    return parts.filter((x) => x).join(', ');
  }
  diamond(x: number, y: number): string { return `${x},${y - 7} ${x + 7},${y} ${x},${y + 7} ${x - 7},${y}`; }
  arrowHead(x: number, y: number): string { return `${x},${y} ${x - 9},${y - 5} ${x - 9},${y + 5}`; }
  stroke(t: string): string { return t === 'added' ? 'var(--ok)' : t === 'modified' ? 'var(--warn)' : t === 'removed' ? 'var(--bad)' : t === 'neighbour' ? '#9a99b3' : 'var(--ink)'; }
  fill(t: string): string { return t === 'added' ? 'var(--ok-soft)' : t === 'modified' ? 'var(--warn-soft)' : t === 'removed' ? 'var(--bad-soft)' : t === 'neighbour' ? '#f4f4f8' : 'var(--card)'; }
  textColor(t: string): string { return t === 'neighbour' ? '#6d6c88' : 'var(--ink)'; }
  clipText(s: string | null, n: number): string { return !s ? '' : s.length > n ? s.slice(0, n - 1) + '…' : s; }
  bandWords(label: string): string[] { const i = label.indexOf(' et '); return i > 0 ? [label.slice(0, i), label.slice(i + 1)] : [label]; }
  short(note: string | null): string { return note ? (note.length > 26 ? note.slice(0, 25) + '…' : note) : ''; }
  signClass(sign: string): string { return sign === '+' ? 's-added' : sign === '~' ? 's-modified' : sign === '−' ? 's-removed' : ''; }
  borderWord(code: string): string { return code === 'A1' ? 'Frontière VPN' : code === 'A2' ? 'Frontière internet' : 'Chemin sans flux'; }

  print(): void { window.print(); }

  async copy(): Promise<void> {
    await navigator.clipboard.writeText(changesTsv(this.rows()));
    this.copied.set(true);
    setTimeout(() => this.copied.set(false), 2000);
  }

  /** Projet × ce projet (031 §6) : le dossier s'ouvre sur cette page. */
  async exportZip(): Promise<void> {
    this.busy.set(true);
    this.exportError.set('');
    try {
      const file = await this.api.postForFile('/apercu/export', { pointDeVue: 'projet', projet: this.id() });
      const link = document.createElement('a');
      link.href = URL.createObjectURL(file);
      link.download = file.name;
      link.click();
      URL.revokeObjectURL(link.href);
    } catch (e) {
      this.exportError.set((e as Error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
