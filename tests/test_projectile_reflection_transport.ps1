param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure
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
    'ReflectionTransportWorldMembers.cs', 'projectile-reflection-transport.exe')
$complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerProjectileReflectionHandoff.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionDelivery.cs',
    'EtgMultiplayerProjectileReflectionMessages.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs')) { Join-Path $Source $name })
$members = @(foreach ($name in @('EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerProjectiles.cs', 'EtgMultiplayerSession.cs')) { Join-Path $Source $name })
$fixture = Join-Path $PSScriptRoot 'ProjectileReflectionTransportTests.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Join-Path $parser "$name.dll"
})
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
    parentDispatcherExecution=$false;worldEnvelopeExecution=$false;transportAdapterExecution=$false
    compilation='Twelve complete product files plus seven verbatim World envelope/game-send methods and four constants'
    boundary='Unity clock, Peer/identity tables, recovery predicates, replica publication/application, lease lookup business callbacks and physical sender are explicit fixtures; parent dispatchers have AST wiring checks, not runtime execution'
    inputBinding='Direct original inputs with before/after SHA256; no source or library copies'
    checks=0;wiringChecks=0;failures=@();invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
try {
    $manifest = @(foreach ($path in $complete + $members + @($fixture, $PSCommandPath, $pruneRecorder, $csc) + $parsers) {
        $item = Get-Item -LiteralPath $path
        [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
    })
    $manifest | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
    foreach ($path in $parsers) { Add-Type -Path $path }
    $parsed = @{}
    foreach ($path in $members) {
        $text = [IO.File]::ReadAllText($path)
        $parsed[[IO.Path]::GetFileName($path)] = @{
            path=$path;text=$text;root=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        }
    }
    function Find-Member([string]$file, [string]$name, [string]$kind = 'method') {
        $nodes = @($parsed[$file].root.DescendantNodes() | Where-Object {
            $candidate = $_
            if ($candidate.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
            if ($kind -eq 'method') {
                $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $candidate.Identifier.ValueText -eq $name
            } else {
                $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $candidate.Declaration.Variables.Identifier.ValueText -contains $name
            }
        })
        if ($nodes.Count -ne 1) { throw "Expected one member: $file $name ($($nodes.Count))" }
        return $nodes[0]
    }
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    $spans = [Collections.Generic.List[object]]::new()
    function Append-Member([string]$file, [string]$name, [string]$kind = 'method') {
        $node = Find-Member $file $name $kind
        $inputFile = $parsed[$file]
        $spans.Add([ordered]@{source=$inputFile.path;sha256=(Get-FileHash -LiteralPath $inputFile.path).Hash
            member=$name;kind=$kind;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1;generatedStart=$generated.Length})
        $null = $generated.Append($inputFile.text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    foreach ($name in @('WrapWithScope', 'WrapWorldPacket', 'TrySendWorldPacketToPeer', 'HandleWorldEnvelope')) {
        Append-Member 'EtgMultiplayerWorld.cs' $name
    }
    foreach ($name in @('TrySendTo', 'InnerTypeOf', 'ChannelIdOf')) {
        Append-Member 'EtgMultiplayerMod.cs' $name
    }
    foreach ($name in @('MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
        Append-Member 'EtgMultiplayerMod.cs' $name 'field'
    }
    Append-Member 'EtgMultiplayerSession.cs' 'PeerTimeout' 'field'
    $null = $generated.Append("} }`n")
    $generatedPath = Join-Path $Out 'ReflectionTransportWorldMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $wiring = [Collections.Generic.List[object]]::new()
    function Has-MessageReference($node) {
        return @($node.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and
            $_.Expression.ToString() -eq 'ProjectileReflectionTransportWire' -and $_.Name.Identifier.ValueText -eq 'Message'
        }).Count -gt 0
    }
    function Assert-Call([string]$file, [string]$method, [string]$call, [bool]$messageCondition) {
        $node = Find-Member $file $method
        $calls = @($node.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -eq $call
        })
        if ($calls.Count -ne 1) { throw "Expected one wiring call: $file $method -> $call" }
        if ($messageCondition) {
            $conditions = @($calls[0].Ancestors() | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and (Has-MessageReference $_.Condition)
            })
            if ($conditions.Count -ne 1) { throw "Missing reflection message condition: $method" }
        }
        $wiring.Add([ordered]@{file=$parsed[$file].path;method=$method;call=$call
            sourceLine=$calls[0].GetLocation().GetLineSpan().StartLinePosition.Line+1
            verification='AST call-site only; parent method not executed by this fixture'})
    }
    Assert-Call 'EtgMultiplayerMod.cs' 'Update' 'TickProjectileReflectionTransport' $false
    Assert-Call 'EtgMultiplayerMod.cs' 'HandleWorldPacket' 'HandleProjectileReflectionTransport' $true
    Assert-Call 'EtgMultiplayerWorld.cs' 'HandleClientWorldPacket' 'HandleProjectileReflectionTransport' $true
    Assert-Call 'EtgMultiplayerProjectiles.cs' 'ClearProjectileState' 'ClearProjectileReflectionTransport' $false
    Assert-Call 'EtgMultiplayerMod.cs' 'IsCompletePacket' 'ProjectileReflectionTransportWire.Validate' $false
    foreach ($entry in @(@('EtgMultiplayerWorld.cs', 'IsWorldPayload'), @('EtgMultiplayerMod.cs', 'IsBudgetExemptDatagram'))) {
        $node = Find-Member $entry[0] $entry[1]
        if (-not (Has-MessageReference $node)) { throw "Missing packet classification: $($entry[1])" }
        $wiring.Add([ordered]@{file=$parsed[$entry[0]].path;method=$entry[1]
            verification='AST message classification only; classification method not executed'})
    }
    $wiring | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'wiring.json') -Encoding utf8NoBOM
    $result.wiringChecks = $wiring.Count
    $exe = Join-Path $Out 'projectile-reflection-transport.exe'
    $arguments = @('/nologo', '/utf8output', '/warn:0', '/langversion:5', '/target:exe', "/out:$exe") +
        $complete + @($generatedPath, $fixture)
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_TRANSPORT_CHECKS=(\d+) FAIL=(\d+) WORLD_ENVELOPE=1 PARENT_DISPATCH=0 UNITY=0 NETWORK=0 NATIVE_REFLECTION=0$')
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous reflection transport summary.' }
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) { throw "Input changed during test: $($item.path)" }
    }
    if ((Get-FileHash -LiteralPath $generatedPath).Hash -ne $result.generatedSha256) {
        throw 'Generated World members changed during test.'
    }
    if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or $result.testExit -notin @(0, 1) -or
        ([bool]$ExpectFailure -ne ($failed -gt 0))) { throw "Unexpected reflection transport outcome: $Out\test.log" }
    $result.worldEnvelopeExecution = $true
    $result.transportAdapterExecution = $true
    $result.status = if ($failed -gt 0) { 'FAIL_ACTUAL_PRODUCT_PATH' } else { 'PASS_OFFLINE_WORLD_TRANSPORT_NOT_NATIVE' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $outcome = if ($result.status -ceq 'PASS_OFFLINE_WORLD_TRANSPORT_NOT_NATIVE') { 'PASS' } else { 'FAIL' }
    $null = Complete-PruneOutputRun -Run $pruneRun -Outcome $outcome
}
$result | ConvertTo-Json -Depth 8
