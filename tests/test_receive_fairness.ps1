param([string]$SourceDirectory = '', [string]$Label = 'current', [switch]$Adapter, [switch]$QueueAudit)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
if ($Adapter -and $QueueAudit) { throw 'Choose Adapter or QueueAudit.' }
$project = Split-Path $PSScriptRoot -Parent
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$sourceRoot = (Resolve-Path -LiteralPath $SourceDirectory).Path
$out = Join-Path $project ('build/receive-fairness-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$members = @{
    'EtgMultiplayerMod.cs' = @('PumpReceive','?CountReceiveHardStop','InnerTypeOf','IsBudgetExemptDatagram',
        'SteamInboundStillAuthorized','PacketReceivedTicks','DropDeferredPacketsFrom',
        'DeferredDatagram','deferredDatagrams',
        'AuthorizeReceivedDatagram','ClearDeferredDatagrams',
        'MaxDatagramsPerFrame','ReceiveSoftSeconds','ReceiveHardSeconds','DeferredQueueCapacity',
        'DeferredQueueByteCapacity','MsgPlayerState','MsgEnemySnap','MsgEnemyRemove','MsgEnemySpawn',
        '?receivePreferDeferred', 'UsesSteamTransport', 'UsesUdpTransport', 'IsSteamPeerHandle', 'MsgHeartbeat')
    'EtgMultiplayerEnemyShardFx.cs' = @('MsgEnemyShardBurst')
    'EtgMultiplayerWorld.cs' = @('MsgWorldEnvelope','WorldEnvelopeSize','MsgEnemyDeath')
    'EtgMultiplayerGoop.cs' = @('MsgGoopOps','MsgGoopRequest','MsgGoopBaselineBegin',
        'MsgGoopChunk','MsgGoopBaselineEnd','MsgGoopBaselineApplied')
    'EtgMultiplayerProjectiles.cs' = @('MsgProjectileSnapshot','MsgProjectileRemove')
    'EtgMultiplayerRocketSync.cs' = @('MsgRocketEnd')
    'EtgMultiplayerPlayerShots.cs' = @('MsgPlayerShotEnds')
    'EtgMultiplayerPlayerMeshes.cs' = @('MsgPlayerMeshEnds')
}
$full = @('EtgMultiplayerTransport.cs','EtgMultiplayerTransportPolicy.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerDeathStreamWire.cs','EtgMultiplayerGoopWire.cs',
    'EtgMultiplayerEnemyLaserWire.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerDaggerReticleWire.cs','EtgMultiplayerBeholsterChargeWire.cs',
    'EtgMultiplayerEnemyExplosionWire.cs','EtgMultiplayerStatueEyeWire.cs','EtgMultiplayerStatueTrailWire.cs',
    'EtgMultiplayerGullOutroWire.cs','EtgMultiplayerRoomLightingWire.cs','EtgMultiplayerBashelliskDeathWire.cs',
    'EtgMultiplayerMimicBeamWire.cs','EtgMultiplayerDragunIntroWire.cs','EtgMultiplayerBossChildrenWire.cs',
    'EtgMultiplayerAuthoredAudioDelivery.cs','EtgMultiplayerReliableStream.cs')
if ($Adapter) {
    $members['EtgMultiplayerMod.cs'] += @('NoteUntoleratedDrop','ProcessTransportRecovery','SetManualPeer',
        'BroadcastPacket','SendTo','TrySendTo','ChannelIdOf','PeerSendable','UntoleratedDropLimit')
    $members['EtgMultiplayerSession.cs'] = @('PeerTimeout')
    $members['EtgMultiplayerProfiler.cs'] = @('InnerMessageType')
}
if ($Adapter -or $QueueAudit) {
    $full += @('EtgMultiplayerSteamSocketsTransport.cs','EtgMultiplayerSteamSocketsNative.cs',
        'EtgMultiplayerWorkScheduler.cs','EtgMultiplayerBaselineTransfer.cs')
}
$paths = @(@($members.Keys) + $full | Sort-Object -Unique | ForEach-Object { Join-Path $sourceRoot $_ })
$paths += @((Join-Path $PSScriptRoot 'ReceiveFairnessTests.cs'),$PSCommandPath,
    (Join-Path $project 'tools/extract_product_members.ps1'))
