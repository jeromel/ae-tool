interface Decisions {
  token: string;
  differentNames: boolean;
  keep: { id: string };
  retire: { id: string };
  impactConflicts: { projectId: string }[];
}

/** Les choix appartiennent à un seul aperçu. Une case ou un projet oublié interdit la confirmation. */
export function mergeRequest(review: Decisions | null, confirmed: boolean, choices: ReadonlyMap<string, string>) {
  if (!review?.token || (review.differentNames && !confirmed)) return null;
  const { token, keep, retire, impactConflicts } = review;
  if (choices.size !== impactConflicts.length || !impactConflicts.every(({ projectId }) => {
    const chosen = choices.get(projectId);
    return chosen === keep.id || chosen === retire.id;
  })) return null;
  return { token, keep: keep.id, retire: retire.id, confirmDifferentNames: confirmed, impactChoices: Object.fromEntries(choices) };
}
