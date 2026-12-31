# S3 : qualifier l'outil protégé sur un poste Windows, puis reprendre ses données sur un second poste.
# Données fictives seulement. Guide pas à pas : docs\recette-windows.md. Aucun droit d'administrateur nécessaire.
# Usage : .\outils\recette-windows.ps1 -Etape Poste1 [-Outil CHEMIN] [-Mesures]
#         .\outils\recette-windows.ps1 -Etape Poste2 -Colis DOSSIER -Secours FICHIER.pfx [-Outil CHEMIN]
#         .\outils\recette-windows.ps1 -Etape Nettoyer
param(
    [Parameter(Mandatory = $true)][ValidateSet('Poste1', 'Poste2', 'Nettoyer')][string]$Etape,
    [string]$Outil, [string]$Colis, [string]$Secours, [string]$Dossier, [switch]$Mesures
)
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
if ($ExecutionContext.SessionState.LanguageMode -ne 'FullLanguage') { throw 'PowerShell est bridé sur ce poste (langage restreint). Le signaler à la DSI : la recette ne peut pas tourner ici.' }
Add-Type -AssemblyName System.Net.Http
$SousWindows = [Environment]::OSVersion.Platform -eq 'Win32NT'
$Temoin = 'recette-ae-tool.json'
$Marque = 'MARQUEUR-FICTIF'
# Mots de passe fictifs et publics : l'outil n'écoute que sur ce poste, le temps de la recette.
$Mdp = @{ admin = 'Recette-fictive-2030'; lecteur = 'Lecture-fictive-2030'; retire = 'Retrait-fictif-2030' }
$Resultats = New-Object System.Collections.ArrayList
$script:Processus = $null
$script:Version = [ordered]@{ nom = ''; empreinte = '' }

if (-not $Dossier) {
    $base = [Environment]::GetFolderPath('LocalApplicationData')
    $Dossier = Join-Path $base "AeTool-Recette-$Etape"
    if ($Etape -eq 'Nettoyer') { $Dossier = $null }
}

# --- Résultats -------------------------------------------------------------------------------------------------------

function Noter([string]$Etat, [string]$Controle, [string]$Detail = '') {
    [void]$Resultats.Add([ordered]@{ etat = $Etat; controle = $Controle; detail = $Detail })
    $couleur = switch ($Etat) { 'OK' { 'Green' } 'ECART' { 'Red' } default { 'Yellow' } }
    $texte = "[$Etat] $Controle"
    if ($Detail) { $texte += " · $Detail" }
    Write-Host $texte -ForegroundColor $couleur
}

function Verifier([string]$Controle, [bool]$Vrai, [string]$Detail = '') {
    Noter $(if ($Vrai) { 'OK' } else { 'ECART' }) $Controle $Detail
}

# Sans ce contrôle, la suite n'aurait pas de sens : la recette s'arrête et garde ce qui est déjà constaté.
function Exiger([string]$Controle, [bool]$Vrai, [string]$Detail = '') {
    Verifier $Controle $Vrai $Detail
    if (-not $Vrai) { throw "Recette arrêtée : $Controle." }
}

function Ecrire-Resultats([bool]$Complet) {
    $ecarts = @($Resultats | Where-Object { $_.etat -eq 'ECART' }).Count
    if (-not $Mesures -and $Complet) { Noter 'NON ESSAYE' 'Mesures à 6 et 50 Mo' 'relancer avec -Mesures sur un poste équipé' }
    $manques = @($Resultats | Where-Object { $_.etat -eq 'NON ESSAYE' }).Count
    $verdict = if (-not $Complet) { 'INTERROMPU' } elseif ($ecarts) { 'ECARTS' } elseif (-not $SousWindows) { 'ESSAI HORS WINDOWS, NE QUALIFIE RIEN' }
        elseif ($manques) { 'PREUVES INCOMPLETES' } else { 'CONFORME' }
    $bilan = [ordered]@{
        etape = $Etape; date = (Get-Date).ToString('yyyy-MM-dd'); systeme = [Environment]::OSVersion.Version.ToString()
        powershell = $PSVersionTable.PSVersion.ToString(); outil = $script:Version; verdict = $verdict; controles = $Resultats
    }
    $fichier = Join-Path $Dossier "resultat-$($Etape.ToLower()).json"
    [IO.File]::WriteAllText($fichier, (ConvertTo-Json $bilan -Depth 6), (New-Object Text.UTF8Encoding $false))
    Write-Host ''
    Write-Host "Verdict $Etape : $verdict · $($Resultats.Count) contrôles, $ecarts écart(s), $manques non essayé(s)."
    Write-Host "Résultat à transmettre : $fichier (ni nom de poste, ni compte, ni chemin)."
}

# --- Dossiers et droits ----------------------------------------------------------------------------------------------

function Creer-Prive([string]$Chemin) {
    [void][IO.Directory]::CreateDirectory($Chemin)
    if ($SousWindows) {
        $sid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
        & icacls.exe $Chemin /inheritance:r /grant:r "*${sid}:(OI)(CI)F" /Q | Out-Null
        if ($LASTEXITCODE) { throw 'Droits du dossier non modifiables. Choisir un autre emplacement avec -Dossier, sur un disque NTFS.' }
    }
    else { & chmod 700 $Chemin }
}

# Vrai si un compte autre que celui de la session, le système et les administrateurs a un droit, ou un droit d'écriture.
function Ouvert-AuxAutres([string]$Chemin, [switch]$EnEcriture) {
    $admis = @([Security.Principal.WindowsIdentity]::GetCurrent().User.Value, 'S-1-5-18', 'S-1-5-32-544', 'S-1-3-0', 'S-1-3-4')
    $ecrire = [Security.AccessControl.FileSystemRights]'WriteData, AppendData, Delete, DeleteSubdirectoriesAndFiles, ChangePermissions, TakeOwnership'
    $acces = Get-Acl -LiteralPath $Chemin
    if ($admis -notcontains $acces.GetOwner([Security.Principal.SecurityIdentifier]).Value) { return $true }
    foreach ($regle in $acces.GetAccessRules($true, $true, [Security.Principal.SecurityIdentifier])) {
        # Droits génériques (GENERIC_WRITE, GENERIC_ALL) : hors de l'énumération, donc testés par leur valeur.
        $masque = [int64]$regle.FileSystemRights -band 0xFFFFFFFFL
        if ($regle.AccessControlType -eq 'Allow' -and $admis -notcontains $regle.IdentityReference.Value -and
            (-not $EnEcriture -or ($masque -band [int64]$ecrire) -or ($masque -band 0x50000000L))) { return $true }
    }
    return $false
}

