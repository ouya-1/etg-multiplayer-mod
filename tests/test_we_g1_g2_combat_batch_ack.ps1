#requires -Version 7.0
# Offline: compile the real ACK paths and both damage-source expressions in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
$combat = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerCombat.cs')
$effects = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerActiveEffects.cs')
$mastery = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerMasteryHiddenFloor.cs')
$rules = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerMasteryHiddenFloorRules.cs')
$session = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerSession.cs')
$mod = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerMod.cs')
$wire = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerProtocol.cs')
$burst = Get-Content -Raw -LiteralPath (Join-Path $src 'EtgMultiplayerPlayerLifeOrbBurst.cs')

function Extract($text, $name, [switch]$field) {
    # Class members start at eight spaces. Fail on a missing or ambiguous extraction.
    $pattern = if ($field) {
        "(?m)^        (?:private|public) [^=;{}\r\n]* $name(?:\s*=[^;{}\r\n]*)?;"
    } else {
        "(?ms)^        (?:private|public) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
    }
    $parts = [regex]::Matches($text, $pattern)
    if ($parts.Count -ne 1) { throw "Expected one production member: $name" }
    $parts[0].Value
}

$members = @(
    foreach ($name in 'Magic','MaxPeers') { Extract $mod $name -field }
    foreach ($name in 'MsgEnemyHitAck','pendingEnemyHits','hitAckScratch','nestedHitAckScratch',
                      'hitAckScratchDepth','hitSourceBySlot') {
        Extract $combat $name -field
    }
    Extract $burst EnemyHitNativePlayerLifeOrbBurst -field
    Extract $session sessionEpoch -field
    foreach ($name in 'lifeOrbAckRing','lifeOrbAckCursor','lifeOrbAckEpoch') {
        Extract $effects $name -field
    }
    foreach ($name in 'clientHitCallbackAckRing','clientHitCallbackAckCursor','clientHitCallbackAckEpoch') {
        Extract $mastery $name -field
    }
    Extract $mastery ClientHitCallbackAckSeen
    Extract $mastery ClientConfirmedHitCallbacksPrefix
    foreach ($name in 'ValidHitHeader','ValidateEnemyHitBatchAckPacket','WriteCombatUInt32',
                      'HandleEnemyHitBatchAck','RemoteHitSource') {
        Extract $combat $name
    }
    # Wrap the real removal body so a simulated Harmony prefix runs before it.
    (Extract $combat HandleEnemyHitAck).Replace('void HandleEnemyHitAck(', 'void HandleEnemyHitAckBody(')
    foreach ($name in 'LifeOrbHitAckPrefix','ObserveLifeOrbAck','ConfirmLifeOrbHit','LifeOrbAckSeen') {
        Extract $effects $name
    }
) -join [Environment]::NewLine
$callbackRules = @(
    foreach ($name in 'ShouldDispatchClientConfirmedHitCallbacks','ShouldInvokeClientDealtDamageContextCallback',
                      'ShouldInvokeClientAnyEnemyDamagedCallback','CountClientBlessedRunGunSwaps') {
        Extract $rules $name
    }
) -join [Environment]::NewLine
$constants = @(
    foreach ($name in 'Revision','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgEnemyHitBatchAck') {
        Extract $wire $name -field
    }
) -join [Environment]::NewLine
$sources = [regex]::Matches($combat, '(?s)\bnativeBlueGuonOrbital\s*\?.*?(?=,\s*\(CoreDamageTypes\))')
if ($sources.Count -ne 2) { throw 'Expected inline and deferred damage-source expressions' }

$code = @"
using System;
using System.Collections.Generic;
using System.Reflection;

namespace Test_$([Guid]::NewGuid().ToString('N')) {
public sealed class EtgMultiplayerPlugin
{
    static class WireProtocol {
$constants
    }
    const byte ProtocolRevision = WireProtocol.Revision;
    const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }

