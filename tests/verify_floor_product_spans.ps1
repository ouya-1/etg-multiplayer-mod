param([Parameter(Mandatory)][string]$Run, [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite: $Out" }
$Run = (Resolve-Path -LiteralPath $Run).Path
$roslyn = Join-Path (Split-Path -Parent $PSScriptRoot) 'tools/sync_audit/bin/Debug/net8.0'
foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
    Add-Type -Path (Join-Path $roslyn "$name.dll")
}
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$originals = @()
foreach ($name in @('EtgMultiplayerFloors.cs', 'EtgMultiplayerLayoutBarrier.cs',
    'EtgMultiplayerGenerationAuthority.cs', 'EtgMultiplayerReconnect.cs',
    'EtgMultiplayerMod.cs', 'GameManager.cs')) {
    $path = Join-Path $Run $name
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    $owner = if ($name -eq 'GameManager.cs') { 'GameManager' } else { 'EtgMultiplayerPlugin' }
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $node.Parent.Identifier.ValueText -eq $owner) {
            $originals += @{node=$node;path=$path;owner=$owner}
        }
    }
}
# Check the complete extraction contract, including every declaration before
# InstallFloorHooks. A numeric lower bound cannot describe both source versions.
$selection = [ordered]@{
    'EtgMultiplayerFloors.cs' = @(
        'ClientDelayedFloorGuard', 'LoadCustomLevelHook', 'LoadCustomLevelPostfix',
        'DescribeNativeDestination', 'BeginHostFloor', 'BuildFloorDescriptor',
        'AcceptFloorDescriptor', 'FloorAlreadyStandsHere', 'NativeFloorReady',
        'HoldLobbyLoadInput', 'ReleaseLobbyLoadInput', 'TickLobbyLoadBarrier',
        'LobbySeatReservationMask', 'LobbySeatReadyBindingMatches', 'LobbyAckSeatsStillBound',
        'AcceptLobbyGameplayBegin', 'NativeFloorReadyBreakdown', 'InputOverrideBreakdown',
        'TickExplicitFloor', 'HandleFloorReady', 'ResetFloorDescriptors',
        # #237 FLOOR-TIMING / 描述符前移：floor runner 已抽取这组，跨度合同必须同步（否则每次绿的 run
        # 都会被判成“抽取差异”，HEAD 上本就如此）。
        'HostEarlyFloorDescriptorAllowed', 'TryEarlyFloorDescriptor', 'SendEarlyFloorDescriptor',
        'FloorTimingWallMs', 'FloorTimingDeltaMs', 'BeginHostFloorTiming',
        'LogHostFloorTiming', 'BeginClientFloorTiming', 'LogClientFloorTimingLoadEnd',
        'LogClientFloorTimingReadySent', 'LogHostPeerFloorTiming')
    'EtgMultiplayerLayoutBarrier.cs' = @(
        'LocalLayoutHash', 'WriteLayoutHashToFloorReady', 'AcceptPeerLayoutHash',
        'JudgePeerLayout', 'PeerLayoutAllowsBegin', 'TickLayoutBarrier',
        'ShowLayoutNotice', 'ResetLayoutForHostFloor')
    'EtgMultiplayerReconnect.cs' = @('NativePlayerInputReady')
    'EtgMultiplayerGenerationAuthority.cs' = @(
        'IsCompleteGenAuthorityPacket', 'HandleGenAuthorityChunk', 'ComputeGenAuthSha256',
        'ClientGenAuthorityReadyForFloor', 'ClientGenAuthorityPendingForFloor')
    'GameManager.cs' = @('LoadCustomLevel', 'LoadNextLevel', 'GetLevelDefinitionFromName')
}
$runResult = Get-Content -LiteralPath (Join-Path $Run 'result.json') -Raw | ConvertFrom-Json
if ($runResult.recoveryProbe) { $selection['EtgMultiplayerMod.cs'] = @('RecoveryBaselineReady') }
$floorOriginals = @($originals | Where-Object { (Split-Path -Leaf $_.path) -eq 'EtgMultiplayerFloors.cs' })
$declarationStart = @($floorOriginals | Where-Object {
    $_.node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    $_.node.Declaration.Variables.Identifier.ValueText -contains 'MsgFloorDescriptor'
})
$declarationEnd = @($floorOriginals | Where-Object {
    $_.node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
    $_.node.Identifier.ValueText -eq 'InstallFloorHooks'
})
if ($declarationStart.Count -ne 1 -or $declarationEnd.Count -ne 1 -or
    $declarationStart[0].node.Span.Start -ge $declarationEnd[0].node.Span.Start) {
    throw 'Frozen floor declaration boundaries are not unique and ordered.'
}
$expected = @($floorOriginals | Where-Object {
    $_.node.Span.Start -ge $declarationStart[0].node.Span.Start -and
    $_.node.Span.Start -lt $declarationEnd[0].node.Span.Start
})
foreach ($name in @('NativeFloorDestinationMatches',
    'ExplicitFloorRecoveryReady', 'ReleaseNetworkRestartInput', 'BeginClientFloorWait',
    'ClientFloorWaitMatches', 'ClientFloorWaitExpired', 'ClientFloorWaitAllowsReady', 'FailClientFloorWait')) {
    if (@($floorOriginals | Where-Object {
        $_.node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.node.Identifier.ValueText -eq $name
    }).Count) { $selection['EtgMultiplayerFloors.cs'] += $name }
}
foreach ($file in $selection.Keys) {
    foreach ($name in $selection[$file]) {
        $matched = @($originals | Where-Object {
            (Split-Path -Leaf $_.path) -eq $file -and
            $_.node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.node.Identifier.ValueText -eq $name
        })
        if ($matched.Count -ne 1) { throw "Frozen selected method is not unique: $file $name" }
        $expected += $matched[0]
    }
}
$expectedKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($item in $expected) {
    if (-not $expectedKeys.Add("$($item.path):$($item.node.Span.Start):$($item.node.Span.Length)")) {
        throw 'Duplicate member in extraction contract.'
    }
}
$rows = @()
$generatedFiles = @()
$actualKeys = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$protocolLiterals = 0
foreach ($name in @('FloorProductPaths.cs', 'NativeRouteBoundary.cs')) {
    $path = Join-Path $Run $name
    $generatedFiles += Identity $path
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path))
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -or
            $node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or
            $node.Parent.Identifier.ValueText -notin @('EtgMultiplayerPlugin', 'GameManager')) { continue }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $node.Declaration.Variables.Identifier.ValueText -contains 'ProtocolRevision') {
            $protocolLiterals++
            $protocol = [IO.File]::ReadAllText((Join-Path $Run 'EtgMultiplayerProtocol.cs'))
            $revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
            if ($node.ToString() -cne "private const byte ProtocolRevision = $revision;") {
                throw 'Generated protocol literal differs from frozen source.'
            }
            continue
        }
        $matched = @($originals | Where-Object {
            $_.owner -eq $node.Parent.Identifier.ValueText -and $_.node.ToString() -ceq $node.ToString()
        })
        if ($matched.Count -ne 1) { throw "Generated member is not one exact original: $name $node" }
        $item = $matched[0]
        if (-not $actualKeys.Add("$($item.path):$($item.node.Span.Start):$($item.node.Span.Length)")) {
            throw "Duplicate generated member: $name $node"
        }
        $rows += [ordered]@{source=(Identity $item.path);generated=(Identity $path);
            sourceStart=$item.node.Span.Start;generatedStart=$node.Span.Start;
            length=$node.Span.Length;kind=$node.GetType().Name;
            member=$(if ($node.PSObject.Properties['Identifier']) {$node.Identifier.ValueText}
                else {($node.Declaration.Variables.Identifier.ValueText -join ',')})}
    }
}
if ($protocolLiterals -ne 1) { throw 'Expected exactly one generated protocol literal.' }
if (-not $actualKeys.SetEquals($expectedKeys)) { throw 'Floor product extraction differs from exact member contract.' }
[ordered]@{passed=$true;run=$Run;members=$rows;generated=$generatedFiles;
    contractVersion=2;expectedMemberCount=$expectedKeys.Count;protocolLiterals=$protocolLiterals;
    verifier=(Identity $PSCommandPath);manifest=(Identity (Join-Path $Run 'inputs.json'));
    parser=@(Get-ChildItem -LiteralPath $roslyn -Filter 'Microsoft.CodeAnalysis*.dll' |
        ForEach-Object { Identity $_.FullName })
} | ConvertTo-Json -Depth 9 | Set-Content -LiteralPath $Out -Encoding utf8NoBOM
Write-Output "FLOOR-SPANS members=$($rows.Count) output=$Out"
