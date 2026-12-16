#requires -Version 7.0
# Offline acceptance entry for the g165 packet observation.
#
# It compiles the twelve complete product source files (the same set the
# reflection transport suite already compiles), seven verbatim World/Mod members of
# the product's real envelope dispatch, the verbatim extracted observer members from
# tests/RealPlayProjectilePacketObservation.cs and the labelled stand-in fixture
# tests/ProjectileCasePacketObservationTests.cs.  The real Harmony library installs
# the real prefix/finalizer/postfix pairs on the real observed members, and the
# fixture drives real C1 datagrams through the real envelope handler, the real
# reflection transport handler, the real delivery channel and the real message codec.
#
# No Unity frame, no game process, no native execution and no network happen here;
# the stand-ins are named in the fixture header and in the result boundary.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('all')][string]$Case = 'all',
    [string]$GameDirectory = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot))
)
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName, [switch]$Optional) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($Optional -and $hits.Count -eq 0) { return }
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$projection = Join-Path $PSScriptRoot 'ReflectionWorldProjection.ps1'
. $projection
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = (Join-Path $project 'build') + [IO.Path]::DirectorySeparatorChar
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Output must be a fresh build child.'
}
if (Test-Path -LiteralPath $Out) { throw 'Output already exists.' }
$ancestor = [IO.DirectoryInfo]::new($Out)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Reparse output ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$scratch = Join-Path $Out 'scratch'
$null = New-Item -ItemType Directory -Path $scratch

function Test-NoReparseChain([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    while ($null -ne $item) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { return $false }
        if ($item -is [IO.DirectoryInfo]) { $item = $item.Parent } else { $item = $item.Directory }
    }
    return $true
}
function Get-DirectFileBytes([string]$Root) {
    if (-not (Test-Path -LiteralPath $Root)) { return [long]0 }
    return [long]((Get-ChildItem -LiteralPath $Root -File -Force | Measure-Object Length -Sum).Sum)
}

$product = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerTransportPolicy.cs', 'EtgMultiplayerProjectileReflectionHandoff.cs',
    'EtgMultiplayerProjectileReflectionState.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionDelivery.cs',
    'EtgMultiplayerProjectileReflectionMessages.cs', 'EtgMultiplayerProjectileReflectionTransportWire.cs',
    'EtgMultiplayerProjectileReflectionTransport.cs')) { Resolve-EtgmSrc $project $name })
$memberFiles = @(foreach ($name in @('EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerProjectiles.cs', 'EtgMultiplayerSession.cs')) { Resolve-EtgmSrc $project $name })
$rangeName = 'EtgMultiplayerPacketValidation.cs'
$rangePath = Resolve-EtgmSrc $project $rangeName -Optional
$ranged = $rangePath -and (Test-Path -LiteralPath $rangePath -PathType Leaf)
if ($ranged) {
    $memberFiles += $rangePath
    $packetTypes = @(Get-PacketDomainMap | Select-Object -ExpandProperty TypeName -Unique)
    $memberFiles += @(foreach ($type in ($packetTypes + 'EtgMultiplayerPlugin+PacketInput')) {
        $path = Resolve-EtgmSrc $project ('EtgMultiplayer' + ($type -split '\+')[-1] + '.cs') -Optional
        if ($path -and (Test-Path -LiteralPath $path -PathType Leaf)) { $path }
    })
    $slicePath = Resolve-EtgmSrc $project 'EtgMultiplayerPacketSlice.cs' -Optional
    if ($slicePath -and (Test-Path $slicePath)) { $product += $slicePath }
    $product += (Resolve-EtgmSrc $project 'EtgMultiplayerStateCoalesce.cs'), (Join-Path $PSScriptRoot 'ReflectionWorldRangeFixture.cs')
}
$observer = Join-Path $PSScriptRoot 'RealPlayProjectilePacketObservation.cs'
$fixture = Join-Path $PSScriptRoot 'ProjectileCasePacketObservationTests.cs'
$probeHost = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$caseHost = Join-Path $PSScriptRoot 'RealPlayProjectileCases.cs'
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$core = Join-Path $GameDirectory 'BepInEx/core'
$parserRoot = $PSHOME
$parsers = @(foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Join-Path $parserRoot $name
})
$libraries = @(foreach ($name in @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll')) {
    Join-Path $core $name
})
foreach ($path in @($csc, $observer, $fixture, $probeHost, $caseHost) + $product + $memberFiles + $parsers + $libraries) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required offline input is missing: $path"
    }
}