    // Stand-ins for the dispatch context and the Unity side of ConfirmLifeOrbHit.
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted = true, IsClient = true;
    public struct PeerHandle { }
    class PendingEnemyHit {
        public byte[] packet;
        public bool lifeOrbObserved, confirmedCallbacksObserved;
    }
    const int LifeOrbGunId = 1;
    class GameManager {
        public static bool HasInstance = true;
        public static GameManager Instance = new GameManager();
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    // Exercise the real general hit prefix through its player damage delegate.
    static class MasteryHiddenFloorRules {
$callbackRules
    }
    static readonly FieldInfo PlayerOnDealtDamageField = typeof(PlayerController).GetField("OnDealtDamage");
    static readonly FieldInfo PlayerOnDealtDamageContextField = null, PlayerEnemiesKilledField = null,
        PlayerGunGameThresholdField = null, PlayerOnKilledEnemyField = null, PlayerOnKilledEnemyContextField = null;
    class PlayerController {
        public Gun CurrentGun = new Gun();
        public bool IsGhost = false, CharacterUsesRandomGuns = false;
        public int KillsThisRun = 0;
        public void ChangeToRandomGun() { }
        public Action<float, bool, HealthHaver> OnAnyEnemyReceivedDamage = null;
        public Action<PlayerController, float> OnDealtDamage = delegate(PlayerController player, float damage) {
            Instance.generalHits.Add(damage);
            if (Instance.onGeneralDamage != null) Instance.onGeneralDamage(damage);
        };
    }
    void TryCreditClientBloodthirstKill(PlayerController player, int id) { }
    void TryTriggerClientKatanaChainExplosion(PlayerController player, HealthHaver target) { }
    void TryTriggerClientOnKilledSynergy(PlayerController player, HealthHaver target, int id) { }
    class Gun {
        public int PickupObjectId = LifeOrbGunId;
        public T GetComponent<T>() where T : new() { return new T(); }
    }
    class HealthHaver { }
    class Actor { public HealthHaver healthHaver = new HealthHaver(); }
    class EnemyState { public Actor actor = new Actor(); }
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    int lifeOrbConfirmDedup, lifeOrbConfirmDelivered, lifeOrbConfirmMissed;
    int lifeOrbHookLogs, lifeOrbA2aUnavailable;
    void LogBoth(string text) { }
    static MethodInfo LifeOrbDealtHandler() {
        return typeof(LifeOrbGunModifier).GetMethod("HandlePlayerDealtDamage",
            BindingFlags.NonPublic | BindingFlags.Instance);
    }
    struct Delivery { public float damage; public bool fatal; public HealthHaver target; }
    List<Delivery> deliveries = new List<Delivery>();
    List<float> generalHits = new List<float>();
    Action<float> onOrbDamage, onGeneralDamage;
    const uint Sentinel = 0xfffffffe;
    bool overwriteScratch;
    int scratchOverwrites;
    class LifeOrbGunModifier {
        void HandlePlayerDealtDamage(PlayerController player, float damage, bool fatal, HealthHaver target) {
            Instance.deliveries.Add(new Delivery { damage = damage, fatal = fatal, target = target });
            if (Instance.onOrbDamage != null) Instance.onOrbDamage(damage);
            if (Instance.overwriteScratch) {
                WriteCombatUInt32(Instance.hitAckScratch, 8, Sentinel);
                Instance.scratchOverwrites++;
            }
        }
    }

$members

