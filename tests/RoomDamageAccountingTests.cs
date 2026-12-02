using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

public static class Mathf
{
    public static float Max(float a, float b) { return Math.Max(a, b); }
}
public sealed class RoomHandler
{
    public string name = "boss-room";
    public string GetRoomName() { return name; }
}
public sealed class AIActor
{
    public RoomHandler ParentRoom = new RoomHandler();
    public HealthHaver healthHaver;
}
public sealed class HealthHaver
{
    public AIActor aiActor;
    public HealthHaver() { aiActor = new AIActor { healthHaver = this }; }
    public float health = 90f;
    public int nativeId;
    public bool IsDead, IsBoss;
    public float GetCurrentHealth() { return health; }
    public int GetInstanceID() { return nativeId != 0 ? nativeId : GetHashCode(); }
}
public partial class EtgMultiplayerPlugin
{
    private static EtgMultiplayerPlugin Instance;
    private const int MaxPeers = 3;
    private bool settlementFinalized;
    private bool verboseLogs = true;
    private HealthHaver devolvingHealth = null;
    private bool hosting = true, sessionStarted = true, IsClient, statsRetiredDirty;
    private int hostFloorCounter = 1, myFloor = 1;
    private int statsRetainedRecords;
    private readonly List<string> logs = new List<string>();
    private static void LogBoth(string message) { Instance.logs.Add(message); }
    private int damagePostfixCalls, damagePostfixNoState, damagePostfixZeroApplied;
    private int worldUnknownDamageEvents, effectAttributedDamageEvents, hostAttributionSlot;
    private double worldUnknownDamage, effectAttributedDamage, hostAttributionTotal;
    private string damagePostfixLastSeen, hostAttributionLast;
    private uint statsRevision;
    private float statsTimer;
    // Deliberately stale ambient attribution must never affect room shares.
    private int resolvedRoomSlot = 2, applyingHitSlot = 3;
    private int playerCalls;
    private sealed class SettlementViewRow
    {
        public string badge, bossDamage, bossKills, damage, taken, kills, deaths, revives;
        public bool hasResources;
        public readonly List<string> statLabels = new List<string>(), statValues = new List<string>();
        public readonly List<int> items = new List<int>();
    }
    private static string SettlementNumber(double number) { return number.ToString("0.0", CultureInfo.InvariantCulture); }
    private static bool SettlementResourcesText(PlayerRunStats stats, SettlementViewRow row) { return false; }
    private static T Member<T>(object target, string name)
    { return (T)target.GetType().GetField(name).GetValue(target); }
    private static Guid ReadParticipantId(byte[] packet, int offset)
    {
        byte[] bytes = new byte[16];
        Array.Copy(packet, offset, bytes, 0, 16);
        return new Guid(bytes);
    }
    private sealed class PlayerDamageObservation { }
    private void AfterPlayerDamage(HealthHaver health, PlayerDamageObservation state) { playerCalls++; }
    private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
    private sealed class EnemyState { public AIActor actor; public int floor; /* ENEMY DEATH FIELDS */ }
    private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
    private readonly Dictionary<Guid, PlayerRunStats> participantHistory = new Dictionary<Guid, PlayerRunStats>();
    private readonly Dictionary<int, Guid> participantSlots = new Dictionary<int, Guid>();
    private static Guid ParticipantForSlot(int slot)
    {
        Guid participant;
        if (Instance != null && Instance.participantSlots.TryGetValue(slot, out participant)) return participant;
        return slot < 0 || slot > MaxPeers ? Guid.Empty : new Guid(slot + 1, 0, 0, new byte[8]);
    }
    private readonly Dictionary<string, RoomLedgerEntry> roomLedger =
        new Dictionary<string, RoomLedgerEntry>(StringComparer.Ordinal);
    private readonly List<string> roomLedgerOrder = new List<string>();
    private long roomLedgerEvents;
    private PlayerRunStats GetRunStats(int slot)
    {
        PlayerRunStats stats;
        if (!runStats.TryGetValue(slot, out stats)) runStats[slot] = stats = new PlayerRunStats();
        if (stats.participantId == Guid.Empty) stats.participantId = ParticipantForSlot(slot);
        return stats;
    }

    /* PRODUCT */

