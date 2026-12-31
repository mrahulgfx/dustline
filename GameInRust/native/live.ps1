# The live version: plays the game, watches its files, builds them again when one changes and refreshes the game at the same place.
# Run "Dustline Live.bat". It keeps its own saves in native\target\live, so the real ones are never touched.
$root = $PSScriptRoot
$home_ = Join-Path $root 'target\live'
New-Item -ItemType Directory -Force $home_ | Out-Null
$env:DUSTLINE_SAVES = $home_
$exe = Join-Path $home_ 'dustline-live.exe'
$ask = Join-Path $home_ 'refresh'
$Host.UI.RawUI.WindowTitle = 'Dustline Live'

function Get-Newest { (Get-ChildItem (Join-Path $root 'src'), (Join-Path $root 'assets'), (Join-Path $root 'Cargo.toml') -Recurse -File | Measure-Object LastWriteTimeUtc -Maximum).Maximum }
function Test-Build {
    Write-Host "$(Get-Date -Format T)  Building..." -ForegroundColor Yellow
    Push-Location $root
    cargo build
    $good = $LASTEXITCODE -eq 0
    Pop-Location
    if (-not $good) { Write-Host "$(Get-Date -Format T)  That does not build. The game goes on as it was; save a file to try again." -ForegroundColor Red }
    $good
}

$seen = Get-Newest
while (-not (Test-Build | Select-Object -Last 1)) {
    while ((Get-Newest) -eq $seen) { Start-Sleep -Seconds 1 }
    $seen = Get-Newest
}
while ($true) {
    # The program that runs is a copy, or Windows would not let the next one be built.
    Copy-Item (Join-Path $root 'target\debug\dustline.exe') $exe -Force
    Remove-Item $ask -ErrorAction SilentlyContinue
    $game = Start-Process $exe '--windowed', '--live-edit' -PassThru
    $null = $game.Handle  # without it the exit code stays empty
    Write-Host "$(Get-Date -Format T)  Playing. Change a file and the game refreshes by itself; F5 refreshes it by hand." -ForegroundColor Green
    while (-not $game.WaitForExit(1000)) {
        $now = Get-Newest
        if ($now -eq $seen) { continue }
        # Wait until whatever writes has finished writing.
        do { $last = $now; Start-Sleep -Seconds 1; $now = Get-Newest } while ($now -ne $last)
        $seen = $now
        if (Test-Build | Select-Object -Last 1) { New-Item -ItemType File -Force $ask | Out-Null }
    }
    if ($game.ExitCode -ne 5) { Write-Host 'The game was closed.'; break }
}
