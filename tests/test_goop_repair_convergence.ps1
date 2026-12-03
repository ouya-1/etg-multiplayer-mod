param([switch]$ExpectCurrentFailure)
# Offline convergence suite for #253.  The product members are re-extracted with Roslyn from the
# live source on every case, so a mutation of the product text must be caught by the same fixture
# that passes the current tree.  No native execution: fixtures stand in for the native and
# transport boundaries only.
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$source = Join-Path $project 'src'
$fixture = Join-Path $PSScriptRoot 'GoopRepairConvergenceTests.cs'
$wire = Join-Path $source 'EtgMultiplayerGoopWire.cs'
$protocol = Join-Path $source 'EtgMultiplayerProtocol.cs'
$extractor = Join-Path $project 'tools/extract_product_members.ps1'
$roslynRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$out = Join-Path $project ('build/goop-repair-convergence-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$switches = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-optimize+', '-target:exe')
foreach ($required in @($fixture, $wire, $protocol, $extractor, $csc) +
    @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll' | ForEach-Object { Join-Path $roslynRoot $_ })) {
    if (-not (Test-Path -LiteralPath $required)) { throw "INPUT_BINDING: not found: $required" }
}
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
# The request builder runs with the product's own revision, so bind it before the first compile.
$revisionText = [IO.File]::ReadAllText($protocol)
$revisionMatch = [regex]::Match($revisionText, 'public const byte Revision = (\d+);')
if (-not $revisionMatch.Success) { throw 'REVISION_BINDING: Revision constant not found' }
$revision = [int]$revisionMatch.Groups[1].Value
if ($revision -ne 140) { throw "REVISION_BINDING: expected 140, found $revision" }
New-Item -ItemType Directory -Force $out | Out-Null

$members = @{
    'EtgMultiplayerGoop.cs' = @('TickGoopRepair', 'GoopBaselineWantAllowed', 'RequestGoopBaseline',
        'GoopRepairSettled', 'NoteGoopUnresolved', 'SettleGoopOp', 'MarkGoopOpApplied', 'MinGoopUnresolved',
        'GoopCut', 'RequestGoopReplay', 'NoteGoopDefinitionNeed', 'GoopDefinitionWant', 'CheckGoopRepairResidual',
        'GoopReplayRequestSeconds', 'GoopBaselineRepeatSeconds', 'GoopRepairStallLimit',
        'GoopRepairNoProgressLimit', 'GoopRepairSnapshotWaitMaxSeconds', 'GoopRepairSnapshotWaitCap',
        'GoopRepairAskPerIdCap', 'GoopJournalCapacity', 'GoopUnresolvedCapacity', '?goopBaselineTailPending')
    'EtgMultiplayerGoopBaseline.cs' = @('clientGoopBaselineId', 'clientGoopBaselinePhase', 'goopBaselineShapeRejects',
        'GoopBaselinePhaseIdle', 'GoopBaselinePhaseAwaitingParts', 'GoopBaselinePhaseAwaitingEnd',
        'GoopBaselinePhaseInstalling', 'GoopBaselinePhaseCommitting')
}
$mutations = @(
    @{ name = 'stall-limit-lowered'; file = 'EtgMultiplayerGoop.cs'
       old = 'private const int GoopRepairStallLimit = 3;'; new = 'private const int GoopRepairStallLimit = 1;' }
    @{ name = 'ask-cap-lowered'; file = 'EtgMultiplayerGoop.cs'
       old = 'private const int GoopRepairAskPerIdCap = 2;'; new = 'private const int GoopRepairAskPerIdCap = 1;' }
    @{ name = 'in-flight-suppression-removed'; file = 'EtgMultiplayerGoop.cs'
       old = 'goopRepairBaselineAckWhileBusy++;'; new = 'goopRepairBaselineAckWhileBusy += 0;' }
    @{ name = 'residual-count-removed'; file = 'EtgMultiplayerGoop.cs'
       old = 'goopRepairResidualFloorEnds++;'; new = 'goopRepairResidualFloorEnds += 0;' }
)

