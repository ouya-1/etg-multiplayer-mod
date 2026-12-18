#requires -Version 7.0
# Offline only. Compile in memory; no Unity assemblies, game process or output directory.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
function Resolve-ProductFile([string]$leaf) {
    $found = @(Get-ChildItem -LiteralPath $src -File -Recurse -Filter $leaf)
    if ($found.Count -ne 1 -or ($found[0].Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Expected one plain source: $leaf" }
    $found[0].FullName
}
function Read-Source([string]$name) {
    [IO.File]::ReadAllText((Resolve-ProductFile "EtgMultiplayer$name.cs"))
}
function Get-One([string]$source, [string]$pattern) {
    $found = [regex]::Matches($source, $pattern)
    if ($found.Count -ne 1) { throw "Expected one match for $pattern, found $($found.Count)" }
    $found[0].Value
}
# Preserve the shared extractor's normal collection adaptation; the test itself remains strict.
$p = & { Set-StrictMode -Off; & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain Projectiles }
# Extract complete members, not a second implementation of the routing decisions.
$members = @(
    foreach ($name in @('RemoveHostProjectile','HandleProjectileRemove','DestroyRemoteProjectile',
            'HandleProjectileSnapshot','IsProjectileSampleNewer','IsTrapOwner','PruneLateCreateProjectiles')) {
        Get-One $p "(?ms)^        private (?:static )?(?:void|bool) $name\(.*?^        \}\r?$"
    }
    foreach ($name in @('RemoteProjectileExplosion','RemoteProjectileCollision')) {
        Get-One $p "(?ms)^        private sealed class $name\r?\n.*?^        \}\r?$"
    }
    foreach ($name in @('MsgProjectileRemove','MsgProjectileSnapshot','ProjectileHeaderSize','ProjectileRecordSize',
            'MaxProjectileSnapshotRecords','ProjectileSourceOffset','TrapOwnerFamily','projectileRemovePacket',
            'projectileImpactPacket','projectileExplosionPacket','hostProjectiles','hostProjectileIds','remoteProjectiles',
            'remoteProjectileIds','pendingProjectiles','removedProjectileIds','lateCreateProjectileIds',
            'lateCreateProjectileOrder','watchedProjectiles')) {
        Get-One $p "(?m)^        private [^;=\r\n]+ $name = [^;\r\n]+;"
    }
    Get-One (Read-Source 'PacketValidation') '(?ms)^        private static bool IsCompleteProjectileRemoveRange\(.*?^        \}\r?$'
    Get-One (Read-Source 'Combat') '(?ms)^        private static bool IsFinite\(float value\).*?^        \}\r?$'
    $protocol = Read-Source 'Protocol'
    'private static class WireProtocol {'
    Get-One $protocol 'public const byte Revision = \d+;'
    Get-One $protocol 'public const uint Magic = 0x[0-9A-Fa-f]+;'
    '}'
    'private static class ShotRecordLayout {'
    Get-One $protocol 'internal const byte BirthMemberPacket = 0x[0-9A-Fa-f]+;'
    Get-One $protocol '(?ms)^        private static bool ValidProjectileHeader\(.*?^        \}\r?$'
    Get-One $protocol '(?ms)^        internal static bool IsCompleteProjectileAt\(.*?^        \}\r?$'
    '}'
) -join [Environment]::NewLine

# Keep the original namespace bodies intact, hoisting their imports for one Add-Type compilation.
$code = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
'@
foreach ($name in @('BirthGroupPolicy','ProjectileWire','ProjectileMotion')) {
    $source = Read-Source $name
    $code += [Environment]::NewLine + $source.Substring($source.IndexOf('namespace EtgMultiplayer'))
}
$fixture = @'
namespace EtgMultiplayer
{
    public sealed class PendingVfxIndex2311
    {
__MEMBERS__
        // Only native objects, unrelated services and the final presentation calls are fixtures.
        private const uint Magic = BirthGroupPolicy.SealMagic;
        private const byte ProtocolRevision = WireProtocol.Revision, RoomChallengeProjectileKind = 4;
        private static class Time { internal static float unscaledTime; }
        private struct Vector2
        {
            public float x, y;
            public Vector2(float x, float y) { this.x = x; this.y = y; }
        }
        private struct Vector3
        {
            public float x, y, z;
            public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        }
        private enum CoreDamageTypes { None }
        private struct Prediction { public bool Active; }
        private sealed class Projectile
        {
            public bool IsReflectedBySword;
            public int LastReflectedSlashId;
            public object gameObject;
            public Action OnDestruction;
        }
        private static class UnityEngine
        {
            internal static class Object { internal static void Destroy(object value) { } }
        }
        private static class DrawSmoothing { internal static void Clear(Projectile value) { } }
        private sealed class NetworkProjectile
        {
            public uint id, sequence, birthGroupKey, sourceMillis;
            public int owner, clockCalibration;
            public ushort template;
            public byte kind, flags, module, variant, terminalEffects;
            public float receivedAt, createdAt, lastPacket, damage, angle, silence, stoppingTrailLifetime, clientPendingSampleTime;
            public bool relocateFrame, clientSnapped, clientHasPendingSample;
            public Vector2 velocity, scale;
            public Vector3 position;
            public CoreDamageTypes damageTypes;
            public SourceSampleClock clock;
            public ProjectileMotionHistory motion;
            public Prediction reflectionPrediction;
            public Projectile projectile;
            public RemoteProjectileCollision terminalCollision;
            public RemoteProjectileExplosion terminalExplosion;
        }
        private readonly BirthGroupLedger birthGroupLedger = new BirthGroupLedger();
        private readonly Dictionary<uint, NetworkProjectile> preparedProjectiles = new Dictionary<uint, NetworkProjectile>();
        private bool IsClient = true;
        private Action cachedOnNetworkProjectileDestroyed;
        private SourceOffsetEstimator projectileSourceOffset;
        private float replicaPresentationTime;
        private int projectileSnapshotShapeRejected, projectileSnapshotsReceived, projectileTombstoneSkips;
        private int projectileUnknownRemovals, projectileLateCreateExpired, projectileLateCreateAttempted;
        private int sourceClockAnomalies, sourceClockNetGaps, sourceClockSourceStalls, sourceClockRelocations;
        private byte[] sent;
        private int rents, preparedCalls, liveCalls;
        private byte effects;
        private void RetireHostProjectileReflection(Projectile value) { }
        private void RemoveMineFlayerTrailCapture(uint id) { }
        private void ReturnHostNetworkProjectile(NetworkProjectile state) { }
        private bool BroadcastProjectilePacket(byte[] packet) { sent = (byte[])packet.Clone(); return true; }
        private void HandleBirthGroupSeal(byte[] packet) { throw new Exception("Unexpected seal"); }
        private void ProfileEntityRecords(int count) { }
        private float SampleArrivalTime() { return Time.unscaledTime; }
        private NetworkProjectile RentClientNetworkProjectile() { rents++; return new NetworkProjectile(); }
        private void ReturnClientNetworkProjectile(NetworkProjectile state) { }
        private void AcceptLoopSnapshot(NetworkProjectile state, ushort spriteId) { }
        private void BirthGroupTraceRecord(byte stage, uint id, uint groupKey, int ordinal, int total, int chunk) { }
        private void RetireMineFlayerTrail(uint id) { }
        private void ForgetMeduziProjectileVisual(uint id) { }
        private void PerfDangerTerminal(double ms) { }
        private void RememberClientReflectionProjection(Projectile value, uint id) { }
        private void AbortClientReflectionPrediction(NetworkProjectile state, string reason) { }
        private void RestoreReusedComponentState(Projectile value) { }
        private bool TryReturnProjectileToPool(Projectile value) { return true; }
        private void AbandonPreparedProjectile(NetworkProjectile state, bool destroy) { preparedProjectiles.Remove(state.id); }
        private void ReplayPreparedRemoteProjectileTerminal(uint id, NetworkProjectile state, byte flags)
        {
            preparedCalls++;
            Check(state.projectile != null && id == state.id, "prepared endpoint");
            effects = flags;
        }
        private void StopRemoteProjectilePresentation(Projectile value, bool tombstone, byte flags)
        {
            liveCalls++;
            Check(tombstone && value != null, "live endpoint");
            effects = flags;
        }
        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
        }
        private const uint Id = 0x12345678u, Key = 10000u;
        private byte[] RemovePacket(byte flags)
        {
            NetworkProjectile h = new NetworkProjectile { id = Id, terminalEffects = flags };
            h.terminalCollision = new RemoteProjectileCollision { x = 3, y = -2, normalX = 1, normalY = 0 };
            if (flags == 9) h.terminalExplosion = new RemoteProjectileExplosion {
                position = new Vector2(4, 5), sourceNormal = new Vector2(0, -1) };
            hostProjectiles.Add(Id, h);
            RemoveHostProjectile(Id);
            Check(sent != null && sent.Length == (flags == 8 ? 28 : 44)
                && BitConverter.ToUInt32(sent, 0) == 0x4D475445u && sent[4] == 0x31 && sent[5] == 0
                && sent[6] == 1 && sent[7] == flags && BitConverter.ToUInt32(sent, 8) == Id
                && IsCompleteProjectileRemoveRange(sent, 0, sent.Length), "invalid host remove");
            return sent;
        }
        private static byte[] Birth()
        {
            byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgProjectileSnapshot; packet[5] = ProtocolRevision; packet[6] = 1;
            packet[7] = ShotRecordLayout.BirthMemberPacket;
            ProjectileWire.WriteUInt32(packet, 8, 7);
            ProjectileWire.WriteUInt32(packet, ProjectileSourceOffset, Key);
            int at = ProjectileHeaderSize;
            ProjectileWire.WriteUInt32(packet, at, Id);
            packet[at + 6] = 1; packet[at + 7] = 2;
            ProjectileWire.WriteSingle(packet, at + 12, 3);
            ProjectileWire.WriteSingle(packet, at + 20, 20);
            ProjectileWire.WriteSingle(packet, at + 28, .5f);
            ProjectileWire.WriteSingle(packet, at + 40, 1);
            ProjectileWire.WriteSingle(packet, at + 44, 1);
            return packet;
        }
        private void Endpoint(string stage, byte flags)
        {
            Time.unscaledTime = 10f;
            byte[] remove = new PendingVfxIndex2311().RemovePacket(flags);
            byte[] birth = Birth();
            string label = stage + "/" + remove.Length + "B";
            bool unknown = stage == "unknown", live = stage == "live", prepared = stage == "prepared";
            NetworkProjectile state = null;
            Check(birthGroupLedger.NoteSeal(Key, 1, 10f) == BirthGroupLedger.SealAction.Accepted, label);
            if (!unknown)
            {
                HandleProjectileSnapshot(birth);
                state = pendingProjectiles[Id];
                Check(state.projectile == null && state.birthGroupKey == Key && birthGroupLedger.IsPending(Key, Id), label);
                if (live || prepared)
                {
                    pendingProjectiles.Remove(Id);
                    state.projectile = new Projectile();
                    birthGroupLedger.NotePrepared(Key, Id, 10f);
                    if (prepared) preparedProjectiles.Add(Id, state);
                    else
                    {
                        remoteProjectiles.Add(Id, state);
                        remoteProjectileIds.Add(state.projectile, Id);
                        birthGroupLedger.NoteCommitted(Key, Id, 10f);
                        birthGroupLedger.NoteGroupFinished(Key);
                    }
                }
            }
            // Assert immediately, after duplicate removal, and after each byte-identical old birth.
            for (int step = 0; step < 4; step++)
            {
                Time.unscaledTime = step == 3 ? 12.1f : 10.01f + step * .01f;
                if (step < 2) HandleProjectileRemove(remove);
                else HandleProjectileSnapshot(birth);
                Check(removedProjectileIds.Contains(Id) && pendingProjectiles.Count == 0
                    && preparedProjectiles.Count == 0 && remoteProjectiles.Count == 0 && remoteProjectileIds.Count == 0
                    && birthGroupLedger.HeldInPendingCount == 0 && lateCreateProjectileIds.Count == 0
                    && rents == (unknown ? 0 : 1) && projectileTombstoneSkips == Math.Max(0, step - 1),
                    label + " resurrection or birth not rejected at tombstone, step " + step);
                Check(liveCalls == (live ? 1 : 0) && preparedCalls == (prepared ? 1 : 0)
                    && effects == (live || prepared ? flags : 0), label + " replay count/flags, step " + step);
                if (step == 0 && !unknown)
                {
                    RemoteProjectileCollision c = state.terminalCollision;
                    RemoteProjectileExplosion e = state.terminalExplosion;
                    Check(c != null && c.x == 3 && c.y == -2 && c.normalX == 1 && c.normalY == 0
                        && (flags == 8 ? e == null : e != null && e.position.x == 4 && e.position.y == 5
                            && e.sourceNormal.x == 0 && e.sourceNormal.y == -1), label + " payload");
                }
            }
            Console.WriteLine("PASS #24 {0} replay={1} tombstoneSkips={2}", label, liveCalls + preparedCalls, projectileTombstoneSkips);
        }

        private const int Width = 64;
        private static void Finish(BirthGroupLedger ledger, int groups)
        {
            uint first = 1;
            for (uint key = 1; key <= groups; key++, first += Width)
            {
                float now = key * .05f;
                Check(ledger.NoteSeal(key, Width, now) == BirthGroupLedger.SealAction.Accepted, "seal");
                for (uint id = first; id < first + Width; id++)
                {
                    Check(ledger.NoteMember(key, id, now) == BirthGroupLedger.MemberAction.Claim, "claim");
                    ledger.NotePrepared(key, id, now);
                }
                Check(ledger.DecideGroup(key, now) == BirthGroupLedger.GroupDecision.CommitSameFrame, "decision");
                for (uint id = first; id < first + Width; id++) ledger.NoteCommitted(key, id, now);
                ledger.NoteGroupFinished(key);
            }
        }
        private static int Entries(BirthGroupLedger ledger)
        {
            FieldInfo field = typeof(BirthGroupLedger).GetField("memberGroup", BindingFlags.NonPublic | BindingFlags.Instance);
            return ((Dictionary<uint, uint>)field.GetValue(ledger)).Count;
        }
        private static void Bench(int groups)
        {
            BirthGroupLedger ledger = new BirthGroupLedger();
            Stopwatch timer = new Stopwatch();
            // Heap delta includes transient group allocations and natural collections, not retained size.
            long baseline = GC.GetTotalMemory(false);
            timer.Start();
            Finish(ledger, groups);
            timer.Stop();
            long delta = GC.GetTotalMemory(false) - baseline;
            int count = Entries(ledger);
            Check(count == groups * Width && ledger.CommittedGroups == groups && ledger.CommittedMembers == count
                && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0, "completion " + groups);
            if (groups > 16)
            {
                FieldInfo field = typeof(BirthGroupLedger).GetField("recentFinishedKeys", BindingFlags.NonPublic | BindingFlags.Instance);
                List<uint> recent = (List<uint>)field.GetValue(ledger);
                Check(recent.Count == 16 && !recent.Contains(1u), "first key still recent");
                Check(ledger.NoteMember((uint)groups + 1, 1, groups * .05f + 1) == BirthGroupLedger.MemberAction.Late
                    && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0 && Entries(ledger) == count, "old id under fresh key");
            }
            ledger.Reset();
            Check(Entries(ledger) == 0 && ledger.OpenGroupCount == 0 && ledger.HeldInPendingCount == 0, "reset");
            Console.WriteLine("PASS #25 groups={0} memberGroup={1} open=0 held=0 elapsedMs={2:F3} managedDeltaBytes={3} reset=0",
                groups, count, timer.Elapsed.TotalMilliseconds, delta);
        }
        public static void Run()
        {
            foreach (byte flags in new byte[] { 0x08, 0x09 })
                foreach (string stage in new string[] { "unknown", "pending", "prepared", "live" })
                    new PendingVfxIndex2311().Endpoint(stage, flags);
            Finish(new BirthGroupLedger(), 2); // Warm up JIT with a separate ledger.
            // Discard Add-Type compilation garbage once, never force a GC in or between timed runs.
            GC.GetTotalMemory(true);
            Bench(1); Bench(64); Bench(1024);
        }
    }
}
'@
$code += [Environment]::NewLine + $fixture.Replace('__MEMBERS__', $members)
Add-Type -TypeDefinition $code -Language CSharp -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414'
[EtgMultiplayer.PendingVfxIndex2311]::Run()
