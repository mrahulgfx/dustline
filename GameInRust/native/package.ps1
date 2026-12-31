# Builds the finished game into Dustline-Native: the program with its assets beside it. Run: powershell -File native\package.ps1
$ErrorActionPreference = 'Stop'
$to = Join-Path $PSScriptRoot '..\Dustline-Native'
Push-Location $PSScriptRoot
try { cargo build --release -j 8; if ($LASTEXITCODE) { throw 'The build failed.' } } finally { Pop-Location }
New-Item -ItemType Directory -Force $to | Out-Null
Copy-Item (Join-Path $PSScriptRoot 'target\release\dustline.exe') (Join-Path $to 'Dustline.exe') -Force
robocopy (Join-Path $PSScriptRoot 'assets') (Join-Path $to 'assets') /MIR /NJH /NJS /NFL /NDL
if ($LASTEXITCODE -ge 8) { throw 'Copying the assets failed.' }
exit 0
