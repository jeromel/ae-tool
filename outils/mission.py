"""Préparer une mission interéquipes et signaler les fichiers communs sans écrire dans Git."""
import argparse
from pathlib import Path
import runpy
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]


def git(root, *args):
    return subprocess.check_output(['git', *args], cwd=root)


def commit(root, ref):
    return git(root, 'rev-parse', '--verify', '--end-of-options', ref + '^{commit}').decode().strip()


def changed(root, base, tip):
    # Inclure les deux chemins d'un renommage, même si le contenu ne change pas.
    raw = git(root, 'diff', '--name-only', '-z', '--no-renames', base, tip, '--')
    return set(raw.split(b'\0')) - {b''}


def overlaps(root, left, right):
    left, right = commit(root, left), commit(root, right)
    common = git(root, 'merge-base', left, right).decode().strip()
    return sorted(changed(root, common, left) & changed(root, common, right))


def snapshot(root):
    checks = runpy.run_path(str(root / 'outils/verifier-avancement.py'))
    text = (root / 'docs/avancement.md').read_text(encoding='utf-8')
    score = checks['verifier'](text)
    rows = checks['tableau'](text.split('## Critères de fin R2')[1].split('## Correspondance R1 → R2')[0])
    return score, {key: (goal, state, proof) for key, goal, state, proof in rows}


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('jalon', nargs='?', help='Identifiant du tableau, par exemple R2-A')
    parser.add_argument('--mode', choices=['recette', 'realisation'], default='recette')
    parser.add_argument('--comparer', nargs=2, metavar=('BRANCHE_A', 'BRANCHE_B'),
                        help='Comparer uniquement les commits déjà présents localement')
    args = parser.parse_args()
    if args.comparer:
        if args.jalon:
            parser.error('Comparer les branches séparément de la génération de mission.')
        common = overlaps(ROOT, *args.comparer)
        if common:
            print('Fichiers communs à examiner avant intégration')
            for path in common:
                print(ascii(path.decode('utf-8', errors='replace')))
            return 1
        print('Aucun fichier commun détecté dans les commits. Vérifier les contrats et rejouer les tests.')
        return 0
    score, rows = snapshot(ROOT)
    print(score)
    if not args.jalon:
        for key, (goal, state, _) in rows.items():
            if state != 'Vérifié':
                print(f'{key} · {state} · {goal}')
        return 0
    if args.jalon not in rows:
        parser.error('Identifiant absent du suivi. Lancer sans argument pour les jalons ouverts.')
    if git(ROOT, 'status', '--porcelain', '--untracked-files=no', '--', 'docs/avancement.md', 'outils/verifier-avancement.py'):
        parser.error('Le suivi ou son contrôle a changé localement. Produire la mission depuis une révision validée.')
    goal, state, proof = rows[args.jalon]
    task = ('Recette indépendante. Préserver le produit. Ajouter uniquement des tests dédiés dans des fichiers convenus.'
            if args.mode == 'recette' else
            'Réalisation. Limiter les modifications au périmètre de fichiers convenu et fournir les tests associés.')
    print(f"""
# AE Tool · {args.jalon} · {state}
Révision de départ commune : {commit(ROOT, 'HEAD')}
Objectif : {goal}
Preuve ou écart actuel : {proof}

{task}
Lire AGENTS.md et docs/equipes.md. Vérifier le commit de départ.
Avant écriture, convenir de la branche, des fichiers réservés et de l’intégrateur.
Respecter les quatre lots et les critères de docs/avancement.md.
Travailler sur données fictives. Garder les échanges SOFIA privés.
Livrer sur la branche dédiée le diff, les tests rejouables, les limites et les décisions à arbitrer.
L’intégrateur seul actualise les compteurs après vérification de l’ensemble.""")
    return 0


if __name__ == '__main__':
    try:
        sys.exit(main())
    except (ValueError, OSError, subprocess.CalledProcessError) as error:
        print(f'Mission impossible · {error}', file=sys.stderr)
        sys.exit(2)
