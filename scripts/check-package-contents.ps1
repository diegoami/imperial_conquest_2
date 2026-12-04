# Exercise the release packager with the candidate's data and asset manifests.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$repo = Split-Path -Parent $PSScriptRoot
$packager = Join-Path $PSScriptRoot 'package.ps1'
$stage = Join-Path ([IO.Path]::GetTempPath()) "ic2-package-$([Guid]::NewGuid())"
$worlds = Join-Path $stage 'data/worlds'
$obsoleteSidecars = @('china.terrain.b64', 'india.terrain.b64', 'mediterranean.terrain.b64')

function Assert-SameNames($Expected, $Actual, [string]$Description) {
    if (Compare-Object @($Expected | Sort-Object) @($Actual | Sort-Object) -CaseSensitive) {
        throw "$Description. Expected: $($Expected -join ', '). Found: $($Actual -join ', ')."
    }
}

try {
    New-Item -ItemType Directory -Path $stage | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo 'data') -Destination $stage -Recurse
    foreach ($pack in Get-ChildItem (Join-Path $repo 'assets/packs') -Directory) {
        $stagedPack = Join-Path $stage "assets/packs/$($pack.Name)"
        New-Item -ItemType Directory -Path $stagedPack -Force | Out-Null
        Copy-Item -LiteralPath (Join-Path $pack.FullName 'manifest.json') -Destination $stagedPack
    }

    $worldFiles = Get-ChildItem $worlds -Filter '*.json' -File
    $references = foreach ($world in $worldFiles) {
        $terrain = (Get-Content -LiteralPath $world.FullName -Raw | ConvertFrom-Json).terrain
        if ($terrain.encoding -eq 'base64') { $terrain.dataFile }
    }
    $expected = $references | Sort-Object -Unique
    if (@($references | Where-Object { $_ -ceq 'persia.terrain.b64' }).Count -lt 2) {
        throw 'Expected multiple worlds to share the Persia sidecar.'
    }
    foreach ($sidecar in $obsoleteSidecars) {
        if (-not (Test-Path -LiteralPath (Join-Path $worlds $sidecar) -PathType Leaf)) {
            throw "Expected authoring input '$sidecar' in the source data."
        }
    }

    if ($IsWindows) {
        # Rename the actual fixture, preserving the original lowercase references.
        $persia = Join-Path $worlds 'persia.terrain.b64'
        Rename-Item -LiteralPath $persia -NewName 'persia.test-rename'
        Rename-Item -LiteralPath (Join-Path $worlds 'persia.test-rename') -NewName 'Persia.terrain.b64'
        $expected = $expected -creplace '^persia\.terrain\.b64$', 'Persia.terrain.b64'
    }

    $before = @(Get-ChildItem $worlds -Filter '*.terrain.b64' -File | Select-Object -ExpandProperty Name)
    & pwsh -NoProfile -File $packager -StagedPackage $stage
    if ($LASTEXITCODE -ne 0) { throw "Package validation failed with code $LASTEXITCODE." }
    $after = @(Get-ChildItem $worlds -Filter '*.terrain.b64' -File | Select-Object -ExpandProperty Name)
    Assert-SameNames $expected $after 'Staged sidecars differ from the referenced set'
    $removed = @($before | Where-Object { $_ -cnotin $after })
    Assert-SameNames $obsoleteSidecars $removed 'Unexpected sidecars removed'

    Remove-Item -LiteralPath (Join-Path $worlds 'persia.terrain.b64')
    $output = & pwsh -NoProfile -File $packager -StagedPackage $stage 2>&1
    if ($LASTEXITCODE -ne 1 -or ($output | Out-String) -notmatch "names terrain sidecar 'persia\.terrain\.b64'.*does not carry") {
        throw "Expected a missing Persia sidecar to fail validation. Output: $output"
    }

    Write-Host "Package contents check passed ($($after.Count) retained, $($removed.Count) removed)."
}
finally {
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
}

# The missing-file probe deliberately returned 1. Report the result of the check itself.
exit 0
