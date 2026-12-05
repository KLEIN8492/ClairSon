# ClairSon - installation en UNE ligne, a coller dans Windows PowerShell (aucun droit administrateur) :
#
# [Net.ServicePointManager]::SecurityProtocol='Tls12';$w=New-Object Net.WebClient;$w.Proxy.Credentials=[Net.CredentialCache]::DefaultCredentials;iex ([Text.Encoding]::UTF8.GetString($w.DownloadData('https://github.com/KLEIN8492/ClairSon/releases/latest/download/installer-web.ps1')))
#
# Telecharge la derniere version (par le proxy de l'entreprise), verifie son empreinte SHA-256,
# la place dans Documents\ClairSon puis lance Installer.ps1. Rien a extraire, rien a debloquer :
# les fichiers ecrits par PowerShell lui-meme ne portent pas la marque « venu d'Internet ».
& {
    $ErrorActionPreference = 'Stop'
    $base = 'https://github.com/KLEIN8492/ClairSon/releases/latest/download/'
    try {
        try { [Net.ServicePointManager]::SecurityProtocol = [Net.ServicePointManager]::SecurityProtocol -bor [Net.SecurityProtocolType]::Tls12 } catch { }
        $wc = New-Object Net.WebClient
        $wc.Proxy = [Net.WebRequest]::GetSystemWebProxy()
        $wc.Proxy.Credentials = [Net.CredentialCache]::DefaultCredentials
        $wc.Headers['User-Agent'] = 'ClairSon-Installation'

        Write-Host 'ClairSon : recherche de la derniere version...' -ForegroundColor Cyan
        $man = @{}
        foreach ($l in ([Text.Encoding]::UTF8.GetString($wc.DownloadData($base + 'manifest.txt')) -split "`r?`n")) {
            if ($l -match '^\s*([^=#]+?)\s*=\s*(.*?)\s*$') { $man[$Matches[1]] = $Matches[2] }
        }
        if (-not $man['fichier'] -or -not $man['sha256']) { throw 'manifeste de mise a jour illisible.' }

        $dest = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'ClairSon'
        $work = Join-Path $dest '_installation'
        if (Test-Path -LiteralPath $work) { Remove-Item -LiteralPath $work -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $work | Out-Null

        Write-Host ('Telechargement de la version ' + $man['version'] + '...') -ForegroundColor Cyan
        $zip = Join-Path $work 'ClairSon.zip'
        $wc.DownloadFile($base + $man['fichier'], $zip)
        $sha = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($sha -ne $man['sha256'].ToLowerInvariant()) { throw 'le fichier telecharge est abime (empreinte differente). Recommencez.' }

        # ClairSon ouvert : on le ferme avant de remplacer ses fichiers (les reglages ne sont pas touches)
        try { $ev = [Threading.EventWaitHandle]::OpenExisting('Local\ClairSon-Quitter'); [void]$ev.Set(); Start-Sleep -Seconds 3 } catch { }

        Expand-Archive -LiteralPath $zip -DestinationPath $work -Force
        Copy-Item -Path (Join-Path $work 'ClairSon\*') -Destination $dest -Recurse -Force
        Remove-Item -LiteralPath $work -Recurse -Force
        Write-Host ('ClairSon copie dans : ' + $dest) -ForegroundColor Green
        Write-Host ''
        & (Join-Path $dest 'Installer.ps1')
    }
    catch {
        Write-Host ''
        Write-Host ('ECHEC : ' + $_.Exception.Message) -ForegroundColor Red
        Write-Host 'Si le message parle de connexion ou de proxy : le PC ne peut pas joindre github.com.' -ForegroundColor Yellow
    }
}