    static void Check(bool ok, string reason) {
        if (!ok) throw new Exception(reason);
    }
    Action<byte[]> ackPrefix;
    void HandleEnemyHitAck(byte[] data) {
        ClientConfirmedHitCallbacksPrefix(this, data);
        if (ackPrefix != null) ackPrefix(data);
        HandleEnemyHitAckBody(data);
    }
    void Pend(uint seq, byte flags = 1) {
        byte[] packet = new byte[WorldEnvelopeSize + 32];
        packet[WorldEnvelopeSize + 6] = flags;
        pendingEnemyHits.Add(seq, new PendingEnemyHit { packet = packet });
    }
    static byte[] Ack(uint seq, float applied, float remaining) {
        byte[] a = new byte[24];
        WriteCombatUInt32(a, 0, Magic);
        a[4] = 0x21;
        WriteCombatUInt32(a, 8, seq);
        Buffer.BlockCopy(BitConverter.GetBytes(applied), 0, a, 12, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(remaining), 0, a, 16, 4);
        a[20] = (byte)(remaining > 0 ? 1 : 2);
        a[21] = 1;
        return a;
    }
    static byte[] Batch(params byte[][] acks) {
        byte[] b = new byte[8 + 14 * acks.Length];
        WriteCombatUInt32(b, 0, Magic);
        b[4] = 0x3a;
        b[6] = (byte)acks.Length;
        b[7] = ProtocolRevision;
        for (int i = 0; i < acks.Length; ++i)
            Buffer.BlockCopy(acks[i], 8, b, 8 + i * 14, 14);
        return b;
    }
    void Dispatch(bool batched, params byte[][] acks) {
        Instance = this;
        if (batched) {
            byte[] b = Batch(acks);
            Check(LifeOrbHitAckPrefix(b, new PeerHandle()), "blocked batch");
            HandleEnemyHitBatchAck(b);
        } else foreach (byte[] a in acks) {
            Check(LifeOrbHitAckPrefix(a, new PeerHandle()), "blocked single");
            HandleEnemyHitAck(a);
        }
    }
    void Parity(int count, bool batched) {
        enemyStates[257] = new EnemyState(); // The fatal target may already be gone.
        overwriteScratch = batched;
        Pend(Sentinel);
        byte[][] records = new byte[count][];
        for (int i = 0; i < count; ++i) {
            uint seq = 0x10000u + (uint)i;
            Pend(seq);
            records[i] = Ack(seq, i + 0.5f, (i % 2 == 0) ? 4 : 0);
        }
        Dispatch(batched, records);
        Check(deliveries.Count == count && lifeOrbConfirmDelivered == count, "lost or doubled ACK");
        for (int i = 0; i < count; ++i) {
            Delivery d = deliveries[i];
            bool fatal = i % 2 == 1;
            Check(d.damage == i + 0.5f && d.fatal == fatal, "wrong damage, fatal flag or order");
            Check(d.target == (fatal ? null : enemyStates[257].actor.healthHaver), "wrong target");
        }
        Check(!batched || scratchOverwrites == count, "callback did not run");
        Check(pendingEnemyHits.Count == 1 && pendingEnemyHits.ContainsKey(Sentinel), "removed wrong seq");
        Dispatch(batched, records);
        Check(deliveries.Count == count && lifeOrbConfirmDedup == 0, "replay reached confirmation");
    }
    // Damage identifies each sequence. Re-enter separately from both production callback paths:
    // the general prefix for outer 2 has not run yet when the Life Orb handler re-enters.
    void OverlappingReplay(bool fromOrb) {
        sessionEpoch = 7;
        Pend(1); Pend(2); Pend(3);
        bool nested = false, inFlight = false;
        Action<float> replay = delegate(float damage) {
            if (damage != 2 || nested) return;
            nested = true;
            inFlight = hitAckScratchDepth == 1 && pendingEnemyHits.ContainsKey(2);
            Dispatch(true, Ack(1, 1, 4), Ack(2, 2, 4));
        };
        if (fromOrb) onOrbDamage = replay;
        else onGeneralDamage = replay;
        Dispatch(true, Ack(2, 2, 4), Ack(3, 3, 4));
        // Both production callbacks catch exceptions, so assert only after dispatch returns.
        Check(nested && inFlight && pendingEnemyHits.Count == 0 && hitAckScratchDepth == 0,
            "overlap failed to re-enter or stranded a hit");
        Check(deliveries.Count == 3 && lifeOrbConfirmDelivered == 3 && lifeOrbConfirmDedup == 1
            && deliveries[0].damage == 2 && deliveries[1].damage == 1 && deliveries[2].damage == 3,
            "overlap lost or doubled Life Orb 2");
        Check(generalHits.Count == 3 && generalHits[0] == (fromOrb ? 1 : 2)
            && generalHits[1] == (fromOrb ? 2 : 1) && generalHits[2] == 3,
            "overlap lost or doubled general callback 2");
    }
    void EvictedInFlightReplay() {
        sessionEpoch = 7;
        for (uint seq = 1; seq <= 67; ++seq) Pend(seq);
        byte[][] fill = new byte[64][];
        for (uint seq = 4; seq <= 67; ++seq) fill[seq - 4] = Ack(seq, seq, 4);

        // Re-enter from the general callback so both rings have already recorded outer 2.
        bool nested = false, evicted = false;
        onGeneralDamage = delegate(float damage) {
            if (damage != 2 || nested) return;
            nested = true;
            bool inBoth = Array.IndexOf(lifeOrbAckRing, 2u) >= 0 && Array.IndexOf(clientHitCallbackAckRing, 2u) >= 0;
            Dispatch(true, fill);
            evicted = inBoth && hitAckScratchDepth == 1 && pendingEnemyHits.ContainsKey(2)
                && Array.IndexOf(lifeOrbAckRing, 2u) < 0 && Array.IndexOf(clientHitCallbackAckRing, 2u) < 0;
            Dispatch(true, Ack(1, 1, 4), Ack(2, 2, 4));
        };
        Dispatch(true, Ack(2, 2, 4), Ack(3, 3, 4));

        // Check outside the callbacks, whose exceptions are caught in production.
        Check(evicted, "nested 4..67 did not evict pending 2 from both rings");
        Check(pendingEnemyHits.Count == 0 && hitAckScratchDepth == 0, "ring eviction stranded a hit or leaked depth");
        int[] orb = new int[68], general = new int[68];
        foreach (Delivery d in deliveries) ++orb[(int)d.damage];
        foreach (float damage in generalHits) ++general[(int)damage];
        for (int seq = 1; seq <= 67; ++seq)
            Check(orb[seq] == 1 && general[seq] == 1,
                "ring eviction ACK " + seq + ": Life Orb=" + orb[seq] + ", general=" + general[seq]);
        Check(deliveries.Count == 67 && generalHits.Count == 67 && lifeOrbConfirmDelivered == 67
            && lifeOrbConfirmDedup == 1, "unexpected ring eviction totals");
    }
    void NestedBatch() {
        enemyStates[257] = new EnemyState();
        Pend(Sentinel);
        for (uint seq = 31; seq <= 36; ++seq) Pend(seq);
        int prefixes = 0;
        ackPrefix = delegate(byte[] data) {
            uint seq = BitConverter.ToUInt32(data, 8);
            Check(seq == 31u + (uint)prefixes && pendingEnemyHits.ContainsKey(seq), "wrong ACK at prefix");
            prefixes++;
            if (seq == 31) {
                Dispatch(true, Ack(32, 2, 0), Ack(35, 5, 4));
                Check(pendingEnemyHits.Count == 3 && pendingEnemyHits.ContainsKey(Sentinel)
                    && pendingEnemyHits.ContainsKey(31) && pendingEnemyHits.ContainsKey(36),
                    "inner batch removed wrong sequences");
            } else if (seq == 32) {
                Dispatch(true, Ack(33, 3, 4), Ack(34, 4, 0));
                Check(hitAckScratchDepth == 2 && pendingEnemyHits.Count == 5,
                    "deepest batch did not unwind");
            } else if (seq == 33 || seq == 34) {
                Check(hitAckScratchDepth == 3, "expected two nested batches");
            }
            Check(BitConverter.ToUInt32(data, 8) == seq, "nested batch clobbered outer ACK");
        };
        Dispatch(true, Ack(31, 1, 4), Ack(36, 6, 0));
        Check(prefixes == 6 && pendingEnemyHits.Count == 1 && pendingEnemyHits.ContainsKey(Sentinel)
            && hitAckScratchDepth == 0, "outer batch removed wrong sequences or leaked depth");
        Check(deliveries.Count == 6 && lifeOrbConfirmDelivered == 6 && lifeOrbConfirmDedup == 0,
            "lost or doubled nested delivery");
        for (int i = 0; i < 6; ++i) {
            Delivery d = deliveries[i];
            bool fatal = i % 2 == 1;
            Check(d.damage == i + 1 && d.fatal == fatal
                && d.target == (fatal ? null : enemyStates[257].actor.healthHaver), "wrong nested delivery");
        }
    }
    void ThrowingPrefix() {
        Pend(51); Pend(52);
        byte[] first = Ack(51, 1, 4), last = Ack(52, 2, 0);
        InvalidOperationException fault = new InvalidOperationException("prefix fault");
        ackPrefix = delegate(byte[] data) { throw fault; };
        bool threw = false;
        try { Dispatch(true, first, last); }
        catch (InvalidOperationException ex) { threw = ex == fault; }
        Check(threw && hitAckScratchDepth == 0 && pendingEnemyHits.Count == 2,
            "throwing prefix leaked depth or removed a hit");
        int retries = 0;
        ackPrefix = delegate(byte[] data) {
            Check(hitAckScratchDepth == 1 && object.ReferenceEquals(data, hitAckScratch),
                "depth-zero scratch not reused after throw");
            retries++;
        };
        Dispatch(true, first, last);
        Check(retries == 2 && hitAckScratchDepth == 0 && pendingEnemyHits.Count == 0
            && deliveries.Count == 2 && lifeOrbConfirmDedup == 1 && generalHits.Count == 2,
            "retry after prefix failure lost or doubled a hit");
    }
    void EpochChange(bool batched) {
        sessionEpoch = uint.MaxValue;
        Pend(2); Pend(1);
        Dispatch(batched, Ack(2, 2, 4), Ack(1, 1, 4));
        Pend(1);
        Dispatch(batched, Ack(1, 1, 4));
        Check(deliveries.Count == 2 && generalHits.Count == 2 && lifeOrbConfirmDedup == 1,
            "same-epoch replay escaped dedup");
        // Last ACK in the old session and first ACK in the new session are both 1.
        sessionEpoch = 1;
        Pend(1); Pend(2);
        Dispatch(batched, Ack(1, 11, 4), Ack(2, 12, 4));
        Check(deliveries.Count == 4 && deliveries[2].damage == 11 && deliveries[3].damage == 12
            && generalHits.Count == 4 && generalHits[2] == 11 && generalHits[3] == 12
            && lifeOrbAckCursor == 2 && clientHitCallbackAckCursor == 2 && pendingEnemyHits.Count == 0,
            "new session did not reset both ACK rings");
    }
    void HitKinds(bool batched) {
        Pend(41, 0x38);
        Pend(42, 0x10);
        Pend(43, 0x3C);
        Pend(44, 0x12);
        Pend(45, 0x13);
        Dispatch(batched, Ack(41, 4, 5), Ack(42, 5, 0), Ack(43, 6, 0), Ack(44, 7, 4), Ack(45, 8, 0));
        Check(pendingEnemyHits.Count == 0 && deliveries.Count == 2 && lifeOrbConfirmDelivered == 2
            && deliveries[0].damage == 4 && !deliveries[0].fatal
            && deliveries[1].damage == 6 && deliveries[1].fatal,
            "expected 0x38 and 0x3C but not Life Orb bursts 0x10/0x12/0x13");
    }
    void Suppression(bool batched) {
        Pend(10);
        Pend(11, 0x11);
        Pend(12, 0x11);
        Pend(13);
        byte[] ordinary = Ack(10, 2, -1);
        Dispatch(batched, ordinary, ordinary, Ack(11, 2, 4), Ack(12, 2, 0), Ack(13, 0, 0), Ack(14, 3, 0));
        Check(deliveries.Count == 1 && deliveries[0].fatal && pendingEnemyHits.Count == 0,
            "duplicate, burst, zero-damage or unknown ACK");
        Pend(10); // Exercise the ring independently of the pending-entry guard.
        Pend(15);
        pendingEnemyHits[15].packet = null; // An observation failure must not strand a pending hit.
        Dispatch(batched, ordinary, Ack(15, 1, 4));
        Check(deliveries.Count == 1 && lifeOrbConfirmDedup == 1 && pendingEnemyHits.Count == 0,
            "dedup or guarded removal failed");
    }
    void Reject(byte[] bad) {
        Check(!ValidateEnemyHitBatchAckPacket(bad), "bad batch passed validation");
        HandleEnemyHitBatchAck(bad);
        Check(deliveries.Count == 0 && lifeOrbAckCursor == 0 && pendingEnemyHits.Count == 2,
            "partial observation/removal on bad batch");
    }
    void Invalid() {
        Instance = this;
        Pend(21);
        Pend(22);
        byte[] first = Ack(21, 2, 0), last = Ack(22, 3, 4);
        Reject(Batch(first, Ack(0, 1, 4)));
        Reject(Batch(first, Ack(22, float.NaN, 4)));
        Reject(Batch(first, Ack(22, 1, float.PositiveInfinity)));
        byte[] bad = Batch(first, last);
        bad[5] = 1;
        Reject(bad);
        bad[5] = 0;
        Array.Resize(ref bad, bad.Length - 1);
        Reject(bad);
        byte[][] tooMany = new byte[65][];
        for (int i = 0; i < tooMany.Length; ++i) tooMany[i] = first;
        Reject(Batch(tooMany));
    }

