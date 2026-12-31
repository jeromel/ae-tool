"""Recette locale après compilation Angular et API Release. Playwright, Chromium et pdftotext requis."""
import secrets
import subprocess
import sys
from playwright.sync_api import expect
from recette_locale import ROOT, run


def check(page, base, folder, csrf):
    client = page.request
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


if __name__ == '__main__':
    run(check)
