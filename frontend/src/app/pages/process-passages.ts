import { Component, computed, input } from '@angular/core';
import type { FlowColumn } from '../lanes-reading';

interface Step extends FlowColumn { name: string; steps?: Step[] }

@Component({
  selector: 'app-process-passages',
  template: `
    @for (step of steps(); track $index) {
      @if (column().steps?.length) {
        <strong>{{ step.rank ? 'Rang ' + step.rank + ' · ' : '' }}{{ step.name }}</strong>
      }
      @if (step.gateway) { <strong>Passerelle {{ step.gateway }}</strong> }
      @for (p of step.passages; track p.relationId) {
        <div>
          @if (p.condition) { <b>{{ p.condition }}</b> }
          @if (p.isReturn) { <b>↩ Retour vers</b> } @else { → }
          {{ p.targetName || p.targetId }}
          @if (p.rupture) { <span> · Rupture · {{ p.rupture }}</span> }
        </div>
      }
    }
  `,
  styles: [`
    :host { display:block; font-size:max(12px, calc(15px * var(--e, 1))); line-height:1.25; overflow-wrap:anywhere; font-weight:400; color:var(--ink) }
    strong { display:block; color:var(--accent-fort) }
    div { border-top:1px solid var(--line-fort); padding:3px 0 }
    span { color:var(--bad) }
    @media print { :host { font-size:8pt } }
  `],
})
export class ProcessPassages {
  readonly column = input.required<Step>();
  readonly steps = computed(() => this.column().steps?.length ? this.column().steps! : [this.column()]);
}
