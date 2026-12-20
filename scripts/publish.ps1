# Builds the downloads under artifacts\:
#   claude-usage-overlay.exe        portable exe with the .NET runtime
#   claude-usage-overlay.zip        the same exe, zipped
#   claude-usage-overlay-small.exe  needs the .NET 10 Desktop Runtime (x64)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$output = Join-Path $root 'artifacts'
$staging = Join-Path $output 'staging'

function Publish-Variant([string]$selfContained, [string]$fileName) {
    # Intermediate files of the other variant end up in the bundle and crash the small exe at start.
    foreach ($project in 'ClaudeUsageOverlay', 'ClaudeUsageOverlay.Core') {
        foreach ($folder in 'bin\Release', 'obj\Release') {
            $path = Join-Path $root "src\$project\$folder"
            if (Test-Path $path) { Remove-Item $path -Recurse -Force }
        }
    }

    dotnet publish (Join-Path $root 'src\ClaudeUsageOverlay\ClaudeUsageOverlay.csproj') -c Release -o $staging "-p:SelfContained=$selfContained"
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    Move-Item (Join-Path $staging 'claude-usage-overlay.exe') (Join-Path $output $fileName) -Force
    Remove-Item $staging -Recurse -Force
}

if (Test-Path $output) { Remove-Item (Join-Path $output '*') -Recurse -Force }
Publish-Variant 'false' 'claude-usage-overlay-small.exe'
Publish-Variant 'true' 'claude-usage-overlay.exe'
Compress-Archive (Join-Path $output 'claude-usage-overlay.exe') (Join-Path $output 'claude-usage-overlay.zip') -CompressionLevel Optimal
Get-ChildItem $output | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } }
