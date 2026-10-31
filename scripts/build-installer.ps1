$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET 10 SDK first.' }
& "$PSScriptRoot\build-release.ps1" -SelfContained
$publish = Join-Path (Get-Location) 'publish\win-x64'
if (-not (Test-Path (Join-Path $publish 'LuckyCharm.exe'))) { throw 'Publish failed.' }
Write-Host "Portable release is ready: $publish\LuckyCharm.exe" -ForegroundColor Green
Write-Host "This build is intentionally installer-free: copy the folder anywhere and run LuckyCharm.exe." -ForegroundColor Cyan
