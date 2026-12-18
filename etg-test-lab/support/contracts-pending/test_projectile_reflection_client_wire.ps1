param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [string]$GameDirectory = (Split-Path -Parent ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))))
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$projection = Join-Path $PSScriptRoot '../../offline/Networking/ReflectionWorldProjection.ps1'
. $projection
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith([IO.Path]::GetFullPath($env:TEMP).TrimEnd('\') + [IO.Path]::DirectorySeparatorChar,
    [StringComparison]::OrdinalIgnoreCase)) { throw 'Test output must stay within the workspace.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }

# Scratch is an exclusive GUID directory under the workspace root. Every
# generated artifact -- the extracted world members, the executable, the
# compiler and runtime logs -- is born and dies inside it, so a run never needs
# the shared local/ prune entry and never accumulates build residue there. The
# workspace only receives the lightweight identity/result receipt.
$tempRoot = [IO.Path]::GetFullPath($env:TEMP)
$workspace = [IO.Path]::GetFullPath($project)
$work = Join-Path $tempRoot ('etg-reflection-wire-' + [Guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $work) { throw "Scratch name collision: $work" }

# A scratch path that runs through a reparse point would silently redirect the
# generated artifacts and the deletion, so the whole chain is verified first.
function Assert-NoReparse([string]$Path) {
    $current = Get-Item -LiteralPath ([IO.Path]::GetFullPath($Path)) -Force
    while ($null -ne $current) {
        if (($current.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
            throw "Reparse point on the scratch chain: $($current.FullName)"
        }
        $parent = [IO.Directory]::GetParent($current.FullName)
        if ($null -eq $parent) { break }
        $current = Get-Item -LiteralPath $parent.FullName -Force
    }
}
$scratch = [ordered]@{path=$work;created=$false;produced=@();removed=$false;residueBytes=0}
$pruneOutcome = 'CANCELLED'
try {
    Assert-NoReparse $tempRoot
    Assert-NoReparse $workspace
    $null = New-Item -ItemType Directory -Path $work
    $scratch.created = $true
    Assert-NoReparse $work
    $complete = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
        'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs',
        'EtgMultiplayerProjectileReflectionHandoff.cs',
        'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
        'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionDelivery.cs',
        'EtgMultiplayerProjectileReflectionMessages.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
        'EtgMultiplayerProjectileReflectionTransport.cs',
        'EtgMultiplayerProjectileDescriptorWire.cs')) { Join-Path $Source $name })
    $members = @(foreach ($name in @('EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs',
        'EtgMultiplayerProjectiles.cs', 'EtgMultiplayerSession.cs')) { Join-Path $Source $name })
    $rangeName = 'EtgMultiplayerPacketValidation.cs'
    $rangePath = Join-Path $Source $rangeName
    $ranged = Test-Path -LiteralPath $rangePath -PathType Leaf
    if ($ranged) {
        $members += $rangePath
        $members += @(Get-ReflectionPacketSourceFiles $Source)
        if (Test-Path (Join-Path $Source 'Networking/EtgMultiplayerPacketSlice.cs')) { $complete += (Join-Path $Source 'Networking/EtgMultiplayerPacketSlice.cs') }
        $complete += (Join-Path $Source 'Networking/EtgMultiplayerStateCoalesce.cs'), (Join-Path $PSScriptRoot '../ReflectionWorldRangeFixture.cs')
    }
    $fixture = Join-Path $PSScriptRoot '../ProjectileReflectionTransportTests.cs'
    $wireFixture = Join-Path $PSScriptRoot '../ProjectileReflectionClientArbitrationWireTests.cs'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $parser = $PSHOME
    $parsers = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        Join-Path $parser "$name.dll"
    })
    $manifest = @(foreach ($path in $complete + $members +
        @($fixture, $wireFixture, $projection, (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1'), (Join-Path $project 'tools/test_input_index.ps1'), $PSCommandPath, $csc) + $parsers) {
        $item = Get-Item -LiteralPath $path
        [ordered]@{path=$item.FullName;bytes=$item.Length;sha256=(Get-FileHash -LiteralPath $path).Hash}
    })
    $manifest | ConvertTo-Json -Depth 5 |
        Set-Content -LiteralPath (Join-Path $work 'inputs.json') -Encoding utf8NoBOM
    $result = [ordered]@{
        status='INCOMPLETE';source=$Source;out=$Out;expectedFailure=[bool]$ExpectFailure
        nativeUnityExecution=$false;nativeReflectionExecution=$false;networkExecution=$false
        parentDispatcherExecution=$false;worldEnvelopeExecution=$false;transportAdapterExecution=$false
        compilation='Complete reflection product files and projected World envelope/game-send members, including the actual range gate when present'
        boundary='Unity clock, Peer/identity tables, recovery predicates and the physical sender are explicit fixtures. The client Request, the host arbitration handler, the delivery channel and the 0xC1 envelope are the real product paths. The native ReflectBullet body, the authenticated remote transport and four real ends are NOT executed.'
        inputBinding='Direct original inputs with before/after SHA256; only extracted members and the executable are generated'
        scratchMode='exclusive GUID directory under the workspace root, removed in finally; the workspace keeps only this receipt'
        checks=0;failures=@();invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path}
        scratch=$scratch
    }
    try {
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
        function Append-Member([string]$file, [string]$name, [string]$kind = 'method', $node = $null) {
            if ($null -eq $node) { $node = Find-Member $file $name $kind }
            $inputFile = $parsed[$file]
            $spans.Add([ordered]@{source=$inputFile.path;sha256=(Get-FileHash -LiteralPath $inputFile.path).Hash
                member=$name;kind=$kind;start=$node.Span.Start;length=$node.Span.Length
                sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line+1;generatedStart=$generated.Length})
            $null = $generated.Append($inputFile.text.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
        }
        $roots = @{}
        foreach ($name in $parsed.Keys) { $roots[$name] = $parsed[$name].root }
        foreach ($member in (Get-ReflectionWorldProjection $roots)) {
            Append-Member $member.File $member.Node.Identifier.ValueText -Node $member.Node
        }
        if ($ranged) {
            $null = $generated.Append((Get-ReflectionPacketShapeProjection $roots)).Append("`n")
        }
        foreach ($name in @('MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
            Append-Member 'EtgMultiplayerMod.cs' $name 'field'
        }
        Append-Member 'EtgMultiplayerSession.cs' 'PeerTimeout' 'field'
        $null = $generated.Append("} }`n")
        $generatedPath = Join-Path $work 'ReflectionClientWireWorldMembers.cs'
        [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
        $spans | ConvertTo-Json -Depth 5 |
            Set-Content -LiteralPath (Join-Path $work 'spans.json') -Encoding utf8NoBOM
        $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
        $exe = Join-Path $work 'projectile-reflection-client-wire.exe'
        $core = Join-Path $GameDirectory 'BepInEx/core'
        $arguments = @('/nologo', '/utf8output', '/warn:0', '/langversion:5', '/target:exe',
            '/main:EtgMultiplayer.ReflectionClientArbitrationWireTestEntry', "/out:$exe",
            "/r:$(Join-Path $core '0Harmony.dll')",
            "/r:$(Join-Path $core 'MonoMod.RuntimeDetour.dll')",
            "/r:$(Join-Path $core 'MonoMod.Utils.dll')",
            "/r:$(Join-Path $core 'Mono.Cecil.dll')") +
            $complete + @($generatedPath, $fixture, $wireFixture)
        $result.compileCommand = @($csc) + $arguments
        & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $work 'compile.log') -Encoding utf8NoBOM
        $result.compilerExit = $LASTEXITCODE
        if ($result.compilerExit -ne 0) { throw "Compile failed: $work\compile.log" }
        & $exe $core 2>&1 |
            Set-Content -LiteralPath (Join-Path $work 'test.log') -Encoding utf8NoBOM
        $result.testExit = $LASTEXITCODE
        $lines = @(Get-Content -LiteralPath (Join-Path $work 'test.log'))
        $result.failures = @($lines | Where-Object { $_ -like 'FAIL *' })
        $summary = @($lines | Select-String '^REFLECTION_CLIENT_ARBITRATION_WIRE_CHECKS=(\d+) FAIL=(\d+)$')
        if ($summary.Count -ne 1) { throw 'Missing or ambiguous client arbitration wire summary.' }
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
            ([bool]$ExpectFailure -ne ($failed -gt 0))) { throw "Unexpected client wire outcome: $work\test.log" }
        $result.worldEnvelopeExecution = $true
        $result.transportAdapterExecution = $true
        $result.status = if ($failed -gt 0) { 'FAIL_ACTUAL_PRODUCT_PATH' } else { 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_NATIVE' }
    }
    catch {
        $result.status = 'FAIL_EXECUTION_OR_VALIDATION'
        $result.error = $_.Exception.Message
        throw
    }
    finally {
        # Lightweight evidence only, copied before the scratch disappears.
        if (-not (Test-Path -LiteralPath $Out)) { $null = New-Item -ItemType Directory -Path $Out }
        if ($null -ne $manifest) {
            $manifest | ConvertTo-Json -Depth 5 |
                Set-Content -LiteralPath (Join-Path $Out 'identity.json') -Encoding utf8NoBOM
        }
        if ($result.status -cne 'PASS_OFFLINE_CLIENT_ARBITRATION_NOT_NATIVE') {
            foreach ($name in @('compile.log', 'test.log')) {
                $log = Join-Path $work $name
                if (Test-Path -LiteralPath $log) { Copy-Item -LiteralPath $log -Destination (Join-Path $Out $name) }
            }
        }
        $result | ConvertTo-Json -Depth 8 |
            Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
    $result | ConvertTo-Json -Depth 8
}
finally {
    # Every produced file is hashed and unlocked first: a held handle would make
    # the removal a silent partial delete, which must never be recorded as clean.
    if ($scratch.created -and (Test-Path -LiteralPath $work)) {
        $produced = @()
        foreach ($item in (Get-ChildItem -LiteralPath $work -Recurse -File)) {
            $locked = $false
            try {
                $stream = [IO.File]::Open($item.FullName, [IO.FileMode]::Open, [IO.FileAccess]::Read,
                    [IO.FileShare]::None)
                $stream.Dispose()
            }
            catch { $locked = $true }
            $produced += [ordered]@{path=$item.Name;bytes=$item.Length
                sha256=(Get-FileHash -LiteralPath $item.FullName).Hash;locked=$locked}
        }
        $scratch.produced = $produced
        $result.scratchLocked = @($produced | Where-Object { $_.locked }).Count
        if ($result.scratchLocked -eq 0) { Remove-Item -LiteralPath $work -Recurse -Force }
        $scratch.removed = -not (Test-Path -LiteralPath $work)
        if (-not $scratch.removed) {
            $scratch.residueBytes = (Get-ChildItem -LiteralPath $work -Recurse -File |
                Measure-Object Length -Sum).Sum
        }
        $result | ConvertTo-Json -Depth 8 |
            Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    }
}
