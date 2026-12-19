#requires -Version 7.0
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tmp = Join-Path $env:TEMP ('etgm-b1-unit-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null
try {
    . (Join-Path $root 'tools/test_input_index.ps1')
    $sources = foreach ($file in Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Filter '*.cs') {
        $path = (Get-TestInputPlainItem $file.FullName).FullName
        @{ Path=$path; Text=[IO.File]::ReadAllText($path) }
    }
    # These types only let the source index bind native parameter names; the executable uses its own fixture types.
    $bindings = @{ Path='Batch1BindingTypes.cs'; Text=@'
namespace Dungeonator { public class RoomHandler {} }
public class GameManager {}
public class BasicTrapController {}
public class TeleporterController {}
'@ }
    $index = New-TestInputIndex -VirtualSource (@($sources) + $bindings)
    $owner = 'EtgMultiplayer.EtgMultiplayerPlugin'
    $ids = @(
        "M:$owner.ComputeClientGameplayReadiness(EtgMultiplayer.EtgMultiplayerPlugin.ReadinessBlockMask@)"
        "M:$owner.RoomChallengeTrapNearRoom(GameManager,Dungeonator.RoomHandler,BasicTrapController)"
        "M:$owner.TeleporterSetReturnActivePrefix(TeleporterController)"
        "M:$owner.IsRegularBasicTrap(BasicTrapController)"
        "F:$owner.ChallengeTrapPhase"
    )
    $extracted = (New-TestProjection -Index $index -MemberIds $ids).Code
    $flowSource = [IO.File]::ReadAllText((Resolve-EtgmSrc $root 'EtgMultiplayerMidRunJoin.cs'))
    $flowMethod = [regex]::Matches($flowSource, '(?ms)^        internal ClientGameplayReadiness ComputeClientGameplayReadiness\(Port port, out ReadinessBlockMask mask\).*?^        \}')
    if ($flowMethod.Count -ne 1) { throw 'Missing unique readiness flow' }
    $flow = $flowMethod[0].Value.Replace('ComputeClientGameplayReadiness(Port port,', 'ComputeClientGameplayReadiness(EtgMultiplayerPlugin port,')
    $policySrc = Resolve-EtgmSrc $root 'EtgMultiplayerReadinessPolicy.cs'
    $warpSrc = Resolve-EtgmSrc $root 'EtgMultiplayerMidRunJoinWarpIntentCore.cs'
    $testCs = Join-Path $root 'etg-test-lab/offline/World/Batch1ReadinessTrapTpTests.cs'
    $harness = Join-Path $tmp 'Batch1Extracted.cs'
    $stub = @"
using System;
using System.Collections.Generic;
using System.Reflection;

static class AccessTools
{
    public static FieldInfo Field(Type type, string name)
    {
        return type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
    }
}

public class RoomHandler
{
    public List<RoomHandler> connectedRooms = new List<RoomHandler>();
}

public class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public bool IsLoadingLevel;
    public bool LocalNearRoom;
    public bool PlayerIsNearRoom(RoomHandler room) { return LocalNearRoom; }
}

public class BasicTrapController
{
    public enum TriggerMethod { PlaceableFootprint, Timer, Script }
    public enum State { Ready, Triggered, Active, Resetting }
    public TriggerMethod triggerMethod;
    public State m_state;
}

public class ProjectileTrapController : BasicTrapController { }

public class TeleporterController
{
    public object portalVFX;
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public enum LinkState { Disconnected, Connecting, Connected }
        public enum ClientGameplayReadiness { Handshaking, LoadingFloor, RestoringState, GhostWait, Ready }
        [Flags]
        public enum ReadinessBlockMask { None = 0, FloorMismatch = 1, RecoveryPending = 2, ExplicitFloorPending = 4, WarpPending = 8 }
        public class Peer { public RoomHandler Room; }

        public bool IsClient, sessionStarted, TransportReady, HasManualPeer;
        public LinkState link;
        public int mySlot, myFloor, lastFollowedFloor;
        public object clientLoadingFloor, currentFloorDescriptor;
        internal sealed class FloorDescriptor { public bool restart = false, resume = false; public int generation = 0; public byte lobbyMembers = 0; }
        private readonly MidRunJoinWarpIntentCore midRunJoinWarpIntent = new MidRunJoinWarpIntentCore();
        public bool clientRecoveryRequired, clientHostResumeRequired, localMidRunGhostWaiting;
        public bool TestExplicitFloorReady, TestFloorEstablished;
        public Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private Dictionary<BasicTrapController, object> challengeFlameTraps = new Dictionary<BasicTrapController, object>();

        private EtgMultiplayerPlugin MidRunJoin { get { return this; } }
        private EtgMultiplayerPlugin MidRunPort { get { return this; } }
        private bool SessionStarted { get { return sessionStarted; } }
        private bool Connected { get { return TransportReady && HasManualPeer && link == LinkState.Connected; } }
        private int LocalSlot { get { return mySlot; } }
        private bool LoadingClientFloor { get { return clientLoadingFloor != null; } }
        private object CurrentFloor { get { return currentFloorDescriptor; } }
        private int FollowedFloor { get { return lastFollowedFloor; } }
        private int LocalFloor { get { return myFloor; } }
        private bool RecoveryPending { get { return clientRecoveryRequired || clientHostResumeRequired; } }
        private bool ExplicitFloorPending { get { return !ExplicitFloorRecoveryReady() && !ClientFloorEstablished(); } }
$flow

        private bool ExplicitFloorRecoveryReady() { return TestExplicitFloorReady; }
        private bool ClientFloorEstablished() { return TestFloorEstablished; }
        private RoomHandler ResolveRemoteRoom(Peer peer) { return peer != null ? peer.Room : null; }

        public ClientGameplayReadiness TestComputeReadiness(out ReadinessBlockMask mask)
        {
            return ComputeClientGameplayReadiness(out mask);
        }

        public static bool TestTeleporterSetReturnActive(TeleporterController tp)
        {
            return TeleporterSetReturnActivePrefix(tp);
        }

$extracted
    }
}
"@
    [IO.File]::WriteAllText($harness, $stub, [Text.UTF8Encoding]::new($false))
    $exe = Join-Path $tmp 'Batch1Tests.exe'
    & $csc /nologo /langversion:5 /target:exe /out:$exe $policySrc $warpSrc $harness $testCs
    if ($LASTEXITCODE -ne 0) { throw "CSC_FAILED: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "TEST_FAILED: $LASTEXITCODE" }
}
finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