    private static int checks;
    private static void Check(bool value, string name)
    {
        checks++;
        if (!value) throw new Exception("FAIL " + name);
    }
    private static EtgMultiplayerPlugin Reset()
    {
        Instance = new EtgMultiplayerPlugin();
        return Instance;
    }
    private static void Hit(HealthHaver health, int slot, float before, bool explicitCause)
    {
        EnemyState enemy = null;
        if (Instance != null)
        {
            foreach (EnemyState value in Instance.enemyStates.Values)
                if (value.actor == health.aiActor) { enemy = value; break; }
            if (enemy == null)
            {
                enemy = new EnemyState { actor = health.aiActor, floor = 1 };
                Instance.enemyStates.Add(Instance.enemyStates.Count + 1, enemy);
            }
        }
        DamageObservation observation = Instance == null ? new DamageObservation() :
            (DamageObservation)Instance.CaptureDamage(health, enemy, slot, explicitCause);
        observation.healthBefore = before;
        observation.wasDead = false;
        NetworkDamagePostfix(health, observation);
    }
    public static int Main()
    {
        try
        {
            EtgMultiplayerPlugin p = Reset();
            HealthHaver health = new HealthHaver();
            Hit(health, 0, 100f, false);
            Check(p.GetRunStats(0).damageDealt == 10d, "host total uses landed health delta");
            Check(p.GetRunStats(0).rooms.Count == 1 && p.GetRunStats(0).rooms[0].damage == 10d,
                "host room share matches total");
            Check(p.runStats.Count == 1, "ambient attribution does not create another participant");
            Check(p.roomLedger["boss-room"].damage == 10d && p.roomLedgerEvents == 1,
                "one room event for a local hit");
            Hit(health, 1, 94f, false);
            Check(p.GetRunStats(1).damageDealt == 4d && p.GetRunStats(1).rooms[0].damage == 4d,
                "remote hit accounted once in common postfix");
            Check(p.roomLedger["boss-room"].damage == 14d && p.roomLedgerEvents == 2,
                "aggregate equals local plus remote");
            Hit(health, 2, 93f, true);
            Check(p.GetRunStats(2).rooms[0].damage == 3d && p.effectAttributedDamage == 3d,
                "explicit effect uses captured participant");

            // An inner hit changes the ambient slot before the outer postfix runs.
            p.resolvedRoomSlot = 3;
            p.applyingHitSlot = 3;
            Hit(health, 0, 92f, false);
            Check(p.GetRunStats(0).rooms[0].damage == 12d && !p.runStats.ContainsKey(3),
                "nested ambient slot cannot steal outer room share");
            Hit(health, -1, 95f, false);
            Check(p.worldUnknownDamage == 5d && p.worldUnknownDamageEvents == 1,
                "unknown damage remains unknown");
            Check(!p.runStats.ContainsKey(-1) && !p.runStats.ContainsKey(3),
                "unknown damage creates no participant share");
            Check(p.roomLedger["boss-room"].damage == 24d && p.roomLedgerEvents == 5,
                "unknown damage still enters aggregate room ledger");
            long events = p.roomLedgerEvents;
            Hit(health, 0, 90f, false);
            Hit(health, 0, 80f, false);
            Check(p.roomLedgerEvents == events && p.damagePostfixZeroApplied == 2,
                "zero damage and healing create no room events");
            NetworkDamagePostfix(health, null);
            Check(p.damagePostfixNoState == 1 && p.roomLedgerEvents == events,
                "unobserved damage is not invented");
            NetworkDamagePostfix(health, new PlayerDamageObservation());
            Check(p.playerCalls == 1 && p.roomLedgerEvents == events,
                "player damage never enters enemy room ledger");
            p.settlementFinalized = true;
            Hit(health, 0, 100f, false);
            Check(p.roomLedgerEvents == events, "final settlement is immutable");
            NetworkDamagePostfix(null, new DamageObservation());
            Instance = null;
            Hit(health, 0, 100f, false);
            Check(p.roomLedgerEvents == events, "absent instance and health are ignored");

            p = Reset();
            health.aiActor.ParentRoom = null;
            Hit(health, 0, 100f, false);
            Check(p.GetRunStats(0).damageDealt == 10d && p.GetRunStats(0).rooms.Count == 0,
                "unknown room preserves total without inventing a room");
            health.aiActor = null;
            Hit(health, 0, 100f, false);
            Check(p.roomLedger.Count == 0, "missing actor creates no room");
            health.aiActor = new AIActor { healthHaver = health };
            health.aiActor.ParentRoom.name = "";
            Hit(health, 0, 100f, false);
            Check(p.roomLedger.Count == 0, "empty room identity creates no room");
            p = Reset();
            health = new HealthHaver();
            health.aiActor.ParentRoom.name = "boss-room";
            health.IsDead = true;
            health.health = 0f;
            Hit(health, 0, 7f, false);
            Check(p.GetRunStats(0).kills == 1 && p.GetRunStats(0).rooms[0].damage == 7d,
                "lethal damage keeps existing total kill accounting");
            Check(p.enemyStates[1].roomDeathRecorded && p.GetRunStats(0).rooms[0].kills == 1,
                "lethal callback records room death before any sweep");
            PlayerRunStats wireStats = new PlayerRunStats();
            for (int i = 0; i < 6; i++)
                wireStats.rooms.Add(new RoomLedgerShare { room = "room-" + i, damage = 10d + i });
            byte[] shareBytes = new byte[StatsSharesSize + 24];
            for (int i = StatsSharesSize; i < shareBytes.Length; i++) shareBytes[i] = 0xA5;
            p.WriteRunStatsShares(shareBytes, 0, wireStats);
            bool canary = true;
            for (int i = StatsSharesSize; i < shareBytes.Length; i++) canary &= shareBytes[i] == 0xA5;
            Check(canary, "room overflow stays within the reserved share region");
            byte[] record = new byte[StatsRecordSize];
            p.WriteRunStatsRecord(record, 0, 0, wireStats);
            PlayerRunStats decoded = ReadRunStatsRecord(record, 0);
            double roomTotal = 0d;
            foreach (RoomLedgerShare share in decoded.rooms) roomTotal += share.damage;
            Check(roomTotal == 75d, "room overflow aggregate survives the complete record round trip");
            BossDamageChecks();
            DeathCreditChecks();
            TotalDeathChecks();
            LethalRoomReceiptChecks();
            QuietDeathDiagnostics();
            Console.WriteLine("PASS " + checks + " room damage accounting checks");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine(ex.Message); return 1; }
    }

