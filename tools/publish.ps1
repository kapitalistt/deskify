$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root "artifacts\Deskify"
Get-Process Deskify -ErrorAction SilentlyContinue | Where-Object { $_.Path -like "$out*" } | Stop-Process -Force
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
dotnet publish (Join-Path $root "src\Deskify.App\Deskify.App.csproj") -c Release -r win-x64 -p:Platform=x64 -o $out
if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
Write-Host "Deskify published to $out\Deskify.exe"
