param(
    [switch]$ExpectRed,
    [switch]$ExpectRetirementRed,
    [switch]$NoMutation,
    [switch]$SyncStress,
    [switch]$SafetyPath,
    # Control-only overrides, used by the -SafetyPath refusal control to force a taken result path in a
    # child run; they are recorded in the result and never used by a normal run.
    [string]$ResultPathOverride = '',
    [string]$ResultBaseOverride = '',
    [string]$Label = '',
    [string]$SourceDirectory = '',
    [string]$ExtractorPath = ''
)
# Issue #6 active-item authority regression (client-side answer ownership).
#
# The product members under test are extracted verbatim from the ActiveEffects domain by
# tools/extract_product_members.ps1 and compiled against etg-test-lab/offline/Gameplay/ActiveItemAuthorityTests.cs, so the
# suite runs the real answer datagram, the real send member, the real pending list, the real
# retransmission loop and the real heal path instead of a copy.  Native/Unity boundaries are fixture
# stubs and the result says which ones.
#
# Two modes:
#   * default / -ExpectRed / -ExpectRetirementRed : compile + run the suite in one GUID direct child of %TEMP%.
#   * -SafetyPath          : build nothing.  It proves the runner's own safety gates with real
#                            controls (planned root absent, reuse refused, a real junction refused as
#                            the root and in the subtree, a real child process detected by identity,
#                            a real child referencing the root detected, then the exact-root cleanup).
#                            Run this before the official red/green rounds; it takes seconds.
#
# Discipline this script keeps for its evidence to mean anything:
#   * the janitor can only ever address the exact GUID root planned and printed before creation; the
#     root itself, every ancestor and the whole subtree are checked for reparse points; a child
#     process whose pid, creation time or image path differs from the snapshot taken before anything
#     was created blocks the delete, as does an unreadable record or a root-referencing command line;
#     no process name is ever exempted;
#   * these are point-in-time checks, not an exhaustive kernel-level proof: the exclusion is the
#     exclusive-handle open, and the run records exactly which checks ran and what they saw;
#   * inputs are the staged candidate and the listed compiler/extractor dependencies; obsolete
#     input and generated-source hash fences are not part of the current acceptance rules;
#   * cleanup and result writing are independent of the behavioural test outcome;
#   * `-ExpectRed` targets the ownership regression; `-ExpectRetirementRed` targets #914 on actual old source.
#     The selected pre-fix tree must fail on the named behavioural cases -
#     a compile error, a crash or a missing SUMMARY is not red evidence;
#   * the result directory, its label and its files are never reused or overwritten.
$ErrorActionPreference = 'Stop'
if ($ExpectRed -and $ExpectRetirementRed) { throw 'Choose one red expectation.' }
$expectAnyRed = $ExpectRed -or $ExpectRetirementRed
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Label -and $Label -notmatch '^[a-z0-9][a-z0-9-]{0,31}$') {
    throw "LABEL: -Label must match ^[a-z0-9][a-z0-9-]{0,31}$ (got '$Label')."
}
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$sourceRoot = if ($SourceDirectory) { $SourceDirectory } else { Join-Path $project 'src' }
. (Join-Path $project 'tools/test_input_index.ps1')
$byLeaf = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($item in Get-EtgmSourceFile $sourceRoot) { $byLeaf.Add($item.Name, $item.FullName) }
$product = $byLeaf.get_Item('EtgMultiplayerActiveEffects.cs')
$modSource = $byLeaf.get_Item('EtgMultiplayerMod.cs')
$combatSource = $byLeaf.get_Item('EtgMultiplayerCombat.cs')
$identitySource = $byLeaf.get_Item('EtgMultiplayerIdentity.cs')
$protocolSource = $byLeaf.get_Item('EtgMultiplayerProtocol.cs')
$fixture = Join-Path $PSScriptRoot 'ActiveItemAuthorityTests.cs'
$extractor = if ($ExtractorPath) { $ExtractorPath } else { Join-Path $project 'tools/extract_product_members.ps1' }
# For the installed split use the shared fixture's real host ports and read-only pin
# projection. Historical source controls continue to resolve only their supplied tree.
$splitUnits = [ordered]@{}
$projection = Join-Path $PSScriptRoot 'test_r2_active_items_sync_stress.ps1'
if (!$ExtractorPath -and $byLeaf['EtgMultiplayerActiveEffectAuthority.cs'] -and
    [IO.File]::ReadAllText($byLeaf['EtgMultiplayerActiveEffectAuthority.cs']).Contains('class ActiveItemAuthorityFlow')) {
    foreach ($unit in 'Authority','Protocol','World') {
        $splitUnits[$unit] = $byLeaf.get_Item("EtgMultiplayerActiveEffect$unit.cs")
    }
    $extractor = $projection
}
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$systemDll = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll"
$coreDll = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll"
$roslynDir = $PSHOME
$roslynDlls = @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll') |
    ForEach-Object { Join-Path $roslynDir $_ }
$pwshHost = [Diagnostics.Process]::GetCurrentProcess().MainModule.FileName
if (-not $pwshHost -or -not (Test-Path -LiteralPath $pwshHost)) { throw "PWSH_BINDING: cannot resolve the running pwsh: $pwshHost" }
if (-not (Test-Path -LiteralPath $compiler)) { throw "COMPILER_BINDING: not found: $compiler" }
if ($compiler -notmatch 'Framework64/v4\.0\.30319/csc\.exe$') {
    throw "COMPILER_BINDING: unexpected compiler path: $compiler"
}
foreach ($dll in $roslynDlls) {
    if (-not (Test-Path -LiteralPath $dll)) { throw "ROSLYN_BINDING: not found: $dll" }
}

# ---- early state: everything the finally block may need exists before anything can fail ---------
$cases = @()
$controls = @()
$inputFence = $null
$identityBefore = @()
$unreadableInputs = @()
$extractIdentity = $null
$roslynUsed = @()
$pins = $null
$pinProblems = @()
$childBaseline = @()
$current = $null
$mutations = @()
$failure = $null
$result = $null
$resultWrite = [ordered]@{ ok = $false; error = '未写入' }
$fixtureRevisionAudit = $null
$fixtureToCompile = $null
$rootCreated = $false
$cleanup = [ordered]@{
    status = 'PENDING'; root = $null; root_planned = $null
    checks = [ordered]@{}; child_gate = $null; baselineChildren = @(); currentChildren = @()
    reason = 'finally 未完成前的初值，不代表任何最终状态'
}

function Identity([string]$path) {
    try {
        $file = Get-Item -LiteralPath $path -ErrorAction Stop
        [ordered]@{ path = $path; full = $file.FullName; readable = $true }
    } catch {
        [ordered]@{ path = $path; full = $null; readable = $false }
    }
}

# ---- the runner's own janitor helpers (also exercised by -SafetyPath) ---------------------------
function Assert-NoReparseChain([string]$path) {
    $cursor = $path
    while ($cursor) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_CHAIN: $cursor" }
        $parent = Split-Path $cursor -Parent
        if (-not $parent -or $parent -eq $cursor) { break }
        $cursor = $parent
    }
}

function Assert-ScratchSelfIsPlainDirectory([string]$path) {
    $item = Get-Item -LiteralPath $path -Force -ErrorAction Stop
    if (-not $item.PSIsContainer) { throw "SCRATCH_SELF: not a directory: $path" }
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "SCRATCH_SELF: reparse point: $path" }
}

