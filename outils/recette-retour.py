"""S2 : un ancien dossier revient avec son ancien trousseau. Vrai processus, arrêts brutaux, Chromium. Données fictives.

Usage : python3 outils/recette-retour.py [capture-page-fermee.png capture-comptes.png]
"""
from hashlib import sha256
from pathlib import Path
from queue import Queue, Empty
from shutil import copytree, rmtree, which
from tempfile import TemporaryDirectory
from threading import Thread
import os
import pty
import random
import re
import socket
import subprocess
import sys
import time
from playwright.sync_api import expect, sync_playwright
from recette_locale import API, WEB

PASSWORDS = {'admin': 'Administrateur-2030', 'ex.admin': 'Ancien-compte-2030'}


class Post:
    def __init__(self, root):
        self.root = Path(root)
        for name in ('donnees', 'cles', 'reperes'):
            (self.root / name).mkdir(mode=0o700)
        with socket.socket() as sock:
            sock.bind(('127.0.0.1', 0))
            self.port = sock.getsockname()[1]
        self.base = f'http://127.0.0.1:{self.port}'
        self.api = None

    def args(self):
        return [f"--DataPath={self.root / 'donnees' / 'referentiel.ae'}", f"--Storage:KeyDirectory={self.root / 'cles'}",
                f"--Storage:WitnessDirectory={self.root / 'reperes'}", '--Auth:Mode=local', '--Http:Autoriser=true',
                f'--urls={self.base}', f'--webroot={WEB}', '--Logging:LogLevel:Default=Error']

    def start(self, *more):
        self.api, self.lines = self.window(*self.args(), *more)
        for _ in range(200):
            assert self.api.poll() is None, self.console()
            with socket.socket() as sock:
                if sock.connect_ex(('127.0.0.1', self.port)) == 0:
                    return
            time.sleep(.05)
        raise RuntimeError('Démarrage trop long')

    def window(self, *args):
        """Lance l'outil dans un vrai terminal : codes et mots de passe refusent une sortie redirigée."""
        master, slave = pty.openpty()
        process = subprocess.Popen(['dotnet', str(API), *args], cwd=self.root, stdin=slave, stdout=slave, stderr=slave, env={**os.environ, 'TERM': 'dumb'})
        os.close(slave)
        lines = Queue()

        def read():
            try:
                while data := os.read(master, 4096):
                    lines.put(data.decode('utf-8', 'replace'))
            except OSError:
                pass
            os.close(master)
        Thread(target=read, daemon=True).start()
        return process, lines

    def console(self, wait=.4):
        text = ''
        try:
            while True:
                text += self.lines.get(timeout=wait)
        except Empty:
            return text

    def stop(self, brutal=False):
        if self.api:
            (self.api.kill if brutal else self.api.terminate)()
            self.api.wait(15)
            self.api = None

    def resume(self, *more):
        process, self.lines = self.window(*self.args(), '--reprendre-etat', *more)
        return process.wait(60), self.console()

    def photo(self, name):
        for d in ('donnees', 'cles'):
            copytree(self.root / d, self.root / name / d)

    def put(self, name):
        for d in ('donnees', 'cles'):
            rmtree(self.root / d)
            copytree(self.root / name / d, self.root / d)

    def prints(self):
        return {str(f.relative_to(self.root)): sha256(f.read_bytes()).hexdigest()
                for d in ('donnees', 'cles') for f in sorted((self.root / d).rglob('*')) if f.is_file()}


def call(context, base, method, path, body=None):
    token = context.request.get(base + '/api/auth/session').json().get('csrfToken')
    return getattr(context.request, method)(base + '/api' + path, headers={'X-CSRF-TOKEN': token or ''}, data=body or {})


def login(context, base, name, password):
    return call(context, base, 'post', '/auth/login', {'login': name, 'password': password})


