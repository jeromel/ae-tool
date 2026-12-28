"""Serveur isolé avec compte administrateur éphémère pour les recettes Chromium."""
from pathlib import Path
from tempfile import TemporaryDirectory
from shutil import which
import socket
import secrets
import subprocess
import time
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parents[1]
API = ROOT / 'backend/src/AeTool.Api/bin/Release/net10.0/AeTool.Api.dll'
WEB = ROOT / 'frontend/dist/frontend/browser'


def connect(page, base, folder):
    client = page.request
    password = secrets.token_hex(18) + 'Az3!'
    user = dict(login='admin', password=password)
    code = (folder / 'code-installation.txt').read_text(encoding='utf-8-sig').strip()
    headers = {'X-CSRF-TOKEN': client.get(base + '/api/auth/session').json()['csrfToken']}
    assert client.post(base + '/api/auth/setup', headers=headers, data=dict(**user, code=code, name='Responsable test')).ok
    headers = {'X-CSRF-TOKEN': client.get(base + '/api/auth/session').json()['csrfToken']}
    assert client.post(base + '/api/auth/login', headers=headers, data=user).ok
    csrf = client.get(base + '/api/auth/session').json()['csrfToken']
    return csrf


def run(check, scale=1):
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
                page = browser.new_page(viewport={'width':1920,'height':1080}, device_scale_factor=scale)
                page.set_default_timeout(8000)
                try:
                    csrf = connect(page, base, Path(folder))
                    check(page, base, Path(folder), csrf)
                finally:
                    browser.close()
            finally:
                api.terminate()
