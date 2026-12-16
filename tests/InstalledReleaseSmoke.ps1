# Usa apenas o ZIP oficial conhecido, com digest fixo, em instalação temporária da CI.
param([Parameter(Mandatory)][string]$Root, [Parameter(Mandatory)][string]$Installer)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Installer = (Resolve-Path -LiteralPath $Installer).Path
$package = Get-Content -LiteralPath (Join-Path (Split-Path $Installer) 'package-manifest.json') -Raw | ConvertFrom-Json
$expected = "$($package.version)-$($package.commit)"
$baseline = '0.24.0-45dc34036e6eb676ae26740e6e9575cc8b02fc8b'
$null = New-Item -ItemType Directory -Path $Root
$zip = Join-Path $Root 'baseline.zip'
$source = Join-Path $Root 'baseline'
$install = Join-Path $Root 'install'
Invoke-WebRequest -Uri 'https://github.com/Kaihub12/LKO-PLAYER/releases/download/v0.24.0/LKO-PLAYER-0.24.0-win-x64.zip' -OutFile $zip -MaximumRetryCount 2 -RetryIntervalSec 5
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne '55b02e1f96c2fb25c38fb642b71223e00054d5d8151b45dad2a85e80e82abf1f') {
    throw 'O ZIP de referencia diverge do artefato aprovado.'
}
[IO.Compression.ZipFile]::ExtractToDirectory($zip,$source)
function Check-Installed([string]$Current,[string]$Previous) {
    $state = Get-Content -LiteralPath (Join-Path $install 'install-state.json') -Raw | ConvertFrom-Json
    if ($state.current -ne $Current -or $state.previous -ne $Previous) { throw 'Estado incorreto depois da troca.' }
    $folder = Join-Path $install "versions/$Current"
    if ((Get-FileHash -LiteralPath (Join-Path $folder 'package-manifest.json')).Hash -ne $state.currentManifestSha256) {
        throw 'Manifesto diferente do registrado.'
    }
    $app = Start-Process -FilePath (Join-Path $folder 'Desktop.App.exe') -WorkingDirectory $folder -PassThru
    try {
        $deadline = (Get-Date).AddSeconds(45)
        do {
            Start-Sleep -Milliseconds 250
            $app.Refresh()
            if ($app.HasExited) { throw 'O aplicativo encerrou durante a troca.' }
            if ($app.MainWindowTitle -eq 'LKO PLAYER' -and $app.Responding) { break }
            if ((Get-Date) -ge $deadline) { throw 'A janela nao respondeu depois da troca.' }
        } while ($true)
        if (!$app.CloseMainWindow() -or !$app.WaitForExit(15000) -or $app.ExitCode -ne 0) { throw 'Falha ao fechar.' }
    } finally { if (!$app.HasExited) { $app.Kill() } }
}
& (Join-Path $source 'Instalar.ps1') -InstallRoot $install -NoShortcut
& $Installer -InstallRoot $install -NoShortcut
Check-Installed $expected $baseline
& $Installer -InstallRoot $install -NoShortcut -Rollback
Check-Installed $baseline $expected
& $Installer -InstallRoot $install -NoShortcut -Rollback
Check-Installed $expected $baseline
Write-Output 'Upgrade e rollback bidirecional de binarios reais com abertura WPF aprovados.'
