# ClairSon — mise à jour en un double-clic (raccourci « Mettre à jour ClairSon » sur le Bureau).
# Télécharge et vérifie la nouvelle version AVANT de fermer ClairSon, remplace les fichiers, relance ;
# en cas d'échec, remet l'ancienne version. Les réglages (dans %APPDATA%\ClairSon) ne sont jamais touchés.
$ErrorActionPreference = 'Stop'
$appDir = Split-Path -Parent $MyInvocation.MyCommand.Path
try {
    . (Join-Path $appDir 'Chargeur.ps1')
    [void](Import-ClairSon -AppDir $appDir)
    [ClairSon.Program]::HideConsole()
    exit ([ClairSon.UpdateForm]::RunUpdate($appDir))
}
catch {
    Write-ClairSonLog 'mises-a-jour.log' ('ÉCHEC : ' + $_.Exception.Message)
    try {
        Add-Type -AssemblyName System.Windows.Forms
        [void][System.Windows.Forms.MessageBox]::Show("La mise à jour n'a pas pu démarrer :`r`n`r`n" + $_.Exception.Message + "`r`n`r`nRien n'a été modifié.", 'ClairSon', 'OK', 'Error')
    } catch { }
    exit 1
}
