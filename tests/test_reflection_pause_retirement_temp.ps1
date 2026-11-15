#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [string]$ParserDirectory = $PSHOME,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [ValidateRange(1, 60)][int]$TimeoutSeconds = 60
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be an absolute path.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh direct child of TEMP.'
}
function Assert-PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
}
Assert-PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$outputOwner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = 1048
    status = 'INCOMPLETE'
    sourceDirectory = $project
    sourceHead = $null
    sourceMode = 'CURRENT_WORKTREE_FILES'
    baselineCommit = $null
    native = $false
    window = 'NOT_USED'
    boundary = 'Actual host Request/Suspend/TickProjectileSync/Applied/resume members, reflection message codec and delivery channel, 0x30 encoding/receive, replica TTL/remove and committed reflection snapshot watermark. Client endpoint Execute delegate constructs postState; it does not execute native client reflection. Unity scalar objects, connection admission/handshake, clock, resource materialization, physical transport, presentation and pool effects are modeled. No full plugin build, game, Harmony patch or real network claim. Continued samples do not guarantee survival after more than 0.75 seconds of continuous packet loss.'
    commands = @()
    suites = @()
    cleanup = 'NOT_ATTEMPTED'
}
$exitCode = 1
$allCases = @('request-tick-applied-resume', 'freeze-keeps-replica-past-ttl', 'applied-watermark-wrap',
    'ordinary-disabled-retires', 'terminal-and-namespace-retire', 'holder-route-offline-retire',
    'retired-late-applied', 'no-packets-still-expires')
$baselineAssertions = [ordered]@{
    'request-tick-applied-resume' = 'awaiting reflection retired at world tick'
    'freeze-keeps-replica-past-ttl' = 'awaiting reflection retired before freeze renewal'
    'applied-watermark-wrap' = 'awaiting reflection retired before wrapped watermark'
    'retired-late-applied' = 'retired Applied used null projectile dictionary key'
}
$complete = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerTransport.cs',
    'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionAgunim.cs',
    'EtgMultiplayerProjectileReflectionReplicaState.cs', 'EtgMultiplayerProjectileReflectionReplicas.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileMotion.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerBirthGroupPolicy.cs', 'EtgMultiplayerProjectileDescriptorWire.cs')
