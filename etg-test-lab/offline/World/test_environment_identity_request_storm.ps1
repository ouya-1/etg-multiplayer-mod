#requires -Version 7.0
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))

$stormSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerEnvironmentIdentityStormCore.cs') -Raw
$rulesSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerEnvironmentRefactorRules.cs') -Raw
$indexSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerEnvironmentIdentityIndex.cs') -Raw
$reqSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerEnvironmentRequests.cs') -Raw
$envSource = Get-Content -LiteralPath (Join-Path $root 'src/World/EtgMultiplayerEnvironment.cs') -Raw

# Static wiring checks
if ($envSource -notmatch 'ResetEnvironmentIdentityStorm\(\);') {
    throw 'Expected ResetEnvironmentIdentityStorm() in ClearEnvironmentState()'
}
if ($indexSource -notmatch 'MergeStaticMinorBreakables\(\)' -or $indexSource -notmatch 'MergeStaticMajorBreakables\(\)') {
    throw 'Expected StaticReferenceManager breakable merge in EtgMultiplayerEnvironmentIdentityIndex.cs'
}

$stormBody = $stormSource -replace '(?m)^using [^\r\n]+;\r?\n?', ''
$rulesBody = $rulesSource -replace '(?m)^using [^\r\n]+;\r?\n?', ''

Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$parseOpts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Extract-PluginMembers([string]$source, [string[]]$names) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $parseOpts).GetRoot()
    if ($tree.ContainsDiagnostics) { throw "Parse error: $($tree.GetDiagnostics())" }
    $plugin = $tree.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    } | Select-Object -First 1
    foreach ($name in $names) {
        $matches = @($plugin.Members | Where-Object {
            if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
                $_.Declaration.Variables.Identifier.ValueText -ccontains $name
            } else {
                $_.Identifier.ValueText -ceq $name
            }
        })
        if ($matches.Count -lt 1) { throw "Member not found: $name" }
        foreach ($m in $matches) { $m.ToString() }
    }
}

$reqMembers = Extract-PluginMembers $reqSource @(
    'ReplyEnvironmentTerminalState', 'EnvironmentIndexedTerminal',
    'DispatchEnvironmentRequest', 'RefillEnvironmentSendTokens', 'RegisterEnvironmentRequest',
    'TickEnvironmentSends', 'HandleEnvironmentAck', 'RecordKnownUnknownBreakable',
    'IsKnownUnknownBreakableRequest', 'IsBreakableEnvironmentKind', 'UnknownBreakableKey',
    'ClassifyEnvironmentRequest', 'TickEnvironmentRequests',
    'RecordClientBreakableFailureEscalation', 'ClearClientKnownUnknownBreakableOnAuthoritativeLive',
    'EnvironmentRequestAnswersWithoutWork', 'BuildEnvironmentRequestPacket'
)

$indexMembers = Extract-PluginMembers $indexSource @(
    'SyncHostEnvironmentMissesOnEmptyCache', 'NoteHostEnvironmentResolveFound',
    'NoteHostEnvironmentResolveMiss', 'FindEnvironmentObject', 'EnvironmentIndexRebuild',
    'CollectEnvironmentSceneObjects', 'MergeStaticMinorBreakables', 'MergeStaticMajorBreakables',
    'SearchEnvironmentLists', 'IsLiveEnvironmentTarget', 'IndexEnvironmentObject'
)

$harness = @"
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static explicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
        public RoomHandler GetAbsoluteRoom() { return RoomHandler.ForgeRoom; }
    }
    public class Transform
    {
        public Vector3 position;
        public T[] GetComponentsInChildren<T>(bool includeInactive) where T : Component { return new T[0]; }
    }
    public class Object
    {
        public string name = "ForgeProp";
        public int instanceId;
        public int GetInstanceID() { return instanceId; }
        public static T[] FindObjectsOfType<T>() where T : Component { return new T[0]; }
    }
    public class Component : Object
    {
        public Transform transform = new Transform();
        public bool enabled = true;
    }
    public static class Time { public static float unscaledTime; }
    public static class Mathf
    {
        public static float Min(float a, float b) { return Math.Min(a, b); }
        public static float Max(float a, float b) { return Math.Max(a, b); }
        public static float Pow(float a, float b) { return (float)Math.Pow(a, b); }
        public static float Sqrt(float a) { return (float)Math.Sqrt(a); }
    }
}

namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public static readonly RoomHandler ForgeRoom = new RoomHandler();
        public Transform hierarchyParent = new Transform();
    }
    public sealed class DungeonData { public List<RoomHandler> rooms = new List<RoomHandler>(); }
    public sealed class Dungeon { public DungeonData data = new DungeonData(); }
}

public sealed class GameManager { public static GameManager Instance = new GameManager(); public Dungeon Dungeon = new Dungeon(); }

public static class StaticReferenceManager
{
    public static List<MinorBreakable> AllMinorBreakables = new List<MinorBreakable>();
    public static List<MajorBreakable> AllMajorBreakables = new List<MajorBreakable>();
}

public sealed class MinorBreakable : Component
{
    public int envId;
    public bool IsBroken;
    public bool IsDecorativeOnly;
    public bool OnlyBrokenByCode;
    public bool explodesOnBreak;
    public bool goopsOnBreak;
    public bool dropCoins;
    public bool canSpawnFairy;
    public bool isKickable;
    public int breakCalls;
    public void Break()
    {
        if (IsBroken) return;
        breakCalls++;
        IsBroken = true;
    }
}

public sealed class MajorBreakable : Component
{
    public int envId;
    public bool IsDestroyed;
}

public sealed class BreakableObject : Component { public int envId; }
public sealed class FlippableCover : Component { public int envId; }
public sealed class BasicTrapController : Component { public int envId; }
public sealed class HangingObjectController : Component { public int envId; }

namespace EtgMultiplayer
{
    public struct PeerHandle
    {
        public int Value;
        public bool IsValid { get { return Value != 0; } }
    }

    internal static class ProjectileWire
    {
        public static void WriteUInt32(byte[] buf, int off, uint val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Array.Copy(b, 0, buf, off, 4);
        }
        public static void WriteSingle(byte[] buf, int off, float val)
        {
            byte[] b = BitConverter.GetBytes(val);
            Array.Copy(b, 0, buf, off, 4);
        }
    }
}

