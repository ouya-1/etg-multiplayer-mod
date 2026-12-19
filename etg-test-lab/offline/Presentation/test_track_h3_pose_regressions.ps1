#requires -Version 7.0
# Offline Track H3. Keep each projection (and each allocation run) in its own CLR.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')

function Invoke-H3Suite([string]$File, [string[]]$Expected, [switch]$SupplementOnly) {
    $path = (Get-TestInputPlainItem (Join-Path $PSScriptRoot $File)).FullName
    $flags = @()
    if ($SupplementOnly) { $flags += '-SupplementOnly' }
    $output = @(& pwsh -NoProfile -NonInteractive -File $path @flags 2>&1)
    $status = $LASTEXITCODE
    $lines = @($output | ForEach-Object { "$_" })
    $lines
    if ($status -ne 0 -or $lines.Count -ne $Expected.Count) {
        throw "$File $flags exit=$status, expected $($Expected.Count) result lines, got $($lines.Count)"
    }
    for ($i = 0; $i -lt $Expected.Count; $i++) {
        if ($lines[$i] -cnotmatch "^$($Expected[$i])$") {
            throw "$File $flags unexpected result: $($lines[$i])"
        }
    }
}

Invoke-H3Suite '../World/test_plan_w3_g3_pose_batch.ps1' @(
    'POSE_BATCH PASS fallback=132 worldBatches=3 wrongFloorSends=0'
    'PASS 1\.\.4 origins, sibling isolation, overwrite, fallback\. Codec 3->1; host remote relays 6->3; including separate local sends 9->6\.'
)

foreach ($supplement in $false, $true) {
    $cases = @('origin-key', 'pose-send-prefix')
    $checks = 52
    if (!$supplement) {
        $cases = @('envelope', 'header', 'pose') + $cases
        $checks = 1457
    }
    $expected = @(
        foreach ($case in $cases) {
            "ALLOC $case iterations=20000 actual=(\d+) required=\1 excess=0 legacyTemporaryBytes=\d+"
        }
        "PACKET_ALLOCATION checks=$checks semanticFailures=0 allocationFailures=0 native=false"
        'PACKET_ALLOCATION_RESULT passed in-memory C#5/CoreCLR reusedPose=True'
    )
    Invoke-H3Suite '../../contracts/test_packet_allocation.ps1' $expected -SupplementOnly:$supplement
}

Invoke-H3Suite '../Gameplay/test_sync_clown_mask_divzero.ps1' @(
    'Plain library with missing mask, 100000 reused sends: 0 B, additional DB reads=0'
    'CLOWN_MASK PASS checks=203 failures=0 unsafeCalls=0 C#5 in-memory, native=false'
)
'Track H3 PASS 3/3 allocationCases=5+2 iterations=20000 excess=0 unsafeCalls=0 C#5/CoreCLR native=false'
