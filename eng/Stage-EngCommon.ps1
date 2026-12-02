[CmdletBinding()]
param(
    [switch]$Clean
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path $PSScriptRoot -Parent
$source = Join-Path $PSScriptRoot 'common'
$dockerfiles = Get-ChildItem (Join-Path $repoRoot 'src') -Filter Dockerfile -File -Recurse |
    Where-Object {
        Select-String -LiteralPath $_.FullName -Pattern '^\s*COPY\s+(eng/common/|signing-keys/)' -Quiet
    }

foreach ($dockerfile in $dockerfiles) {
    Write-Host "Processing Dockerfile: $($dockerfile.FullName)"
    foreach ($item in @(
        @{ Pattern = '^\s*COPY\s+eng/common/'; Source = $source; Destination = 'eng/common' },
        @{ Pattern = '^\s*COPY\s+signing-keys/'; Source = (Join-Path $PSScriptRoot 'signing-keys'); Destination = 'signing-keys' }
    )) {
        if (-not (Select-String -LiteralPath $dockerfile.FullName -Pattern $item.Pattern -Quiet)) {
            continue
        }
        $destination = Join-Path $dockerfile.Directory.FullName $item.Destination
        if (Test-Path -LiteralPath $destination) {
            Remove-Item -LiteralPath $destination -Recurse -Force
        }
        if (-not $Clean) {
            Write-Host " - Destination for $($item.Destination): $destination"
            New-Item -Path (Split-Path $destination -Parent) -ItemType Directory -Force | Out-Null
            Copy-Item -LiteralPath $item.Source -Destination $destination -Recurse -Force
            Write-Host ""
        }
    }
}
