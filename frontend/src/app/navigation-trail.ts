/** Historique de travail en mémoire. Les filtres remplacent la dernière étape. */
export interface Visit { url: string; key: string; label: string }

export function visit(path: string, url: string, subject?: string): Visit {
  const [, area, id, sub] = path.split('/');
  const labels: Record<string, string> = {
    '': 'Accueil', referentiel: 'Tous les objets', objets: id === 'nouveau' ? 'Nouvel objet' : 'Fiche',
    projets: sub === 'pilotage' ? (new URLSearchParams(url.split('?')[1]).get('vue') === 'etude' ? 'Choix et calendrier' : 'Objectif et impacts') : sub === 'page' ? 'Architecture par jalon' : id ? 'Dossier projet' : 'Projets',
    'donnees-personnelles': 'Données personnelles et sensibles',
    journal: 'Journal',
    applications: 'Applications', flux: 'Flux', donnees: 'Données', infrastructure: id === 'acces-a-distance' ? 'Accès à distance' : 'Infrastructure',
    chaines: 'Chaînes et processus', processus: sub ? 'Couloirs' : 'Processus', parcours: 'Parcours',
    impact: 'Analyse d’impact', vues: 'Cartographies', capacites: 'Capacités', tableaux: 'Tableaux de bord',
    portefeuille: id ? 'Évaluation' : 'Portefeuille', matrices: 'Matrices', qualite: 'Qualité',
    'a-traiter': 'À traiter', 'mes-saisies': 'Mes saisies', validations: 'À valider',
  };
  return { url, key: area === 'impact' ? path + ':' + (subject ?? '') : path, label: labels[area] ?? '' };
}

export function advance(history: Visit[], next: Visit): Visit[] {
  if (!next.label) return [];
  if (next.key === '/') return [next];
  const index = history.findIndex(v => v.key === next.key);
  return [...(index < 0 ? history : history.slice(0, index)), next].slice(-12);
}
