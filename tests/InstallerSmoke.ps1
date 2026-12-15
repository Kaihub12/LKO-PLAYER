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
    $files=@(Get-ChildItem -LiteralPath $dir -File | ForEach-Object {
        @{path=$_.Name;sha256=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash}
    })
    @{version=$Version;commit=$Commit;files=$files}|ConvertTo-Json -Depth 5|Set-Content -LiteralPath (Join-Path $dir 'package-manifest.json') -Encoding UTF8
    return (Join-Path $dir 'Instalar.ps1')
}
function Assert-State([string]$Current,[string]$Previous) {
    $s=Get-Content -LiteralPath $state -Raw|ConvertFrom-Json
    if($s.current -ne $Current -or $s.previous -ne $Previous){throw 'Estado de instalacao divergente.'}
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
Must-Fail { & $first -InstallRoot $install -Rollback -NoShortcut }
& $second -InstallRoot $install -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
& $second -InstallRoot $install -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
& $second -InstallRoot $install -Rollback -NoShortcut
Assert-State "0.1.0-$a" "0.2.0-$b"
& $second -InstallRoot $install -Rollback -NoShortcut
Assert-State "0.2.0-$b" "0.1.0-$a"
Set-Content -LiteralPath (Join-Path (Split-Path $third) 'Desktop.App.exe') -Value 'alterado'
Must-Fail { & $third -InstallRoot $install -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
Set-Content -LiteralPath (Join-Path $install "versions/0.1.0-$a/Desktop.App.exe") -Value 'alterado'
Must-Fail { & $second -InstallRoot $install -Rollback -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
Must-Fail { & $second -InstallRoot (Join-Path (Split-Path $second) 'nested') -NoShortcut }
Assert-State "0.2.0-$b" "0.1.0-$a"
Write-Output 'Instalador: upgrade, repeticao, rollback bidirecional, adulteracao e destino recursivo aprovados (fixtures).'