$selections = [ordered]@{
    'EtgMultiplayerProjectiles.cs' = @(
        'MsgProjectileSnapshot', 'MsgProjectileRemove', 'ProjectileHeaderSize', 'ProjectileSourceOffset',
        'ProjectileRecordSize', 'MaxProjectileSnapshotRecords', 'ProjectileSnapshotInterval',
        'projectileTrailStoppingField', 'TrapOwnerFamily', 'NetworkProjectile',
        'RemoteProjectileCollision', 'RemoteProjectileExplosion',
        'hostProjectiles', 'hostProjectileIds', 'remoteProjectiles', 'remoteProjectileIds',
        'pendingProjectiles', 'removedProjectileIds', 'watchedProjectiles',
        'preparedProjectiles', 'preparedProjectileIds', 'birthGroupLedger', 'birthGroupOff', 'birthGroupScanCapture',
        'birthGroupLateCaptures', 'birthGroupPrepareFailures',
        'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'scratchPendingProjectileIds',
        'scratchExpiredProjectileIds', 'scratchRemoteProjectileStates', 'remoteProjectileTickActive',
        'pendingProjectileOrder', 'perfArmsProjectileChunks', 'perfArmsProjectileRemove',
        'nextProjectileId', 'projectileSequence', 'projectileSendTimer', 'projectileSnapshotsReceived',
        'projectileSourceOffset', 'projectileSnapshotShapeRejected', 'pendingProjectileTemplateRetries',
        'trapBulletIndexMisses', 'lateCreateProjectileIds', 'lateCreateProjectileOrder',
        'projectileTombstoneSkips', 'projectileUnknownRemovals', 'projectileLateCreateRecovered',
        'replicaPresentationTime', 'replicaClockLogged', 'replicaStarveCoalesced',
        'legacyReplicaClock', 'replicaStarveDiag', 'replicaJumpCap', 'visualOnlyReplicas',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'TickProjectileSync', 'ComparePendingProjectiles', 'TickRemoteProjectiles',
        'BroadcastProjectileChunk', 'PerfArmsProjectileChunkScratch', 'WriteProjectileRecord',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'HandleProjectileRemove', 'DestroyRemoteProjectile', 'PruneLateCreateProjectiles',
        'IsTrapOwner', 'AdvanceReplicaPresentationClock')
    'EtgMultiplayerProjectileReflectionNative.cs' = @(
        'NativeReflectionSnapshot', 'HostProjectileReflection', 'AdoptedReflectionResult', 'NativeReflectionCall',
        'NativeReflectionQuarantine', 'hostProjectileReflections', 'nativeReflectionQuarantines',
        'projectileReflectionLifetime', 'hostReflectionGrantsSent', 'hostReflectionRequestStale',
        'hostReflectionRequestForeignOwner', 'clientReflectionApplied',
        'HostReflectionCurrent', 'HostReflectionObjectCurrent', 'ReflectionHash', 'ReflectionReferenceHash',
        'ReflectionFloatHash', 'TryDescribeReflectionActor', 'TryDescribeReflectionShooter',
        'ApplyReflectionObservation', 'CaptureNativeReflection', 'CaptureNativeReflectionFrame',
        'SuspendNativeReflection', 'ResumeNativeReflection', 'FindNativeReflectionQuarantine',
        'StopNativeReflectionObject', 'NativeReflectionQuarantined', 'QuarantineNativeReflection',
        'QuarantineUnsettledNativeReflection', 'EnsureHostProjectileReflection',
        'HandleProjectileReflectionRequest', 'ReflectionProjectileOf', 'SendProjectileReflectionGrant',
        'HandleProjectileReflectionApplied', 'FindAdoptedReflectionResult', 'SendProjectileReflectionResult',
        'ReproduceGrantedClientReflection', 'RetireHostProjectileReflection', 'ClearHostProjectileReflections')
    'EtgMultiplayerProjectileReflectionTransport.cs' = @(
        'ReflectionTransportScope', 'ReflectionTransportPeer', 'ReflectionTransportInbound',
        'reflectionTransportPeers', 'reflectionTransportScope', 'reflectionTransportNextClient',
        'reflectionTransportRejected', 'CloseReflectionTransportPeer', 'ClearProjectileReflectionTransport',
        'ReflectionTransportScopeCurrent', 'EnsureProjectileReflectionTransport', 'ReflectionTransportPeerCurrent',
        'GetReflectionTransportPeer', 'QueueProjectileReflectionMessage', 'PeekProjectileReflectionMessage',
        'ConsumeProjectileReflectionMessage', 'ArbitrateProjectileReflectionRequest')
    'EtgMultiplayerProjectileReflectionLeaseDiscovery.cs' = @('PendingReflectionLeaseQuery')
    'EtgMultiplayerPlayerShotLease.cs' = @('SourceMillisNow')
    'EtgMultiplayerChallengeRoomEffects.cs' = @('RoomChallengeProjectileKind')
}

function Read-Source([string]$Relative, [string]$Revision) {
    if ($Revision) {
        $lines = & git -C $project show ($Revision + ':' + $Relative)
        if ($LASTEXITCODE -ne 0) { throw "Cannot read $Relative at $Revision." }
        return $lines -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project $Relative))
}
function Write-Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    $generated.Add($path)
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    return $path
}
function Read-Members([string]$Control, [string]$Relative, [string]$Text, [string[]]$Names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax error: $Relative" }
    $members = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    })
    $selectedSpans = [Collections.Generic.HashSet[int]]::new()
    foreach ($name in $Names) {
        $nodes = @($members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        $expected = if ($name -ceq 'CaptureNativeReflectionFrame') { 2 } else { 1 }
        if ($nodes.Count -ne $expected) { throw "Expected $expected member(s): $Control/$Relative/$name" }
        foreach ($node in $nodes) {
            if (-not $selectedSpans.Add($node.Span.Start)) { continue }
            $spans.Add([ordered]@{control=$Control;file=$Relative;member=$name;
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                start=$node.Span.Start;length=$node.Span.Length})
            $Text.Substring($node.Span.Start, $node.Span.Length)
        }
    }
}
function Write-ProductSlice([string]$Control, [string]$Revision) {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    foreach ($file in $selections.Keys) {
        foreach ($piece in (Read-Members $Control ('src/' + $file) (Read-Source ('src/' + $file) $Revision) $selections[$file])) {
            $pieces.Add($piece)
        }
    }
    $pieces.Add('} }')
    Write-Generated "$Control-product.cs" ($pieces -join "`n")
}
function Write-ScalarStubs {
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.IO; using System.Reflection; using System.Runtime.CompilerServices; using HarmonyLib; using UnityEngine;')
    foreach ($file in @('ProjectileReflectionNativeTests.cs', 'ProjectileReflectionAgunimStateTests.cs')) {
        $relative = 'tests/' + $file
        $text = Read-Source $relative ''
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        foreach ($node in $root.Members) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
                $node.Name.ToString() -ceq 'EtgMultiplayer') { continue }
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                $node.Identifier.ValueText -ceq 'ReflectionNativeTestEntry') { continue }
            $pieces.Add($text.Substring($node.Span.Start, $node.Span.Length))
            $spans.Add([ordered]@{control='shared-fixture';file=$relative;member=$node.GetType().Name;
                line=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                start=$node.Span.Start;length=$node.Span.Length})
        }
    }
    $pieces.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
    $relative = 'tests/ProjectileReflectionTransportTests.cs'
    foreach ($piece in (Read-Members 'shared-fixture' $relative (Read-Source $relative '') @('Peer', 'Readiness', 'FindPeerBySlot'))) {
        $pieces.Add($piece)
    }
    $pieces.Add('} }')
    Write-Generated 'ScalarStubs.cs' ($pieces -join "`n")
}