function Get-ReparseSubtree([string]$path) {
    @(Get-ChildItem -LiteralPath $path -Recurse -Force -ErrorAction Stop |
        Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
}

function Test-ScratchCreateGate([string]$path, [string]$base) {
    $problems = @()
    if (-not [IO.Path]::IsPathRooted($path)) { $problems += 'not-absolute' }
    if ((Split-Path $path -Parent) -cne $base) { $problems += 'not-a-direct-child' }
    if ((Split-Path $path -Leaf) -cnotmatch '^etgm-issue6-active-authority-[0-9a-f]{32}$') { $problems += 'unexpected-name' }
    if (Test-Path -LiteralPath $path) { $problems += 'already-exists' }
    try { Assert-NoReparseChain $base } catch { $problems += 'ancestor-reparse' }
    [ordered]@{ allowed = ($problems.Count -eq 0); problems = $problems }
}

# One process of this run's own child set, with the identity that decides whether the delete is safe.
# Every field is either read for real or recorded as missing/unreadable - never folded into a value
# that happens to compare equal (a missing command line is not "does not reference the root").
function Get-ProcessSnapshot([int]$parentPid, [string]$root) {
    $list = @()
    $records = @(Get-CimInstance Win32_Process -Filter "ParentProcessId=$parentPid" -ErrorAction Stop)
    foreach ($process in $records) {
        $problems = @()
        $childPid = $null
        $name = $null
        $creationUtc = $null
        $imagePath = $null
        $imageReadable = $false
        $commandLineReadable = $false
        $commandLine = $null
        $referencesRoot = $null
        try { $childPid = [int]$process.ProcessId } catch { $problems += 'pid-unreadable' }
        if (($childPid -isnot [int]) -or $childPid -le 0) { $problems += 'pid-invalid' }
        try { $name = [string]$process.Name } catch { $problems += 'name-unreadable' }
        try {
            if ($null -ne $process.CreationDate -and "$($process.CreationDate)".Length -gt 0) {
                $creationUtc = ([datetime]$process.CreationDate).ToUniversalTime().ToString('o')
                if ($creationUtc -notmatch '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}') { $problems += 'creation-invalid' }
            } else { $problems += 'creation-missing' }
        } catch { $problems += 'creation-unreadable' }
        try {
            if ($process.ExecutablePath -and "$($process.ExecutablePath)".Length -gt 0) {
                $imagePath = [string]$process.ExecutablePath
                $imageReadable = $true # ExecutablePath was read from the process record.
            } else { $problems += 'image-path-missing' }
        } catch { $problems += 'image-unreadable' }
        try {
            if ($null -ne $process.CommandLine) {
                $commandLine = [string]$process.CommandLine
                $commandLineReadable = $true
                $referencesRoot = [bool]($commandLine.IndexOf($root, [StringComparison]::OrdinalIgnoreCase) -ge 0)
            } else { $problems += 'commandline-missing' }
        } catch { $problems += 'commandline-unreadable' }
        $list += [ordered]@{
            pid = $childPid; name = $name; creationUtc = $creationUtc
            imagePath = $imagePath; imageReadable = $imageReadable
            commandLineReadable = $commandLineReadable; commandLineLength = $(if ($null -eq $commandLine) { $null } else { $commandLine.Length })
            referencesRoot = $referencesRoot
            readable = ($problems.Count -eq 0); problems = $problems
        }
    }
    return @($list)
}

# Is this one record (a process entry, from either snapshot) fully known?  Every part has to be
# readable and of the right shape: a null, a missing key, a non-boolean flag or an unreadable
# creation time/image path/command line all count as unknown, and unknown is never safe.
function Test-ChildRecord([object]$record) {
    if ($null -eq $record) { return [ordered]@{ ok = $false; problems = @('record-null') } }
    $problems = @()
    if (-not (($record.pid -is [int]) -and $record.pid -gt 0)) { $problems += 'pid-not-a-positive-integer' }
    if (-not (($record.creationUtc -is [string]) -and ($record.creationUtc -match '^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}'))) { $problems += 'creation-unreadable-or-missing' }
    if (-not (($record.imageReadable -is [bool]) -and $record.imageReadable)) { $problems += 'image-not-declared-readable' }
    if (-not (($record.imagePath -is [string]) -and $record.imagePath.Length -gt 0)) { $problems += 'image-path-missing' }
    if (-not (($record.commandLineReadable -is [bool]) -and $record.commandLineReadable)) { $problems += 'commandline-unreadable' }
    if (-not ($record.referencesRoot -is [bool])) { $problems += 'reference-flag-not-boolean' }
    if ($null -ne $record.readable -and -not (($record.readable -is [bool]) -and $record.readable)) { $problems += 'record-not-readable' }
    if ($null -ne $record.problems -and @($record.problems).Count -gt 0) { $problems += 'record-flags-problems' }
    [ordered]@{ ok = ($problems.Count -eq 0); problems = $problems }
}

# A child may count as this run's own known company only when its record is fully known and its
# pid, creation time and image path match a baseline record that is itself fully known and explicitly
# says it does not reference this run's root.  Everything else - a child that is new, changed,
# referencing the root, or unknown in any field - blocks.  No process name is ever exempted.
function Test-ChildGate([object[]]$Baseline, [object[]]$Current) {
    $byPid = @{}
    foreach ($entry in $Baseline) {
        if ($null -ne $entry -and $null -ne $entry.pid) { $byPid[[string]$entry.pid] = $entry }
    }
    $newOrChanged = @()
    $matched = @()
    $referencing = @()
    $unknown = @()
    foreach ($child in $Current) {
        $verdict = Test-ChildRecord $child
        if (-not $verdict.ok) { $unknown += $child; continue }
        if ($child.referencesRoot) { $referencing += $child; continue }
        $baselineEntry = $byPid[[string]$child.pid]
        $baselineVerdict = if ($null -ne $baselineEntry) { Test-ChildRecord $baselineEntry }
            else { [ordered]@{ ok = $false; problems = @('no-baseline-entry') } }
        $same = $false
        if ($baselineVerdict.ok -and -not $baselineEntry.referencesRoot) {
            $same = ($baselineEntry.creationUtc -ceq $child.creationUtc) -and
                ($baselineEntry.imagePath -ceq $child.imagePath)
        }
        if ($same) { $matched += $child } else { $newOrChanged += $child }
    }
    [ordered]@{
        allowed = ($newOrChanged.Count -eq 0 -and $referencing.Count -eq 0 -and $unknown.Count -eq 0)
        matchedBaseline = $matched; newOrChanged = $newOrChanged; referencingRoot = $referencing; unknown = $unknown
    }
}

# The single decision that turns the run's guarantees into an exit code: every failed guarantee is a
# non-zero run, and the safety path re-checks this table directly.
function Get-RunExitDisposition([bool]$hasFailure, [string]$cleanupStatus, [int]$unreadableCount,
    [bool]$resultWritten, [bool]$safetyFailed) {
    $reasons = @()
    if ($hasFailure) { $reasons += 'failure' }
    if ($cleanupStatus -ne 'CLEANED') { $reasons += ('cleanup-' + $cleanupStatus) }
    if ($unreadableCount -gt 0) { $reasons += 'input-identity-unreadable' }
    if (-not $resultWritten) { $reasons += 'result-unwritten' }
    if ($safetyFailed) { $reasons += 'safety-path-failed' }
    [ordered]@{ exit = $(if ($reasons.Count -eq 0) { 0 } else { 1 }); reasons = $reasons }
}

# A result file is written once and never overwritten: CreateNew + its own handle, flushed to disk.
function Write-NewTextFile([string]$path, [object]$content) {
    $text = if ($content -is [string]) { $content } else { (@($content) -join [Environment]::NewLine) }
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($text)
    $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try {
        $stream.Write($bytes, 0, $bytes.Length)
        $stream.Flush($true)
    } finally { $stream.Dispose() }
}

# This run's result directory: always a fresh identity, never an existing one.  If the preferred path
# is already taken (a name collision, or a deliberate -ExplicitPath control) the run does NOT touch it:
# it refuses, records the refusal, and writes its evidence into a new fallback identity instead.
function New-RunResultDirectory([string]$base, [string]$label, [string]$stamp, [string]$ExplicitPath = '') {
    $planned = if ($ExplicitPath) { $ExplicitPath }
        else { Join-Path $base ("active-authority-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8)) }
    $refused = $false
    if (Test-Path -LiteralPath $planned) {
        $refused = $true
    } else {
        try { New-Item -ItemType Directory -Path $planned -ErrorAction Stop | Out-Null }
        catch { $refused = $true }
    }
    if (-not $refused) {
        return [ordered]@{ planned = $planned; dir = $planned; owned = $true; refused = $false
            refusedPath = $null; fallback = $false }
    }
    $fallback = Join-Path $base ("active-authority-refused-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
    $created = $false
    for ($attempt = 0; $attempt -lt 5 -and -not $created; $attempt++) {
        try { New-Item -ItemType Directory -Path $fallback -ErrorAction Stop | Out-Null; $created = $true }
        catch {
            $fallback = Join-Path $base ("active-authority-refused-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
        }
    }
    if (-not $created) { throw "OUTPUT_REUSE: could not create a fallback result directory under $base" }
    [ordered]@{ planned = $planned; dir = $fallback; owned = $true; refused = $true
        refusedPath = $planned; fallback = $true }
}

$label = if ($Label) { $Label } elseif ($ExpectRetirementRed) { 'retirement-red' } elseif ($ExpectRed) { 'prefix-red' } elseif ($SafetyPath) { 'safety-path' } else { 'current' }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$localRoot = if ($ResultBaseOverride) { $ResultBaseOverride } else { [IO.Path]::GetTempPath().TrimEnd('\') }
$out = $null
$outInfo = $null
$outRefusal = $null
$emergencyDir = $false

# The run's exclusive root: one GUID direct child of %TEMP%, decided (and printed) before it exists.
$tempBase = [IO.Path]::GetTempPath().TrimEnd('\')
$rootName = 'etgm-issue6-active-authority-' + [guid]::NewGuid().ToString('N')
$scratch = Join-Path $tempBase $rootName
$cleanup.root = $scratch
$cleanup.root_planned = Join-Path $tempBase $rootName

$inputPaths = @($product, $modSource, $combatSource, $identitySource, $protocolSource, $fixture,
    $byLeaf.get_Item('EtgMultiplayerFriendshipCookie.cs'),
    $byLeaf.get_Item('EtgMultiplayerTeleporterPrototype.cs'),
    $PSCommandPath, $extractor, $pwshHost, $compiler, $systemDll, $coreDll) + $roslynDlls

try {
    # The result directory is this run's own new identity.  A refused path is never entered, never
    # created and never written to - the evidence goes to the fallback instead, and the run is non-zero.
    $outInfo = New-RunResultDirectory -base $localRoot -label $label -stamp $stamp -ExplicitPath $ResultPathOverride
    $out = $outInfo.dir
    if ($outInfo.refused) {
        $outRefusal = [ordered]@{
            planned = $outInfo.planned; refused = $outInfo.refusedPath; fallback = $outInfo.dir
            reason = 'the preferred result directory already existed; it was not entered or written to'
        }
        throw ("OUTPUT_REUSE: this run's result directory already exists: " + $outInfo.refusedPath)
    }

    # Every input identity is captured once, here, and reused by the report - the finally block must
    # never have to read a file to describe what ran.
    # Optional for pre-split red controls; never fall back to today's product.
    $retirementSource = $byLeaf['EtgMultiplayerActiveEffectRetirementRules.cs']
    $stateSource = $byLeaf['EtgMultiplayerActiveEffectsState.cs']
    $ledgerSource = $byLeaf['EtgMultiplayerActiveUseLedgerCore.cs']
    $stateCores = @($ledgerSource, $byLeaf['EtgMultiplayerActiveItemResendTraceCore.cs'] | Where-Object { $_ })
    $combatScopeSource = $byLeaf['EtgMultiplayerCombatHitScopeCore.cs']
    $drillRequestSource = $byLeaf['EtgMultiplayerDrillRequestCore.cs']
    $radialSource = $byLeaf.get_Item('EtgMultiplayerRadialSlowComposition.cs')
    $hasRadialHelper = [IO.File]::ReadAllText($radialSource) -cmatch '(?m)^    internal static class RadialSlowCompositionHelper\s*$'
    $inputPaths += $radialSource
    $loggingSource = @($byLeaf['EtgMultiplayerModLoggingShutdown.cs'] | Where-Object { $_ })
    $inputPaths += @(& $extractor -Source $sourceRoot -Domain ActiveEffects -PathsOnly | Where-Object { $_ -ne $product })
    if ($retirementSource) { $inputPaths += $retirementSource }
    if ($stateSource) { $inputPaths += $stateSource }
    $inputPaths += $stateCores
    if ($combatScopeSource) { $inputPaths += $combatScopeSource }
    if ($drillRequestSource) { $inputPaths += $drillRequestSource }
    if ($SyncStress) { $inputPaths += Join-Path $PSScriptRoot 'test_r2_active_items_sync_stress.ps1' }
        if ($splitUnits.Count) {
        foreach ($leaf in 'EtgMultiplayerItemSustainedTxns.cs','EtgMultiplayerEnvironment.cs','EtgMultiplayerPerfSwitches.cs',
            'EtgMultiplayerNativeCorpseCapture.cs','EtgMultiplayerCorpses.cs','EtgMultiplayerCompatWireMap.cs',
            'EtgMultiplayerCompatCatalogHello.cs','EtgMultiplayerCompatPickups.cs','EtgMultiplayerActiveShield.cs',
            'EtgMultiplayerDrillParticipants.cs') { $inputPaths += $byLeaf.get_Item($leaf) }
        $inputPaths += @((Join-Path $project 'tools/extract_product_members.ps1'),(Join-Path $project 'tools/test_input_index.ps1'),
            (Join-Path $PSScriptRoot '../../support/CompatConsumableTypes.cs'))
    }
    $inputPaths += $loggingSource
    $identityBefore = @($inputPaths | ForEach-Object { Identity $_ })
    $unreadableInputs = @($identityBefore | Where-Object { -not $_.readable } | ForEach-Object { $_.path })
    $extractIdentity = Identity $extractor

    # The known company: nothing of ours exists yet, so this is the honest baseline for the janitor.
    $childBaseline = Get-ProcessSnapshot -parentPid $PID -root $scratch
    Write-NewTextFile (Join-Path $out 'child-baseline.json') ($childBaseline | ConvertTo-Json -Depth 6)

    $createGate = Test-ScratchCreateGate -path $scratch -base $tempBase
    if (-not $createGate.allowed) {
        throw ('SCRATCH_CREATE_GATE: ' + ($createGate.problems -join ', '))
    }
    Write-Host ("[root] planned={0} (direct child of {1}; created only after this line)" -f $scratch, $tempBase)

    if ($SafetyPath) {
        # ---- safety path: no build, no compiler, no extraction - just the janitor's own gates -----
        # Every control carries the real observation it was decided from; `ok` is what the run checks.
        $payload = Join-Path $scratch 'payload'
        New-Item -ItemType Directory -Path $scratch | Out-Null
        $rootCreated = $true
        New-Item -ItemType Directory -Path $payload | Out-Null
        Set-Content -LiteralPath (Join-Path $payload 'keep.txt') -Value 'payload' -Encoding utf8

        $controls += [ordered]@{ name = 'scratch-precreate-gate-allows-a-fresh-root'; ok = [bool]$createGate.allowed
            expected = 'no problems'; actual = ('problems=' + (@($createGate.problems) -join ','))
            detail = 'planned path absent, direct child of %TEMP%, ancestors free of reparse points' }

        $reuse = Test-ScratchCreateGate -path $scratch -base $tempBase
        $controls += [ordered]@{ name = 'scratch-reuse-gate-refuses-an-existing-root'
            ok = [bool]($reuse.problems -contains 'already-exists')
            expected = 'already-exists'; actual = ('problems=' + (@($reuse.problems) -join ','))
            detail = 'the same path now exists; the gate must refuse it instead of overwriting' }

        $linkInside = Join-Path $scratch 'subtree-link'
        $linkAsRoot = Join-Path $scratch 'root-link'
        cmd /c "mklink /J `"$linkInside`" `"$payload`"" | Out-Null
        cmd /c "mklink /J `"$linkAsRoot`" `"$payload`"" | Out-Null
        $selfRejected = 'not-rejected'
        try { Assert-ScratchSelfIsPlainDirectory $linkAsRoot } catch { $selfRejected = $_.Exception.Message }
        $controls += [ordered]@{ name = 'scratch-self-gate-refuses-a-real-junction-as-root'
            ok = [bool]($selfRejected -like 'SCRATCH_SELF*')
            expected = 'SCRATCH_SELF: reparse point'; actual = $selfRejected
            detail = "real junction created with mklink /J at $linkAsRoot" }

        $subtreeLinks = Get-ReparseSubtree $scratch
        $controls += [ordered]@{ name = 'scratch-subtree-scan-finds-real-junctions-inside'
            ok = [bool]($subtreeLinks.Count -eq 2)
            expected = '2 reparse points'; actual = "$($subtreeLinks.Count) reparse point(s)"
            detail = (@($subtreeLinks | ForEach-Object { $_.FullName }) -join '; ') }

        cmd /c "rmdir `"$linkInside`"" | Out-Null
        cmd /c "rmdir `"$linkAsRoot`"" | Out-Null
        $afterLinks = @(Get-ReparseSubtree $scratch)
        $payloadKept = Test-Path -LiteralPath (Join-Path $payload 'keep.txt')
        $controls += [ordered]@{ name = 'junction-removal-keeps-the-target-and-clears-the-scan'
            ok = [bool]($afterLinks.Count -eq 0 -and $payloadKept)
            expected = '0 links, target intact'; actual = "$($afterLinks.Count) link(s), target-intact=$payloadKept"
            detail = 'removing a junction must not delete what it pointed at' }

        # A real process of ours, born after the baseline snapshot: identity must catch it.
        $sleeper = Start-Process -FilePath $pwshHost -ArgumentList @('-NoProfile', '-Command', 'Start-Sleep -Seconds 45') -PassThru
        $sleeperSeen = $false
        for ($i = 0; $i -lt 40 -and -not $sleeperSeen; $i++) {
            Start-Sleep -Milliseconds 100
            $sleeperSeen = @((Get-ProcessSnapshot -parentPid $PID -root $scratch) | Where-Object { $_.pid -eq $sleeper.Id }).Count -eq 1
        }
        $withChild = Get-ProcessSnapshot -parentPid $PID -root $scratch
        $gateWithChild = Test-ChildGate -Baseline $childBaseline -Current $withChild
        $blockedEntry = @($gateWithChild.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id })
        $controls += [ordered]@{ name = 'child-gate-blocks-a-real-new-child-by-identity'
            ok = [bool]($sleeperSeen -and -not $gateWithChild.allowed -and $blockedEntry.Count -eq 1)
            expected = 'blocked, new-or-changed lists its pid'; actual = "seen=$sleeperSeen blocked=$(-not $gateWithChild.allowed) listed=$($blockedEntry.Count -eq 1)"
            detail = "spawned pid=$($sleeper.Id) after the baseline; matched by pid+creation+image path, no name rule" }
        if (-not $sleeper.HasExited) { $sleeper.Kill(); $sleeper.WaitForExit(5000) | Out-Null }
        $gateAfterKill = $false
        for ($i = 0; $i -lt 40 -and -not $gateAfterKill; $i++) {
            Start-Sleep -Milliseconds 100
            $gateAfterKill = (Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)).allowed
        }
        $controls += [ordered]@{ name = 'child-gate-allows-again-once-the-extra-child-ended'
            ok = [bool]$gateAfterKill; expected = 'allowed'; actual = "allowed=$gateAfterKill"
            detail = 'the spawned child was killed and the snapshot re-taken' }

        # A real child of ours whose command line names this run's root: the janitor must see it.
        $referencing = Start-Process -FilePath $pwshHost -ArgumentList @('-NoProfile', '-Command', "Start-Sleep -Seconds 45; # $scratch") -PassThru
        $refSeen = $false
        for ($i = 0; $i -lt 40 -and -not $refSeen; $i++) {
            Start-Sleep -Milliseconds 100
            $refSeen = @((Get-ProcessSnapshot -parentPid $PID -root $scratch) | Where-Object { $_.referencesRoot -and $_.pid -eq $referencing.Id }).Count -eq 1
        }
        $gateReferenced = Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)
        $controls += [ordered]@{ name = 'child-gate-blocks-a-real-child-that-references-the-root'
            ok = [bool]($refSeen -and -not $gateReferenced.allowed -and @($gateReferenced.referencingRoot).Count -ge 1)
            expected = 'blocked, referencing lists it'; actual = "seen=$refSeen blocked=$(-not $gateReferenced.allowed) referencing=$(@($gateReferenced.referencingRoot).Count)"
            detail = "child pid=$($referencing.Id) carries the root path in its command line" }
        if (-not $referencing.HasExited) { $referencing.Kill(); $referencing.WaitForExit(5000) | Out-Null }

        # A changed identity for a known pid must not pass: record-level control on a copy of the
        # snapshot taken with our child in it (no file is touched), modelling changed process metadata
        # for a known pid.
        $tampered = @($withChild | ForEach-Object {
            if ($_.pid -eq $sleeper.Id) {
                $clone = [ordered]@{}
                foreach ($key in $_.Keys) { $clone[$key] = $_.$key }
                $clone.creationUtc = 'tampered'
                $clone
            } else { $_ }
        })
        $tamperGate = Test-ChildGate -Baseline $tampered -Current $withChild
        $controls += [ordered]@{ name = 'child-gate-blocks-a-changed-identity-for-a-known-pid'
            ok = [bool]($sleeperSeen -and -not $tamperGate.allowed -and
                @($tamperGate.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id }).Count -eq 1)
            expected = 'blocked on that pid'
            actual = "blocked=$(-not $tamperGate.allowed) listed=$(@($tamperGate.newOrChanged | Where-Object { $_.pid -eq $sleeper.Id }).Count)"
            detail = 'the snapshot copy carries a different creation time for a pid that was known' }

        $gateFinal = $false
        for ($i = 0; $i -lt 40 -and -not $gateFinal; $i++) {
            Start-Sleep -Milliseconds 100
            $gateFinal = (Test-ChildGate -Baseline $childBaseline -Current (Get-ProcessSnapshot -parentPid $PID -root $scratch)).allowed
        }
        $controls += [ordered]@{ name = 'child-gate-allows-again-after-both-children-ended'
            ok = [bool]$gateFinal; expected = 'allowed'; actual = "allowed=$gateFinal"
            detail = 'both spawned children ended and the snapshot was re-taken' }

        # ---- record-level controls for "unknown is not safe" --------------------------------------
        # These build the exact shapes the reviewer's pure-memory probe fed to Test-ChildGate; each one
        # that cannot be read for real must block, and only the fully readable explicit non-consumer
        # may pass.
        $goodIdentity = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true
            commandLineReadable = $true; commandLine = 'pwsh -NoProfile'; referencesRoot = $false
            readable = $true; problems = @() }
        $gatePositive = Test-ChildGate -Baseline @($goodIdentity) -Current @($goodIdentity)
        $controls += [ordered]@{ name = 'unknown-gate-allows-readable-explicit-non-consumer'
            ok = [bool]($gatePositive.allowed -and $gatePositive.matchedBaseline.Count -eq 1)
            expected = 'allowed, matched=1'; actual = "allowed=$($gatePositive.allowed) matched=$($gatePositive.matchedBaseline.Count) unknown=$($gatePositive.unknown.Count)"
            detail = 'matching pid, creation time and image path, command line readable, referencesRoot explicitly false' }

        $unreadable = [ordered]@{ pid = 4242; name = 'conhost'; creationUtc = $null; imagePath = $null
            imageReadable = $false; commandLineReadable = $false; commandLine = $null
            referencesRoot = $null; readable = $false
            problems = @('creation-missing', 'image-path-missing', 'commandline-missing') }
        $gateUnreadable = Test-ChildGate -Baseline @($unreadable) -Current @($unreadable)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-unreadable-identity'
            ok = [bool](-not $gateUnreadable.allowed -and $gateUnreadable.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateUnreadable.allowed) unknown=$($gateUnreadable.unknown.Count)"
            detail = 'reviewer counterexample 1: same pid but creation time, image path and command line unreadable' }

        $cliUnreadable = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true
            commandLineReadable = $false; commandLine = $null; referencesRoot = $null; readable = $false
            problems = @('commandline-missing') }
        $gateCli = Test-ChildGate -Baseline @($cliUnreadable) -Current @($cliUnreadable)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-unreadable-commandline'
            ok = [bool](-not $gateCli.allowed -and $gateCli.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateCli.allowed) unknown=$($gateCli.unknown.Count)"
            detail = 'reviewer counterexample 2: readable identity but the command line was never read' }

        $missingFields = [ordered]@{ pid = 4242 }
        $gateMissing = Test-ChildGate -Baseline @($missingFields) -Current @($missingFields)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-missing-fields'
            ok = [bool](-not $gateMissing.allowed -and $gateMissing.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateMissing.allowed) unknown=$($gateMissing.unknown.Count)"
            detail = 'entry carries only pid: no readable flag, no creation, no image, no reference flag' }

        $nullFields = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = $null; imagePath = $null
            imageReadable = $false; commandLineReadable = $true; commandLine = 'pwsh'
            referencesRoot = $null; readable = $true; problems = @() }
        $gateNull = Test-ChildGate -Baseline @($nullFields) -Current @($nullFields)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-null-reference-flag'
            ok = [bool](-not $gateNull.allowed -and $gateNull.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateNull.allowed) unknown=$($gateNull.unknown.Count)"
            detail = 'referencesRoot is null, i.e. unknown, even though readable is claimed true' }

        $nonBoolean = [ordered]@{ pid = 4242; name = 'pwsh'; creationUtc = '2026-10-12T12:00:00.0000000Z'
            imagePath = 'C:\fake\pwsh.exe'; imageReadable = $true
            commandLineReadable = $true; commandLine = 'pwsh'; referencesRoot = 'false'; readable = $true; problems = @() }
        $gateNonBool = Test-ChildGate -Baseline @($nonBoolean) -Current @($nonBoolean)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-non-boolean-reference-flag'
            ok = [bool](-not $gateNonBool.allowed -and $gateNonBool.unknown.Count -eq 1)
            expected = 'blocked, unknown=1'; actual = "allowed=$($gateNonBool.allowed) unknown=$($gateNonBool.unknown.Count)"
            detail = 'referencesRoot is the string "false", not a boolean' }

        $unreadableBaseline = [ordered]@{}
        foreach ($key in $goodIdentity.Keys) { $unreadableBaseline[$key] = $goodIdentity[$key] }
        $unreadableBaseline.readable = $false
        $unreadableBaseline.problems = @('commandline-missing')
        $gateBadBaseline = Test-ChildGate -Baseline @($unreadableBaseline) -Current @($goodIdentity)
        $controls += [ordered]@{ name = 'unknown-gate-rejects-an-unreadable-baseline-authorizer'
            ok = [bool](-not $gateBadBaseline.allowed -and $gateBadBaseline.newOrChanged.Count -eq 1)
            expected = 'blocked, newOrChanged=1'; actual = "allowed=$($gateBadBaseline.allowed) newOrChanged=$($gateBadBaseline.newOrChanged.Count)"
            detail = 'the current child is readable, but the baseline entry that would authorize it is not' }

        # The exit policy itself: every failed guarantee is a non-zero run.
        $dispositionCases = @(
            @{ name = 'exit-policy-clean-is-zero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; written = $true; safety = $false; want = 0; reason = '' },
            @{ name = 'exit-policy-failure-is-nonzero'; failure = $true; cleanup = 'CLEANED'; unreadable = 0; written = $true; safety = $false; want = 1; reason = 'failure' },
            @{ name = 'exit-policy-blocked-cleanup-is-nonzero'; failure = $false; cleanup = 'BLOCKED'; unreadable = 0; written = $true; safety = $false; want = 1; reason = 'cleanup-BLOCKED' },
            @{ name = 'exit-policy-not-created-cleanup-is-nonzero'; failure = $false; cleanup = 'NOT_CREATED'; unreadable = 0; written = $true; safety = $false; want = 1; reason = 'cleanup-NOT_CREATED' },
            @{ name = 'exit-policy-unreadable-input-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 1; written = $true; safety = $false; want = 1; reason = 'input-identity-unreadable' },
            @{ name = 'exit-policy-unwritten-result-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; written = $false; safety = $false; want = 1; reason = 'result-unwritten' },
            @{ name = 'exit-policy-safety-failure-is-nonzero'; failure = $false; cleanup = 'CLEANED'; unreadable = 0; written = $true; safety = $true; want = 1; reason = 'safety-path-failed' }
        )
        foreach ($case in $dispositionCases) {
            $decision = Get-RunExitDisposition -hasFailure $case.failure -cleanupStatus $case.cleanup `
                -unreadableCount $case.unreadable -resultWritten $case.written -safetyFailed $case.safety
            $ok = ($decision.exit -eq $case.want) -and (($case.reason -eq '') -or ($decision.reasons -contains $case.reason))
            $controls += [ordered]@{ name = $case.name; ok = [bool]$ok
                expected = "exit=$($case.want) reason=$($case.reason)"
                actual = "exit=$($decision.exit) reasons=$($decision.reasons -join '+')"
                detail = 'the same decision function the runner exits with' }
        }

        # ---- result-directory contract: a refused path is never entered, and every file is new -----
        $writeProbe = Join-Path $scratch 'result-contract'
        New-Item -ItemType Directory -Path $writeProbe | Out-Null
        $probeFile = Join-Path $writeProbe 'sentinel.json'
        Write-NewTextFile $probeFile '{"sentinel":"first"}'
        $secondWriteRejected = $false
        try { Write-NewTextFile $probeFile '{"sentinel":"second"}' } catch { $secondWriteRejected = $true }
        $sentinelExists = Test-Path -LiteralPath $probeFile
        $controls += [ordered]@{ name = 'result-writes-are-createnew-and-never-overwrite'
            ok = [bool]($secondWriteRejected -and $sentinelExists)
            expected = 'second write refused, sentinel still exists'
            actual = "refused=$secondWriteRejected sentinelExists=$sentinelExists"
            detail = 'CreateNew + exclusive handle refuses the repeat write; the original file remains present' }

        $taken = Join-Path $scratch 'taken-run'
        New-Item -ItemType Directory -Path $taken | Out-Null
        Write-NewTextFile (Join-Path $taken 'result.json') '{"sentinel":"taken"}'
        $decision = New-RunResultDirectory -base $scratch -label 'control' -stamp '00000000-000000-000' -ExplicitPath $taken
        Write-NewTextFile (Join-Path $decision.dir 'result.json') '{"outcome":"refused-fallback"}'
        $takenResultExists = Test-Path -LiteralPath (Join-Path $taken 'result.json')
        $controls += [ordered]@{ name = 'result-refusal-keeps-the-taken-result-present'
            ok = [bool]($decision.refused -and $takenResultExists)
            expected = 'refused, existing result still present'
            actual = "refused=$($decision.refused) takenResultExists=$takenResultExists"
            detail = 'the existing directory is refused; its result file still exists' }
        $controls += [ordered]@{ name = 'result-refusal-falls-back-to-a-new-identity'
            ok = [bool]($decision.refused -and $decision.dir -cne $taken -and
                $decision.dir.StartsWith($scratch, [StringComparison]::OrdinalIgnoreCase) -and
                (Test-Path -LiteralPath (Join-Path $decision.dir 'result.json')))
            expected = 'new fallback directory with its own result'
            actual = "newIdentity=$($decision.dir -cne $taken) resultWritten=$(Test-Path -LiteralPath (Join-Path $decision.dir 'result.json'))"
            detail = 'the evidence goes to a brand new GUID identity, never to the refused path' }
        $refusalIsNonZero = Get-RunExitDisposition -hasFailure $true -cleanupStatus 'CLEANED' -unreadableCount 0 `
            -resultWritten $true -safetyFailed $false
        $controls += [ordered]@{ name = 'result-refusal-is-a-failed-run'
            ok = [bool]($refusalIsNonZero.exit -eq 1 -and ($refusalIsNonZero.reasons -contains 'failure'))
            expected = 'exit=1 reason=failure'; actual = "exit=$($refusalIsNonZero.exit) reasons=$($refusalIsNonZero.reasons -join '+')"
            detail = 'OUTPUT_REUSE raises a failure, and a failure is never a passing run' }
        if (-not $ResultPathOverride) {
            $controls += [ordered]@{ name = 'result-normal-run-gets-a-fresh-owned-directory'
                ok = [bool](-not $outInfo.refused -and $outInfo.owned -and $outInfo.dir -ceq $outInfo.planned -and
                    $outInfo.dir.StartsWith($localRoot, [StringComparison]::OrdinalIgnoreCase))
                expected = 'owned, planned=dir'; actual = "refused=$($outInfo.refused) owned=$($outInfo.owned) same=$($outInfo.dir -ceq $outInfo.planned)"
                detail = 'the ordinary path is a new GUID-suffixed directory under the issue evidence root' }

            # End to end, through a real child run: a run whose preferred result path is taken must
            # refuse it, keep the existing result present, and put its own evidence in a new directory.
            $subTaken = Join-Path $scratch 'subrun-taken'
            New-Item -ItemType Directory -Path $subTaken -ErrorAction Stop | Out-Null
            $subSentinel = Join-Path $subTaken 'result.json'
            Write-NewTextFile $subSentinel '{"sentinel":"subrun"}'
            $subBase = Join-Path $scratch 'subrun-base'
            New-Item -ItemType Directory -Path $subBase -ErrorAction Stop | Out-Null
            $subOutput = (& $pwshHost -NoProfile -File $PSCommandPath -NoMutation `
                -ResultPathOverride $subTaken -ResultBaseOverride $subBase 2>&1 | Out-String)
            $subExit = $LASTEXITCODE
            $subSentinelExists = Test-Path -LiteralPath $subSentinel
            $subResultFile = @(Get-ChildItem -LiteralPath $subBase -Recurse -File -Filter 'result.json' -Force) | Select-Object -First 1
            $subResult = $null
            if ($null -ne $subResultFile) { $subResult = Get-Content -LiteralPath $subResultFile.FullName -Raw | ConvertFrom-Json }
            $subRefusalMatches = $false
            $subFallbackHasResult = $false
            $subExitPolicy = -1
            if ($null -ne $subResult) {
                $subRefusalMatches = ($subResult.output.refused.planned -ceq $subTaken) -and ($subResult.output.refused.refused -ceq $subTaken)
                $subFallbackHasResult = Test-Path -LiteralPath (Join-Path $subResult.output.dir 'result.json')
                $subExitPolicy = [int]$subResult.exitPolicy.exit
            }
            $controls += [ordered]@{ name = 'result-refusal-end-to-end-keeps-the-taken-result-present'
                ok = [bool]($subExit -ne 0 -and $subSentinelExists -and
                    $subRefusalMatches -and $subFallbackHasResult -and $subExitPolicy -eq 1)
                expected = 'child exit!=0, existing result present, refusal recorded, fallback written, exit policy 1'
                actual = "childExit=$subExit sentinelExists=$subSentinelExists refusalRecorded=$subRefusalMatches fallbackResult=$subFallbackHasResult exitPolicy=$subExitPolicy"
                detail = ('real child run with -ResultPathOverride; its tail was: ' + ($subOutput.Trim() -split "`n" | Select-Object -Last 1)) }
        }

        $failedControls = @($controls | Where-Object { -not $_.ok })
        if ($failedControls.Count -gt 0) {
            throw ('SAFETY_PATH: ' + (($failedControls | ForEach-Object { $_.name + ' expected=' + $_.expected + ' actual=' + $_.actual }) -join ' | '))
        }
        Write-Host ('[safety] {0} controls behaved as required' -f $controls.Count)
    } else {
        New-Item -ItemType Directory -Path $scratch | Out-Null
        $rootCreated = $true
        $buildRoot = Join-Path $scratch 'build'
        New-Item -ItemType Directory -Path $buildRoot | Out-Null

        # ---- extract the real product members -------------------------------------------------
        $members = Join-Path $buildRoot 'active-item.ProductMembers.cs'
        $stressMembers = @()
        if ($SyncStress) {
            $stressMembers = @('ActiveItemUsePrefix', 'ActiveItemHealPrefix', 'HostHealHasRoom',
                'activeItemBlockedLogAt', 'IsAnyManagedActiveItem', 'CollectCorpseBlastTargets', 'corpseBlastScratch')
        }
        $selection = @{
            'EtgMultiplayerActiveEffects.cs' = @(
                'ActiveEffectWord', 'ActiveItemRetryQuota', 'ActiveItemResendQuota', 'activeItemRetryCursor',
                'activeItemResendsLeft', 'activeItemResendScratch', 'activeItemReservedHeal', 'PruneActiveItemAnswerOrder',
                'MsgActiveItemUse', 'MsgActiveItemUsed', 'ActiveItemUseDatagramSize', 'ActiveItemProfileOffset',
                'ActiveItemRequestFlagsOffset', 'ActiveProfileStrike', 'ActiveProfileHeal',
                'ActiveProfileEscape', 'ActiveProfileSummon', 'ActiveProfileRoomObject',
                'ActiveProfileEscapeRope', 'ActiveProfileDrill', 'ActiveItemResultRejected', 'ActiveItemResultExecuted',
                'ActiveItemReasonNone', 'ActiveItemHealKeyCapacity', 'ActiveItemMaxAttempts',
                'ActiveItemRetryInterval', 'ActiveItemGiveUpSeconds',
                'activeItemPending', 'activeItemUseSent', 'activeItemUseInvalid', 'activeItemUseAbandoned',
                'activeItemUseLast', 'activeItemUseLastAccepted', 'activeItemHealAppliedKeys',
                'activeItemHealApplied', 'activeItemHealAmountLast', 'activeItemSummonAnnounced',
                'activeItemRoomObjectAnnounced',
                'lastActiveItemRequestPacket', 'lastActiveItemRequestByProfile',
                'PendingActiveItemRequest', 'PendingActiveUseBatch', 'activeItemUseInFlightBatch', 'ActiveItemUsePostfix', 'ActiveItemUseFinalizer', 'RollbackRejectedActiveItem', 'SubmitActiveProfile', 'activeItemUseOrdinal', '?activeItemRestoredOrdinal', '?RestoreActiveItemOrdinal',
                'HandleActiveItemUse', 'HandleActiveItemUsed', 'SendActiveItemUsed',
                'SendActiveItemRequest', 'BuildActiveItemRequest', '?ActiveItemWireId', '?ReadActiveItem', 'TickActiveItemRequests',
                'ApplyHealOnThisProcess', 'MarkActiveItemHealApplied', 'ActiveItemHealKey',
                # The answer record: the outcome of an activation, keyed by the connection incarnation.
                # Only the first name of each multi-variable declaration is listed - the extractor takes
                # the whole declaration node, and listing a second name of the same line would emit the
                # line twice and fail with CS0102 (measured in C4).
                'activeItemEscapeAccepted', 'activeItemEscapeAuthorityRoom', 'activeItemEscapeDestination',
                'activeItemWatermarks', 'activeItemNextAllowed',
                '?activeItemRetiredBits', '?MarkActiveItemRetired',
                'ClearActiveItemState', 'activeItemLocalCheeses', '?lifeOrbAckRing', '?lifeOrbAckCursor', 'activeItemShieldRemovals',
                'damageCreditGeneration', 'damageCreditLedgerTotal', 'damageCreditLedgerEvents',
                'damageCreditSentTotal', 'damageCreditDirtySlots', 'damageCreditNextSendAt', 'damageCreditSequence',
                'activeItemDamageCreditEvents', 'activeItemDamageCreditAmount',
                'activeItemDamageCreditAppliedTotal', 'damageCreditSkipLogAt', 'damageCreditSkipLogSuppressed',
                'activeItemSummonLive',
                'activeItemUseReplays', 'activeItemUseUnknown',
                'activeItemUseLastReplay', 'activeItemUseLastUnknown',
                'ActiveItemAnswerCapacityPerSlot', 'activeItemAnswers', 'activeItemAnswerOrder',
                'activeItemAnswerIncarnation', 'ActiveItemAnswer', 'ActiveItemAnswerTable', 'ClearActiveItemSlotReceipts',
                'RetireActiveItemAnswersForRebind',
                'RememberActiveItemAnswer', 'AnswerActiveItemUse', 'BuildActiveItemUsedPacket',
                'RejectActiveItemUse',
                # The authority's preflight state the real handler resolves before it accepts a use: the
                # escape destination is picked once (the pick consumes randomness), and the profile-8/9/10
                # sites are resolved from the authority's own world.  The world halves themselves stay
                # fixture stand-ins (recorded as a boundary in the result).
                'pendingEscapeFrom', 'pendingEscapeTo', 'pendingSummonPrefab', 'pendingSummonRoom',
                'activeItemSummonAccepted', 'pendingRoomObjectCell', 'activeItemRopeAccepted',
                'pendingRopeFrom', 'pendingRopeTo', 'RoomName',
                'ActiveItemReasonRange', 'ActiveItemReasonAbsentUser', 'ActiveItemReasonBusy',
                'ActiveItemReasonUnknownItem', 'ActiveItemReceiptRejected',
                'ActiveItemReach', 'ActiveItemNoReachCheck',
                'ActiveItemReasonProfile', 'ActiveItemMinInterval', 'ActiveItemRateKey', 'activeItemRopeRule',
                # R11 result contract: the two non-outcome answers, the receipt subtype, the generation
                # counter, and the admission / re-send / receipt members.
                'ActiveItemReasonDeferred', 'ActiveItemReasonIndeterminate', 'ActiveItemRequestFlagsReceipt',
                'ActiveItemAnswerResendInterval', 'activeItemUseDeferred', 'activeItemUseConflicts',
                'activeItemUseDeferredAnswers',
                'activeItemAnswerGeneration', 'EnsureActiveItemAnswerRoom',
                'ResendUnconfirmedActiveItemAnswers', 'AnswerActiveItemDeferred',
                'AnswerActiveItemIndeterminate', 'SendActiveItemReceipt',
                # C11 delivery/confirmation contract: a recorded outcome is delivered per consumer, its
                # confirmation is verified against the record and only releases it when every consumer
                # that still exists has confirmed, and the initiator keeps its own receipts so a lost one
                # can be repeated without applying anything twice.
                'HandleActiveItemAnswerConfirmation', 'SendActiveItemAnswerToConsumers',
                'IsActiveItemAnswerSettled', 'TryPeerBySlot', 'ActiveItemAckCapacityPerSlot',
                'activeItemAckPackets', 'activeItemAckOrder', 'ActiveItemAckLookup',
                'RememberActiveItemAck', 'SendActiveItemConsumerReceipt', 'activeItemAnswerWouldBlock',
                'activeItemAnswerReacks',
                # C13: the shared half of a profile (heal and the strike's local presentation), the real
                # roster the retirement rule reads, and the counters that prove stale-identity deliveries
                # and failed local applications are recorded rather than silently confirmed.
                'ActiveProfileHasSharedHalf', 'ParticipantStillHoldsSlot', 'activeItemAnswerStaleIdentity',
                # C14: the three local application halves are run *for real* (no constant stand-in), and
                # so is the authority's own execution entry point - the fixture only stands in for the
                # native actions they call (TeleportToPoint, the cover spawn, the world halves).  Only the
                # first name of each declaration line is listed: the extractor takes the whole node.
                'ApplyEscapeOnThisProcess', 'ApplyEscapeRopeOnThisProcess', 'ExecuteAuthoritativeActiveProfile',
                'activeItemEscapeAppliedRoom', 'activeItemEscapeAppliedKeys',
                'activeItemRopeAppliedKeys', 'activeItemRopeAppliedRoom', 'activeItemRopeDestination',
                'activeItemRopeAuthorityRoom',
                'activeItemRoomObjectSlot', 'activeItemRoomObjectAt', 'activeItemRoomObjectFacts',
                # The real execution entry point touches every profile's own bookkeeping, so the state it
                # reads is extracted too (one name per declaration line again).
                'ActiveProfileGoopCircle', 'ActiveProfileGoopLine', 'ActiveProfileRadialControl',
                'ActiveProfileShield', 'ActiveProfileCorpseBlast', 'ActiveProfileCheeseWheel',
                'ActiveItemRequestFlagsCheeseEnded', 'CheeseWheelLeaseSlackSeconds',
                'CheeseWheelLease', 'PendingCheeseEatRequest', 'cheeseWheelLeases', 'pendingCheeseEatsBySlot',
                'HandleActiveItemCheeseEndRequest', 'HandleActiveItemCheeseEndResult',
                'RetireCheeseWheelSlot',
                'activeItemRateKeyScratch', 'ClearActiveItemNextAllowedForSlot',
                'activeItemGoopCircleAccepted', 'activeItemRadialControlAccepted', 'activeItemShieldAccepted',
                'activeItemCorpseBlastAccepted', 'activeItemShieldUntil',
                'activeItemSummonGuid', 'activeItemSummonAt', 'activeItemSummonSlot',
                'activeItemSummonLifetime', 'summonedEntities',
                # C14: one place reports a spent activation that applied nothing, and the authority's own
                # execution entry point tells the caller whether any effect ran at all (`out bool applied`).
                'ReportActiveItemUnknown') + $stressMembers
            'EtgMultiplayerActiveShield.cs' = @('ActiveItemRequestFlagsShieldEnded', 'ActiveItemShieldWindow',
                'activeItemLocalShields', 'ApplyActiveItemShieldWindow', 'HandleActiveItemShieldEndRequest',
                'HandleActiveItemShieldEndResult')
            'EtgMultiplayerFriendshipCookie.cs' = @('ActiveProfileRevive')
            'EtgMultiplayerTeleporterPrototype.cs' = @('TeleporterSynergy', 'TeleporterInCombat', 'TeleporterRoom',
                'TeleporterNone', 'TeleporterEye', 'TeleporterNextFloor', 'TeleporterSewer', 'TeleporterCathedral',
                'TeleporterFlash', 'TeleporterDestinationMask', 'TeleporterHalfCooldown', 'pendingTeleporterResult',
                '?TeleporterPrototypeResultLatchCore', '?teleporterResultLatch',
                'TeleporterUse', 'teleporterUses', 'teleporterApplyingUse', 'teleporterFlashApplied', 'PickTeleporterDestination',
                'TeleporterMovementStarted', 'TeleporterMovementApplied', 'ConfirmTeleporterMovement')
            'EtgMultiplayerMod.cs' = @('Magic', 'MaxPeers', 'verboseLogs')
            'EtgMultiplayerCombat.cs' = @('IsFinite')
            'EtgMultiplayerRadialSlowComposition.cs' = @('ComposeRadialSlow')
        }
        # Keep the literal manifest above usable by legacy AST readers. A tree predating
        # the holder must use only its own declarations, never the current tree's state.
        $cs5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
            [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
        $stateFields = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
        $stateProperties = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $encapsulated = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        $stateMemberCount = 0
        $receiver = ''
        if ($stateSource) {
            $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($stateSource), $cs5)
            $holder = @($tree.GetRoot().Members.Members | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                    $_.Identifier.ValueText -ceq 'EtgMultiplayerActiveEffectsState'
            })
            if ($tree.GetRoot().ContainsDiagnostics -or $holder.Count -ne 1) { throw "Invalid state holder: $stateSource" }
            foreach ($field in $holder[0].Members) {
                if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
                    [void]$stateProperties.Add($field.Identifier.ValueText)
                }
                if ($field -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                    $field.Identifier.ValueText -ceq 'DamageCreditLedgerCore') {
                    foreach ($slot in $field.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
                        foreach ($key in $slot.Declaration.Variables.Identifier.ValueText) {
                            if ($key -cin 'damageCreditNextSendAt','damageCreditSkipLogAt') { [void]$encapsulated.Add($key) }
                        }
                    }
                }
                if ($field -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { continue }
                foreach ($variable in $field.Declaration.Variables) {
                    $stateFields.Add($variable.Identifier.ValueText, ($field.Declaration.Type.ToString() -replace '\s+', ''))
                }
            }
            $domain = 'EtgMultiplayerActiveEffects.cs'
            if ($ledgerSource) {
                # This diagnostic moved inside the standalone core and has no public accessor.
                if ([IO.File]::ReadAllText($ledgerSource) -cnotmatch 'private byte\[\] lastActiveItemRequestPacket;') {
                    throw 'ActiveUseLedgerCore request snapshot not found'
                }
                [void]$encapsulated.Add('lastActiveItemRequestPacket')
            }
            $pluginMembers = @($selection[$domain] | Where-Object {
                $key = $_.TrimStart('?')
                !$stateFields.ContainsKey($key) -and !$stateProperties.Contains($key) -and !$encapsulated.Contains($key)
            })
            $stateMemberCount = $selection[$domain].Count - $pluginMembers.Count
            $selection[$domain] = $pluginMembers + @('activeEffectsState', 'DamageCreditDiagnostic', 'SummonedEntity')
            $receiver = 'activeEffectsState.'
        }
        if ($combatScopeSource) {
            # Compile the scope as its original source unit, not as a plugin member.
            $selection['EtgMultiplayerCombat.cs'] += @('combatHitScope', 'HitTicket', 'PendingEnemyHit')
        }
        if ($drillRequestSource) {
            # Compile the unmodified unit from this checkout, including older nested layouts.
            $selection['EtgMultiplayerDrillParticipants.cs'] = @('drillRequest')
        } else {
            $selection['EtgMultiplayerDrillParticipants.cs'] = @('pendingDrillRequestChest')
        }
        if ($loggingSource.Count) {
            $selection['EtgMultiplayerMod.cs'] = @('Magic', 'MaxPeers')
            $selection['EtgMultiplayerModLoggingShutdown.cs'] = @('verboseLogs')
        }
        # Pre-extraction controls must use their own member; current sources compile the complete helper file.
        if ($hasRadialHelper) { $selection.Remove('EtgMultiplayerRadialSlowComposition.cs') }
        $imports = @('System.Collections', 'System.Runtime.InteropServices')
        if ($splitUnits.Count) {
            $selection['EtgMultiplayerTeleporterPrototype.cs'] += @('TeleporterRemoteTelefrag',
                'teleporterTelefragOrdinal', 'TeleporterNativeSingle', 'TeleporterNativeRoom')
            $imports += @('System.Reflection', 'HarmonyLib')
        }
        $extract = & $extractor -Source $sourceRoot -Out $members -Usings $imports -Members $selection
        $extractIdentity = Identity $members
        if (-not $extractIdentity.readable) { throw "EXTRACTION: the member tree was not written: $members" }
        $roslynUsed = @([AppDomain]::CurrentDomain.GetAssemblies() |
            Where-Object { $_.GetName().Name -in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp') } |
            ForEach-Object { Identity $_.Location })

        # ---- pins: the fixture's stubs must describe the same wire the product uses -------------
        $productText = & $extractor -Source $sourceRoot -Domain ActiveEffects
        $memberText = [IO.File]::ReadAllText($members)
        if ($splitUnits.Count) {
            # A view for the old textual pins only. Never mutate, compile or execute the view.
            $memberText += [Environment]::NewLine + (& $projection -Source $sourceRoot -PinView)
        }
        $fixtureText = [IO.File]::ReadAllText($fixture)
        $protocolText = [IO.File]::ReadAllText($protocolSource)
        $identityText = [IO.File]::ReadAllText($identitySource)
        $modText = [IO.File]::ReadAllText($modSource)
        $admissionIndex = $memberText.IndexOf('EnsureActiveItemAnswerRoom(connection.incarnationId, answers)')
        $executionIndex = $memberText.IndexOf('ExecuteAuthoritativeActiveProfile(connection.assignedSlot')
        $admissionBeforeExecution = [bool]($admissionIndex -ge 0 -and $executionIndex -gt $admissionIndex)
        $receiverPattern = [regex]::Escape($receiver)
        $watermarkTest = 'if (' + $receiver + 'activeItemWatermarks.TryGetValue(connection.assignedSlot, out watermark) && ordinal <= watermark'
        $legacyRetirementGuard = [regex]::Escape($watermarkTest + ')')
        $bitCheck = '(' + $receiver + 'activeItemRetiredBits[connection.assignedSlot] & (1UL << (int)(watermark - ordinal))) != 0'
        $ageCheck = 'watermark - ordinal >= 64'
        $ownedRetirement = $stateSource -and @($holder[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'IsActiveItemRetired' }).Count -eq 1
        $splitRetirement = $ownedRetirement -or $memberText.Contains('ActiveEffectRetirementRules.')
        if ($splitRetirement) {
            $retirementText = [IO.File]::ReadAllText($retirementSource)
            if (!$retirementText.Contains('return age >= 64u;') -or
                !$retirementText.Contains('return !IsOutside(age) && (retired & (1UL << (int)age)) != 0;')) {
                throw 'Retirement window thresholds or bitmap check changed'
            }
            $ageCheck = 'ActiveEffectRetirementRules.IsOutside(watermark - ordinal)'
            $bitCheck = 'ActiveEffectRetirementRules.IsMarked(' + $receiver + 'activeItemRetiredBits[connection.assignedSlot], watermark - ordinal)'
        }
        $windowRetirementGuard = [regex]::Escape($watermarkTest) + '\s*&& \(' +
            [regex]::Escape($ageCheck) + '\s*\|\| ' + [regex]::Escape($bitCheck) + '\)\)'
        if ($stateSource) {
            $hasRetiredBits = $stateFields['activeItemRetiredBits'] -ceq 'Dictionary<int,ulong>'
            $answerTable = $stateFields['activeItemAnswers'] -ceq 'Dictionary<Guid,Dictionary<uint,EtgMultiplayerPlugin.ActiveItemAnswer>>'
        } else {
            $hasRetiredBits = $memberText -cmatch 'Dictionary<int, ulong> activeItemRetiredBits'
            $answerTable = $memberText -cmatch 'Dictionary<Guid, Dictionary<uint, ActiveItemAnswer>> activeItemAnswers'
        }
        $legacyRetirement = -not $hasRetiredBits -and $memberText -cmatch $legacyRetirementGuard
        $windowRetirement = $hasRetiredBits -and $memberText -cmatch $windowRetirementGuard -and
            $memberText -match 'private void MarkActiveItemRetired\(int slot, uint ordinal\)'
        if ($ownedRetirement) {
            $stateText = [IO.File]::ReadAllText($stateSource)
            $windowRetirement = $hasRetiredBits -and $stateText.Contains('internal void MarkActiveItemRetired(int slot, uint ordinal)') -and
                $stateText.Contains('ActiveEffectRetirementRules.IsMarked(activeItemRetiredBits[slot], age)') -and
                [IO.File]::ReadAllText($splitUnits['Authority']).Contains('host.AuthorityState.IsActiveItemRetired(connection.assignedSlot, ordinal)')
        }
        $retirementTargets = @('i914-double-refusal-hole-executes', 'i914-double-refusal-pending-converges',
            'i914-single-refusal-hole-executes', 'i914-single-refusal-pending-converges',
            'i914-deferred-hole-executes', 'i914-deferred-pending-converges',
            'i914-age63-hole-executes', 'i914-reclaimed-neighbor-hole-still-executes')
        # Use the semantic values of the current host aliases; old source trees keep their literal pins.
        $hasS3Wire = $byLeaf.ContainsKey('ActiveItemWire.cs')
        if ($hasS3Wire) {
            $pinIndex = New-TestInputIndex -SourceFiles @($modSource,$product,$protocolSource,$byLeaf.get_Item('ActiveItemWire.cs'))
            function Get-S3Pin([string]$name,[string]$rhs) {
                $id = "F:EtgMultiplayer.EtgMultiplayerPlugin.$name"
                $decl = Get-TestMember -Index $pinIndex -Id $id
                if ($decl.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne $rhs) { throw "Unexpected wire owner: $name" }
                $field = [Microsoft.CodeAnalysis.IFieldSymbol][Microsoft.CodeAnalysis.DocumentationCommentId]::GetFirstSymbolForDeclarationId($id,$pinIndex.Compilation)
                if (!$field.HasConstantValue) { throw "Unbound wire constant: $name" }
                $field.ConstantValue
            }
        }
        $pins = [ordered]@{
            msgActiveItemUsed = if ($hasS3Wire) { '0x{0:X2}' -f (Get-S3Pin MsgActiveItemUsed ActiveItemWire.Used) } elseif ($productText -match 'const byte MsgActiveItemUsed = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            msgActiveItemUse = if ($hasS3Wire) { '0x{0:X2}' -f (Get-S3Pin MsgActiveItemUse ActiveItemWire.Use) } elseif ($productText -match 'const byte MsgActiveItemUse = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            datagramSize = if ($hasS3Wire) { Get-S3Pin ActiveItemUseDatagramSize ActiveItemWire.DatagramSize } elseif ($productText -match 'const int ActiveItemUseDatagramSize = (\d+)') { [int]$Matches[1] } else { -1 }
            profileOffset = if ($productText -match 'const int ActiveItemProfileOffset = (\d+)') { [int]$Matches[1] } else { -1 }
            flagsOffset = if ($productText -match 'const int ActiveItemRequestFlagsOffset = (\d+)') { [int]$Matches[1] } else { -1 }
            retryQuota = if ($productText -match 'const int ActiveItemRetryQuota = (\d+)') { [int]$Matches[1] } else { -1 }
            resendQuota = if ($productText -match 'const int ActiveItemResendQuota = (\d+)') { [int]$Matches[1] } else { -1 }
            maxPeers = if ($hasS3Wire) { Get-S3Pin MaxPeers WireProtocol.MaxPeers } elseif ($modText -match 'const int MaxPeers = (\d+)') { [int]$Matches[1] } else { -1 }
            stateFields = $stateFields.Count
            stateProperties = $stateProperties.Count
            stateMembers = $stateMemberCount
            profileHeal = if ($productText -match 'const byte ActiveProfileHeal = (\d+)') { [int]$Matches[1] } else { -1 }
            profileEscape = if ($productText -match 'const byte ActiveProfileEscape = (\d+)') { [int]$Matches[1] } else { -1 }
            resultExecuted = if ($productText -match 'const byte ActiveItemResultExecuted = (\d+)') { [int]$Matches[1] } else { -1 }
            magic = if ($modText -match 'const uint Magic = (0x[0-9A-Fa-f]+)') { $Matches[1] } else { 'MISSING' }
            protocolRevision = if ($protocolText -match 'Revision = (\d+)') { [int]$Matches[1] } else { -1 }
            # #260: fixture 不再写当前值；锚点计数/令牌与注入后值都由下面的注入块补齐（$pins 只存标量）。
            revisionAnchorCount = ([regex]::Matches($fixtureText, '/\*REVISION\*/\d+')).Count
            revisionAnchorToken = ''
            fixtureRevision = -1
            revisionComesFromWireProtocol = [bool]($identityText -match 'const byte ProtocolRevision = WireProtocol\.Revision')
            # The ownership check itself: the client must only retire a pending request when the answer
            # names this process's own slot (the initiator byte, packet[25]).
            clientRetiresOnlyOwnAnswers = [bool]($memberText -match 'packet\[25\]\s*(==|!=)\s*\(byte\)mySlot')
            ownerSlotIsWrittenFromTheActivationSlot = [bool]($productText -match 'packet\[25\] = \(byte\)slot;')
            # The controls must drive the real send member and the real retransmission loop, not only
            # a fabricated list entry: the fixture queues through SendActiveItemRequest, whose packet
            # is the product's own BuildActiveItemRequest output.
            fixtureDrivesRealSend = [bool]($fixtureText -match 'TestQueuePendingViaRealSend[\s\S]{0,900}SendActiveItemRequest\(pending\)')
            fixtureDrivesRealTick = [bool]($fixtureText -match 'TickActiveItemRequests\(')
            # C10: the answer is the outcome the authority actually recorded - its own applied point,
            # replayed byte for byte - and a watermark never stands in for an outcome that was not
            # recorded.  A failed execution is recorded as unknown and is never announced as executed.
            answerReplaysTheRecordedBytes = [bool]($memberText -match 'SendActiveItemAnswerToConsumers\(recorded, ordinal, true, true\);')
            answerCarriesTheAppliedPoint = [bool]($memberText -match 'applied, ActiveItemResultExecuted, ActiveItemReasonNone\);')
            retirementPolicy = if ($windowRetirement) { 'retired-bits-64' } elseif ($legacyRetirement) { 'legacy-highest-only' } else { 'unrecognized' }
            unrecordedOrdinalIsNeverAnswered = [bool](($legacyRetirement -or $windowRetirement) -and
                $memberText.Contains($receiver + 'activeItemUseUnprovenReplay++'))
            failedExecutionIsNeverAnnounced = [bool]($memberText -match 'if \(!appliedOk\)[\s\S]{0,1200}ReportActiveItemUnknown\(' -and
                $memberText -match 'ActiveItemResultExecuted, ActiveItemReasonNone, true\)')
            answerCapacity = if ($productText -match 'const int ActiveItemAnswerCapacityPerSlot = (\d+)') { [int]$Matches[1] } else { -1 }
            answerCapacityIsEnforcedAtAdmission = [bool]($memberText -match 'table\.Count < ActiveItemAnswerCapacityPerSlot')
            answerRecordIsKeyedByIncarnation = [bool]($answerTable -and
                $memberText.Contains($receiver + 'activeItemAnswerIncarnation.TryGetValue('))
            answerRecordIsClearedWithTheWorld = [bool]($memberText -cmatch
                ('(?m)^\s*private void ClearActiveItemState\(\)\s*\{[^}]*\b' + $receiverPattern + 'activeItemAnswers\.Clear\(\);'))
            fixtureDrivesTheRealAuthorityHandler = [bool]($fixtureText -match 'TestHostRequest[\s\S]{0,400}HandleActiveItemUse\(packet, new PeerHandle\(handle\)\)')
            # R11 result contract: a result slot is reserved before anything is resolved or executed, a
            # receipt only confirms, a full record defers instead of executing, an unconfirmed result is
            # never reclaimed, an unknown outcome is answered terminally, and a rebind drops the watermark.
            admissionReservesBeforeExecuting = $admissionBeforeExecution
            # C12: the oldest *confirmed* record is the only thing that may be reclaimed - an unconfirmed
            # or terminal-unknown result is never dropped to make room.
            onlyConfirmedRecordsAreReclaimed = [bool]($memberText -match 'if \(!pair\.Value\.confirmed(?: \|\| pair\.Value\.escapeWorldPending)?\) continue;' -and
                $memberText.Contains($receiver + 'activeItemAnswerEvicted++'))
            receiptOnlyConfirms = [bool]($memberText -match 'ActiveItemRequestFlagsReceipt\) != 0[\s\S]{0,700}return;')
            deferredIsNotAnOutcome = [bool]($memberText -match 'ActiveItemReasonDeferred' -and
                $memberText -match 'packet\[6\] == ActiveItemReasonDeferred')
            unknownIsAnsweredTerminally = [bool]($memberText -cmatch
                ($receiverPattern + 'activeItemUseUnknown\+\+[\s\S]{0,1800}AnswerActiveItemIndeterminate\('))
            # C14: a profile whose own preflight refused applied nothing, and the caller must not announce
            # the request point as the point an effect used.  The entry point reports it through `out
            # applied`; the refusal sites set it false, and the caller routes that to the unknown contract.
            refusalIsNotAnExecutedAnswer = [bool]($memberText -match 'out bool applied' -and
                $memberText -match 'applied = false;' -and
                $memberText -match 'if \(!appliedOk\)')
            indeterminateIsTerminalForTheClient = [bool]($memberText -match 'packet\[6\] == ActiveItemReasonIndeterminate' -and
                $memberText.Contains($receiver + 'activeItemUseIndeterminateAnswers++'))
            rebindDropsTheWatermark = if ($ownedRetirement) { $stateText.Contains('activeItemWatermarks.Remove(slot);') -and [IO.File]::ReadAllText($splitUnits['Authority']).Contains('host.AuthorityState.ClearActiveItemRetirementForSlot(slot);') } else { $memberText.Contains($receiver + 'activeItemWatermarks.Remove(slot);') }
            worldGenerationGuardsTheRecords = [bool]($productText.Contains($receiver + 'activeItemAnswerGeneration++') -and
                $memberText.Contains('recorded.generation != ' + $receiver + 'activeItemAnswerGeneration'))
            # C11 delivery/confirmation contract: a recorded outcome is delivered to every consumer that
            # has not confirmed it, a receipt names the result's owner and is verified against the record
            # before it releases anything, a result is settled only when every consumer that still exists
            # has confirmed, a refused delivery is counted and recovered, and the initiator repeats its own
            # recorded receipt bytes - before anything is confirmed, since nothing may be confirmed early.
            receiptNamesTheResultOwner = [bool]($memberText -match 'packet\[25\] = \(byte\)mySlot;')
            answerGoesToEveryUnconfirmedConsumer = [bool]($memberText -match 'TrySendWorldPacketToPeer\(entry\.packet, pair\.Key\)' -and
                $memberText -match 'entry\.acked\.Contains\(peer\.assignedSlot\)')
            settledNeedsEveryExistingConsumer = [bool]($memberText -match 'foreach \(int slot in entry\.consumers\)' -and
                $memberText -match 'if \(TryPeerBySlot\(slot, out peer\)\)' -and
                $memberText -match 'peer\.incarnationId != bound' -and
                $memberText -match 'if \(ParticipantStillHoldsSlot\(slot\)\) return false;')
            receiptIsVerifiedBeforeItReleases = [bool]($memberText -match 'entry\.itemId != itemId' -and
                $memberText.Contains($receiver + 'activeItemAckRejected++'))
            refusedDeliveryIsRecoverable = $memberText.Contains($receiver + 'activeItemAnswerWouldBlock++')
            lostReceiptIsRepeatedFromTheInitiatorsOwnBytes = $memberText.Contains($receiver + 'activeItemAnswerReacks++')
            unknownIsConfirmedTerminally = [bool]($memberText -match 'SendActiveItemReceipt\(pending, 2\);')
            # C12: the same per-frame tick drives the recovery (no pressure path required), a result is
            # confirmed only after the apply section dealt with it, deferral stays slow, and only
            # the three defined receipt kinds may release anything.
            hostTickDrivesTheRecovery = [bool]($memberText -match 'ResendUnconfirmedActiveItemAnswers\(Time\.unscaledTime\);')
            # The applied branch defers a room escape until movement and otherwise confirms through
            # the owner or consumer sender. Both senders now own the client/manual-peer gate.
            confirmationFollowsApplication = [bool](
                $memberText -match '(?m)^\s*applied:\s*(?://[^\r\n]*\s*)*if \(ackPending && ackFrom != null\)' -and
                $memberText -match 'StartCoroutine\(ConfirmTeleporterMovement\(ackFrom, use\)\);\s*\}\s*return;\s*\}\s*if \(ackOwnerSlot == mySlot\) SendActiveItemReceipt\(ackFrom, 1\);\s*else SendActiveItemConsumerReceipt\(ackFrom, ackOwnerSlot, 1\);' -and
                $memberText -match 'private void SendActiveItemReceipt\([^\r\n]+\)\s*\{\s*if \(!IsClient \|\| !HasManualPeer\) return;' -and
                $memberText -match 'private void SendActiveItemConsumerReceipt\([^\r\n]+\)\s*\{\s*if \(!IsClient \|\| !HasManualPeer\) return;')
            deferralKeepsSlowRetry = [bool]($memberText -match 'float slow = ActiveItemAnswerResendInterval \+' -and
                $memberText -match 'pending\.retryInterval = Math\.Max\(pending\.retryInterval, slow\);')
            # C12-D: a deferral is backpressure, not an outcome - the request must outlive the ordinary
            # abandon window instead of expiring with the native consumption lost.
            deferralOutlivesTheAbandonWindow = [bool]($memberText -match 'if \(!pending\.deferred' -and
                $memberText -match 'pending\.deferred = true;')
            onlyDefinedReceiptKindsRelease = [bool]($memberText -match 'unknown kind ' -and
                $memberText -match 'else if \(kind == 1\)')
            # C13-A: every profile with a local presentation half on the receiving processes is a consumer
            # of the result - the heal's own body change and the strike's local VFX - so filtering by the
            # owner alone (or by heal alone) would drop the strike presentation on every non-owner.
            sharedHalfIncludesTheStrikePresentation = [bool]($memberText -match 'profile == ActiveProfileHeal \|\| profile == ActiveProfileStrike' -and
                $memberText -match '!ActiveProfileHasSharedHalf\(profile\)')
            # C13-B: delivery and confirmation both verify the consumer's bound process incarnation, so a
            # process that reuses the seat cannot receive or confirm a result that belongs to the old one.
            deliveryIsBoundToTheConsumerIdentity = [bool]($memberText -match 'consumerIncarnations\.TryGetValue\(peer\.assignedSlot, out boundConsumer\)' -and
                $memberText -match 'peer\.incarnationId != boundConsumer' -and
                $memberText.Contains($receiver + 'activeItemAnswerStaleIdentity++'))
            confirmationIsBoundToTheConsumerIdentity = [bool]($memberText -match 'consumerIncarnations\.TryGetValue\(connection\.assignedSlot, out boundConsumer\)' -and
                $memberText -match 'connection\.incarnationId != boundConsumer')
            # C13-C: a seat is only retired when the real roster proves the participant is gone - a socket
            # that dropped while the participant is still seated keeps the result unsettled.
            retirementNeedsAProvableDeparture = [bool]($memberText -match 'if \(ParticipantStillHoldsSlot\(slot\)\) return false;')
            # C13-D: an accepted activation whose answer never arrived is not silently dropped once the
            # fast retry budget runs out: it keeps retrying slowly instead of expiring.
            unresolvedRequestOutlivesTheFastBudget = [bool]($memberText.Contains($receiver + 'activeItemUseUnresolved++') -and
                $memberText -match 'kept pending')
            # C13-E: the local apply half reports whether it really dealt with the result, and a process
            # that could not do so refuses to confirm (so the authority's re-send tries again).
            applicationResultGatesConfirmation = [bool]($memberText -match 'if \(!ApplyHealOnThisProcess\(' -and
                $memberText.Contains($receiver + 'activeItemPresentationFailed++'))
        }
        $defines = 'ACTIVE_ITEM_AUTHORITY_BOUNDARY'
        if ($splitUnits.Count) { $defines += ';ACTIVE_ITEM_TELEFRAG' }
        if ($hasRadialHelper) { $defines += ';RADIAL_SLOW_COMPOSITION_HELPER' }
        if ($hasRetiredBits) { $defines += ';ACTIVE_ITEM_RETIREMENT_WINDOW' }
        if ($memberText.Contains('private int ActiveItemWireId(')) { $defines += ';INSTALLED_PICKUP_FIXTURE' }
        # ---- #260 ProtocolRevision single source: inject the real revision into a derived fixture -------
        # 注入当前协议值；保留唯一锚点与协议语义校验，不再生成逐字节身份断言。
        $revisionFixture = $null
        if ($pins.revisionAnchorCount -eq 1 -and $pins.protocolRevision -gt 0) {
            $anchorMatches = @([regex]::Matches($fixtureText, '/\*REVISION\*/\d+'))
            $anchorToken = $anchorMatches[0].Value
            $pins.revisionAnchorToken = $anchorToken
            $rewrittenFixtureText = $fixtureText.Replace($anchorToken, [string]$pins.protocolRevision)
            # Keep the checked-in legacy fixture untouched. Update only its temporary C# copy:
            # simulate the real recipient, drive scheduled recovery on tick, and check the
            # new slow Deferred contract instead of requiring a return to 150 ms retries.
            function Edit-Fixture([string]$before, [string]$after, [int]$count = 1) {
                if ([regex]::Matches($rewrittenFixtureText, [regex]::Escape($before)).Count -ne $count) {
                    throw "Unexpected fixture anchor: $before"
                }
                Set-Variable -Scope 1 -Name rewrittenFixtureText -Value $rewrittenFixtureText.Replace($before, $after)
            }
            Edit-Fixture 'public enum EscapeSealedRoomStyle' 'public bool IsGhost; public enum EscapeSealedRoomStyle'
            Edit-Fixture 'SendActiveItemUsed(slot, itemId, ordinal, profile,' `
                'TestAddConsumerPeer(7, slot, "00000000-0000-0000-0000-000000000001"); SendActiveItemUsed(peers[new PeerHandle(7)], itemId, ordinal, profile,' 2
            # Queue 71, drain the 64 eligible first sends and their retries in quota ticks.
            # The ninth tick must not let #65 overtake the still-unanswered #1.
            Edit-Fixture 'waiting.TestTickRequests(1f, 8.5f);' `
                'for (int frame = 0; frame < 9; frame++) { int start = waiting.TestSentRequests; waiting.TestTickRequests(frame == 0 ? 1f : 0f, 8.5f); Check("ordinal-release-quota-" + frame, waiting.TestSentRequests - start <= 8); }'
            Edit-Fixture 'waiting.TestTickRequests(0.16f, 8.66f);' `
                'for (int frame = 0; frame < 9; frame++) { int start = waiting.TestSentRequests; waiting.TestTickRequests(frame == 0 ? .16f : 0f, 8.66f); Check("ordinal-retry-quota-" + frame, waiting.TestSentRequests - start <= 8); }'
            Edit-Fixture 'Check("c10-pressure-re-sends-unconfirmed-results",' 'host.TestHostTick(); Check("c10-pressure-re-sends-unconfirmed-results",'
            Edit-Fixture 'byte[] deferredAnswer = null;' 'host.TestHostTick(); byte[] deferredAnswer = null;'
            Edit-Fixture 'reSentAnswer != null && host.TestResends == 32' 'reSentAnswer != null && host.TestResends == 8 && host.TestBroadcastAnswers == broadcastsBefore + 9'
            Edit-Fixture 'Check("c11-the-deferral-re-sends-the-unconfirmed-results",' 'host.TestHostTick(); Check("c11-the-tick-re-sends-the-unconfirmed-results",'
            Edit-Fixture 'for (int i = answersBefore + 32; i < host.TestBroadcastAnswers; i++)' `
                'host.TestHostTick(); for (int i = answersBefore + 32; i < host.TestBroadcastAnswers; i++)'
            Edit-Fixture 'HostDeferredRestoresFastRetriesAndARealOutcomeEndsThem' 'HostDeferredStaysSlowUntilARealOutcome' 2
            Edit-Fixture 'client.TestTickRequests(0.14f, previous + 0.14f);' 'client.TestTickRequests(0.99f, previous + 0.99f);'
            Edit-Fixture 'float due = previous + 0.16f;' 'float due = previous + 1.0625f;'
            Edit-Fixture 'client.TestTickRequests(0.02f, due);' 'client.TestTickRequests(0.0725f, due);'
            Edit-Fixture 'i911-host-deferred-fast-' 'i911-host-deferred-slow-' 2
            Edit-Fixture 'i911-deferred fast=' 'i911-deferred slow=' 2
            Edit-Fixture 'retry + "-waits-before-150ms"' 'retry + "-waits-before-1s"'
            Edit-Fixture 'client.TestTickRequests(0.16f, 17.16f);' 'client.TestTickRequests(1.0625f, 18.0625f);'
            if ($splitUnits.Count) {
                # Share only the native fixtures; none of the gameplay scenarios is replaced.
                Edit-Fixture 'private sealed class Peer' 'internal sealed class Peer'
                Edit-Fixture 'private const string EnvironmentTableSpawn = "env-table";' ''
                Edit-Fixture 'private string TableId(FlippableCover cover) { return "table-" + cover.name; }' 'private static int TableId(FlippableCover cover) { return 1; }'
                Edit-Fixture 'private void RunWithFriendlyGoopAuthor(' 'internal void RunWithFriendlyGoopAuthor('
                Edit-Fixture 'private void StartCoroutine(' 'internal void StartCoroutine('
                Edit-Fixture 'public bool consumable;' 'public PlayerController LastOwner; public bool consumable;'
                Edit-Fixture 'public bool IsOrange;' 'public bool IsOrange, HealsBothPlayers, HasHealingSynergy, DoesRevive, ProvidesTemporaryDamageBuff;'
                Edit-Fixture 'public float EffectRadius = 5f' 'public float EffectTime; public float EffectRadius = 5f'
                Edit-Fixture 'public class SpawnObjectPlayerItem : PlayerItem' 'public class SpawnObjectPlayerItem : FixtureSummon'
                Edit-Fixture 'public class CorpseExplodeActiveItem : PlayerItem {' 'public class CorpseExplodeActiveItem : PlayerItem { public GameObject ShieldForCrisisStoneSynergy; public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }'
                Edit-Fixture 'public enum EscapeSealedRoomStyle { TELEPORTER }' 'public enum EscapeSealedRoomStyle { TELEPORTER, ESCAPE_SPIN }'
                Edit-Fixture 'HELLGEON, CATHEDRALGEON' 'HELLGEON, CATHEDRALGEON, RATGEON'
                Edit-Fixture 'RoomCategory { NORMAL, REWARD }' 'RoomCategory { NORMAL, REWARD, BOSS }'
                Edit-Fixture 'public bool IsShop;' 'public bool IsShop, IsWildWestEntrance; public Transform hierarchyParent; public AIActor GetNearestEnemy(Vector2 at, out float distance) { distance = -1f; return null; }'
                Edit-Fixture 'public class DungeonData' 'public class DungeonData : FixtureDungeonEntrance'
                Edit-Fixture 'public class PlayerController' 'public class PlayerController : FixturePlayerWorld'
                Edit-Fixture 'public Transform parent;' 'public Transform parent; public T[] GetComponentsInChildren<T>(bool includeInactive) { return new T[0]; }'
                Edit-Fixture 'public static int RoundToInt(float value)' 'public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); } public static int RoundToInt(float value)'
                Edit-Fixture 'public int assignedSlot;' 'public int assignedSlot; public uint originBinding; public FixtureEnvironmentLedger environmentLedger;'
                Edit-Fixture 'Vector2 ignore)' 'Vector2 ignore, Action onComplete = null, bool ignoreQueues = false)'
                # The live world transaction needs two independent observations: the owner ACK
                # and a replicated pose in the destination room. Publish only a movement actually
                # performed by the native test double, never derive a pose from an answer/receipt.
                Edit-Fixture 'lastTeleport = target;' 'lastTeleport = target; EtgMultiplayer.EtgMultiplayerPlugin.Instance.TestPublishPose(target);'
                $posePort = @"
        private static readonly Queue<KeyValuePair<int,Vector2>> fixturePoseFrames = new Queue<KeyValuePair<int,Vector2>>();
        internal void TestPublishPose(Vector2 pose) { fixturePoseFrames.Enqueue(new KeyValuePair<int,Vector2>(mySlot, pose)); }
        private void TestDeliverPoseFrames()
        {
            // A movement sample is a separate host world tick, not the pose of the
            // next scripted activation. The latter has its own explicitly set origin.
            while (fixturePoseFrames.Count > 0)
            {
                KeyValuePair<int,Vector2> frame = fixturePoseFrames.Dequeue();
                Vector2 scripted;
                bool had = coopPositions.TryGetValue(frame.Key, out scripted);
                coopPositions[frame.Key] = frame.Value;
                TestAdvanceCoroutines(0f);
                if (had) coopPositions[frame.Key] = scripted; else coopPositions.Remove(frame.Key);
            }
        }
        public int TestHostRequestFrom(int handle, byte[] packet)
"@
                Edit-Fixture 'public int TestHostRequestFrom(int handle, byte[] packet)' $posePort

                Edit-Fixture '            hosting = true;' '            fixturePoseFrames.Clear(); hosting = true;'
                Edit-Fixture 'HandleActiveItemUse(packet, new PeerHandle(handle));' 'TestDeliverPoseFrames(); HandleActiveItemUse(packet, new PeerHandle(handle));'
                if (!$SyncStress) {
                    $support = & $projection -EmitFixture
                    $cut = $support.IndexOf('        private static readonly HealPlayerItem Heal =', [StringComparison]::Ordinal)
                    if ($cut -le 0) { throw 'Missing end of shared native fixture support' }
                    $rewrittenFixtureText += [Environment]::NewLine + $support.Substring(0,$cut) + "} }"
                }
            }
            if ($SyncStress) {
                Edit-Fixture 'public bool consumable;' 'public bool consumable, IsCurrentlyActive, IsOnCooldown; public bool CanBeUsed(PlayerController user) { return true; }'
                Edit-Fixture 'private readonly List<int> wouldBlockSlots' 'private readonly List<int> triedPeers = new List<int>(); private readonly List<int> wouldBlockSlots'
                Edit-Fixture 'if (peers.TryGetValue(target, out peer) && peer != null' 'triedPeers.Add(target.id); if (peers.TryGetValue(target, out peer) && peer != null'
                $rewrittenFixtureText += "`n" + (& (Join-Path $PSScriptRoot 'test_r2_active_items_sync_stress.ps1') -EmitFixture)
            }
            if ($ledgerSource) {
                # Feed delayed deliveries from the actual send, not the reusable diagnostic buffer.
                # Cross-check its bytes at observation: an absent/stale snapshot is still a failure.
                $readRequest = @'
byte[] wire = TestSentRequestPacket(TestSentRequests - 1);
                var field = typeof(ActiveUseLedgerCore).GetField("lastActiveItemRequestPacket",
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
                byte[] snapshot = (byte[])field.GetValue(activeEffectsState.activeUseLedger);
                if (!StructuralComparisons.StructuralEqualityComparer.Equals(wire, snapshot))
                    throw new InvalidOperationException("Active request snapshot differs from actual send");
                return wire;
'@
                Edit-Fixture 'return lastActiveItemRequestPacket;' $readRequest
                Edit-Fixture 'pendingEscapeFrom = null;' 'activeEffectsState.activeUseLedger.ClearEscape();'
                Edit-Fixture 'pendingEscapeTo = null;' 'if (activeEffectsState.pendingEscapeFrom != null || activeEffectsState.pendingEscapeTo != null) throw new InvalidOperationException("Escape reset failed");'
            }
            if ($combatScopeSource) {
                # A stale effect write must not resolve against a shadow slot in the fixture.
                Edit-Fixture 'private int applyingEffectSlot;' ''
                Edit-Fixture 'private string applyingEffectCause = "none";' ''
                # HitTicket and PendingEnemyHit are compiled verbatim. Their opaque native reference
                # is not constructed or invoked by these authority scenarios.
                $rewrittenFixtureText += "`npublic sealed class PunchoutGunController { }`n"
                $rewrittenFixtureText += "`ninternal sealed class KillSynergyCollision { }`n"
            }
            if ($stateSource) {
                # Parse the exact compiler branches, including stress and retirement. Qualify
                # bare fields and host.field at identifier offsets, never strings or comments.
                $options = $cs5.WithPreprocessorSymbols([string[]]($defines -split ';'))
                $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($rewrittenFixtureText, $options)
                if ($tree.GetRoot().ContainsDiagnostics) { throw "Fixture syntax: $($tree.GetDiagnostics())" }
                $positions = [Collections.Generic.List[int]]::new()
                foreach ($type in $tree.GetRoot().Members.Members) {
                    if ($type -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
                        $type.Identifier.ValueText -cne 'EtgMultiplayerPlugin') { continue }
                    foreach ($id in $type.DescendantNodes()) {
                        if ($id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -or
                            (!$stateFields.ContainsKey($id.Identifier.ValueText) -and
                             !$stateProperties.Contains($id.Identifier.ValueText))) { continue }
                        if ($id.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
                            $id.Parent.Name -eq $id -and $id.Parent.Expression.ToString() -cmatch '(^|\.)activeEffectsState$') { continue }
                        $positions.Add($id.SpanStart)
                    }
                }
                $copy = [Text.StringBuilder]::new($rewrittenFixtureText)
                for ($i = $positions.Count - 1; $i -ge 0; $i--) { [void]$copy.Insert($positions[$i], $receiver) }
                $rewrittenFixtureText = $copy.ToString()
            }
            $revisionFixture = Join-Path $buildRoot 'ActiveItemAuthorityTests.revision.cs'
            $utf8 = New-Object Text.UTF8Encoding($false)
            [IO.File]::WriteAllText($revisionFixture, $rewrittenFixtureText, $utf8)
            $pins.fixtureRevision = if ($rewrittenFixtureText -match 'const byte ProtocolRevision = (\d+)') { [int]$Matches[1] } else { -1 }
            $fixtureRevisionAudit = [ordered]@{
                live = (Identity $fixture); anchorCount = 1; revision = $pins.protocolRevision
                rewrittenPath = $revisionFixture; rewritten = (Identity $revisionFixture)
            }
            $pins.fixtureRevisionAudit = $fixtureRevisionAudit
        }
        # 锚异常时绝不回退编译 live fixture（其占位值会以错误 pin 编译）：$fixtureToCompile 保持 $null。
        $fixtureToCompile = if ($null -ne $revisionFixture) { $revisionFixture } else { $null }
        $pinProblems = @()
        if ($pins.msgActiveItemUsed -ne '0x5E') { $pinProblems += 'MsgActiveItemUsed' }
        if ($pins.msgActiveItemUse -ne '0x5B') { $pinProblems += 'MsgActiveItemUse' }
        if ($pins.datagramSize -ne 28) { $pinProblems += 'ActiveItemUseDatagramSize' }
        if ($pins.profileOffset -ne 24) { $pinProblems += 'ActiveItemProfileOffset' }
        if ($pins.flagsOffset -ne 26) { $pinProblems += 'ActiveItemRequestFlagsOffset' }
        if ($pins.retryQuota -ne 8) { $pinProblems += 'ActiveItemRetryQuota' }
        if ($pins.resendQuota -ne 8) { $pinProblems += 'ActiveItemResendQuota' }
        if ($pins.maxPeers -ne 3) { $pinProblems += 'MaxPeers' }
        if ($pins.profileHeal -ne 6) { $pinProblems += 'ActiveProfileHeal' }
        if ($pins.profileEscape -ne 7) { $pinProblems += 'ActiveProfileEscape' }
        if ($pins.resultExecuted -ne 1) { $pinProblems += 'ActiveItemResultExecuted' }
        if ($pins.magic -ne '0x4D475445') { $pinProblems += 'Magic' }
        if ($pins.fixtureRevision -ne $pins.protocolRevision) { $pinProblems += 'ProtocolRevision' }
        if (-not $pins.revisionComesFromWireProtocol) { $pinProblems += 'ProtocolRevision-source' }
        if ($pins.revisionAnchorCount -ne 1) { $pinProblems += 'ProtocolRevision-anchor' }
        if ($null -eq $pins.fixtureRevisionAudit) { $pinProblems += 'ProtocolRevision-rewrite-missing' }
        if (-not $pins.ownerSlotIsWrittenFromTheActivationSlot) { $pinProblems += 'packet[25]-writer' }
        if (-not $pins.fixtureDrivesRealSend) { $pinProblems += 'fixture-real-send' }
        if (-not $pins.fixtureDrivesRealTick) { $pinProblems += 'fixture-real-tick' }
        if (-not $pins.answerReplaysTheRecordedBytes) { $pinProblems += 'answer-replays-recorded-bytes' }
        if (-not $pins.answerCarriesTheAppliedPoint) { $pinProblems += 'answer-carries-applied-point' }
        if (-not $pins.unrecordedOrdinalIsNeverAnswered) { $pinProblems += 'unrecorded-ordinal-silence' }
        if (-not $pins.failedExecutionIsNeverAnnounced) { $pinProblems += 'failed-execution-unknown' }
        if ($pins.answerCapacity -ne 32) { $pinProblems += 'ActiveItemAnswerCapacityPerSlot' }
        if (-not $pins.answerCapacityIsEnforcedAtAdmission) { $pinProblems += 'answer-capacity-admission' }
        if (-not $pins.answerRecordIsKeyedByIncarnation) { $pinProblems += 'answer-keyed-by-incarnation' }
        if (-not $pins.answerRecordIsClearedWithTheWorld) { $pinProblems += 'answer-cleared-with-world' }
        if (-not $pins.fixtureDrivesTheRealAuthorityHandler) { $pinProblems += 'fixture-real-handler' }
        if (-not $pins.admissionReservesBeforeExecuting) { $pinProblems += 'admission-before-execution' }
        if (-not $pins.onlyConfirmedRecordsAreReclaimed) { $pinProblems += 'confirmed-only-reclaim' }
        if (-not $pins.receiptOnlyConfirms) { $pinProblems += 'receipt-only-confirms' }
        if (-not $pins.deferredIsNotAnOutcome) { $pinProblems += 'deferred-is-not-an-outcome' }
        if (-not $pins.unknownIsAnsweredTerminally) { $pinProblems += 'unknown-answered-terminally' }
        if (-not $pins.refusalIsNotAnExecutedAnswer) { $pinProblems += 'refusal-is-not-an-executed-answer' }
        if (-not $pins.indeterminateIsTerminalForTheClient) { $pinProblems += 'indeterminate-terminal' }
        if (-not $pins.rebindDropsTheWatermark) { $pinProblems += 'rebind-drops-watermark' }
        if (-not $pins.worldGenerationGuardsTheRecords) { $pinProblems += 'world-generation-guard' }
        if (-not $pins.receiptNamesTheResultOwner) { $pinProblems += 'receipt-names-the-owner' }
        if (-not $pins.answerGoesToEveryUnconfirmedConsumer) { $pinProblems += 'answer-per-consumer' }
        if (-not $pins.settledNeedsEveryExistingConsumer) { $pinProblems += 'settled-needs-consumers' }
        if (-not $pins.receiptIsVerifiedBeforeItReleases) { $pinProblems += 'receipt-verified' }
        if (-not $pins.refusedDeliveryIsRecoverable) { $pinProblems += 'refused-delivery-recoverable' }
        if (-not $pins.lostReceiptIsRepeatedFromTheInitiatorsOwnBytes) { $pinProblems += 'lost-receipt-repeated' }
        if (-not $pins.unknownIsConfirmedTerminally) { $pinProblems += 'unknown-confirmed-terminally' }
        if (-not $pins.hostTickDrivesTheRecovery) { $pinProblems += 'host-tick-drives-recovery' }
        if (-not $pins.confirmationFollowsApplication) { $pinProblems += 'confirmation-after-application' }
        if (-not $pins.deferralKeepsSlowRetry) { $pinProblems += 'deferral-keeps-slow-retry' }
        if (-not $pins.deferralOutlivesTheAbandonWindow) { $pinProblems += 'deferral-outlives-abandon-window' }
        if (-not $pins.onlyDefinedReceiptKindsRelease) { $pinProblems += 'defined-receipt-kinds' }
        if (-not $pins.sharedHalfIncludesTheStrikePresentation) { $pinProblems += 'shared-half-strike' }
        if (-not $pins.deliveryIsBoundToTheConsumerIdentity) { $pinProblems += 'delivery-bound-identity' }
        if (-not $pins.confirmationIsBoundToTheConsumerIdentity) { $pinProblems += 'confirmation-bound-identity' }
        if (-not $pins.retirementNeedsAProvableDeparture) { $pinProblems += 'provable-departure' }
        if (-not $pins.unresolvedRequestOutlivesTheFastBudget) { $pinProblems += 'unresolved-outlives-budget' }
        if (-not $pins.applicationResultGatesConfirmation) { $pinProblems += 'application-gates-confirmation' }
        if ($pinProblems.Count -gt 0) {
            throw ('WIRE_PIN: the fixture no longer describes the product wire: ' + ($pinProblems -join ', '))
        }

        # ---- one build of one member tree -----------------------------------------------------
        function Build-And-Run([string]$name, [string]$memberFile, [string]$unit = "", [string]$changedUnit = "") {
            # 双保险：注入失败时绝不拿 live fixture（占位值）兜底编译。
            if ($null -eq $fixtureToCompile) { throw 'REVISION_FIXTURE: no injected fixture copy to compile' }
            $exe = Join-Path $buildRoot ($name + '.exe')
            $arguments = @('-nologo', '-noconfig', '-utf8output', '-langversion:5', '-optimize+',
                "-out:$exe", "-r:$systemDll", "-r:$coreDll", $memberFile, $fixtureToCompile)
            if ($splitRetirement) { $arguments += $retirementSource }
            if ($stateSource) { if ($unit -ceq 'RetirementState') { $arguments += $changedUnit } else { $arguments += $stateSource } }
            $arguments += $stateCores
            foreach ($key in $splitUnits.Keys) {
                if ($key -ceq $unit) { $arguments += $changedUnit } else { $arguments += $splitUnits[$key] }
            }
            if ($combatScopeSource) { $arguments += $combatScopeSource }
            if ($drillRequestSource) { $arguments += $drillRequestSource }
            if ($hasRadialHelper) { $arguments += $radialSource }
            if ($memberText.Contains('private int ActiveItemWireId(')) {
                $arguments += Join-Path $PSScriptRoot '../../support/CompatConsumableTypes.cs'
                foreach ($dependency in 'CompatWireMap','CompatCatalogHello','CompatPickups') { $arguments += $byLeaf.get_Item("EtgMultiplayer$dependency.cs") }
            }
            $arguments += "-define:$defines"
            if ($SyncStress) { $arguments += '-main:EtgMultiplayer.EtgMultiplayerPlugin' }
            $log = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
            $compileExit = $LASTEXITCODE
            Write-NewTextFile (Join-Path $out ($name + '.compile.log')) $log
            $runExit = $null
            $completed = $false
            $summary = ''
            $failedCases = @()
            if ($compileExit -eq 0) {
                $log = @(& $exe 2>&1 | ForEach-Object { "$_" })
                $runExit = $LASTEXITCODE
                Write-NewTextFile (Join-Path $out ($name + '.run.log')) $log
                $summaryLines = @($log | Where-Object { $_ -match '^SUMMARY ' })
                $completed = $summaryLines.Count -eq 1 -and !($log -match '^CRASH ')
                if ($completed) {
                    $summary = $summaryLines[0]
                    if ($summary -match ' failed=(.*)$') {
                        $failedCases = @($Matches[1] -split ',' | Where-Object { $_ })
                    }
                }
            }
            $log | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY|CRASH)' -or $compileExit -ne 0 } | Write-Host
            return [ordered]@{
                name = $name; compileExit = $compileExit; runExit = $runExit; completed = $completed
                summary = $summary; failedCases = $failedCases
                command = @($compiler) + $arguments
            }
        }

        $current = Build-And-Run 'current' $members
        $cases += [ordered]@{
            name = 'current'; expectPass = (-not $expectAnyRed)
            compileExit = $current.compileExit; runExit = $current.runExit; completed = $current.completed
            summary = $current.summary; failedCases = $current.failedCases; command = $current.command
        }

        # ---- mutation controls: each one reinstates one pre-fix behaviour in the extracted members ---
        # Two fixes are protected this way: the ownership gate (every answer must name this process's own
        # slot) and the recorded answer (the outcome the authority really produced, replayed byte for
        # byte). The historical ownership predecessor predates C10, so those controls mutate extracted
        # members. #914 also supports the actual 1c294063 source via optional new members; its red run
        # must compile and reach SUMMARY with the named hole failures, never just fail extraction.
        $mutationDefs = @(
            [ordered]@{
                name = 'prototype-receipt-fixed-delay'
                from = 'private IEnumerator ConfirmTeleporterMovement\(PendingActiveItemRequest pending, TeleporterUse use\)\s*\{'
                to = '$0 yield return new WaitForSeconds(1.5f);'
                targets = @('prototype-ack-at-movement-normal', 'prototype-receipt-after-movement-and-peer-normal')
            }
            [ordered]@{
                name = 'prototype-receipt-before-movement'
                from = [regex]::Escape('if (use.Moved && HasManualPeer)')
                to = 'if (HasManualPeer)'
                targets = @('prototype-receipt-not-on-result-normal', 'prototype-no-early-ack-on-replay-paused')
            }
            [ordered]@{
                name = 'prototype-unrelated-movement'
                from = [regex]::Escape('if (ReferenceEquals(use.Movement, movement)) use.Moved = true;')
                to = 'use.Moved = true;'
                targets = @('prototype-unrelated-movement-does-not-ack-normal', 'prototype-no-movement-no-ack-past-delay')
            }
            [ordered]@{
                name = 'reverted-ownership-check'
                from = [regex]::Escape('packet[25] != (byte)mySlot')
                to = 'false'
                targets = @('other-slot-answer-keeps-this-pending', 'other-slot-answer-keeps-retransmitting',
                    'other-slot-rejection-keeps-pending', 'other-slot-rejection-keeps-retransmitting',
                    'real-tick-still-retransmits-after-a-foreign-answer')
            }
            [ordered]@{
                name = 'reverted-recorded-replay'
                from = [regex]::Escape('SendActiveItemAnswerToConsumers(recorded, ordinal, true, true);')
                to = 'SendActiveItemUsed(connection, itemId, ordinal, profile, point, ActiveItemResultExecuted, ActiveItemReasonNone);'
                targets = @('c10-replayed-answer-is-byte-identical',
                    'c10-client-destination-is-the-applied-point-not-the-request')
            }
            [ordered]@{
                name = 'reverted-unproven-silence'
                from = 'answered as executed"\);\s*return;'
                to = 'answered as executed"); AnswerActiveItemUse(connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile, requestFlags, point, point, ActiveItemResultExecuted, ActiveItemReasonNone); return;'
                targets = @('c10-unrecorded-old-ordinal-produces-no-answer',
                    'c10-no-executed-answer-ever-names-the-unrecorded-ordinal')
            }
            [ordered]@{
                name = 'reverted-indeterminate-claim'
                from = 'unknown \? ActiveItemResultRejected : result,\s*unknown \? ActiveItemReasonIndeterminate : reason\)'
                to = 'ActiveItemResultExecuted, ActiveItemReasonNone)'
                targets = @('c10-failed-execution-is-answered-as-terminal-indeterminate',
                    'c10-unknown-ordinal-retransmit-is-answered-indeterminate',
                    'r11-an-effect-that-threw-is-answered-as-a-terminal-indeterminate')
            }
            [ordered]@{
                name = 'reverted-unconfirmed-reclaim'
                from = 'if \(!pair\.Value\.confirmed(?: \|\| pair\.Value\.escapeWorldPending)?\) continue;'
                to = 'if (false) continue;'
                targets = @('c10-no-unconfirmed-result-was-ever-dropped',
                    'r11-nothing-was-reclaimed-to-make-room',
                    'r11-a-full-record-defers-instead-of-executing')
            }
            # C13-A: the shared half is what makes a profile's result matter to processes other than its
            # initiator; reverting to "heal only" drops the strike's local presentation on every other
            # process even though each of them shows it natively.
            [ordered]@{
                name = 'reverted-shared-half-consumer'
                from = [regex]::Escape('!ActiveProfileHasSharedHalf(profile)')
                to = 'profile != ActiveProfileHeal'
                targets = @('c13-every-presenting-process-is-a-consumer-of-the-strike-result',
                    'c13-the-refused-presentation-delivery-is-counted',
                    'c13-the-owners-receipt-alone-does-not-settle-the-strike',
                    'c13-the-tick-re-sends-the-strike-to-the-process-that-missed-it')
            }
            # C13-B: delivery verifies the consumer's bound process incarnation; without it a process
            # that reused the seat receives an effect that belongs to the process before it.
            [ordered]@{
                name = 'reverted-stale-identity-delivery'
                from = [regex]::Escape('peer.incarnationId != boundConsumer')
                to = 'false'
                targets = @('c13-a-stale-identity-is-not-delivered-the-old-result')
            }
            # C13-D: an activation whose answer never arrived must outlive the fast retry budget; the
            # reverted form drops it, losing an effect the item already consumed natively.
            [ordered]@{
                name = 'reverted-unresolved-drop'
                from = [regex]::Escape($receiver + 'activeItemUseUnresolved++;')
                to = $receiver + 'activeItemPending.RemoveAt(i);'
                targets = @('c13-a-request-past-the-fast-budget-stays-pending',
                    'c13-the-unresolved-request-goes-on-retrying')
            }
            # C13-E: the local half gates the confirmation; without that gate a process that could not
            # apply the outcome confirms it anyway and the authority stops re-sending it.
            [ordered]@{
                name = 'reverted-application-gate'
                from = '(if \(!ApplyEscapeOnThisProcess\((?:teleporter, )?new Vector2\(x, y\), initiatorSlot, ordinal, packet\[27\]\))\)'
                to = '$1 && false)'
                targets = @('c13-an-outcome-that-could-not-be-applied-is-not-confirmed',
                    'c13-the-re-sent-outcome-is-applied-exactly-once-on-retry')
            }
            # C14: the authority's own entry point reports whether any effect ran; a profile whose
            # preflight refused applied nothing, and reverting that report announces the request point
            # as if an effect had used it.
            [ordered]@{
                name = 'reverted-refusal-is-announced'
                from = 'has no cell or prefab; not applied"\);\s*applied = false;'
                to = 'has no cell or prefab; not applied");'
                targets = @('c14-a-refused-room-object-is-not-announced-as-executed',
                    'c14-the-refusal-is-recorded-as-unknown-and-never-executed')
            }
        )
        if ($windowRetirement) {
            $mutationDefs += @(
                [ordered]@{
                    name = 'reverted-retirement-window'
                    from = $windowRetirementGuard
                    to = $watermarkTest + ')'
                    targets = $retirementTargets
                }
                [ordered]@{
                    name = 'reverted-retired-bit-check'
                    from = [regex]::Escape($bitCheck)
                    to = 'false'
                    targets = @('i914-reclaimed-retired-bits-prevent-second-execution')
                }
                [ordered]@{
                    name = 'reverted-retirement-age63'
                    from = [regex]::Escape($ageCheck)
                    to = 'watermark - ordinal >= 63'
                    targets = @('i914-age63-hole-executes')
                }
                [ordered]@{
                    name = 'reverted-retirement-floor-clear'
                    from = [regex]::Escape($receiver + 'activeItemRetiredBits.Clear();')
                    to = ''
                    targets = @('i914-floor-real-reset-clears-both-retirement-dictionaries')
                }
                [ordered]@{
                    name = 'reverted-retirement-rebind-clear'
                    from = [regex]::Escape($receiver + 'activeItemRetiredBits.Remove(slot);')
                    to = ''
                    targets = @('i914-rebind-clears-both-retirement-dictionaries')
                }
                [ordered]@{
                    name = 'reverted-retirement-age-limit'
                    from = [regex]::Escape($ageCheck)
                    to = 'false'
                    targets = @('i914-age65-hole-cannot-alias-an-unretired-bit')
                }
            )
        }
        if ($splitUnits.Count) {
            if (!$windowRetirement -or $mutationDefs.Count -ne 19) { throw 'Missing current retirement-window controls' }
            # Mutate the compiler input, not the normalization used only for historical pins.
            $auth = 'host.AuthorityState.'
            foreach ($d in $mutationDefs) {
                $d.unit = 'Authority'
                switch -exact ($d.name) {
                    'prototype-receipt-fixed-delay' { $d.unit = '' }
                    'prototype-receipt-before-movement' { $d.unit = '' }
                    'prototype-unrelated-movement' { $d.unit = '' }
                    'reverted-ownership-check' { $d.unit='Protocol'; $d.from=[regex]::Escape('packet[25] != (byte)host.ProtocolSlot') }
                    'reverted-recorded-replay' {
                        $d.from=[regex]::Escape('SendActiveItemAnswerToConsumers(host, recorded, ordinal, true, true);')
                        $d.to='host.AuthoritySendActiveItemUsed(connection, itemId, ordinal, profile, point, V.ActiveItemResultExecuted, V.ActiveItemReasonNone);'
                    }
                    'reverted-unproven-silence' {
                        $d.to='answered as executed"); AnswerActiveItemUse(host, connection.assignedSlot, connection.incarnationId, itemId, ordinal, profile, requestFlags, point, point, V.ActiveItemResultExecuted, V.ActiveItemReasonNone); return;'
                    }
                    'reverted-indeterminate-claim' {
                        $d.from='unknown \? V\.ActiveItemResultRejected : result,\s*unknown \? V\.ActiveItemReasonIndeterminate : reason\)'
                        $d.to='V.ActiveItemResultExecuted, V.ActiveItemReasonNone)'
                    }
                    'reverted-unconfirmed-reclaim' { }
                    'reverted-shared-half-consumer' { $d.to='profile != V.ActiveProfileHeal' }
                    'reverted-stale-identity-delivery' { }
                    'reverted-unresolved-drop' {
                        $d.unit='Protocol'; $d.from=[regex]::Escape('state.activeItemUseUnresolved++;'); $d.to='state.activeItemPending.RemoveAt(i);'
                    }
                    'reverted-application-gate' {
                        $d.unit='Protocol'; $d.from='(if \(!host\.ProtocolApplyEscape\(teleporter, new Vector2\(x, y\), initiatorSlot, ordinal, packet\[27\]\))\)'
                    }
                    'reverted-refusal-is-announced' { $d.unit='World' }
                    'reverted-retirement-window' {
                        $d.from=$windowRetirementGuard.Replace([regex]::Escape($receiver),[regex]::Escape($auth))
                        $d.to=$watermarkTest.Replace($receiver,$auth) + ')'
                    }
                    'reverted-retired-bit-check' { $d.from=[regex]::Escape($bitCheck.Replace($receiver,$auth)) }
                    'reverted-retirement-age63' { }
                    'reverted-retirement-floor-clear' { $d.unit='' }
                    'reverted-retirement-rebind-clear' { $d.from=[regex]::Escape($auth+'activeItemRetiredBits.Remove(slot);') }
                    'reverted-retirement-age-limit' { }
                    default { throw "Unassigned mutation owner: $($d.name)" }
                }
            }
        }
        if ($ownedRetirement) {
            foreach ($d in $mutationDefs) {
                if ($d.name -notin @('reverted-retirement-window','reverted-retired-bit-check','reverted-retirement-age63','reverted-retirement-floor-clear','reverted-retirement-rebind-clear','reverted-retirement-age-limit')) { continue }
                $d.unit = 'RetirementState'
                switch ($d.name) {
                    'reverted-retirement-window' { $d.from=[regex]::Escape('return ActiveEffectRetirementRules.IsOutside(age) || ActiveEffectRetirementRules.IsMarked(activeItemRetiredBits[slot], age);'); $d.to='return true;' }
                    'reverted-retired-bit-check' { $d.from=[regex]::Escape('ActiveEffectRetirementRules.IsMarked(activeItemRetiredBits[slot], age)'); $d.to='false' }
                    'reverted-retirement-age63' { $d.from=[regex]::Escape('return ActiveEffectRetirementRules.IsOutside(age) ||'); $d.to='return age >= 63u ||' }
                    'reverted-retirement-floor-clear' { $d.from=[regex]::Escape('activeItemRetiredBits.Clear();'); $d.to='' }
                    'reverted-retirement-rebind-clear' { $d.from=[regex]::Escape('activeItemRetiredBits.Remove(slot);'); $d.to='' }
                    'reverted-retirement-age-limit' { $d.from=[regex]::Escape('return ActiveEffectRetirementRules.IsOutside(age) ||'); $d.to='return false ||' }
                }
            }
        }
        $mutations = @()
        if (-not $NoMutation -and -not $expectAnyRed -and $current.compileExit -eq 0) {
            foreach ($definition in $mutationDefs) {
                $mutant = Join-Path $buildRoot ('active-item.ProductMembers.' + $definition.name + '.cs')
                $unit = [string]$definition.unit
                $original = if ($unit -ceq 'RetirementState') { [IO.File]::ReadAllText($stateSource) } elseif ($unit) { [IO.File]::ReadAllText($splitUnits[$unit]) } else { [IO.File]::ReadAllText($members) }
                $reverted = $original -creplace $definition.from, $definition.to
                if ($reverted -ceq $original) {
                    throw ('MUTATION: the ' + $definition.name + ' pattern was not found in the extracted members; nothing to revert.')
                }
                [IO.File]::WriteAllText($mutant, $reverted, [Text.UTF8Encoding]::new($false))
                $built = if ($unit) { Build-And-Run $definition.name $members $unit $mutant }
                         else { Build-And-Run $definition.name $mutant }
                $killed = ($built.compileExit -eq 0) -and $built.completed -and ($built.runExit -ne 0) -and
                    (@($definition.targets | Where-Object { $built.failedCases -contains $_ }).Count -eq $definition.targets.Count)
                if (-not $killed) {
                    $detail = "compileExit=$($built.compileExit) runExit=$($built.runExit) completed=$($built.completed) failed=$($built.failedCases -join ',')"
                    throw ("MUTATION: reverting $($definition.name) did not reproduce the failure ($detail).")
                }
                Write-Host ('[mutation] {0} failed on {1} behavioural cases' -f $definition.name, $built.failedCases.Count)
                $mutations += [ordered]@{ name = $definition.name; targets = $definition.targets; build = $built }
            }
        }

        # ---- expectations ---------------------------------------------------------------------
        $targetCases = @('other-slot-answer-keeps-this-pending', 'other-slot-answer-keeps-retransmitting',
            'other-slot-rejection-keeps-pending', 'other-slot-rejection-keeps-retransmitting',
            'real-tick-still-retransmits-after-a-foreign-answer')
        if ($ExpectRetirementRed) { $targetCases = $retirementTargets }
        if ($expectAnyRed) {
            $redProved = ($current.compileExit -eq 0) -and $current.completed -and ($current.runExit -ne 0) -and
                (@($targetCases | Where-Object { $current.failedCases -contains $_ }).Count -eq $targetCases.Count)
            if (-not $redProved) {
                $detail = "compileExit=$($current.compileExit) runExit=$($current.runExit) completed=$($current.completed) failed=$($current.failedCases -join ',')"
                throw ("RED_PHASE: the pre-fix tree did not fail on the named behavioural cases ($detail).")
            }
            Write-Host ('[red] current tree failed on {0} behavioural cases' -f $current.failedCases.Count)
        } else {
            if ($current.compileExit -ne 0 -or -not $current.completed -or $current.runExit -ne 0) {
                $detail = "compileExit=$($current.compileExit) runExit=$($current.runExit) completed=$($current.completed)"
                throw ("CURRENT_BUILD: expected the current tree to pass ($detail).")
            }
            if (-not $pins.clientRetiresOnlyOwnAnswers) {
                throw 'PIN: the ownership check is not present in the extracted product members; the green run would not prove it.'
            }
        }

        foreach ($entry in $mutations) {
            $cases += [ordered]@{
                name = $entry.name; expectPass = $false; targets = $entry.targets
                compileExit = $entry.build.compileExit; runExit = $entry.build.runExit
                completed = $entry.build.completed; summary = $entry.build.summary
                failedCases = $entry.build.failedCases; command = $entry.build.command
            }
        }
    }
}
catch {
    $failure = $_
}
finally {
    # Obsolete input/generated-source hash fences are retired. The checker owns the staged candidate;
    # this runner still checks required inputs, the wire contract, every behaviour and every mutation.
    $inputFence = [ordered]@{ status = 'RETIRED'; reason = '现行规则不做输入或派生源码身份哈希断言' }

    # ---- cleanup of this run's own root, and only of it (independent guarantee #2) ------------
    try {
        if (-not $rootCreated) {
            $cleanup.status = 'NOT_CREATED'
            $cleanup.reason = '构建根从未创建'
        } else {
            # (a) absolute identity of the target
            $expected = Join-Path $tempBase $rootName
            if ($scratch -cne $expected -or -not $scratch.StartsWith($tempBase + '\', [StringComparison]::OrdinalIgnoreCase) -or
                (Split-Path $scratch -Parent) -cne $tempBase -or
                $rootName -cnotmatch '^etgm-issue6-active-authority-[0-9a-f]{32}$') {
                throw "CLEANUP_BOUNDARY: $scratch is not this run's planned root"
            }
            $cleanup.checks.boundary = 'pass'
            # (b) the root itself, its ancestors up to the volume root, and the whole subtree
            Assert-ScratchSelfIsPlainDirectory $scratch
            $cleanup.checks.self = 'pass'
            Assert-NoReparseChain $tempBase
            $links = Get-ReparseSubtree $scratch
            if ($links.Count -gt 0) { throw "CLEANUP_REPARSE: $($links.Count) reparse point(s) inside the root" }
            $cleanup.checks.ancestors_and_subtree = 'pass'
            # (c) this run's own children really ended: identity against the pre-create snapshot
            $currentChildren = @(Get-ProcessSnapshot -parentPid $PID -root $scratch)
            $childGate = Test-ChildGate -Baseline $childBaseline -Current $currentChildren
            $cleanup.baselineChildren = $childBaseline
            $cleanup.currentChildren = $currentChildren
            $cleanup.child_gate = $childGate
            if (-not $childGate.allowed) {
                $detail = @()
                foreach ($entry in @($childGate.newOrChanged)) { $detail += ("new-or-changed pid=" + $entry.pid + " name=" + $entry.name + " created=" + $entry.creationUtc) }
                foreach ($entry in @($childGate.referencingRoot)) { $detail += ("references-root pid=" + $entry.pid + " name=" + $entry.name) }
                foreach ($entry in @($childGate.unknown)) { $detail += ("unknown pid=" + $entry.pid + " name=" + $entry.name + " problems=" + (@($entry.problems) -join ',')) }
                throw ("CLEANUP_CHILDREN: " + ($detail -join '; '))
            }
            $cleanup.checks.processes = 'pass'
            # (d) nothing holds the files: exclusive open of every file under the root
            $held = @()
            foreach ($file in Get-ChildItem -LiteralPath $scratch -Recurse -File -Force) {
                try { $stream = [IO.File]::Open($file.FullName, 'Open', 'ReadWrite', 'None'); $stream.Dispose() }
                catch { $held += $file.FullName }
            }
            if ($held.Count -gt 0) { throw "CLEANUP_HELD: $($held.Count) file(s) could not be opened exclusively" }
            $cleanup.checks.exclusive_handles = 'pass'
            [IO.Directory]::Delete($scratch, $true)
            if (Test-Path -LiteralPath $scratch) { throw 'CLEANUP_VERIFY: the root still exists after deletion' }
            $cleanup.status = 'CLEANED'
            $cleanup.reason = '同一 pwsh 在 finally 内按精确 root 核验（root 自身/祖先/子树 reparse、身份化子进程、排他句柄）后删除'
        }
    } catch {
        $cleanup.status = 'BLOCKED'
        $cleanup.reason = $_.Exception.Message
    }

    # ---- result writing (independent guarantee #3): only values captured earlier are used -----
    try {
        # The result directory was created by this run at the top; the refused path is never entered.
        # If even that directory is gone (someone removed it), a brand new identity is created - the
        # refused path is never recreated or written to.
        if (-not $out -or -not (Test-Path -LiteralPath $out)) {
            if ($outInfo -and $outInfo.owned -and $outInfo.dir -and (Test-Path -LiteralPath $outInfo.dir)) {
                $out = $outInfo.dir
            } else {
                $out = Join-Path $localRoot ("active-authority-emergency-$label-$stamp-" + [guid]::NewGuid().ToString('N').Substring(0, 8))
                New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
                $emergencyDir = $true
            }
        }
        $failedControls = @($controls | Where-Object { -not $_.ok })
        $outcome = if ($null -ne $failure) { 'FAILED' }
            elseif ($cleanup.status -ne 'CLEANED') { 'BLOCKED' }
            elseif ($unreadableInputs.Count -gt 0) { 'INPUT_IDENTITY_UNREADABLE' }
            elseif ($failedControls.Count -gt 0) { 'SAFETY_PATH_FAILED' }
            elseif ($SafetyPath) { 'SAFETY_PATH_OK' }
            elseif ($expectAnyRed) { 'RED_CONFIRMED' }
            else { 'PASS' }
        $disposition = Get-RunExitDisposition -hasFailure ($null -ne $failure) -cleanupStatus $cleanup.status `
            -unreadableCount $unreadableInputs.Count `
            -resultWritten $true -safetyFailed ($failedControls.Count -gt 0)
        $result = [ordered]@{
            schema = 'issue6-active-item-authority-v2'
            label = $label; mode = if ($SafetyPath) { 'safety-path' } else { 'suite' }
            expectRed = [bool]$ExpectRed; utc = (Get-Date).ToUniversalTime().ToString('o')
            expectRetirementRed = [bool]$ExpectRetirementRed
            ps = $PSVersionTable.PSVersion.ToString()
            project = $project
            runner = $PSCommandPath
            inputs = [ordered]@{ before = $identityBefore; fence = $inputFence; unreadable = $unreadableInputs
                generated = $(if ($null -ne $inputFence) { $inputFence.generated } else { $null }) }
            extractor = $extractIdentity
            roslynUsed = $roslynUsed
            pins = $pins
            pinProblems = $pinProblems
            root = [ordered]@{ planned = $cleanup.root_planned; created = $rootCreated }
            baselineChildren = $childBaseline
            controls = $controls
            cases = $cases
            mutation = @($mutations | ForEach-Object {
                [ordered]@{ name = $_.name; targets = $_.targets; compileExit = $_.build.compileExit
                    runExit = $_.build.runExit; completed = $_.build.completed
                    summary = $_.build.summary; failedCases = $_.build.failedCases } })
            cleanup = $cleanup
            output = [ordered]@{
                planned = $(if ($null -ne $outInfo) { $outInfo.planned } else { $null })
                dir = $out; fallback = [bool]($null -ne $outInfo -and $outInfo.fallback)
                emergency = [bool]$emergencyDir; refused = $outRefusal
            }
            exitPolicy = $disposition
            coverageGaps = @(
                '以下只说明夹具范围，不声明本轮编译或执行成功；实际执行以 compile/run 日志、cases、mutation 和 failure 为准。编译失败不表示任何用例已执行。'
                'SubmitActiveProfile 全部同名重载列入真实源码抽取清单；#911/#914 经 TestSubmit 调真实三参数入口。#914 三种空洞覆盖真实提交、重试、host、结果、pending与回执；旧用例仍保留手工 pending/ordinal seam。'
                '应答、重传、ExecuteAuthoritativeActiveProfile、PickTeleporterDestination 和 heal/escape/rope 本地应用 helper 列入真实源码抽取清单。旧套件RNG固定普通分支；Shuffle/原生EscapeRoom/新特殊动作是边界桩。真实原生投影与Harmony另见test_teleporter_prototype，不以本套代验。'
                'ConfirmTeleporterMovement 与 iterator身份关联成员真实抽取；EscapeRoom以0.6秒异步移动端点建模，不执行Harmony位置挂钩。TestReceive在接收后推进独立夹具协程钟1.51秒，重试钟仍由TestTickRequests控制；专用时序用例显式分开接收/推进/移动暂停。分离版运行真实 HostEscapeWorldHalf 和 TeleporterRemoteTelefrag，独立投递移动后的姿态与确认，记录单体和全房调用；历史版保留原事务释放桩。原生伤害、房间清理副作用和真实姿态传输未验。'
                'ClearActiveItemState 与其所需字段从产品抽取；TestClearAnswerRecord 直接调用真实 reset，身份绑定仍经真实 ActiveItemAnswerTable。完整换层与会话入口未运行。'
                '当前版本使用完整产品 helper 和逐 actor 组件；历史版仍直接抽取 ComposeRadialSlow；Unity 与 Mathf.Min 为边界桩；RadialSlowProgram为显式抛错的范围外端点，本套件不覆盖 radial composition，也不声称逐 profile 覆盖全部 applied 语义。'
                '丢包由测试侧不投递消息模拟，不注入真实 UDP 丢包；恰一次、失败前不确认、重播与拒绝回执的结果以实际运行用例日志为准。'
                '#914 443 使用显式 damage200/goopRadius8/doesStrike/doesGoop 桩；爆炸与Goop只记录调用，不称资源实测或游戏伤害/地面验收。IsManagedActiveProfile 仍是家族边界桩，未运行原生 DoActiveEffect 或 Harmony prefix。'
                '#914 首发拒收由既有 SendWorldPacket 夹具端口记录 WouldBlock 并不交付；不是产品传输/Steam SDK 拥塞实测。64是ordinal退休范围，不是双端WINDOW配对；未用WINDOW。'
                '旧C10四Check保留，输入从1→3→2改为1→66→2(age64)，unknown改67；旧失败记录不改。-ExpectRetirementRed仅确认本轮实际旧源行为失败，不将其标成产品通过。'
            )
            outcome = $outcome
            failure = if ($null -ne $failure) { $failure.Exception.Message } else { $null }
            retained = [ordered]@{ files = @('result.json', 'child-baseline.json') + @($cases | ForEach-Object { $_.name + '.compile.log'; $_.name + '.run.log' })
                note = 'TEMP 只留轻量结果与编译/运行日志；构建树在同一次 pwsh 的 finally 内按精确 GUID Temp 根清理。' }
        }
        Write-NewTextFile (Join-Path $out 'result.json') ($result | ConvertTo-Json -Depth 10)
        $resultWrite = [ordered]@{ ok = $true; error = $null; path = (Join-Path $out 'result.json') }
        Write-Host ("[result] outcome={0} cleanup={1} cases={2} controls={3}" -f
            $outcome, $cleanup.status, $cases.Count, $controls.Count)
        Write-Host ("[result] file={0}" -f (Join-Path $out 'result.json'))
    } catch {
        $resultWrite = [ordered]@{ ok = $false; error = $_.Exception.Message; path = $null }
        Write-Host ("[result] WRITE FAILED: {0}" -f $_.Exception.Message)
    }
}

$failedControls = @($controls | Where-Object { -not $_.ok })
$finalDisposition = Get-RunExitDisposition -hasFailure ($null -ne $failure) -cleanupStatus $cleanup.status `
    -unreadableCount $unreadableInputs.Count `
    -resultWritten $resultWrite.ok -safetyFailed ($failedControls.Count -gt 0)
if ($finalDisposition.exit -ne 0) {
    if ($null -ne $failure) { throw $failure }
    if ($cleanup.status -ne 'CLEANED') { throw "CLEANUP $($cleanup.status): $($cleanup.reason)" }
    if ($unreadableInputs.Count -gt 0) { throw ("INPUT_IDENTITY_UNREADABLE: " + ($unreadableInputs -join ', ')) }
    if (-not $resultWrite.ok) { throw ("RESULT_WRITE: " + $resultWrite.error) }
    throw ("RUN NOT ACCEPTED: " + ($finalDisposition.reasons -join ', '))
}
exit 0