# Real host wiring, read by syntax tree: a text search cannot tell the real call from
# a comment or a same-named member somewhere else.
function Get-TypeMethod([Microsoft.CodeAnalysis.SyntaxNode]$Root, [string]$Type, [string]$Name) {
    return @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $Name -and $_.Parent.Identifier.ValueText -ceq $Type
    })
}
function Get-IdentifierCalls([Microsoft.CodeAnalysis.SyntaxNode]$Root, [string]$Name) {
    return @($Root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Expression.Identifier.ValueText -ceq $Name
    })
}
function Get-EnclosingMethodName([Microsoft.CodeAnalysis.SyntaxNode]$Node) {
    $owners = @($Node.Ancestors() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
    })
    if ($owners.Count -lt 1) { return $null }
    return $owners[0].Identifier.ValueText
}
function Test-HostWiring([string]$ProbeHostPath, [string]$CaseHostPath, [string]$ObserverPath,
    [string[]]$ProductPaths) {
    $probeRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($ProbeHostPath)).GetRoot()
    $caseRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($CaseHostPath)).GetRoot()
    $observerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
        [IO.File]::ReadAllText($ObserverPath)).GetRoot()
    $install = Get-IdentifierCalls $probeRoot 'InstallProjectilePacketObservation'
    if ($install.Count -ne 1 -or (Get-EnclosingMethodName $install[0]) -cne 'Awake') {
        throw 'The probe host must install the packet observer exactly once, from Awake.'
    }
    $write = Get-IdentifierCalls $probeRoot 'WriteProjectilePacketObservation'
    if ($write.Count -ne 1 -or (Get-EnclosingMethodName $write[0]) -cne 'Finish') {
        throw 'The probe host must write the packet receipt exactly once, from Finish.'
    }
    # Finish must replace a PASS verdict when the observer itself failed, so an
    # observation failure can never be published as a silent pass.
    $finish = Get-TypeMethod $probeRoot 'RealPlayProbe' 'Finish'
    if ($finish.Count -ne 1) { throw 'Expected exactly one RealPlayProbe.Finish declaration.' }
    $guards = @($finish[0].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        $_.Condition.ToString() -match 'packetObservationFailed|PacketObservationFailed'
    })
    if ($guards.Count -ne 1) {
        throw 'Finish must convert an observer failure into a non-PASS result exactly once.'
    }
    $phase = @($caseRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'RealPlayProbe' -and
        $_.Declaration.Variables.Identifier.ValueText -contains 'projectileCasePhase'
    })
    if ($phase.Count -ne 1) { throw 'The real case host must declare the observed phase field.' }
    $mode = Get-TypeMethod $caseRoot 'RealPlayProbe' 'get_ProjectileCaseMode'
    $modeProperty = @($caseRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'ProjectileCaseMode' -and $_.Parent.Identifier.ValueText -ceq 'RealPlayProbe'
    })
    if ($modeProperty.Count -ne 1) { throw 'The real case host must declare ProjectileCaseMode.' }
    # The observer must patch exactly three members with one prefix and one
    # settlement point each, and must never call the cloning accessors or a heap read.
    $patches = @($observerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'observation.Patch'
    })
    if ($patches.Count -ne 3) { throw "Expected exactly three observation.Patch calls (found $($patches.Count))." }
    $handlers = @($patches | ForEach-Object {
        @($_.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ObjectCreationExpressionSyntax] -and
            $_.Type.ToString() -ceq 'HarmonyMethod'
        } | ForEach-Object {
            $arguments = @($_.ArgumentList.Arguments)
            if ($arguments.Count -lt 2) { 'missing-handler-name' }
            else { $arguments[1].Expression.ToString().Trim('"') }
        })
    })
    foreach ($required in @('PacketOuterBefore', 'PacketOuterFinally', 'PacketReflectionBefore',
        'PacketReflectionFinally', 'PacketDecodeBefore', 'PacketDecodeAfter', 'PacketDecodeFinally')) {
        if ($handlers -notcontains $required) {
            throw "The observer does not install the real handler $required."
        }
    }
    $forbidden = @('GetTotalMemory', 'GetAllocatedBytesForCurrentThread', '.Invocation', '.StateBytes')
    foreach ($name in $forbidden) {
        if ($observerRoot.DescendantNodes() | Where-Object { $_.ToString() -like "*$name*" }) {
            throw "The observer references $name, which is forbidden on the observed path."
        }
    }
    $exact = @{}
    foreach ($path in $ProductPaths) {
        $text = [IO.File]::ReadAllText($path)
        $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
        $exact[[IO.Path]::GetFileName($path)] = @{ path=$path; text=$text; root=$root }
    }
    $handle = @($exact['EtgMultiplayerSession.cs'].root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'HandlePacket' -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
        (($_.ParameterList.Parameters | ForEach-Object { $_.Type.ToString() }) -join ',') -ceq 'byte[],PeerHandle'
    })
    if ($handle.Count -ne 1) { throw 'Expected exactly one whole-buffer HandlePacket declaration for this observer.' }
    $dispatch = @($exact['EtgMultiplayerMod.cs'].root.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and
        $_.Expression.ToString() -ceq 'HandleProjectileReflectionTransport'
    })
    if ($dispatch.Count -lt 1) {
        throw 'The product no longer dispatches the reflection transport from its packet dispatcher.'
    }
    return [ordered]@{ installSite='Awake'; receiptSite='Finish'; failureGuard=$true
        patchCalls=$patches.Count; handlers=@($handlers); productDispatchCalls=$dispatch.Count
        phaseField='projectileCasePhase'; modeProperty='ProjectileCaseMode' }
}