$rulesBody
$stormBody

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic = 0x4D475445;
        const byte ProtocolRevision = 255;
        const byte MsgEnvironmentState = 0x7D;
        const byte MsgEnvironmentAck = 0x85;
        const int EnvironmentPacketSize = 40;
        const byte EnvironmentMinor = 1, EnvironmentMajor = 2, EnvironmentObject = 3, EnvironmentTableSpawn = 4, EnvironmentChest = 5, EnvironmentTrap = 6;
        const byte EnvironmentAlive = 0, EnvironmentBroken = 1, EnvironmentDamaged = 2, EnvironmentOpened = 4, EnvironmentChestCarried = 7, EnvironmentTrapRequest = 6;
        const byte EnvironmentAckApplied = 1, EnvironmentAckTerminal = 2, EnvironmentAckUnknown = 3, EnvironmentAckBusy = 4;
        const byte EnvironmentSourceHostRequest = 4;
        const byte BigShotgunEnvironmentKind = 18;
        const float EnvironmentRequestRetryInterval = 0.35f;
        const float EnvironmentRequestTotalTimeout = 5f;
        const float EnvironmentSendRatePerSecond = 20f;
        const float EnvironmentSendBurst = 4f;
        const int PendingEnvironmentSendsCapacity = 256;
        const float EnvironmentMissingCacheSeconds = 0.5f;
        const float EnvironmentIndexRebuildSeconds = 1.0f;
        const int EnvironmentIndexCapacity = 4096;
        const int EnvironmentMissingCacheCapacity = 512;
        const float UnknownBreakableCooldownSeconds = 2.0f;
        const int EnvironmentRequestWait = 0, EnvironmentRequestResend = 1, EnvironmentRequestExpire = 2;

        enum ChestRejectReason : byte { None = 0 }

        internal sealed class EnvironmentState
        {
            public int id;
            public byte kind;
            public uint revision;
            public Vector2 position;
            public bool destroyed;
            public byte lastStatus;
        }

        internal sealed class ClientEnvironmentRequest
        {
            public byte[] packet;
            public int id;
            public uint txn;
            public float firstSentAt;
            public float nextRetryAt;
            public int attempts;
        }

        internal sealed class WarmupStub { public bool RecordRebuild(byte kind) { return false; } }

        internal sealed class ReplayQueueStub
        {
            public int depth;
            public bool Replaying { get { return depth > 0; } }
            public void BeginEnvironmentReplay() { depth++; }
            public void EndEnvironmentReplay() { depth--; }
            public void RecordPacedSend() { }
        }

        internal sealed class EnvStateStub
        {
            public readonly Dictionary<int, EnvironmentState> environmentStates = new Dictionary<int, EnvironmentState>();
            public readonly Dictionary<int, Component> environmentIndex = new Dictionary<int, Component>();
            public readonly Dictionary<int, float> environmentIndexMissingUntil = new Dictionary<int, float>();
            public readonly Dictionary<uint, ClientEnvironmentRequest> pendingEnvironmentRequests = new Dictionary<uint, ClientEnvironmentRequest>();
            public readonly List<byte[]> pendingEnvironmentSends = new List<byte[]>();
            public readonly Dictionary<long, float> clientKnownUnknownBreakables = new Dictionary<long, float>();
            public readonly HashSet<int> pendingUnlockedChestOpens = new HashSet<int>();
            public readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>();
            public readonly List<MinorBreakable> minorList = new List<MinorBreakable>();
            public readonly List<MajorBreakable> majorList = new List<MajorBreakable>();
            public readonly List<BreakableObject> breakableList = new List<BreakableObject>();
            public readonly List<FlippableCover> tableList = new List<FlippableCover>();
            public readonly HashSet<Component> environmentSceneObjects = new HashSet<Component>();
            public readonly HashSet<int> environmentFrozenIdLiveScratch = new HashSet<int>();
            public readonly bool[] environmentKindWarm = new bool[8];
            public readonly float[] environmentKindNextRebuildAt = new float[8];
            public readonly WarmupStub warmup = new WarmupStub();
            public readonly ReplayQueueStub replayQueue = new ReplayQueueStub();
            public float environmentSendTokens = EnvironmentSendBurst;
            public float environmentSendTokenAt;
            public long environmentIndexHits, environmentIndexMisses, environmentIndexStale, environmentIndexRebuilds, environmentIndexScans;
            public long environmentListWalkItems, environmentNoWorkMissingCache;
            public long environmentRequestAcks, environmentRequestUnknown, environmentRequestExpired, environmentRequestRetries;
            public long environmentUnknownReplies, environmentTerminalReplies, environmentResolveBusyReplies;
            public byte environmentResolveSource;
            public int environmentResolveListLive, environmentResolveNearestX1000;
            public bool environmentResolveIndexStale, environmentResolveCacheExpired;
        }

        readonly EnvStateStub environmentState = new EnvStateStub();
        bool IsClient;
        byte mySlot = 1;
        PeerHandle manualPeer = new PeerHandle { Value = 1 };
        bool allowScanBudget = true;
        uint nextTxn;

        readonly List<byte[]> sentPackets = new List<byte[]>();
        readonly List<byte> sentAcks = new List<byte>();
        readonly List<string> logs = new List<string>();
        readonly List<string> throttledLogs = new List<string>();

        bool EnvironmentSceneReady() { return true; }
        bool EnvironmentScanAllowed() { return allowScanBudget; }
        void ProfileLookup() { }
        void ProfileRetry() { }
        void LogBoth(string msg) { logs.Add(msg); }
        void EnvironmentLogThrottled(string channel, string msg) { throttledLogs.Add(channel + ":" + msg); }
        string RoomName(RoomHandler room) { return "Forge_TestRoom"; }
        bool IsChestCarrySourceTerminal(int id) { return false; }
        bool IsExcludedMajorBreakable(MajorBreakable m) { return false; }
        object FindKickable(Component c) { MinorBreakable m = c as MinorBreakable; return (m != null && m.isKickable) ? new object() : null; }
        void FreezeEnvironmentId(byte kind, Component c) { }
        void PruneFrozenEnvironmentIds(byte kind) { }
        void DumpEnvironmentIds(bool skipped) { }
        void SeedEnvironmentKindIndex(byte kind)
        {
            if (kind == EnvironmentMinor)
                foreach (var mn in environmentState.minorList) if (mn != null) IndexEnvironmentObject(mn.envId, mn);
            else if (kind == EnvironmentMajor)
                foreach (var mj in environmentState.majorList) if (mj != null) IndexEnvironmentObject(mj.envId, mj);
        }
        void LogEnvironmentResolveMiss(int id, byte kind, Vector2 pos) { }
        void PublishEnvironmentState(EnvironmentState state, byte status) { }
        void SendEnvironmentAck(PeerHandle source, byte status, uint txn, int id, float applied, byte rejectReason = 0, int resolvedId = 0)
        {
            sentAcks.Add(status);
            byte[] ack = new byte[EnvironmentPacketSize];
            ack[4] = MsgEnvironmentAck;
            ack[6] = status;
            ack[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(ack, 8, txn);
            ProjectileWire.WriteUInt32(ack, 12, unchecked((uint)id));
            sentPackets.Add(ack);
        }
        void SendWorldPacket(byte[] packet, PeerHandle peer) { sentPackets.Add((byte[])packet.Clone()); }
        bool TrySendQueuedEnvironmentRequest(byte[] packet) { SendWorldPacket(packet, manualPeer); return true; }
        bool IsTerminalEnvironmentRequest(byte[] packet) { return false; }
        void CancelUnsentChestKeys(float now) { }
        void ApplyModuleRevisionAck(ClientEnvironmentRequest pending, byte[] ack) { }
        void ApplyChestAcquisition(byte[] packet, uint txn) { }
        void SettleChestKey(uint txn, byte status) { }
        void LogChestDiagThrottled(string tag, string msg) { }
        void CompleteBigShotgun(uint txn, byte status) { }
        bool IsNpcPersonalVariantPacket(byte[] packet) { return false; }
        void CompleteNpcPersonalVariant(uint txn, byte status) { }
        void ReplayRejectedModuleTrigger(ClientEnvironmentRequest pending) { }
        void ClearPredictedCheeseEat(byte[] packet, int id) { }

        static int EnvironmentId(byte kind, Component c)
        {
            if (c is MinorBreakable) return ((MinorBreakable)c).envId;
            if (c is MajorBreakable) return ((MajorBreakable)c).envId;
            if (c is BreakableObject) return ((BreakableObject)c).envId;
            if (c is FlippableCover) return ((FlippableCover)c).envId;
            return 0;
        }
        static int TableId(FlippableCover c) { return c == null ? 0 : c.envId; }

        partial void ResetEnvironmentIdentityStorm();
        $($reqMembers -join "`n")
        $($indexMembers -join "`n")

        static int checks;
        static void Check(bool cond, string label)
        {
            if (!cond) throw new Exception("FAIL: " + label);
            checks++;
        }

        byte[] TriggerClientBreak(int id, byte kind, float damage, float x, float y, bool forceOverride = false)
        {
            uint txn = ++nextTxn;
            byte[] pkt = BuildEnvironmentRequestPacket(id, kind, damage, new Vector2(x, y), txn, Vector2.zero, false, false, forceOverride);
            int before = sentPackets.Count;
            DispatchEnvironmentRequest(pkt, id, txn);
            return sentPackets.Count > before ? sentPackets[sentPackets.Count - 1] : null;
        }

        byte ProcessHostRequest(byte[] pkt)
        {
            int id = BitConverter.ToInt32(pkt, 8);
            uint txn = BitConverter.ToUInt32(pkt, 12);
            byte kind = pkt[25];
            Vector2 pos = new Vector2(BitConverter.ToSingle(pkt, 16), BitConverter.ToSingle(pkt, 20));
            if (EnvironmentRequestAnswersWithoutWork(id, kind))
                return ReplyEnvironmentTerminalState(id, txn, manualPeer);
            Component target = FindEnvironmentObject(id, kind, pos, EnvironmentSourceHostRequest);
            if (target == null)
                return ReplyEnvironmentTerminalState(id, txn, manualPeer);
            if (kind == EnvironmentMinor) ((MinorBreakable)target).Break();
            SendEnvironmentAck(manualPeer, EnvironmentAckApplied, txn, id, 1f);
            return EnvironmentAckApplied;
        }

        public static string RunAll()
        {
            checks = 0;
            StaticReferenceManager.AllMinorBreakables.Clear();
            StaticReferenceManager.AllMajorBreakables.Clear();

            // ===== 1. Positive: Forge continuous trigger storm on missing decorative prop converges cleanly =====
            Time.unscaledTime = 10f;
            var host = new EtgMultiplayerPlugin { IsClient = false };
            var client = new EtgMultiplayerPlugin { IsClient = true };

            // Host floor warmed with an adjacent live prop B (id=777001) just 0.2 units away from missing prop A (523872722)
            var hostNeighbor = new MinorBreakable { instanceId = 201, envId = 777001, name = "ForgeUrn_Neighbor" };
            hostNeighbor.transform.position = new Vector3(10.2f, 5.0f, 0f);
            host.environmentState.minorList.Add(hostNeighbor);
            host.environmentState.environmentSceneObjects.Add(hostNeighbor);
            host.environmentState.environmentKindWarm[EnvironmentMinor] = true;
            host.SeedEnvironmentKindIndex(EnvironmentMinor);

            var clientMissingDeco = new MinorBreakable { instanceId = 101, envId = 523872722, name = "ForgeDecoRubble", IsDecorativeOnly = true };
            clientMissingDeco.transform.position = new Vector3(10.0f, 5.0f, 0f);
            var clientNeighbor = new MinorBreakable { instanceId = 102, envId = 777001, name = "ForgeUrn_Neighbor", IsDecorativeOnly = true };
            clientNeighbor.transform.position = new Vector3(10.2f, 5.0f, 0f);
            client.environmentState.minorList.Add(clientMissingDeco);
            client.environmentState.minorList.Add(clientNeighbor);
            client.SeedEnvironmentKindIndex(EnvironmentMinor);

            // First trigger at t=10.0 -> sends 1 packet
            byte[] p1 = client.TriggerClientBreak(523872722, EnvironmentMinor, 100000f, 10.0f, 5.0f);
            Check(p1 != null && client.environmentState.pendingEnvironmentRequests.Count == 1, "initial break request sent");

            // Continuous native contact triggers 30 more times while txn #1 is in flight -> ALL coalesced!
            for (int i = 0; i < 30; i++)
            {
                byte[] dup = client.TriggerClientBreak(523872722, EnvironmentMinor, 100000f, 10.0f, 5.0f);
                Check(dup == null, "in-flight idempotent MinorBreak coalesced #" + i);
            }
            Check(client.environmentState.pendingEnvironmentRequests.Count == 1
                && client.environmentState.pendingEnvironmentSends.Count == 0,
                "zero parallel duplicate transactions queued");

            // Host processes txn #1 at t=10.0 -> within transient grace window -> replies Busy (allows recovery!)
            byte ack1 = host.ProcessHostRequest(p1);
            Check(ack1 == EnvironmentAckBusy && host.environmentState.environmentResolveBusyReplies == 1
                && !float.IsPositiveInfinity(host.environmentState.environmentIndexMissingUntil[523872722]),
                "first warm miss stays Busy inside grace window");
            client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);
            Check(client.environmentState.pendingEnvironmentRequests.Count == 1, "Busy keeps txn alive for retry");

            // Retry at t=10.6 -> still < 1.5s grace -> still Busy
            Time.unscaledTime = 10.6f;
            byte ack2 = host.ProcessHostRequest(p1);
            Check(ack2 == EnvironmentAckBusy, "still Busy before 1.5s transient grace completes");

            // Retry at t=11.8 -> > 1.5s grace AND fresh rebuild runs -> host CONFIRMS missing -> Unknown!
            Time.unscaledTime = 11.8f;
            byte ack3 = host.ProcessHostRequest(p1);
            Check(ack3 == EnvironmentAckUnknown
                && float.IsPositiveInfinity(host.environmentState.environmentIndexMissingUntil[523872722]),
                "host confirms missing after grace window + fresh rebuild and replies Unknown");
            Check(!hostNeighbor.IsBroken, "NEGATIVE CONTROL: host adjacent prop 0.2 units away untouched");

            // Client handles 1st Unknown -> 4s backoff, NOT broken locally yet
            client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);
            Check(client.environmentState.pendingEnvironmentRequests.Count == 0
                && !clientMissingDeco.IsBroken
                && client.environmentState.environmentRequestUnknown == 1,
                "first Unknown clears pending txn and enters 4s backoff without premature local break");

            // Continuous triggers during 4s backoff -> all suppressed!
            Time.unscaledTime = 14.0f;
            Check(client.TriggerClientBreak(523872722, EnvironmentMinor, 100000f, 10.0f, 5.0f) == null,
                "suppressed during 4s backoff");

            // Confirmation attempt after 4s backoff (t=16.0) -> host fast-paths Unknown -> client converges!
            Time.unscaledTime = 16.0f;
            byte[] p2 = client.TriggerClientBreak(523872722, EnvironmentMinor, 100000f, 10.0f, 5.0f);
            Check(p2 != null, "one confirmation attempt allowed after backoff");
            Check(host.EnvironmentRequestAnswersWithoutWork(523872722, EnvironmentMinor),
                "host fast-paths confirmed missing without queue work");
            byte ack4 = host.ProcessHostRequest(p2);
            Check(ack4 == EnvironmentAckUnknown, "host fast-path returns Unknown (not Busy)");
            client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);

            Check(float.IsPositiveInfinity(client.environmentState.clientKnownUnknownBreakables[UnknownBreakableKey(EnvironmentMinor, 523872722)]),
                "client escalated to floor-scoped suppression after 2nd confirmed Unknown");
            Check(clientMissingDeco.IsBroken && clientMissingDeco.breakCalls == 1,
                "purely decorative missing MinorBreakable resolved locally once");
            Check(!clientNeighbor.IsBroken && !hostNeighbor.IsBroken,
                "NEGATIVE CONTROL: adjacent prop untouched on both host and client");

            // Simulate next 20 minutes (1200s) of continuous triggers -> ZERO further packets!
            int sendsBeforeLongRun = client.sentPackets.Count;
            int hostBusyBeforeLongRun = (int)host.environmentState.environmentResolveBusyReplies;
            for (int m = 1; m <= 60; m++)
            {
                Time.unscaledTime = 16.0f + m * 20f;
                Check(client.TriggerClientBreak(523872722, EnvironmentMinor, 100000f, 10.0f, 5.0f) == null,
                    "zero requests emitted over 20-minute floor lifetime step " + m);
            }
            Check(client.sentPackets.Count == sendsBeforeLongRun
                && host.environmentState.environmentResolveBusyReplies == hostBusyBeforeLongRun,
                "20-minute storm completely eliminated (total txns=2)");

            // Adjacent prop B (777001) still breaks cleanly on both host and client!
            byte[] neighborPkt = client.TriggerClientBreak(777001, EnvironmentMinor, 100000f, 10.2f, 5.0f);
            Check(neighborPkt != null && host.ProcessHostRequest(neighborPkt) == EnvironmentAckApplied
                && hostNeighbor.IsBroken,
                "adjacent live prop resolves and breaks normally");
            client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);
            Check(client.environmentState.pendingEnvironmentRequests.Count == 0,
                "adjacent live prop Applied ACK clears client pending");

            // ===== 2. Negative Control: Non-decorative gameplay breakables NEVER locally broken on Unknown =====
            Time.unscaledTime = 2000f;
            var explosive = new MinorBreakable { instanceId = 103, envId = 555001, name = "RedBarrel", IsDecorativeOnly = true, explodesOnBreak = true };
            var coinPot = new MinorBreakable { instanceId = 104, envId = 555002, name = "CoinPot", IsDecorativeOnly = true, dropCoins = true };
            var kickable = new MinorBreakable { instanceId = 105, envId = 555003, name = "WaterBarrel", IsDecorativeOnly = true, isKickable = true };
            var nonDeco = new MinorBreakable { instanceId = 106, envId = 555004, name = "GameplayProp", IsDecorativeOnly = false };
            client.environmentState.minorList.AddRange(new[] { explosive, coinPot, kickable, nonDeco });
            client.SeedEnvironmentKindIndex(EnvironmentMinor);

            foreach (var prop in new[] { explosive, coinPot, kickable, nonDeco })
            {
                byte[] a = client.TriggerClientBreak(prop.envId, EnvironmentMinor, 100000f, 5f, 5f);
                uint t1 = BitConverter.ToUInt32(a, 12);
                host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, t1, prop.envId, 0f);
                client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);
                Time.unscaledTime += 5f;
                byte[] b = client.TriggerClientBreak(prop.envId, EnvironmentMinor, 100000f, 5f, 5f);
                uint t2 = BitConverter.ToUInt32(b, 12);
                host.SendEnvironmentAck(client.manualPeer, EnvironmentAckUnknown, t2, prop.envId, 0f);
                client.HandleEnvironmentAck(host.sentPackets[host.sentPackets.Count - 1]);
                Check(!prop.IsBroken && client.TriggerClientBreak(prop.envId, EnvironmentMinor, 100000f, 5f, 5f) == null,
                    "non-decorative/gameplay prop suppresses storm without unauthorized local break: " + prop.name);
            }

            // ===== 3. Negative Control: Transient index not ready MUST recover cleanly! =====
            // 3a: Cold (unwarmed) kind + budgetBlocked never confirms missing
            Time.unscaledTime = 3000f;
            var coldHost = new EtgMultiplayerPlugin { IsClient = false };
            coldHost.allowScanBudget = false;
            byte[] transientPkt = client.BuildEnvironmentRequestPacket(888001, EnvironmentMinor, 100000f, new Vector2(20f, 20f), 901);
            Check(coldHost.ProcessHostRequest(transientPkt) == EnvironmentAckBusy, "budgetBlocked returns Busy");
            Time.unscaledTime = 3005f;
            Check(coldHost.ProcessHostRequest(transientPkt) == EnvironmentAckBusy, "repeated budgetBlocked still returns Busy");
            coldHost.allowScanBudget = true;

            // 3b: Warm host, object spawns dynamically 0.7s late via StaticReferenceManager -> recovers on retry!
            Time.unscaledTime = 3010f;
            coldHost.environmentState.environmentKindWarm[EnvironmentMinor] = true;
            Check(coldHost.ProcessHostRequest(transientPkt) == EnvironmentAckBusy, "warm miss #1 returns Busy");
            var lateSpawn = new MinorBreakable { instanceId = 301, envId = 888001, name = "LateSpawnedTabletopCandle" };
            lateSpawn.transform.position = new Vector3(20f, 20f, 0f);
            StaticReferenceManager.AllMinorBreakables.Add(lateSpawn);
            Time.unscaledTime = 3011.2f; // past missingCache & rebuild cooldown, inside 1.5s grace!
            Check(coldHost.ProcessHostRequest(transientPkt) == EnvironmentAckApplied && lateSpawn.IsBroken,
                "NEGATIVE CONTROL: transient missing prop spawned under StaticReferenceManager recovers cleanly!");

            // 3c: EnvironmentObjectStarted clears missing cache even after confirmed missing -> newly spawned prop recovers
            Time.unscaledTime = 3100f;
            byte[] lateIdPkt = client.BuildEnvironmentRequestPacket(888002, EnvironmentMinor, 100000f, new Vector2(25f, 25f), 902);
            coldHost.ProcessHostRequest(lateIdPkt);
            Time.unscaledTime = 3102.0f;
            Check(coldHost.ProcessHostRequest(lateIdPkt) == EnvironmentAckUnknown, "confirmed missing before late spawn");
            // Simulate EnvironmentObjectStarted clearing environmentIndexMissingUntil + adding new prop
            var postConfirmSpawn = new MinorBreakable { instanceId = 302, envId = 888002, name = "PostConfirmSpawn" };
            coldHost.environmentState.minorList.Add(postConfirmSpawn);
            coldHost.environmentState.environmentIndexMissingUntil.Clear();
            Check(coldHost.ProcessHostRequest(lateIdPkt) == EnvironmentAckApplied && postConfirmSpawn.IsBroken,
                "clearing missing cache on EnvironmentObjectStarted allows later object recovery");

            // ===== 4. Negative Control: Multi-hit MajorBreakable partial damage NOT coalesced =====
            Time.unscaledTime = 3200f;
            byte[] m1 = client.TriggerClientBreak(999001, EnvironmentMajor, 10f, 4f, 4f, false);
            byte[] m2 = client.TriggerClientBreak(999001, EnvironmentMajor, 10f, 4f, 4f, false);
            Check(m1 != null && m2 != null && client.environmentState.pendingEnvironmentRequests.Count == 2,
                "NEGATIVE CONTROL: partial MajorBreakable hits remain distinct transactions");

            // ===== 5. Positive: Repeated timeout expiry converges without local break; authoritative live state re-enables =====
            Time.unscaledTime = 3300f;
            var expiryDeco = new MinorBreakable { instanceId = 401, envId = 666001, name = "TimedOutDeco", IsDecorativeOnly = true };
            client.environmentState.minorList.Add(expiryDeco);
            byte[] e1 = client.TriggerClientBreak(666001, EnvironmentMinor, 100000f, 3f, 3f);
            Check(e1 != null, "timeout test txn 1 sent");
            Time.unscaledTime = 3306f;
            client.TickEnvironmentRequests();
            Check(client.environmentState.environmentRequestExpired >= 1 && !expiryDeco.IsBroken,
                "first expiry enters backoff without local break");
            Time.unscaledTime = 3308f;
            Check(client.TriggerClientBreak(666001, EnvironmentMinor, 100000f, 3f, 3f) == null, "suppressed during expiry backoff");
            Time.unscaledTime = 3311f;
            byte[] e2 = client.TriggerClientBreak(666001, EnvironmentMinor, 100000f, 3f, 3f);
            Check(e2 != null, "second attempt after expiry backoff");
            Time.unscaledTime = 3317f;
            client.TickEnvironmentRequests();
            Check(!expiryDeco.IsBroken && client.TriggerClientBreak(666001, EnvironmentMinor, 100000f, 3f, 3f) == null,
                "repeated expiry escalates to floor suppression without unauthorized local break");

            // Authoritative live state from host clears suppression
            client.environmentState.environmentStates[666001] = new EnvironmentState { id = 666001, kind = EnvironmentMinor, revision = 2, destroyed = false };
            byte[] e3 = client.TriggerClientBreak(666001, EnvironmentMinor, 100000f, 3f, 3f);
            Check(e3 != null, "authoritative live host state re-enables previously suppressed id");

            // Floor reset clears all storm tracking
            client.ResetEnvironmentIdentityStorm();
            host.ResetEnvironmentIdentityStorm();
            Check(client.environmentIdentityStorm.ClientTrackedCount == 0
                && host.environmentIdentityStorm.HostTrackedCount == 0,
                "floor reset clears all host and client storm tracking");

            // Check diagnostic attribution logs were emitted cleanly (bounded)
            Check(host.logs.Exists(l => l.Contains("ENV-HOST-MISSING-CONFIRMED id=523872722")),
                "host emitted attributed ENV-HOST-MISSING-CONFIRMED log");
            Check(client.logs.Exists(l => l.Contains("ENV-MISMATCH-CONVERGED id=523872722") && l.Contains("localDecorativeBreak=1")),
                "client emitted attributed ENV-MISMATCH-CONVERGED log");

            return "ENV_IDENTITY_STORM_PASS checks=" + checks;
        }
    }
}
"@

Add-Type -TypeDefinition $harness -CompilerOptions '/langversion:5','/optimize+','/nowarn:0414,0649'
Write-Output ([EtgMultiplayer.EtgMultiplayerPlugin]::RunAll())
