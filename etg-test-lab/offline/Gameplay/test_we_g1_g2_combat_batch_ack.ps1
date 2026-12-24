#requires -Version 7.0
# Offline: compile the real ACK paths and both damage-source expressions in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$combat = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/Combat/EtgMultiplayerCombat.cs')
$effects = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source $src -Domain ActiveEffects
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$callbackInputs = @(Get-EtgmSourceFile $src)
function Read-UniqueCallbackSource([string]$Name) {
    $found = @($callbackInputs | Where-Object Name -ieq $Name)
    if ($found.Count -ne 1) { throw "Expected one source '$Name'; found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
$callbacks = Read-UniqueCallbackSource 'EtgMultiplayerHitCallbacksRoomItems.cs'
$callbackHistory = Read-UniqueCallbackSource 'EtgMultiplayerClientHitCallbackAckHistory.cs'
$rules = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerMasteryHiddenFloorRules.cs')
$session = Get-Content -Raw -LiteralPath (Join-Path $src 'Session/EtgMultiplayerSession.cs')
$mod = Get-Content -Raw -LiteralPath (Join-Path $src 'Runtime/EtgMultiplayerMod.cs')
$wire = Get-Content -Raw -LiteralPath (Join-Path $src 'Networking/EtgMultiplayerProtocol.cs')
$burst = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Items/EtgMultiplayerPlayerLifeOrbBurst.cs')
$world = Get-Content -Raw -LiteralPath (Join-Path $src 'World/EtgMultiplayerWorld.cs')
$punch = Get-Content -Raw -LiteralPath (Join-Path $src 'Gameplay/ItemsAndOther/Quest/EtgMultiplayerPunchoutStars.cs')

function Extract($text, $name, [switch]$field) {
    # Class members start at eight spaces. Fail on a missing or ambiguous extraction.
    $pattern = if ($field) {
        "(?m)^        (?:private|public|internal) [^=;{}\r\n]* $name(?:\s*=[^;{}\r\n]*)?;"
    } else {
        "(?ms)^        (?:private|public|internal) [^;{}\r\n]* $name\([^;{}]*\)\s*\{.*?^        \}"
    }
    $parts = [regex]::Matches($text, $pattern)
    if ($parts.Count -ne 1) { throw "Expected one production member: $name" }
    $parts[0].Value
}

$members = @(
    Extract $mod 'Magic' -field
    Extract $mod MaxPeers -field
    foreach ($leaf in 'EtgMultiplayerCombatHitScopeCore.cs','EtgMultiplayerSessionAuthorityCore.cs') {
        $core = [regex]::Match((Read-UniqueCallbackSource $leaf),'(?ms)^namespace EtgMultiplayer\s*\{(.*)\}\s*$')
        if (!$core.Success) { throw "Expected namespace-level scope/core: $leaf" }
        $core.Groups[1].Value
    }
    Extract $combat 'combatHitScope' -field
    foreach ($name in 'MsgEnemyHitAck','pendingEnemyHits','hitAckScratch','nestedHitAckScratch',
                      'hitAckScratchDepth','hitAckOwners','currentHitAckBatch','hitSourceBySlot') {
        Extract $combat $name -field
    }
    # Host-native Shark collision binding is outside this client ACK fixture.
    foreach ($name in 'HitCapacity','MaxHitAckRecords','MaxHitAckDepth') { Extract $combat $name -field }
    $a = $combat.IndexOf('        internal sealed class PendingEnemyHit')
    if ($a -lt 0) { throw 'Missing pending hit implementation' }
    $b = $combat.IndexOf('        [System.Runtime.InteropServices.StructLayout', $a)
    if ($b -le $a) { throw 'Missing hit ownership implementation' }
    $combat.Substring($a, $b - $a)
    foreach ($name in 'nestedHitReceive','hitReceiveDepth','envelopeBorrowBuffers') { Extract $world $name -field }
    foreach ($name in 'DispatchClientWorldPacket','BorrowEnvelopeInnerBuffer','IsWorldSessionEnvelopeReady') { Extract $world $name }
    Extract $burst EnemyHitNativePlayerLifeOrbBurst -field
    'private readonly SessionAuthorityCore sessionAuthority = new SessionAuthorityCore();'
    $epochOwner = Read-UniqueCallbackSource 'EtgMultiplayerSessionAuthorityAccess.cs'
    $epoch = [regex]::Match($epochOwner,'(?m)^        private uint sessionEpoch \{ get \{ return sessionAuthority\.SessionEpoch; \} \}')
    if (!$epoch.Success) { throw 'Expected actual session epoch facade' }
    $epoch.Value
    $state = Read-UniqueCallbackSource 'EtgMultiplayerActiveEffectsState.cs'
    'internal sealed class EtgMultiplayerActiveEffectsState {'
    foreach ($name in 'lifeOrbAckRing','lifeOrbAckCursor','lifeOrbAckEpoch','lifeOrbConfirmDedup','lifeOrbA2aUnavailable','lifeOrbHookLogs') {
        $field = [regex]::Matches($state,"(?m)^\s+internal [^;\r\n]*\b$name\b[^;\r\n]*;")
        if ($field.Count -ne 1) { throw "Expected actual ActiveEffectsState field: $name" }
        $field[0].Value
    }
    '}'
    Extract $effects activeEffectsState -field
    foreach ($name in 'lifeOrbDealtHandler','lifeOrbDealtHandlerResolved','deliverOrbHit') {
        Extract $effects $name -field
    }
    $orbDelegate = [regex]::Matches($effects, '(?m)^        private delegate void DeliverOrbHit\([^;{}]+\);')
    if ($orbDelegate.Count -ne 1) { throw 'Expected one production DeliverOrbHit delegate' }
    $orbDelegate[0].Value
    Extract $callbacks clientHitCallbackAckHistory -field
    Extract $callbacks clientEnemyDamageEvents -field
    [regex]::Match($callbacks, '(?ms)^        private sealed class EnemyDamageEvents\s*\{.*?^        \}').Value
    foreach ($name in 'PunchoutGunId','PunchoutAckRingSize','punchoutHooked','punchoutAckDelivered',
             'punchoutAckMissed','punchoutAckDedup','punchoutAckNotFatal','punchoutAckUnavailable','punchoutAckErrors',
             'punchoutAckRingSeq','punchoutAckRingEpoch','punchoutAckRingCursor','punchoutHandleEnemyHit',
             'punchoutDeliver','PunchoutLogLimit','PunchoutLogSeconds','punchoutLogAt','punchoutLogCount') {
        Extract $punch $name -field
    }
    foreach ($name in 'PunchoutHitAckPrefix','ObservePunchoutAck','BindPunchoutHandler','ConfirmPunchoutHit',
             'PunchoutAckSeen','PunchoutLog') { Extract $punch $name }
    Extract $callbacks ClientConfirmedHitCallbacksPrefix
    foreach ($name in 'ValidateEnemyHitBatchAckPacket','WriteCombatUInt32',
                      'ValidateEnemyHitBatchAckRange','ReadHitAckRecord','HandleEnemyHitBatchAck','RemoteHitSource') {
        Extract $combat $name
    }
    # Wrap the real removal body so a simulated Harmony prefix runs before it.
    (Extract $combat HandleEnemyHitAck).Replace('void HandleEnemyHitAck(', 'void HandleEnemyHitAckBody(')
    foreach ($name in 'LifeOrbHitAckPrefix','ObserveLifeOrbAck','ConfirmLifeOrbHit','LifeOrbAckSeen','LifeOrbDealtHandler') {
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
    foreach ($name in 'Magic','Revision','MaxPeers','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgEnemyHitBatchAck') {
        Extract $wire $name -field
    }
) -join [Environment]::NewLine
$sources = [regex]::Matches($combat, '(?s)\bnativeBlueGuonOrbital\s*\?.*?(?=,\s*\(CoreDamageTypes\))')
if ($sources.Count -ne 2) { throw 'Expected inline and deferred damage-source expressions' }

$code = @"
using System;
using System.Collections.Generic;
using System.Reflection;
using EtgMultiplayer;

namespace Test_$([Guid]::NewGuid().ToString('N')) {
public sealed class EtgMultiplayerPlugin
{
    static class WireProtocol {
$constants
    }
    $([regex]::Match((Read-UniqueCallbackSource 'EtgMultiplayerEnemyHitBatchAckWire.cs'),'(?ms)^    internal static class EnemyHitBatchAckWire\r?\n    \{.*?^    \}').Value)
    const byte ProtocolRevision = WireProtocol.Revision;
    const int WorldEnvelopeSize = WireProtocol.EnvelopeSize;
    static bool IsFinite(float x) { return !float.IsNaN(x) && !float.IsInfinity(x); }

    // Stand-ins for the dispatch context and the Unity side of ConfirmLifeOrbHit.
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted = true, IsClient = true;
    public struct PeerHandle { }
    internal class SpeculativeRigidbody { }
    static class GameUIRoot { public static bool HasInstance = true; }
    internal class Projectile { }
    static class Time { public const float unscaledTime = 0; }
    internal class KillSynergyCollision { public HitTicket hit; }
    internal class PunchoutGunController {
        public Action onStar;
        public int stars;
        public void HandleEnemyHit(Projectile projectile, SpeculativeRigidbody body, bool fatal) {
            ++stars;
            if (onStar != null) onStar();
        }
    }
    PeerHandle manualPeer = new PeerHandle();
    int myFloor = 1;
    const byte mySlot = 1;
    Guid wireSessionId = Guid.NewGuid();
    uint LocalOriginBinding() { return 7; }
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
    class ChallengeModifier {}
    class PlayerController {
        public Gun CurrentGun = new Gun();
        public object inventory = new object();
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
    void TryTriggerClientOnKilledSynergy(PlayerController player, HealthHaver target, int id, HitTicket sourceHit) { }
    class Gun {
        public int PickupObjectId = LifeOrbGunId;
        public T GetComponent<T>() where T : new() { return new T(); }
    }
    class HealthHaver { }
    class Actor {
        public HealthHaver healthHaver = new HealthHaver();
        public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    }
    class EnemyState { public Actor actor = new Actor(); }
    Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    void LogBoth(string text) { }
    static class AccessTools {
        public static MethodInfo Method(Type type, string name, Type[] args) {
            return type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance, null, args, null);
        }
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
        if (sessionEpoch == 0) sessionAuthority.InstallEpoch(1);
        PendingEnemyHit hit = ReserveHit(seq, false);
        hit.packet = hit.envelope68;
        hit.packet[WorldEnvelopeSize + 6] = flags;
        hit.epoch = sessionEpoch; hit.session = wireSessionId;
        hit.origin = LocalOriginBinding(); hit.slot = mySlot; hit.peer = manualPeer;
        hit.floor = myFloor;
        PublishHit(hit);
    }
    static byte[] Ack(uint seq, float applied, float remaining) {
        byte[] a = new byte[26];
        WriteCombatUInt32(a, 0, Magic);
        a[4] = 0x21;
        WriteCombatUInt32(a, 8, seq);
        Buffer.BlockCopy(BitConverter.GetBytes(applied), 0, a, 12, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(remaining), 0, a, 16, 4);
        a[20] = (byte)(remaining > 0 ? 1 : 2);
        a[21] = 1;
        Buffer.BlockCopy(BitConverter.GetBytes(applied), 0, a, 22, 4);
        return a;
    }
    static byte[] Batch(params byte[][] acks) {
        byte[] b = new byte[8 + 18 * acks.Length];
        WriteCombatUInt32(b, 0, Magic);
        b[4] = 0x3a;
        b[6] = (byte)acks.Length;
        b[7] = ProtocolRevision;
        for (int i = 0; i < acks.Length; ++i)
            Buffer.BlockCopy(acks[i], 8, b, 8 + i * 18, 18);
        return b;
    }
    void Receive(byte[] a) {
        byte[] input = BorrowEnvelopeInnerBuffer(a.Length);
        Buffer.BlockCopy(a, 0, input, 0, input.Length);
        DispatchClientWorldPacket(input, manualPeer);
    }
    void Dispatch(bool batched, params byte[][] acks) {
        Instance = this;
        if (batched) Receive(Batch(acks));
        else foreach (byte[] a in acks) Receive(a);
    }
    Action<byte[]> worldPrefix;
    void HandleWorldPacket(byte[] a, PeerHandle from) {
        if (worldPrefix != null) worldPrefix(a);
        Check(LifeOrbHitAckPrefix(a, from), "blocked Life Orb");
        Check(PunchoutHitAckPrefix(a, from), "blocked Punchout");
        if (a[4] == WireProtocol.MsgEnemyHitBatchAck) HandleEnemyHitBatchAck(a);
        else HandleEnemyHitAck(a);
    }

    void EnablePunchout() {
        punchoutHooked = 1;
        punchoutHandleEnemyHit = typeof(PunchoutGunController).GetMethod("HandleEnemyHit");
        BindPunchoutHandler();
        Check(punchoutDeliver != null, "Punchout open delegate");
    }
    void PunchoutParity(bool batch) {
        EnablePunchout();
        PunchoutGunController controller = new PunchoutGunController();
        Pend(1); Pend(2); Pend(3);
        foreach (PendingEnemyHit hit in pendingEnemyHits.Values) hit.punchoutController = controller;
        bool marked = false;
        controller.onStar = delegate {
            PendingEnemyHit hit;
            marked = TryGetAckHit(2, out hit) && hit.punchoutObserved && hit.lifeOrbObserved
                && !hit.confirmedCallbacksObserved && hit.punchoutController == controller;
            if (batch) WriteCombatUInt32(hitAckScratch, 8, Sentinel);
        };
        overwriteScratch = batch;
        byte[] fatal = Ack(2, 3, 0);
        Dispatch(batch, Ack(1, 1, 4), fatal, Ack(3, 0, 0), fatal);
        Dispatch(!batch, fatal);
        Check(marked && controller.stars == 1 && punchoutAckDelivered == 1 && punchoutAckErrors == 0
            && punchoutAckNotFatal == 2 && punchoutAckDedup == 0 && generalHits.Count == 2
            && generalHits[1] == 3 && pendingEnemyHits.Count == 0 && hitPool.count == HitCapacity,
            "Punchout fatal timing, single/batch parity, scratch or duplicate");
    }
    void WorldPrefixRepublish() {
        EnablePunchout();
        PunchoutGunController old = new PunchoutGunController(), fresh = new PunchoutGunController();
        Pend(1); Pend(2);
        pendingEnemyHits[1].punchoutController = pendingEnemyHits[2].punchoutController = old;
        bool entered = false;
        worldPrefix = delegate(byte[] a) {
            worldPrefix = null;
            entered = hitAckScratchDepth == 1 && currentHitAckBatch == a
                && hitAckOwners[0][0].owner == pendingEnemyHits[1]
                && hitAckOwners[0][1].owner == pendingEnemyHits[2]
                && hitAckOwners[0][2].sequence == 3 && hitAckOwners[0][2].owner == null;
            ClearPendingEnemyHits(); sessionAuthority.InstallEpoch(unchecked(sessionEpoch + 1u));
            Pend(1); Pend(2); Pend(3);
            foreach (PendingEnemyHit hit in pendingEnemyHits.Values) hit.punchoutController = fresh;
        };
        Dispatch(true, Ack(1, 1, 0), Ack(2, 2, 0), Ack(3, 3, 0));
        Check(entered && pendingEnemyHits.Count == 3 && deliveries.Count == 0 && generalHits.Count == 0
            && old.stars == 0 && fresh.stars == 0 && hitPool.count == HitCapacity - 3,
            "old batch credited or retired world-prefix replacements");
        foreach (PendingEnemyHit hit in pendingEnemyHits.Values)
            Check(!hit.lifeOrbObserved && !hit.confirmedCallbacksObserved && !hit.punchoutObserved,
                "world prefix replacement marked by stale ticket");
        Dispatch(true, Ack(1, 10, 0), Ack(2, 20, 0), Ack(3, 30, 0));
        Check(deliveries.Count == 3 && generalHits.Count == 3 && fresh.stars == 3
            && pendingEnemyHits.Count == 0 && hitPool.count == HitCapacity, "fresh ACKs did not deliver");
    }
    void ThrowingWorldPrefix() {
        Pend(1); Pend(2); Pend(3); Pend(4);
        InvalidOperationException fault = new InvalidOperationException("world prefix");
        byte[] outer = null;
        worldPrefix = delegate(byte[] a) {
            worldPrefix = null; outer = a;
            Dispatch(true, Ack(3, 3, 0), Ack(4, 4, 0));
            Check(currentHitAckBatch == a && BitConverter.ToUInt32(a, 8) == 1
                && hitAckScratchDepth == 1 && hitReceiveDepth == 1, "world prefix lost outer frame");
            throw fault;
        };
        bool threw = false;
        try { Dispatch(true, Ack(1, 1, 0), Ack(2, 2, 0)); }
        catch (InvalidOperationException ex) { threw = ex == fault; }
        Check(threw && hitReceiveDepth == 0 && hitAckScratchDepth == 0 && currentHitAckBatch == null
            && combatHitScope.Ack.owner == null && BorrowEnvelopeInnerBuffer(44) == outer
            && pendingEnemyHits.Count == 2 && pendingEnemyHits.ContainsKey(1) && pendingEnemyHits.ContainsKey(2),
            "world prefix fault leaked ownership");
        foreach (HitTicket[] frame in hitAckOwners) foreach (HitTicket t in frame)
            Check(t.owner == null && t.sequence == 0, "retained ACK ticket");
        Dispatch(true, Ack(1, 1, 0), Ack(2, 2, 0));
        Check(deliveries.Count == 4 && generalHits.Count == 4 && hitPool.count == HitCapacity,
            "retry after throwing world prefix");
    }
    void PunchoutReentry(bool batch, int stage) {
        EnablePunchout();
        PunchoutGunController original = new PunchoutGunController(), replacement = new PunchoutGunController();
        Pend(1); pendingEnemyHits[1].punchoutController = original;
        bool entered = false;
        Action replace = delegate {
            ClearPendingEnemyHits(); sessionAuthority.InstallEpoch(unchecked(sessionEpoch + 1u));
            Pend(1); pendingEnemyHits[1].punchoutController = replacement;
            entered = true;
        };
        if (stage == 0) onOrbDamage = delegate(float damage) { onOrbDamage = null; replace(); };
        if (stage == 1) original.onStar = replace;
        if (stage == 2) original.onStar = delegate {
            original.onStar = null;
            for (uint n = 2; n <= 66; ++n) {
                Pend(n); Dispatch(false, Ack(n, 1, 0));
            }
            Dispatch(false, Ack(1, 1, 0));
            entered = true;
        };
        Dispatch(batch, Ack(1, 1, 0));
        Check(entered && punchoutAckErrors == 0 && original.stars == (stage == 0 ? 0 : 1)
            && replacement.stars == 0, "Punchout reentry or stale controller");
        if (stage == 2) {
            Check(pendingEnemyHits.Count == 0 && punchoutAckDedup == 1, "Punchout ring eviction");
        } else {
            Check(pendingEnemyHits.Count == 1 && generalHits.Count == 0, "replacement observed by later prefix");
            Dispatch(batch, Ack(1, 2, 0));
            Check(pendingEnemyHits.Count == 0 && replacement.stars == 1, "replacement star lost");
        }
        Check(hitPool.count == HitCapacity, "Punchout lease");
    }

    void CrossDispatch(bool outerBatch, bool innerBatch, bool fromOrb) {
        Pend(1); Pend(2);
        bool nested = false, stable = false;
        Action<float> callback = delegate(float damage) {
            if (nested) return;
            nested = true;
            Dispatch(innerBatch, Ack(2, 2, 4), Ack(1, 1, 4));
            stable = pendingEnemyHits.Count == 0;
        };
        if (fromOrb) onOrbDamage = callback; else onGeneralDamage = callback;
        Dispatch(outerBatch, Ack(1, 1, 4));
        Check(nested && stable && deliveries.Count == 2 && generalHits.Count == 2
            && hitReceiveDepth == 0 && hitAckScratchDepth == 0 && hitPool.count == HitCapacity,
            "single/batch overlap or leaked lease");
    }
    void Republish(bool batch, int stage) {
        Pend(1); Pend(2);
        bool reset = false;
        Action<float> replace = delegate(float damage) {
            if (reset) return;
            ClearPendingEnemyHits();
            sessionAuthority.InstallEpoch(unchecked(sessionEpoch + 1u));
            Pend(1); Pend(2); Pend(3);
            reset = true;
        };
        if (stage == 0) onOrbDamage = replace;
        if (stage == 1) onGeneralDamage = replace;
        if (stage == 2) ackPrefix = delegate(byte[] data) { replace(1); };
        if (batch) Dispatch(true, Ack(1, 1, 5), Ack(2, 2, 5), Ack(3, 3, 5));
        else Dispatch(false, Ack(1, 1, 5));
        Check(reset && pendingEnemyHits.Count == 3 && hitPool.count == HitCapacity - 3
            && deliveries.Count == 1 && generalHits.Count == (stage == 0 ? 0 : 1), "stale frame after republish");
        foreach (PendingEnemyHit hit in pendingEnemyHits.Values)
            Check(!hit.lifeOrbObserved && !hit.confirmedCallbacksObserved, "replacement observed by old prefix");
        Dispatch(batch, Ack(1, 10, 5), Ack(2, 20, 5), Ack(3, 30, 5));
        Check(deliveries.Count == 4 && pendingEnemyHits.Count == 0 && hitPool.count == HitCapacity,
            "replacement did not dispatch");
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
        Check(deliveries.Count == count && activeEffectsState.lifeOrbConfirmDelivered == count, "lost or doubled ACK");
        for (int i = 0; i < count; ++i) {
            Delivery d = deliveries[i];
            bool fatal = i % 2 == 1;
            Check(d.damage == i + 0.5f && d.fatal == fatal, "wrong damage, fatal flag or order");
            Check(d.target == (fatal ? null : enemyStates[257].actor.healthHaver), "wrong target");
        }
        Check(!batched || scratchOverwrites == count, "callback did not run");
        Check(pendingEnemyHits.Count == 1 && pendingEnemyHits.ContainsKey(Sentinel), "removed wrong seq");
        Dispatch(batched, records);
        Check(deliveries.Count == count && activeEffectsState.lifeOrbConfirmDedup == 0, "replay reached confirmation");
    }
    // Damage identifies each sequence. Re-enter separately from both production callback paths:
    // the general prefix for outer 2 has not run yet when the Life Orb handler re-enters.
    void OverlappingReplay(bool fromOrb) {
        sessionAuthority.InstallEpoch(7);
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
        Check(deliveries.Count == 3 && activeEffectsState.lifeOrbConfirmDelivered == 3 && activeEffectsState.lifeOrbConfirmDedup == 1
            && deliveries[0].damage == 2 && deliveries[1].damage == 1 && deliveries[2].damage == 3,
            "overlap lost or doubled Life Orb 2");
        Check(generalHits.Count == 3 && generalHits[0] == (fromOrb ? 1 : 2)
            && generalHits[1] == (fromOrb ? 2 : 1) && generalHits[2] == 3,
            "overlap lost or doubled general callback 2");
    }
    void EvictedInFlightReplay() {
        sessionAuthority.InstallEpoch(7);
        for (uint seq = 1; seq <= 67; ++seq) Pend(seq);
        byte[][] fill = new byte[64][];
        for (uint seq = 4; seq <= 67; ++seq) fill[seq - 4] = Ack(seq, seq, 4);

        // Re-enter from the general callback so both rings have already recorded outer 2.
        bool nested = false, evicted = false;
        onGeneralDamage = delegate(float damage) {
            if (damage != 2 || nested) return;
            nested = true;
            bool inBoth = Array.IndexOf(activeEffectsState.lifeOrbAckRing, 2u) >= 0 && clientHitCallbackAckHistory.Contains(2u);
            Dispatch(true, fill);
            evicted = inBoth && hitAckScratchDepth == 1 && pendingEnemyHits.ContainsKey(2)
                && Array.IndexOf(activeEffectsState.lifeOrbAckRing, 2u) < 0 && !clientHitCallbackAckHistory.Contains(2u);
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
        Check(deliveries.Count == 67 && generalHits.Count == 67 && activeEffectsState.lifeOrbConfirmDelivered == 67
            && activeEffectsState.lifeOrbConfirmDedup == 1, "unexpected ring eviction totals");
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
        Check(deliveries.Count == 6 && activeEffectsState.lifeOrbConfirmDelivered == 6 && activeEffectsState.lifeOrbConfirmDedup == 0,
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
            && deliveries.Count == 2 && activeEffectsState.lifeOrbConfirmDedup == 1 && generalHits.Count == 2,
            "retry after prefix failure lost or doubled a hit");
    }
    void EpochChange(bool batched) {
        sessionAuthority.InstallEpoch(uint.MaxValue);
        Pend(2); Pend(1);
        Dispatch(batched, Ack(2, 2, 4), Ack(1, 1, 4));
        Pend(1);
        Dispatch(batched, Ack(1, 1, 4));
        Check(deliveries.Count == 2 && generalHits.Count == 2 && activeEffectsState.lifeOrbConfirmDedup == 1,
            "same-epoch replay escaped dedup");
        // Last ACK in the old session and first ACK in the new session are both 1.
        sessionAuthority.InstallEpoch(1);
        Pend(1); Pend(2);
        Dispatch(batched, Ack(1, 11, 4), Ack(2, 12, 4));
        Check(deliveries.Count == 4 && deliveries[2].damage == 11 && deliveries[3].damage == 12
            && generalHits.Count == 4 && generalHits[2] == 11 && generalHits[3] == 12
            && activeEffectsState.lifeOrbAckCursor == 2 && clientHitCallbackAckHistory.Cursor == 2 && pendingEnemyHits.Count == 0,
            "new session did not reset both ACK rings");
    }
    void HitKinds(bool batched) {
        Pend(41, 0x38);
        Pend(42, 0x10);
        Pend(43, 0x3C);
        Pend(44, 0x12);
        Pend(45, 0x13);
        Dispatch(batched, Ack(41, 4, 5), Ack(42, 5, 0), Ack(43, 6, 0), Ack(44, 7, 4), Ack(45, 8, 0));
        Check(pendingEnemyHits.Count == 0 && deliveries.Count == 2 && activeEffectsState.lifeOrbConfirmDelivered == 2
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
        Check(deliveries.Count == 1 && activeEffectsState.lifeOrbConfirmDedup == 1 && pendingEnemyHits.Count == 0,
            "dedup or guarded removal failed");
    }
    void Reject(byte[] bad) {
        Check(!ValidateEnemyHitBatchAckPacket(bad), "bad batch passed validation");
        DispatchClientWorldPacket(bad, manualPeer);
        Check(deliveries.Count == 0 && activeEffectsState.lifeOrbAckCursor == 0 && pendingEnemyHits.Count == 2,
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
        new EtgMultiplayerPlugin().WorldPrefixRepublish();
        new EtgMultiplayerPlugin().ThrowingWorldPrefix();
        foreach (bool batch in new bool[] { false, true }) {
            new EtgMultiplayerPlugin().PunchoutParity(batch);
            for (int stage = 0; stage < 3; stage++) new EtgMultiplayerPlugin().PunchoutReentry(batch, stage);
            for (int stage = 0; stage < 3; stage++) new EtgMultiplayerPlugin().Republish(batch, stage);
            foreach (bool inner in new bool[] { false, true })
                foreach (bool orb in new bool[] { false, true }) new EtgMultiplayerPlugin().CrossDispatch(batch, inner, orb);
            new EtgMultiplayerPlugin().EpochChange(batch);
            new EtgMultiplayerPlugin().HitKinds(batch);
            new EtgMultiplayerPlugin().Parity(2, batch);
            new EtgMultiplayerPlugin().Parity(64, batch);
            new EtgMultiplayerPlugin().Suppression(batch);
        }
        new EtgMultiplayerPlugin().Invalid();
        Console.WriteLine("PASS WE-G1: pre-Harmony batch tickets, fatal Punchout singles/batches, nested depth 3, Life Orb/general, ring eviction, reset/republish, throw/reuse, epochs, bursts, replay, malformed");
        new EtgMultiplayerPlugin().Labels();
    }
}
}
$callbackHistory
"@
$compileErrors = @()
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649,0414,0169' -ErrorAction Continue -ErrorVariable compileErrors -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
if ($compileErrors.Count -or !$type) { throw 'WE C#5 projection failed' }
$type::Run()
