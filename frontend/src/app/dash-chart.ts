import { Component, computed, inject, input } from '@angular/core';
import { Router } from '@angular/router';
import { type DashBar, type DashChart as Chart, barLength, graded, segments, shade, share, tickLines, tone, total } from './dashboard-model';

/**
 * Un graphique de tableau de bord (Camille §2), en SVG sans bibliothèque : barre empilée à 100 %, barres horizontales ou
 * barres par période. Chaque barre porte son nombre écrit ; le survol dit le nombre, la part et « cliquer pour voir la
 * liste » ; le clic ouvre la liste filtrée. « Voir en tableau » donne les mêmes nombres. À l'export (`exported`) : pas de
 * lien, tableau déplié (032 §3.2).
 */
@Component({
  selector: 'app-dash-chart',
  template: `
    @let c = chart();
    <figure class="dash-chart" [attr.aria-label]="c.title">
      <figcaption class="muted small">{{ c.title }}@if (c.note) { <span class="note-line"> · {{ c.note }}</span> }</figcaption>
      @switch (c.kind) {
        @case ('empilee') {
          <svg [attr.viewBox]="'0 0 ' + W + ' ' + (narrow() ? 50 : 34)" width="100%" [attr.height]="narrow() ? 50 : 34" role="img" [attr.aria-label]="summary()">
            @for (s of segs(); track s.bar.label) {
              <g [class]="'bar ' + tone(s.bar)" [attr.tabindex]="exported() ? null : 0" [attr.role]="exported() ? null : 'link'"
                 (click)="open(s.bar)" (keydown.enter)="open(s.bar)">
                <title>{{ hover(s.bar) }}</title>
                <rect [attr.x]="s.x" y="2" [attr.width]="s.w" height="30" rx="3" [style.fill]="fill(s.bar)" />
                @if (!s.inside) { <text class="under" [attr.x]="s.x + s.w / 2" y="46" text-anchor="middle">{{ s.bar.count }}</text> }
                @if (s.inside) {
                  @if (s.bar.anomaly) { <path [attr.d]="warn(s.x + 8, 10)" class="warn" /> }
                  <text class="in" [attr.x]="s.x + (s.bar.anomaly ? 26 : 8)" y="22">{{ s.bar.label }} · {{ s.bar.count }}</text>
                }
              </g>
            }
          </svg>
          @if (legend().length) {
            <p class="legend small">
              @for (b of legend(); track b.label) {
                <span><i [class]="tone(b)" [style.background]="fill(b)"></i>@if (b.anomaly && b.count > 0) { <svg class="lw" viewBox="0 0 16 16" width="12" height="12" aria-hidden="true"><path d="M8 1.5L15 14H1z" fill="none" stroke="#b91c1c" stroke-width="1.5" stroke-linejoin="round"/><path d="M8 6v4M8 11.6v.4" stroke="#b91c1c" stroke-width="1.6" stroke-linecap="round"/></svg> }{{ b.label }} · {{ b.count }}</span>
              }
            </p>
          }
        }
        @case ('barres') {
          <svg [attr.viewBox]="'0 0 ' + W + ' ' + (c.bars.length * 26 + 4)" width="100%" [attr.height]="c.bars.length * 26 + 4" role="img" [attr.aria-label]="summary()">
            @for (b of c.bars; track b.label; let i = $index) {
              <g [class]="'bar ' + tone(b)" [attr.tabindex]="exported() ? null : 0" [attr.role]="exported() ? null : 'link'" (click)="open(b)" (keydown.enter)="open(b)">
                <title>{{ hover(b) }}</title>
                <text class="label" x="0" [attr.y]="i * 26 + 18">{{ b.label }}</text>
                <rect x="190" [attr.y]="i * 26 + 5" [attr.width]="len(b.count, W - 240)" height="18" rx="3" />
                <text class="num" [attr.x]="196 + len(b.count, W - 240)" [attr.y]="i * 26 + 18">{{ b.count }}</text>
              </g>
            }
          </svg>
        }
        @case ('periodes') {
          @let step = W / c.bars.length;
          <svg [attr.viewBox]="'0 0 ' + W + ' 160'" width="100%" height="160" role="img" [attr.aria-label]="summary()">
            <line x1="0" [attr.x2]="W" y1="120.5" y2="120.5" class="axis" />
            @for (b of c.bars; track b.label; let i = $index) {
              <g [class]="'bar ' + tone(b)" [attr.tabindex]="exported() ? null : 0" [attr.role]="exported() ? null : 'link'" (click)="open(b)" (keydown.enter)="open(b)">
                <title>{{ hover(b) }}</title>
                <rect [attr.x]="i * step + 3" [attr.y]="120 - len(b.count, 96)" [attr.width]="step - 6" [attr.height]="len(b.count, 96)" rx="2" />
                <text class="num" [attr.x]="i * step + step / 2" [attr.y]="114 - len(b.count, 96)" text-anchor="middle">{{ b.count }}</text>
                @for (line of ticks(b.label, i); track $index; let j = $index) {
                  <text class="tick" [attr.x]="i * step + step / 2" [attr.y]="134 + j * 12" text-anchor="middle">{{ line }}</text>
                }
              </g>
            }
          </svg>
        }
      }
      <details [open]="exported()">
        <summary class="small">Voir en tableau</summary>
        <table class="small">
          <tr><th scope="col">{{ c.title }}</th><th scope="col" class="num">Nombre</th><th scope="col" class="num">Part</th></tr>
          @for (b of c.bars; track b.label) {
            <tr><td>{{ b.label }}</td><td class="num">{{ b.count }}</td><td class="num">{{ part(b) }}</td></tr>
          }
          <tr><td><b>Total</b></td><td class="num"><b>{{ sum() }}</b></td><td></td></tr>
        </table>
      </details>
    </figure>
  `,
  styles: [`
    .dash-chart { margin: 0 0 12px; }
    .dash-chart figcaption { margin-bottom: 4px; }
    svg { display: block; overflow: visible; font-size: 12px; }
    .bar rect { fill: #6b72a8; }
    .bar.anomaly rect { fill: #b91c1c; } .bar.soon rect { fill: #d99a2b; }
    .bar.unknown rect { fill: #c9ced8; stroke: #9aa1b1; stroke-width: 1; }
    .bar text.under { font-size: 11px; }
    .bar text { fill: #1f2335; } .bar text.in { fill: #fff; }
    .bar.unknown text.in, .bar.soon text.in { fill: #1f2335; }
    .bar .tick { font-size: 10px; fill: #5b6070; }
    .warn { fill: none; stroke: #fff; stroke-width: 1.5; stroke-linejoin: round; }
    [role='link'] { cursor: pointer; outline: none; }
    [role='link']:hover rect, [role='link']:focus-visible rect { opacity: .82; }
    [role='link']:focus-visible rect { stroke: #1f2335; stroke-width: 2; }
    .axis { stroke: #c9ced8; }
    .legend { display: flex; flex-wrap: wrap; gap: 10px; margin: 4px 0 0; }
    .legend svg.lw { display: inline; vertical-align: -1px; margin-right: 3px; }
    .legend i { display: inline-block; width: 10px; height: 10px; border-radius: 2px; margin-right: 4px; background: #6b72a8; vertical-align: -1px; }
    .legend i.anomaly { background: #b91c1c; } .legend i.soon { background: #d99a2b; } .legend i.unknown { background: #c9ced8; outline: 1px solid #9aa1b1; }
    details { margin-top: 6px; } table { margin-top: 4px; } td.num, th.num { text-align: right; }
  `],
})
export class DashChartView {
  private router = inject(Router);
  readonly W = 560;
  chart = input.required<Chart>();
  /** Mode export (032 §3.2) : nombres écrits, tableau déplié, aucun lien. */
  exported = input(false);

