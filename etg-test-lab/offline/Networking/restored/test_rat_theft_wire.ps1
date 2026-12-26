Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $Root 'src') -Recurse -File -Force -Filter $FileName |
        Where-Object Name -eq $FileName)
    if ($hits.Count -ne 1) { throw "Expected one $FileName under src, found $($hits.Count)" }
    $hits[0].FullName
}

$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$wireFile = Resolve-EtgmSrc $root 'EtgMultiplayerRatTheftWire.cs'
$rulesFile = Resolve-EtgmSrc $root 'EtgMultiplayerMasteryHiddenFloorRules.cs'

. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root 'src')
$plugin = $index.Compilation.GetTypeByMetadataName('EtgMultiplayer.EtgMultiplayerPlugin')
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@()).Invoke($plugin,[object[]]@())
$hostCode = foreach ($name in 'HostRatTheftEntry','RatTheftTailState','TickRatTheft','BroadcastRatTheftVisual') {
    $member = $members | Where-Object Name -CEQ $name
    $member.DeclaringSyntaxReferences[0].GetSyntax([Threading.CancellationToken]::None).ToString()
}

$testCode = @'
using System;
using System.Collections.Generic;
using System.Text;
using EtgMultiplayer;

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 255;
    }
}

public class RatTheftWireSelfTest
{
    // Exercise the host completion path through the real wire writer and reader.
    // The independent hidden-drop sweep stays on cooldown.
    /* HOST_MEMBERS */
    struct Vector2 {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
    class GameObject {
        public GameObject transform { get { return this; } }
        public Vector2 position;
        public bool activeInHierarchy = true;
    }
    class PickupObject {
        public static bool ItemIsBeingTakenByRat = false;
        public GameObject gameObject = new GameObject();
        public bool enabled = true;
    }
    class NetPickup {
        public int netId;
        public PickupObject pickup;
        public bool claimed, pendingGroundAlignment;
    }
    class GameManager {
        public static bool HasInstance = false;
        public static GameManager Instance = null;
        public bool IsLoadingLevel = false;
        public GameManager Dungeon = null, data = null;
    }
    static class Dungeon { public static bool IsGenerating = false; }
    static class Time { public static float unscaledDeltaTime = 0.01f; }
    static System.Reflection.FieldInfo PickupBeingEyedByRatField = null;
    const byte ProtocolRevision = WireProtocol.Revision;
    bool IsClient = false, sessionStarted = true, hosting = true;
    readonly RatTheftTailState ratTheftTailState = new RatTheftTailState { hostRatTheftSweepTimer = 1f };
    readonly Dictionary<int, HostRatTheftEntry> activeHostRatThefts = new Dictionary<int, HostRatTheftEntry>();
    readonly Dictionary<int, NetPickup> netPickupsById = new Dictionary<int, NetPickup>();
    void EnsureRatRingFloorLedger() {}
    void LogBoth(string message) {}
    bool ShouldAllowHostRatTheft(NetPickup entry) { throw new Exception(); }
    bool EvaluateHostRatTheftForHiddenDrop(GameManager gm, NetPickup entry) { throw new Exception(); }
    object HostDriveHiddenDropRatTheft(NetPickup entry) { throw new Exception(); }
    void StartCoroutine(object routine) { throw new Exception(); }
    byte[] packet;
    void BroadcastWorldPacket(byte[] data) { packet = data; }
    void CommitHostPickup(NetPickup entry, byte slot) {
        Require(slot == 255 && !entry.claimed, "single rat claim");
        entry.claimed = true;
    }
    void CheckNoteCell(GameObject rat, int x, int y) {
        var entry = netPickupsById[42] = new NetPickup { netId = 42 };
        activeHostRatThefts[42] = new HostRatTheftEntry {
            netId = 42, entry = entry, ratInstance = rat, position = new Vector2(12.25f, 5.75f),
            targetName = "AK-47", usedRing = true
        };
        TickRatTheft();
        RatTheftVisualWire.Frame frame;
        Require(RatTheftVisualWire.TryRead(packet, ProtocolRevision, out frame), "host completion wire");
        Require(frame.Kind == RatTheftVisualWire.KindComplete && frame.NetId == 42 && entry.claimed &&
            frame.Flags == RatTheftVisualWire.FlagUsedRing && frame.TargetItemName == "AK-47", "completion fields");
        Require(Math.Floor(frame.X) == x && Math.Floor(frame.Y) == y,
            "taunt note expected cell " + x + "," + y + " but received " + frame.X + "," + frame.Y);
    }

