param([string]$OutputDirectory = '', [string]$CandidateManifest = '', [string]$PreR4Dll = '')

# R4 offline gate (plan 7.1/7.5):
#   1. compile the shared Unity-free goop contract + the legacy reference and run
#      the dual-run cases (each must be a counterexample on the old semantics and
#      pass on the new contract);
#   2. feed the *same legitimate bytes* to the archived pre-R4 binary and to the
#      current one through their real IsCompletePacket, so the P1-04 defect is
#      shown on the real old binary and its fix on the real new one;
#   3. check the layers that only exist in the product (whitelist, registry,
#      handlers, counters) so a rename cannot silently drop one.
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework validation.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\r4-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# ---- candidate identity ----------------------------------------------------
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$installed = Join-Path $game 'BepInEx\plugins\EtgMultiplayerMod.dll'
$buildHash = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$deployedHash = (Get-FileHash -LiteralPath $installed -Algorithm SHA256).Hash
$candidateId = $buildHash.Substring(0, 12)
$protocol = 'unknown'; $recovery = 'unknown'; $provenance = 'none'
if ($buildHash -ne $deployedHash) { throw "build/deployed mismatch: $buildHash vs $deployedHash" }
if ($CandidateManifest) {
    $profile = Get-Content -LiteralPath $CandidateManifest -Raw | ConvertFrom-Json
    if ($profile.productSha256 -and $profile.productSha256.ToUpper() -ne $buildHash) {
        throw "Candidate profile does not describe the built product: $CandidateManifest"
    }
    $protocol = [string]$profile.protocol
    $recovery = [string]$profile.recovery
    $candidateId = [string]$profile.candidateId
    $provenance = 'profile:' + (Split-Path -Leaf $CandidateManifest)
    foreach ($entry in @($profile.inputs)) {
        $path = [IO.Path]::GetFullPath((Join-Path $game $entry.path))
        if (-not $path.StartsWith($game + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "Profile path escapes workspace: $($entry.path)" }
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Profile input missing: $($entry.path)" }
        if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256.ToUpper()) {
            throw "Profile input differs: $($entry.path)"
        }
    }
} else {
    throw 'Supply -CandidateManifest: the frozen baseline has no R4 contract, and an unversioned product must not be assumed.'
}
if (-not $PreR4Dll) {
    $PreR4Dll = Join-Path $project 'build\next-round\r4-baseline-20260914\EtgMultiplayerMod-pre-r4-final.dll'
}
if (-not (Test-Path -LiteralPath $PreR4Dll)) { throw "Pre-R4 binary for the counterexample is missing: $PreR4Dll" }

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerGoopWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileTemplateKey.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileTemplateCache.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileDescriptorWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerMapTeleportWire.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerPacketSlice.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerProjectileDescriptor.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerEntityIds.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerRetiring.cs'),
    (Resolve-EtgmSrc $project 'EtgMultiplayerWorkScheduler.cs'),
    (Join-Path $PSScriptRoot 'R4LegacyGoopReference.cs'),
    (Join-Path $PSScriptRoot 'R5LegacyTemplateCacheReference.cs'),
    (Join-Path $PSScriptRoot 'R5LegacyDescriptorReference.cs'),
    (Join-Path $PSScriptRoot 'R5LegacyEntityIdReference.cs'),
    (Join-Path $PSScriptRoot 'R5LegacyRetiringVisualReference.cs'),
    (Join-Path $PSScriptRoot 'R6LegacyBudgetReference.cs'),
    (Join-Path $PSScriptRoot 'R6LegacyCreditReference.cs'),
    (Join-Path $PSScriptRoot 'R6LegacyIndexReference.cs'),
    (Join-Path $PSScriptRoot 'StutterWorkloadVector.cs'),
    (Join-Path $PSScriptRoot 'R1FaultEngine.cs'),
    (Join-Path $PSScriptRoot 'TouchSubscriptionPairing.cs'),
    (Join-Path $PSScriptRoot 'R4GoopContractTests.cs'),
    (Join-Path $PSScriptRoot 'R4ContractMain.cs')
)
$inputs = @($sources) + @($PSCommandPath, $PreR4Dll, $product)
if ($CandidateManifest) { $inputs += $CandidateManifest }
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }
Copy-Item -LiteralPath $PreR4Dll -Destination (Join-Path $out 'pre-r4.dll')
Copy-Item -LiteralPath $product -Destination (Join-Path $out 'candidate.dll')

$dll = Join-Path $out 'R4Contracts.dll'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:library "-out:$dll" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "R4 contract compile failed: $out`n$compileLog" }
Add-Type -Path $dll
$failures = [int][R4GoopContractTests]::Run($out)

# ---- pre-fix binary probe: the same legitimate bytes on both DLLs ----------
# Each DLL is probed in its own process (see R4BinaryProbe.ps1): two builds of
# one assembly identity cannot be loaded in the same AppDomain, and an
# in-process probe measured the pre-R4 binary twice the first time this ran.
$sampleOps = [R4GoopContractTests]::SampleOpsPacket()
$sampleRequest = [R4GoopContractTests]::SampleRequestPacket()
$sampleChunk = [R4GoopContractTests]::SampleChunkPacket()
$sampleApplied = [R4GoopContractTests]::SampleAppliedPacket()
$opsFile = Join-Path $out 'sample-ops.bin'
$requestFile = Join-Path $out 'sample-request.bin'
$chunkFile = Join-Path $out 'sample-chunk.bin'
$appliedFile = Join-Path $out 'sample-applied.bin'
[IO.File]::WriteAllBytes($opsFile, $sampleOps)
[IO.File]::WriteAllBytes($requestFile, $sampleRequest)
[IO.File]::WriteAllBytes($chunkFile, $sampleChunk)
[IO.File]::WriteAllBytes($appliedFile, $sampleApplied)
$probeScript = Join-Path $PSScriptRoot 'R4BinaryProbe.ps1'

