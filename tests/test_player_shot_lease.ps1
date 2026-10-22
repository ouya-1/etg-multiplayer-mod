param(
    [string]$Source = '',
    [Parameter(Mandatory)][string]$Out,
    [switch]$ExpectFailure,
    [switch]$IdentityProbe
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $Source) { $Source = Join-Path $project 'src' }
$Source = (Resolve-Path -LiteralPath $Source).Path
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }
$null = New-Item -ItemType Directory -Path $Out
function Identity([string]$Path) {
    [ordered]@{path=$Path;sha256=(Get-FileHash -LiteralPath $Path).Hash}
}
$names = @('EtgMultiplayerPlayerShots.cs', 'EtgMultiplayerProjectiles.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerMod.cs', 'EtgMultiplayerIdentity.cs',
    'EtgMultiplayerSession.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerCombat.cs',
    'EtgMultiplayerBlanks.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerAllocA1Pilot.cs')
$hasLease = Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerPlayerShotLease.cs')
if ($hasLease) { $names += 'EtgMultiplayerPlayerShotLease.cs' }
$hasProduction = Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerPlayerShotProduction.cs')
if ($hasProduction) { $names += 'EtgMultiplayerPlayerShotProduction.cs' }
$hasIdentity = Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerIdentityAnnouncements.cs')
if ($IdentityProbe -and $hasIdentity) { $names += 'EtgMultiplayerIdentityAnnouncements.cs' }
$reflectionTypes = @()
if (Test-Path -LiteralPath (Join-Path $Source 'EtgMultiplayerProjectileReflectionReplicaState.cs')) {
    $reflectionTypes = @('EtgMultiplayerProjectileReflectionHandoff.cs',
        'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionState.cs',
        'EtgMultiplayerProjectileReflectionReplicaState.cs')
    $names += $reflectionTypes
}
$inputs = @(foreach ($name in $names) { Join-Path $Source $name })
$inputs += @($PSCommandPath, (Join-Path $PSScriptRoot 'PlayerShotLeaseTests.cs'))
if ($IdentityProbe) { $inputs += Join-Path $PSScriptRoot 'IdentityAnnouncementTests.cs' }
$manifest = @(foreach ($path in $inputs) {
    [ordered]@{source=$path;sha256=(Get-FileHash -LiteralPath $path).Hash}
})
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM
$result = [ordered]@{
    status='INCOMPLETE';source=$Source;out=$Out;hasLease=$hasLease;hasProduction=$hasProduction
    expectedFailure=[bool]$ExpectFailure;nativeUnityExecution=$false;harmonyExecution=$false
    transport='in-memory SendTo/BroadcastPacket boundary; actual envelope codec'
    dispatch='verbatim shot arms and host admission statements; other message arms excluded'
    unity='fixture clocks, resources, sprite objects and explicit reentrant callbacks'
    inputBinding='Original inputs with before/after SHA256; no duplicate source snapshots'
    identityProbe=[bool]$IdentityProbe;hasIdentity=$hasIdentity
    invocation=[ordered]@{command=$MyInvocation.Line;cwd=$PWD.Path;windir=$env:WINDIR}
}
try {
    $parser = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    $parserInputs = @(foreach ($name in @('Microsoft.CodeAnalysis', 'Microsoft.CodeAnalysis.CSharp')) {
        $path = Join-Path $parser "$name.dll"
        Add-Type -Path $path
        Identity $path
    })
    $roots = @{}
    foreach ($name in $names) {
        $path = Join-Path $Source $name
        $roots[$name] = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
            [IO.File]::ReadAllText($path)).GetRoot()
    }
    function Method([string]$File, [string]$Name) {
        $found = @($roots[$File].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
            $_.Identifier.ValueText -eq $Name -and $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin'
        })
        if ($found.Count -ne 1) { throw "Expected one method: $File $Name" }
        $found[0]
    }
    $generated = [Text.StringBuilder]::new()
    $spans = [Collections.Generic.List[object]]::new()
    $null = $generated.Append("using System;`nusing System.Collections.Generic;`nusing UnityEngine;`n")
    $null = $generated.Append("namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n")
    function Append-Span([string]$File, $Node, [string]$Name, [string]$Kind = 'member', [int]$Length = -1) {
        if ($Length -lt 0) { $Length = $Node.Span.Length }
        $path = Join-Path $Source $File
        $text = [IO.File]::ReadAllText($path).Substring($Node.Span.Start, $Length)
        $spans.Add([ordered]@{
            source=(Identity $path);member=$Name;kind=$Kind;start=$Node.Span.Start;length=$Length
            generatedStart=$generated.Length
        })
        $null = $generated.Append($text).Append("`n")
    }
    function Append-Method([string]$File, [string]$Name) {
        Append-Span $File (Method $File $Name) $Name
    }
    function Append-Field([string]$File, [string]$Name) {
        $found = @($roots[$File].DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            $_.Declaration.Variables.Identifier.ValueText -contains $Name
        })
        if ($found.Count -ne 1) { throw "Expected one field: $File $Name" }
        Append-Span $File $found[0] $Name
    }
    $shots = 'EtgMultiplayerPlayerShots.cs'
    $boundary = (Method $shots 'InstallPlayerShotHooks').Span.Start
    foreach ($node in $roots[$shots].DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and
            $node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $node.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and $node.Span.Start -lt $boundary) {
            $name = if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $node.Declaration.Variables.Identifier.ValueText -join ','
            } else { $node.Identifier.ValueText }
            Append-Span $shots $node $name
        }
    }
    foreach ($name in @('PlayerShotKey', 'CaptureLocalPlayerShot', 'ReadLocalPlayerShot',
        'BuildPlayerShotPacket', 'SendPlayerShots', 'ShotDropLog', 'ShotMakeLog',
        'ValidatePlayerShotFrames', 'ReadPlayerShotFrame', 'HandlePlayerShots',
        'RelayPlayerShotPacket', 'ForgetLocalPlayerShot', 'HandlePlayerShotEnds',
        'DestroyTeammateShot', 'TickPlayerShots', 'TickTeammateShots', 'TickTeammateShot',
        'ClearPlayerShotState', 'PlayerShotModelDiagLog', 'TicksToMicros')) { Append-Method $shots $name }
    # #247：收包路径与发送决策引用的 Unity-free 模型弹成员（在 PlayerShots.cs 末段，边界外）。逐字抽取，
    # 不重写；夹具对 game 类型/资格判定给最小边界声明。
    foreach ($name in @('UpdateTeammateShotModel', 'DecidePlayerShotSend', 'PlayerShotAppearanceChanged',
        'PlayerShotAngleDelta', 'PlayerShotModelColorKey', 'PlayerShotCorrectionThreshold',
        'PlayerShotVelocityChanged')) { Append-Method $shots $name }
    foreach ($name in @('PlayerShotModelAngleThreshold', 'PlayerShotModelExtrapolationLimit',
        'PlayerShotModelMinCorrection', 'PlayerShotModelVelocityAbsolute', 'PlayerShotModelVelocityFraction')) {
        Append-Field $shots $name
    }
    if ($hasProduction) { Append-Method $shots 'CapturePlayerShotNative' }
    $network = @($roots['EtgMultiplayerProjectiles.cs'].DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Identifier.ValueText -eq 'NetworkProjectile'
    })
    if ($network.Count -ne 1) { throw 'NetworkProjectile source is not unique.' }
    Append-Span 'EtgMultiplayerProjectiles.cs' $network[0] 'NetworkProjectile'
    Append-Field 'EtgMultiplayerProjectiles.cs' 'ProjectileSnapshotInterval'
    if ($hasProduction) {
        foreach ($name in @('hostProjectileIds', 'remoteProjectileIds')) {
            Append-Field 'EtgMultiplayerProjectiles.cs' $name
        }
    }
    foreach ($name in @('WrapWithScope', 'WrapWorldPacket', 'SendWorldPacket',
        'BroadcastWorldPacket', 'HandleWorldEnvelope')) { Append-Method 'EtgMultiplayerWorld.cs' $name }
    foreach ($name in @('MsgWorldEnvelope', 'MsgEnemyRequest', 'WorldEnvelopeSize',
        'worldPacketsDroppedNoSession')) { Append-Field 'EtgMultiplayerWorld.cs' $name }
    foreach ($name in @('Magic', 'MaxPeers', 'MsgPlayerState', 'MsgEnemyRemove')) {
        Append-Field 'EtgMultiplayerMod.cs' $name
    }
    Append-Field 'EtgMultiplayerIdentity.cs' 'ProtocolRevision'
    Append-Method 'EtgMultiplayerIdentity.cs' 'ReleasePeerOrigin'
    Append-Method 'EtgMultiplayerSession.cs' 'RemoveRemotePlayer'
    Append-Method 'EtgMultiplayerCombat.cs' 'IsFinite'
    Append-Method 'EtgMultiplayerBlanks.cs' 'FindPeerBySlot'
    if ($IdentityProbe) {
        foreach ($name in @('MsgHeartbeat', 'MsgIdentity', 'MsgSlotAssign', 'MsgSessionStart',
            'MsgFloorSync', 'MsgLeaveSession', 'PacketSize', 'HeartbeatDatagramCountSize',
            'HeartbeatPingSize', 'HeartbeatPingTableSize', 'FlagFlipX', 'FlagBodyHidden',
            'FlagStealthed', 'FlagAltCostume')) { Append-Field 'EtgMultiplayerMod.cs' $name }
        foreach ($name in @('MsgRoster', 'MsgReject', 'RejectReasonContentManifest',
            'RejectReasonProtocol', 'MaxLobbyCharacterIdentity', 'PeerTimeout', 'rosterRevision',
            'lastRosterRevision', 'lastRosterEpoch', 'hasRosterRevision')) {
            Append-Field 'EtgMultiplayerSession.cs' $name
        }
        Append-Field 'EtgMultiplayerIdentity.cs' 'MsgHello'
        foreach ($name in @('HandlePacket', 'IsPlayerPacket', 'ApplyRemotePlayerPacket',
            'RelayPlayerPacket', 'BroadcastRoster', 'ApplyRoster', 'ApplyEnvelopedRemotePose')) {
            Append-Method 'EtgMultiplayerSession.cs' $name
        }
        foreach ($name in @('ReadParticipantId', 'BuildIdentityPacket')) {
            Append-Method 'EtgMultiplayerIdentity.cs' $name
        }
        foreach ($name in @('BuildPacket', 'WritePacketHeader')) {
            Append-Method 'EtgMultiplayerMod.cs' $name
        }
        # The complete outer dispatcher runs above. Shape cases unrelated to
        # identity/roster/heartbeat remain an explicit throwing fixture boundary.
        $shape = Method 'EtgMultiplayerMod.cs' 'IsCompletePacket'
        $switch = @($shape.Body.Statements | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax]
        })
        if ($switch.Count -ne 1) { throw 'Packet shape switch is not unique.' }
        $null = $generated.Append("private static bool IdentityControlShape(byte[] data) {`n")
        foreach ($statement in $shape.Body.Statements) {
            if ($statement -eq $switch[0]) { break }
            Append-Span 'EtgMultiplayerMod.cs' $statement 'shape-preamble' 'shape-statement'
        }
        $null = $generated.Append("switch (data[4]) {`n")
        foreach ($section in $switch[0].Sections) {
            if (@($section.Labels | Where-Object {
                $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.CaseSwitchLabelSyntax] -and
                $_.Value.ToString() -in @('MsgIdentity', 'MsgHeartbeat', 'MsgRoster')
            }).Count -eq 0) { continue }
            foreach ($label in $section.Labels) {
                if ($label.Value.ToString() -in @('MsgIdentity', 'MsgHeartbeat', 'MsgRoster')) {
                    Append-Span 'EtgMultiplayerMod.cs' $label $label.Value.ToString() 'shape-label'
                }
            }
            foreach ($statement in $section.Statements) {
                Append-Span 'EtgMultiplayerMod.cs' $statement 'shape-result' 'shape-statement'
            }
        }
        $null = $generated.Append("default: throw new InvalidOperationException(`"Outside identity shape fixture.`"); } }`n")
        $result.dispatch = 'complete HandlePacket; actual identity/roster/heartbeat shape cases; verbatim shot dispatch arms'
    }
    # Only these message arms execute here. Their actual source spans and the
    # host's preceding admission statements are retained, not rewritten gates.
    $hostRoute = Method 'EtgMultiplayerWorld.cs' 'HandleClientWorldPacket'
    $null = $generated.Append("private void HandleClientWorldPacket(byte[] packet, PeerHandle source) {`n")
    foreach ($index in @(0, 1, 2, 4, 5)) {
        Append-Span 'EtgMultiplayerWorld.cs' $hostRoute.Body.Statements[$index] "host-admission-$index" 'dispatch-statement'
    }
    foreach ($name in @('MsgPlayerShots', 'MsgPlayerShotEnds')) {
        $arm = @($hostRoute.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq "packet[4] == $name"
        })
        if ($arm.Count -ne 1) { throw "Host dispatch arm is not unique: $name" }
        Append-Span 'EtgMultiplayerWorld.cs' $arm[0] "host-$name" 'dispatch-arm' ($arm[0].Statement.Span.End - $arm[0].Span.Start)
    }
    $null = $generated.Append("}`nprivate void HandleWorldPacket(byte[] data, PeerHandle from) {`n")
    $client = Method 'EtgMultiplayerMod.cs' 'HandleWorldPacket'
    $type = @($client.Body.Statements | Where-Object { $_.ToString() -ceq 'byte type = data[4];' })
    if ($type.Count -ne 1) { throw 'Client dispatch type declaration is not unique.' }
    Append-Span 'EtgMultiplayerMod.cs' $type[0] 'client-type' 'dispatch-statement'
    foreach ($name in @('MsgPlayerShots', 'MsgPlayerShotEnds')) {
        $arm = @($client.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
            $_.Condition.ToString() -ceq "type == $name"
        })
        if ($arm.Count -ne 1) { throw "Client dispatch arm is not unique: $name" }
        Append-Span 'EtgMultiplayerMod.cs' $arm[0] "client-$name" 'dispatch-arm' ($arm[0].Statement.Span.End - $arm[0].Span.Start)
    }
    $null = $generated.Append("}`n} }`n")
    $generatedPath = Join-Path $Out 'PlayerShotProductPaths.cs'
    [IO.File]::WriteAllText($generatedPath, $generated.ToString(), [Text.UTF8Encoding]::new($false))
    foreach ($row in $spans) {
        $original = [IO.File]::ReadAllText($row.source.path).Substring($row.start, $row.length)
        $actual = [IO.File]::ReadAllText($generatedPath).Substring($row.generatedStart, $row.length)
        if ($original -cne $actual) { throw "Non-verbatim extracted span: $($row.member)" }
    }
    [ordered]@{parser=$parserInputs;generated=(Identity $generatedPath);members=@($spans)} |
        ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $Out 'PlayerShotLeaseTests.exe'
    $sources = @($generatedPath, (Join-Path $Source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $PSScriptRoot 'PlayerShotLeaseTests.cs'))
    if ($hasLease) { $sources += Join-Path $Source 'EtgMultiplayerPlayerShotLease.cs' }
    if ($hasProduction) { $sources += Join-Path $Source 'EtgMultiplayerPlayerShotProduction.cs' }
    if ($IdentityProbe) { $sources += Join-Path $PSScriptRoot 'IdentityAnnouncementTests.cs' }
    if ($IdentityProbe -and $hasIdentity) { $sources += Join-Path $Source 'EtgMultiplayerIdentityAnnouncements.cs' }
    $sources += @(foreach ($name in $reflectionTypes) { Join-Path $Source $name })
    # #246：抽取的 source clock 类型（ProjectileMotionHistory/SourceSampleClock/SourceOffsetEstimator/
    # SourceClockTraceRow）在独立 Unity-free 源文件；生成路径直接编译该文件。
    # reflection lease 两字段在本测试里只是类型占位（见 PlayerShotLeaseTests 边界声明），不编入消息实现。
    $sources += Join-Path $Source 'EtgMultiplayerProjectileMotion.cs'
    $sources += @((Join-Path $Source 'EtgMultiplayerProjectileWire.cs'), (Join-Path $Source 'EtgMultiplayerAllocA1Pilot.cs'))
    $arguments = @('/nologo', '/utf8output', '/langversion:5', "/out:$exe") + $sources
    $defines = @()
    if ($hasLease) { $defines += 'PLAYER_SHOT_LEASE' }
    if ($hasProduction) { $defines += 'PLAYER_SHOT_PRODUCTION' }
    if ($IdentityProbe) { $defines += 'IDENTITY_ANNOUNCEMENT_PROBE' }
    if ($IdentityProbe -and $hasIdentity) { $defines += 'IDENTITY_ANNOUNCEMENT_WIRE' }
    if ($defines.Count) { $arguments += '/define:' + ($defines -join ';') }
    $result.compiler = Identity $csc
    $result.compiledInputs = @($sources | ForEach-Object { Identity $_ })
    $result.compileCommand = @($csc) + $arguments
    $compileOutput = @(& $csc @arguments 2>&1)
    $result.compileExit = $LASTEXITCODE
    $compileOutput | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($result.compileExit -ne 0) { throw "Product path compilation failed: $Out\compile.log" }
    $result.executable = Identity $exe
    $output = @(& $exe 2>&1)
    $result.testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $result.checks = @($output | Where-Object { $_ -match '^(PASS|FAIL) ' }).Count
    $result.failures = @($output | Where-Object { $_ -match '^FAIL ' })
    $summaryPrefix = if ($IdentityProbe) { '^IDENTITY-ANNOUNCEMENT ' } else { '^PLAYER-SHOT-LEASE ' }
    $result.summary = @($output | Where-Object { $_ -match $summaryPrefix })
    foreach ($input in $manifest) {
        if ((Get-FileHash -LiteralPath $input.source).Hash -cne $input.sha256) {
            throw "Input changed during execution: $($input.source)"
        }
    }
    foreach ($input in $result.compiledInputs) {
        if ((Get-FileHash -LiteralPath $input.path).Hash -cne $input.sha256) {
            throw "Compiled input changed during execution: $($input.path)"
        }
    }
    if ($result.checks -eq 0 -or $result.summary.Count -ne 1 -or
        $result.testExit -ne [int][bool]$ExpectFailure -or
        ([bool]$ExpectFailure -ne ($result.failures.Count -gt 0))) {
        throw "Unexpected product path outcome: $Out\test.log"
    }
    $result.status = 'PASS_OFFLINE_PRODUCT_PATHS_NOT_NATIVE'
    Write-Output ("PLAYER_SHOT_LEASE checks={0} failures={1} expectedFailure={2} out={3}" -f
        $result.checks, $result.failures.Count, [bool]$ExpectFailure, $Out)
}
catch {
    $result.failure = $_.Exception.ToString()
    throw
}
finally {
    $result | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
}
