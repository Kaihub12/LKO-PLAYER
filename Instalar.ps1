param(
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'LKO Player'),
    [switch]$Rollback,
    [switch]$NoShortcut
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$InstallRoot = [IO.Path]::GetFullPath($InstallRoot)
if (Get-Process -Name 'Desktop.App' -ErrorAction SilentlyContinue) { throw 'Feche o LKO PLAYER antes de continuar.' }
$versions = Join-Path $InstallRoot 'versions'
$stateFile = Join-Path $InstallRoot 'install-state.json'
New-Item -ItemType Directory -Path $versions -Force | Out-Null

function Verify-Package([string]$Folder) {
    $manifest = Get-Content -LiteralPath (Join-Path $Folder 'package-manifest.json') -Raw | ConvertFrom-Json
    if ($manifest.commit -notmatch '^[0-9a-f]{40}$' -or $manifest.version -notmatch '^\d+\.\d+\.\d+$') { throw 'Manifesto invalido.' }
    $root = [IO.Path]::GetFullPath($Folder)
    $prefix = $root.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $manifest.files) {
        $path = [IO.Path]::GetFullPath((Join-Path $root $entry.path))
        if (!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or
            !$seen.Add($path) -or $entry.sha256 -notmatch '^[a-fA-F0-9]{64}$') { throw 'Entrada de manifesto invalida.' }
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or
            (Get-Item -LiteralPath $path).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256) { throw 'Falha de integridade do pacote.' }
    }
    $actual = @(Get-ChildItem -LiteralPath $root -Recurse -Force -File | Where-Object { $_.FullName -ne (Join-Path $root 'package-manifest.json') })
    if ($actual.Count -ne $seen.Count -or @($actual | Where-Object { !$seen.Contains($_.FullName) }).Count -ne 0 -or
        !$seen.Contains((Join-Path $root 'Desktop.App.exe'))) { throw 'Pacote incompleto ou com arquivos extras.' }
    return $manifest
}
function Resolve-Version([string]$Key) {
    if ($Key -notmatch '^\d+\.\d+\.\d+-[0-9a-f]{40}$') { throw 'Versao instalada invalida.' }
    return (Join-Path $versions $Key)
}
function Save-State([string]$Current,[string]$Previous) {
    $temp = $stateFile + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    try {
        @{ current=$Current; previous=$Previous } | ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding UTF8
        [IO.File]::Move($temp,$stateFile,$true)
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force } }
}
$old = ''; $previous = ''
if (Test-Path -LiteralPath $stateFile) {
    $state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
    $old = [string]$state.current; $previous = [string]$state.previous
    if ($old) { $null = Resolve-Version $old }
    if ($previous) { $null = Resolve-Version $previous }
}
if ($Rollback) {
    if (!$previous) { throw 'Nao existe instalacao anterior.' }
    $key = $previous
    $target = Resolve-Version $key
    $manifest = Verify-Package $target
    if ($key -ne "$($manifest.version)-$($manifest.commit)") { throw 'Versao anterior inconsistente.' }
} else {
    $manifest = Verify-Package $PSScriptRoot
    $key = "$($manifest.version)-$($manifest.commit)"
    $target = Resolve-Version $key
    if (!(Test-Path -LiteralPath $target)) {
        $stage = Join-Path $versions ('.stage-' + [guid]::NewGuid().ToString('N'))
        try {
            New-Item -ItemType Directory -Path $stage | Out-Null
            Get-ChildItem -LiteralPath $PSScriptRoot -Force | Copy-Item -Destination $stage -Recurse -Force
            $null = Verify-Package $stage
            [IO.Directory]::Move($stage,$target)
        } finally { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } }
    } else { $null = Verify-Package $target }
}
if (!$NoShortcut) {
    $desktop = [Environment]::GetFolderPath('DesktopDirectory')
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $desktop 'LKO PLAYER.lnk'))
    $shortcut.TargetPath = Join-Path $target 'Desktop.App.exe'
    $shortcut.WorkingDirectory = $target
    $shortcut.Save()
}
if ($key -ne $old) { Save-State $key $old }
Write-Output "LKO PLAYER instalado: $key"
Write-Output "Executavel: $(Join-Path $target 'Desktop.App.exe')"