function Invoke-Recorded([string]$Name, [string]$Program, [string[]]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new()
    $start.FileName = $Program
    $start.WorkingDirectory = $Out
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.StandardOutputEncoding = [Text.Encoding]::UTF8
    $start.StandardErrorEncoding = [Text.Encoding]::UTF8
    foreach ($environmentName in @('ETGM_BIRTH_GROUP_OFF', 'ETGM_SOURCE_CLOCK_LEGACY', 'ETGM_SOURCE_CLOCK_DIAG',
        'ETGM_SOURCE_CLOCK_TRACE', 'ETGM_REPLICA_LEGACY_CLOCK', 'ETGM_REPLICA_STARVE_DIAG',
        'ETGM_REPLICA_NO_JUMP_CAP', 'ETGM_REPLICA_VISUAL_ONLY')) { $start.Environment[$environmentName] = '0' }
    foreach ($argument in $Arguments) { $start.ArgumentList.Add($argument) }
    $process = [Diagnostics.Process]::new()
    $process.StartInfo = $start
    try {
        if (-not $process.Start()) { throw "$Name did not start." }
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        $timedOut = -not $process.WaitForExit($TimeoutSeconds * 1000)
        if ($timedOut) { $process.Kill($true); $process.WaitForExit() }
        $commandExit = $process.ExitCode
        $outputPath = Join-Path $Out "$Name.stdout.log"
        $errorPath = Join-Path $Out "$Name.stderr.log"
        [IO.File]::WriteAllText($outputPath, $stdout.GetAwaiter().GetResult())
        [IO.File]::WriteAllText($errorPath, $stderr.GetAwaiter().GetResult())
    } finally { $process.Dispose() }
    $record = [pscustomobject]@{name=$Name;program=$Program;arguments=$Arguments;exitCode=$commandExit;
        timedOut=$timedOut;stdout=$outputPath;stderr=$errorPath}
    $result.commands += $record
    Write-Host "$Name exit=$commandExit timedOut=$timedOut"
    if ($timedOut) { throw "$Name timed out; not a behavioral negative control." }
    return $record
}

