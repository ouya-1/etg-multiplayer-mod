#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$tmp = Join-Path $env:TEMP ('etgm-b1-unit-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
New-Item -ItemType Directory -Path $tmp -Force | Out-Null
try {
    function Extract-Method([string]$path, [string]$sigRegex) {
        $text = [IO.File]::ReadAllText($path)
        $m = [regex]::Matches($text, '(?ms)^        ' + $sigRegex + '.*?^        \}')
        if ($m.Count -ne 1) { throw "METHOD_NOT_UNIQUE: $sigRegex in $path (count=$($m.Count))" }
        return $m[0].Value
    }

    $policySrc = Join-Path $root 'src/EtgMultiplayerReadinessPolicy.cs'
    $midRunSrc = Join-Path $root 'src/EtgMultiplayerMidRunJoin.cs'
    $trapSrc   = Join-Path $root 'src/EtgMultiplayerChallengePlaceables.cs'
    $tpSrc     = Join-Path $root 'src/EtgMultiplayerMasteryHiddenFloor.cs'
    $testCs    = Join-Path $root 'tests/Batch1ReadinessTrapTpTests.cs'

    $extracted = @(
        (Extract-Method $midRunSrc 'private ClientGameplayReadiness ComputeClientGameplayReadiness\('),
        (Extract-Method $trapSrc   'public static bool RoomChallengeTrapNearRoom\('),
        (Extract-Method $tpSrc     'private static bool TeleporterSetReturnActivePrefix\(')
    ) -join "`n`n"

    $harness = Join-Path $tmp 'Batch1Extracted.cs'
    $stub = @"
using System;
using System.Collections.Generic;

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
        public bool clientRecoveryRequired, clientHostResumeRequired, clientHotJoinWarpPending, localMidRunGhostWaiting;
        public bool TestExplicitFloorReady, TestFloorEstablished;
        public Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private Dictionary<BasicTrapController, object> challengeFlameTraps = new Dictionary<BasicTrapController, object>();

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
    & $csc /nologo /langversion:5 /target:exe /out:$exe $policySrc $harness $testCs
    if ($LASTEXITCODE -ne 0) { throw "CSC_FAILED: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "TEST_FAILED: $LASTEXITCODE" }
}
finally {
    Remove-Item -LiteralPath $tmp -Recurse -Force -ErrorAction SilentlyContinue
}
