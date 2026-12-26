#requires -Version 7.0
# Offline only: compile the complete blank, effect-profile, stream and protocol
# files. Project just the table replay and two existing blank length gates.
# Fake Unity/Harmony/transport endpoints; no game binaries, sockets or saves.
param([switch]$ProjectPacketGates, [switch]$IncludeEnvironmentAck,
    [string]$ProjectionSourceDirectory = (Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'))
$ErrorActionPreference = 'Stop'
$repo = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $repo 'src'
$blankSource = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Weapons/EtgMultiplayerBlanks.cs'))
if ($blankSource -match 'blankAdditionalEffects\s*\(') {
    throw 'Remote blank replay still invokes user-bound additional effects.'
}
function Assert-PlainPath([string]$path) {
    for ($p = Get-Item -LiteralPath $path -Force; $null -ne $p;) {
        if ($p.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Reparse point: $($p.FullName)" }
        if ($p.PSIsContainer) { $p = $p.Parent } else { $p = $p.Directory }
    }
}
Assert-PlainPath $PSScriptRoot
Assert-PlainPath $src

function Section([string]$part, [string]$start, [string]$stop) {
    $s = [IO.File]::ReadAllText((Source $part))
    $a = $s.IndexOf($start, [StringComparison]::Ordinal)
    if ($a -lt 0 -or $a -ne $s.LastIndexOf($start, [StringComparison]::Ordinal)) { throw "Missing/ambiguous: $start" }
    $b = $s.IndexOf($stop, $a + $start.Length, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing: $stop" }
    return $s.Substring($a, $b - $a)
}

function Get-BlankGateProjection([string]$directory, [bool]$includeEnvironment) {
    . (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
    $index = New-TestInputIndex -SourceDirectory $directory
    $entries = Get-PacketEntryMembers $index
    $ops = @(0x80, 0x84)
    if ($includeEnvironment) { $ops += 0x85 }
    $newline = [Environment]::NewLine
    $wholeSwitch = @($entries.Whole.Node.Body.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] -and $_.Expression.ToString() -ceq 'data[4]'
    })
    $whole = @()
    if ($wholeSwitch.Count) {
        $whole = @(Get-PacketOuterCases $index $entries.Whole 'data[4]' | Where-Object Opcode -in $ops)
    }
    if ($whole.Count -eq $ops.Count) {
        $argsForRange = @{
            Index=$index; TypeName='EtgMultiplayer.EtgMultiplayerPlugin'; Kind='Method'; Name='TryValidateSimplePacketRange'
            ParameterTypes='System.Byte[]','System.Int32','System.Int32','System.Byte','System.Boolean'
            RefKinds='None','None','None','None','Out'
        }
        $legacy = Get-TestMember @argsForRange
        $range = @(Get-PacketOuterCases $index $legacy | Where-Object Opcode -in $ops)
        if ($range.Count -ne $ops.Count) { throw 'Legacy Blank range projection incomplete.' }
        return [pscustomobject]@{
            Whole = ($whole.Section | ForEach-Object ToFullString) -join $newline
            Range = ($range.Section | ForEach-Object ToFullString) -join $newline
            Members = ''
            Guard = $entries.Whole.Node.Body.Statements[0].ToFullString()
            Layout = 'legacy'
        }
    }
    if ($whole.Count) { throw 'Mixed old/new Blank routing.' }
    $combat = 'EtgMultiplayer.CombatPacketRules'
    $standalone = $index.Compilation.GetTypeByMetadataName($combat)
    $cases = @(foreach ($domain in 'B03','B05') {
        if ($domain -eq 'B05' -and !$includeEnvironment) { continue }
        if ($domain -eq 'B03' -and $standalone) {
            $member = Get-TestMember -Index $index -TypeName $combat -Kind Method -Name TryValidate `
                -ParameterTypes System.Byte[],System.Int32,System.Int32,System.Byte,System.Boolean,System.Boolean,System.Boolean `
                -RefKinds None,None,None,None,None,None,Out
            $alias = @($member.Node.Parent.Parent.Usings | Where-Object { $_.Alias -and $_.Alias.Name.Identifier.ValueText -ceq 'Port' })
            if ($member.Node.ReturnType.ToString() -cne 'bool' -or 'static' -cnotin $member.Node.Modifiers.Text -or
                'internal' -cnotin $member.Node.Modifiers.Text -or $alias.Count -ne 1 -or
                $alias[0].Name.ToString() -cne 'EtgMultiplayerPlugin.CombatPacketAccess') { throw 'Unexpected combat validator or port' }
        } else {
            $member = Get-PacketDomainValidator $index $domain
        }
        Get-PacketOuterCases $index $member | Where-Object Opcode -in $ops
    })
    if ($cases.Count -ne $ops.Count -or @($cases.Opcode | Sort-Object -Unique).Count -ne $ops.Count) {
        throw 'Domain Blank projection incomplete or ambiguous.'
    }
    $labels = ($cases.Name | ForEach-Object { 'case ' + $_ + ':' }) -join ' '
    $sections = ($cases.Section | ForEach-Object ToFullString) -join $newline
    if ($standalone) {
        # Project the real cases inside the host, where these immutable port forwards
        # resolve directly. Keep the unqualified shape used by the mutation fixtures.
        foreach ($name in @([regex]::Matches($sections,'\bPort\.(\w+)') | ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique)) {
            $port = if ($name -cin 'MsgEnvironmentAck','EnvironmentAckBusy') { 'WorldPacketAccess' } else { 'CombatPacketAccess' }
            $bridge = Get-TestMember -Index $index -TypeName "EtgMultiplayer.EtgMultiplayerPlugin+$port" -Kind Field -Name $name
            $variable = @($bridge.Node.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name })
            if ('const' -cnotin $bridge.Node.Modifiers.Text -or $variable.Count -ne 1 -or
                $variable[0].Initializer.Value.ToString() -cne "EtgMultiplayerPlugin.$name") { throw "Unrecognized blank port: $name" }
            $pattern = '\bPort\.' + [regex]::Escape($name) + '\b'
            $sections = $sections -creplace $pattern,$name
            $labels = $labels -creplace $pattern,$name
        }
    }
    [pscustomobject]@{
        Whole = $labels + ' bool accepted; return BlankDomainProjection(data,0,data.Length,data[4],PacketEntry.Whole,out accepted) && accepted;'
        Range = $labels + ' return BlankDomainProjection(data,offset,length,data[offset+4],PacketEntry.Shape,out valid);'
        Members = 'internal enum PacketEntry { Whole, Slice, Shape } private static bool BlankDomainProjection(byte[] data,int offset,int length,byte opcode,PacketEntry entry,out bool valid) { switch(opcode) {' + $sections + ' default: valid=false; return false; }}'
        Guard = 'if (data == null || data.Length < 8 || BitConverter.ToUInt32(data, 0) != Magic) return false;'
        Layout = 'six-domain'
    }
}
if ($ProjectPacketGates) {
    Get-BlankGateProjection $ProjectionSourceDirectory $IncludeEnvironmentAck.IsPresent
    return
}
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$byLeaf = @{}
foreach ($file in Get-EtgmSourceFile $src) {
    if ($byLeaf.ContainsKey($file.Name)) { throw "Ambiguous source: $($file.Name)" }
    $byLeaf[$file.Name] = $file.FullName
}
function Source([string]$name) {
    $leaf = "EtgMultiplayer$name.cs"
    if (!$byLeaf.ContainsKey($leaf)) { throw "Missing source: $leaf" }
    (Get-TestInputPlainItem $byLeaf[$leaf]).FullName
}
$nativeFlip = Section EnvironmentReplayViews 'private bool IsRemoteBlankTable(' 'private FlippableCover FindTable('
$originType = Section TableRage 'public struct TableFlipOrigin' 'public struct TableRageScopeState'
$gates = Get-BlankGateProjection $src $false
$inputs = @('Blanks','ReliableStream','EffectProfiles','Protocol','EffectAttributionState','EnvironmentAttributionCore') | ForEach-Object { Source $_ }
$fixture = @'
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace HarmonyLib
{
    public class Harmony {
        public void Patch(MethodInfo target, HarmonyMethod prefix = null, HarmonyMethod postfix = null,
            HarmonyMethod transpiler = null, HarmonyMethod finalizer = null) {}
    }
    public class HarmonyMethod {
        public HarmonyMethod(MethodInfo m) {}
        public HarmonyMethod(Type t, string name) {}
    }
    public static class AccessTools {
        public static MethodInfo Method(Type t, string name, Type[] parameters = null) { return null; }
        public static MethodInfo PropertyGetter(Type t, string name) { return null; }
        public static FieldInfo Field(Type t, string name) { return null; }
        public static Type Inner(Type t, string name) { return null; }
    }
    public class CodeInstruction {
        public OpCode opcode; public object operand;
        public List<int> labels = new List<int>(), blocks = new List<int>();
        public CodeInstruction(OpCode op, object arg = null) { opcode = op; operand = arg; }
        public bool Calls(MethodInfo m) { return false; }
        public bool IsLdarg(int i) { return false; }
    }
}
namespace UnityEngine
{
    public struct Vector2 {
        public float x, y;
        public Vector2(float px, float py) { x = px; y = py; }
        public static Vector2 zero { get { return new Vector2(); } }
        public Vector2 ToIntVector2() { return this; }
        public static float Distance(Vector2 a, Vector2 b) {
            float dx = a.x - b.x, dy = a.y - b.y;
            return (float)Math.Sqrt(dx * dx + dy * dy);
        }
    }
    public static class Random { public static float value = 0.5f; }
    public struct Vector3 {}
    public static class Time { public static float unscaledTime; }
    public static class Mathf {
        public static int Min(int a, int b) { return Math.Min(a,b); }
        public static float Max(float a, float b) { return Math.Max(a,b); }
    }
    public class Component { public Transform transform = new Transform(); }
    public class Transform { public Vector3 position; }
    public class Object { public static void Destroy(GameObject go) {} }
    public class GameObject {
        public static bool FailSetup;
        public GameObject(string name) {}
        public T AddComponent<T>() where T : new() {
            if (FailSetup) { FailSetup = false; throw new InvalidOperationException("setup"); }
            return new T();
        }
    }
}
namespace Dungeonator {
    public class RoomHandler {
        public enum ActiveEnemyType { All }
        public List<AIActor> enemies = new List<AIActor>();
        public List<AIActor> GetActiveEnemies(ActiveEnemyType type) { return enemies; }
    }
}
public class BehaviorSpeculator {
    public readonly List<float> stuns = new List<float>();
    public void Stun(float time) { stuns.Add(time); }
}
public class AIActor {
    public Vector2 CenterPosition;
    public BehaviorSpeculator behaviorSpeculator = new BehaviorSpeculator();
    public readonly List<string> effects = new List<string>();
    public void ApplyEffect(string effect) { effects.Add(effect); }
}
namespace Brave.BulletScript { public class Bullet { public bool EndOnBlank { get; set; } } }
public class BulletScriptSource : UnityEngine.Component {}
public static class BlankRoomFixture {
    public static Dungeonator.RoomHandler Room;
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector2 p) { return Room; }
    public static Dungeonator.RoomHandler GetAbsoluteRoom(this Vector3 p) { return Room; }
}
public class SpeculativeRigidbody {}
public class BraveBehaviour { public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody(); }
public class GameActor : BraveBehaviour {}
public class Health { public bool IsDead; }
public enum CustomSynergyType { ELDER_BLANK_BULLETS }
public class PlayerController : GameActor {
    public Dungeonator.RoomHandler CurrentRoom;
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public Health healthHaver = new Health();
    public bool IsGhost, elder;
    public Vector2 CenterPosition;
    public bool HasActiveBonusSynergy(CustomSynergyType type) { return elder; }
}
public class GameManager {
    public static GameManager Instance = new GameManager();
    public static bool HasInstance = true;
    public PlayerController PrimaryPlayer = new PlayerController();
    public DungeonData Dungeon = new DungeonData();
}
public class DungeonData {
    public enum Direction { NORTH, EAST }
    public DungeonData data { get { return this; } }
    public Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
    public Dungeonator.RoomHandler GetAbsoluteRoomFromPosition(Vector2 p) { return room; }
}
public class TableFlipItem { public PlayerController Owner = GameManager.Instance.PrimaryPlayer; }
public class FlippableCover : BraveBehaviour {
    public Action onFlip;
    public bool IsFlipped;
    public DungeonData.Direction DirectionFlipped;
    public int id;
    public void ForceSetFlipper(PlayerController player) {}
    public void Flip(DungeonData.Direction d) { DirectionFlipped = d; IsFlipped = true; onFlip(); }
}
public class PassiveItem { public int PickupObjectId; public string name; }
public class BlankModificationItem : PassiveItem {
    public float RegainAmmoFraction, BlankDamage, BlankDamageRadius, BlankForceMultiplier = 1f, BlankStunTime;
    public float BlankFireChance, BlankPoisonChance, BlankFreezeChance;
    public string BlankFireEffect, BlankPoisonEffect, BlankFreezeEffect;
    public bool BlankReflectsEnemyBullets, MakeBlankDealDamage;
}
public static class PickupObjectDatabase {
    public static object GetById(int id) {
        if (id == 322) return new BlankModificationItem { PickupObjectId = id,
            BlankDamageRadius = 2, BlankStunTime = 1.5f, BlankFireChance = 1, BlankFireEffect = "fire",
            BlankPoisonChance = 0.5f, BlankPoisonEffect = "miss" };
        if (id == 344) return new BlankModificationItem { PickupObjectId = id,
            BlankDamageRadius = 4, BlankPoisonChance = 1, BlankPoisonEffect = "poison",
            BlankFreezeChance = 1, BlankFreezeEffect = "freeze" };
        return new BlankModificationItem { PickupObjectId = id, BlankReflectsEnemyBullets = id == 5 };
    }
}
public class Projectile : UnityEngine.Component { public GameActor Owner; public bool ImmuneToBlanks, collidesWithPlayer = true, collidesWithEnemies; }
public class StaticReferenceManager {}
public class PassiveReflectItem {
    public static void ReflectBullet(Projectile p, bool r, GameActor a, float s, float t, float d, float f) {}
}
public class VFXPool {}
public static class BraveResources { public static object Load(string path) { return null; } }
public static class AkSoundEngine { public static void PostEvent(string s, GameObject go) {} }
public static class Exploder {
    public static void DoRadialDamage(float d, Vector3 p, float r, bool a, bool b, bool c, VFXPool v) {}
}
public class SilencerItem { public float silencerRadius, additionalTimeAtMaxRadius; }
public class SilencerInstance {
    public bool ForceNoDamage;
    public static bool ThrowAfterStart;
    public static List<int> centers = new List<int>();
    public static SilencerInstance last;
    public static Action during;
    public void TriggerSilencer(Vector2 center, float speed, float radius, GameObject vfx, float a, float b, float c,
        float d, float e, float f, float duration, PlayerController player, bool walls, bool client) {
        if (player != null) throw new InvalidOperationException("remote blank borrowed a local player");
        last = this;
        centers.Add((int)center.x);
        if (during != null) during();
        if (ThrowAfterStart) { ThrowAfterStart = false; throw new InvalidOperationException("partial"); }
    }
}
namespace EtgMultiplayer
{
    public struct PeerHandle : IEquatable<PeerHandle> {
        public int id;
        public bool IsValid { get { return id != 0; } }
        public bool Equals(PeerHandle other) { return id == other.id; }
        public override bool Equals(object o) { return o is PeerHandle && Equals((PeerHandle)o); }
        public override int GetHashCode() { return id; }
    }
    public class FrameWorkGovernor {
        public const int WorkClassControl = 1;
        public double WorkEstimateMs(int x) { return 0; }
        public bool TryReserveWork(int x, double d, double n) { return true; }
        public void NoteWorkDeferred(int x) {}
        public void SettleWork(int x, double d, double n) {}
    }
    public partial class EtgMultiplayerPlugin
    {
        __ORIGIN__
        __FLIP__
        __PACKET_MEMBERS__
        private static bool Whole(byte[] data) {
            switch(data[4]) { __WHOLE__ default: return false; }
        }
        private static bool Range(byte[] data, int offset, int length, out bool valid) {
            valid = false;
            byte revision = data[offset + 7], count = data[offset + 6];
            switch(data[offset + 4]) { __RANGE__ default: return false; }
        }
        private class Peer {
            public int assignedSlot;
            public PeerHandle handle;
            public uint originBinding, connectionGeneration;
            public float lastRx;
        }
        private class Mapping { public int FromWirePickupId(int id) { return id; } public int ToWirePickupId(int id) { return id; } }
        private Mapping pickupWireMap = new Mapping();
        private Dictionary<int, TableFlipOrigin> tableFlipOrigins = new Dictionary<int, TableFlipOrigin>();
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private sealed class ProjectileFixture {
            internal readonly Dictionary<Projectile, uint> remoteProjectileIds = new Dictionary<Projectile, uint>();
        }
        private readonly ProjectileFixture projectilesState = new ProjectileFixture();
        private sealed class EnvironmentFixture {
            internal readonly EnvironmentReplayQueueCore replayQueue = new EnvironmentReplayQueueCore();
            internal bool replayingTableFlip { get { return replayQueue.ReplayingTableFlip; } }
        }
        __REPLAY_CORE__
        __FREEZE_CORE__
        private readonly EnvironmentFixture environmentState = new EnvironmentFixture();
        private readonly Dictionary<SilencerInstance, int> duelBlankerSlots = new Dictionary<SilencerInstance, int>();
        private readonly List<string> slowHandlerSamples = new List<string>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly FrameWorkGovernor workGovernor = new FrameWorkGovernor();
        private readonly Stopwatch profileClock = new Stopwatch();
        public static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = WireProtocol.Revision;
        private const uint Magic = WireProtocol.Magic;
        private const float PeerTimeout = 8f;
        private int sessionSeedCache = 1, myFloor = 1, hostFloorCounter = 1;
        __EFFECT_SCOPE__
        private readonly FreezeHitAttributionSlotCore freezeHitAttribution = new FreezeHitAttributionSlotCore();
        private uint sessionEpoch = 5, localOriginBinding = 101;
        private Guid participantId = Guid.NewGuid(), wireSessionId = Guid.NewGuid();
        private bool IsClient, hosting, localDowned, HasManualPeer = true, sessionStarted = true;
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle { id = 9 };
        private static Guid DeriveGuid(string value) { return Guid.NewGuid(); }
        private uint BindPeerOrigin(Peer p) { return p.originBinding; }
        private uint LocalOriginBinding() { return localOriginBinding; }
        private bool IsCoopDown(int slot) { return false; }
        private static bool IsShadowPlayer(PlayerController p) { return false; }
        private static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
        private static int TableId(FlippableCover t) { return t.id; }
        private void MoveTableToWorldPosition(FlippableCover t, Vector2 v) {}
        private void ReindexTableAfterMove(FlippableCover t) {}
        private void EnvironmentLogThrottled(string t, string msg) {}
        private void RegisterCoopPastDuelBlanker(SilencerInstance s, int i) { duelBlankerSlots[s] = i; }
        private static double ProfileSeconds(long ticks) { return 0; }
        private void MarkFrameEvent(string msg) {}
        private void PerfDeferredWork(double elapsed, string tag) {}
        private void PerfBusinessApplied(float at, string tag) {}
        private void LogBoth(string msg) {}
        private void SendWorldPacket(byte[] bytes, PeerHandle peer) { sent.Add((byte[])bytes.Clone()); }
        private static int checks;
        private static void Check(bool ok, string what) {
            checks++;
            if (!ok) throw new InvalidOperationException(what);
        }
        private static EtgMultiplayerPlugin Scene(byte slot) {
            Time.unscaledTime = 0;
            SilencerInstance.centers.Clear();
            SilencerInstance.during = null;
            GameManager.Instance = new GameManager();
            return Instance = new EtgMultiplayerPlugin { IsClient = slot != 0, hosting = slot == 0,
                mySlot = slot, localOriginBinding = (uint)(100 + slot) };
        }
        private Peer Join(int slot) {
            Peer p = new Peer { assignedSlot = slot, originBinding = (uint)(100 + slot),
                connectionGeneration = (uint)slot, handle = new PeerHandle { id = slot } };
            peers.Add(p.handle, p);
            return p;
        }
        private byte[] Packet(uint seq, byte origin, bool relay, bool reflects = false) {
            byte[] p = BuildBlankDatagram(new Vector2(seq, origin), 10f, .5f, false, true, true, seq, relay, 0, reflects);
            p[5] = origin;
            return p;
        }
        private void Request(Peer p, uint seq) {
            worldReplayOrigin.AdmitWorldEnvelope(p.originBinding);
            HandleBlankUsed(Packet(seq, (byte)p.assignedSlot, false), p.handle);
        }
        private void Deliver(uint seq, byte origin) { HandleBlankRelay(Packet(seq, origin, true)); }
        private byte[] Broadcast(int point) {
            BroadcastBlankRelay(new Vector2(point, 0), 10, .5f, false, true, true, 0);
            return sent[sent.Count-1];
        }
        private byte LastStatus() {
            for (int i = sent.Count - 1; i >= 0; i--) if (sent[i][4] == MsgBlankAck) return sent[i][6];
            throw new Exception("No ACK");
        }

        private static void HostLoss() {
            EtgMultiplayerPlugin h = Scene(0);
            Peer a = h.Join(1), b = h.Join(2);
            for (uint n = 2; n <= 9; n++) h.Request(a, n);
            ReliableTransactionReceiver ra = h.BlankReceiverFor(a);
            Check(ra.TrackedCount == 7 && h.LastStatus() == BlankAckRejected
                && h.sent[h.sent.Count-1][12] == BlankReasonBusy, "reserved head slot");
            h.Request(b, 1);
            h.TickDeferredBlanks();
            Check(h.BlankReceiverFor(b).ExecutedCount == 1 && ra.ExecutedCount == 0, "unrelated stream blocked");
            Time.unscaledTime = 1.1f;
            h.TickDeferredBlanks();
            Check(ra.TerminalPrefix == 1, "premature abandon");
            Time.unscaledTime = 1.21f;
            h.TickDeferredBlanks();
            Check(ra.TerminalPrefix == 4 && ra.MissingHeadAbandons == 1, "first two successors");
            h.Request(a, 9);
            for (int i = 0; i < 3; i++) h.TickDeferredBlanks();
            Check(ra.TerminalPrefix == 10 && ra.ExecutedCount == 8 && ra.TrackedCount == 0
                && h.blankReplayExpired == 0, "drain after complete loss and busy retry");
            h.Request(a,1);
            Check(h.LastStatus() == BlankAckRejected && ra.ExecutedCount == 8, "late head rerun");
            h = Scene(0); a = h.Join(1);
            for (uint n = 2; n <= 9; n++) h.Request(a,n);
            h.Request(a,1);
            Check(h.LastStatus() == BlankAckAccepted && h.BlankReceiverFor(a).TrackedCount == 8, "head refused");
            h.TickDeferredBlanks();
            Check(SilencerInstance.centers[0] == 1 && SilencerInstance.centers[1] == 2, "reordered head");
            h = Scene(0); a = h.Join(1); b = h.Join(2);
            h.Request(a,5);
            Time.unscaledTime = .6f;
            h.Request(b,5);
            Time.unscaledTime = 1.3f;
            h.TickDeferredBlanks();
            Check(h.BlankReceiverFor(a).TerminalPrefix == 6 && h.BlankReceiverFor(b).TerminalPrefix == 1,
                "per-origin grace and consecutive gaps");
            Time.unscaledTime = 1.9f;
            h.TickDeferredBlanks();
            Check(h.BlankReceiverFor(b).TerminalPrefix == 6, "second lost run");
            Console.WriteLine("PASS 1 host gaps, head reservation, per-origin recovery");
        }

        private static void Scheduling() {
            EtgMultiplayerPlugin c = Scene(3);
            c.Deliver(1,1); c.TickDeferredBlanks();
            c.Deliver(2,1); c.Deliver(3,2); c.Deliver(4,2); c.TickDeferredBlanks();
            Check(c.blankReplays == 3 && c.pendingBlankReplays.Count == 1 && SilencerInstance.centers[1] == 2
                && SilencerInstance.centers[2] == 3, "never-served nonhead wasted budget");
            c.TickDeferredBlanks();
            Check(c.blankReplays == 4, "third replay pending");
            EtgMultiplayerPlugin h = Scene(0);
            Peer a = h.Join(1), b = h.Join(2), d = h.Join(3);
            h.Request(a,1); h.Request(a,2);
            h.Request(b,1); h.Request(d,1);
            h.TickDeferredBlanks();
            Check(h.BlankReceiverFor(a).TerminalPrefix == 2 && h.BlankReceiverFor(b).TerminalPrefix == 2,
                "same-frame per-origin fairness");
            h.TickDeferredBlanks();
            Check(h.blankExecutions == 4 && h.blankServiceAt[3] < h.blankServiceAt[1], "least recently served");
            h = Scene(0); a = h.Join(1); b = h.Join(2);
            h.Request(a,1);
            a.originBinding += 10; a.connectionGeneration += 10;
            h.Request(a,1); h.Request(b,1); h.TickDeferredBlanks();
            Check(h.blankStaleGenerationRejects == 1 && h.blankExecutions == 2
                && h.BlankReceiverFor(a).ExecutedCount == 1, "stale candidate charged or aborted new owner");
            Console.WriteLine("PASS 2 ready-only ordering, fairness and execution budget");
        }

        private static void Baselines() {
            EtgMultiplayerPlugin h = Scene(0);
            Peer a = h.Join(1);
            byte[] one = h.Broadcast(1), two = h.Broadcast(2);
            EtgMultiplayerPlugin c = Scene(1);
            c.BeginBlankFloorNamespace(1,2); c.myFloor = 2;
            c.HandleBlankRelay(two); c.TickDeferredBlanks();
            Check(c.blankReplays == 0 && c.BlankRelayReceiver(0).TerminalPrefix == 1, "first arrival became baseline");
            c.HandleBlankRelay(one); c.TickDeferredBlanks(); c.HandleBlankRelay(two); c.TickDeferredBlanks();
            Check(c.blankReplays == 2 && SilencerInstance.centers[0] == 1 && SilencerInstance.centers[1] == 2,
                "normal floor reorder");
            Instance = h;
            h.blankTransactionCounter = 400;
            Peer late = h.Join(2);
            byte[] cut = h.Broadcast(401), next = h.Broadcast(402);
            Check(BitConverter.ToUInt32(next, 40) == 1 && BitConverter.ToUInt32(next, 44) == 401,
                "host must repeat a stable cut for each slot");
            bool rangeValid;
            Check(WireProtocol.Revision == 255 && next.Length == 52
                && next[32] == 0 && BitConverter.ToUInt32(next,28) == 0 && Whole(next) && Range(next,0,next.Length,out rangeValid) && rangeValid,
                "wire shape or revision");
            WireEnvelope envelope; string error;
            byte[] world = EnvelopeCodec.Write(next, WireProtocol.ScopeFloor, 1, h.sessionEpoch, h.wireSessionId, 11);
            Check(EnvelopeCodec.TryRead(world,world.Length,out envelope,out error)
                && Range(world,envelope.InnerOffset,envelope.InnerLength,out rangeValid) && rangeValid,
                "wrapped baseline invalid");
            byte[] legacy = (byte[])next.Clone();
            Array.Clear(legacy, 36, 16);
            Check(BlankPayloadHash(legacy) == BlankPayloadHash(next), "padding changed legacy payload identity");
            c = Scene(2);
            c.HandleBlankRelay(next); c.TickDeferredBlanks();
            Check(c.blankReplays == 0 && c.BlankRelayReceiver(0).TerminalPrefix == 401, "late head skipped");
            c.HandleBlankRelay(cut); c.TickDeferredBlanks();
            Check(c.blankReplays == 2 && c.BlankRelayReceiver(0).TerminalPrefix == 403, "late join beyond reorder window");
            c = Scene(3); c.Deliver(2,1); c.TickDeferredBlanks();
            Check(c.blankReplays == 0, "legacy no-hint relay skipped 1");
            c.Deliver(1,1); c.TickDeferredBlanks();
            Check(c.blankReplays == 2, "legacy reorder");
            Instance = h; h.sent.Clear();
            late.originBinding++; late.connectionGeneration++;
            Time.unscaledTime = .51f; h.TickBlankRelay();
            Check(h.sent.Count == 4, "old retry reached new generation");
            Check(BitConverter.ToUInt32(h.Broadcast(403),44) == 403, "new audience missing cut");
            h.BeginBlankFloorNamespace(1,2); h.hostFloorCounter = 2;
            Check(h.blankRelays.Count == 0 && BitConverter.ToUInt32(h.Broadcast(1),44) == 1,
                "prior audience or relay leaked to new floor");
            Console.WriteLine("PASS 3 #2 before #1, late cut 401, legacy gates and wire 255");
        }

        private static void Rearm() {
            EtgMultiplayerPlugin c = Scene(3);
            for (int i = 1; i <= 3; i++) {
                c.Deliver(2,1); c.TickDeferredBlanks();
                Check(c.blankRelayGapSince == Time.unscaledTime && c.blankRelayGapSeq == 1, "gap not armed");
                c.blankRelayGapSince = -1f; c.TickDeferredBlanks();
                Check(c.blankRelayGapSince >= 0 && c.blankRelayGapSeq == 1, "inactive same-head timer");
                Time.unscaledTime += 1.25f; c.TickDeferredBlanks();
                Check(c.BlankRelayReceiver(0).TerminalPrefix == 3 && c.blankReplays == i, "repeated floor gap");
                c.Deliver(4,1); c.TickDeferredBlanks();
                c.BeginBlankFloorNamespace(i,i+1); c.myFloor++;
                Check(c.blankRelayGapSeq == 0 && c.blankRelayGapSince < 0, "floor retained gap state");
            }
            c.Deliver(2,3); c.TickDeferredBlanks();
            Time.unscaledTime += 1.25f; c.TickDeferredBlanks();
            Check(c.BlankRelayReceiver(0).TerminalPrefix == 3 && c.blankReplays == 3, "own echo behind hole");
            c.ClearBlankTransactions();
            Check(c.blankRelayGapSeq == 0 && c.blankRelayGapSince < 0 && c.blankStreams.Count == 0, "session cleanup");
            c.Deliver(2,1); c.Deliver(4,1); c.Deliver(6,1);
            Time.unscaledTime += 1.25f; c.TickDeferredBlanks(); c.TickDeferredBlanks();
            Check(c.BlankRelayReceiver(0).TerminalPrefix == 7 && c.blankReplayExpired == 0,
                "multiple old gaps paid serial grace periods");
            Console.WriteLine("PASS 4 time zero, consecutive floor gaps and own echoes");
        }

        private static void Rebind() {
            EtgMultiplayerPlugin c = Scene(1);
            c.BeginBlankRequest(new Vector2(1,0),10,1,false,true,true);
            c.BeginBlankRequest(new Vector2(2,0),10,1,false,true,true);
            c.localOriginBinding++; c.blankTransactionCounter = 0; // SlotAssign
            Time.unscaledTime = .5f;
            c.TickBlankRequests(); c.ResendLastBlankRequestForTest(1);
            Check(c.sent.Count == 2 && c.blankPendingRequests.Count == 0 && c.lastBlankRequestPacket == null,
                "replayed old requests after reset");
            c.BeginBlankRequest(new Vector2(3,0),10,1,false,true,true);
            c.BeginBlankRequest(new Vector2(4,0),10,1,false,true,true);
            c.localOriginBinding++; c.blankTransactionCounter = 0;
            c.BeginBlankRequest(new Vector2(9,0),10,1,false,true,true);
            Time.unscaledTime += .5f; c.TickBlankRequests();
            Check(c.sent.Count == 6 && c.blankPendingRequests.Count == 1 && c.blankTransactionCounter == 1
                && BitConverter.ToSingle(c.sent[5],8) == 9 && BitConverter.ToUInt32(c.sent[5],24) == 1,
                "new send raced retry tick");
            EtgMultiplayerPlugin host = Scene(0);
            Peer peer = host.Join(1);
            host.worldReplayOrigin.AdmitWorldEnvelope(peer.originBinding);
            peer.originBinding += 20; peer.connectionGeneration++;
            host.HandleBlankUsed(c.sent[0],peer.handle);
            Check(host.sent.Count == 0 && host.pendingBlankReplays.Count == 0, "in-flight old request survived rebind");
            host.Request(peer,1); host.TickDeferredBlanks();
            Check(host.blankExecutions == 1 && host.LastStatus() == BlankAckExecuted,"new namespace rejected");
            Console.WriteLine("PASS 5 same-floor binding reset before retry and before new send");
        }

        private sealed class Step { public SilencerInstance silencer; }
        private static void Reflections() {
            EtgMultiplayerPlugin h = Scene(0);
            Peer p = h.Join(1);
            h.Join(2);
            h.worldReplayOrigin.AdmitWorldEnvelope(p.originBinding);
            h.HandleBlankUsed(h.Packet(1,1,false,true),p.handle);
            h.TickDeferredBlanks();
            byte[] reflected = h.sent[h.sent.Count-1];
            Check((reflected[6] & BlankFlagReflectsBullets) != 0, "client Elder flag lost at host");
            GameManager.Instance.PrimaryPlayer.elder = true;
            h.EmitLocalBlank(new Vector2(),10,1,false,true,true,"ForceBlank");
            Check((h.sent[h.sent.Count-1][6] & BlankFlagReflectsBullets) != 0, "host Elder flag lost");
            GameManager.Instance.PrimaryPlayer.elder = false;
            GameManager.Instance.PrimaryPlayer.passiveItems.Add(new BlankModificationItem { BlankReflectsEnemyBullets = true });
            h.EmitLocalBlank(new Vector2(),10,1,false,true,true,"ForceBlank");
            Check((h.sent[h.sent.Count-1][6] & BlankFlagReflectsBullets) != 0, "host passive reflection lost");

            EtgMultiplayerPlugin c = Scene(2);
            Projectile tracked = new Projectile(), local = new Projectile();
            c.projectilesState.remoteProjectileIds.Add(tracked,7);
            bool safeDuringCall = false;
            SilencerInstance.during = delegate { safeDuringCall = BlankSkipsProjectile(tracked); };
            c.HandleBlankRelay(reflected);
            reflected[6] = BlankFlagRelay; // receive buffer was released
            c.TickDeferredBlanks();
            Check(safeDuringCall && SilencerInstance.last.ForceNoDamage, "hostile observer replica cleared");
            SilencerInstance.during = null;
            Step step = new Step { silencer = SilencerInstance.last };
            handleSilenceThisField = typeof(Step).GetField("silencer");
            SilencerInstance previous;
            HandleSilenceMoveNextPrefix(step,out previous);
            Check(BlankSkipsProjectile(tracked) && !BlankSkipsProjectile(local), "deferred range must protect only tracked IDs");
            HandleSilenceMoveNextFinalizer(true,previous,null);
            Check(!BlankSkipsProjectile(tracked), "reflection leaked outside the active step");
            HandleSilenceMoveNextPrefix(step,out previous);
            Check(BlankSkipsProjectile(tracked), "hold lost reflection context");
            HandleSilenceMoveNextFinalizer(false,previous,null);
            Check(observingReflectiveBlanks.Count == 0, "silencer retained after completion");
            tracked.collidesWithPlayer = false; tracked.collidesWithEnemies = true;
            Check(BlankSkipsProjectile(tracked), "snapshot-first reflected replica cleared");
            tracked.collidesWithPlayer = true; tracked.collidesWithEnemies = false;
            bool ordinary = true;
            SilencerInstance.during = delegate { ordinary = BlankSkipsProjectile(tracked); };
            c.Deliver(2,1); c.TickDeferredBlanks();
            Check(!ordinary, "regular blank stopped clearing replicas");
            Console.WriteLine("PASS 6 reflection flag and replica lifetime across native steps");
        }

        private static void RemoteAmmolets() {
            EtgMultiplayerPlugin host = Scene(0);
            Peer sender = host.Join(1);
            host.Join(2);
            AIActor near = new AIActor { CenterPosition = new Vector2(3, 1) };
            AIActor far = new AIActor { CenterPosition = new Vector2(1, 5), behaviorSpeculator = null };
            AIActor outside = new AIActor { CenterPosition = new Vector2(1, 6) };
            GameManager.Instance.Dungeon.room.enemies.AddRange(new[] { near, far, outside });
            byte[] request = host.Packet(1, 1, false);
            host.WriteBlankCapability(request, 1, new[] { 322, 344, 322 });
            host.worldReplayOrigin.AdmitWorldEnvelope(sender.originBinding);
            bool beforeDamage = false;
            SilencerInstance.during = delegate { beforeDamage = near.effects.Count == 4; };
            host.HandleBlankUsed(request, sender.handle);
            host.TickDeferredBlanks();
            Check(host.LastStatus() == BlankAckExecuted, "ammolet request not executed");
            Check(beforeDamage && string.Join(",", near.effects.ToArray()) == "fire,poison,freeze,fire",
                "remote ammolet effects missing or out of order before radial damage");
            Check(near.behaviorSpeculator.stuns.Count == 2 && near.behaviorSpeculator.stuns[0] == 1.5f,
                "per-item stun at radius boundary");
            Check(string.Join(",", far.effects.ToArray()) == "poison,freeze" && outside.effects.Count == 0
                && outside.behaviorSpeculator.stuns.Count == 0, "ammolet range or chance boundary");
            byte[] relay = host.sent[host.sent.Count - 1];
            host.HandleBlankUsed(request, sender.handle);
            host.TickDeferredBlanks();
            Check(near.effects.Count == 4 && near.behaviorSpeculator.stuns.Count == 2, "retry reapplied ammolets");
            EtgMultiplayerPlugin observer = Scene(2);
            GameManager.Instance.Dungeon.room.enemies.Add(near);
            observer.HandleBlankRelay(relay);
            observer.TickDeferredBlanks();
            Check(observer.blankReplays == 1 && near.effects.Count == 4 && near.behaviorSpeculator.stuns.Count == 2,
                "observer replay applied authoritative ammolets");
        }
        private static void NativeFailures() {
            EtgMultiplayerPlugin h = Scene(0);
            Peer a = h.Join(1);
            ReliableTransactionReceiver ledger = h.BlankReceiverFor(a);
            h.environmentAttribution.Set(2, Time.unscaledTime - 0.75f);
            EnvironmentAttributionCore.Snapshot before = h.environmentAttribution.Capture();
            h.Request(a,1); GameObject.FailSetup = true; h.TickDeferredBlanks();
            EnvironmentAttributionCore.Snapshot after = h.environmentAttribution.Capture();
            Check(ledger.StateOfSequence(1) == TxnState.Aborted && h.LastStatus() == BlankAckRejected
                && h.blankExecutions == 0 && h.blankRelays.Count == 0 && after.Slot == before.Slot && after.ExpiresAt == before.ExpiresAt,
                "pre-effect failure committed");
            h.Request(a,2); SilencerInstance.ThrowAfterStart = true; h.TickDeferredBlanks();
            Check(ledger.StateOfSequence(2) == TxnState.Indeterminate && ledger.IndeterminateCount == 1
                && ledger.TerminalPrefix == 3 && h.LastStatus() == BlankAckRejected && h.blankReplays == 0
                && h.blankExecutions == 0 && h.blankRelays.Count == 0 && h.BlankExecutionsOf(2) == 0,
                "partial effect reported executed or blocked progress");
            Check(!h.replayingBlank && h.applyingEffectAttributionSlot == -1 && h.freezeHitAttribution.Current == -1
                && h.duelBlankerSlots.Count == 0 && blankDamageSilencer == null, "native failure leaked context");
            h.Request(a,1); h.Request(a,2); h.TickDeferredBlanks();
            Check(h.LastStatus() == BlankAckRejected && SilencerInstance.centers.Count == 1,
                "retry of uncertain effect");
            h.Request(a,3); h.TickDeferredBlanks();
            Check(ledger.ExecutedCount == 1 && h.blankRelays.Count == 1 && h.LastStatus() == BlankAckExecuted
                && h.blankExecutions == 1 && h.blankReplays == 1 && h.BlankExecutionsOf(3) == 1,
                "successor stalled after uncertain execution");
            byte[] mod = h.Packet(4,1,false);
            mod[32] = 1; WriteBlankBits(mod,36,5);
            h.HandleBlankUsed(mod,a.handle); h.TickDeferredBlanks();
            Check(ledger.StateOfSequence(4) == TxnState.Executed && h.blankRelays.Count == 2
                && ledger.TerminalPrefix == 5 && h.LastStatus() == BlankAckExecuted
                && h.blankExecutions == 2, "user-bound modifier callback entered during remote replay");
            EtgMultiplayerPlugin c = Scene(2);
            c.Deliver(1,1); c.Deliver(2,1);
            SilencerInstance.ThrowAfterStart = true;
            c.TickDeferredBlanks(); c.Deliver(1,1); c.TickDeferredBlanks();
            Check(c.BlankRelayReceiver(0).StateOfSequence(1) == TxnState.Indeterminate
                && c.blankReplays == 1 && SilencerInstance.centers.Count == 2 && c.sent.Count == 0,
                "observer retried uncertain native effect");
            Console.WriteLine("PASS 7 explicit abort, uncertain retirement, no execution ACK or replay");
        }

        private static IEnumerator Delayed(TableFlipItem item) {
            yield return null;
            TableBlankPostfix(item, null);
        }
        private static void TableTech() {
            EtgMultiplayerPlugin c = Scene(1);
            TableFlipItem item = new TableFlipItem();
            FlippableCover remote = new FlippableCover { id = 41 }, own = new FlippableCover { id = 42 };
            c.tableFlipOrigins[41] = new TableFlipOrigin { slot = 2, binding = 102 };
            c.tableFlipOrigins[42] = new TableFlipOrigin { slot = 1, binding = c.localOriginBinding };
            IEnumerator r = null, o = null;
            remote.onFlip = delegate {
                TableBlankPostfix(item,null);
                r = Delayed(item); TableBlankRoutinePostfix(null,ref r);
            };
            own.onFlip = delegate { o = Delayed(item); TableBlankRoutinePostfix(new object[] { own },ref o); };
            Check(c.TryApplyTableFlip(remote,new Vector2(),1) && r.MoveNext() && c.sent.Count == 0,
                "remote immediate callback bounced");
            Time.unscaledTime = .1f;
            Check(c.TryApplyTableFlip(own,new Vector2(),1) && o.MoveNext() && !o.MoveNext() && c.sent.Count == 1,
                "authorized local flip suppressed by preceding replay");
            TableBlankPostfix(item,null);
            Check(c.sent.Count == 2 && c.worldReplayOrigin.ReplayTable == null, "local callback leaked suppression across yield");
            Time.unscaledTime = 4f;
            Check(!r.MoveNext() && c.sent.Count == 2 && c.worldReplayOrigin.ReplayTable == null && !c.environmentState.replayingTableFlip,
                "delayed remote blank bounced after timer would expire");
            IEnumerator completion = Delayed(item);
            TableBlankRoutinePostfix(new object[] { remote },ref completion);
            Check(completion.MoveNext() && !completion.MoveNext() && c.sent.Count == 2, "completion lost table identity");
            Console.WriteLine("PASS 8 table-specific immediate, delayed and local callbacks");
        }

        private static void WarmStress() {
            EtgMultiplayerPlugin host = Scene(0);
            Peer p = host.Join(1); host.Request(p,2);
            EtgMultiplayerPlugin client = Scene(2);
            client.Deliver(2,1);
            ReliableTransactionReceiver r = new ReliableTransactionReceiver();
            TransactionKey k = new TransactionKey(Guid.NewGuid(), Guid.NewGuid(), TransactionDomains.Blank,1);
            bool ok = true;
            long bytes = 0;
            for (int pass = 0; pass < 2; pass++) {
                int iterations = pass == 0 ? 2048 : 16000;
                long start = GC.GetAllocatedBytesForCurrentThread();
                for (int n = 0; n < iterations; n++) {
                    // Two genuinely blocked schedulers, plus a continuously
                    // rolling receive/gap/commit and retransmission cache.
                    host.TickDeferredBlanks();
                    client.TickDeferredBlanks();
                    ulong seq = r.TerminalPrefix + 1;
                    k.TxnId = seq;
                    ok &= r.Receive(seq,k,5u,0f,r.CanAdmitWithHeadroom(seq,8)).Outcome == ReceiveOutcome.AcceptedOutOfOrder;
                    ok &= r.RecoverMissingHeads(1.3f,1.2f,1u) == 1;
                    r.MarkExecuting(seq); r.Commit(seq,9u);
                    ok &= r.Receive(seq,k,5u,0f).State == TxnState.Executed;
                }
                bytes = GC.GetAllocatedBytesForCurrentThread() - start;
            }
            Check(ok && r.ExecutedCount == 18048 && r.RecentResultCount == 256 && r.TrackedCount == 0
                && r.BusinessRecordCount == 0 && client.blankCausalOrderDeferrals >= 16000
                && host.blankCausalOrderDeferrals >= 16000, "stress progression or cache");
            Check(bytes == 0, "warm allocation bytes: " + bytes);
            Console.WriteLine("PASS warm stream + blocked host/client schedulers: 16000 cycles, {0} B",bytes);
        }
        public static int Main() {
            try {
                HostLoss(); Scheduling(); Baselines(); Rearm(); Rebind(); Reflections();
                RemoteAmmolets(); NativeFailures(); TableTech(); WarmStress();
                Console.WriteLine("R7_BLANKS_SYNC checks={0} failures=0 native=false network=false",checks);
                return 0;
            } catch (Exception error) {
                Console.Error.WriteLine(error); return 1;
            }
        }
    }
}
'@
$replayCore = 'internal sealed class EnvironmentReplayQueueCore { ' +
    (Section EnvironmentState 'private bool replayingTableFlip;' 'private FlippableCover playerTableFlipSource;') +
    (Section EnvironmentState 'internal bool ReplayingTableFlip {' 'internal FlippableCover PlayerTableFlipSource {') +
    (Section EnvironmentState 'internal void BeginTableReplay()' 'internal void BeginTrapReplay()') + '}'
$freezeCore = Section FreezeHits 'internal sealed class FreezeHitAttributionSlotCore' 'public partial class EtgMultiplayerPlugin'
$fixture = $fixture.Replace('__REPLAY_CORE__',$replayCore).Replace('__FREEZE_CORE__',$freezeCore)
$fixture = $fixture.Replace('__ORIGIN__',$originType).Replace('__FLIP__',$nativeFlip).
    Replace('__EFFECT_SCOPE__',(Section Combat 'private readonly EtgMultiplayerEffectAttributionState effectAttributionState' 'private void ResetEffectAttributionScope(')).
    Replace('__WHOLE__',$gates.Whole).Replace('__RANGE__',$gates.Range).Replace('__PACKET_MEMBERS__',$gates.Members)
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$work = Join-Path ([IO.Path]::GetTempPath()) ('.r7-blanks-' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $work 'Offline.cs'
$exe = Join-Path $work 'Offline.exe'
$oldTemp,$oldTmp = $env:TEMP,$env:TMP
$null = New-Item -ItemType Directory -Path $work -ErrorAction Stop
try {
    Assert-PlainPath $work
    $env:TEMP = $env:TMP = $work
    [IO.File]::WriteAllText($cs,$fixture)
    & "$fw\csc.exe" /nologo /noconfig /langversion:5 /optimize+ /codepage:65001 '/nowarn:0649,0414,0169' "/r:$fw\System.dll" "/r:$fw\System.Core.dll" "/out:$exe" $cs @inputs
    if ($LASTEXITCODE) { throw "R7 compile failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE) { throw "R7 tests failed: $LASTEXITCODE" }
} finally {
    $env:TEMP,$env:TMP = $oldTemp,$oldTmp
    Assert-PlainPath $work
    foreach ($path in @($exe,$cs)) {
        if (Test-Path -LiteralPath $path) {
            Assert-PlainPath $path
            [IO.File]::Delete($path)
        }
    }
    [IO.Directory]::Delete($work,$false)
}
