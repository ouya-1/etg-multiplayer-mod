using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 25f; }
    public static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public float sqrMagnitude { get { return x * x + y * y; } }
    }
}

namespace EtgMultiplayer
{
    internal enum CoopRevivalKind { Ordinary, HeroSacrifice, Chest, ChestImmediate, Boss }
    internal static class Exploder
    {
        internal static void DoRadialKnockback(Vector2 position, float force, float radius)
        { throw new InvalidOperationException("Revival is outside this fixture."); }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
#if VITALS_STOCK
        private static readonly CompatPickupWireMap pickupWireMap = InstallEquipment();
        private static CompatPickupWireMap InstallEquipment()
        {
            foreach (int id in new[] { 15, 24, 99, 100 }) PickupObjectDatabase.Items.Add(id, new Gun { PickupObjectId = id });
            return InstalledPickupFixture.Build(new List<PickupObject>(PickupObjectDatabase.Items.Values).ToArray());
        }
#endif
        private const uint Magic = 0x4554474D;
        private const byte LifePhaseAlive = 0, LifeReasonRecovered = 7;
        private bool IsClient, settlementFinalized;
        private int heroSacrificeSlot = -1, hostFloorCounter = 1;
        private int vitalsReportPage, observations;
        private float coopLifeSendTimer, statsTimer = 5f, vitalsBroadcastTimer = 5f;
        private uint statsRevision, vitalsRevision;
        private long curseRevision, meterUpdates;
        private Vector2 localDownAnchor;
        private float localGhostSpeed;
        private PlayerVitals localVitals = new PlayerVitals();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly Dictionary<int, VitalsEquipmentWire.Assembly> vitalsEquipment =
            new Dictionary<int, VitalsEquipmentWire.Assembly>();
        private readonly Dictionary<int, byte> curseBySlot = new Dictionary<int, byte>();
        private static readonly List<int> curseSlotsScratch = new List<int>();
        private readonly MeterTable meterTable = new MeterTable(MaxPeers);
        private readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        private readonly CoopLife life = new CoopLife();