    private static void LethalRoomReceiptChecks()
    {
        EtgMultiplayerPlugin p = Reset();
        for (int i = 0; i < 15; i++)
        {
            HealthHaver health = new HealthHaver { health = 0f, IsDead = true, IsBoss = i == 0 };
            health.aiActor.ParentRoom.name = "burst-room";
            int slot = i < 8 ? 0 : i < 14 ? 1 : -1;
            Hit(health, slot, 5f, true);
            EnemyState enemy = p.enemyStates[i + 1];
            Check(enemy.deathObserved && enemy.roomDeathRecorded
                && p.roomLedger["burst-room"].kills == i + 1,
                "lethal callback records room death before any sweep");
            if (slot >= 0)
                Check(p.GetRunStats(slot).kills == p.GetRunStats(slot).rooms[0].kills,
                    "known-room burst has no total versus room kill gap");
            // The later sweep cannot recover a vanished body, missing health, or old room.
            if (i % 3 == 0) enemy.actor = null;
            else if (i % 3 == 1) enemy.actor.healthHaver = null;
            else health.aiActor.ParentRoom.name = "later-room";
            p.RecordEnemyRoomDeath(enemy, health, health.IsBoss);
        }
        Check(p.GetRunStats(0).kills == 8 && p.GetRunStats(0).rooms[0].kills == 8
            && p.GetRunStats(1).kills == 6 && p.GetRunStats(1).rooms[0].kills == 6,
            "both participants retain all burst kills without a sweep");
        Check(p.roomLedger.Count == 1 && p.roomLedger["burst-room"].kills == 15
            && p.roomLedger["burst-room"].bosses == 1 && p.GetRunStats(0).rooms[0].bosses == 1,
            "unknown burst death stays aggregate and boss is recorded once in its death room");
        Check(p.runStats.Count == 2 && p.logs.FindAll(s => s.StartsWith("STATS-ROOM-DEATH ")).Count == 15,
            "late room-death calls cannot duplicate burst receipts or create an unknown participant");
    }