    class Peer { public int assignedSlot; }
    class Hit { public Peer connection; }
    static class StringTableManager {
        public static string GetEnemiesString(string key) { return "localized:" + key; }
    }
    string Source(bool deferred, int slot, int kind) {
        Peer connection = deferred && slot == -1 ? null : new Peer { assignedSlot = slot };
        Hit hit = new Hit { connection = connection };
        bool nativeBlueGuonOrbital = kind == 1, nativePlayerExplosion = kind == 2;
        bool nativePlayerChainLightning = kind == 3, nativePlayerInstantEffect = kind == 4;
        bool nativeBlackHoleNova = kind == 5, nativePlayerKnife = kind == 6;
        if (deferred) return $($sources[1].Value);
        return $($sources[0].Value);
    }
    void Labels() {
        string[] names = { "", "localized:#EXPLOSION", "Chain Lightning", "projectile", "projectile", "Knife Shield" };
        for (int i = 0; i < names.Length; ++i)
            Check(Source(false, 1, i + 1) == names[i] && Source(true, 1, i + 1) == names[i],
                "named source changed: " + names[i]);
        string[] warm = new string[MaxPeers + 1];
        for (int i = -1; i <= MaxPeers + 1; ++i) {
            string label = RemoteHitSource(i);
            string inline = Source(false, i, 0), deferred = Source(true, i, 0);
            Check(label == "etgm-player-" + i && label == inline && label == deferred, "label " + i);
            if (i < 0 || i > MaxPeers) continue;
            Check(object.ReferenceEquals(label, inline) && object.ReferenceEquals(label, deferred),
                "uncached hit source at slot " + i);
            warm[i] = label;
        }
        bool reused = true;
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int n = 0; n < 10000; ++n) {
            int slot = n % warm.Length;
            reused &= object.ReferenceEquals(warm[slot], RemoteHitSource(slot));
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
        Check(reused && bytes == 0, "warm cache changed or allocated " + bytes + " bytes");
        Console.WriteLine("PASS WE-G2: slots -1.." + (MaxPeers + 1) + ", named sources, 10000 warmed calls: " + bytes + " B");
    }
    public static void Run() {
        new EtgMultiplayerPlugin().OverlappingReplay(true);
        new EtgMultiplayerPlugin().OverlappingReplay(false);
        new EtgMultiplayerPlugin().EvictedInFlightReplay();
        new EtgMultiplayerPlugin().NestedBatch();
        new EtgMultiplayerPlugin().ThrowingPrefix();
        foreach (bool batch in new bool[] { false, true }) {
            new EtgMultiplayerPlugin().EpochChange(batch);
            new EtgMultiplayerPlugin().HitKinds(batch);
            new EtgMultiplayerPlugin().Parity(2, batch);
            new EtgMultiplayerPlugin().Parity(64, batch);
            new EtgMultiplayerPlugin().Suppression(batch);
        }
        new EtgMultiplayerPlugin().Invalid();
        Console.WriteLine("PASS WE-G1: singles and 2/64-record batches, overlapping Life Orb/general callbacks, 64-entry ring eviction, depth 2, throw/reuse, epochs, 0x10-0x13 bursts, fatal/nonfatal, replay, malformed");
        new EtgMultiplayerPlugin().Labels();
    }
}
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::Run()
