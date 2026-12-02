param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [switch]$ReviewRetirement,
    [switch]$InstallOnly,
    [switch]$ReviewParentShapes
)
# The install-only diagnostic is its own verdict. Combining it with the business modes
# would let one mode's expectation cover the other's result, so the conflict is refused
# before anything is generated.
if ($InstallOnly -and ($ExpectFailure -or $ReviewRetirement)) {
    throw 'install-only cannot be combined with expected failure or retirement review.'
}
if ($ReviewParentShapes -and ($InstallOnly -or $ExpectFailure -or $ReviewRetirement)) {
    throw 'parent-shape review cannot be combined with install-only, expected failure or retirement review.'
}
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith($project + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must stay within the workspace.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$pruneRecorder = Join-Path $project 'tools/prune_local_outputs.ps1'
. $pruneRecorder
$pruneRun = Start-PruneOutputRun -Output $Out -Producer $PSCommandPath -GeneratedNames @(
    'ReflectionNativeProductMembers.cs', 'projectile-reflection-native.exe')
$complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionNative.cs', 'EtgMultiplayerProjectileReflectionCallers.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs', 'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs',
    'EtgMultiplayerProjectileDescriptorWire.cs')) {
    Join-Path $Source $name
})
foreach ($name in @('EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs')) {
    $path = Join-Path $Source $name
    if (Test-Path -LiteralPath $path) { $complete += $path }
}
$world = Join-Path $Source 'EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionNativeTests.cs'
$callerFixture = Join-Path $PSScriptRoot 'ProjectileReflectionCallerTests.cs'
$reviewFixture = Join-Path $PSScriptRoot 'ProjectileReflectionRetirementReviewTests.cs'
$agunimFixture = Join-Path $PSScriptRoot 'ProjectileReflectionAgunimStateTests.cs'
$quarantineFixture = Join-Path $PSScriptRoot 'ProjectileReflectionQuarantineTests.cs'
$replicaFixture = Join-Path $PSScriptRoot 'ProjectileReflectionReplicaTests.cs'
$leaseFixture = Join-Path $PSScriptRoot 'ProjectileReflectionLeaseDiscoveryTests.cs'
# The caller fixture's patched OnPreCollision runs the real parent tail through
# ReflectionClientAuthorityBody, and the client-authority cases drive that same
# patched entry. The two fixtures are a matched pair and must compile together.
$clientFixture = Join-Path $PSScriptRoot 'ProjectileReflectionClientAuthorityTests.cs'
$parentShapeInputs = @()
if ($ReviewParentShapes) {
    $parentShapeFixture = Join-Path $PSScriptRoot 'ProjectileReflectionParentShapeTests.cs'
    $gameAssembly = Join-Path (Split-Path -Parent $project) 'EtG_Data/Managed/Assembly-CSharp.dll'
    $parentShapeInputs = @($parentShapeFixture, $gameAssembly)
}
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Join-Path $parser "$name.dll"
})
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$manifest = @(foreach ($path in $complete + @($world, $fixture, $callerFixture, $reviewFixture, $agunimFixture, $quarantineFixture, $replicaFixture, $leaseFixture, $clientFixture, $PSCommandPath, $pruneRecorder, $csc) + $libraries + $parsers + $parentShapeInputs) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    # The diagnostic declares its own identity before anything can fail, so a compile
    # failure, a timeout or an input hash failure still describes a diagnostic with no
    # business checks instead of leaving a business checks=0 placeholder behind.
    mode=$(if ($InstallOnly) { 'INSTALL_ONLY' } elseif ($ReviewParentShapes) { 'PARENT_SHAPES' } else { 'BUSINESS' })
    diagnostic=$(if ($InstallOnly) { 'INSTALL_ONLY' } elseif ($ReviewParentShapes) { 'PARENT_SHAPES' } else { $null })
    checks=$(if ($InstallOnly -or $ReviewParentShapes) { $null } else { 0 })
    retirementProposalReview=[bool]$ReviewRetirement
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    # The install-only diagnostic has not proven any installation yet, so the initial
    # value is unknown with its reason rather than a bare false that could deny a real
    # install. Only a verified PASS with INSTALLED=1 and exit 0 may claim execution.
    harmonyExecution=$(if ($InstallOnly) { $null } else { $false })
    pluginHookExecution=$(if ($InstallOnly) { $null } else { $false })
    executionUnknownReason=$(if ($InstallOnly) { 'Install-only diagnostic: hook installation is unproven until a PASS with INSTALLED=1 and exit 0 is verified.' } else { $null })
    compilation='Complete reflection product files with available projectile motion/wire helpers and verbatim registration, world snapshots, replica update, actor lookup, hook and cleanup members'
    boundary='CLR reflection-body/caller-body/Unity/Agunim-scalar/actor-table fixtures; actual Harmony installers, caller scopes, codecs, authenticated handshake/delivery, lease lookup, snapshot publication/application, scalar access and world lifecycle; resource discovery, materialization, peer identities and the physical/world-envelope boundary are explicit stand-ins'
    inputBinding='Direct original inputs with before/after SHA256; only extracted members and executable generated'
    failures=@();invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
if ($ReviewParentShapes) {
    $result.parentShapes = [ordered]@{
        requested=$true;profile='REFLECTION_PARENT_SHAPES';gameAssembly=$gameAssembly
        metadataVerified=$false;raw=@()
        boundary='Cecil metadata only; independent CLR reflection-slice models; Unity object truthiness, world collection storage, blanking/damage/breakables and outside-sword work remain explicit probes. The frozen 47 and compatibility 225 suites are not run in this profile.'
    }
}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $text = [IO.File]::ReadAllText($world)
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing HarmonyLib;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $spans = [Collections.Generic.List[object]]::new()
    function Append-Member([string]$name, [string]$kind) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            $candidate = $_
            if ($candidate.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            switch ($kind) {
                'method' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
                'field' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $name }
                'class' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name }
            }
        })
        if ($nodes.Count -eq 0 -and $name -eq 'projectileTrailStoppingField') { return }
        if ($nodes.Count -ne 1) { throw "Expected one projectile member: $name ($($nodes.Count))" }
        $node = $nodes[0]
        $spans.Add([ordered]@{source=$world;sha256=(Get-FileHash -LiteralPath $world).Hash
            member=$name;kind=$kind;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1;generatedStart=$generated.Length})
        $null = $generated.Append($text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    Append-Member 'NetworkProjectile' 'class'
    foreach ($name in @('hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'nextProjectileId', 'projectileSequence', 'ProjectileRecordSize',
        'MsgProjectileSnapshot', 'ProjectileSnapshotInterval', 'projectileTrailStoppingField')) { Append-Member $name 'field' }
    foreach ($name in @('scratchPendingProjectileIds', 'scratchExpiredProjectileIds',
        'scratchRemoteProjectileStates', 'remoteProjectileTickActive', 'pendingProjectileOrder')) {
        if (@($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Declaration.Variables.Identifier.ValueText -contains $name
        }).Count) { Append-Member $name 'field' }
    }
    foreach ($name in @('InstallProjectileHooks', 'NetworkProjectileUpdate', 'NetworkProjectileReused',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'ClearProjectileState', 'TryFindEnemyActor', 'BroadcastProjectileChunk',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'TickProjectileSync', 'HandleProjectileRemove', 'DestroyRemoteProjectile')) { Append-Member $name 'method' }
    foreach ($name in @('TickRemoteProjectiles', 'ComparePendingProjectiles')) {
        if (@($root.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -ceq $name
        }).Count) { Append-Member $name 'method' }
    }
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ReflectionNativeProductMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $exe = Join-Path $Out 'projectile-reflection-native.exe'
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe',
        '/main:ReflectionNativeCaptureEntry', "/out:$exe") +
        @($libraries | ForEach-Object { "/r:$_" }) + $complete + @($generatedPath, $fixture, $callerFixture, $reviewFixture, $agunimFixture, $quarantineFixture, $replicaFixture, $leaseFixture, $clientFixture)
    if ($ReviewParentShapes) {
        $arguments += @('/define:REFLECTION_PARENT_SHAPES', $parentShapeFixture)
    }
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    $testArguments = @($core)
    if ($ReviewRetirement) { $testArguments += 'retirement-review' }
    if ($InstallOnly) { $testArguments += 'install-only' }
    if ($ReviewParentShapes) { $testArguments += @('parent-shapes', $gameAssembly) }
    & $exe @testArguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    if ($ReviewParentShapes) {
        $result.parentShapes.raw = @($lines | Where-Object { $_ -like 'PARENT_SHAPE_*' })
        $shapeMetadata = @($lines | Where-Object { $_ -match '^PARENT_SHAPE_METADATA=VERIFIED RANGE_REFLECT=\d+ RANGE_REMOVE=\d+ RANGE_POST=\d+ GUN_REFLECT=\d+ GUN_SLASH=\d+$' })
        $result.parentShapes.metadataVerified = $shapeMetadata.Count -eq 1
        $result.parentShapes.phases = @($lines | Where-Object { $_ -like 'PARENT_SHAPE_PHASE=*' })
        $result.parentShapes.installCompleted = @($lines | Where-Object { $_ -ceq 'PARENT_SHAPE_PHASE=INSTALL_DONE' }).Count -eq 1
        $result.parentShapes.unpatchCompleted = @($lines | Where-Object { $_ -ceq 'PARENT_SHAPE_PHASE=UNPATCH_PRODUCT_DONE' }).Count -eq 1
        $result.harmonyExecution = $result.parentShapes.installCompleted
        $result.pluginHookExecution = $result.parentShapes.installCompleted
    }
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_NATIVE_CHECKS=(\d+) FAIL=(\d+) HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0$')
    # The capture entry reports a real failure field by field, because
    # Exception.ToString() is exactly what breaks in this environment, and every field
    # travels base64 so a multi-line message cannot be mispaired with its type. This runs
    # before the summary check on purpose: a wrapped crash produces no summary, and the
    # throw below must not be the first thing that reads the log. The raw lines and an
    # incrementally filled structure are attached to the result before anything is
    # validated, so a malformed field still leaves its evidence in result.json instead of
    # being swallowed by that throw.
    $captureRaw = @($lines | Where-Object { $_ -like 'CAPTURE_*' })
    $capture = [ordered]@{
        captured = $false
        complete = $false
        # No evidence yet: a missing or illegal truncated marker is unknown, not False.
        truncated = $null
        truncatedReason = $null
        truncatedReasonDecoded = $false
        truncatedReasonBase64 = $null
        depth = 0
        levels = @()
        targetType = $null
        targetMethod = $null
        targetTailName = $null
        unknownReason = 'The capture entry recorded no exception for this run.'
        parseError = $null
    }
    $result.capture = $capture
    $result.captureRaw = $captureRaw
    if ($captureRaw.Count -gt 0) {
        # A CAPTURE_* line without exactly one exception marker is not evidence of a clean
        # run: the entry writes that marker whenever it captured, so a missing or repeated
        # marker is a malformed record. It is reported as one, never read as "no
        # exception". The same applies to the truncated marker, which must appear exactly
        # once and be strictly True or False -- a missing marker is not False, and a
        # repeated True is not accepted. The exception state and the truncated state are
        # checked as two separate questions, so one being sound never covers the other.
        $markerLines = @($lines | Where-Object { $_ -eq 'CAPTURE_EXCEPTION=True' })
        $truncatedLines = @($lines | Where-Object { $_ -like 'CAPTURE_TRUNCATED=*' })
        $reasonLines = @($lines | Where-Object { $_ -like 'CAPTURE_TRUNCATED_REASON=*' })
        $faults = @()
        $markerSound = $markerLines.Count -eq 1
        if (-not $markerSound) {
            $faults += "The capture exception marker is missing or ambiguous (found $($markerLines.Count))."
        }
        $truncatedValue = $null
        if ($truncatedLines.Count -ne 1) {
            $faults += "The capture truncated marker is missing or ambiguous (found $($truncatedLines.Count))."
        } else {
            $truncatedValue = $truncatedLines[0] -replace '^CAPTURE_TRUNCATED=', ''
            if ($truncatedValue -cne 'True' -and $truncatedValue -cne 'False') {
                $faults += 'The capture truncated marker is neither True nor False.'
                $truncatedValue = $null
            }
        }
        if ($markerSound) {
            $capture.captured = $true
            $capture.unknownReason = 'The entry wrapper only sees the exception. The guard type, method'
            $capture.unknownReason += ' and tailName are locals inside the transpiler and are not'
            $capture.unknownReason += ' reachable from outside it, so they stay unknown rather than guessed.'
        }
        if ($truncatedValue -ne $null) {
            $capture.truncated = $truncatedValue -ceq 'True'
        }
        if ($capture.truncated -eq $true) {
            if ($reasonLines.Count -eq 1) {
                $reasonValue = $reasonLines[0] -replace '^CAPTURE_TRUNCATED_REASON=', ''
                $capture.truncatedReasonBase64 = $reasonValue
                try {
                    $capture.truncatedReason = [Text.Encoding]::UTF8.GetString(
                        [Convert]::FromBase64String($reasonValue))
                    $capture.truncatedReasonDecoded = $true
                } catch {
                    # The raw base64 is preserved above and is not text. Presenting it as a
                    # decoded reason would invent evidence, so the decode failure is stated.
                    $capture.truncatedReason = $null
                    $capture.truncatedReasonDecoded = $false
                    $faults += 'The truncated reason is not valid base64; the raw value stays in truncatedReasonBase64.'
                }
            } else {
                $faults += "A truncated capture must carry exactly one reason (found $($reasonLines.Count))."
            }
        }
        $depthLines = @($lines | Where-Object { $_ -like 'CAPTURE_DEPTH=*' })
        $levelCount = 0
        for ($level = 0; $level -lt 8; $level++) {
            $anyType = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_TYPE=*" -f $level) })
            $anyMessage = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_MESSAGE=*" -f $level) })
            if ($anyType.Count -gt 0 -or $anyMessage.Count -gt 0) { $levelCount++ }
        }
        if ($depthLines.Count -ne 1) {
            $faults += 'The capture depth marker is missing or ambiguous.'
        } else {
            # Parsed, not cast: a non-numeric depth must be recorded as a fault instead of
            # escaping and taking the whole capture down with it.
            $depthText = $depthLines[0] -replace '^CAPTURE_DEPTH=', ''
            $depthValue = 0
            if (-not [int]::TryParse($depthText, [ref]$depthValue)) {
                $faults += "The capture depth marker '$depthText' is not an integer."
            } elseif ($depthValue -lt 1 -or $depthValue -gt 8) {
                $faults += "The capture depth $depthValue is outside the recorded 1..8 range."
            } elseif ($levelCount -ne $depthValue) {
                $faults += "The capture recorded $levelCount level(s) but declared depth $depthValue."
            } else {
                $capture.depth = $depthValue
            }
        }
        # Each level is attached as soon as it decodes, so a fault in a later level cannot
        # discard the levels that were already proven.
        for ($level = 0; $level -lt $levelCount; $level++) {
            $typeLines = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_TYPE=*" -f $level) })
            $messageLines = @($lines | Where-Object { $_ -like ("CAPTURE_{0}_MESSAGE=*" -f $level) })
            if ($typeLines.Count -ne 1 -or $messageLines.Count -ne 1) {
                $faults += "The capture chain is malformed at level $level."
                break
            }
            $typeText = $null
            $messageText = $null
            try {
                $typeText = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(
                    ($typeLines[0] -replace ("^CAPTURE_{0}_TYPE=" -f $level), '')))
                $messageText = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String(
                    ($messageLines[0] -replace ("^CAPTURE_{0}_MESSAGE=" -f $level), '')))
            } catch {
                $faults += "The capture chain carries an invalid base64 field at level $level."
                break
            }
            $capture.levels += [ordered]@{ index = $level; type = $typeText; message = $messageText }
        }
        if ($faults.Count -gt 0) {
            # Any fault, including one in the markers themselves, states that the exception
            # state is unproven. The raw lines and every decoded level are still kept.
            $capture.parseError = $faults -join ' '
            $capture.unknownReason = 'The capture record is malformed, so its exception state is unproven. '
            $capture.unknownReason += 'Raw lines stay in captureRaw and decoded levels stay in levels.'
        } elseif ($capture.truncated -eq $true) {
            # A truncated chain is decoded evidence, never a complete chain.
            $capture.complete = $false
        } elseif ($capture.captured -and $capture.truncated -eq $false) {
            $capture.complete = $true
        }
    }
    # The common verification runs in both modes. The input manifest and the generated
    # members hash are not a business verdict, so the install-only diagnostic passes
    # through exactly the same checks and any failure is still non-zero.
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.path)"
        }
    }
    if ((Get-FileHash -LiteralPath $generatedPath).Hash -ne $result.generatedSha256) {
        throw 'Generated product members changed during test.'
    }
    if ($InstallOnly) {
        # The diagnostic answers one question and never reads a business summary. Its
        # capture evidence was mounted and fully parsed above, before this point, so a
        # missing or malformed install marker still leaves result.capture and captureRaw
        # behind instead of vanishing with an early return.
        $installLines = @($lines | Select-String '^REFLECTION_NATIVE_INSTALL_ONLY=(PASS|FAIL) INSTALLED=(0|1) DIAGNOSTIC=1 INSTALL_ONLY=1 CHECKS=0$')
        $installFaults = @()
        $installState = $null
        $installInstalled = $null
        if ($installLines.Count -ne 1) {
            $installFaults += "The install-only marker is missing or ambiguous (found $($installLines.Count))."
        } else {
            $installState = $installLines[0].Matches[0].Groups[1].Value
            $installInstalled = $installLines[0].Matches[0].Groups[2].Value
            # Both fields answer together. A PASS that does not say INSTALLED=1, or a FAIL
            # that does not say INSTALLED=0, contradicts itself and proves nothing.
            if ($installState -ceq 'PASS' -and $installInstalled -cne '1') {
                $installFaults += 'The install-only marker reports PASS without INSTALLED=1.'
            }
            if ($installState -ceq 'FAIL' -and $installInstalled -cne '0') {
                $installFaults += 'The install-only marker reports FAIL without INSTALLED=0.'
            }
        }
        $result.mode = 'INSTALL_ONLY'
        $result.diagnostic = 'INSTALL_ONLY'
        $result.checks = $null
        $result.failures = @()
        $result.installFaults = $installFaults
        $result.installOnly = [ordered]@{
            marker = if ($installLines.Count -eq 1) { $installLines[0].Line } else { $null }
            state = $installState
            installed = $installInstalled
            exitCode = $result.testExit
            # A rethrown install failure leaves through the capture wrapper as exit 70, so
            # a non-zero exit alone is not a failed install, and a zero exit alone is not a
            # passing one: only a consistent PASS with INSTALLED=1 next to exit 0 counts.
            note = 'A real install writes PASS with INSTALLED=1 and exits 0; anything else is not a passing install.'
        }
        $installPassed = $installFaults.Count -eq 0 `
            -and $installState -ceq 'PASS' `
            -and $installInstalled -ceq '1' `
            -and $result.testExit -eq 0
        $result.status = if ($installPassed) { 'PASS_INSTALL_ONLY_DIAGNOSTIC' }
            else { 'FAIL_INSTALL_ONLY_DIAGNOSTIC' }
        if ($installPassed) {
            # The real installer was verified to have returned, so the hooks really were
            # installed. That is recorded only from this verified PASS with INSTALLED=1 and
            # exit 0, and never guessed from a FAIL marker. Unity, native reflection and
            # the network stay false: none of them is exercised by this diagnostic.
            $result.harmonyExecution = $true
            $result.pluginHookExecution = $true
            $result.executionUnknownReason = $null
        }
    } elseif ($ReviewParentShapes) {
        $shapeSummary = @($lines | Select-String '^REFLECTION_PARENT_SHAPES_CHECKS=(\d+) FAIL=(\d+) SHIPPED_METADATA=1 HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0$')
        if ($shapeSummary.Count -ne 1 -or $shapeMetadata.Count -ne 1 -or $summary.Count -ne 0) {
            throw 'Missing, ambiguous or mixed parent-shape review evidence.'
        }
        $result.checks = [int]$shapeSummary[0].Matches[0].Groups[1].Value
        $shapeFailures = [int]$shapeSummary[0].Matches[0].Groups[2].Value
        $result.parentShapes.metadataVerified = $true
        $result.harmonyExecution = $true
        $result.pluginHookExecution = $true
        $shapePassedLines = @($lines | Where-Object { $_ -like 'PASS *' }).Count
        if ($result.checks -lt 1 -or $shapeFailures -ne $result.failures.Count -or
            $shapePassedLines + $shapeFailures -ne $result.checks -or
            $result.testExit -notin @(0, 1) -or ($result.testExit -eq 0) -ne ($shapeFailures -eq 0)) {
            throw 'Inconsistent parent-shape checks, failure lines or exit code.'
        }
        $result.status = if ($shapeFailures -eq 0) { 'PASS_OFFLINE_PARENT_SHAPES_NOT_UNITY' }
            else { 'FAIL_PARENT_SHAPES' }
    } else {
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous native-hook fixture summary.' }
    $result.harmonyExecution = $true
    $result.pluginHookExecution = $true
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or $result.testExit -notin @(0, 1) -or
        ([bool]$ExpectFailure -ne ($failed -gt 0))) { throw "Unexpected native-hook fixture outcome: $Out\test.log" }
    if ($ReviewRetirement -and $ExpectFailure) {
        # Three counterexamples still describe the retired sequence. The fourth
        # (review-require-client-execution-waits-for-grant) used to fail as well;
        # the client reflection request path now waits for a grant, so that label
        # is asserted to pass below instead of being counted as an expected
        # failure. Never re-open it to keep the old count.
        $expected = @('review-require-registered-host-stopped',
            'review-require-retired-endpoint-gate-stays-closed',
            'review-require-retired-object-cannot-register-again')
        $actual = @($result.failures | ForEach-Object {
            if ($_ -notmatch '^FAIL ([^:]+):') { throw "Malformed review failure: $_" }
            $Matches[1]
        })
        if ($actual.Count -ne $expected.Count -or
            @(Compare-Object -ReferenceObject $expected -DifferenceObject $actual).Count -ne 0) {
            throw 'Retirement review did not reproduce exactly its three expected counterexamples.'
        }
        $fixed = 'review-require-client-execution-waits-for-grant'
        if ($actual -contains $fixed) {
            throw 'Client reflection execution no longer waits for a grant: the closed gap regressed.'
        }
        $result.repairedCounterexample = $fixed
    }
    $result.status = if ($failed -eq 0) { 'PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY' }
        elseif ($ReviewRetirement) { 'FAIL_PROPOSED_RETIREMENT_SEQUENCE' }
        else { 'FAIL_ACTUAL_PRODUCT_PATH' }
    }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    # A successful diagnostic is a real success of its own mode, so it closes the generation
# receipt as PASS too. Only the mapping is extended: the source and cleanup fences are
# untouched, and every failure still closes as FAIL.
$outcome = if ($result.status -ceq 'PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY' -or
    $result.status -ceq 'PASS_INSTALL_ONLY_DIAGNOSTIC' -or
    $result.status -ceq 'PASS_OFFLINE_PARENT_SHAPES_NOT_UNITY') { 'PASS' } else { 'FAIL' }
    $null = Complete-PruneOutputRun -Run $pruneRun -Outcome $outcome
}
$result | ConvertTo-Json -Depth 8
# A diagnostic that did not prove its install exits non-zero on the same terms as a
# failed business run. The business modes keep their existing exit semantics untouched.
if ($InstallOnly -and $result.status -cne 'PASS_INSTALL_ONLY_DIAGNOSTIC') { exit 1 }
if ($ReviewParentShapes -and $result.status -cne 'PASS_OFFLINE_PARENT_SHAPES_NOT_UNITY') { exit 1 }