    private static void Require(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
    }

    public static void Run()
    {
        new RatTheftWireSelfTest().CheckNoteCell(new GameObject { position = new Vector2(11.75f, 5.75f) }, 11, 5);
        new RatTheftWireSelfTest().CheckNoteCell(new GameObject { position = new Vector2(12.25f, 6.75f) }, 12, 6);
        new RatTheftWireSelfTest().CheckNoteCell(null, 12, 5);

        // 1. TrackPickup host allowance rules
        Require(RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, false, false),
            "Host public drop should be stealable");
        Require(RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, true, true, false, false),
            "Host player-dropped owned item should be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, true, false, false, false),
            "Host hidden personal non-dropped loot must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            false, true, 0, false, false, false, false, true, false, false),
            "Client must NEVER allow local rat theft on tracked pickups");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 1, false, false, false, false, false, false, false),
            "Pedestal pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, true, false, false, true, false, false),
            "Selling pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, true, false, false, false, false),
            "Rainbow chest pickup must NOT be stealable");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, true, false),
            "Native IgnoredByRat item must remain ignored");
        Require(!RatTheftRules.ShouldAllowHostRatTheftOnTrackedPickup(
            true, true, 0, false, false, false, false, false, false, true),
            "Rat ring replacement must remain ignored by rat");

        // 2. Rat ring floor charge ledger rules
        Require(!RatTheftRules.HasUnusedRatRingCharge(0, 0), "0 rings -> no charge");
        Require(RatTheftRules.HasUnusedRatRingCharge(1, 0), "1 ring, 0 used -> has charge");
        Require(!RatTheftRules.HasUnusedRatRingCharge(1, 1), "1 ring, 1 used -> exhausted");
        Require(RatTheftRules.HasUnusedRatRingCharge(2, 1), "2 rings, 1 used -> 1 remaining");
        Require(!RatTheftRules.HasUnusedRatRingCharge(2, 2), "2 rings, 2 used -> exhausted");

        // 3. Wire round-trip: Start, Cancel, Complete (including UTF-8 Chinese name + FlagUsedRing)
        byte rev = WireProtocol.Revision;
        byte[] startPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 42, 12.5f, -3.25f, "AK-47");
        Require(startPkt != null, "Start packet written");
        RatTheftVisualWire.Frame frame;
        Require(RatTheftVisualWire.TryRead(startPkt, rev, out frame), "Start packet parsed");
        Require(frame.Kind == RatTheftVisualWire.KindStart && frame.Flags == 0 && frame.NetId == 42
            && frame.X == 12.5f && frame.Y == -3.25f && frame.TargetItemName == "AK-47", "Start fields match");

        byte[] cancelPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindCancel, 0, 42, 12.5f, -3.25f, "");
        Require(cancelPkt != null && cancelPkt.Length == RatTheftVisualWire.HeaderSize, "Cancel packet minimal size");
        Require(RatTheftVisualWire.TryRead(cancelPkt, rev, out frame) && frame.Kind == RatTheftVisualWire.KindCancel
            && frame.TargetItemName == "", "Cancel fields match");

        byte[] completePkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete,
            RatTheftVisualWire.FlagUsedRing, 99, 100.0f, 55.5f, "机智的老鼠戒指");
        Require(completePkt != null && RatTheftVisualWire.TryRead(completePkt, rev, out frame), "Complete UTF-8 parsed");
        Require(frame.Kind == RatTheftVisualWire.KindComplete && frame.Flags == RatTheftVisualWire.FlagUsedRing
            && frame.NetId == 99 && frame.TargetItemName == "机智的老鼠戒指", "Complete UTF-8 fields match");

        // Long UTF-8 name truncation on safe boundary
        string longCn = new string('鼠', 60); // 180 UTF-8 bytes > 128
        byte[] truncPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete, 0, 7, 1f, 2f, longCn);
        Require(truncPkt != null && truncPkt.Length <= RatTheftVisualWire.HeaderSize + RatTheftVisualWire.MaxNameBytes,
            "Truncated packet within max size");
        Require(RatTheftVisualWire.TryRead(truncPkt, rev, out frame) && frame.TargetItemName.Length == 42,
            "Truncated UTF-8 preserves valid Chinese characters (42*3=126 <= 128)");
        Require(!frame.TargetItemName.Contains("�"), "Truncated UTF-8 contains no replacement character");

        string boundaryName = new string('A', 127) + "鼠";
        byte[] boundaryPkt = RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindComplete, 0, 8, 1f, 2f, boundaryName);
        Require(boundaryPkt != null && RatTheftVisualWire.TryRead(boundaryPkt, rev, out frame)
            && frame.TargetItemName == new string('A', 127),
            "Truncation drops the incomplete multibyte character at the 128-byte boundary");

        // Malformed packets rejected
        Require(RatTheftVisualWire.Write(rev, 0, 0, 1, 0f, 0f, "") == null, "Kind 0 rejected");
        Require(RatTheftVisualWire.Write(rev, 4, 0, 1, 0f, 0f, "") == null, "Kind 4 rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 2, 1, 0f, 0f, "") == null, "Bad flags rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 0, 0f, 0f, "") == null, "NetId 0 rejected");
        Require(RatTheftVisualWire.Write(rev, RatTheftVisualWire.KindStart, 0, 1, float.NaN, 0f, "") == null, "NaN rejected");
        byte[] badRev = (byte[])startPkt.Clone();
        badRev[7] = (byte)(rev - 1);
        Require(!RatTheftVisualWire.IsCompletePacket(badRev, rev), "Wrong revision rejected");
        byte[] badLen = new byte[startPkt.Length - 1];
        Array.Copy(startPkt, badLen, badLen.Length);
        Require(!RatTheftVisualWire.IsCompletePacket(badLen, rev), "Truncated wire packet rejected");
        byte[] badUtf8 = (byte[])startPkt.Clone();
        badUtf8[20] = 1;
        badUtf8[21] = 0;
        badUtf8[22] = 0x80;
        Require(!RatTheftVisualWire.IsCompletePacket(badUtf8, rev), "Invalid UTF-8 payload rejected");

        // 4. Remote peer rat-block rule
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 50f, false, false, 0, false),
            "Remote peer within 10 tiles blocks rat");
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, true, false, 0, false),
            "Remote peer in same room blocks rat");
        Require(MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, false),
            "Remote peer in connected room blocks on retry");
        Require(!MasteryHiddenFloorRules.ShouldBlockRatTheftForRemotePeer(true, true, true, 400f, false, true, 1, true),
            "TV in connected room does not block on retry (matches vanilla)");
    }
}
'@

$tmpDir = Join-Path $env:TEMP ("etgm-rat-theft-test-" + [Guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $tmpDir -Force | Out-Null
try {
    $testFile = Join-Path $tmpDir 'RatTheftWireSelfTest.cs'
    Set-Content -Path $testFile -Value ($testCode.Replace('/* HOST_MEMBERS */', ($hostCode -join [char]10))) -Encoding UTF8
    Add-Type -Path @($wireFile, $rulesFile, $testFile) -CompilerOptions '/langversion:5','/nowarn:0649'
    [RatTheftWireSelfTest]::Run()
    Write-Host "RAT_THEFT_WIRE_TESTS_PASSED"
} finally {
    Remove-Item -Path $tmpDir -Recurse -Force -ErrorAction SilentlyContinue
}
