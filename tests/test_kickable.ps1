param([ValidateSet('None','ClientKick','Identity','Range','Scope','World','Supersession','BreakPosition','BreakGoop','GenericBreakPosition','ReplayBudget',
    'PendingAck','QueueDispatch','QueueEpoch','QueueFloor','QueueGeneration','StaleLedger','Reserved','BreakSelection','BreakSafe','BreakCachedFrame','RemoteSafeBreak','RemoteBodyMask','RemoteMinorPreCollision')]
    [string]$Mutation='None',
    [string]$NativeRoot='C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled')
$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$out=Join-Path $project ('build/kickable-'+(Get-Date -Format 'yyyyMMdd-HHmmss-fff')+'-'+$Mutation)
$inputs=Join-Path $out 'inputs'
$null=New-Item -ItemType Directory -Path $inputs
$files=@('src/EtgMultiplayerKickable.cs','src/EtgMultiplayerKickableWire.cs','src/EtgMultiplayerEnvironment.cs','src/EtgMultiplayerFireplace.cs',
    'src/EtgMultiplayerTransactionLedger.cs','src/EtgMultiplayerProtocol.cs','tests/KickableTests.cs','tests/KickableRemoteCollisionTests.cs','tests/KickableQueueBoundaryStubs.cs','tests/test_kickable.ps1')