if ($Adapter) {
    $paths += @('ReceiveAdapterTests.cs','SendBoundaryTests.cs','V01RecoveryTests.cs',
        'steam-sockets/FakeBridgeExports.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
}
if ($QueueAudit) { $paths += Join-Path $PSScriptRoot 'steam-sockets/FakeBridgeExports.cs' }
foreach ($path in $paths) { Copy-Item -LiteralPath $path -Destination $inputs.FullName }
$generated = Join-Path $out 'ProductMembers.cs'
& (Join-Path $project 'tools/extract_product_members.ps1') -Source $inputs.FullName -Out $generated `
    -Members $members -Usings @('System.Net.Sockets')
$wireNames = @('TreadnaughtPresentationWire', 'BabyDragunWire', 'CompatExploderVfxWire',
    'ReinforcementVfxWire', 'ProjectileReflectionTransportWire', 'ProjectileReflectionDeliveryWire',
    'HelicopterDeathWire', 'EnemyTransmogrifyWire', 'EnemyDeathDropWire', 'EnemyFormWire',
    'GhostShotWire', 'ProjectileDestroyAudioWire', 'EnemyChildPoseWire', 'LichCosmicWire')
$wireDeclarations = foreach ($file in (Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs')) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    if (-not ($wireNames | Where-Object { $text -match ('\bclass\s+' + $_ + '\b') })) { continue }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text)
    foreach ($node in $tree.GetRoot().DescendantNodes()) {
        if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -or $node.Identifier.ValueText -notin $wireNames) { continue }
        $fields = @($node.Members | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            $_.Modifiers.ValueText -contains 'const' -and $_.Declaration.Type.ToString() -eq 'byte'
        } | ForEach-Object { $_.ToFullString() })
        'internal static class ' + $node.Identifier.ValueText + ' { ' + ($fields -join "`n") + ' }'
    }
}
Add-Content -LiteralPath $generated -Value ("namespace EtgMultiplayer {`n" + ($wireDeclarations -join "`n") + "`n}")
$compiler = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$exe = Join-Path $out 'ReceiveFairnessTests.exe'
$arguments = @('-nologo','-noconfig','-utf8output','-langversion:5','-optimize+',"-out:$exe",
    "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll",
    "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll",
    $generated,(Join-Path $inputs.FullName 'ReceiveFairnessTests.cs'))
$arguments += @($full | ForEach-Object { Join-Path $inputs.FullName $_ })
if ($QueueAudit) { $arguments += @('-define:QUEUE_AUDIT',(Join-Path $inputs.FullName 'FakeBridgeExports.cs')) }
if ($Adapter) {
    $fixture = [IO.File]::ReadAllText((Join-Path $inputs.FullName 'SendBoundaryTests.cs'))
    $fixture = $fixture.Replace('internal static class Time', 'internal static partial class Time').
        Replace('internal sealed class Peer', 'internal sealed partial class Peer')
    $fixturePath = Join-Path $out 'SendBoundaryFixture.cs'
    [IO.File]::WriteAllText($fixturePath, $fixture, [Text.UTF8Encoding]::new($false))
    $arguments = @($arguments | Where-Object { $_ -ne (Join-Path $inputs.FullName 'ReceiveFairnessTests.cs') })
    $arguments += @('-define:FULL_SUITE','-main:EtgMultiplayer.ReceiveAdapterEntry', $fixturePath)
    $arguments += @('ReceiveAdapterTests.cs','V01RecoveryTests.cs','FakeBridgeExports.cs') |
        ForEach-Object { Join-Path $inputs.FullName $_ }
}
$log = @(& $compiler @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
Set-Content -LiteralPath (Join-Path $out 'compile.log') -Value $log -Encoding utf8
$testExit = $null
if ($compileExit -eq 0) {
    $log = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    Set-Content -LiteralPath (Join-Path $out 'run.log') -Value $log -Encoding utf8
}
$log | Where-Object { $_ -match '^(PASS|FAIL|SUMMARY|AUDIO_PUMP_BACKLOG)' -or $compileExit -ne 0 } | Write-Output
function Identity($path) {
    $file = Get-Item -LiteralPath $path
    [ordered]@{path=$file.FullName}
}
[ordered]@{status=$(if ($compileExit -eq 0 -and $testExit -eq 0) {'PASS'} else {'FAIL'});
    compileExit=$compileExit;testExit=$testExit;command=@($compiler)+$arguments;runCommand=@($exe);
    inputs=@($paths | ForEach-Object { Identity $_ });
    nativeUnityExecution=$false;nativeTransport=$false;actualManagedAdapter=[bool]($Adapter -or $QueueAudit);deterministicClock=$true} |
    ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "RECEIVE_FAIRNESS $out"
if ($compileExit -ne 0 -or $testExit -ne 0) { throw 'Receive fairness regression failed; evidence retained.' }