try {
    $result.sourceHead = & git -C $project rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve candidate HEAD.' }
    $result.baselineCommit = & git -C $project rev-parse --verify 'cc9011c7^{commit}'
    if ($LASTEXITCODE -ne 0) { throw 'Cannot resolve baseline cc9011c7.' }
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $fixture = Write-Generated 'ReflectionPauseRetirementTests.cs' (Read-Source 'tests/ReflectionPauseRetirementTests.cs' '')
    $stubs = Write-ScalarStubs
    $libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
        $path = Join-Path $Out $name
        $generated.Add($path)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $path
        $path
    })
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    foreach ($control in @('candidate', 'baseline')) {
        $revision = if ($control -eq 'baseline') { $result.baselineCommit } else { '' }
        $source = Write-ProductSlice $control $revision
        $sources = @(foreach ($file in $complete) {
            $relative = 'src/' + $file
            $spans.Add([ordered]@{control=$control;file=$relative;member='COMPLETE_FILE';line=1})
            Write-Generated "$control-$file" (Read-Source $relative $revision)
        })
        $exe = Join-Path $Out "$control.exe"
        $generated.Add($exe)
        $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
            '/main:ReflectionPauseRetirementTests', "/out:$exe", "/reference:$(Join-Path $framework 'System.dll')",
            "/reference:$(Join-Path $framework 'System.Core.dll')") + @($libraries | ForEach-Object { "/reference:$_" }) +
            @($source, $fixture, $stubs) + $sources
        $compile = Invoke-Recorded "$control-compile" (Join-Path $framework 'csc.exe') $arguments
        if ($compile.exitCode -ne 0) { throw "$control compilation failed; not a behavioral negative control." }
        $run = Invoke-Recorded "$control-test" $exe @()
        $lines = @(Get-Content -LiteralPath $run.stdout)
        $summary = @($lines | Where-Object { $_ -match '^REFLECTION_PAUSE ' })
        if ($summary.Count -ne 1) { throw "$control did not finish its fixture." }
        $match = [regex]::Match($summary[0], '^REFLECTION_PAUSE cases=(\d+) failures=(\d+) errors=(\d+) native=false$')
        if (-not $match.Success) { throw "$control has an invalid summary." }
        $outcomes = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actualCases = @($outcomes | ForEach-Object { ($_ -split ' ', 3)[1] })
        $failures = [ordered]@{}
        foreach ($line in $outcomes | Where-Object { $_ -match '^FAIL ' }) {
            $failure = [regex]::Match($line, '^FAIL ([a-z0-9-]+) \| (.+)$')
            if (-not $failure.Success) { throw "$control has an invalid failure record." }
            $failures[$failure.Groups[1].Value] = $failure.Groups[2].Value
        }
        $errors = @($outcomes | Where-Object { $_ -match '^ERROR ' })
        $expected = if ($control -eq 'baseline') { $baselineAssertions } else { [ordered]@{} }
        $result.suites += [ordered]@{control=$control;exitCode=$run.exitCode;cases=[int]$match.Groups[1].Value;
            failures=$failures;errors=$errors;expectedAssertions=$expected}
        if ([int]$match.Groups[1].Value -ne $allCases.Count -or $outcomes.Count -ne $allCases.Count -or
            @(Compare-Object ($allCases | Sort-Object) ($actualCases | Sort-Object)).Count -ne 0 -or
            [int]$match.Groups[2].Value -ne $failures.Count -or [int]$match.Groups[3].Value -ne $errors.Count) {
            throw "$control did not execute the complete case set."
        }
        if ($errors.Count -ne 0) { throw "$control runtime errors are not behavioral negative controls." }
        $expectedExit = if ($expected.Count) { 1 } else { 0 }
        if ($run.exitCode -ne $expectedExit -or $failures.Count -ne $expected.Count) {
            throw "$control did not produce the expected behavioral result."
        }
        foreach ($name in $expected.Keys) {
            if ($failures[$name] -cne $expected[$name]) { throw "$control failed at the wrong assertion: $name" }
        }
    }
    $result.status = 'PASS_OFFLINE_CANDIDATE_AND_BASELINE_NEGATIVE'
    $exitCode = 0
} catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
} finally {
    $canWriteResult = $false
    try {
        if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($Out)) -ine $tempRoot) {
            throw 'Cleanup is outside the owned TEMP child.'
        }
        Assert-PlainAncestors $Out
        $outputItem = Get-Item -LiteralPath $Out -Force
        if (-not $outputItem.PSIsContainer -or
            (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
            throw 'Output ownership changed.'
        }
        $canWriteResult = $true
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $candidateProcess = $_
            $usesOutput = $candidateProcess.ExecutablePath -and
                $candidateProcess.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
            if (-not $usesOutput -and $candidateProcess.CommandLine) {
                foreach ($path in $generated) {
                    if ($candidateProcess.CommandLine.IndexOf($path, [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                        $usesOutput = $true
                        break
                    }
                }
            }
            $candidateProcess.ProcessId -ne $PID -and $usesOutput
        })
        if ($live.Count -ne 0) { throw 'Generated output still has a live consumer.' }
        $removable = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            $resolved = [IO.Path]::GetFullPath($path)
            if ([IO.Path]::GetDirectoryName($resolved) -ine $Out) { throw 'Cleanup path escapes owned output.' }
            if (-not (Test-Path -LiteralPath $resolved)) { continue }
            $item = Get-Item -LiteralPath $resolved -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
                (Get-Acl -LiteralPath $resolved).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $outputOwner) {
                throw 'Generated file type or ownership changed.'
            }
            $removable.Add($resolved)
        }
        foreach ($path in $removable) { Remove-Item -LiteralPath $path }
        $result.cleanup = 'REMOVED_GENERATED_SOURCES_EXECUTABLES_AND_LIBRARY_COPIES; RETAINED_LOGS_SPANS_RESULT'
    } catch {
        $result.cleanup = 'BLOCKED: ' + $_.Exception.Message
        $exitCode = 1
    }
    if ($canWriteResult) {
        try {
            foreach ($name in @('spans.json', 'result.json')) {
                if (Test-Path -LiteralPath (Join-Path $Out $name)) { throw 'Evidence path unexpectedly exists.' }
            }
            $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
            $result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
        } catch { $result.evidenceWrite = 'BLOCKED: ' + $_.Exception.Message; $exitCode = 1 }
    } else { $result.evidenceWrite = 'BLOCKED: output ownership could not be verified.'; $exitCode = 1 }
    $result | ConvertTo-Json -Depth 8
}
exit $exitCode
