import { Component, computed, input } from '@angular/core';
import { preview, type BpmnItem } from './bpmn-reading';

@Component({
  selector: 'app-bpmn-preview',
  template: `
    @for (p of pages(); track p.page) {
      @let n = p.counts;
      <details [open]="pages().length === 1">
        <summary>
          <strong>Déroulement BPMN · {{ p.page || 'Page sans nom' }}</strong>
          <span>{{ n.Task }} tâches · {{ n.Gateway }} passerelles · {{ n.Event }} événements · {{ n.Sequence }} séquences · {{ n.Message }} messages · {{ n.Data }} données</span>
        </summary>
        <p class="muted small">Lecture du dessin avant import. Les flèches indiquent les passages dessinés. La position des lignes ne donne pas un ordre d’exécution.</p>
        @if (p.participants.length) { <p class="small">{{ p.participants.join(' • ') }}</p> }
        <div class="flows">
          <section>
            <h4>Séquences et conditions</h4>
            @for (group of p.sequences; track $index) {
              <div class="outgoing">
                <b>{{ group.from }}</b>
                <div>
                  @for (branch of group.branches; track $index) {
                    <div class="branch">
                      @if (branch.condition) { <span class="condition">{{ branch.condition }}</span> }
                      <span>→</span> {{ branch.to }}
                    </div>
                  }
                </div>
              </div>
            } @empty { <p>Aucune séquence reconnue sur cette page.</p> }
          </section>
          @if (p.messages.length || p.accesses.length) {
            <section>
              @if (p.messages.length) {
                <h4>Messages</h4>
                @for (m of p.messages; track $index) {
                  <p>{{ m.from }} → {{ m.to }} @if (m.label) { <b>· {{ m.label }}</b> }</p>
                }
              }
              @if (p.accesses.length) {
                <h4>Accès aux données</h4>
                @for (a of p.accesses; track $index) {
                  <p>{{ a.task }} <b>{{ a.action }}</b> {{ a.data }}</p>
                }
              }
            </section>
          }
        </div>
      </details>
    }
  `,
  styles: [`
    details { margin:10px 0; border:1px solid var(--line); padding:10px 14px; border-radius:10px; overflow-wrap:anywhere }
    summary { cursor:pointer; color:var(--accent-fort) }
    summary span { margin-left:12px; font-size:.88rem; color:var(--muted) }
    p { margin:5px 0 }
    .flows { display:flex; flex-wrap:wrap; gap:18px; font-size:.9rem; max-height:32vh; overflow:auto }
    section { flex:1 1 270px; min-width:0 }
    section:first-child { flex:2 1 480px }
    h4 { margin:6px 0; color:var(--accent-fort) }
    .outgoing { display:grid; grid-template-columns:40% 1fr; gap:10px; border-top:1px solid var(--line); padding:5px 0 }
    .branch + .branch { margin-top:5px }
    .condition { background:var(--accent-soft); color:var(--accent-fort); border-radius:6px; padding:1px 6px; font-weight:700 }
  `],
})
export class BpmnPreview {
  readonly items = input.required<BpmnItem[]>();
  readonly pages = computed(() => preview(this.items()));
}
