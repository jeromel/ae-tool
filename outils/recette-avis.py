"""Recette locale après compilation Angular et API Release. Playwright, Chromium et pdftotext requis."""
from pathlib import Path
from tempfile import TemporaryDirectory
from shutil import which
import socket
import secrets
import subprocess
import time
import sys
from playwright.sync_api import sync_playwright, expect

ROOT = Path(__file__).resolve().parents[1]
API = ROOT / 'backend/src/AeTool.Api/bin/Release/net10.0/AeTool.Api.dll'
WEB = ROOT / 'frontend/dist/frontend/browser'


def check(page, base, folder):
    client = page.request
    password = secrets.token_hex(18) + 'Az3!'
    user = dict(login='admin', password=password)
    code = (folder / 'code-installation.txt').read_text(encoding='utf-8-sig').strip()
    headers = {'X-CSRF-TOKEN': client.get(base + '/api/auth/session').json()['csrfToken']}
    assert client.post(base + '/api/auth/setup', headers=headers, data=dict(**user, code=code, name='Responsable test')).ok
    headers = {'X-CSRF-TOKEN': client.get(base + '/api/auth/session').json()['csrfToken']}
    assert client.post(base + '/api/auth/login', headers=headers, data=user).ok
    csrf = client.get(base + '/api/auth/session').json()['csrfToken']
    xml = ROOT / 'exemples/hydreane/hydreane-referentiel.xml'
    assert client.post(base + '/api/import/archimate', data=xml.read_bytes(), headers={'X-CSRF-TOKEN':csrf}).ok
    page.goto(base + '/projets/id-hyd-prj-itsm/pilotage')
    page.get_by_role('link', name='Avis', exact=True).press('Enter')
    def button(name):
        return page.get_by_role('button', name=name, exact=True)
    button('Nouvel avis').click()
    page.get_by_label('Alignement avec').fill('Partiel')
    page.get_by_label('Justification').fill('Le scénario de bascule reste à tester avec les équipes métier.')
    page.get_by_label('Risques', exact=True).fill('Interruption du service pendant la migration.')
    page.get_by_label('Verdict proposé').select_option('defavorable')
    page.get_by_label('Motif défavorable').fill('Exercice de retour arrière manquant')
    button('Enregistrer le brouillon').click()
    button('Rendre l’avis').click()
    expect(button('Confirmer')).to_be_disabled()
    page.get_by_label('J’atteste').check()
    button('Confirmer').click()
    expect(page.get_by_text('La même personne', exact=False)).to_be_visible()
    button('Consigner la décision du comité').click()
    choice = 'Déploiement accepté sur un site pilote uniquement.'
    page.get_by_label('Décision prise').fill(choice)
    page.get_by_label("Qui a tranché").fill("Comité numérique")
    page.get_by_label("Date de la décision").fill("2026-12-10")
    page.get_by_label('J’atteste').check()
    button('Confirmer').click()
    expect(page.get_by_text(choice)).to_be_visible()
    page.reload()
    expect(page.get_by_text(choice)).to_be_in_viewport()
    expect(page.get_by_text("Comité numérique · 10/12/2026")).to_be_visible()
    assert page.evaluate('document.documentElement.scrollWidth <= innerWidth')
    if len(sys.argv) > 1:
        page.screenshot(path=sys.argv[1])
    pdf = folder / 'avis.pdf'
    page.pdf(path=str(pdf), format='A4')
    content = subprocess.check_output(['pdftotext',str(pdf),'-']).decode()
    assert 'Diffusion restreinte' in content and 'Défavorable' in content and 'Version 2' in content
    assert 'site pilote' not in content and 'Nouvel avis' not in content
    export = client.get(base + '/api/export/json').text()
    assert 'Exercice de retour' not in export and 'OpinionId' not in export
    for role in ['lecteur','contributeur']:
        account = client.post(base + '/api/users', headers={'X-CSRF-TOKEN':csrf},
                              data=dict(login=role, name=role, role=role, readScope='tout'))
        assert account.ok
        temporary = account.json()['temporaryPassword']
        context = page.context.browser.new_context(viewport={'width':1920,'height':1080})
        try:
            peer = context.new_page()
            def post_auth(action, data):
                token = peer.request.get(base + '/api/auth/session').json()['csrfToken']
                assert peer.request.post(base + '/api/auth/' + action, data=data,
                                         headers={'X-CSRF-TOKEN':token}).ok
            post_auth('login', dict(login=role, password=temporary))
            post_auth('password', dict(current=temporary, next=secrets.token_hex(18) + 'Ab!4'))
            peer.goto(base + '/projets/id-hyd-prj-itsm/pilotage',wait_until='networkidle')
            link = peer.get_by_role('link', name='Avis', exact=True)
            expect(peer.locator('app-project-header')).to_be_visible()
            if role == 'lecteur':
                expect(link).to_have_count(0)
                assert peer.request.get(base + '/api/avis?projectId=id-hyd-prj-itsm').status == 403
            else:
                link.click()
                expect(peer.get_by_text(choice)).to_be_visible()
                expect(peer.get_by_role('button', name='Consigner la décision du comité')).to_have_count(0)
                peer.get_by_role('button', name='Nouvel avis').click()
                peer.get_by_role('button', name='Enregistrer le brouillon').click()
                expect(peer.get_by_role('button', name='Modifier',exact=True)).to_be_visible()
                expect(peer.get_by_role('button', name='Rendre l’avis')).to_have_count(0)
        finally:
            context.close()
    print('Hydréane · avis, attestation, décision indépendante, relecture, impression et export vérifiés.')


def main():
    if not __debug__:
        raise RuntimeError('Activer les assertions Python.')
    with TemporaryDirectory() as folder, sync_playwright() as pw:
        with socket.socket() as sock:
            sock.bind(('127.0.0.1',0))
            port = sock.getsockname()[1]
        base = f'http://127.0.0.1:{port}'
        args = ['dotnet',str(API),'--urls',base,'--Auth:Mode=local','--environment=Development',
                '--Http:Autoriser=true','--Logging:LogLevel:Default=Error','--webroot',str(WEB),
                '--DataPath',str(Path(folder)/'referentiel.json')]
        with subprocess.Popen(args, cwd=folder, stdout=subprocess.DEVNULL) as api:
            try:
                for _ in range(150):
                    if api.poll() is not None:
                        raise RuntimeError('API indisponible')
                    if (Path(folder)/'code-installation.txt').exists():
                        break
                    time.sleep(.2)
                browser = pw.chromium.launch(executable_path=which('chromium'))
                page = browser.new_page(viewport={'width':1920,'height':1080})
                page.set_default_timeout(8000)
                try:
                    check(page, base, Path(folder))
                finally:
                    browser.close()
            finally:
                api.terminate()


if __name__ == '__main__':
    main()
