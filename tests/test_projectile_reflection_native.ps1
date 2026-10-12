param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [switch]$ReviewRetirement
)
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
$world = Join-Path $Source 'EtgMultiplayerProjectiles.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionNativeTests.cs'
$callerFixture = Join-Path $PSScriptRoot 'ProjectileReflectionCallerTests.cs'
$reviewFixture = Join-Path $PSScriptRoot 'ProjectileReflectionRetirementReviewTests.cs'
$agunimFixture = Join-Path $PSScriptRoot 'ProjectileReflectionAgunimStateTests.cs'
$quarantineFixture = Join-Path $PSScriptRoot 'ProjectileReflectionQuarantineTests.cs'
$replicaFixture = Join-Path $PSScriptRoot 'ProjectileReflectionReplicaTests.cs'
$leaseFixture = Join-Path $PSScriptRoot 'ProjectileReflectionLeaseDiscoveryTests.cs'
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Join-Path $parser "$name.dll"
})
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$manifest = @(foreach ($path in $complete + @($world, $fixture, $callerFixture, $reviewFixture, $agunimFixture, $quarantineFixture, $replicaFixture, $leaseFixture, $PSCommandPath, $pruneRecorder, $csc) + $libraries + $parsers) {
    $item = Get-Item -LiteralPath $path
    [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    retirementProposalReview=[bool]$ReviewRetirement
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    harmonyExecution=$false;pluginHookExecution=$false
    compilation='Seventeen complete product files and verbatim projectile registration, world snapshots, replica update, actor lookup, hook and cleanup members'
    boundary='CLR reflection-body/caller-body/Unity/Agunim-scalar/actor-table fixtures; actual Harmony installers, caller scopes, codecs, authenticated handshake/delivery, lease lookup, snapshot publication/application, scalar access and world lifecycle; resource discovery, materialization, peer identities and the physical/world-envelope boundary are explicit stand-ins'
    inputBinding='Direct original inputs with before/after SHA256; only extracted members and executable generated'
    checks=0;failures=@();invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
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
        'MsgProjectileSnapshot', 'ProjectileSnapshotInterval')) { Append-Member $name 'field' }
    foreach ($name in @('InstallProjectileHooks', 'NetworkProjectileUpdate', 'NetworkProjectileReused',
        'RegisterHostProjectile', 'WatchProjectile', 'OnNetworkProjectileDestroyed', 'RemoveHostProjectile',
        'ReadHostProjectile', 'ClearProjectileState', 'TryFindEnemyActor', 'BroadcastProjectileChunk',
        'IsProjectileSampleNewer', 'HandleProjectileSnapshot', 'ApplyProjectileVisual',
        'TickProjectileSync', 'HandleProjectileRemove', 'DestroyRemoteProjectile')) { Append-Member $name 'method' }
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ReflectionNativeProductMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $exe = Join-Path $Out 'projectile-reflection-native.exe'
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe', "/out:$exe") +
        @($libraries | ForEach-Object { "/r:$_" }) + $complete + @($generatedPath, $fixture, $callerFixture, $reviewFixture, $agunimFixture, $quarantineFixture, $replicaFixture, $leaseFixture)
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    $testArguments = @($core)
    if ($ReviewRetirement) { $testArguments += 'retirement-review' }
    & $exe @testArguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_NATIVE_CHECKS=(\d+) FAIL=(\d+) HARMONY=1 UNITY=0 NATIVE_REFLECTION=0 NETWORK=0$')
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous native-hook fixture summary.' }
    $result.harmonyExecution = $true
    $result.pluginHookExecution = $true
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.path)"
        }
    }
    if ((Get-FileHash -LiteralPath $generatedPath).Hash -ne $result.generatedSha256) {
        throw 'Generated product members changed during test.'
    }
    if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or $result.testExit -notin @(0, 1) -or
        ([bool]$ExpectFailure -ne ($failed -gt 0))) { throw "Unexpected native-hook fixture outcome: $Out\test.log" }
    if ($ReviewRetirement -and $ExpectFailure) {
        $expected = @('review-require-registered-host-stopped',
            'review-require-retired-endpoint-gate-stays-closed',
            'review-require-retired-object-cannot-register-again',
            'review-require-client-execution-waits-for-grant')
        $actual = @($result.failures | ForEach-Object {
            if ($_ -notmatch '^FAIL ([^:]+):') { throw "Malformed review failure: $_" }
            $Matches[1]
        })
        if ($actual.Count -ne $expected.Count -or
            @(Compare-Object -ReferenceObject $expected -DifferenceObject $actual).Count -ne 0) {
            throw 'Retirement review did not reproduce exactly its four expected counterexamples.'
        }
    }
    $result.status = if ($failed -eq 0) { 'PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY' }
        elseif ($ReviewRetirement) { 'FAIL_PROPOSED_RETIREMENT_SEQUENCE' }
        else { 'FAIL_ACTUAL_PRODUCT_PATH' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $outcome = if ($result.status -ceq 'PASS_OFFLINE_NATIVE_HOOKS_NOT_UNITY') { 'PASS' } else { 'FAIL' }
    $null = Complete-PruneOutputRun -Run $pruneRun -Outcome $outcome
}
$result | ConvertTo-Json -Depth 8
