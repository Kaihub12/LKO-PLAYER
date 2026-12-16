param([Parameter(Mandatory)][string]$Installer,[Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$Installer=(Resolve-Path -LiteralPath $Installer).Path
$Root=[IO.Path]::GetFullPath($Root)
New-Item -ItemType Directory -Path $Root | Out-Null
$install=Join-Path $Root 'install'
$state=Join-Path $install 'install-state.json'
function Package([string]$Version,[string]$Commit) {
    $dir=Join-Path $Root $Version
    New-Item -ItemType Directory -Path $dir | Out-Null
    Copy-Item -LiteralPath $Installer -Destination (Join-Path $dir 'Instalar.ps1')
    # Fixture sintética não executável, só para testar verificação e troca de arquivos.
    Set-Content -LiteralPath (Join-Path $dir 'Desktop.App.exe') -Value "fixture-$Version"
    New-Item -ItemType Directory -Path (Join-Path $dir 'plugins/video') | Out-Null
    Set-Content -LiteralPath (Join-Path $dir 'plugins/video/test.bin') -Value 'fixture'
    $files=@(Get-ChildItem -LiteralPath $dir -File -Recurse | ForEach-Object {
        @{path=[IO.Path]::GetRelativePath($dir,$_.FullName);sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    @{version=$Version;commit=$Commit;files=$files}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $dir 'package-manifest.json') -Encoding UTF8
    return (Join-Path $dir 'Instalar.ps1')
}
function Assert-State([string]$Current,[string]$Previous) {
    $s=Get-Content -LiteralPath $state -Raw|ConvertFrom-Json
    if($s.current -ne $Current -or $s.previous -ne $Previous){throw 'Estado de instalacao divergente.'}
}
function Assert-Pins {
    $s=Get-Content -LiteralPath $state -Raw|ConvertFrom-Json
    foreach ($slot in @('current','previous')) {
        $key=$s.$slot
        $digest=$s.($slot+'ManifestSha256')
        if (!$key) {
            if ($digest) { throw 'Resumo de versao vazia.' }
        } elseif ($digest -ne (Get-FileHash -LiteralPath (Join-Path $install "versions/$key/package-manifest.json") -Algorithm SHA256).Hash) {
            throw 'Resumo de manifesto divergente.'
        }
    }
}
function Must-Fail([scriptblock]$Action) {
    $failed=$false
    try { & $Action } catch { $failed=$true }
    if(!$failed){throw 'Operacao invalida foi aceita.'}
}
$a='a'*40; $b='b'*40; $c='c'*40
$first=Package '0.1.0' $a
$second=Package '0.2.0' $b
$third=Package '0.3.0' $c
& $first -InstallRoot $install -NoShortcut
Assert-State "0.1.0-$a" ''
Assert-Pins
# Uma instalacao antiga recebe o hash ao repetir a instalacao a partir do pacote.
@{current="0.1.0-$a";previous=''} | ConvertTo-Json | Set-Content -LiteralPath $state -Encoding UTF8
& $first -InstallRoot $install -NoShortcut
Assert-Pins
Must-Fail { & $first -InstallRoot $install -Rollback -NoShortcut }
& $second -InstallRoot $install -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
& $second -InstallRoot $install -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
Assert-Pins
& $second -InstallRoot $install -Rollback -NoShortcut
Assert-State "0.1.0-$a" "0.2.0-$b"
Assert-Pins
& $second -InstallRoot $install -Rollback -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
Assert-Pins
Set-Content -LiteralPath (Join-Path (Split-Path $third) 'Desktop.App.exe') -Value 'alterado'
Must-Fail { & $third -InstallRoot $install -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
Set-Content -LiteralPath (Join-Path $install "versions/0.1.0-$a/Desktop.App.exe") -Value 'alterado'
Must-Fail { & $second -InstallRoot $install -Rollback -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
# Adulterar tambem o manifesto, preservando a versao e o commit, mantem os hashes
# internos consistentes. O estado e o pacote original precisam detectar a troca.
$previousDir=Join-Path $install "versions/0.1.0-$a"
$manifestPath=Join-Path $previousDir 'package-manifest.json'
$manifest=Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
($manifest.files | Where-Object path -eq 'Desktop.App.exe').sha256=(Get-FileHash -LiteralPath (Join-Path $previousDir 'Desktop.App.exe') -Algorithm SHA256).Hash
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
Must-Fail { & $second -InstallRoot $install -Rollback -NoShortcut }
Must-Fail { & $first -InstallRoot $install -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
$redirect=Join-Path $Root 'redirect'
$outside=Join-Path $Root 'outside'
New-Item -ItemType Directory -Path $redirect,$outside | Out-Null
$linkType=if ($IsWindows) {'Junction'} else {'SymbolicLink'}
New-Item -ItemType $linkType -Path (Join-Path $redirect 'versions') -Target $outside | Out-Null
Must-Fail { & $first -InstallRoot $redirect -NoShortcut }
if (Get-ChildItem -LiteralPath $outside -Force) { throw 'Gravacao em pasta redirecionada.' }
Must-Fail { & $second -InstallRoot (Join-Path (Split-Path $second) 'nested') -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
Write-Output 'Instalador: upgrade, repeticao, rollback bidirecional, adulteracao e destino recursivo aprovados (fixtures).'