function Invoke-Probe([string]$Label, [string]$Path) {
    $lines = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $probeScript -Dll $Path -OpsFile $opsFile -RequestFile $requestFile -ChunkFile $chunkFile -AppliedFile $appliedFile
    $row = [ordered]@{ binary = $Label; path = (Split-Path -Leaf $Path) }
    foreach ($line in $lines) {
        $at = $line.IndexOf('=')
        if ($at -lt 1) { continue }
        $row[$line.Substring(0, $at)] = $line.Substring($at + 1)
    }
    return [pscustomobject]$row
}

$probe = @()
$probe += Invoke-Probe 'pre-r4' (Join-Path $out 'pre-r4.dll')
$probe += Invoke-Probe 'candidate' (Join-Path $out 'candidate.dll')
$probe | Export-Csv -LiteralPath (Join-Path $out 'prefix-probe.csv') -NoTypeInformation -Encoding UTF8
Copy-Item -LiteralPath $probeScript -Destination $out

$old = @($probe | Where-Object { $_.binary -eq 'pre-r4' })[0]
$new = @($probe | Where-Object { $_.binary -eq 'candidate' })[0]
if ($old.opsAccepted -eq 'True' -or $old.requestAccepted -eq 'True' -or $old.chunkAccepted -eq 'True' -or $old.appliedAccepted -eq 'True') {
    Write-Host ('R4-GATE the archived pre-R4 binary accepted a packet it should reject: ops=' + $old.opsAccepted + ' request=' + $old.requestAccepted + ' chunk=' + $old.chunkAccepted + ' applied=' + $old.appliedAccepted)
    $failures = $failures + 1
}
if ($new.opsAccepted -ne 'True' -or $new.requestAccepted -ne 'True' -or $new.chunkAccepted -ne 'True' -or $new.appliedAccepted -ne 'True') {
    Write-Host ('R4-GATE the candidate refused a legitimate packet: ops=' + $new.opsAccepted + ' request=' + $new.requestAccepted + ' chunk=' + $new.chunkAccepted + ' applied=' + $new.appliedAccepted)
    $failures = $failures + 1
}
# The versioned identity of a candidate is read from the binary, never trusted
# from the profile alone: a manifest that claims a revision the DLL does not
# implement must not be able to pass this gate.
if ($new.protocol -ne $protocol) {
    Write-Host ('R4-GATE profile protocol=' + $protocol + ' but the candidate binary reports ' + $new.protocol)
    $failures = $failures + 1
}
if ($new.recovery -ne $recovery) {
    Write-Host ('R4-GATE profile recovery=' + $recovery + ' but the candidate binary reports ' + $new.recovery)
    $failures = $failures + 1
}
if ($old.protocol -eq $protocol) {
    Write-Host ('R4-GATE the archived pre-R4 binary already reports protocol ' + $old.protocol)
    $failures = $failures + 1
}

# ---- product layer guard ---------------------------------------------------
# Runs in the same child-process probe as the byte check: the layer guard must
# read the *product* assembly, and an in-process load next to the contract
# assembly resolved the wrong types the first time this gate ran.
$guardLines = & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $probeScript -Dll (Join-Path $out 'candidate.dll') -OpsFile $opsFile -RequestFile $requestFile -ChunkFile $chunkFile -AppliedFile $appliedFile -Guard
$guard = @()
foreach ($line in $guardLines) {
    if (-not $line.StartsWith('guard=')) { continue }
    $parts = $line.Substring(6).Split('|')
    if ($parts.Count -lt 3) { continue }
    $guard += [pscustomobject]@{ layer = $parts[0]; check = $parts[1]; detail = $parts[2] }
}
$guard | Export-Csv -LiteralPath (Join-Path $out 'goop-layer.csv') -NoTypeInformation -Encoding UTF8
$guardFailures = 0
foreach ($row in @($guard | Where-Object { $_.layer -eq 'load-error' })) {
    Write-Host ('GOOP-GUARD load-error: ' + $row.detail); $guardFailures++
}
$required = @('whitelist', 'registry', 'state', 'handler', 'live')
foreach ($layer in $required) {
    if (@($guard | Where-Object { $_.layer -eq $layer }).Count -eq 0) {
        Write-Host ('GOOP-GUARD missing layer: ' + $layer); $guardFailures++
    }
}
foreach ($row in @($guard | Where-Object { $_.layer -ne 'live' })) {
    if ($row.detail -eq $false -or $row.detail -eq $null) {
        Write-Host ('GOOP-GUARD false: ' + $row.layer + '/' + $row.check); $guardFailures++
    }
}
if ($guardFailures -gt 0) { $failures = $failures + $guardFailures }

$total = [int]$failures
"R4_CONTRACTS $candidateId protocol=$protocol recovery=$recovery failures=$total $out"
if ($total -gt 0) { exit 1 }