function Copier-Prive([string]$De, [string]$Vers) {
    Creer-Prive $Vers
    foreach ($element in Get-ChildItem -LiteralPath $De -Force) { Copy-Item -LiteralPath $element.FullName -Destination $Vers -Recurse -Force }
}

# Un antivirus peut tenir un fichier un instant après l'arrêt de l'outil.
function Effacer([string]$Chemin) {
    foreach ($e in @(Get-Item -LiteralPath $Chemin -Force) + @(Get-ChildItem -LiteralPath $Chemin -Recurse -Force)) {
        if ($e.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Lien ou jonction dans le dossier de recette : rien n''est effacé. L''examiner à la main.' }
    }
    for ($essai = 1; ; $essai++) {
        # Le contenu, puis la trace, puis le dossier : un effacement coupé se reprend avec Nettoyer.
        try {
            Get-ChildItem -LiteralPath $Chemin -Force | Where-Object { $_.Name -ne $Temoin } | Remove-Item -Recurse -Force
            Remove-Item -LiteralPath $Chemin -Recurse -Force
        }
        catch { if ($essai -ge 10 -and (Test-Path -LiteralPath $Chemin)) { throw } }
        if (-not (Test-Path -LiteralPath $Chemin)) { return }
        if ($essai -ge 10) { throw 'Dossier encore utilisé par un autre programme.' }
        Start-Sleep -Milliseconds 300
    }
}

function Remplacer([string]$De, [string]$Vers) {
    Effacer $Vers
    Copier-Prive $De $Vers
}

function Empreintes([string]$Racine) {
    $prefixe = (Get-Item -LiteralPath $Racine).FullName.Length + 1
    $table = [ordered]@{}
    foreach ($f in Get-ChildItem -LiteralPath $Racine -Recurse -File -Force | Sort-Object FullName) {
        $table[$f.FullName.Substring($prefixe).Replace('\', '/')] = (Get-FileHash -LiteralPath $f.FullName -Algorithm SHA256).Hash
    }
    return $table
}

function Memes-Fichiers([string]$Racine, $Attendu) {
    (ConvertTo-Json (Empreintes $Racine)) -eq (ConvertTo-Json $Attendu)
}

function Contient([string]$Racine, [string]$Mot) {
    foreach ($f in Get-ChildItem -LiteralPath $Racine -Recurse -File -Force) {
        $octets = [IO.File]::ReadAllBytes($f.FullName)
        # Compressé sans être chiffré : illisible à l'œil, lisible par tous.
        if ($octets.Length -gt 1 -and $octets[0] -eq 0x1F -and $octets[1] -eq 0x8B) { return $true }
        if ([Text.Encoding]::UTF8.GetString($octets).Contains($Mot) -or [Text.Encoding]::Unicode.GetString($octets).Contains($Mot)) { return $true }
    }
    return $false
}

# --- L'outil ---------------------------------------------------------------------------------------------------------

function Trouver-Outil {
    $racine = Split-Path $PSScriptRoot -Parent
    $pistes = if ($Outil) { @($Outil) } else {
        @("$PSScriptRoot/ae-tool-*-win-x64.exe", "$racine/livraison/ae-tool-*-win-x64.exe", "$racine/livraison/ae-tool/AeTool.Api.dll",
            "$racine/backend/src/AeTool.Api/bin/Release/net*/AeTool.Api.dll", "$racine/backend/src/AeTool.Api/bin/Debug/net*/AeTool.Api.dll")
    }
    foreach ($piste in $pistes) {
        $trouve = Get-Item $piste -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | Select-Object -First 1
        if ($trouve) { return $trouve.FullName }
    }
    throw 'Outil introuvable. Construire avec .\publier.ps1, ou indiquer l''exécutable avec -Outil.'
}

function Reglages([string]$Ou, [string]$Certificat) {
    $r = @("--DataPath=$(Join-Path $Ou 'donnees' | Join-Path -ChildPath 'referentiel.ae')", "--Storage:KeyDirectory=$(Join-Path $Ou 'cles')",
        "--Storage:WitnessDirectory=$(Join-Path $Ou 'reperes')", '--Auth:Mode=local', '--Http:Autoriser=true', '--Navigateur:Ouvrir=false',
        "--urls=$($script:Adresse)", '--Logging:LogLevel:Default=Error', '--Logging:LogLevel:Microsoft=None')
    if ($Certificat) { $r += "--Storage:Certificate=$Certificat" }
    return $r
}

# Dans cette fenêtre par défaut : l'outil refuse d'afficher un code ou un mot de passe si sa sortie est redirigée.
function Lancer([string[]]$Arguments, [switch]$Muet) {
    $programme = $script:Programme
    if ($programme -like '*.dll') { $Arguments = @($programme) + $Arguments; $programme = 'dotnet' }
    $options = @{ FilePath = $programme; PassThru = $true; WorkingDirectory = $Dossier; NoNewWindow = $true
        ArgumentList = @($Arguments | ForEach-Object { if ($_ -match '\s') { '"' + $_ + '"' } else { $_ } }) }
    # L'exécutable portable attend Entrée après un refus : une entrée vide le laisse finir.
    if ($Muet) {
        $vide = Join-Path $Dossier 'vide.txt'; [IO.File]::WriteAllText($vide, ''); $options.RedirectStandardInput = $vide
        $options.RedirectStandardOutput = Join-Path $Dossier 'sortie.txt'; $options.RedirectStandardError = Join-Path $Dossier 'erreur.txt'
    }
    $p = Start-Process @options
    # PowerShell 5.1 perd le code de sortie si la poignée n'a pas été lue avant la fin du processus.
    $null = $p.Handle
    $script:Processus = $p
    return $p
}

function Executer([string[]]$Arguments, [switch]$Muet) {
    $p = Lancer $Arguments -Muet:$Muet
    if (-not $p.WaitForExit(180000)) { Arreter; throw 'Commande de l''outil trop longue.' }
    $p.WaitForExit()
    $script:Processus = $null
    return $p.ExitCode
}

function Arreter {
    if ($script:Processus -and -not $script:Processus.HasExited) {
        $script:Processus.Kill()
        [void]$script:Processus.WaitForExit(15000)
    }
    $script:Processus = $null
}

# Un refus ne compte que pour la raison attendue. Fragment sans accent : l'encodage de la console n'importe pas.
function Refuse([string]$Etat, [string]$Motif) {
    if ($Etat -ne 'refuse') { return $false }
    $dit = [IO.File]::ReadAllText((Join-Path $Dossier 'erreur.txt')) + [IO.File]::ReadAllText((Join-Path $Dossier 'sortie.txt'))
    return $dit.Contains($Motif)
}
$DossierInvalide = 'pas ensemble'
$SansCertificat = 'Certificat de stockage absent'

# Rend « ouvert », « ferme » (page de fermeture) ou « refuse » (le processus s'est arrêté).
function Demarrer([string[]]$Arguments, [switch]$Muet) {
    $p = Lancer $Arguments -Muet:$Muet
    $chrono = [Diagnostics.Stopwatch]::StartNew()
    $sonde = Session
    while ($chrono.Elapsed.TotalSeconds -lt 90) {
        if ($p.HasExited) { $script:Processus = $null; return 'refuse' }
        $r = Appel $sonde 'GET' '/auth/session' $null $true
        if ($r.code -eq 200) { $script:DureeOuverture = $chrono.ElapsedMilliseconds; return 'ouvert' }
        if ($r.code -eq 503) { return 'ferme' }
        Start-Sleep -Milliseconds 150
    }
    throw 'L''outil n''a pas répondu en 90 secondes.'
}

function Session {
    $h = New-Object Net.Http.HttpClientHandler
    $h.CookieContainer = New-Object Net.CookieContainer
    $h.UseProxy = $false
    $c = New-Object Net.Http.HttpClient $h
    # Pas de connexion gardée : l'outil est arrêté net entre deux essais, sur la même adresse.
    $c.DefaultRequestHeaders.ConnectionClose = $true
    $c.Timeout = [TimeSpan]::FromSeconds(60)
    return $c
}

function Appel($Client, [string]$Methode, [string]$Chemin, $Corps, [bool]$SansJeton = $false) {
    $m = New-Object Net.Http.HttpRequestMessage (New-Object Net.Http.HttpMethod $Methode), ($script:Adresse + '/api' + $Chemin)
    if ($Methode -ne 'GET') {
        $jeton = (Appel $Client 'GET' '/auth/session' $null $true).corps.csrfToken
        if ($jeton) { $m.Headers.Add('X-CSRF-TOKEN', [string]$jeton) }
        $json = if ($null -eq $Corps) { '{}' } else { ConvertTo-Json $Corps -Depth 10 -Compress }
        $m.Content = New-Object Net.Http.StringContent $json, ([Text.Encoding]::UTF8), 'application/json'
    }
    try { $rep = $Client.SendAsync($m).GetAwaiter().GetResult() }
    catch { return @{ code = 0; corps = $null } }
    $texte = $rep.Content.ReadAsStringAsync().GetAwaiter().GetResult()
    $corpsLu = $null
    if ($texte) { try { $corpsLu = ConvertFrom-Json $texte } catch { $corpsLu = $null } }
    return @{ code = [int]$rep.StatusCode; corps = $corpsLu }
}

function Connecter([string]$Compte, [string]$MotDePasse) {
    $s = Session
    $r = Appel $s 'POST' '/auth/login' @{ login = $Compte; password = $MotDePasse }
    return @{ code = $r.code; session = $s }
}

function Reussir($Reponse, [string]$Quoi) {
    if ($Reponse.code -lt 200 -or $Reponse.code -ge 300) { throw "$Quoi refusé par l'outil (code $($Reponse.code))." }
    return $Reponse.corps
}

function Creer-Compte($Admin, [string]$Compte, [string]$Role) {
    $cree = Reussir (Appel $Admin 'POST' '/users' @{ login = $Compte; name = "Compte fictif $Compte"; role = $Role }) 'Compte'
    $s = (Connecter $Compte $cree.temporaryPassword).session
    [void](Reussir (Appel $s 'POST' '/auth/password' @{ current = $cree.temporaryPassword; next = $Mdp[$Compte] }) 'Mot de passe')
}

function Changer-Compte($Admin, [string]$Compte, [string]$Role, [bool]$Desactive) {
    $liste = (Appel $Admin 'GET' '/users').corps
    $u = @($liste) | Where-Object { $_.login -eq $Compte }
    [void](Reussir (Appel $Admin 'PUT' "/users/$($u.id)" @{ name = $u.name; role = $Role; disabled = $Desactive }) 'Compte')
}

function Creer-Objet($Client, [string]$Nom) {
    (Reussir (Appel $Client 'POST' '/objects' @{ typeKey = 'application'; name = $Nom }) 'Objet').id
}

# Ce que la reprise doit retrouver : objets et relations avec leur contenu, comptes avec rôle et état, volume du journal.
function Releve($Admin) {
    $export = Reussir (Appel $Admin 'GET' '/export/json') 'Export'
    $objets = @($export.Objects.PSObject.Properties | ForEach-Object { "$($_.Name)|$($_.Value.Name)|$($_.Value.TypeKey)" } | Sort-Object)
    $liens = @($export.Relationships.PSObject.Properties | ForEach-Object { "$($_.Name)|$($_.Value.SourceId)|$($_.Value.TargetId)|$($_.Value.TypeKey)" } | Sort-Object)
    $liste = (Appel $Admin 'GET' '/users').corps
    $comptes = @(@($liste) | ForEach-Object { "$($_.login)|$($_.role)|$($_.disabled)" } | Sort-Object)
    $etat = Reussir (Appel $Admin 'GET' '/admin/status') 'État'
    return [ordered]@{ objets = $objets; liens = $liens; comptes = $comptes; journal = [int]$etat.journalEntries; sauvegardes = [int]$etat.backupCount }
}

function Comparer-Releve($Attendu, $Lu) {
    foreach ($partie in 'objets', 'liens', 'comptes') {
        Verifier "Mêmes $partie" ((@($Attendu.$partie) -join "`n") -ceq (@($Lu.$partie) -join "`n")) "$(@($Lu.$partie).Count)"
    }
    # La reprise et les connexions s'ajoutent au journal : il ne peut que grandir.
    Verifier 'Journal conservé' ($Lu.journal -ge $Attendu.journal) "$($Lu.journal) événements, au moins $($Attendu.journal) attendus"
    Verifier 'Sauvegardes conservées' ($Lu.sauvegardes -ge $Attendu.sauvegardes) "$($Lu.sauvegardes)"
}

function Verifier-Droits {
    $lecteur = Connecter 'lecteur' $Mdp.lecteur
    Verifier 'Le lecteur se connecte et lit' ($lecteur.code -eq 200 -and (Appel $lecteur.session 'GET' '/objects').code -eq 200)
    Verifier 'Le lecteur ne peut ni écrire ni administrer' ((Appel $lecteur.session 'POST' '/objects' @{ typeKey = 'application'; name = 'Interdit' }).code -eq 403 -and
        (Appel $lecteur.session 'GET' '/admin/status').code -eq 403 -and (Appel $lecteur.session 'GET' '/users').code -eq 403)
    Verifier 'Le compte retiré reste refusé' ((Connecter 'retire' $Mdp.retire).code -eq 401)
}

# --- Poste et certificat ---------------------------------------------------------------------------------------------

function Examiner-Poste {
    if (-not $SousWindows) { Noter 'NON ESSAYE' 'Droits, chiffrement du disque et élévation' 'poste non Windows'; return }
    $identite = New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())
    Verifier 'Session sans élévation' (-not $identite.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) 'relancer dans une fenêtre normale si écart'
    $lecteur = [IO.Path]::GetPathRoot($Dossier)
    Verifier 'Disque local' ((New-Object IO.DriveInfo $lecteur).DriveType -eq 'Fixed')
    $protection = $null
    try { $protection = (New-Object -ComObject Shell.Application).NameSpace($lecteur).Self.ExtendedProperty('System.Volume.BitLockerProtection') } catch { }
    # 1 : protégé. 2 : non chiffré. Le reste (chiffrement en cours, suspendu, illisible) se demande à la DSI.
    if ($protection -eq 1) { Noter 'OK' 'Disque chiffré par BitLocker' }
    elseif ($protection -eq 2) { Noter 'ECART' 'Disque chiffré par BitLocker' 'non chiffré' }
    else { Noter 'NON ESSAYE' 'Disque chiffré par BitLocker' "état « $protection », à demander à la DSI" }
    $nuage = @($env:OneDrive, $env:OneDriveCommercial, $env:OneDriveConsumer) | Where-Object { $_ -and $Dossier.StartsWith($_, [StringComparison]::OrdinalIgnoreCase) }
    Exiger 'Dossier hors synchronisation OneDrive' (-not $nuage)
    Verifier 'Dossier de recette réservé au compte' (-not (Ouvert-AuxAutres $Dossier))
    # L'outil ne contrôle pas encore ces droits sous Windows : constat pour le repère, qui vit ici en usage normal.
    Verifier 'Profil local non modifiable par d''autres comptes' (-not (Ouvert-AuxAutres ([Environment]::GetFolderPath('LocalApplicationData')) -EnEcriture))
}

function Demander-MotDePasse([string]$Texte, [switch]$Deux) {
    while ($true) {
        $un = Read-Host $Texte -AsSecureString
        if (-not $Deux) { return $un }
        $deux2 = Read-Host 'Le même, encore une fois' -AsSecureString
        $a = (New-Object Net.NetworkCredential '', $un).Password; $b = (New-Object Net.NetworkCredential '', $deux2).Password
        if ($a -ceq $b -and $a.Length -ge 12) { return $un }
        Write-Host 'Les deux saisies diffèrent, ou font moins de 12 caractères.' -ForegroundColor Yellow
    }
}

# Lu d'abord sans rien garder sur le poste : un autre certificat, ou celui d'un autre essai, n'est jamais installé.
function Lire-Secours([string]$Fichier, $MotDePasse) {
    $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2 $Fichier, $MotDePasse
    try {
        if ($cert.Subject -ne 'CN=AE Tool recette fictive') { throw 'Ce fichier de secours ne vient pas de cette recette.' }
        return $cert.Thumbprint
    }
    finally { $cert.Dispose() }
}

function Importer-Certificat([string]$Fichier, $MotDePasse, [string]$Empreinte) {
    # La trace d'abord : après un arrêt ici, Nettoyer sait quoi retirer.
    Garder $Empreinte
    $drapeaux = [Security.Cryptography.X509Certificates.X509KeyStorageFlags]'UserKeySet, PersistKeySet'
    $cert = New-Object Security.Cryptography.X509Certificates.X509Certificate2 $Fichier, $MotDePasse, $drapeaux
    $magasin = New-Object Security.Cryptography.X509Certificates.X509Store 'My', 'CurrentUser'
    $magasin.Open('ReadWrite')
    try { $magasin.Add($cert) } finally { $magasin.Close() }
}

function Creer-Secours([string]$Fichier, $MotDePasse) {
    $rsa = [Security.Cryptography.RSA]::Create(3072)
    $nom = New-Object Security.Cryptography.X509Certificates.X500DistinguishedName 'CN=AE Tool recette fictive'
    $demande = New-Object Security.Cryptography.X509Certificates.CertificateRequest $nom, $rsa, ([Security.Cryptography.HashAlgorithmName]::SHA256), ([Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $cert = $demande.CreateSelfSigned([DateTimeOffset]::Now.AddDays(-1), [DateTimeOffset]::Now.AddDays(60))
    [IO.File]::WriteAllBytes($Fichier, $cert.Export([Security.Cryptography.X509Certificates.X509ContentType]::Pfx, $MotDePasse))
    $rsa.Dispose()
}

function Retirer-Certificat([string]$Empreinte) {
    if ($SousWindows) { Remove-Item "Cert:\CurrentUser\My\$Empreinte" -DeleteKey -ErrorAction SilentlyContinue; return }
    $magasin = New-Object Security.Cryptography.X509Certificates.X509Store 'My', 'CurrentUser'
    $magasin.Open('ReadWrite')
    foreach ($c in @($magasin.Certificates | Where-Object { $_.Thumbprint -eq $Empreinte })) { $magasin.Remove($c) }
    $magasin.Close()
}

function Garder([string]$Certificat = '') {
    [IO.File]::WriteAllText((Join-Path $Dossier $Temoin), (ConvertTo-Json @{ recette = 'ae-tool'; certificat = $Certificat }))
}

function Preparer {
    if ($Host.Name -ne 'ConsoleHost') { throw 'Lancer ce script dans une fenêtre PowerShell ou un Terminal, pas dans un éditeur.' }
    if (Test-Path -LiteralPath $Dossier) { throw "Un essai précédent existe : $Dossier. Le retirer d'abord avec -Etape Nettoyer." }
    $script:Programme = Trouver-Outil
    $prise = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback), 0
    $prise.Start(); $script:Adresse = "http://127.0.0.1:$($prise.LocalEndpoint.Port)"; $prise.Stop()
    Creer-Prive $Dossier
    Garder
}

function Examiner-Outil {
    $script:Version.nom = [IO.Path]::GetFileName($script:Programme)
    $script:Version.empreinte = (Get-FileHash -LiteralPath $script:Programme -Algorithm SHA256).Hash.ToLower()
    if ($script:Programme -notlike '*.exe') { Noter 'NON ESSAYE' 'Exécutable portable' 'essai sur la version de développement' }
    elseif (Test-Path "$($script:Programme).sha256") {
        Exiger 'Exécutable conforme à son empreinte' ([IO.File]::ReadAllText("$($script:Programme).sha256").Trim().StartsWith($script:Version.empreinte))
    }
    else { Noter 'NON ESSAYE' 'Exécutable conforme à son empreinte' 'fichier .sha256 absent' }
}

# --- Premier poste ---------------------------------------------------------------------------------------------------

function Poste1 {
    Examiner-Poste
    $a = Join-Path $Dossier 'essai'
    foreach ($d in 'donnees', 'cles', 'reperes') { Creer-Prive (Join-Path $a $d) }

    Write-Host "`n1. Premier lancement. Un code d'installation va s'afficher ci-dessous."
    Write-Host 'Ne pas fermer cette fenêtre, même si l''outil dit de la fermer ou de relancer : le script s''en charge.'
    Exiger 'Premier lancement' ((Demarrer ((Reglages $a) + '--Storage:InitializeProtected=true')) -eq 'ouvert')
    $s = Session
    for ($essai = 1; $essai -le 3; $essai++) {
        $code = (Read-Host "Recopier ce code d'installation").Trim()
        $r = Appel $s 'POST' '/auth/setup' @{ code = $code; login = 'admin'; name = 'Responsable fictif'; password = $Mdp.admin }
        if ($r.code -eq 200) { break }
        Write-Host 'Code refusé.' -ForegroundColor Yellow
    }
    Exiger 'Compte administrateur créé' ($r.code -eq 200)
    $admin = (Connecter 'admin' $Mdp.admin).session
    Creer-Compte $admin 'lecteur' 'lecteur'
    Creer-Compte $admin 'retire' 'administrateur'
    $x = Creer-Objet $admin "$Marque A"
    $y = Creer-Objet $admin "$Marque B"
    [void](Reussir (Appel $admin 'POST' '/relationships' @{ typeKey = 'flux'; sourceId = $x; targetId = $y; name = "$Marque flux" }) 'Relation')
    [void](Reussir (Appel $admin 'POST' '/admin/backups') 'Sauvegarde')
    Arreter

    Write-Host "`n2. Ce qui est écrit sur le disque."
    Verifier 'Aucun nom lisible dans les données ni les clés' (-not (Contient $a $Marque) -and -not (Contient $a 'Responsable fictif'))
    $cles = @(Get-ChildItem (Join-Path $a 'cles') -Recurse -Filter 'key-*.xml' | ForEach-Object { [IO.File]::ReadAllText($_.FullName) })
    if ($SousWindows) {
        Verifier 'Clés liées au compte Windows (DPAPI)' ($cles.Count -ge 2 -and -not ($cles | Where-Object { $_ -notmatch 'DpapiXmlDecryptor' }))
        Verifier 'Fichiers créés réservés au compte' (-not (Get-ChildItem $a -Recurse -Force | Where-Object { Ouvert-AuxAutres $_.FullName }))
    }

    Write-Host "`n3. Cinq arrêts brutaux pendant des enregistrements."
    $confirmes = New-Object System.Collections.ArrayList; $perdues = 0; $durees = @()
    for ($tour = 1; $tour -le 6; $tour++) {
        Exiger $(if ($tour -eq 1) { 'Réouverture' } else { "Réouverture après arrêt brutal ($($tour - 1))" }) ((Demarrer (Reglages $a)) -eq 'ouvert')
        $durees += $script:DureeOuverture
        $admin = (Connecter 'admin' $Mdp.admin).session
        $lus = @{}; foreach ($o in @((Appel $admin 'GET' '/objects?q=Coupure&limit=5000').corps.items)) { if ($o) { $lus[$o.name] = $true } }
        $perdues += @($confirmes | Where-Object { -not $lus.ContainsKey($_) }).Count
        if ($tour -eq 6) { Arreter; break }
        for ($i = 1; $i -le 12; $i++) { [void](Creer-Objet $admin "Coupure $tour-$i"); [void]$confirmes.Add("Coupure $tour-$i") }
        # Puis des écritures sans attendre la réponse, et l'arrêt au milieu.
        $jeton = (Appel $admin 'GET' '/auth/session').corps.csrfToken
        $envois = @(for ($i = 1; $i -le 6; $i++) {
            $m = New-Object Net.Http.HttpRequestMessage ([Net.Http.HttpMethod]::Post), ($script:Adresse + '/api/objects')
            $m.Headers.Add('X-CSRF-TOKEN', [string]$jeton)
            $m.Content = New-Object Net.Http.StringContent (ConvertTo-Json @{ typeKey = 'application'; name = "Coupure $tour-non-confirmée-$i" }), ([Text.Encoding]::UTF8), 'application/json'
            $admin.SendAsync($m)
        })
        Start-Sleep -Milliseconds (Get-Random -Minimum 1 -Maximum 40)
        Arreter
        foreach ($e in $envois) { try { [void]$e.Wait(2000) } catch { } }
    }
    Verifier 'Aucune saisie confirmée perdue' ($perdues -eq 0 -and $confirmes.Count -eq 60) "$($confirmes.Count) saisies recherchées une à une"
    Noter 'OK' 'Durée d''ouverture' "$(($durees | Measure-Object -Minimum).Minimum) à $(($durees | Measure-Object -Maximum).Maximum) ms, petit référentiel"

    Write-Host "`n4. Fichier altéré, puis ancien dossier remis avec ses anciennes clés."
    $fichier = Join-Path $a 'donnees' | Join-Path -ChildPath 'referentiel.ae'
    $etat = Demarrer (Reglages $a); Arreter
    Exiger 'Réouverture avant altération' ($etat -eq 'ouvert')
    $bons = [IO.File]::ReadAllBytes($fichier); $faux = [byte[]]$bons.Clone(); $faux[$faux.Length - 1] = $faux[$faux.Length - 1] -bxor 1
    [IO.File]::WriteAllBytes($fichier, $faux)
    $avant = Empreintes $a
    $etat = Demarrer (Reglages $a) -Muet; Arreter
    Verifier 'Fichier altéré refusé, rien d''écrasé' ((Refuse $etat $DossierInvalide) -and (Memes-Fichiers $a $avant))
    [IO.File]::WriteAllBytes($fichier, $bons)

    $photo = Join-Path $Dossier 'photo'; Creer-Prive $photo
    foreach ($d in 'donnees', 'cles') { Copier-Prive (Join-Path $a $d) (Join-Path $photo $d) }
    Exiger 'Réouverture avant le retrait d''un compte' ((Demarrer (Reglages $a)) -eq 'ouvert')
    $admin = (Connecter 'admin' $Mdp.admin).session
    Changer-Compte $admin 'retire' 'administrateur' $true
    Verifier 'Compte retiré refusé' ((Connecter 'retire' $Mdp.retire).code -eq 401)
    Arreter
    foreach ($d in 'donnees', 'cles') { Remplacer (Join-Path $photo $d) (Join-Path $a $d) }
    $avant = Empreintes (Join-Path $a 'donnees')
    $etat = Demarrer (Reglages $a) -Muet
    $acces = if ($etat -eq 'ferme') { (Connecter 'retire' $Mdp.retire).code } else { 0 }
    Arreter
    Exiger 'Ancien dossier remis : outil fermé, compte retiré refusé' ($etat -eq 'ferme' -and $acces -eq 503 -and (Memes-Fichiers (Join-Path $a 'donnees') $avant))
    Write-Host 'Reprise sur la machine. Un mot de passe temporaire va s''afficher ci-dessous.'
    Exiger 'Reprise par la commande' ((Executer ((Reglages $a) + '--reprendre-etat' + '--Raison=restauration' + '--Administrateur=admin')) -eq 0)
    Exiger 'Réouverture après reprise' ((Demarrer (Reglages $a)) -eq 'ouvert')
    Verifier 'Anciens accès refusés avant la revue' ((Connecter 'admin' $Mdp.admin).code -eq 401 -and (Connecter 'retire' $Mdp.retire).code -eq 401 -and (Connecter 'lecteur' $Mdp.lecteur).code -eq 401)
    for ($essai = 1; $essai -le 3; $essai++) {
        $temporaire = (Read-Host 'Recopier ce mot de passe temporaire').Trim()
        $r = Connecter 'admin' $temporaire
        if ($r.code -eq 200) { break }
        Write-Host 'Mot de passe refusé.' -ForegroundColor Yellow
    }
    Exiger 'Seul l''administrateur désigné entre' ($r.code -eq 200)
    $admin = $r.session
    [void](Reussir (Appel $admin 'POST' '/auth/password' @{ current = $temporaire; next = $Mdp.admin }) 'Mot de passe')
    $liste = (Appel $admin 'GET' '/users').corps
    $u = @($liste) | Where-Object { $_.login -eq 'lecteur' }
    [void](Reussir (Appel $admin 'POST' "/users/$($u.id)/confirmer") 'Revue')
    Changer-Compte $admin 'retire' 'administrateur' $true
    Verifier-Droits
    $attendu = Releve $admin
    Arreter

    Write-Host "`n5. Renouvellement des clés, avec un certificat de secours."
    Write-Host 'Choisir un mot de passe pour le fichier de secours (12 caractères au moins). Il sera demandé sur le second poste.'
    $mdpSecours = Demander-MotDePasse 'Mot de passe du fichier de secours' -Deux
    $ouSecours = Join-Path $Dossier 'secours'; Creer-Prive $ouSecours
    $pfx = Join-Path $ouSecours 'secours.pfx'
    Creer-Secours $pfx $mdpSecours
    $certificat = Lire-Secours $pfx $mdpSecours
    Importer-Certificat $pfx $mdpSecours $certificat
    $b = Join-Path $Dossier 'renouvele'
    foreach ($d in 'donnees', 'cles', 'reperes') { Creer-Prive (Join-Path $b $d) }
    $avant = Empreintes (Join-Path $a 'donnees')
    $transfert = @('--transfer-storage', "--Source=$fichier", "--SourceStorage:KeyDirectory=$(Join-Path $a 'cles')") + (Reglages $b $certificat | Where-Object { $_ -notlike '--Storage:WitnessDirectory*' }) + "--Storage:WitnessDirectory=$(Join-Path $a 'reperes')"
    Exiger 'Renouvellement du trousseau' ((Executer $transfert) -eq 0)
    Verifier 'Source intacte après renouvellement' (Memes-Fichiers (Join-Path $a 'donnees') $avant)
    # Le transfert a inscrit le nouveau dossier dans le repère de ce poste : il continue avec lui.
    Copier-Prive (Join-Path $a 'reperes') (Join-Path $Dossier 'reperes-suite'); Remplacer (Join-Path $Dossier 'reperes-suite') (Join-Path $b 'reperes')
    $melange = Join-Path $Dossier 'melange'; Creer-Prive $melange
    Copier-Prive (Join-Path $b 'donnees') (Join-Path $melange 'donnees'); Copier-Prive (Join-Path $b 'cles') (Join-Path $melange 'cles'); Creer-Prive (Join-Path $melange 'reperes')
    # Seules les clés changent : l'inventaire reste le nouveau, sinon le refus viendrait d'ailleurs.
    Remove-Item (Join-Path $melange 'cles' | Join-Path -ChildPath 'key-*.xml')
    Copy-Item (Join-Path $a 'cles' | Join-Path -ChildPath 'key-*.xml') (Join-Path $melange 'cles')
    $etat = Demarrer (Reglages $melange) -Muet; Arreter
    Verifier 'Anciennes clés refusées après renouvellement' (Refuse $etat $DossierInvalide)
    Exiger 'Ouverture avec les nouvelles clés' ((Demarrer (Reglages $b $certificat)) -eq 'ouvert')
    $admin = (Connecter 'admin' $Mdp.admin).session
    Comparer-Releve $attendu (Releve $admin)
    $attendu = Releve $admin
    Arreter

    # Le colis : le dossier renouvelé, et l'ancien couple lié à ce compte Windows, que l'autre poste doit refuser.
    $c = Join-Path $Dossier 'colis'; Creer-Prive $c
    foreach ($d in 'donnees', 'cles') { Copier-Prive (Join-Path $b $d) (Join-Path $c $d); Copier-Prive (Join-Path $a $d) (Join-Path $c "ancien-$d") }
    $attendu.fichiers = Empreintes $c
    $attendu.certificat = $certificat
    $attendu.sel = [Guid]::NewGuid().ToString()
    $attendu.poste = Marque-Poste $attendu.sel
    [IO.File]::WriteAllText((Join-Path $c 'attendu.json'), (ConvertTo-Json $attendu -Depth 6), (New-Object Text.UTF8Encoding $false))

    if ($Mesures) { Mesurer }
    Write-Host "`nÀ emporter sur le second poste, sur deux supports différents si possible :"
    Write-Host "  le colis   : $c"
    Write-Host "  le secours : $pfx"
}

# Pour reconnaître le même poste. Un nom prévisible pourrait être retrouvé par essais : la marque reste dans le colis, jamais dans le résultat.
function Marque-Poste([string]$Sel) {
    $sha = [Security.Cryptography.SHA256]::Create()
    return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($Sel + [Environment]::MachineName))).Replace('-', '')
}

function Mesurer {
    Write-Host "`n6. Mesures à 6 et 50 Mo. Plusieurs minutes, ne rien lancer d'autre."
    $banc = Join-Path $PSScriptRoot 'banc-poste.mjs'
    if (-not (Test-Path $banc) -or -not (Get-Command node -ErrorAction SilentlyContinue)) { Noter 'NON ESSAYE' 'Mesures du poste' 'demande le code source, le SDK .NET et Node.js'; return }
    $lignes = @(& node $banc)
    if ($LASTEXITCODE -or $lignes.Count -ne 2) { Noter 'ECART' 'Mesures du poste' 'série interrompue'; return }
    foreach ($ligne in $lignes) {
        $m = ConvertFrom-Json $ligne
        Noter 'OK' "Mesure $([Math]::Round($m.bytes / 1000000)) Mo" "ouverture $($m.openMs.median) ms, écriture $($m.writeMs.median) ms, copie $($m.backupMs.median) ms, restauration $($m.restoreMs.median) ms, mémoire $([Math]::Round($m.peakBytes / 1MB)) Mio"
    }
}

# --- Second poste ----------------------------------------------------------------------------------------------------

function Poste2 {
    Examiner-Poste
    $attendu = ConvertFrom-Json ([IO.File]::ReadAllText((Join-Path $Colis 'attendu.json')))
    $recus = Empreintes $Colis; $prevus = @($attendu.fichiers.PSObject.Properties)
    # attendu.json lui-même est le seul fichier en plus.
    Exiger 'Colis arrivé intact' ($recus.Count -eq $prevus.Count + 1 -and -not @($prevus | Where-Object { $recus[$_.Name] -ne $_.Value }))
    if ((Marque-Poste $attendu.sel) -eq $attendu.poste) { Noter 'NON ESSAYE' 'Second poste distinct du premier' 'même poste : ne suffit pas à clore S3' }
    else { Noter 'OK' 'Second poste distinct du premier' }
    $a = Join-Path $Dossier 'essai'; $ancien = Join-Path $Dossier 'ancien'
    foreach ($d in $a, $ancien) { Creer-Prive $d; Creer-Prive (Join-Path $d 'reperes') }
    foreach ($d in 'donnees', 'cles') { Copier-Prive (Join-Path $Colis $d) (Join-Path $a $d); Copier-Prive (Join-Path $Colis "ancien-$d") (Join-Path $ancien $d) }

    Write-Host "`n1. Le colis seul ne s'ouvre pas."
    if ($SousWindows) {
        $avant = Empreintes (Join-Path $ancien 'donnees')
        $etat = Demarrer (Reglages $ancien) -Muet; Arreter
        Verifier 'Clés liées à l''autre compte Windows : refus' ((Refuse $etat $DossierInvalide) -and (Memes-Fichiers (Join-Path $ancien 'donnees') $avant)) $(if ($etat -eq 'ferme') { 'clés lisibles ici : même compte ou profil itinérant ?' })
    }
    else { Noter 'NON ESSAYE' 'Clés liées à l''autre compte Windows' 'poste non Windows' }
    # Le dossier du repère reçoit un fichier de verrou à chaque essai : il ne compte pas.
    $avant = Empreintes (Join-Path $a 'donnees'); $avantCles = Empreintes (Join-Path $a 'cles')
    $present = Certificat-Present $attendu.certificat
    if ($present) { Noter 'NON ESSAYE' 'Refus sans le secours' 'le certificat est déjà sur ce poste : est-ce bien un second poste ?' }
    else {
        $etat = Demarrer (Reglages $a $attendu.certificat) -Muet; Arreter
        Verifier 'Refus sans le secours, rien de modifié' ((Refuse $etat $SansCertificat) -and (Memes-Fichiers (Join-Path $a 'donnees') $avant) -and (Memes-Fichiers (Join-Path $a 'cles') $avantCles))
    }

    Write-Host "`n2. Reprise avec le fichier de secours."
    for ($essai = 1; $essai -le 3; $essai++) {
        try { $mdpSecours = Demander-MotDePasse 'Mot de passe du fichier de secours'; $certificat = Lire-Secours $Secours $mdpSecours; break }
        catch { $certificat = $null; Write-Host 'Mot de passe ou fichier refusé.' -ForegroundColor Yellow }
    }
    Exiger 'Fichier de secours de ce colis' ([bool]$certificat -and $certificat -eq $attendu.certificat)
    if (-not $present) { Importer-Certificat $Secours $mdpSecours $certificat }
    $etat = Demarrer (Reglages $a $certificat) -Muet; Arreter
    Exiger 'Nouveau poste : outil fermé tant que rien n''est confirmé' ($etat -eq 'ferme')
    Exiger 'Dossier confirmé par la commande' ((Executer ((Reglages $a $certificat) + '--reprendre-etat' + '--Raison=nouveau-poste')) -eq 0)
    Exiger 'Ouverture sur le second poste' ((Demarrer (Reglages $a $certificat)) -eq 'ouvert')
    $admin = Connecter 'admin' $Mdp.admin
    Exiger 'L''administrateur retrouve son compte' ($admin.code -eq 200)
    Comparer-Releve $attendu (Releve $admin.session)
    Verifier-Droits

    Write-Host "`n3. Travailler, puis restaurer une sauvegarde faite sur le premier poste."
    [void](Creer-Objet $admin.session 'Saisie du second poste')
    $sauvegardes = (Appel $admin.session 'GET' '/admin/backups').corps
    $premiere = @($sauvegardes) | Where-Object { $_.reason -eq 'manuelle' } | Select-Object -First 1
    [void](Reussir (Appel $admin.session 'POST' "/admin/backups/$($premiere.name)/restore") 'Restauration')
    $releve = Releve $admin.session
    Verifier 'Sauvegarde du premier poste restaurée' (@($releve.objets | Where-Object { $_ -match $Marque }).Count -eq 2 -and -not ($releve.objets -match 'Saisie du second poste'))
    Arreter
    Exiger 'Réouverture après restauration' ((Demarrer (Reglages $a $certificat)) -eq 'ouvert')
    Verifier-Droits
    Arreter
    if ($Mesures) { Mesurer }
}

function Certificat-Present([string]$Empreinte) {
    $magasin = New-Object Security.Cryptography.X509Certificates.X509Store 'My', 'CurrentUser'
    $magasin.Open('ReadOnly')
    try { return [bool]($magasin.Certificates | Where-Object { $_.Thumbprint -eq $Empreinte }) } finally { $magasin.Close() }
}

# --- Nettoyage -------------------------------------------------------------------------------------------------------

function Nettoyer {
    $base = [Environment]::GetFolderPath('LocalApplicationData')
    $dossiers = if ($Dossier) { @($Dossier) } else { @('Poste1', 'Poste2' | ForEach-Object { Join-Path $base "AeTool-Recette-$_" }) }
    $dossiers = @($dossiers | Where-Object { Test-Path -LiteralPath $_ })
    foreach ($d in $dossiers) {
        $fichier = Join-Path $d $Temoin
        $trace = if (Test-Path -LiteralPath $fichier) { ConvertFrom-Json ([IO.File]::ReadAllText($fichier)) }
        if ($trace.recette -ne 'ae-tool') { Write-Host "Laissé en place, ce dossier ne vient pas de la recette : $d" -ForegroundColor Yellow; continue }
        if ((Read-Host "Effacer $d et son certificat fictif ? (oui/non)") -ne 'oui') { continue }
        if ($trace.certificat) {
            # Jamais autre chose qu'une empreinte : un joker viserait tous les certificats du compte.
            if ($trace.certificat -notmatch '^[0-9A-Fa-f]{40}$') { throw 'Trace de recette altérée : rien n''est effacé.' }
            Retirer-Certificat $trace.certificat
            if (Certificat-Present $trace.certificat) { throw "Certificat fictif encore présent. Le retirer dans certmgr.msc, Personnel (empreinte $($trace.certificat)), puis relancer." }
        }
        Effacer $d
        Write-Host "Effacé : $d"
    }
    if (-not $dossiers) { Write-Host 'Aucun dossier de recette à l''emplacement habituel. Si -Dossier a servi à l''essai, le redonner ici.' }
    Write-Host 'Penser aux copies du colis et du secours, sur les clés USB et sur ce disque.'
}

# --- Déroulé ---------------------------------------------------------------------------------------------------------

# Un chemin relatif part du dossier de la fenêtre, pas de celui du processus.
if ($Dossier) { $Dossier = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Dossier) }
if ($Etape -eq 'Nettoyer') { Nettoyer; return }
if ($Etape -eq 'Poste2') {
    if (-not $Colis -or -not $Secours) { throw 'Indiquer le colis et le fichier de secours : -Colis DOSSIER -Secours FICHIER.pfx' }
    $Colis = (Resolve-Path -LiteralPath $Colis).ProviderPath; $Secours = (Resolve-Path -LiteralPath $Secours).ProviderPath
}
Preparer
$complet = $false
try { Examiner-Outil; if ($Etape -eq 'Poste1') { Poste1 } else { Poste2 }; $complet = $true }
catch { Write-Host $_.Exception.Message -ForegroundColor Red }
finally {
    Arreter
    foreach ($f in 'sortie.txt', 'erreur.txt', 'vide.txt') { Remove-Item -LiteralPath (Join-Path $Dossier $f) -ErrorAction SilentlyContinue }
    Ecrire-Resultats $complet
    if (-not $complet) { Write-Host 'Pour recommencer : copier ce résultat, lancer -Etape Nettoyer, puis relancer.' }
}
if (-not $complet -or @($Resultats | Where-Object { $_.etat -eq 'ECART' }).Count) { exit 1 }
