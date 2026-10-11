param(
    [ValidatePattern('^[a-z0-9-]+$')][string]$Label = 'room-admission-reviewed',
    [string[]]$AdditionalTests = @()
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$run = Join-Path $project ('build\next-round\' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$installedBefore = (Get-FileHash -LiteralPath $installed).Hash
$paths = @(
    Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File
    foreach ($folder in @('sprites', 'browser-sprites')) {
        Get-ChildItem -LiteralPath (Join-Path $project "docs\lobby-v1\assets\$folder") -Filter '*.png' -File
    }
    Get-Item -LiteralPath (Join-Path $project 'build_and_run.ps1')
    foreach ($name in @('RoomAdmissionTests.cs', 'RoomAdmissionIntegrationTests.cs', 'RoomEntryScopeTests.cs',
        'RoomEntryNativeIlTests.cs', 'test_room_admission.ps1', 'test_room_entry_native_il.ps1', 'build_room_admission_candidate.ps1')) {
        Get-Item -LiteralPath (Join-Path $PSScriptRoot $name)
    }
    foreach ($name in $AdditionalTests) {
        Get-Item -LiteralPath (Join-Path $PSScriptRoot $name)
    }
)
$paths = @($paths | Sort-Object FullName -Unique)
$manifest = @(
    foreach ($file in $paths) {
        $relative = [IO.Path]::GetRelativePath($project, $file.FullName)
        $snapshot = Join-Path $inputs $relative
        $null = New-Item -ItemType Directory -Path (Split-Path -Parent $snapshot) -Force
        Copy-Item -LiteralPath $file.FullName -Destination $snapshot
        [pscustomobject]@{ source = $file.FullName; snapshot = $snapshot; sha256 = (Get-FileHash -LiteralPath $snapshot).Hash }
    }
)
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
# BuildOnly resolves references relative to the real game tree; verify every
# frozen source still matches both immediately before and after compilation.
function Assert-Inputs {
    foreach ($entry in $manifest) {
        if ((Get-FileHash -LiteralPath $entry.source).Hash -ne $entry.sha256) {
            throw "Build input changed: $($entry.source)"
        }
    }
}
Assert-Inputs
& (Join-Path $project 'build_and_run.ps1') -BuildOnly *>&1 |
    Tee-Object -FilePath (Join-Path $run 'build.log') | Write-Host
Assert-Inputs
$installedAfter = (Get-FileHash -LiteralPath $installed).Hash
if ($installedBefore -ne $installedAfter) { throw 'Formal plugin changed during BuildOnly' }
$product = Join-Path $run 'EtgMultiplayerMod.dll'
Copy-Item -LiteralPath (Join-Path $project 'build\EtgMultiplayerMod.dll') -Destination $product
$protocolSource = [IO.File]::ReadAllText((Join-Path $inputs 'src\EtgMultiplayerProtocol.cs'))
$protocolMatch = [regex]::Match($protocolSource, '(?m)^\s*public const byte Revision = (\d+);')
if (-not $protocolMatch.Success) { throw 'Frozen protocol revision not found' }
$productSha256 = (Get-FileHash -LiteralPath $product).Hash
[pscustomobject]@{
    createdAt = (Get-Date).ToString('o')
    protocol = [int]$protocolMatch.Groups[1].Value
    productSha256 = $productSha256
    installedBefore = $installedBefore
    installedAfter = $installedAfter
    inputCount = $manifest.Count
    buildOnly = $true
    nativeUnityExecution = $false
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'verification.json') -Encoding utf8
# R2 refuses an unknown DLL unless every declared current input is pinned. The
# profile identifies this candidate; it is not a gameplay or recovery verdict.
[ordered]@{
    candidateId = $Label + '-' + $productSha256.Substring(0, 12)
    protocol = [int]$protocolMatch.Groups[1].Value
    recovery = 'not-declared-by-build'
    productSha256 = $productSha256
    inputs = @($manifest | ForEach-Object {
        [pscustomobject]@{ path=[IO.Path]::GetRelativePath($game, $_.source); sha256=$_.sha256 }
    })
} | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'candidate-profile.json') -Encoding utf8
Write-Output "ROOM-ADMISSION-CANDIDATE $run"
