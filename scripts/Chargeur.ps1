# ClairSon — chargeur commun : compile une seule fois le code C# (compilateur fourni par Windows),
# garde le résultat dans le dossier « cache » de l'application, puis le charge.
# Aucune dépendance externe : uniquement Windows PowerShell 5.1 et .NET Framework 4.8.

function Get-ClairSonDll {
    param([Parameter(Mandatory = $true)][string]$AppDir)

    $srcDir = Join-Path $AppDir 'src'
    $files = @(Get-ChildItem -LiteralPath $srcDir -Filter '*.cs' | Sort-Object Name)
    if ($files.Count -eq 0) { throw "Aucun fichier source dans $srcDir" }

    # empreinte des sources + version : une nouvelle version donne une nouvelle DLL
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $ms = New-Object System.IO.MemoryStream
    $versionFile = Join-Path $AppDir 'VERSION'
    foreach ($p in @($versionFile) + @($files | ForEach-Object { $_.FullName })) {
        $name = [System.Text.Encoding]::UTF8.GetBytes([System.IO.Path]::GetFileName($p))
        $ms.Write($name, 0, $name.Length)
        if (Test-Path -LiteralPath $p) {
            $b = [System.IO.File]::ReadAllBytes($p)
            $ms.Write($b, 0, $b.Length)
        }
    }
    $hash = -join ($sha.ComputeHash($ms.ToArray()) | ForEach-Object { $_.ToString('x2') })
    $cacheDir = Join-Path $AppDir 'cache'
    $dll = Join-Path $cacheDir ('ClairSon-' + $hash.Substring(0, 16) + '.dll')
    if (Test-Path -LiteralPath $dll) { return $dll }

    New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
    $tmp = Join-Path $cacheDir ('compilation-' + $PID + '.dll')
    $cp = New-Object System.CodeDom.Compiler.CompilerParameters
    [void]$cp.ReferencedAssemblies.AddRange([string[]]@(
        'System.dll', 'System.Core.dll', 'System.Drawing.dll', 'System.Windows.Forms.dll',
        'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll'))
    $cp.GenerateExecutable = $false
    $cp.GenerateInMemory = $false
    $cp.OutputAssembly = $tmp
    $cp.TreatWarningsAsErrors = $false
    $cp.WarningLevel = 1
    $cp.CompilerOptions = '/optimize+ /codepage:65001'
    $provider = New-Object Microsoft.CSharp.CSharpCodeProvider
    $result = $provider.CompileAssemblyFromFile($cp, [string[]]@($files | ForEach-Object { $_.FullName }))
    if ($result.Errors.HasErrors) {
        $msg = ($result.Errors | Where-Object { -not $_.IsWarning } | Select-Object -First 15 | ForEach-Object {
            [System.IO.Path]::GetFileName($_.FileName) + '(' + $_.Line + ') : ' + $_.ErrorText }) -join "`r`n"
        Remove-Item -LiteralPath $tmp -ErrorAction SilentlyContinue
        throw "La compilation de ClairSon a échoué :`r`n$msg"
    }
    Move-Item -LiteralPath $tmp -Destination $dll -Force
    Remove-Item -LiteralPath ($tmp -replace '\.dll$', '.pdb') -ErrorAction SilentlyContinue
    return $dll
}

function Import-ClairSon {
    param([Parameter(Mandatory = $true)][string]$AppDir)
    $dll = Get-ClairSonDll -AppDir $AppDir
    Add-Type -LiteralPath $dll
    try { [ClairSon.Program]::CleanCache((Join-Path $AppDir 'cache'), $dll) } catch { }
    return $dll
}

function Write-ClairSonLog {
    param([string]$Name, [string]$Text)
    try {
        $dir = Join-Path (Join-Path $env:APPDATA 'ClairSon') 'journaux'
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
        $line = (Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + '  ' + $Text + "`r`n"
        [System.IO.File]::AppendAllText((Join-Path $dir $Name), $line, [System.Text.Encoding]::UTF8)
    } catch { }
}
