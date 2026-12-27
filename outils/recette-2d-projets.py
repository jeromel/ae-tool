"""Recette 2d sans dépendance Python externe. Compiler l'API en Release avant exécution."""
import json
import socket
import sys
import subprocess
import time
from http.client import HTTPConnection
from urllib.parse import quote
from http.server import BaseHTTPRequestHandler, HTTPServer
from pathlib import Path
from tempfile import TemporaryDirectory
from threading import Thread

API = Path(__file__).resolve().parents[1] / 'backend/src/AeTool.Api/bin/Release/net10.0/AeTool.Api.dll'
HOST = '127.0.0.1'
SOURCE = '/sources/portefeuille-test'


class ProjectService(BaseHTTPRequestHandler):
    def log_message(self, *args):
        pass

    def do_GET(self):
        if self.path.split('?')[0] != '/projects' or self.headers.get('Authorization') != 'Bearer fictif':
            self.send_error(403)
            return
        body = json.dumps({'total': 1, 'items': [self.server.project]}).encode()
        self.send_response(200)
        self.send_header('Content-Type', 'application/json')
        self.send_header('Content-Length', str(len(body)))
        self.end_headers()
        self.wfile.write(body)


def verify(port, source, previous=None):
    def call(path, method='GET', payload=None, expected=200):
        client = HTTPConnection(HOST, port, timeout=15)
        try:
            client.request(method, '/api' + path, json.dumps(payload) if payload else None,
                           {'Content-Type': 'application/json'})
            response = client.getresponse()
            body = response.read()
            if response.status != expected:
                raise RuntimeError(f'{method} {path} : HTTP {response.status}, attendu {expected}. {body[:200]!r}')
            return json.loads(body) if body else None
        finally:
            client.close()

    def compare():
        result = call(SOURCE + '/run', 'POST')
        report = call(SOURCE + '/report?take=1')
        assert report['token'] and len(result['lines']) == 1
        return report['token'], result['lines'][0]

    def apply(token, expected=200, decisions=None):
        return call(SOURCE + '/apply', 'POST', {'reportToken': token, 'decisions': decisions or []}, expected)

    def project(status):
        rows = call('/projects')
        assert len(rows) == 1
        row = rows[0]
        assert (row['externalId'], row['name'], row['status']) == ('P-01', 'Évolution portail', status)
        header = call('/projects/' + quote(row['id'], safe='') + '/page')['project']
        assert (header['id'], header['code'], header['status'], header['name']) == (
            row['id'], row['externalId'], status, row['name'])
        return row['id']

    if previous is not None:
        assert project('Recette') == previous
        _, line = compare()
        assert not line['differences']
        print('Après redémarrage, même fiche et rapprochement sans écart.')
        return previous

    source.project = {'id': '001', 'code': 'P-01', 'title': 'Évolution portail', 'phase': 'Étude'}
    call(SOURCE, 'PUT', {
        'label': 'Projets fictifs', 'kind': 'api', 'secret': 'fictif', 'sourceIsMaster': True,
        'connection': {'url': f'http://localhost:{source.server_port}/projects', 'authMode': 'bearer',
                       'itemsField': 'items', 'totalField': 'total', 'idField': 'id', 'pageSize': '100'},
        'mapping': {'idField': '@id', 'nameField': 'title', 'defaultTypeKey': 'projet',
                    'fields': [{'sourceField': 'code', 'propertyKey': 'project.id', 'label': 'Code projet'},
                               {'sourceField': 'phase', 'propertyKey': 'project.status', 'label': 'Statut du projet'}]}})
    token, _ = compare()
    assert call('/projects') == []
    apply(token, decisions=[{'externalId': '001', 'action': 'creer'}])
    first = project('Étude')
    token, line = compare()
    assert not line['differences']
    apply(token)
    assert project('Étude') == first
    print('Création et rejeu sans doublon vérifiés.')
    source.project['phase'] = 'Réalisation'
    stale, line = compare()
    assert line['differences']
    source.project['phase'] = 'Recette'
    latest, _ = compare()
    apply(stale, expected=409)
    assert project('Étude') == first
    apply(latest)
    assert project('Recette') == first
    print('Rapport périmé refusé. Liste et dossier actualisés sur le même projet.')
    return first


def verify_schedule(port):
    """Option --interface après compilation Angular, avec Playwright et Chromium."""
    from playwright.sync_api import sync_playwright, expect
    from shutil import which
    base = f'http://{HOST}:{port}'
    errors = []
    with sync_playwright() as pw:
        browser = pw.chromium.launch(executable_path=which('chromium'))
        page = browser.new_page(viewport={'width': 1920, 'height': 1080})
        page.on('pageerror', lambda e: errors.append(str(e)))
        page.goto(base + SOURCE, wait_until='networkidle')
        page.get_by_role('tab', name='Planification').press('Enter')
        select = page.get_by_role('combobox', name='Fréquence', exact=True)
        expect(select).to_have_value('disabled')
        select.select_option('weekly')
        save = page.get_by_role('button', name='Enregistrer la fréquence')
        expect(save).to_be_disabled()
        page.get_by_role('checkbox', name='Je confirme que cette source').press('Space')
        expect(save).to_be_in_viewport()
        save.press('Enter')
        expect(page.get_by_text('Planification enregistrée.')).to_be_visible()
        assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
        page.goto(base + '/a-traiter', wait_until='networkidle')
        page.locator('app-scheduled-sources a').first.press('Enter')
        expect(select).to_have_value('weekly')
        select.select_option('disabled')
        save.press('Enter')
        expect(page.get_by_text('Planification enregistrée.')).to_be_visible()
        assert page.request.get(base + '/api/sources/schedules/active').json() == []
        assert not errors, errors
        print('Activation au clavier, retour depuis À traiter et désactivation vérifiés.')


def main():
    if not __debug__:
        raise RuntimeError('Exécuter sans optimisation Python pour conserver les contrôles.')
    if not API.exists():
        raise FileNotFoundError(API)
    with TemporaryDirectory() as folder, HTTPServer((HOST, 0), ProjectService) as source:
        with socket.socket() as sock:
            sock.bind((HOST, 0))
            port = sock.getsockname()[1]
        args = ['dotnet', str(API), '--urls', f'http://{HOST}:{port}', '--Auth:Mode=ouvert',
                '--environment=Development', '--Http:Autoriser=true', '--Logging:LogLevel:Default=Error',
                '--DataPath', str(Path(folder) / 'referentiel.json'),
                '--Sources:Destinations', f'localhost:{source.server_port}']
        if '--interface' in sys.argv:
            web = Path(__file__).resolve().parents[1] / 'frontend/dist/frontend/browser'
            args.extend(['--webroot', str(web)])
        Thread(target=source.serve_forever, daemon=True).start()
        try:
            previous = None
            for _ in range(2):
                with subprocess.Popen(args, cwd=folder) as api:
                    try:
                        for _ in range(150):
                            if api.poll() is not None:
                                raise RuntimeError('Arrêt prématuré de l’API.')
                            try:
                                with socket.create_connection((HOST, port), timeout=1):
                                    break
                            except OSError:
                                time.sleep(.2)
                        else:
                            raise TimeoutError('API indisponible.')
                        if previous is not None and '--interface' in sys.argv:
                            verify_schedule(port)
                        previous = verify(port, source, previous)
                    finally:
                        api.terminate()
                        try:
                            api.wait(timeout=10)
                        except subprocess.TimeoutExpired:
                            api.kill()
                            raise
        finally:
            source.shutdown()


if __name__ == '__main__':
    main()