$paths = @($observer, $fixture, $probeHost, $caseHost, $PSCommandPath, $csc, $projection, (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1'), (Join-Path $project 'tools/test_input_index.ps1')) + $product + $memberFiles +
    $parsers + $libraries
$inputs = @($paths | ForEach-Object {
    [ordered]@{ path=$_; bytes=(Get-Item -LiteralPath $_).Length; sha256=(Get-FileHash -LiteralPath $_).Hash }
})
$inputs | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE'; case=$Case; out=$Out
    expectedCases=20
    expectedUncovered=1
    checks=0; fixtureChecks=0; fixtureFailures=0; uncovered=0; failures=@(); summary=@()
    harmonyExecution=$false; unityExecution=$false; nativeExecution=$false; networkExecution=$false
    compilation='Complete reflection product files and projected World envelope/game-send members, including the actual range gate when present; real Harmony patches the extracted observer members'
    boundary='The Unity clock, the plugin peer tables, the physical send boundary and the product session-level HandlePacket entry are explicit stand-ins, named in the fixture header. The real envelope handler, the real reflection transport handler, the real delivery channel and the real message codec execute. This is not a real game, not a native reflection acceptance and not a performance pass.'
    generatedArtifacts=@(); inputs=$inputs
    powerShell=$PSVersionTable.PSVersion.ToString(); compilerExit=$null; testExit=$null
    wiring=$null; generatedSha256=$null; executableSha256=$null
}
try {
    foreach ($path in $parsers) { Add-Type -Path $path }
    $result.wiring = Test-HostWiring -ProbeHostPath $probeHost -CaseHostPath $caseHost `
        -ObserverPath $observer -ProductPaths $memberFiles
    # Verbatim member extraction: the compiled observer text is the source file's own
    # span, and every span is published with its SHA256 in spans.json.
    $observerText = [IO.File]::ReadAllText($observer)
    $observerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($observerText).GetRoot()
    $generated = [Text.StringBuilder]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing System.Diagnostics;`n")
    $null = $generated.Append("using System.Globalization;`nusing System.IO;`nusing System.Reflection;`n")
    $null = $generated.Append("using EtgMultiplayer;`nusing HarmonyLib;`nusing UnityEngine;`n")
    $null = $generated.Append("public sealed partial class RealPlayProbe {`n")
    $spans = [Collections.Generic.List[object]]::new()
    $emitted = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    $memberNames = @(
        'PacketObservationCapacityArgument', 'PacketObservationDefaultCapacity', 'PacketObservationMinCapacity',
        'PacketObservationMaxCapacity',
        'PacketStackDepth', 'PacketC1HeaderSize', 'PacketC1Message', 'PacketC1Hello',
        'PacketC1Offer', 'PacketC1Accept', 'PacketC1Delivery', 'PacketCallData', 'PacketCallAck',
        'PacketC1HelloSize', 'PacketC1OfferSize', 'PacketDeliveryHeaderSize', 'PacketDeliveryLocalSlotOffset',
        'PacketDeliverySequenceOffset',
        'PacketDeliveryHashOffset', 'PacketDeliveryLengthOffset', 'PacketOuterColumns', 'PacketReflectionColumns',
        'PacketDecodeColumns', 'PacketReceiptFiles',
        'PacketCallState', 'PacketDecodeState', 'PacketOuterSample', 'PacketReflectionSample', 'PacketDecodeSample',
        'PacketObservationReceipt',
        'packetOuterSamples', 'packetReflectionSamples', 'packetDecodeSamples', 'packetOuterStack',
        'packetReflectionStack', 'packetDecodeStack', 'packetOuterDepth', 'packetReflectionDepth',
        'packetDecodeDepth', 'packetOuterCapacity', 'packetReflectionCapacity', 'packetDecodeCapacity',
        'packetCapacityRequested', 'packetCapacityArgumentPresent', 'packetCapacityUnparsable',
        'packetSerial', 'packetDecodeSerial', 'packetOuterCalls', 'packetReflectionCalls', 'packetDecodeCalls',
        'packetOuterKept', 'packetReflectionKept', 'packetDecodeKept', 'packetOuterDrops', 'packetReflectionDrops',
        'packetDecodeDrops', 'packetReenterDrops', 'packetUnbalanced', 'packetSerialExhausted', 'packetStackDrops',
        'packetObservationExceptions', 'packetMissingSerial', 'packetNonC1OuterCalls', 'packetNonC1PayloadKindSample',
        'packetDecodeKindReply', 'packetDecodeKindQuery', 'packetObservationEnabled', 'packetObservationFailed',
        'packetObservationFailure', 'packetClockFrequency', 'packetObservationOwner',
        'InstallProjectilePacketObservation', 'PrepareProjectilePacketObservation', 'PacketObservationCapacity',
        'DeclaredPacketMethod', 'RecordPacketObservationFailure', 'PacketOuterBefore', 'PacketOuterFinally',
        'NextPacketSerial', 'RecordPacketOuterSample', 'ReadPacketRawC1Header', 'IsPacketC1',
        'PacketReflectionBefore', 'PacketReflectionFinally', 'PacketRawC1Kind', 'PacketDecodeBefore',
        'PacketDecodeAfter', 'PacketDecodeFinally', 'WriteProjectilePacketObservation',
        'PacketObservationBoundaries'
    )
    foreach ($name in $memberNames) {
        $nodes = @($observerRoot.DescendantNodes() | Where-Object {
            if ($_.Parent.Identifier.ValueText -ne 'RealPlayProbe') { return $false }
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                return $_.Declaration.Variables.Identifier.ValueText -contains $name
            }
            return $_.Identifier.ValueText -ceq $name
        })
        if ($nodes.Count -ne 1) {
            throw "Expected exactly one observer member named '$name' (found $($nodes.Count))."
        }
        $node = $nodes[0]
        # A declaration may carry several field names; the declaration itself is
        # emitted once, keyed by its own span, while every name keeps its audit row.
        $key = '{0}|{1}' -f $node.Span.Start, $node.Span.Length
        $emit = $emitted.Add($key)
        $spans.Add([ordered]@{ source=$observer; sha256=(Get-FileHash -LiteralPath $observer).Hash
            member=$name; kind=$node.Kind().ToString(); start=$node.Span.Start; length=$node.Span.Length
            emitted=$emit; sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
        if ($emit) {
            $null = $generated.Append($observerText.Substring($node.Span.Start, $node.Span.Length)).Append("`n")
        }
    }
    $null = $generated.Append("}`n")
    $generatedPath = Join-Path $Out 'ProjectilePacketObservationMembers.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $exe = Join-Path $Out 'projectile-packet-observation.exe'
    # The World/Mod envelope members are extracted verbatim exactly as the reflection
    # transport suite already extracts them, so the real envelope path is compiled.
    $memberText = @{}
    foreach ($path in $memberFiles) { $memberText[$path] = [IO.File]::ReadAllText($path) }
    $memberRoot = @{}
    foreach ($path in $memberFiles) {
        $memberRoot[$path] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($memberText[$path]).GetRoot()
    }
    $worldMembers = [Text.StringBuilder]::new()
    $null = $worldMembers.Append("using System; using UnityEngine;`nnamespace EtgMultiplayer {")
    $null = $worldMembers.Append(" public partial class EtgMultiplayerPlugin {`n")
    function Add-ProductMember([string]$file, [string]$name, [string]$kind, $node = $null) {
        $path = $memberFiles | Where-Object { [IO.Path]::GetFileName($_) -ceq $file }
        if ($null -eq $node) {
            $nodes = @($memberRoot[$path].DescendantNodes() | Where-Object {
                if ($_.Parent.Identifier.ValueText -ne 'EtgMultiplayerPlugin') { return $false }
                if ($kind -eq 'method') {
                    $_.Identifier.ValueText -ceq $name -and
                        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]
                } else {
                    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                        $_.Declaration.Variables.Identifier.ValueText -contains $name
                }
            })
            if ($nodes.Count -ne 1) { throw "Expected one product member: $file $name ($($nodes.Count))" }
            $node = $nodes[0]
        }
        $spans.Add([ordered]@{ source=$path; sha256=(Get-FileHash -LiteralPath $path).Hash; member=$name
            kind=$kind; start=$node.Span.Start; length=$node.Span.Length; emitted=$true
            sourceLine=$node.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
        $null = $worldMembers.Append($memberText[$path].Substring($node.Span.Start, $node.Span.Length)).Append("`n")
    }
    $roots = @{}
    foreach ($path in $memberFiles) { $roots[[IO.Path]::GetFileName($path)] = $memberRoot[$path] }
    foreach ($member in (Get-ReflectionWorldProjection $roots)) {
        Add-ProductMember $member.File $member.Node.Identifier.ValueText 'method' -Node $member.Node
    }
    if ($ranged) {
        $null = $worldMembers.Append((Get-ReflectionPacketShapeProjection $roots)).Append("`n")
    }
    foreach ($name in @('MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
        Add-ProductMember 'EtgMultiplayerMod.cs' $name 'field'
    }
    Add-ProductMember 'EtgMultiplayerSession.cs' 'PeerTimeout' 'field'
    $null = $worldMembers.Append("} }`n")
    $worldPath = Join-Path $Out 'ProjectilePacketWorldMembers.cs'
    [IO.File]::WriteAllText($worldPath, $worldMembers.ToString(), [Text.UTF8Encoding]::new($false))
    $arguments = @('/nologo', '/utf8output', '/warn:0', '/langversion:5', '/optimize+', '/target:exe',
        "/out:$exe") + @($libraries | ForEach-Object { "/r:$_" }) +
        $product + @($worldPath, $generatedPath, $fixture)
    $result.compileCommand = @($csc) + $arguments
    & $csc @arguments 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    $result.compilerExit = $LASTEXITCODE
    if ($result.compilerExit -ne 0) { throw "Compile failed: $Out\compile.log" }
    & $exe $core $scratch 2>&1 | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.testExit = $LASTEXITCODE
    $lines = @(Get-Content -LiteralPath (Join-Path $Out 'test.log'))
    $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
    $result.uncoveredItems = @($lines | Where-Object { $_ -match '^UNCOVERED ' })
    $result.summary = @($lines | Where-Object { $_ -match '^PACKET_OBSERVATION_CHECKS=' })
    $parsed = $null
    if ($result.summary.Count -eq 1) {
        $match = [regex]::Match($result.summary[0],
            '^PACKET_OBSERVATION_CHECKS=(\d+) FAIL=(\d+) UNCOVERED=(\d+) HARMONY=1 UNITY=0 NATIVE=0$')
        if ($match.Success) {
            $parsed = @{ checks=[int]$match.Groups[1].Value; failures=[int]$match.Groups[2].Value
                uncovered=[int]$match.Groups[3].Value }
        }
    }
    foreach ($input in $inputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) { throw 'Input changed during test.' }
    }
    $result.generatedSha256 = (Get-FileHash -LiteralPath $generatedPath).Hash
    $result.worldMembersSha256 = (Get-FileHash -LiteralPath $worldPath).Hash
    $result.executableSha256 = (Get-FileHash -LiteralPath $exe).Hash
    if ($null -eq $parsed) { throw 'The fixture printed no single parseable summary line.' }
    $result.checks = $parsed.checks
    $result.fixtureChecks = $parsed.checks
    $result.fixtureFailures = $parsed.failures
    $result.uncovered = $parsed.uncovered
    $result.harmonyExecution = $parsed.checks -gt 0
    if ($parsed.failures -ne 0 -or $result.failures.Count -ne 0 -or $result.testExit -ne 0) {
        $result.status = 'FAIL_PRODUCT_PATH'
        throw 'The observation fixture reported failures.'
    }
    if ($parsed.checks -lt $result.expectedCases) {
        $result.status = 'FAIL_VACUOUS_SUITE'
        throw "The fixture ran $($parsed.checks) case(s); a complete suite is required."
    }
    if ($parsed.uncovered -ne $result.expectedUncovered) {
        $result.status = 'FAIL_VACUOUS_SUITE'
        throw "The fixture reported $($parsed.uncovered) uncovered item(s); the declared set is $($result.expectedUncovered)."
    }
    $result.status = if ($parsed.uncovered -gt 0) { 'PASS_OFFLINE_WITH_UNCOVERED_ITEMS' } else { 'PASS_OFFLINE' }
}
catch {
    if ($result.status -ceq 'INCOMPLETE') { $result.status = 'FAIL_EXECUTION_OR_VALIDATION' }
    $result.error = $_.Exception.Message
}
finally {
    $cleanup = [ordered]@{
        status='NOT_ATTEMPTED'; removed=@(); notRemoved=@(); incompleteReasons=@()
        outTargets=@('ProjectilePacketObservationMembers.cs', 'ProjectilePacketWorldMembers.cs',
            'projectile-packet-observation.exe')
        beforeBytes=0L; afterBytes=0L; scratchRetained=$null
        retained='Input identities, extraction spans, the compile log, the bounded test log, the per-case receipt written by the fixture and this receipt.'
    }
    try {
        $live = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($live.Count) { throw 'Observation fixture output is still in use.' }
        if (-not (Test-NoReparseChain $Out)) { throw 'Output path has a reparse ancestor.' }
        $cleanup.beforeBytes = (Get-DirectFileBytes $Out) + (Get-DirectFileBytes $scratch)
        $existing = 0
        foreach ($name in $cleanup.outTargets) {
            $path = Join-Path $Out $name
            if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { continue }
            $existing++
            try {
                $file = Get-Item -LiteralPath $path -Force
                if ($file.DirectoryName -ine $Out) { throw "Not directly inside its scope: $path" }
                if (-not (Test-NoReparseChain $path)) { throw "Reparse point in the ancestor chain: $path" }
                $row = [ordered]@{ name=$file.Name; bytes=$file.Length; sha256=(Get-FileHash -LiteralPath $path).Hash }
                Remove-Item -LiteralPath $path -ErrorAction Stop
                $cleanup.removed += $row
            }
            catch {
                $cleanup.notRemoved += [ordered]@{ path=$path; reason=$_.Exception.Message }
                $cleanup.status = 'BLOCKED'
                $cleanup.error = $_.Exception.Message
                break
            }
        }
        if ($cleanup.status -ceq 'NOT_ATTEMPTED') {
            if ($cleanup.removed.Count -ne $existing) {
                $cleanup.incompleteReasons += "removed $($cleanup.removed.Count) of $existing generated target(s)"
            }
            $cleanup.status = if ($cleanup.incompleteReasons.Count -eq 0) { 'CLEANED' } else { 'INCOMPLETE' }
        }
        $cleanup.generatedTargetsExist = $existing
        $cleanup.scratchRetained = Test-Path -LiteralPath $scratch
    }
    catch {
        $cleanup.status = 'BLOCKED'
        $cleanup.error = $_.Exception.Message
    }
    $cleanup.afterBytes = (Get-DirectFileBytes $Out) + (Get-DirectFileBytes $scratch)
    $result.cleanup = $cleanup
    $result.generatedArtifacts = $cleanup.removed
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6
}
if ($result.status -notlike 'PASS_OFFLINE*') { throw $result.status }
