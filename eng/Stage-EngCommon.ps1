[CmdletBinding()]
param(
    [switch]$Clean
)

# Stages shared build inputs into the Docker build contexts that use them:
#   COPY eng/common/...        <- eng/common/
#   COPY .signing-keys/<key>   <- signing-keys/<key> in the nearest directory at or above the
#                                 Dockerfile (below src/), otherwise eng/signing-keys/<key>
# A key is staged only if it matches its <key>.sha256 file.

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path $PSScriptRoot -Parent
$srcRoot = Join-Path $repoRoot 'src'
$engCommon = Join-Path $PSScriptRoot 'common'
$sharedKeys = Join-Path $PSScriptRoot 'signing-keys'

$engCommonPattern = '^\s*COPY\s+eng/common/'
$signingKeyPattern = '^\s*COPY\s+(?:--\S+\s+)*\.signing-keys/(\S*)'

function Find-SigningKey([string]$Name, [System.IO.FileInfo]$Dockerfile) {
    if ($Name -notmatch '^[A-Za-z0-9._-]+\.asc$') {
        throw "$($Dockerfile.FullName): 'COPY .signing-keys/$Name' must name a single .asc file."
    }

    for ($directory = $Dockerfile.Directory;
         $directory -and $directory.FullName.Length -gt $srcRoot.Length;
         $directory = $directory.Parent) {
        $candidate = Join-Path (Join-Path $directory.FullName 'signing-keys') $Name
        if (Test-Path -LiteralPath $candidate -PathType Leaf) {
            return $candidate
        }
    }

    $candidate = Join-Path $sharedKeys $Name
    if (Test-Path -LiteralPath $candidate -PathType Leaf) {
        return $candidate
    }

    throw "$($Dockerfile.FullName): signing key '$Name' was not found in a signing-keys directory above the Dockerfile or in $sharedKeys."
}

# Fails unless the key matches the "<sha256>  <file name>" line in the .sha256 file next to it.
function Assert-SigningKeyHash([string]$Key) {
    $hashFile = "$Key.sha256"
    if (-not (Test-Path -LiteralPath $hashFile -PathType Leaf)) {
        throw "${Key}: hash file '$hashFile' is missing."
    }

    $expected = (Get-Content -LiteralPath $hashFile -Raw).TrimEnd()
    $hash = (Get-FileHash -LiteralPath $Key -Algorithm SHA256).Hash.ToLowerInvariant()
    $actual = "$hash  $(Split-Path $Key -Leaf)"
    if ($actual -cne $expected) {
        throw "${Key}: does not match '$hashFile'. Expected '$expected' but computed '$actual'."
    }
}

foreach ($dockerfile in Get-ChildItem $srcRoot -Filter Dockerfile -File -Recurse) {
    $usesEngCommon = Select-String -LiteralPath $dockerfile.FullName -Pattern $engCommonPattern -Quiet
    $keyNames = @(Select-String -LiteralPath $dockerfile.FullName -Pattern $signingKeyPattern |
        ForEach-Object { $_.Matches[0].Groups[1].Value } |
        Sort-Object -Unique)

    if (-not $usesEngCommon -and $keyNames.Count -eq 0) {
        continue
    }

    Write-Host "Processing Dockerfile: $($dockerfile.FullName)"
    $context = $dockerfile.Directory.FullName

    if ($usesEngCommon) {
        $engDirectory = Join-Path $context 'eng'
        $destination = Join-Path $engDirectory 'common'
        if (Test-Path -LiteralPath $destination) {
            Remove-Item -LiteralPath $destination -Recurse -Force
        }
        if (-not $Clean) {
            Write-Host " - eng/common: $destination"
            New-Item -Path $engDirectory -ItemType Directory -Force | Out-Null
            Copy-Item -LiteralPath $engCommon -Destination $engDirectory -Recurse -Force
        }
    }

    if ($keyNames.Count -gt 0) {
        $destination = Join-Path $context '.signing-keys'
        if (Test-Path -LiteralPath $destination) {
            Remove-Item -LiteralPath $destination -Recurse -Force
        }
        if (-not $Clean) {
            New-Item -Path $destination -ItemType Directory -Force | Out-Null
            foreach ($keyName in $keyNames) {
                $key = Find-SigningKey $keyName $dockerfile
                Assert-SigningKeyHash $key
                Write-Host " - .signing-keys/${keyName}: $key"
                Copy-Item -LiteralPath $key -Destination $destination -Force
            }
        }
    }
}
