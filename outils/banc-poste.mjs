// Exécution séquentielle, dans un nouveau processus .NET pour chaque mesure.
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const cwd = fileURLToPath(new URL('../backend/tests/AeTool.Tests/', import.meta.url));

function dotnet(args) {
  const result = spawnSync('dotnet', args, { cwd, encoding: 'utf8', windowsHide: true });
  if (result.status !== 0) {
    console.error(args[0] === 'build'
      ? 'Compilation impossible. Vérifier le SDK et lancer dotnet build backend/tests/AeTool.Tests -c Release.'
      : 'Échec de la recette. Vérifier les ressources et le nettoyage du dossier temporaire ae-banc-.');
    process.exit(1);
  }
  return result.stdout.trim();
}

if (process.argv.length !== 2) {
  console.error('Usage : node outils/banc-poste.mjs sans argument.');
  process.exit(2);
}
dotnet(['build', '-c', 'Release']);
for (const size of [6, 50]) {
  const runs = [];
  for (let trial = 1; trial <= 3; trial++) {
    console.error(`Graphe fictif de ${size} Mo, essai ${trial}/3`);
    const output = dotnet(['run', '-c', 'Release', '--no-build', '--no-launch-profile', '--', '--banc-poste', String(size)]);
    let row;
    try { row = JSON.parse(output); } catch { /* Ne pas recopier une sortie inattendue. */ }
    if (row?.verified !== true || row.target !== size * 1_000_000 ||
        !['seed', 'bytes', 'encryptedBytes', 'objects', 'links', 'journal', 'openMs', 'backupMs',
          'writeMs', 'restoreMs', 'peakBytes'].every(key => Number.isSafeInteger(row[key]) && row[key] >= 0)
        || runs.some(r => ['seed', 'bytes', 'objects', 'links', 'journal'].some(key => r[key] !== row[key]))) {
      console.error('Mesure absente ou incohérente. Série interrompue.');
      process.exit(1);
    }
    runs.push(row);
  }
  const { seed, bytes, encryptedBytes, objects, links, journal } = runs[0];
  const stats = key => {
    const [min, median, max] = runs.map(r => r[key]).sort((a, b) => a - b);
    return { min, median, max };
  };
  console.log(JSON.stringify({ seed, bytes, encryptedBytes, objects, links, journal, runs: runs.length,
    openMs: stats('openMs'), backupMs: stats('backupMs'), writeMs: stats('writeMs'),
    restoreMs: stats('restoreMs'), peakBytes: stats('peakBytes').max, verified: true }));
}
