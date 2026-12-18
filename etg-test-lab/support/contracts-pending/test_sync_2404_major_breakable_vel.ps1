# Offline regression for #2404. Compile the actual publisher, state codec and
# breakable replay path against a recording MajorBreakable, without Unity DLLs.
$ErrorActionPreference = 'Stop'
$src = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Environment
function Section([string]$from, [string]$until, [string]$code = $src) {
    $a = $code.IndexOf($from, [StringComparison]::Ordinal)
    if ($a -lt 0) { throw "Missing section: $from" }
    $b = $code.IndexOf($until, $a, [StringComparison]::Ordinal)
    if ($b -lt 0) { throw "Missing end: $until" }
    $code.Substring($a, $b - $a)
}

# Omit dispatch to unrelated custom wire formats and trap/column replay.
# Keep packet validation, revision handling and the complete breakable branch.
$path = Section 'public static void MajorDamagePostfix(' 'private bool ReadFoldingTableSource('
$path = $path.Replace((Section 'if (IsClient && packet.Length >= RatTrapdoorWire.Header' 'if (!IsClient || (packet.Length != EnvironmentPacketSize' $path), '')
$path = $path.Replace((Section 'if (packet[25] == RatMazeWire.EnvironmentKind)' 'int id = BitConverter.ToInt32(packet, 8);' $path), '')
$path = $path.Replace((Section 'if (kind == EnvironmentChest && packet[24] == EnvironmentChestCarried)' 'if (target == null) target = FindEnvironmentObject(' $path), '')
$production = @(
    Section 'private const byte MsgTableFlip =' 'private readonly Dictionary<int, uint> tableRevisions'
    Section 'public static void MajorBreakPostfix(' 'public static bool MajorDamagePrefix('
    Section 'private bool TryReplayMajorHitPoints(' 'public static bool BreakableObjectPrefix('
    $path
) -join [Environment]::NewLine

$program = @'
using System;
using System.Collections.Generic;

class EtgMultiplayerPlugin
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero;
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator *(Vector2 a, float b) { return new Vector2(a.x * b, a.y * b); }
    }
    public class Component
    {
        public int id;
        public Vector2 position;
        public Component transform { get { return this; } }
        public T GetComponent<T>() where T : class { return null; }
    }
    public class MajorBreakable : Component
    {
        public float HitPoints = 50f;
        public bool IsDestroyed;
        public int calls;
        public Vector2 received;
        public void Break(Vector2 v) { calls++; received = v; IsDestroyed = true; }
        public void ApplyDamage(float amount, Vector2 v, bool a, bool b, bool c) { HitPoints -= amount; }
    }
    class MinorBreakable : Component { public bool goopsOnBreak, canSpawnFairy, IsBroken; public void Break() {} }
    class BreakableObject : Component { public void Break() {} }
    class Chest : Component { public string overrideOpenAnimName; public object routine; }
    class FlippableCover {}
    class DraGunRoomPlaceable {}
    class ShrineChestResult { public byte prefab, lootKind, chestType, identifier; public ushort flags; public float x, y, z; }
    class EnvironmentLedger : Dictionary<int, EnvironmentState> { public void Wake(EnvironmentState state) {} }
    static class Time { public static float unscaledTime; }
    static class BraveTime { public static float ScaledTimeSinceStartup; }
    static class Mathf
    {
        public static float Clamp(float x, float lo, float hi) { return Math.Max(lo, Math.Min(hi, x)); }
        public static float Min(float x, float y) { return Math.Min(x, y); }
    }
    static class ProjectileWire
    {
        public static void WriteSingle(byte[] p, int i, float x) { BitConverter.GetBytes(x).CopyTo(p, i); }
        public static void WriteUInt32(byte[] p, int i, uint x) { BitConverter.GetBytes(x).CopyTo(p, i); }
        public static void WriteUInt16(byte[] p, int i, ushort x) { BitConverter.GetBytes(x).CopyTo(p, i); }
    }
    const uint Magic = 1;
    const byte ProtocolRevision = 255, MaxPeers = 4, BossRewardChestPacketSize = 50, EnvironmentSourceState = 1;
    const byte EnvironmentSellPit = 20, EnvironmentDragunBridge = 21, EnvironmentChestCarried = 22,
        EnvironmentTruthChestUnsealed = 23, EnvironmentChestFuseLit = 24, EnvironmentChestFuseExploded = 25,
        EnvironmentChestMimicTransformed = 26;
    static EtgMultiplayerPlugin Instance;
    bool IsClient, sessionStarted = true, verboseLogs, replayingEnvironment, replayingCoopChestBreak, held;
    uint terminalAudience;
    byte[] sent;
    int sends;
    MajorBreakable target;
    EnvironmentLedger environmentStates = new EnvironmentLedger();
    Dictionary<int, byte[]> pendingEnvironmentReplays = new Dictionary<int, byte[]>();
    Dictionary<int, byte[]> pendingEnvironmentStates = new Dictionary<int, byte[]>();
    bool[] environmentKindWarm = new bool[32];
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }
    static int EnvironmentId(byte kind, Component c) { return c.id; }
    bool IsExcludedMajorBreakable(Component c) { return false; }
    bool IsExcludedMajorEnvironmentView(Component c) { return false; }
    bool IsNpcPersonalReward(Component c) { return false; }
    bool IsChestCarrySourceTerminal(int id) { return false; }
    void BroadcastWorldPacket(byte[] p) { sends++; sent = p; }
    void SendSellPitSnapshot(EnvironmentState state, byte[] p) { throw new Exception(); }
    void LogBoth(string message) { throw new Exception(message); }
    void EnvironmentLogThrottled(string key, string message) {}
    bool ClientRecoveryEnvironmentHeld() { return held; }
    bool EnvironmentReplayAllowed() { return true; }
    void DeferEnvironmentReplay(int id, byte[] p, bool readyForUpdate = false) { pendingEnvironmentReplays[id] = (byte[])p.Clone(); }
    void ClearPendingEnvironmentReplay(int id) { pendingEnvironmentReplays.Remove(id); }
    void ClearPendingEnvironmentRequestsForObject(int id, byte status = 0) {}
    void ConfirmEnvironmentApplied(byte[] p) { environmentStates[BitConverter.ToInt32(p, 8)].terminalApplied = true; }
    Component FindEnvironmentObject(int id, byte kind, Vector2 pos, byte source, bool indexedOnly = false)
    { return target != null && target.id == id ? target : null; }
    bool PrepareKickableBreak(MinorBreakable c, Vector2 pos) { return true; }
    bool IsChestFuseStatus(byte status) { return false; }
    bool BossRewardChestSpawning(Chest c) { return false; }
    Chest ChangeCoopChest(Chest c, bool coop) { return c; }
    bool TryReplayChestCarrySource(int id, Vector2 pos) { throw new Exception(); }
    bool TryReplayBossRewardChestBirth(int id) { throw new Exception(); }
    bool TryReplayChestOpen(int id, Vector2 pos) { throw new Exception(); }
    bool TryReplayChestFuse(int id, Vector2 pos, byte status) { throw new Exception(); }
    void TryReplayDragunBridge(EnvironmentState state) { throw new Exception(); }
    bool ReadFoldingTableSource(EnvironmentState state, int x) { throw new Exception(); }
    bool TrySpawnFoldingTable(EnvironmentState state) { throw new Exception(); }

