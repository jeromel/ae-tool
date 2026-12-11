// Module sans dépendance : il se teste seul sous node --test.
function frDay(iso: string): string { const [y, m, d] = iso.split('-'); return `${d}/${m}/${y}`; }

/** Une échéance en mots (025 §2) : l'état, et sa date quand elle est connue. */
export function deadlineText(state: string | null, date: string | null): string {
  if (!state) return '';
  if (state === 'échéance inconnue') return 'Échéance inconnue';
  const day = date ? frDay(date) : '';
  switch (state) {
    case 'hors support': return day ? `Hors support depuis le ${day}` : 'Hors support';
    case 'dans 12 mois': return day ? `Fin de support le ${day}` : 'Fin de support dans 12 mois';
    default: return day ? `Fin de support le ${day}` : 'Fin de support plus tard';
  }
}
