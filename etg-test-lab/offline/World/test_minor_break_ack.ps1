param([string]$CoreDir)
$ErrorActionPreference = 'Stop'
$root = Join-Path $PSScriptRoot '../../..'
$source = & (Join-Path $root 'tools/extract_product_members.ps1') -Source (Join-Path $root 'src') -Domain Environment
$members = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source).GetRoot().Members.Members.Members
$methods = foreach ($name in 'ApplyEnvironmentRequest','MinorBreakPrefix','MinorBreakPostfix','MajorDamagePrefix','SendEnvironmentRequest','EnvironmentObjectStarted',
    'EnvironmentState','PublishBreakable','PublishEnvironmentState','BuildEnvironmentStatePacket') {
    $method = @($members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($method.Count -ne 1) { throw "Expected one $name" }
    $method[0].ToString()
}
$constants = 'EnvironmentMinor','EnvironmentMajor','EnvironmentObject','EnvironmentChest','EnvironmentFlipRequest','EnvironmentOpened',
    'EnvironmentSourceHostRequest','EnvironmentAckApplied','EnvironmentAckTerminal','EnvironmentAckUnknown','EnvironmentAckBusy',
    'EnvironmentAlive','EnvironmentBroken','EnvironmentTrap','EnvironmentTriggered','EnvironmentTableSpawn','EnvironmentSpawned',
    'EnvironmentPacketSize','EnvironmentFlipDirectionOffset','MsgEnvironmentState','ChestFuseDuration'
foreach ($field in $members.Declaration.Variables) {
    if ($field.Identifier.ValueText -cin $constants) { $methods += $field.Parent.Parent.ToString() }
}
$fixture = @'
using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using EtgMultiplayer;
using PeerHandle = System.Int32;
#if FRAMEWORK
using HarmonyLib;
using MonoMod.RuntimeDetour;
#endif

public class Component {
    public Component transform { get { return this; } }
    public Vector2 position;
    public T GetComponent<T>() where T:class { return this as T; }
}
public class Chest : Component { public string overrideOpenAnimName; }
public class DraGunRoomPlaceable {}
public class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float z; }
static class BraveTime { public const float ScaledTimeSinceStartup=0; }
public class MinorBreakable : Component {
    public bool IsBroken, Blocked, Disabled, Throws;
    public int Calls, Attempts;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Break() {
#if FRAMEWORK
        Native();
#else
        if (EtgMultiplayerPlugin.MinorBreakPrefix(this)) Intercept(item => item.Native(), this);
        EtgMultiplayerPlugin.MinorBreakPostfix(this);
#endif
    }
    public static void Intercept(Action<MinorBreakable> next, MinorBreakable item) {
        item.Attempts++;
        if (!item.Blocked) next(item);
    }
    void Native() {
        Calls++;
        if (Throws) throw new InvalidOperationException("native");
        if (!Disabled) IsBroken = true;
    }
}
public struct Vector2 {
    public float x,y;
    public Vector2(float horizontal, float vertical) { x=horizontal; y=vertical; }
}
public class MajorBreakable : Component {
    public bool IsDestroyed;
    public float HitPoints;
    public int Calls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void ApplyDamage(float damage, Vector2 direction, bool first, bool second, bool third) {
#if !FRAMEWORK
        if (!EtgMultiplayerPlugin.MajorDamagePrefix(this, damage, direction, first, second, third)) return;
#endif
        Calls++;
    }
}
public class FlippableCover : Component {
    public float damage;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start() { damage=5; }
    public static void Intercept(Action<FlippableCover> next, FlippableCover table) { next(table); table.damage=0; }
}
public class BreakableObject : Component { public void Break() { throw new Exception(); } }
public class EtgMultiplayerPlugin {
    const byte EnvironmentChestCarried=7, EnvironmentChestFuseLit=9, EnvironmentSellPit=EnvironmentWire.SellPit, ProtocolRevision=255;
    const uint Magic=0x4D475445;
    const int BossRewardChestPacketSize=50;
    enum ChestRejectReason { None, NotFound, Terminal }
    internal class EnvironmentLedger { public void Wake(EnvironmentState state) {} }
    class Scene {
        public HashSet<Component> environmentSceneObjects = new HashSet<Component>();
        public List<Component> minorList = new List<Component>(), majorList = new List<Component>(),
            breakableList = new List<Component>(), tableList = new List<Component>();
        public Dictionary<int,float> environmentIndexMissingUntil = new Dictionary<int,float>();
        public bool replayingEnvironment = false;
        public uint terminalAudience = 3;
        public int environmentRequestsApplied;
        public Dictionary<int,int> chestIdAliases = new Dictionary<int,int>();
        public Dictionary<int,EnvironmentState> environmentStates = new Dictionary<int,EnvironmentState>();
    }
    static EtgMultiplayerPlugin Instance;
    static class Time { public const float unscaledTime = 1; }
    static class Mathf {
        public static float Clamp(float value,float low,float high) { return Math.Max(low,Math.Min(value,high)); }
        public static float Min(float left,float right) { return Math.Min(left,right); }
        public static float Max(float left,float right) { return Math.Max(left,right); }
    }
    static class environmentAttribution { public static void Set(int slot, float now) {} }
    readonly Scene environmentState = new Scene();
    readonly MinorBreakable target = new MinorBreakable { position=new Vector2(3.5f,-7.25f) };
    bool sessionStarted = true, IsClient = false;
    bool verboseLogs=false;
    readonly List<byte[]> published = new List<byte[]>();
    int replies, errors;
    byte status;
    float applied;
    Component FindEnvironmentObject(int id, byte kind, Vector2 position, byte source) {
        return id==17 && kind==EnvironmentMinor && source==EnvironmentSourceHostRequest ? target : null;
    }
    bool IsExcludedMajorBreakable(MajorBreakable item) { throw new Exception(); }
    bool IsChestCarrySourceTerminal(int id) { throw new Exception(); }
    int ResolveChestIdAlias(int id) { throw new Exception(); }
    byte OpenChestForClient(int id, Vector2 pos, bool paid, int slot, uint txn, PeerHandle source, out int alias, out ChestRejectReason reason) { throw new Exception(); }
    byte ReplyEnvironmentTerminalState(int id, uint txn, PeerHandle peer) { throw new Exception(); }
    byte ApplyEnvironmentFlipRequest(byte[] packet, int id, int slot, uint txn, PeerHandle peer) { throw new Exception(); }
    bool EnvironmentSceneReady() { throw new Exception(); }
    class NpcPersonalRewardSource { public int variantRequest = 0; }
    static NpcPersonalRewardSource NpcPersonalSource(MajorBreakable item) { return null; }
    bool IsExcludedMajorEnvironmentView(Component item) { return false; }
    bool IsNpcPersonalReward(Component item) { return false; }
    bool TransportReady=true, HasManualPeer=true;
    int EnvironmentId(byte kind, Component item) {
        if (item is MajorBreakable && kind==EnvironmentMajor) return 17;
        if (item != target || kind != EnvironmentMinor) throw new Exception("wrong breakable or kind");
        return 17;
    }
    static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
    uint transactions;
    int builds, sends;
    bool IsBreakableEnvironmentKind(byte kind) { return kind == EnvironmentMajor || kind == EnvironmentMinor; }
    bool SuppressBreakableHit(byte kind, int id, float damage, bool force) { return false; }
    uint ResolveEnvironmentTransaction() { return ++transactions; }
    byte[] BuildEnvironmentRequestPacket(int id,byte kind,float damage,Vector2 position,uint txn,Vector2 direction,bool enemy,bool explosion,bool force) {
        builds++;
        return BitConverter.GetBytes(damage);
    }
    void DispatchEnvironmentRequest(byte[] packet,int id,uint txn) {
        if (txn == 0) txn = ResolveEnvironmentTransaction();
        if (id != 17 || txn != ++sends || BitConverter.ToSingle(packet,0) != 2.5f) throw new Exception("unexpected damage request");
    }
    void DropCursePotState(Component item) {}
    void CaptureKickableBreak(Component item) {}
    void BroadcastWorldPacket(byte[] packet) { published.Add(packet); }
    void SendSellPitSnapshot(EnvironmentState state, byte[] packet) { throw new Exception("wrong route"); }
    void LogBoth(string message) { errors++; }
    void SendEnvironmentAck(PeerHandle peer, byte result, uint txn, int id, float amount, byte reason=0, int alias=0) {
        if (peer != 42 || txn != 23 || id != 17) throw new Exception("wrong recipient or transaction");
        replies++; status=result; applied=amount;
    }

