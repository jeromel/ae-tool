export interface Envisioned { id: string; name: string; typeKey: string; typeLabel: string; }
export interface Change { id: string; op: string; serverReplacement: boolean; replacementId?: string | null; target: string; label: string; issue: string | null; note: string | null; }
export interface Step { id: string; name: string; order: number; date: string | null; status: string; awaiting?: boolean; published?: boolean; changes: Change[]; issues: any[]; }
export interface Scenario {
  id: string; projectId: string; name: string; description: string | null; status: string;
  start: { scenarioId: string; stepId: string; label: string } | null; envisioned: Envisioned[]; steps: Step[];
  fieldReturn?: { originScenarioId: string; originStepId: string; originScenario: string | null; author: string; interventionOn: string } | null;
  createdBy: string; updatedBy: string | null; updatedAt: string | null;
}
