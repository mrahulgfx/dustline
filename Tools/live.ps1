# The live version: plays the game, watches its files, builds them again when one changes and refreshes the game at the same place.
# Run "Dustline Live.bat". Two folders take turns, or Windows would not let the next version be built while this one runs.
param([switch]$Minimized)
$root = Split-Path $PSScriptRoot
$live = Join-Path $root 'Game\bin\live'
New-Item -ItemType Directory -Force $live | Out-Null
$ask = Join-Path $live 'refresh'
Remove-Item $ask, (Join-Path $live 'place.json') -ErrorAction SilentlyContinue
try { $Host.UI.RawUI.WindowTitle = 'Dustline Live' } catch { }

function Get-Newest {
    ('Engine', 'Engine.Graphics.DirectX12', 'Game', 'Shaders', 'Assets', 'Config' | ForEach-Object { Get-ChildItem (Join-Path $root $_) -Recurse -File } |
        Where-Object { $_.FullName -notmatch '\\(bin|obj)\\' } | Measure-Object LastWriteTimeUtc -Maximum).Maximum
}
function Test-Build($folder) {
    Write-Host "$(Get-Date -Format T)  Building..." -ForegroundColor Yellow
    dotnet build (Join-Path $root 'Game\Game.csproj') -c Release -o $folder -v q -nologo | Out-Host
    $good = $LASTEXITCODE -eq 0
    if (-not $good) { Write-Host "$(Get-Date -Format T)  That does not build. The game goes on as it was; save a file to try again." -ForegroundColor Red }
    $good
}

$turn = 0
$folders = (Join-Path $live 'a'), (Join-Path $live 'b')
$seen = Get-Newest
while (-not (Test-Build $folders[$turn])) {
    while ((Get-Newest) -eq $seen) { Start-Sleep -Seconds 1 }
    $seen = Get-Newest
}
while ($true) {
    $options = @{}
    if ($Minimized) { $options.WindowStyle = 'Minimized' }
    $game = Start-Process (Join-Path $folders[$turn] 'Dustline.exe') "--live `"$live`"" -PassThru @options
    $null = $game.Handle  # without it the exit code stays empty
    Write-Host "$(Get-Date -Format T)  Playing. Change a file and the game refreshes by itself; F5 refreshes it by hand." -ForegroundColor Green
    $next = $turn
    while (-not $game.WaitForExit(1000)) {
        $now = Get-Newest
        if ($now -eq $seen) { continue }
        # Wait until whatever writes has finished writing.
        do { $last = $now; Start-Sleep -Seconds 1; $now = Get-Newest } while ($now -ne $last)
        $seen = $now
        if (Test-Build $folders[1 - $turn]) { $next = 1 - $turn; New-Item -ItemType File -Force $ask | Out-Null }
    }
    if ($game.ExitCode -ne 5) { Write-Host 'The game was closed.'; break }
    $turn = $next
}