    private static void QuietDeathDiagnostics()
    {
        EtgMultiplayerPlugin plugin = Reset();
        plugin.verboseLogs = false;
        Hit(new HealthHaver { health = 0f, IsDead = true }, 1, 5f, true);
        Check(plugin.GetRunStats(1).kills == 1 && plugin.roomLedger["boss-room"].kills == 1
            && !plugin.logs.Exists(line => line.StartsWith("STATS-DEATH ") || line.StartsWith("STATS-ROOM-DEATH ")),
            "quiet omits only ordinary credited details, keeping both ledgers");
        Hit(new HealthHaver { health = 0f, IsDead = true, IsBoss = true }, 1, 5f, true);
        Check(plugin.logs.Exists(line => line.StartsWith("STATS-ROOM-DEATH ") && line.Contains("boss=True")),
            "quiet records boss death");
        Hit(new HealthHaver { health = 0f, IsDead = true }, -1, 5f, true);
        Check(plugin.logs.Exists(line => line.Contains("totalCredited=False")), "quiet records unattributed death");
        HealthHaver missingRoom = new HealthHaver { health = 0f, IsDead = true };
        missingRoom.aiActor.ParentRoom = null;
        Hit(missingRoom, 1, 5f, true);
        Check(plugin.logs.Exists(line => line.Contains("native=" + missingRoom.GetInstanceID())
            && line.Contains("room= boss=False")), "quiet records missing room credit");
    }

    private static void TotalDeathChecks()
    {
        EtgMultiplayerPlugin p = Reset();
        HealthHaver health = new HealthHaver { health = 0f, IsDead = true };
        Hit(health, 1, 4f, false);
        Hit(health, 0, 6f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.GetRunStats(1).kills == 1 && p.GetRunStats(0).kills == 0,
            "nested lethal observations grant only one total kill");
        Hit(health, 1, 2f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.GetRunStats(1).kills == 1 && p.GetRunStats(1).rooms[0].kills == 1,
            "repeated same-owner lethal observations preserve both kill counters");
        Check(p.logs.FindAll(s => s.StartsWith("STATS-DEATH ")).Count == 1
            && p.logs.FindAll(s => s.StartsWith("STATS-ROOM-DEATH ")).Count == 1
            && p.logs.Exists(s => s.Contains("native=" + health.GetInstanceID())
                && s.Contains("totalCredited=True") && s.Contains("room=boss-room")),
            "death evidence joins native identity and is bounded by the enemy receipt");
        byte[] packet = new byte[StatsRecordSize];
        p.WriteRunStatsRecord(packet, 0, 1, p.GetRunStats(1));
        PlayerRunStats decoded = ReadRunStatsRecord(packet, 0);
        Check(decoded.kills == 1 && decoded.rooms[0].kills == 1,
            "deduplicated total and room kills survive the wire");

        p = Reset();
        health = new HealthHaver { health = 5f };
        EnemyState enemy = new EnemyState { actor = health.aiActor, floor = 1 };
        p.enemyStates[1] = enemy;
        PlayerRunStats departed = p.GetRunStats(0);
        Guid original = departed.participantId;
        DamageObservation observation = (DamageObservation)p.CaptureDamage(health, enemy, 0, false);
        p.RetireParticipantStats(0, departed);
        Guid replacement = Guid.NewGuid();
        p.participantSlots[0] = replacement;
        p.runStats[0] = new PlayerRunStats { participantId = replacement };
        p.statsRetiredDirty = false;
        health.aiActor.ParentRoom = null;
        health.health = 0f;
        health.IsDead = true;
        NetworkDamagePostfix(health, observation);
        Check(p.participantHistory[original].kills == 1 && p.runStats[0].kills == 0 && departed.kills == 0,
            "retired lethal observer receives total kill instead of reused seat");
        Check(p.statsRetiredDirty && p.participantHistory[original].revision == 1,
            "retired total kill schedules its revised snapshot");
        p.SweepRoomDeath(enemy);
        Check(p.participantHistory[original].rooms.Count == 0 && p.runStats[0].rooms.Count == 0,
            "retired total kill without a room does not invent a room share");

        p = Reset();
        health = new HealthHaver { health = 5f };
        enemy = new EnemyState { actor = health.aiActor, floor = 1 };
        p.enemyStates[1] = enemy;
        observation = (DamageObservation)p.CaptureDamage(health, enemy, 0, false);
        observation.participantId = Guid.NewGuid();
        health.health = 0f;
        health.IsDead = true;
        NetworkDamagePostfix(health, observation);
        Check(p.GetRunStats(0).kills == 0 && p.participantHistory.Count == 0,
            "missing captured identity cannot fall back to current seat for a total kill");
        Check(p.logs.Exists(s => s.Contains("totalCredited=False")),
            "unresolved death evidence does not claim a participant credit");

        p = Reset();
        health = new HealthHaver { health = 0f, IsDead = true };
        health.aiActor.ParentRoom = null;
        Hit(health, 0, 5f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.GetRunStats(0).kills == 1 && p.GetRunStats(0).rooms.Count == 0 && p.roomLedger.Count == 0,
            "missing room does not erase a confirmed total kill or invent a room");

        p = Reset();
        health = new HealthHaver { health = 0f, IsDead = true };
        Hit(health, -1, 3f, false);
        Hit(health, 0, 5f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.GetRunStats(0).kills == 0 && p.GetRunStats(0).rooms[0].kills == 0
            && p.roomLedger["boss-room"].kills == 1,
            "unknown inner lethal receipt cannot be adopted by an attributed outer hit");
    }