foreach($relative in $files) {
    $dest=Join-Path $inputs ([IO.Path]::GetFileName($relative))
    Copy-Item -LiteralPath (Join-Path $project $relative) -Destination $dest
}
$source=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerKickable.cs'))
$wire=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerKickableWire.cs'))
$envSource=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerEnvironment.cs'))
$protocol=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
$revision=[regex]::Match($protocol,'public const byte Revision = (\d+);').Groups[1].Value
if(-not $revision) { throw 'Missing protocol revision' }
$fixture=[IO.File]::ReadAllText((Join-Path $inputs 'KickableTests.cs')).Replace('/*REVISION*/99',$revision)
$parts=[Collections.Generic.List[string]]::new()
$fireplaceSource=[IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerFireplace.cs'))
$waitConstant=[regex]::Match($fireplaceSource,'(?m)^        private const float FireplacePositionWaitSeconds = [^\r\n]+;')
if(-not $waitConstant.Success) { throw 'Missing fireplace position wait constant' }
$parts.Add($waitConstant.Value)
$trapRefresh=[regex]::Match($envSource,'(?m)^        private const float TrapIndexRefreshSeconds = [^\r\n]+;')
if(-not $trapRefresh.Success) { throw 'Missing trap index refresh constant' }
$parts.Add($trapRefresh.Value)
foreach($name in @('PendingEnvironmentRequest','HostEnvironmentQueue')) {
    $match=[regex]::Match($envSource,"(?ms)^        private sealed class $name\r?\n        \{.*?^        \}")
    if(-not $match.Success) { throw "Missing queue class $name" };$parts.Add($match.Value)
}
$match=[regex]::Match($envSource,'(?ms)^        private readonly List<HostEnvironmentQueue>.*?(?=^        private const byte MsgEnvironmentAck)')
if(-not $match.Success) { throw 'Missing queue fields' };$parts.Add($match.Value)
foreach($name in @('HandleEnvironmentRequest','TickHostEnvironmentRequests','HostEnvironmentQueueFor','TryApplyQueuedEnvironmentTrapRequest')) {
    $match=[regex]::Match($envSource,"(?ms)^        private [^\r\n]*\b$name\([^\r\n]*\)\r?\n        \{.*?^        \}")
    if(-not $match.Success) { throw "Missing method $name" };$parts.Add($match.Value)
}
$queue=$parts -join "`r`n"
# Extract the actual minor replay body, keeping the external lookup/native boundary stubbed.
$replay=[regex]::Match($envSource,'(?ms)^        private bool TryReplayEnvironmentState\(byte\[\] packet\)\r?\n        \{.*?^        \}')
if(-not $replay.Success) { throw 'Missing environment replay method' }
$minor=[regex]::Match($replay.Value,'(?ms)^                    MinorBreakable minor = \(MinorBreakable\)target;\r?\n(?<body>.*?)^                    return minor.IsBroken;')
if(-not $minor.Success) { throw 'Missing minor replay body' }
$minorSource="private bool ReplayMinorForTest(MinorBreakable minor, Vector2 position) {`r`n"+$minor.Groups['body'].Value+"return minor.IsBroken; }"
foreach($contract in @('InstallKickableHooks(harmony);','TickKickables(dt);','ClearKickables();','HandleKickableState(packet);',
    'plugin.CaptureKickableBreak(__instance);','int kickable = KickableEnvironmentId(component);')) {
    if(-not $envSource.Contains($contract)) { throw "Missing integration $contract" }
}
$from='';$to='';$expected=''
switch($Mutation) {
    ClientKick { $from='!plugin.sessionStarted || !plugin.IsClient';$to='true';$expected='FAIL: client never runs native kick' }
    Identity { $from='return binding == null ? 0 : binding.id;';$to='return binding == null ? 0 : ComputeEnvironmentId(EnvironmentMinor, component);';$expected='FAIL: authored identity survives movement' }
    Range { $from='binding.item.GetDistanceToPoint(position) >= 1f';$to='binding.item.GetDistanceToPoint(position) > 1f';$expected='FAIL: strict range boundary' }
    Scope { $from='requestedKickable = previous;';$to='';$expected='FAIL: success releases direction scope' }
    World { $from='gm.Dungeon == binding.dungeon';$to='true';$expected='FAIL: old world binding rejected' }
    Supersession { $from='&& ((previous.Flags & Broken) == 0 || (next.Flags & Broken) != 0)';$to='';$expected='FAIL: broken cannot become alive' }
    BreakPosition { $from='PositionKickable(binding, new Vector3(value.X, value.Y, value.Z));';$to='';$expected='FAIL: authoritative pose without client physics' }
    BreakGoop { $from='binding.minor.goopsOnBreak = false;';$to='';$expected='FAIL: delayed break cannot produce duplicate gameplay goop' }
    GenericBreakPosition { $from='PositionKickable(binding, new Vector3(position.x, position.y, snapshot.value.Z));';$to='';$expected='FAIL: generic break arriving first uses authoritative final position' }
    ReplayBudget { $from='budget = 16;';$to='budget = 17;';$expected='FAIL: client replay obeys sixteen-operation frame budget' }
    PendingAck { $from='ledger.Admit(txn, fireplace || kickable || torch';$to='ledger.Admit(txn, kickable ? EnvironmentAckApplied : fireplace || kickable || torch';$expected='FAIL: pending duplicate not acknowledged as executed' }
    QueueDispatch { $from='byte answer = ApplyKickableRequest(request.packet, request.slot);';$to='byte answer = EnvironmentAckApplied;';$expected='FAIL: queue uses native kick dispatcher' }
    QueueEpoch { $from='request.epoch != sessionEpoch';$to='false';$expected='FAIL: queued identity rejected epoch' }
    QueueFloor { $from='request.floor != hostFloorCounter';$to='false';$expected='FAIL: queued identity rejected floor' }
    QueueGeneration { $from='queue.connection.connectionGeneration != request.connectionGeneration';$to='false';$expected='FAIL: queued identity rejected generation' }
    StaleLedger { $from='queue.connection.environmentLedger.Update(request.txn, EnvironmentAckUnknown);';$to='';$expected='FAIL: stale duplicate remains terminal' }
    BreakSelection { $from='binding.minor.breakAnimName = clip.name;';$to='';$expected='FAIL: terminal sprite selects native break clip 359' }
    BreakSafe { $from='binding.minor.explodesOnBreak = !safe && binding.explodesOnBreak;';$to='binding.minor.explodesOnBreak = binding.explodesOnBreak;';$expected='FAIL: terminal clip preserves authored or safe break branch 360' }
    BreakCachedFrame { $from='binding.minor.IsBroken && binding.item.sprite.hasOffScreenCachedUpdate';$to='false';$expected='FAIL: offscreen terminal captures native cached break frame' }
    Reserved { $from='|| packet[27] != 0 || BitConverter.ToUInt32(packet, 36) != 0';$to='';$expected='FAIL: invalid state field 27' }
    RemoteSafeBreak { $from='__instance.RollingDestroysSafely && (peer.remoteGunState & 8) != 0';$to='false';$expected='FAIL: remote roll selects native safe break semantics' }
    RemoteMinorPreCollision { $from='|| !plugin.IsRemoteTargetBody(otherRigidbody)) return true;';$to='|| true) return true;';$expected='FAIL: remote proxy cannot break non-barrel in either native callback order: remoteFirst=True' }
    RemoteBodyMask { $from='~CollisionMask.LayerToMask('; $to='~CollisionMask.LayerToMask('; $expected='FAIL: native layer matrix limits remote ground to barrel obstacle layers: LowObstacle' }
}
if($Mutation -ne 'None' -and $Mutation -ne 'RemoteBodyMask') {
    if($source.Contains($from)) { $source=$source.Replace($from,$to) }
    elseif($wire.Contains($from)) { $wire=$wire.Replace($from,$to) }
    elseif($queue.Contains($from)) { $queue=$queue.Replace($from,$to) }
    else { throw "Missing mutation anchor $Mutation" }
}
$fixture=$fixture.Replace('// QUEUE_SOURCE',$queue).Replace('// MINOR_REPLAY_SOURCE',$minorSource)
[IO.File]::WriteAllText((Join-Path $out 'Kickable.cs'),$source)
[IO.File]::WriteAllText((Join-Path $out 'KickableWire.cs'),$wire)
[IO.File]::WriteAllText((Join-Path $out 'KickableTests.cs'),$fixture)
$csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe=Join-Path $out 'kickable.exe'
$native=[IO.File]::ReadAllText((Join-Path $NativeRoot 'KickableObject.cs'))
$collision=[regex]::Match($native,'(?ms)^\tprivate void OnCollision\(CollisionData collision\)\r?\n\t\{.*?^\t\}')
if(-not $collision.Success) { throw 'Missing native barrel collision method' }
$nativeMinor=[IO.File]::ReadAllText((Join-Path $NativeRoot 'MinorBreakable.cs'))
$minorPre=[regex]::Match($nativeMinor,'(?ms)^\tprivate void OnPreCollision\(.*?^\t\}')
$nativePhysics=[IO.File]::ReadAllText((Join-Path $NativeRoot 'PhysicsEngine.cs'))
$dispatch=[regex]::Match($nativePhysics,'(?ms)^\t{5}SkipCollision = false;\r?\n\t{5}PendingCastResult = result;.*?^\t{5}if \(SkipCollision\)\r?\n\t{5}\{.*?^\t{5}\}')
if(-not $minorPre.Success -or -not $dispatch.Success) { throw 'Missing native minor/physics pre collision path' }
$nativeSource='using UnityEngine; public partial class KickableObject {'+$collision.Value+'} public partial class MinorBreakable {'+$minorPre.Value+'} public static partial class PhysicsEngine { public static object RunNativePreCollision(SpeculativeRigidbody rigidbody,PixelCollider collider,SpeculativeRigidbody speculativeRigidbody,PixelCollider otherCollider) { object result=new object();'+$dispatch.Value+'return result; }}'
[IO.File]::WriteAllText((Join-Path $out 'NativeCollision.cs'),$nativeSource)
$targets=[IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerTargets.cs'))
if($Mutation -eq 'RemoteBodyMask') {
    $targets=[regex]::Replace($targets,'~CollisionMask.LayerToMask\(\s*CollisionLayer.LowObstacle, CollisionLayer.HighObstacle\)','int.MaxValue')
}
$ground=[regex]::Match($targets,'body.PixelColliders.Add\((new PixelCollider \{.*?\})\);',[Text.RegularExpressions.RegexOptions]::Singleline)
$eligible=[regex]::Match($targets,'(?ms)^        private bool IsRemoteTargetEligible\(.*?^        \}')
$targetBody=[regex]::Match($targets,'(?ms)^        private bool IsRemoteTargetBody\(.*?^        \}')
if(-not $ground.Success -or -not $eligible.Success -or -not $targetBody.Success) { throw 'Missing remote collision construction/eligibility.' }
$nativePixels=[IO.File]::ReadAllText((Join-Path $NativeRoot 'PixelCollider.cs'))
$pairing=[regex]::Match($nativePixels,'(?ms)^\tpublic bool CanCollideWith\(PixelCollider otherCollider.*?^\t\}')
if(-not $pairing.Success) { throw 'Missing native pixel collider pairing.' }
$targetSource='using System;using UnityEngine;public partial class PixelCollider {'+$pairing.Value+'} namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { private static PixelCollider NewRemoteGroundCollider() { return '+$ground.Groups[1].Value+'; }'+$eligible.Value+$targetBody.Value+'}}'
[IO.File]::WriteAllText((Join-Path $out 'TargetCollision.cs'),$targetSource)
foreach($file in @('CollisionLayer.cs','CollisionLayerMatrix.cs')) { Copy-Item -LiteralPath (Join-Path $NativeRoot $file) -Destination (Join-Path $out $file) }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'KickableTargetCollisionTests.cs') -Destination (Join-Path $inputs 'KickableTargetCollisionTests.cs')
$compile=& $csc /nologo /utf8output /langversion:5 "/out:$exe" (Join-Path $out 'Kickable.cs') (Join-Path $out 'KickableWire.cs') (Join-Path $out 'KickableTests.cs') (Join-Path $out 'NativeCollision.cs') (Join-Path $out 'TargetCollision.cs') (Join-Path $out 'CollisionLayer.cs') (Join-Path $out 'CollisionLayerMatrix.cs') (Join-Path $inputs 'KickableRemoteCollisionTests.cs') (Join-Path $inputs 'KickableQueueBoundaryStubs.cs') (Join-Path $inputs 'KickableTargetCollisionTests.cs') (Join-Path $inputs 'EtgMultiplayerTransactionLedger.cs') 2>&1
$compile|Set-Content -LiteralPath (Join-Path $out 'compile.txt') -Encoding utf8
if($LASTEXITCODE -ne 0) { $compile|Write-Output;throw "Kickable fixture compile failed: $out" }
$result=& $exe 2>&1
$exit=$LASTEXITCODE
$result|Set-Content -LiteralPath (Join-Path $out 'result.txt') -Encoding utf8
$pass=if($Mutation -eq 'None') { $exit -eq 0 } else { $exit -ne 0 -and ($result -join "`n").Contains($expected) }
[ordered]@{pass=$pass;mutation=$Mutation;expected=$expected;nativeUnityExecution=$false;exitCode=$exit;revision=[int]$revision}|
    ConvertTo-Json|Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if(-not $pass) { $result|Write-Output;throw "Kickable test failed: $out" }
$result|Write-Output
Write-Output "PASS $Mutation evidence=$out"