    void Check(string label, byte expected, int attempts, int calls, int failures, int total = 0) {
        byte[] packet = new byte[40];
        packet[8] = 17; packet[25] = EnvironmentMinor;
        int before = replies;
        byte result = ApplyEnvironmentRequest(packet, 2, 23, 42);
        int success = expected == EnvironmentAckApplied ? 1 : 0;
        if (result != expected || replies != before+1 || status != expected || applied != success ||
            environmentState.environmentRequestsApplied != total || published.Count != total || environmentState.environmentStates.Count != total ||
            target.Attempts != attempts || target.Calls != calls || errors != failures || target.IsBroken != (expected != EnvironmentAckUnknown))
            throw new Exception(label+": ack="+status+" amount="+applied+" counted="+environmentState.environmentRequestsApplied+
                " published="+published.Count+" attempts="+target.Attempts+" native="+target.Calls+" errors="+errors);
        if (total == 0) return;
        EnvironmentState state = environmentState.environmentStates[17];
        if (state.id != 17 || state.kind != EnvironmentMinor || !state.destroyed || state.hitPoints != 0f ||
            state.lastStatus != EnvironmentBroken || state.revision != 1)
            throw new Exception(label+": wrong minor terminal state");
        byte[] sent = published[0];
        if (sent.Length != EnvironmentPacketSize || sent[4] != MsgEnvironmentState || BitConverter.ToInt32(sent,8) != 17 ||
            BitConverter.ToUInt32(sent,12) != 1 || BitConverter.ToSingle(sent,16) != target.position.x ||
            BitConverter.ToSingle(sent,20) != target.position.y || sent[24] != EnvironmentBroken ||
            sent[25] != EnvironmentMinor || BitConverter.ToSingle(sent,28) != 0f)
            throw new Exception(label+": wrong outbound minor state");
    }
    static void Cases() {
        Instance = new EtgMultiplayerPlugin { IsClient=true };
        var table = new FlippableCover();
#if FRAMEWORK
        table.Start();
#else
        FlippableCover.Intercept(value => value.Start(), table);
        EnvironmentObjectStarted(table);
#endif
        if (Instance.environmentState.tableList.Count != 1 || Instance.environmentState.tableList[0] != table)
            throw new Exception("table not indexed");
        var major = new MajorBreakable();
        foreach (float damage in new[] {table.damage, -1f, float.NaN, float.PositiveInfinity})
            major.ApplyDamage(damage, new Vector2(), false,false,false);
        if (table.damage != 0 || Instance.transactions != 0 || Instance.builds != 0 || Instance.sends != 0 || major.Calls != 0)
            throw new Exception("invalid request took transaction or ran native");
        major.ApplyDamage(2.5f, new Vector2(), false,false,false);
        if (Instance.transactions != 1 || Instance.builds != 1 || Instance.sends != 1 || major.Calls != 0)
            throw new Exception("positive damage not exclusively sent to host");
        Instance.environmentState.replayingEnvironment=true;
        major.ApplyDamage(0, new Vector2(), false,false,false);
        if (major.Calls != 1) throw new Exception("replay suppressed");
        Instance.environmentState.replayingEnvironment=false;
        Instance.IsClient=false;
        major.ApplyDamage(0, new Vector2(), false,false,false);
        if (major.Calls != 2) throw new Exception("host suppressed");
        Instance.sessionStarted=false;
        Instance.IsClient=true;
        major.ApplyDamage(0, new Vector2(), false,false,false);
        if (Instance.transactions != 1 || Instance.builds != 1 || Instance.sends != 1 || major.Calls != 3)
            throw new Exception("positive damage, replay, host or offline path changed");
        Instance = new EtgMultiplayerPlugin();
        Instance.Check("permitted", EnvironmentAckApplied, 1, 1, 0, 1);
        MinorBreakPostfix(Instance.target);
        Instance.Check("repeat after publication", EnvironmentAckTerminal, 1, 1, 0, 1);
        Instance = new EtgMultiplayerPlugin(); Instance.target.Blocked = true;
        Instance.Check("detour veto", EnvironmentAckUnknown, 1, 0, 0);
        Instance = new EtgMultiplayerPlugin(); Instance.target.Disabled = true;
        Instance.Check("disabled", EnvironmentAckUnknown, 1, 1, 0);
        Instance = new EtgMultiplayerPlugin(); Instance.target.IsBroken = true;
        Instance.Check("already broken", EnvironmentAckTerminal, 0, 0, 0);
        Instance = new EtgMultiplayerPlugin(); Instance.target.Throws = true;
        Instance.Check("native exception", EnvironmentAckUnknown, 1, 1, 1);
    }
    public static int Main(string[] args) {
        try { Run(args); return 0; }
        catch (Exception failure) { Console.Error.WriteLine(failure.Message); return 1; }
    }
    static void Run(string[] args) {
#if FRAMEWORK
        var harmony = new Harmony("fixture.etgm.minor.break");
        var original = typeof(MinorBreakable).GetMethod("Break");
        Action patch = () => {
            harmony.Patch(original, new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MinorBreakPrefix"),
                new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MinorBreakPostfix"));
            harmony.Patch(typeof(MajorBreakable).GetMethod("ApplyDamage"), new HarmonyMethod(typeof(EtgMultiplayerPlugin), "MajorDamagePrefix"));
            harmony.Patch(typeof(FlippableCover).GetMethod("Start"), postfix:new HarmonyMethod(typeof(EtgMultiplayerPlugin), "EnvironmentObjectStarted"));
        };
        if (args[0] == "harmony-first") patch();
        using (var hook = new Hook(original, typeof(MinorBreakable).GetMethod("Intercept")))
        using (var slide = new Hook(typeof(FlippableCover).GetMethod("Start"), typeof(FlippableCover).GetMethod("Intercept"))) {
            if (args[0] == "detour-first") patch();
            Cases();
        }
#else
        Cases();
#endif
        Console.WriteLine("PASS minor break ACK, terminal ledger and broadcast: " + args[0]);
    }
'@
$scratch = [IO.Directory]::CreateTempSubdirectory('minor-ack-').FullName
try {
    $options = @()
    $orders = @('model')
    if ($CoreDir) {
        $orders = @('harmony-first','detour-first')
        $options += '/define:FRAMEWORK'
        foreach ($name in '0Harmony','MonoMod.RuntimeDetour','MonoMod.Utils','Mono.Cecil') {
            $copy = Join-Path $scratch "$name.dll"
            [IO.File]::Copy((Join-Path $CoreDir "$name.dll"), $copy)
            $options += "/reference:$copy"
        }
    }
    $program = Join-Path $scratch 'MinorAck.cs'
    $exe = Join-Path $scratch 'MinorAck.exe'
    [IO.File]::WriteAllLines($program, @($fixture) + $methods + '}')
    $wire = Get-ChildItem -LiteralPath (Join-Path $root src) -File -Recurse | Where-Object Name -in 'EtgMultiplayerProjectileWire.cs','EnvironmentWire.cs'
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /utf8output /codepage:65001 /nowarn:0649 "/out:$exe" @options $program $wire.FullName
    if ($LASTEXITCODE) { throw 'Minor ACK fixture compilation failed' }
    foreach ($order in $orders) {
        & $exe $order
        if ($LASTEXITCODE) { throw "Minor ACK failed: $order" }
    }
} finally {
    [IO.Directory]::Delete($scratch, $true)
}
