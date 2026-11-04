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
$null = New-Item -ItemType Directory -Path $Out
$names = @('EtgMultiplayerProjectiles.cs', 'EtgMultiplayerProjectileDescriptorWire.cs')
$reflectionTypes = @()
if (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerProjectileReflectionReplicaState.cs')) {
    $reflectionTypes = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerProjectileReflectionHandoff.cs', 'EtgMultiplayerProjectileReflectionObservation.cs',
        'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
        'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs')) {
        Join-Path $Source $name
    })
}
# #248 F13 (a2)：抽取成员现在引用源时钟/出生组类型；产品源文件自带实现，不在 fixture 复制。
$supportTypes = @(foreach ($name in @('EtgMultiplayerProjectileMotion.cs',
    'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerBirthGroupPolicy.cs')) { Join-Path $Source $name })
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$inputs += $reflectionTypes + $supportTypes + @($PSCommandPath, (Join-Path $PSScriptRoot 'ProjectileReflectionAuthorityTests.cs'))
$manifest = @(foreach ($path in $inputs) {
    [ordered]@{source=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
    nativeUnityExecution=$false;nativeReflectionExecution=$false;harmonyExecution=$false
    extraction='Complete verbatim product members with Roslyn source spans; not the complete plugin'
    inputBinding='Original inputs with before/after SHA256; no duplicate source snapshots'
    unity='Explicit clocks, transforms, rigidbodies, sprites and post-reflection state fixtures'
    authority='No reflection request, acceptance, rejection, native callbacks or network serialization'
    hostPublication='Actual host tick and ReadHostProjectile; BroadcastProjectileChunk is an observation boundary'
    checks=0;failures=@()
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
}
try {
    $parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    $toolInputs = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        $path = Join-Path $parser "$name.dll"
        Add-Type -Path $path
        [ordered]@{path=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
    })
    $roots = @{}
    foreach ($name in $names) {
        $roots[$name] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText((Join-Path $Source $name))).GetRoot()
    }
    $generated = [Text.StringBuilder]::new()
    $spans = [Collections.Generic.List[object]]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n")
    $null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    function Append-Member([string]$File, [string]$Name, [string]$Kind, [string]$Parent) {
        $found = @($roots[$File].DescendantNodes() | Where-Object {
            $candidate = $_
            if ($candidate.Parent.Identifier.ValueText -ne $Parent) { return $false }
            switch ($Kind) {
                'method' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                    $candidate.Identifier.ValueText -eq $Name }
                'field' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $candidate.Declaration.Variables.Identifier.ValueText -contains $Name }
                'class' { $candidate -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
                    $candidate.Identifier.ValueText -eq $Name }
                default { throw "Unknown member kind: $Kind" }
            }
        })
        if ($found.Count -ne 1) { throw "Expected one member: $File $Kind $Name (found $($found.Count))" }
        $node = $found[0]
        $path = Join-Path $Source $File
        $text = [IO.File]::ReadAllText($path).Substring($node.Span.Start, $node.Span.Length)
        $spans.Add([ordered]@{
            source=(Join-Path $Source $File);sha256=(Get-FileHash -LiteralPath $path).Hash
            member=$Name;kind=$Kind;start=$node.Span.Start;length=$node.Span.Length
            sourceLine=($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
            generatedStart=$generated.Length
        })
        $null = $generated.Append($text).Append("`n")
    }
    $file = 'EtgMultiplayerProjectiles.cs'
    Append-Member $file 'NetworkProjectile' 'class' 'EtgMultiplayerPlugin'
    foreach ($name in @('ProjectileSnapshotInterval', 'TrapOwnerFamily', 'hostProjectiles',
        'remoteProjectiles', 'hostProjectileIds', 'remoteProjectileIds', 'pendingProjectiles',
        'scratchRemovedProjectiles', 'scratchLiveProjectiles', 'projectileSendTimer', 'projectileTrailStoppingField')) {
        Append-Member $file $name 'field' 'EtgMultiplayerPlugin'
    }
    foreach ($name in @('NetworkProjectileUpdate', 'ReadHostProjectile', 'TickProjectileSync',
        'ApplyProjectileVisual', 'IsTrapOwner')) {
        Append-Member $file $name 'method' 'EtgMultiplayerPlugin'
    }
    $null = $generated.Append("}`n")
    $policy = @($roots['EtgMultiplayerProjectileDescriptorWire.cs'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'PendingProjectilePolicy'
    })
    if ($policy.Count -ne 1) { throw 'Expected one PendingProjectilePolicy.' }
    $node = $policy[0]
    $path = Join-Path $Source 'EtgMultiplayerProjectileDescriptorWire.cs'
    $spans.Add([ordered]@{
        source=(Join-Path $Source 'EtgMultiplayerProjectileDescriptorWire.cs')
        sha256=(Get-FileHash -LiteralPath $path).Hash;member='PendingProjectilePolicy';kind='class'
        start=$node.Span.Start;length=$node.Span.Length
        sourceLine=($node.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
        generatedStart=$generated.Length
    })
    $null = $generated.Append([IO.File]::ReadAllText($path).Substring(
        $node.Span.Start, $node.Span.Length)).Append("`n}`n")
    $generatedPath = Join-Path $Out 'ReflectionAuthorityProductMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $toolInputs += [ordered]@{path=$csc;sha256=(Get-FileHash -LiteralPath $csc).Hash}
    $result.toolInputs = $toolInputs
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $exe = Join-Path $Out 'projectile-reflection-authority.exe'
    $arguments = @('/nologo', '/warn:0', '/langversion:5', '/target:exe', "/out:$exe",
        $generatedPath, (Join-Path $PSScriptRoot 'ProjectileReflectionAuthorityTests.cs')) + $reflectionTypes + $supportTypes
    if ($reflectionTypes.Count) { $arguments += '/define:REFLECTION_REPLICA_STATE' }
    & $csc @arguments 2>&1 |
        Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    & $exe 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
    $summary = @($lines | Select-String '^REFLECTION_AUTHORITY_CHECKS=(\d+) FAIL=(\d+) UNITY=0 NATIVE_REFLECTION=0 HARMONY=0$')
    if ($summary.Count -ne 1) { throw 'Missing or ambiguous reflection test summary.' }
    $result.checks = [int]$summary[0].Matches[0].Groups[1].Value
    $failed = [int]$summary[0].Matches[0].Groups[2].Value
    foreach ($item in $manifest) {
        if ((Get-FileHash -LiteralPath $item.source).Hash -ne $item.sha256) {
            throw "Input changed during test: $($item.source)"
        }
    }
    foreach ($item in $toolInputs) {
        if ((Get-FileHash -LiteralPath $item.path).Hash -ne $item.sha256) {
            throw "Tool changed during test: $($item.path)"
        }
    }
    if ($result.checks -lt 1 -or $failed -ne $result.failures.Count -or
        ($result.testExit -eq 0) -ne ($failed -eq 0) -or
        ($result.testExit -notin @(0, 1)) -or
        ([bool]$ExpectFailure -ne ($failed -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = if ($failed -gt 0) { 'FAIL_ACTUAL_PRODUCT_PATH' } else { 'PASS_OFFLINE_MEMBERS_NOT_NATIVE' }
}
catch {
    $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
    $result.error = $_.Exception.Message
    throw
}
finally {
    $result | ConvertTo-Json -Depth 8 |
        Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
$result | ConvertTo-Json -Depth 8