    private static void DeathCreditChecks()
    {
        EtgMultiplayerPlugin p = Reset();
        HealthHaver first = new HealthHaver { health = 0f, IsDead = true, IsBoss = true };
        HealthHaver second = new HealthHaver { health = 0f, IsDead = true };
        uint revisionBefore = p.GetRunStats(0).revision;
        Hit(first, 0, 5f, false);
        Check(p.GetRunStats(0).revision == revisionBefore + 3, "room kill changes the participant revision");
        Hit(second, 1, 7f, false);
        uint revision = p.GetRunStats(0).revision;
        p.resolvedRoomSlot = 1;
        p.SweepRoomDeath(p.enemyStates[1]);
        p.SweepRoomDeath(p.enemyStates[2]);
        Check(p.GetRunStats(0).rooms[0].kills == 1 && p.GetRunStats(1).rooms[0].kills == 1,
            "interleaved deaths use their own lethal observation");
        Check(p.GetRunStats(0).rooms[0].bosses == 1 && p.GetRunStats(1).rooms[0].bosses == 0,
            "boss kill stays with its observed participant");
        Check(p.GetRunStats(0).revision == revision, "sweep preserves an already committed participant revision");
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.roomLedger["boss-room"].kills == 2 && p.roomLedger["boss-room"].bosses == 1
            && p.GetRunStats(0).rooms[0].kills == 1, "repeated sweep cannot duplicate room or boss kills");
        p.enemyStates[1] = new EnemyState { actor = first.aiActor, floor = 1 };
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.roomLedger["boss-room"].kills == 2 && p.roomLedger["boss-room"].bosses == 1
            && p.GetRunStats(0).rooms[0].kills == 1 && p.GetRunStats(0).revision == revision,
            "rebuilt enemy state cannot duplicate the same native body room death");
        byte[] packet = new byte[StatsRecordSize];
        p.WriteRunStatsRecord(packet, 0, 0, p.GetRunStats(0));
        PlayerRunStats decoded = ReadRunStatsRecord(packet, 0);
        Check(decoded.rooms[0].kills == 1 && decoded.rooms[0].bosses == 1,
            "per-enemy room and boss kills survive the wire");

        p = Reset();
        first = new HealthHaver { IsDead = true, nativeId = 42 };
        p.SweepRoomDeath(new EnemyState { actor = first.aiActor, floor = 1 });
        second = new HealthHaver { IsDead = true, nativeId = 42 };
        p.SweepRoomDeath(new EnemyState { actor = second.aiActor, floor = 1 });
        Check(p.roomLedger["boss-room"].kills == 2,
            "reused native id on a different body is a new room death");
        p.hostFloorCounter = 2;
        p.SweepRoomDeath(new EnemyState { actor = second.aiActor, floor = 1 });
        Check(p.roomLedger["boss-room"].kills == 2, "old floor death cannot reset body receipts");
        p.SweepRoomDeath(new EnemyState { actor = second.aiActor, floor = 2 });
        Check(p.roomLedger["boss-room"].kills == 3 && p.recordedRoomDeathBodies.Count == 1,
            "new floor clears previous body receipts");

        p = Reset();
        first = new HealthHaver();
        Hit(first, 0, 95f, false);
        first.IsDead = true;
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.roomLedger["boss-room"].kills == 1 && p.GetRunStats(0).rooms[0].kills == 0,
            "nonlethal hit cannot claim a later unobserved death");

        p = Reset();
        first = new HealthHaver { health = 0f, IsDead = true };
        Hit(first, -1, 5f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.roomLedger["boss-room"].kills == 1 && p.runStats.Count == 0,
            "unknown lethal damage stays aggregate only");
        Check(p.enemyStates[1].deathObserved && p.enemyStates[1].deathParticipant == Guid.Empty,
            "unknown lethal observation is explicit and carries no fallback owner");

        p = Reset();
        first = new HealthHaver { health = 0f, IsDead = true };
        EnemyState enemy = new EnemyState { actor = first.aiActor, floor = 1 };
        p.enemyStates.Add(1, enemy);
        DamageObservation observation = (DamageObservation)p.CaptureDamage(first, enemy, 0, false);
        observation.healthBefore = 5f;
        NetworkDamagePostfix(first, observation);
        p.SweepRoomDeath(enemy);
        Check(p.GetRunStats(0).rooms[0].kills == 0 && !enemy.deathObserved,
            "damage to an already dead enemy grants no room kill");

        p = Reset();
        first = new HealthHaver { health = 0f, IsDead = true };
        Hit(first, 1, 4f, false);
        Hit(first, 0, 6f, false);
        p.SweepRoomDeath(p.enemyStates[1]);
        Check(p.GetRunStats(1).rooms[0].kills == 1 && p.GetRunStats(0).rooms[0].kills == 0,
            "outer damage cannot replace the first lethal observation");

        p = Reset();
        first = new HealthHaver { health = 5f, IsBoss = true };
        enemy = new EnemyState { actor = first.aiActor, floor = 1 };
        p.enemyStates.Add(1, enemy);
        observation = (DamageObservation)p.CaptureDamage(first, enemy, 0, false);
        p.RecordRoomHit(first, 1f, 0);
        PlayerRunStats departed = p.GetRunStats(0);
        Guid original = departed.participantId;
        p.RetireParticipantStats(0, departed);
        p.runStats[0] = new PlayerRunStats { participantId = Guid.NewGuid() };
        p.participantSlots[0] = p.runStats[0].participantId;
        p.statsRetiredDirty = false;
        revision = p.participantHistory[original].revision;
        first.health = 0f;
        first.IsDead = true;
        NetworkDamagePostfix(first, observation);
        Check(p.participantHistory[original].rooms[0].kills == 1 && p.runStats[0].rooms[0].kills == 0
            && departed.rooms[0].kills == 0,
            "retired participant receives the late room kill instead of the replacement");
        Check(p.statsRetiredDirty && p.participantHistory[original].revision == revision + 2,
            "late history credit schedules an updated retired snapshot");
        p.SweepRoomDeath(enemy);
        Check(p.participantHistory[original].rooms[0].kills == 1
            && p.participantHistory[original].revision == revision + 2,
            "sweep does not duplicate a retired participant's callback receipt");
        p.MirrorParticipantHistory();
        Check(p.participantHistory[original].rooms[0].kills == 1,
            "replacement mirror cannot overwrite the departed participants kill");
        p.WriteRunStatsRecord(packet, 0, 0, p.participantHistory[original]);
        decoded = ReadRunStatsRecord(packet, 0);
        Check(decoded.participantId == original && decoded.retired && decoded.rooms[0].bosses == 1,
            "retired kill retains identity and boss count on the wire");

        p = Reset();
        first = new HealthHaver { health = 0f, IsDead = true };
        enemy = new EnemyState { actor = first.aiActor, floor = 1 };
        p.enemyStates.Add(1, enemy);
        observation = (DamageObservation)p.CaptureDamage(first, enemy, 0, false);
        Check(observation.enemy == enemy && observation.participantId == ParticipantForSlot(0),
            "prefix captures exact enemy and participant identity");
        observation.wasDead = false;
        EnemyState replacement = new EnemyState { actor = first.aiActor, floor = 1 };
        p.enemyStates[1] = replacement;
        p.NoteEnemyDeathCredit(first, observation);
        Check(!enemy.deathObserved && !replacement.deathObserved,
            "replaced enemy state rejects an old observation");
        p.enemyStates[1] = enemy;
        enemy.floor = 2;
        p.NoteEnemyDeathCredit(first, observation);
        p.RecordEnemyRoomDeath(enemy, first, false);
        Check(!enemy.deathObserved && !enemy.roomDeathRecorded && p.roomLedger.Count == 0,
            "old floor cannot publish a room death");
        enemy.floor = 1;
        p.hosting = false;
        p.NoteEnemyDeathCredit(first, observation);
        p.RecordEnemyRoomDeath(enemy, first, false);
        Check(!enemy.deathObserved && p.roomLedger.Count == 0, "non-host cannot record enemy death credit");
        p.hosting = true;
        p.sessionStarted = false;
        p.NoteEnemyDeathCredit(first, observation);
        p.RecordEnemyRoomDeath(enemy, first, false);
        Check(!enemy.deathObserved && p.roomLedger.Count == 0, "inactive session cannot record enemy death credit");
        p.sessionStarted = true;
        p.settlementFinalized = true;
        p.NoteEnemyDeathCredit(first, observation);
        p.RecordEnemyRoomDeath(enemy, first, false);
        Check(!enemy.deathObserved && p.roomLedger.Count == 0, "frozen settlement rejects late death credit");
        p.settlementFinalized = false;
        p.RecordEnemyRoomDeath(enemy, new HealthHaver { IsDead = true }, false);
        Check(p.roomLedger.Count == 0, "room death requires the exact native health instance");
        p.RecordEnemyRoomDeath(null, first, false);
        p.RecordEnemyRoomDeath(enemy, null, false);
        p.NoteEnemyDeathCredit(first, null);
        p.NoteEnemyDeathCredit(null, observation);
        Check(p.roomLedger.Count == 0, "missing death state has no effects");
        enemy.deathParticipant = ParticipantForSlot(0);
        p.GetRunStats(0);
        p.RecordEnemyRoomDeath(enemy, first, false);
        Check(p.GetRunStats(0).rooms.Count == 0 && p.roomLedger["boss-room"].kills == 1,
            "unobserved death never trusts an uncommitted identity");

        p = Reset();
        first = new HealthHaver { health = 0f, IsDead = true };
        Hit(first, 0, 0f, false);
        Hit(first, 0, -1f, false);
        Check(!p.enemyStates[1].deathObserved, "zero and healing deltas do not commit lethal credit");
        enemy = p.enemyStates[1];
        enemy.deathObserved = true;
        enemy.deathParticipant = Guid.NewGuid();
        p.SweepRoomDeath(enemy);
        Check(p.runStats.Count == 0 && p.roomLedger["boss-room"].kills == 1,
            "missing recorded participant does not manufacture a beneficiary");
        p.runStats[0] = new PlayerRunStats();
        Check(p.FindRecordedParticipant(Guid.Empty) == null, "empty identity cannot select an anonymous record");
    }

    private static void BossDamageChecks()
    {
        EtgMultiplayerPlugin p = Reset();
        HealthHaver boss = new HealthHaver { IsBoss = true };
        Hit(boss, 0, 100f, false);
        PlayerRunStats stats = p.GetRunStats(0);
        Check(stats.rooms[0].bossDamage == 10d && stats.rooms[0].bosses == 0,
            "boss subtotal includes nonlethal damage without a kill");
        boss.IsBoss = false;
        Hit(boss, 0, 95f, false);
        Check(stats.rooms[0].damage == 15d && stats.rooms[0].bossDamage == 10d,
            "boss subtotal excludes ordinary enemies in the same room");
        SettlementViewRow row = new SettlementViewRow();
        p.BuildCardStats(row, stats, 0);
        Check(row.bossDamage == "10.0" && row.bossKills == "0" && row.statValues[2] == "10.0",
            "card includes boss damage for a participant with no boss kill");
        byte[] bytes = new byte[StatsRecordSize];
        p.WriteRunStatsRecord(bytes, 0, 0, stats);
        PlayerRunStats remote = ReadRunStatsRecord(bytes, 0), copy = CloneRunStats(remote);
        Check(remote.rooms[0].bossDamage == 10d && copy.rooms[0].bossDamage == 10d,
            "boss subtotal survives wire and clone");
        remote.rooms[0].bossDamage = 2d;
        Check(copy.rooms[0].bossDamage == 10d, "clone owns independent boss subtotal");
        p.BuildCardStats(row, copy, 0);
        Check(row.bossDamage == "10.0", "decoded frozen card keeps the authoritative boss subtotal");
        boss.IsBoss = true;
        Hit(boss, 1, 94f, false);
        Check(p.GetRunStats(1).rooms[0].bossDamage == 4d && stats.rooms[0].bossDamage == 10d,
            "two participants retain separate boss subtotals");
        Hit(boss, -1, 93f, false);
        Check(p.runStats.Count == 2 && p.worldUnknownDamage == 3d,
            "unknown boss hit is not awarded to a participant");
        Hit(boss, 0, 90f, false);
        p.settlementFinalized = true;
        Hit(boss, 0, 100f, false);
        Check(stats.rooms[0].bossDamage == 10d, "zero and frozen hits preserve boss subtotal");

        for (int count = 0; count <= 16; count++)
        {
            stats = new PlayerRunStats { participantId = Guid.NewGuid(), character = 2, slot = 1 };
            stats.cardItems.Add(338);
            stats.cardItemsText = "338";
            stats.cardResources = "hp=8";
            double expectedDamage = 0d, expectedBoss = 0d;
            for (int i = 0; i < count; i++)
            {
                stats.rooms.Add(new RoomLedgerShare {
                    room = "mixed-" + i, damage = 10d + i, bossDamage = i, kills = 2, bosses = i % 2
                });
                expectedDamage += 10d + i;
                expectedBoss += i;
            }
            bytes = new byte[StatsRecordSize * 4 + 16];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = 0xA5;
            for (int slot = 0; slot < 4; slot++) p.WriteRunStatsRecord(bytes, 8 + slot * StatsRecordSize, slot, stats);
            Check(bytes[0] == 0xA5 && bytes[7] == 0xA5 && bytes[bytes.Length - 1] == 0xA5,
                "four records respect boundary canaries");
            for (int slot = 0; slot < 4; slot++)
            {
                remote = ReadRunStatsRecord(bytes, 8 + slot * StatsRecordSize);
                Check(remote != null && remote.slot == slot && remote.participantId == stats.participantId
                    && remote.cardItems[0] == 338 && remote.cardItemsText == "338" && remote.cardResources == "hp=8",
                    "room shares do not corrupt identity or card data");
                double damage = 0d, bossDamage = 0d;
                int kills = 0, bosses = 0;
                foreach (RoomLedgerShare share in remote.rooms)
                {
                    damage += share.damage; bossDamage += share.bossDamage;
                    kills += share.kills; bosses += share.bosses;
                }
                Check(damage == expectedDamage && bossDamage == expectedBoss
                    && kills == 2 * count && bosses == count / 2,
                    "all room and boss subtotals survive overflow");
                Check(remote.rooms.Count == Math.Min(count, StatsMaxShares),
                    "all four slots used without an unnecessary aggregate");
            }
        }
        stats.rooms.Insert(1, null);
        try
        {
            p.WriteRunStatsRecord(bytes, 0, 0, stats);
            Check(ReadRunStatsRecord(bytes, 0).rooms.Count == StatsMaxShares,
                "null room does not alter fixed capacity");
        }
        catch (Exception) { throw new Exception("FAIL null room does not alter fixed capacity"); }

        stats = new PlayerRunStats();
        stats.rooms.Add(new RoomLedgerShare { room = "malformed", damage = 10d, bossDamage = 5d });
        bytes = new byte[StatsRecordSize];
        p.WriteRunStatsRecord(bytes, 0, 0, stats);
        foreach (float invalid in new float[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity, 11f })
        {
            byte[] changed = (byte[])bytes.Clone();
            Array.Copy(BitConverter.GetBytes(invalid), 0, changed, StatsSharesOffset + 20, 4);
            Check(ReadRunStatsRecord(changed, 0) == null, "invalid boss subtotal rejects the record");
        }
        bytes = new byte[StatsRecordSize];
        Array.Copy(BitConverter.GetBytes(1f), 0, bytes, StatsSharesOffset + 20, 4);
        Check(ReadRunStatsRecord(bytes, 0) == null, "empty share cannot hide a boss subtotal");
        Check(ReadRunStatsRecord(null, 0) == null && ReadRunStatsRecord(new byte[StatsRecordSize - 1], 0) == null,
            "truncated records remain rejected");
        stats.participantId = new Guid("00000000-0000-0000-0000-000000000001");
        stats.damageDealt = 10d;
        Hashtable frozen = new Hashtable { { 1, stats }, { 0, new PlayerRunStats() }, { 2, null } };
        string[] evidence = FullRunSettlementRows(frozen);
        Check(evidence.Length == 2 && evidence[1] == "1\t00000000000000000000000000000001\t10\t10\t5\t0\t0\t0\t0\t0\t0",
            "frozen evidence excludes unused slots and keeps separate boss subtotal");
        frozen[0] = CloneRunStats(stats);
        evidence = FullRunSettlementRows(frozen);
        Check(evidence.Length == 3 && evidence[1].StartsWith("0\t") && evidence[2].StartsWith("1\t")
            && stats.rooms[0].bossDamage == 5d, "frozen evidence is deterministic and observational");
        bool rejected = false;
        try { FullRunSettlementRows(null); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "unknown frozen registry is not empty evidence");
    }
}