  sum = computed(() => total(this.chart().bars));
  segs = computed(() => segments(this.chart().bars, this.W));
  /** Segments trop étroits pour leur mot : nommés dans la légende ; un segment vide y est aussi, pour ne rien taire. */
  legend = computed(() => {
    const inside = new Set(this.segs().filter((s) => s.inside).map((s) => s.bar.label));
    return this.chart().bars.filter((b) => !inside.has(b.label));
  });
  private max = computed(() => Math.max(0, ...this.chart().bars.map((b) => b.count)));
  summary = computed(() => `${this.chart().title} : ` + this.chart().bars.map((b) => `${b.label} ${b.count}`).join(', '));

  tone(b: DashBar): string { return tone(b); }
  /** Un segment étroit, sans son mot : son nombre s'écrit dessous (Camille, R2). */
  narrow = computed(() => this.segs().some((s) => !s.inside));
  /** La nuance d'une barre empilée sans état (I3), par rang parmi les barres connues ; null : la couleur de sa classe. */
  fill(b: DashBar): string | null {
    const c = this.chart();
    if (c.kind !== 'empilee' || !graded(c.bars) || b.unknown) return null;
    const known = c.bars.filter((x) => !x.unknown);
    return shade(known.indexOf(b), known.length);
  }
  len(count: number, full: number): number { return barLength(count, this.max(), full); }
  part(b: DashBar): string { return share(b.count, this.sum()); }
  hover(b: DashBar): string { return `${b.label} : ${b.count} (${this.part(b)})` + (this.exported() ? '' : ' · cliquer pour voir la liste'); }
  /** Sous une barre étroite, deux lignes : « T1 » puis l'année (au premier trimestre affiché et à chaque T1), ou deux mots. */
  ticks(label: string, i: number): string[] { return tickLines(label, i === 0 ? null : this.chart().bars[i - 1].label); }
  warn(x: number, y: number): string { return `M${x + 7} ${y - 1}L${x + 14} ${y + 12}H${x}Z M${x + 7} ${y + 4}v3.5 M${x + 7} ${y + 9.5}v.4`; }

  open(b: DashBar): void {
    if (!this.exported()) this.router.navigateByUrl(b.link);
  }
}
