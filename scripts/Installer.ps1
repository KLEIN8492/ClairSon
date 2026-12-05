# ClairSon — installation SANS droits administrateur (F48).
# À lancer une fois depuis le dossier de ClairSon : clic droit > « Exécuter avec PowerShell »,
# ou dans PowerShell :  powershell -ExecutionPolicy RemoteSigned -File .\Installer.ps1
param([switch]$SansDemarrageAuto, [switch]$SansLancer)

$ErrorActionPreference = 'Stop'
$appDir = Split-Path -Parent $MyInvocation.MyCommand.Path
function Say($t, $c = 'Gray') { Write-Host $t -ForegroundColor $c }

try {
    Say "Installation de ClairSon dans : $appDir" 'Cyan'

    # 1. Débloquer les fichiers venus d'Internet ou d'un mail (stratégie RemoteSigned)
    Get-ChildItem -LiteralPath $appDir -Recurse -File | Unblock-File
    # Fichiers renommés pour passer les filtres de messagerie : « xxx.ps1.txt » -> « xxx.ps1 »
    Get-ChildItem -LiteralPath $appDir -Recurse -File -Filter '*.ps1.txt' | ForEach-Object {
        $target = Join-Path $_.DirectoryName ($_.Name -replace '\.txt$', '')
        Move-Item -LiteralPath $_.FullName -Destination $target -Force
    }
    Say '1/5  Fichiers débloqués.' 'Green'

    # 2. Compilation (une seule fois, résultat gardé dans le dossier cache)
    . (Join-Path $appDir 'Chargeur.ps1')
    $dll = Import-ClairSon -AppDir $appDir
    Say "2/5  Compilation réussie ($([System.IO.Path]::GetFileName($dll)))." 'Green'

    # 3. Vérification du bon fonctionnement : tests sans matériel audio (aucun son n'est joué)
    Say '3/5  Vérification du traitement du son (quelques secondes)…'
    $code = [ClairSon.Program]::Verify($appDir, [Action[string]] { param($l) if ($l -like '*ÉCHEC*') { Write-Host "     $l" -ForegroundColor Red } })
    if ($code -ne 0) { throw 'Les tests de ClairSon ont échoué sur ce PC (détails ci-dessus).' }
    $engine = New-Object ClairSon.AudioEngine ((Join-Path $env:APPDATA 'ClairSon'))
    $outs = $engine.ListOutputs()
    Say ('     Sorties audio trouvées : ' + $outs.Count) 'Gray'
    foreach ($o in $outs) { Say ('       - ' + $o.ToString()) 'Gray' }
    $def = $engine.DefaultOutputId()
    if (-not $def) { Say '     Attention : aucune sortie par défaut dans Windows.' 'Yellow' }
    Say '     Traitement vérifié.' 'Green'

    # 4. Icône et raccourcis (Bureau ; démarrage automatique)
    [ClairSon.IconArt]::SaveIco((Join-Path $appDir 'ClairSon.ico'))
    [ClairSon.Shortcuts]::CreateDesktop($appDir)
    Say '4/5  Raccourcis « ClairSon » et « Mettre à jour ClairSon » créés sur le Bureau.' 'Green'
    if (-not $SansDemarrageAuto) {
        [ClairSon.Shortcuts]::SetAutoStart($appDir, $true)
        Say '5/5  Démarrage automatique à l''ouverture de session : activé (modifiable dans Paramètres).' 'Green'
    } else { Say '5/5  Démarrage automatique : non activé.' 'Yellow' }

    Say ''
    Say 'ClairSon est installé.' 'Cyan'
    Say 'Au premier lancement, choisissez la sortie STÉRÉO des prothèses dans la liste « Sortie ».'
    if (-not $SansLancer) {
        $exe = ''; $arguments = ''
        [ClairSon.Shortcuts]::Command($appDir, 'ClairSon.ps1', '', [ref]$exe, [ref]$arguments)
        Start-Process -FilePath $exe -ArgumentList $arguments -WorkingDirectory $appDir
        Say 'ClairSon démarre…'
    }
}
catch {
    Say ''
    Say ('ÉCHEC DE L''INSTALLATION : ' + $_.Exception.Message) 'Red'
    try {
        $dir = Join-Path (Join-Path $env:APPDATA 'ClairSon') 'journaux'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        [System.IO.File]::AppendAllText((Join-Path $dir 'installation.log'), (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $_.Exception.Message + "`r`n" + $_.ScriptStackTrace + "`r`n", [System.Text.Encoding]::UTF8)
    } catch { }
}
Say ''
Read-Host 'Appuyez sur Entrée pour fermer cette fenêtre'
