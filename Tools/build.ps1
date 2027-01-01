# Builds the finished game into Build\Dustline: Dustline.exe with everything it needs beside it.
# Starts every mission once, outside the screen, which also fills the folder Cache so that the first real start is fast.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$out = Join-Path $root 'Build\Dustline'
dotnet publish (Join-Path $root 'Game') -c Release -m:1 -o $out -p:DebugType=none -p:CopyOutputSymbolsToPublishDirectory=false -p:PublishDocumentationFiles=false -p:PublishReferencesDocumentationFiles=false
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($mission in 'Outpost07', 'Training', 'SaltFlats', 'Quarry', 'PumpStation', 'Northgate') {
    $clock = [Diagnostics.Stopwatch]::StartNew()
    $game = Start-Process (Join-Path $out 'Dustline.exe') -ArgumentList '--check', '--mission', $mission -PassThru -Wait
    if ($game.ExitCode -ne 0) { Write-Error "$mission does not start: error $($game.ExitCode)."; exit 1 }
    Write-Host ('{0} starts, {1:F1} s' -f $mission, $clock.Elapsed.TotalSeconds)
}
Write-Host "Ready: $out\Dustline.exe"