'@ + $production + @'

    static int checks;
    static readonly Vector2 point = new Vector2(16f, 5f);
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception("FAIL: " + label);
        checks++;
    }
    static byte[] Emit(Vector2 hit)
    {
        Instance = new EtgMultiplayerPlugin();
        MajorBreakPostfix(new MajorBreakable { id = 7, position = point, IsDestroyed = true }, hit);
        return Instance.sent;
    }
    static Vector2 Receive(byte[] packet, Vector2 here)
    {
        var obj = new MajorBreakable { id = 7, position = here };
        var client = new EtgMultiplayerPlugin { IsClient = true, target = obj };
        client.HandleEnvironmentState(packet);
        Check(obj.calls == 1 && !client.replayingEnvironment, "one native Break, replay flag reset");
        return obj.received;
    }
    static void CheckBound(Vector2 v)
    {
        double speed = Math.Sqrt(v.x * v.x + v.y * v.y);
        Check(Math.Abs(speed - 256) < 0.001 && v.x > 0 && Math.Abs(v.x + 2 * v.y) < 0.001, "bounded, same heading");
    }

    static void Main()
    {
        var host = Instance = new EtgMultiplayerPlugin();
        var source = new MajorBreakable { id = 7, position = point, HitPoints = 12f };
        var local = new MajorBreakable { id = 7, position = point };
        var client = new EtgMultiplayerPlugin { IsClient = true, target = local };
        MajorDamagePostfix(source);
        client.HandleEnvironmentState(host.sent);
        Check(local.calls == 0 && local.HitPoints == 12f && host.sent[26] == 0 && BitConverter.ToInt64(host.sent, 32) == 0, "HP only");

        Vector2 hit = new Vector2(-18.75f, 4.125f);
        source.IsDestroyed = true;
        MajorBreakPostfix(source, hit);
        byte[] packet = host.sent;
        Check(packet.Length == 40 && packet[24] == 1 && packet[25] == 2 && packet[26] == 1 && packet[27] == 0, "wire shape");
        Check(BitConverter.ToSingle(packet, 32) == hit.x && BitConverter.ToSingle(packet, 36) == hit.y, "raw velocity");
        MajorBreakPostfix(source, new Vector2(99, 99));
        Check(host.sends == 2 && host.environmentStates[7].revision == 2, "duplicate publication");
        MajorBreakPostfix(new MajorBreakable { id = 8, position = point, IsDestroyed = true }, new Vector2(1, 2));
        host.PublishEnvironmentState(host.environmentStates[7], EnvironmentBroken);
        client.HandleEnvironmentState(host.sent);
        client.HandleEnvironmentState(packet);
        Check(local.calls == 1 && local.received.x == hit.x && local.received.y == hit.y, "stationary, per-id retry, duplicate");
        Check(client.TryReplayEnvironmentState(packet) && local.calls == 1, "already destroyed");
        Instance = client;
        MajorBreakPostfix(local, hit);
        Check(client.sends == 0, "client cannot publish");

        var heldClient = new EtgMultiplayerPlugin { IsClient = true, held = true, target = new MajorBreakable { id = 7, position = point } };
        heldClient.HandleEnvironmentState(packet);
        heldClient.held = false;
        Check(heldClient.target.calls == 0 && heldClient.TryReplayEnvironmentState(heldClient.pendingEnvironmentReplays[7])
            && heldClient.target.received.x == hit.x && heldClient.target.received.y == hit.y, "deferred replay");

        var offset = new Vector2(14, 8);
        byte[] legacy = (byte[])packet.Clone();
        legacy[26] = 0;
        Array.Clear(legacy, 32, 8);
        Vector2 v = Receive(legacy, offset);
        Check(v.x == 2 && v.y == -3, "legacy position delta");
        v = Receive(Emit(Vector2.zero), offset);
        Check(v.x == 0 && v.y == 0, "explicit zero is not absent");

        foreach (float bad in new float[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            byte[] invalid = Emit(new Vector2(bad, 1));
            Check(invalid[26] == 0 && BitConverter.ToInt64(invalid, 32) == 0, "invalid input omitted");
            v = Receive(invalid, offset);
            Check(v.x == 2 && v.y == -3, "host fallback");
            invalid = (byte[])packet.Clone();
            ProjectileWire.WriteSingle(invalid, 36, bad);
            v = Receive(invalid, offset);
            Check(v.x == 2 && v.y == -3, "client fallback");
        }
        Vector2 huge = new Vector2(float.MaxValue, -float.MaxValue / 2);
        byte[] bounded = Emit(huge);
        CheckBound(new Vector2(BitConverter.ToSingle(bounded, 32), BitConverter.ToSingle(bounded, 36)));
        CheckBound(Receive(bounded, point));
        ProjectileWire.WriteSingle(bounded, 32, huge.x);
        ProjectileWire.WriteSingle(bounded, 36, huge.y);
        CheckBound(Receive(bounded, point));

        var chest = new EnvironmentState { kind = EnvironmentChest, chestCarrySlot = 2, chestCarryToken = 42, coopChest = true };
        byte[] carry = host.BuildEnvironmentStatePacket(chest, EnvironmentChestCarried);
        Check(carry[26] == 2 && carry[27] == 1 && BitConverter.ToUInt32(carry, 32) == 42, "chest carry unchanged");
        var table = new EnvironmentState { kind = EnvironmentTableSpawn, tableSourceWire = 77 };
        Check(BitConverter.ToInt32(host.BuildEnvironmentStatePacket(table, EnvironmentSpawned), 32) == 77, "table source unchanged");
        Console.WriteLine("PASS #2404: " + checks + " checks");
    }
}
'@

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$root = Get-Item -LiteralPath 'C:\workbase'
if ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Scratch root is a reparse point' }
$tmp = (New-Item -ItemType Directory -Path (Join-Path $root.FullName ('test_sync_2404_' + [Guid]::NewGuid().ToString('N')))).FullName
$cs = Join-Path $tmp 'MajorBreak.cs'
$exe = Join-Path $tmp 'MajorBreak.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
try {
    $env:TEMP = $env:TMP = $tmp
    [IO.File]::WriteAllText($cs, $program, [Text.Encoding]::UTF8)
    & $csc /nologo /noconfig /langversion:5 /target:exe /r:System.dll /r:System.Core.dll '/nowarn:0649,0414,0169' "/out:$exe" $cs
    if ($LASTEXITCODE -ne 0) { throw "csc failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Regression failed: $LASTEXITCODE" }
}
finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    foreach ($file in $cs, $exe) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
    [IO.Directory]::Delete($tmp)
}