        private sealed class PlayerRunStats
        {
            internal double damageTaken;
            internal int deaths;
            internal uint revision, equipmentRevision;
            internal string cardItemsText = "";
            internal readonly List<int> cardItems = new List<int>();
        }
        private sealed class CoopLife
        {
            internal int deaths;
            internal byte phase;
            internal CoopRevivalKind revival;
        }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private string SelfEquipText() { return localVitals.equipText; }
        private bool CoopSlotConnected(int slot) { return slot >= 0 && slot <= MaxPeers; }
        private PlayerRunStats GetRunStats(int slot)
        {
            PlayerRunStats stats;
            if (!runStats.TryGetValue(slot, out stats)) runStats[slot] = stats = new PlayerRunStats();
            return stats;
        }
        private void RecordPersonalSlotEquipmentText(int slot, string text) { }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { observations++; }
        private CoopLife GetCoopLife(int slot) { return life; }
        private bool TryCoopPosition(int slot, out Vector2 position)
        { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void CommitCoopRevival(int slot, int deaths, int source, int floor, CoopRevivalKind kind)
        { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void ApplyHeroSacrificePause() { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void BroadcastCoopLife() { throw new InvalidOperationException("Revival is outside this fixture."); }
        private bool LifeIsDown(byte phase) { throw new InvalidOperationException("Revival is outside this fixture."); }
        private void SetLifePhase(CoopLife value, byte phase, byte reason)
        { throw new InvalidOperationException("Revival is outside this fixture."); }

        __PRODUCT_MEMBERS__

        private static int assertions, failures;
        private static void Check(bool condition, string name)
        {
            assertions++;
            if (!condition) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static PlayerVitals Report(uint sequence, byte curse, byte meters)
        {
            return new PlayerVitals {
                sequence = sequence, health = 3f, maximum = 3f, curse = curse, statusBits = meters,
                damageTaken = 1d, armorLost = 1d, deaths = 1,
                hitboxSize = new Vector2(1f, 1f), lastPacket = 25f, equipText = "99"
            };
        }
        private static byte[] Packet(int slot, PlayerVitals report)
        {
            EtgMultiplayerPlugin sender = new EtgMultiplayerPlugin { localVitals = report };
            return sender.BuildVitalsReportPacket(slot);
        }
        private static void Receive(EtgMultiplayerPlugin receiver, int slot, PlayerVitals report)
        {
            receiver.AcceptVitalsReport(slot, Packet(slot, report));
        }
        private static EtgMultiplayerPlugin Setup(uint sequence)
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Receive(plugin, 0, Report(4, 2, MeterWire.Rage));
            Receive(plugin, 1, Report(sequence, 10, MeterWire.Fire));
            return plugin;
        }
        private static void ReorderedReports(uint current, uint stale, string name)
        {
            EtgMultiplayerPlugin plugin = Setup(current);
            PlayerVitals accepted = plugin.playerVitals[1];
            PlayerRunStats stats = plugin.runStats[1];
            long curseVersion = plugin.curseRevision, metersVersion = plugin.meterUpdates;
            uint statsVersion = plugin.statsRevision, vitalsVersion = plugin.vitalsRevision;
            int observationsBefore = plugin.observations;
            Receive(plugin, 1, Report(stale, 0, 0));
            Check(plugin.curseBySlot[1] == 10 && plugin.AverageCurse() == 6,
                name + "-stale-report-preserves-curse-and-average");
            Check(plugin.meterTable.BitsFor(1) == MeterWire.Fire,
                name + "-stale-report-preserves-fire");
            Check(plugin.curseRevision == curseVersion && plugin.meterUpdates == metersVersion,
                name + "-rejected-report-does-not-change-status-revisions");
            Check(ReferenceEquals(plugin.playerVitals[1], accepted) && stats.damageTaken == 1d && stats.deaths == 1
                && plugin.statsRevision == statsVersion && plugin.vitalsRevision == vitalsVersion
                && plugin.observations == observationsBefore,
                name + "-stale-report-preserves-life-and-accounting");
            Check(plugin.curseBySlot[0] == 2 && plugin.meterTable.BitsFor(0) == MeterWire.Rage,
                name + "-other-slot-preserved");
            Receive(plugin, 1, Report(current, 10, MeterWire.Fire));
            Check(plugin.curseRevision == curseVersion && plugin.meterUpdates == metersVersion
                && plugin.statsRevision == statsVersion && plugin.vitalsRevision == vitalsVersion,
                name + "-current-heartbeat-is-idempotent");
        }
        private static void RejectedLifeReports()
        {
            Action<PlayerVitals>[] conflicts = {
                report => report.flags = 1,
                report => report.health = 2f,
                report => report.maximum = 4f,
                report => report.armor = 1f,
                report => report.damageTaken = 2d,
                report => report.armorLost = 2d,
                report => report.deaths = 2,
                report => report.hitboxOffset = new Vector2(0.5f, 0f),
                report => report.hitboxSize = new Vector2(2f, 1f)
            };
            for (int index = 0; index < conflicts.Length; index++)
            {
                EtgMultiplayerPlugin plugin = Setup(5);
                PlayerVitals report = Report(5, 0, 0);
                conflicts[index](report);
                Receive(plugin, 1, report);
                Check(plugin.curseBySlot[1] == 10 && plugin.meterTable.BitsFor(1) == MeterWire.Fire,
                    "contradictory-heartbeat-" + index + "-preserves-status");
                Check(plugin.playerVitals[1].sequence == 5 && plugin.runStats[1].damageTaken == 1d,
                    "contradictory-heartbeat-" + index + "-preserves-life");
            }
            Action<PlayerVitals>[] rollbacks = {
                report => report.damageTaken = 0d,
                report => report.armorLost = 0d,
                report => report.deaths = 0
            };
            for (int index = 0; index < rollbacks.Length; index++)
            {
                EtgMultiplayerPlugin plugin = Setup(5);
                PlayerVitals report = Report(6, 0, 0);
                rollbacks[index](report);
                Receive(plugin, 1, report);
                Check(plugin.curseBySlot[1] == 10 && plugin.meterTable.BitsFor(1) == MeterWire.Fire
                    && plugin.playerVitals[1].sequence == 5,
                    "newer-counter-rollback-" + index + "-preserves-status-and-life");
            }
        }
        private static void AcceptedReports()
        {
            EtgMultiplayerPlugin plugin = Setup(5);
            Check(plugin.AverageCurse() == 6 && plugin.meterTable.BitsFor(1) == MeterWire.Fire,
                "first-report-publishes-real-status-tables");
            PlayerVitals accepted = plugin.playerVitals[1];
            uint statsVersion = plugin.statsRevision, vitalsVersion = plugin.vitalsRevision;
            Receive(plugin, 1, Report(5, 8, MeterWire.Poison));
            Check(plugin.curseBySlot[1] == 8 && plugin.meterTable.BitsFor(1) == MeterWire.Poison
                && plugin.AverageCurse() == 5,
                "valid-same-sequence-status-heartbeat-remains-supported");
            Check(ReferenceEquals(accepted, plugin.playerVitals[1]) && plugin.statsRevision == statsVersion
                && plugin.vitalsRevision == vitalsVersion && plugin.runStats[1].damageTaken == 1d,
                "valid-heartbeat-does-not-create-life-or-accounting-event");
            PlayerVitals newer = Report(6, 0, 0);
            newer.health = 2f;
            newer.damageTaken = 2d;
            Receive(plugin, 1, newer);
            Check(plugin.curseBySlot[1] == 0 && plugin.meterTable.BitsFor(1) == 0
                && plugin.AverageCurse() == 1 && plugin.playerVitals[1].sequence == 6,
                "newer-report-clears-status-and-updates-average");
            Check(plugin.runStats[1].damageTaken == 2d && plugin.runStats[1].deaths == 1
                && plugin.statsRevision == statsVersion + 1 && plugin.vitalsRevision == vitalsVersion + 1,
                "newer-report-retains-single-accounting-update");
            Receive(plugin, 1, newer);
            Check(plugin.runStats[1].damageTaken == 2d && plugin.statsRevision == statsVersion + 1,
                "duplicate-newer-report-does-not-double-account");
            plugin = Setup(uint.MaxValue);
            Receive(plugin, 1, Report(1, 0, 0));
            Check(plugin.playerVitals[1].sequence == 1 && plugin.curseBySlot[1] == 0
                && plugin.meterTable.BitsFor(1) == 0,
                "newer-report-across-wrap-is-accepted");
        }
        private static void EquipmentHeartbeat()
        {
            EtgMultiplayerPlugin plugin = Setup(5);
            PlayerVitals accepted = plugin.playerVitals[1];
            uint statsVersion = plugin.statsRevision, vitalsVersion = plugin.vitalsRevision;
            PlayerVitals heartbeat = Report(5, 10, MeterWire.Fire);
            heartbeat.equipText = "15,24,15,100";
            heartbeat.equipmentRevision = 2;
            Receive(plugin, 1, heartbeat);
            PlayerRunStats stats = plugin.runStats[1];
            Check(ReferenceEquals(accepted, plugin.playerVitals[1]) && accepted.equipText == heartbeat.equipText
                && stats.cardItemsText == heartbeat.equipText && stats.cardItems.Count == 3
                && stats.cardItems[0] == 15 && stats.cardItems[1] == 24 && stats.cardItems[2] == 100,
                "same-sequence-equipment-heartbeat-retains-real-card-parsing");
            Check(plugin.statsRevision == statsVersion + 1 && plugin.vitalsRevision == vitalsVersion + 1
                && stats.damageTaken == 1d && stats.deaths == 1 && plugin.curseBySlot[1] == 10
                && plugin.meterTable.BitsFor(1) == MeterWire.Fire,
                "same-sequence-equipment-update-revises-without-changing-life-or-status");
            Receive(plugin, 1, heartbeat);
            Check(plugin.statsRevision == statsVersion + 1 && plugin.vitalsRevision == vitalsVersion + 1,
                "duplicate-equipment-heartbeat-does-not-revise-again");
        }
        public static void Run()
        {
            ReorderedReports(5, 4, "ordinary");
            ReorderedReports(1, uint.MaxValue, "wrap");
            RejectedLifeReports();
            AcceptedReports();
            EquipmentHeartbeat();
            Console.WriteLine("Review7VitalsOrdering assertions=" + assertions + " failures=" + failures);
            if (failures != 0) throw new InvalidOperationException("Vitals status ordering regression failed.");
        }
    }
}
