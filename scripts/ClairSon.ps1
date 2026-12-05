# ClairSon — lanceur. Raccourcis : conhost.exe --headless powershell.exe ... -File ClairSon.ps1 [-Reduit]
# -Reduit   : démarre dans l'icône près de l'horloge, sans fenêtre (ouverture de session)
# -Verifier : compile et exécute les tests sans matériel audio (installation, mise à jour) ; code de sortie 0 = OK
param([switch]$Reduit, [switch]$Verifier)

$ErrorActionPreference = 'Stop'
$appDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$dataDir = Join-Path $env:APPDATA 'ClairSon'

try {
    . (Join-Path $appDir 'Chargeur.ps1')
    [void](Import-ClairSon -AppDir $appDir)
    if ($Verifier) {
        $code = [ClairSon.Program]::Verify($appDir, [Action[string]] { param($l) [Console]::Out.WriteLine($l) })
        exit $code
    }
    [ClairSon.Program]::HideConsole()
    $code = [ClairSon.Program]::Run($appDir, $dataDir, $Reduit.IsPresent)
    exit $code
}
catch {
    $err = $_.Exception.Message + "`r`n" + $_.ScriptStackTrace
    try {
        $dir = Join-Path $dataDir 'journaux'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        [System.IO.File]::AppendAllText((Join-Path $dir 'demarrage.log'),
            (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + "  ÉCHEC DU DÉMARRAGE`r`n" + $err + "`r`n`r`n", [System.Text.Encoding]::UTF8)
    } catch { }
    if ($Verifier) { [Console]::Error.WriteLine($err); exit 3 }
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show(
            "ClairSon n'a pas pu démarrer.`r`n`r`n" + $_.Exception.Message + "`r`n`r`nJournal : " + (Join-Path $dataDir 'journaux\demarrage.log'),
            'ClairSon', 'OK', 'Error')
    } catch { }
    exit 1
}
