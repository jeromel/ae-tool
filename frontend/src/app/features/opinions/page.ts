import { Component, effect, inject, input, untracked } from '@angular/core';
import { DatePipe, KeyValuePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { ProjectHeader } from '../../pages/project-header';
import { Opinion, OpinionStore, OpinionText, labels, verdicts } from './store';

@Component({
  imports: [ProjectHeader, FormsModule, DatePipe, KeyValuePipe],
  providers: [OpinionStore],
  templateUrl: './page.html',
  styleUrl: './page.css',
})
export class OpinionPage {
  readonly id = input.required<string>();
  readonly s = inject(OpinionStore);
  readonly verdicts = verdicts;
  readonly labels = labels;
  edit?: OpinionText;
  draft?: Opinion;
  action = '';
  attested = false;
  reason = '';
  choice = '';
  decidedBy = '';
  decidedOn = '';
  jeton = '';
  notice = '';

  constructor() {
    effect(() => {
      const id = this.id();
      untracked(() => this.reload(id));
    });
  }
  scenario() {
    return this.s.scenarios().find((x) => x.id === this.s.scenarioId);
  }
  reload(id: string, scenario = '') {
    this.cancel();
    this.notice = '';
    this.s.project.set('');
    this.s.scenarios.set([]);
    void this.s.load(id, scenario);
  }
  cancel() {
    this.action = this.decidedBy = this.decidedOn = this.choice = this.reason = '';
    this.attested = false;
    this.edit = this.draft = undefined;
    this.s.error.set('');
  }
  prepare(row?: Opinion) {
    this.cancel();
    this.notice = '';
    this.draft = row;
    this.edit = structuredClone(row?.text ?? {});
    this.edit.reservations ??= [];
    this.edit.verdict ??= undefined;
  }
  start(action: string) {
    this.cancel();
    this.notice = '';
    this.action = action;
    if (action === 'comite')
      this.jeton = Array.from(crypto.getRandomValues(new Uint8Array(16)), (x) =>
        x.toString(16).padStart(2, '0'),
      ).join('');
  }
  async save() {
    const text = this.edit;
    if (!text) return;
    if (text.reservations?.some((r) => !r.deadline)) {
      this.s.error.set('Renseignez l’échéance de chaque réserve ou retirez la ligne.');
      return;
    }
    if (
      (await this.s.submit('/avis', {
        projectId: this.id(),
        scenarioId: this.s.scenarioId || null,
        id: this.draft?.id,
        version: this.draft?.version ?? 0,
        text: { ...text, verdict: text.verdict || null },
      })) &&
      this.edit === text
    ) {
      this.edit = this.draft = undefined;
      if (!this.s.error()) this.notice = 'Brouillon enregistré.';
    }
  }
  async confirm(row: Opinion) {
    const action = this.action;
    if (!action || (action !== 'abandonner' && (!this.s.validate() || !this.attested))) return;
    const committee = action === 'comite';
    const ok = committee
      ? await this.s.submit(
          '/decisions',
          {
            decision: {
              subject: this.s.project(),
              choice: this.choice,
              decidedBy: this.decidedBy.trim() || null,
              decidedOn: this.decidedOn || null,
              nature: 'à préciser',
              links: [this.id()],
              opinionId: row.id,
            },
            statut: 'actee',
            atteste: true,
            jeton: this.jeton,
          },
          row.id,
        )
      : await this.s.submit(
          '/avis/' + encodeURIComponent(row.id) + '/' + action,
          { version: row.version, token: row.token, attested: this.attested, reason: this.reason },
          row.id,
        );
    this.attested = false;
    if (ok) {
      this.action = '';
      if (!this.s.error()) this.notice = committee ? 'Décision consignée.' : 'Avis mis à jour.';
    }
  }
  print() {
    window.print();
  }
}
