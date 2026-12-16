param(
    [string]$InstallRoot = (Join-Path $env:LOCALAPPDATA 'LKO Player'),
    [switch]$Rollback,
    [switch]$NoShortcut
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$InstallRoot = [IO.Path]::GetFullPath($InstallRoot)
$sourceRoot = [IO.Path]::GetFullPath($PSScriptRoot)
$sourcePrefix = $sourceRoot.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
if (!$Rollback -and ($InstallRoot.Equals($sourceRoot,[StringComparison]::OrdinalIgnoreCase) -or $InstallRoot.StartsWith($sourcePrefix,[StringComparison]::OrdinalIgnoreCase))) { throw 'O destino nao pode ficar dentro do pacote.' }
if (Get-Process -Name 'Desktop.App' -ErrorAction SilentlyContinue) { throw 'Feche o LKO PLAYER antes de continuar.' }
$versions = Join-Path $InstallRoot 'versions'
$stateFile = Join-Path $InstallRoot 'install-state.json'
foreach ($folder in @($InstallRoot,$versions)) {
    $directory = [IO.Directory]::CreateDirectory($folder)
    if ($directory.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Pasta de instalacao redirecionada.' }
}

function Verify-Package([string]$Folder,[string]$ExpectedDigest = '') {
    $rootItem = Get-Item -LiteralPath $Folder -Force
    if (!$rootItem.PSIsContainer -or $rootItem.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Pasta de pacote invalida.' }
    $manifestFile = Get-Item -LiteralPath (Join-Path $Folder 'package-manifest.json') -Force
    if ($manifestFile.PSIsContainer -or $manifestFile.Length -gt 4194304 -or $manifestFile.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Manifesto invalido.' }
    $bytes = [IO.File]::ReadAllBytes($manifestFile.FullName)
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [BitConverter]::ToString($sha.ComputeHash($bytes)).Replace('-','') }
    finally { $sha.Dispose() }
    if ($ExpectedDigest -and $digest -ne $ExpectedDigest) { throw 'Manifesto diferente do pacote verificado.' }
    $manifest = [Text.Encoding]::UTF8.GetString($bytes).TrimStart([char]0xfeff) | ConvertFrom-Json
    if ($manifest.commit -isnot [string] -or $manifest.commit -notmatch '^[0-9a-f]{40}\z' -or
        $manifest.version -isnot [string] -or $manifest.version -notmatch '^[0-9]+\.[0-9]+\.[0-9]+\z' -or
        $manifest.files -isnot [array]) { throw 'Manifesto invalido.' }
    $root = [IO.Path]::GetFullPath($Folder)
    $prefix = $root.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    if (@($manifest.files).Count -gt 20000) { throw 'Manifesto excede limite de arquivos.' }
    $actual = @(foreach ($item in Get-ChildItem -LiteralPath $root -Recurse -Force) {
        if ($item.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Pacote contem links ou juncoes.' }
        if (!$item.PSIsContainer -and $item.FullName -ne $manifestFile.FullName) { $item }
    })
    foreach ($entry in $manifest.files) {
        if ($entry.path -isnot [string] -or [IO.Path]::IsPathRooted($entry.path) -or
            $entry.path -match '[:\x00-\x1f]|[. ]([\\/]|$)|[\\/]{2}') { throw 'Caminho de manifesto invalido.' }
        $path = [IO.Path]::GetFullPath((Join-Path $root $entry.path))
        if (!$path.StartsWith($prefix,[StringComparison]::OrdinalIgnoreCase) -or
            !$seen.Add($path) -or $entry.sha256 -isnot [string] -or $entry.sha256 -notmatch '^[a-fA-F0-9]{64}\z') { throw 'Entrada de manifesto invalida.' }
        if (!(Test-Path -LiteralPath $path -PathType Leaf) -or
            (Get-Item -LiteralPath $path).Attributes.HasFlag([IO.FileAttributes]::ReparsePoint) -or
            (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256) { throw 'Falha de integridade do pacote.' }
    }
    if ($actual.Count -ne $seen.Count -or @($actual | Where-Object { !$seen.Contains($_.FullName) }).Count -ne 0 -or
        !$seen.Contains((Join-Path $root 'Desktop.App.exe'))) { throw 'Pacote incompleto ou com arquivos extras.' }
    return @{version=$manifest.version; commit=$manifest.commit; digest=$digest; paths=$seen}
}
function Resolve-Version([string]$Key) {
    if ($Key -notmatch '^[0-9]+\.[0-9]+\.[0-9]+-[0-9a-f]{40}\z') { throw 'Versao instalada invalida.' }
    return (Join-Path $versions $Key)
}
function Read-Digest($State,[string]$Name) {
    $property = $State.PSObject.Properties[$Name]
    if (!$property) { return '' } # Estados anteriores a 0.24.
    $value = [string]$property.Value
    if ($value -and $value -notmatch '^[0-9a-f]{64}\z') { throw 'Resumo de manifesto invalido.' }
    return $value
}
function Save-State([string]$Current,[string]$Previous,[string]$CurrentDigest,[string]$PreviousDigest) {
    $temp = $stateFile + '.' + [guid]::NewGuid().ToString('N') + '.tmp'
    try {
        @{ current=$Current; previous=$Previous; currentManifestSha256=$CurrentDigest; previousManifestSha256=$PreviousDigest } |
            ConvertTo-Json | Set-Content -LiteralPath $temp -Encoding UTF8
        [IO.File]::Move($temp,$stateFile,$true)
    } finally { if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force } }
}
$old = ''; $previous = ''; $oldDigest = ''; $previousDigest = ''
if (Test-Path -LiteralPath $stateFile) {
    $stateInfo = Get-Item -LiteralPath $stateFile -Force
    if ($stateInfo.PSIsContainer -or $stateInfo.Length -gt 16384 -or $stateInfo.Attributes.HasFlag([IO.FileAttributes]::ReparsePoint)) { throw 'Estado invalido.' }
    $state = Get-Content -LiteralPath $stateFile -Raw | ConvertFrom-Json
    $old = [string]$state.current; $previous = [string]$state.previous
    $oldDigest = Read-Digest $state 'currentManifestSha256'
    $previousDigest = Read-Digest $state 'previousManifestSha256'
    if ($old) { $null = Resolve-Version $old }
    if ($previous) { $null = Resolve-Version $previous }
}
if ($Rollback) {
    if (!$previous) { throw 'Nao existe instalacao anterior.' }
    $key = $previous
    $target = Resolve-Version $key
    $manifest = Verify-Package $target $previousDigest
    if ($key -ne "$($manifest.version)-$($manifest.commit)") { throw 'Versao anterior inconsistente.' }
} else {
    $manifest = Verify-Package $PSScriptRoot
    $key = "$($manifest.version)-$($manifest.commit)"
    if (($key -eq $old -and $oldDigest -and $oldDigest -ne $manifest.digest) -or
        ($key -eq $previous -and $previousDigest -and $previousDigest -ne $manifest.digest)) { throw 'Manifesto diferente da versao ja instalada.' }
    $target = Resolve-Version $key
    if (!(Test-Path -LiteralPath $target)) {
        $stage = Join-Path $versions ('.stage-' + [guid]::NewGuid().ToString('N'))
        try {
            $null = [IO.Directory]::CreateDirectory($stage)
            # Copiar somente o conjunto validado evita redescobrir a pasta de destino.
            foreach ($file in $manifest.paths) {
                $destination = Join-Path $stage ([IO.Path]::GetRelativePath($sourceRoot,$file))
                $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($destination))
                [IO.File]::Copy($file,$destination)
            }
            [IO.File]::Copy((Join-Path $sourceRoot 'package-manifest.json'),(Join-Path $stage 'package-manifest.json'))
            $null = Verify-Package $stage $manifest.digest
            [IO.Directory]::Move($stage,$target)
        } finally { if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force } }
    } else {
        $null = Verify-Package $target $manifest.digest
    }
}
if (!$NoShortcut) {
    $desktop = [Environment]::GetFolderPath('DesktopDirectory')
    $shell = New-Object -ComObject WScript.Shell
    $shortcut = $shell.CreateShortcut((Join-Path $desktop 'LKO PLAYER.lnk'))
    $shortcut.TargetPath = Join-Path $target 'Desktop.App.exe'
    $shortcut.WorkingDirectory = $target
    $shortcut.Save()
}
if ($key -ne $old) { Save-State $key $old $manifest.digest $oldDigest }
elseif (!$oldDigest) { Save-State $key $previous $manifest.digest $previousDigest }
Write-Output "LKO PLAYER instalado: $key"
Write-Output "Executavel: $(Join-Path $target 'Desktop.App.exe')"
