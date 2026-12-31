import { Component, computed, input, model } from '@angular/core';
import { differences, type Removed, type Withdrawal } from './drawing-reconciliation';

@Component({
  selector: 'app-drawing-changes',
  template: `
    @let d = counts();
    @if (d.added || d.changed || d.kept || d.removed || data().withdrawals?.length) {
      <section>
        <h3>Écarts avec le dessin précédent</h3>
        <p>{{ d.added }} nouveaux · {{ d.changed }} modifiés · {{ d.removed }} retirés du dessin · {{ d.kept }} inchangés</p>
        @for (page of data().removed; track page.pageId) {
          <details>
            <summary>{{ page.viewName }} · {{ page.shapes.length }} forme(s) et {{ page.links }} flèche(s) disparues</summary>
            @if (page.shapes.length) { <p>{{ page.shapes.join(' · ') }}</p> }
          </details>
        }
        @if (d.removed || data().withdrawals?.length) {
          <p>Les objets du référentiel sont conservés. Seuls les liens cochés seront archivés à l’import.</p>
        }
        @if (data().withdrawals?.length) {
          <fieldset [disabled]="busy()">
            <legend>Liens disparus ou modifiés</legend>
            @for (link of data().withdrawals; track link.token) {
              <label>
                <input type="checkbox" [disabled]="!!link.blocked" [checked]="!link.blocked && checked().has(link.token)"
                  (change)="toggle(link)" />
                <span>{{ link.blocked ? 'Conserver' : 'Archiver' }} · {{ link.page }} · {{ link.kind }} · <b>{{ link.label }}</b>
                  @if (link.blocked) { <span class="warn"> · {{ link.blocked }}</span> }
                </span>
              </label>
            }
          </fieldset>
          <p class="small muted">La session ne mémorise pas les retraits. Vérifiez-les à nouveau après une reprise ou un changement de version.</p>
        }
      </section>
    }
  `,
  styles: [`
    section { border-left:3px solid var(--accent); background:var(--surface); padding:10px 14px; margin:12px 0; overflow-wrap:anywhere }
    h3,p { margin:4px 0 }
    summary { cursor:pointer }
    fieldset { margin:8px 0; border:1px solid var(--line); max-height:260px; overflow:auto; min-width:0 }
    label { display:flex; align-items:baseline; gap:8px; padding:4px 0 }
  `],
})
export class DrawingChanges {
  readonly data = input.required<{items: {change?: string | null}[]; removed?: Removed[]; withdrawals?: Withdrawal[]}>();
  readonly checked = model.required<Set<string>>();
  readonly busy = input(false);
  readonly counts = computed(() => differences(this.data().items, this.data().removed));

  toggle(link: Withdrawal) {
    if (this.busy() || link.blocked) return;
    const next = new Set(this.checked());
    if (next.has(link.token)) next.delete(link.token);
    else next.add(link.token);
    this.checked.set(next);
  }
}
