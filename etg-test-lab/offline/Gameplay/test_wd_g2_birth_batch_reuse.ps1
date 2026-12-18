#requires -Version 7.0
# WD-G2. Offline: compile the actual sender in memory. No Unity DLLs or transport.
$ErrorActionPreference = 'Stop'
function Resolve-GameplaySourceLeaf([string]$directory,[string]$leaf) {
    if ($leaf -notmatch '^EtgMultiplayer[A-Za-z0-9_]+\.cs$') { throw "Unexpected source leaf: $leaf" }
    $hit = @(Get-ChildItem -LiteralPath $directory -File -Recurse -Filter $leaf |
        Where-Object { $_.Name -ceq $leaf -and !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
    if ($hit.Count -ne 1) { throw "Expected one current source $leaf; found $($hit.Count)" }
    $hit[0].FullName
}

function Read-Source([string]$name) {
    $dir = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
    $path = Resolve-GameplaySourceLeaf $dir "EtgMultiplayer$name.cs"
    foreach ($item in $dir, $path) {
        if ((Get-Item -LiteralPath $item -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Unexpected source link: $item"
        }
    }
    Get-Content -LiteralPath $path -Raw -Encoding UTF8
}
function One([string]$source, [string]$pattern) {
    $found = [regex]::Matches($source, '(?ms)' + $pattern)
    if ($found.Count -ne 1) { throw "Expected exactly one match for $pattern" }
    $found[0].Value
}
function Block([string]$source, [string]$signature, [int]$indent = 8) {
    $pad = ' ' * $indent
    One $source ('^' + $pad + [regex]::Escape($signature) + '\b.*?^' + $pad + '\}')
}

$sender = (Read-Source Projectiles) + [Environment]::NewLine +
    (Read-Source ProjectileSnapshotRoute) + [Environment]::NewLine + (Read-Source ProjectileBirthRuntime)
$policy = Read-Source BirthGroupPolicy
$protocol = Read-Source Protocol
$production = @(
    Block (Read-Source ProjectileWire) 'internal static class ProjectileWire' 4
    Block $policy 'internal static class BirthGroupPolicy' 4
    Block $policy 'internal sealed class BirthBatchPlan' 4
    Block $policy 'internal struct BirthGroupTraceRow' 4
    One $protocol 'public const uint Magic = [^;]+;'
    (One $protocol 'public const byte Revision = [^;]+;').Replace('Revision', 'ProtocolRevision')
    'static class ShotRecordLayout { ' + (One $protocol 'internal const byte BirthMemberPacket = [^;]+;') + ' }'
    One $sender '^        private const byte MsgProjectileSnapshot = .*?^        private const int MaxProjectileSnapshotRecords = \d+;'
    One $sender '^        private readonly byte\[\]\[\] projectileChunks = [^;]+;'
    One $sender '^        private uint projectileSequence;'
    One $sender '^        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = [^;]+;'
    One $sender '^        private readonly Dictionary<uint, NetworkProjectile> pendingProjectiles = [^;]+;'
    One $sender '^        private const int BirthGroupTraceCapacity = .*?^        private long birthGroupPrepareFailures[^;]+;'
    One $sender '^        private long birthGroupCommitTombstoned;.*?^        private long birthGroupCommitFrames;'
    One $sender '^        private bool birthGroupLastCreateDeferred;'
    Block $sender 'private sealed class BirthBatchMember'
    Block $sender 'private byte[] ProjectileChunkScratch'
    Block $sender 'private void WriteProjectileRecord'
    Block $sender 'private static double BirthGroupNowMs'
    Block $sender 'private void BirthGroupTraceRecord'
    Block $sender 'private void CaptureBirthGroupMember'
    Block $sender 'private bool FlushBirthGroupBatch'
    Block $sender 'private void ClearBirthGroupState'
) -join [Environment]::NewLine

$fixture = @"
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
public sealed class WdG2BirthReuse
{
$production

    // Stub only dependencies outside the host batch path.
    static readonly bool birthGroupOff = false, birthGroupTrace = true;
    static class Time { public static int frameCount; public static float unscaledTime; }
    sealed class PreparedHideState {}
    sealed class BirthGroupLedger {
        public BirthGroupLedger(bool enabled) {}
        public void Reset() {}
        public void SetEnabled(bool enabled) {}
    }
    void AbandonPreparedProjectile(NetworkProjectile state, bool retry) { throw new Exception("Unexpected receiver state"); }
    sealed class Projectile {}
    struct Vec {
        public float x, y;
        public Vec(float x, float y) { this.x = x; this.y = y; }
    }
    sealed class NetworkProjectile {
        public uint id, birthGroupKey;
        public Projectile projectile = new Projectile();
        public bool birthBatchPending;
        public int owner, damageTypes;
        public byte kind, flags, module, variant;
        public ushort template, spriteId;
        public Vec position, velocity, scale;
        public float damage, angle, stoppingTrailLifetime;
    }

    readonly List<byte[]> attempts = new List<byte[]>();
    int failAt;
    bool BroadcastProjectilePacket(byte[] packet) {
        attempts.Add((byte[])packet.Clone()); // production reuses both chunk and seal buffers
        return attempts.Count - 1 != failAt;
    }
    static void Check(bool ok, string reason) {
        if (!ok) throw new Exception(reason);
    }
    static void Equal(byte[] actual, byte[] expected, string label) {
        Check(actual.Length == expected.Length, label + " length");
        for (int i = 0; i < actual.Length; i++)
            if (actual[i] != expected[i]) throw new Exception(label + " byte " + i);
    }
    static NetworkProjectile Shot(int n) {
        return new NetworkProjectile {
            id = (uint)(0x12340000 + n), owner = 60000 - n, kind = (byte)n, flags = (byte)(n + 7),
            template = (ushort)(40000 + n), module = (byte)(n * 3), variant = (byte)(n * 5),
            position = new Vec(n + .5f, -n), velocity = new Vec(-n * .75f, n + 4),
            damage = n * 1.25f, damageTypes = -1000 - n, spriteId = (ushort)(500 + n),
            angle = n * 3.75f, scale = new Vec(1.5f, -2), stoppingTrailLifetime = n / 64f
        };
    }
    static class Mathf {
        public static float Repeat(float x, float length) { return x - (float)Math.Floor(x / length) * length; }
    }

    // Independent pre-change 52-byte layout, always written into fresh storage.
    static byte[] Record(NetworkProjectile s) {
        using (MemoryStream b = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(b)) {
            w.Write(s.id); w.Write((ushort)s.owner); w.Write(s.kind); w.Write(s.flags);
            w.Write(s.template); w.Write(s.module); w.Write(s.variant);
            w.Write(s.position.x); w.Write(s.position.y); w.Write(s.velocity.x); w.Write(s.velocity.y);
            w.Write(s.damage); w.Write(s.damageTypes); w.Write(s.spriteId);
            w.Write((ushort)((s.angle % 360f) * 65535f / 360f));
            w.Write(s.scale.x); w.Write(s.scale.y); w.Write(s.stoppingTrailLifetime);
            return b.ToArray();
        }
    }
    static byte[] Packet(List<byte[]> records, int start, int count, uint number, uint key) {
        using (MemoryStream b = new MemoryStream())
        using (BinaryWriter w = new BinaryWriter(b)) {
            w.Write(0x4D475445u); w.Write((byte)0x30); w.Write(ProtocolRevision);
            w.Write((byte)count); w.Write((byte)(count == 0 ? 0 : 1));
            w.Write(number); w.Write(key);
            for (int i = 0; i < count; i++) w.Write(records[start + i]);
            return b.ToArray();
        }
    }

    void CheckCleared() {
        Check(birthBatchMembers.Count == 0 && scratchBirthBatchMembers.Count == 0 &&
              birthBatchPlan.IsEmpty && birthBatchPlan.BatchKey == 0, "batch not cleared");
        foreach (NetworkProjectile s in hostProjectiles.Values) Check(!s.birthBatchPending, "pending after release");
        // Stronger than a GC timing check: no slot field can retain a projectile, even indirectly.
        foreach (FieldInfo f in typeof(BirthBatchMember).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
            Check(f.FieldType.IsPrimitive || f.FieldType == typeof(byte[]), "retained reference: " + f.Name);
    }
    void Begin(int failure) {
        ClearBirthGroupState();
        CheckCleared();
        Check(birthBatchPlan.LastBatchKey == 0, "floor key not reset");
        hostProjectiles.Clear();
        attempts.Clear();
        failAt = failure;
        projectileSequence = 10;
        Time.frameCount++;
    }

    void Batch(int size, int drop = -1, bool nullLive = false, int failure = -1, bool fallback = false) {
        Begin(failure);
        List<byte[]> expected = new List<byte[]>();
        uint sequence = projectileSequence;
        for (int start = 0; start < size; start += 512) {
            List<byte[]> records = new List<byte[]>();
            uint key = (uint)(Time.frameCount * 1000 + start);
            for (int i = 0; i < Math.Min(512, size - start); i++) {
                NetworkProjectile s = Shot(Time.frameCount * 600 + start + i);
                hostProjectiles.Add(s.id, s);
                byte[] fresh = Record(s);
                BirthBatchMember slot = birthSlots[i];
                if (slot != null && start == 0) {
                    // Poison every byte and every scalar. Slot 0 of an overflowing group
                    // must remain intact until Capture flushes the full first group.
                    for (int k = 0; k < 52; k++) slot.record[k] = (byte)~fresh[k];
                    slot.ordinal = slot.captureFrame = -1;
                    slot.id = slot.captureMillis = 0;
                }
                uint millis = key + (uint)i;
                CaptureBirthGroupMember(s, millis);
                BirthBatchMember m = birthBatchMembers[i];
                Check(m == birthSlots[i] && m.id == s.id && m.ordinal == i && m.captureFrame == Time.frameCount &&
                      m.captureMillis == millis && s.birthBatchPending, "slot metadata");
                Equal(m.record, fresh, "snapshot " + i);
                s.damage = -999f;
                s.position = new Vec(-12, 45);
                if (start + i != drop) records.Add(fresh);
                else if (nullLive) s.projectile = null;
                else hostProjectiles.Remove(s.id);
            }
            for (int i = 0; i < records.Count; i += 22)
                expected.Add(Packet(records, i, Math.Min(22, records.Count - i), ++sequence, key));
            if (records.Count > 0) expected.Add(Packet(records, 0, 0, (uint)records.Count, key));
        }
        bool ok = FlushBirthGroupBatch(fallback);
        Check(ok == (failure < 0 && expected.Count > 0), "flush outcome");
        Check(attempts.Count == (failure < 0 ? expected.Count : failure + 1), "packet count");
        for (int i = 0; i < attempts.Count; i++)
            Equal(attempts[i], expected[i], "batch " + size + " packet " + i);
        Check(birthGroupOversizeSplits == (size - 1) / 512, "split count");
        Check(birthGroupFallbackFlushes == (fallback ? 1 : 0), "fallback");
        Check(birthGroupFlushFailures == (ok ? 0 : 1) && birthGroupFlushAbandoned == (failure < 0 ? 0 : 1), "failure counters");
        Check(birthGroupSealsSent == (ok ? (size + 511) / 512 : 0), "seal count");
        Check(projectileSequence == sequence, "seal advanced sequence");
        if (drop >= 0 && ok) {
            for (int i = 0; i < size - 1; i++) {
                BirthGroupTraceRow row = birthGroupTraceRows[size + i];
                Check(row.stage == BirthGroupTraceRow.StageSend && row.ordinal == (i < drop ? i : i + 1),
                      "live filtering changed original ordinal");
            }
        }
        CheckCleared();
        Check(!FlushBirthGroupBatch(true), "empty batch retried");
    }

    void Test() {
        Begin(-1);
        Check(birthSlots.Length == 512 && Array.TrueForAll(birthSlots, x => x == null), "not lazy");
        NetworkProjectile shot = Shot(1);
        hostProjectiles.Add(shot.id, shot);
        CaptureBirthGroupMember(shot, 100);
        CaptureBirthGroupMember(shot, 101);
        Check(birthBatchPlan.DuplicateMembers == 1 && birthBatchMembers.Count == 1 &&
              birthSlots[0].captureMillis == 100 && birthSlots[1] == null, "duplicate took a slot");
        shot.projectile = null;
        ClearBirthGroupState(); // clear a pending, dead projectile without flushing
        CheckCleared();
        Check(!shot.birthBatchPending && attempts.Count == 0 && birthSlots[0] != null, "floor reset");

        Batch(512); // populate every slot and warm the lists
        BirthBatchMember[] members = (BirthBatchMember[])birthSlots.Clone();
        byte[][] records = Array.ConvertAll(members, x => x.record);
        Begin(-1);
        NetworkProjectile[] replay = new NetworkProjectile[512];
        for (int i = 0; i < replay.Length; i++) {
            replay[i] = Shot(i);
            hostProjectiles.Add(replay[i].id, replay[i]);
        }
        // Only measure non-splitting captures. No fixture snapshots, assertions or send copies here.
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < replay.Length; i++) CaptureBirthGroupMember(replay[i], 200u + (uint)i);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(allocated == 0 && birthBatchMembers.Count == 512, "warm capture allocated " + allocated + " bytes");

        foreach (int n in new int[] { 1, 22, 23, 512, 513 }) Batch(n);
        Batch(23, drop: 11);
        Batch(3, drop: 1, nullLive: true);
        Batch(1, drop: 0, nullLive: true);
        Batch(23, failure: 1); // second chunk failed, no seal
        Batch(1, failure: 1);  // seal failed
        Batch(23, fallback: true);
        for (int i = 0; i < members.Length; i++)
            Check(birthSlots[i] == members[i] && birthSlots[i].record == records[i], "replaced slot " + i);
    }

    public static void Run() { new WdG2BirthReuse().Test(); }
}
"@

Add-Type -TypeDefinition $fixture -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414'
[WdG2BirthReuse]::Run()
Write-Host 'PASS WD-G2: byte parity 1/22/23/512/513, filtering, ordinals, mutation, failures, fallback, floor reset, 512 warm captures = 0 B'
