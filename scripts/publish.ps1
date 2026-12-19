# Builds the single portable exe: artifacts\claude-usage-overlay.exe
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts'
dotnet publish (Join-Path $root 'src\ClaudeUsageOverlay\ClaudeUsageOverlay.csproj') -c Release -o $output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Get-ChildItem $output | Where-Object { $_.Name -ne 'claude-usage-overlay.exe' } | Remove-Item -Recurse -Force
Get-Item (Join-Path $output 'claude-usage-overlay.exe') | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