function Invoke-Case([string]$Name, [string]$SourceDir, [bool]$ExpectedPass) {
    $caseDir = Join-Path $out $Name
    New-Item -ItemType Directory -Force $caseDir | Out-Null
    $extracted = Join-Path $caseDir 'extracted.cs'
    $identity = Join-Path $caseDir 'identity.json'
    & $extractor -Source $SourceDir -Out $extracted -Members $members -Usings @() > $null
    if (-not (Test-Path -LiteralPath $extracted)) { throw "EXTRACTION_FAILED: $Name" }
    Copy-Item -LiteralPath "$extracted.identity.json" -Destination $identity -Force
    $exe = Join-Path $caseDir 'GoopRepairConvergenceTests.exe'
    $log = Join-Path $caseDir 'run.log'
    & $csc @switches "/out:$exe" $extracted $fixture $wire 2>&1 | Tee-Object -FilePath $log | Write-Host
    if ($LASTEXITCODE -ne 0) { throw "COMPILATION_FAILED: $Name" }
    & $exe 2>&1 | Tee-Object -FilePath $log -Append | Write-Host
    $code = $LASTEXITCODE
    if (($code -eq 0) -ne $ExpectedPass) {
        throw "UNEXPECTED_RESULT: $Name exit=$code expectedPass=$ExpectedPass"
    }
    return [ordered]@{ name = $Name; exit = $code; expectedPass = $ExpectedPass; matched = $true
        extractedSha256 = (Get-FileHash -Algorithm SHA256 $extracted).Hash
        identitySha256 = (Get-FileHash -Algorithm SHA256 $identity).Hash }
}

$cases = @()
$cases += Invoke-Case 'current' $source (-not $ExpectCurrentFailure)
if (-not $ExpectCurrentFailure) {
    foreach ($mutation in $mutations) {
        $mutated = Join-Path $out ('src-' + $mutation.name)
        New-Item -ItemType Directory -Force $mutated | Out-Null
        foreach ($file in @('EtgMultiplayerGoop.cs', 'EtgMultiplayerGoopWire.cs', 'EtgMultiplayerGoopBaseline.cs',
                'EtgMultiplayerProtocol.cs')) {
            Copy-Item -LiteralPath (Join-Path $source $file) -Destination (Join-Path $mutated $file)
        }
        $target = Join-Path $mutated $mutation.file
        $text = [IO.File]::ReadAllText($target)
        $hits = ([regex]::Matches($text, [regex]::Escape($mutation.old))).Count
        if ($hits -ne 1) { throw "MUTATION_TARGET: $($mutation.name) hits=$hits" }
        [IO.File]::WriteAllText($target, $text.Replace($mutation.old, $mutation.new))
        $cases += Invoke-Case $mutation.name $mutated $false
    }
}
[ordered]@{
    status = 'PASS'; nativeUnityExecution = $false; expectCurrentFailure = [bool]$ExpectCurrentFailure
    productRevision = $revision
    inputs = [ordered]@{
        source = $source; fixture = @{ path = $fixture; sha256 = (Get-FileHash -Algorithm SHA256 $fixture).Hash }
        wire = @{ path = $wire; sha256 = (Get-FileHash -Algorithm SHA256 $wire).Hash }
        extractor = @{ path = $extractor; sha256 = (Get-FileHash -Algorithm SHA256 $extractor).Hash }
        compiler = @{ path = $csc; sha256 = (Get-FileHash -Algorithm SHA256 $csc).Hash }
        goop = @{ path = (Join-Path $source 'EtgMultiplayerGoop.cs'); sha256 = (Get-FileHash -Algorithm SHA256 (Join-Path $source 'EtgMultiplayerGoop.cs')).Hash }
        baseline = @{ path = (Join-Path $source 'EtgMultiplayerGoopBaseline.cs'); sha256 = (Get-FileHash -Algorithm SHA256 (Join-Path $source 'EtgMultiplayerGoopBaseline.cs')).Hash }
    }
    cases = $cases
    uncovered = @('native install path (D0-B) needs the in-game witness', 'ApplyGoopOp sentinel path and handler placement are covered by the issue9 suite, not this one')
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_REPAIR_CONVERGENCE_RESULT $out"
exit 0