def check(post, browser, shots):
    base = post.base
    post.start('--Storage:InitializeProtected=true')
    code = re.search(r'[A-Z0-9]{4}-[A-Z0-9]{4}-[A-Z0-9]{4}', post.console(1.5))
    assert code, 'Code de première connexion absent'
    admin = browser.new_context(viewport={'width': 1920, 'height': 1080}, device_scale_factor=2)
    assert call(admin, base, 'post', '/auth/setup', {'code': code[0], 'login': 'admin', 'name': 'Admin fictif', 'password': PASSWORDS['admin']}).ok
    assert login(admin, base, 'admin', PASSWORDS['admin']).ok
    made = call(admin, base, 'post', '/users', {'login': 'ex.admin', 'name': 'Ancien fictif', 'role': 'administrateur'}).json()
    former = browser.new_context()
    assert login(former, base, 'ex.admin', made['temporaryPassword']).ok
    assert call(former, base, 'post', '/auth/password', {'current': made['temporaryPassword'], 'next': PASSWORDS['ex.admin']}).ok
    post.stop()

    # 1. Arrêts brutaux pendant des enregistrements : jamais de fausse alerte, jamais de blocage.
    rng = random.Random(7)
    known = 0
    for turn in range(6):
        post.start()
        context = browser.new_context()
        assert login(context, base, 'admin', PASSWORDS['admin']).ok
        kept = sum(o['name'].startswith('Fictif') for o in call(context, base, 'get', '/objects?q=Fictif').json()['items'])
        assert kept >= known, f'Enregistrement confirmé perdu : {kept} < {known}'
        known = kept
        token = context.request.get(base + '/api/auth/session').json()['csrfToken']
        end = time.time() + .3 + rng.random() * .4
        killer = Thread(target=lambda: (time.sleep(max(0, end - time.time())), post.api.kill()))
        killer.start()
        try:
            while True:
                r = context.request.post(base + '/api/objects', headers={'X-CSRF-TOKEN': token}, data={'typeKey': 'application', 'name': f'Fictif {turn}-{known}'}, timeout=3000)
                assert r.ok, r.text()
                known += 1
        except AssertionError:
            raise
        except Exception:
            pass
        killer.join()
        post.stop()
        context.close()
    print(f'Six arrêts brutaux pendant des enregistrements : aucune fausse alerte, {known} saisies confirmées retrouvées.')

    # 2. Le couple est copié, un accès est retiré, puis l'ancien couple revient.
    post.photo('ancien')
    post.start()
    who = next(u for u in call(admin, base, 'get', '/users').json() if u['login'] == 'ex.admin')
    assert call(admin, base, 'put', '/users/' + who['id'], {'name': who['name'], 'role': who['role'], 'disabled': True}).ok
    assert former.request.get(base + '/api/objects').status == 401
    post.stop()
    post.put('ancien')
    before = post.prints()
    post.start()
    told = post.console()
    assert 'fermé' in told and 'ne fait pas suite' in told and '--reprendre-etat' in told and str(post.root) not in told, told
    page = admin.new_page()
    page.goto(base + '/projets')
    expect(page.get_by_role('heading', name='Consultation suspendue')).to_be_visible()
    if shots:
        page.screenshot(path=shots[0])
    for context in (admin, former):
        for path in ('/api/objects', '/api/export/json', '/api/auth/session', '/api/health'):
            assert context.request.get(base + path).status == 503
    assert former.request.post(base + '/api/auth/login', data={'login': 'ex.admin', 'password': PASSWORDS['ex.admin']}).status == 503
    post.stop()
    assert post.prints() == before, 'Un fichier a changé pendant la fermeture'
    print('Ancien couple remis : outil fermé avant tout accès, fichiers intacts à l’octet près.')

    # 3. La reprise se fait sur la machine, avec une raison, et ne rend qu'un accès.
    assert post.resume()[0] == 2 and post.resume('--Raison=inconnu')[0] == 3 and post.prints() == before
    status, text = post.resume('--Raison=restauration', '--Administrateur=admin')
    assert status == 0, text
    temporary = re.search(r'une seule fois : (\S+)', text)[1]
    post.start()
    for context, name in ((admin, 'admin'), (former, 'ex.admin')):
        assert context.request.get(base + '/api/objects').status == 401, 'Ancienne session acceptée : ' + name
        fresh = browser.new_context()
        assert login(fresh, base, name, PASSWORDS[name]).status == 401, 'Ancien mot de passe accepté : ' + name
        fresh.close()
    assert login(admin, base, 'admin', temporary).ok
    assert call(admin, base, 'post', '/auth/password', {'current': temporary, 'next': 'Nouveau-depart-2031'}).ok
    page.goto(base + '/')
    page.get_by_role('link', name='Revoir les comptes').click()
    row = page.get_by_role('row').filter(has_text='ex.admin')
    expect(row.get_by_text('À revoir')).to_be_visible()
    if shots:
        page.screenshot(path=shots[1])
    row.get_by_role('button', name='Confirmer le compte ex.admin').click()
    expect(page.get_by_role('link', name='Revoir les comptes')).to_have_count(0)
    expect(row.get_by_text('Actif')).to_be_visible()
    post.stop()
    print('Reprise sur la machine : anciennes sessions et anciens mots de passe refusés, comptes revus à l’écran.')

    # 4. Second retour encore vu. Repère remis avec le couple : limite annoncée, aucune alerte.
    post.put('ancien')
    assert post.resume()[0] == 2, 'Second retour non détecté'
    rmtree(post.root / 'reperes')
    (post.root / 'reperes').mkdir(mode=0o700)
    status, text = post.resume()
    assert status == 2 and 'aucun repère' in text, text
    print('Second retour détecté, repère effacé détecté.')
    print('Limite attendue : un repère remis en même temps que le couple ne se voit pas.')


if __name__ == '__main__':
    if not __debug__:
        raise RuntimeError('Activer les assertions Python.')
    with TemporaryDirectory() as folder, sync_playwright() as pw:
        post = Post(folder)
        browser = pw.chromium.launch(executable_path=which('chromium'))
        try:
            check(post, browser, sys.argv[1:3])
        finally:
            post.stop(brutal=True)
            browser.close()
