# ClairSon — désinstallation (F52). Aucun droit administrateur nécessaire.
$ErrorActionPreference = 'Stop'
$appDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$dataDir = Join-Path $env:APPDATA 'ClairSon'
function Say($t, $c = 'Gray') { Write-Host $t -ForegroundColor $c }

Say 'Désinstallation de ClairSon' 'Cyan'
# 1. Fermer ClairSon proprement s'il tourne
try {
    $ev = [System.Threading.EventWaitHandle]::OpenExisting('Local\ClairSon-Quitter')
    [void]$ev.Set(); $ev.Dispose()
    Start-Sleep -Seconds 2
    Say 'ClairSon a été fermé.' 'Green'
} catch { Say 'ClairSon ne tournait pas.' }

# 2. Raccourcis du Bureau et du démarrage automatique
$desktop = [Environment]::GetFolderPath('DesktopDirectory')
$startup = [Environment]::GetFolderPath('Startup')
foreach ($p in @((Join-Path $desktop 'ClairSon.lnk'), (Join-Path $desktop 'Mettre à jour ClairSon.lnk'), (Join-Path $startup 'ClairSon.lnk'))) {
    if (Test-Path -LiteralPath $p) { Remove-Item -LiteralPath $p -Force; Say "Supprimé : $p" 'Green' }
}

# 3. Réglages : seulement si l'utilisateur le demande
if (Test-Path -LiteralPath $dataDir) {
    $r = Read-Host "Supprimer aussi vos réglages et préréglages ($dataDir) ? Tapez OUI pour confirmer"
    if ($r -eq 'OUI') { Remove-Item -LiteralPath $dataDir -Recurse -Force; Say 'Réglages supprimés.' 'Green' }
    else { Say 'Réglages conservés.' }
}
Say ''
Say "Dernière étape : supprimez vous-même le dossier de l'application :" 'Cyan'
Say "  $appDir"
Read-Host 'Appuyez sur Entrée pour fermer cette fenêtre'
