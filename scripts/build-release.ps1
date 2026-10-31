param(
  [switch]$SelfContained
)
$ErrorActionPreference = 'Stop'
Set-Location (Split-Path $PSScriptRoot -Parent)

if ($SelfContained) {
  dotnet publish LuckyCharm.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish\win-x64
} else {
  dotnet publish LuckyCharm.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o publish\win-x64-framework
}
Write-Host "Release created under publish\\" -ForegroundColor Green
