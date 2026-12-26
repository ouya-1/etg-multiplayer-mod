using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace UnityEngine
{
    static class Time { public static float unscaledTime; }
    static class Random { public static float value; }
    static class Mathf
    {
        public static float Round(float value) { return (float)Math.Round(value); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
        public static float Floor(float value) { return (float)Math.Floor(value); }
        public static int Clamp(int value, int low, int high) { return Math.Max(low, Math.Min(high, value)); }
    }
    struct Vector2
    {
        public float x, y;
        public Vector2(float left, float top) { x = left; y = top; }
        public float sqrMagnitude { get { return x*x + y*y; } }
        public static Vector2 operator -(Vector2 start, Vector2 end) { return new Vector2(start.x-end.x, start.y-end.y); }
        public static bool operator ==(Vector2 first, Vector2 second) { return first.Equals(second); }
        public static bool operator !=(Vector2 first, Vector2 second) { return !first.Equals(second); }
    }
}

namespace EtgMultiplayer
{
    static class WireProtocol { public const byte Revision = 255; }
    class CompatPickupWireMap {}
    static class CompatEquipmentRefs
    {
        public static string MapText(CompatPickupWireMap map, string text, bool outbound)
        { if (!string.IsNullOrEmpty(text)) throw new NotSupportedException(); return text; }
    }
    public class PlayerStats
    {
        public enum StatType { Coolness = 4, Curse = 14 }
        public float curse;
        public float GetStatValue(StatType stat) { return stat == StatType.Curse ? curse : 2.5f; }
        public static int GetTotalCurse() { return (int)Math.Floor(GameManager.Instance.PrimaryPlayer.stats.curse); }
    }
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public bool Calls(MethodInfo target) { return opcode == OpCodes.Callvirt && Equals(target, operand); }
    }
    static class AccessTools
    {
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name); }
    }
    class HealthHaver
    {
        public float Armor;
        public bool IsDead;
        public float GetCurrentHealth() { return IsDead ? 0 : 3; }
        public float GetMaxHealth() { return 3; }
    }
    class PixelCollider { public Vector2 UnitCenter, UnitDimensions = new Vector2(1, 1); }
    enum CustomSynergyType { MINOR_BLANKABLES }
    class PlayerController
    {
        public HealthHaver healthHaver = new HealthHaver();
        public PlayerStats stats = new PlayerStats();
        public bool IsGhost, IsFalling;
        public object CurrentRoom = new object();
        public PlayerController specRigidbody { get { return this; } }
        public PlayerController transform { get { return this; } }
        public Vector2 position;
        public PixelCollider HitboxPixelCollider = new PixelCollider();
        public int CountActiveBonusSynergies(CustomSynergyType type) { return 2; }
    }
    class GameManager
    {
        public static GameManager Instance;
        public bool IsLoadingLevel, IsFoyer;
        public PlayerController PrimaryPlayer = new PlayerController();
    }
    public class DungeonPrerequisite { public bool CheckConditionsFulfilled() { throw new NotSupportedException(); } }
    class MimicToothNecklaceItem {}
    static class PassiveItem
    {
        public static HashSet<Type> active = new HashSet<Type>();
        public static bool IsFlagSetAtAll(Type item) { return active.Contains(item); }
    }
    public class SharedDungeonSettings
    {
        public List<DungeonPrerequisite> MimicPrerequisites = new List<DungeonPrerequisite>();
        public float MimicChance = 0.1f, MimicChancePerCurseLevel = 0.01f;
    }
    public partial class EtgMultiplayerPlugin
    {
        const uint Magic = 0x4D475445;
        const int MaxPeers = 3, manualPeer = 8, PeerTimeout = 8, heroSacrificeSlot = -1, hostFloorCounter = 1;
        static EtgMultiplayerPlugin Instance;
        static int mimicRolls, mimicRollsAveraged, mimicDecisionsPedestal, mimicDecisionsChest;
        string lastRoll;
        void LogBoth(string message) { lastRoll = message; }
        bool sessionStarted = true, hosting, ClientRecoveryBlocked, pendingStartSeen, localDowned,
            localHeroEligible, localHeroFinished, settlementFinalized;
        bool IsClient { get { return !hosting; } }
        int mySlot;
        float followLoadTimer = -1, localGhostSpeed;
        Vector2 localDownAnchor;
        class Peer { public int assignedSlot; public float lastRx; public bool recoveryRequired; }
        Dictionary<int,Peer> peers = new Dictionary<int,Peer>(), remotePlayers = new Dictionary<int,Peer>();
        CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        MeterTable meters = new MeterTable(MaxPeers);
        void NotePlayerMeters(int slot, byte bits) { meters.Set(slot, bits); }
        static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        static float ComputeLocalGhostSpeed(PlayerController player) { throw new NotSupportedException(); }
        static float ResolveValidGhostSpeed(float speed, PlayerController player) { throw new NotSupportedException(); }
        byte CollectLocalMeterBits() { return MeterWire.Fire; }
        void TickCrestOfferings(float dt) { clock += dt; }
        float clock;
        void TickProjectileContactRetries() { retries++; }
        int retries;
        void PruneClientReflectionReports(float now, bool force) { lastPrune = now; }
        float lastPrune;
        void TickPlayerStats(float dt) { statsTable.ticks++; }
        string SelfEquipText(out bool finite) { finite = true; return ""; }
        class Stats
        {
            public int ticks;
            public float[] ValuesFor(int slot) { return slot == 1 ? new float[] { 0, 0, 0, 0, 1.25f } : null; }
        }
        Stats statsTable = new Stats();
        class Progress
        {
            public int changes;
            public bool dirty;
            public void RecordStatsChange() { changes++; }
            public void RequestBroadcast() { dirty = true; }
            public void MarkStatsBroadcastDirty() { dirty = true; }
            public byte ApplyLocalVitals(byte flags) { return flags; }
        }
        Progress combatProgress = new Progress(), coopLifeReplication = new Progress(), teamCloneWaitSlot = new Progress();
        class PlayerRunStats { public string cardItemsText; public int revision, deaths; public double damageTaken; }
        readonly PlayerRunStats[] runs = { new PlayerRunStats(), new PlayerRunStats() };
        PlayerRunStats GetRunStats(int slot) { return runs[slot]; }
        void ApplyCardItemsText(PlayerRunStats stats, string text) { stats.cardItemsText = text; }
        void RecordPersonalSlotEquipmentText(int slot, string text) { runs[slot].cardItemsText = text; }
        enum CoopRevivalKind { Ordinary, HeroSacrifice, Chest, ChestImmediate, Boss }
        class CoopLife { public int deaths, phase; public CoopRevivalKind revival; }
        const int LifePhaseAlive = 1, LifeReasonRecovered = 2;
        CoopLife[] lives = { new CoopLife(), new CoopLife() };
        CoopLife GetCoopLife(int slot) { return lives[slot]; }
        bool CoopPastDuelActive() { return false; }
        void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { lives[slot].deaths = deaths; }
        bool TryCoopPosition(int slot, out Vector2 position) { throw new NotSupportedException(); }
        static class Exploder { public static void DoRadialKnockback(Vector2 pos, float force, float radius) { throw new NotSupportedException(); } }
        void CommitCoopRevival(int slot, int deaths, int owner, int floor, CoopRevivalKind kind) { throw new NotSupportedException(); }
        void ApplyHeroSacrificePause() { throw new NotSupportedException(); }
        void BroadcastCoopLife() { throw new NotSupportedException(); }
        bool LifeIsDown(int phase) { return phase != LifePhaseAlive; }
        void SetLifePhase(CoopLife life, int phase, int reason) { life.phase = phase; }
        byte[] sent;
        void SendWorldPacket(byte[] packet, int destination)
        {
            if (destination != manualPeer || !IsClient) throw new Exception("bad destination");
            sent = packet;
        }
        void BroadcastPlayerVitals() { broadcasts++; }
        int broadcasts;
        readonly GameManager game = new GameManager();
        PlayerStats primary { get { return game.PrimaryPlayer.stats; } }
        void Tick(float curse)
        {
            GameManager.Instance = game;
            Instance = this;
            primary.curse = curse;
            sent = null;
            TickPlayerVitals(0.01f);
        }
        void Receive(byte[] packet)
        {
            Instance = this; GameManager.Instance = game;
            if (packet[4] == MsgVitalsReport && PlayerPacketRules.IsCompleteVitals0x34Packet(packet.Length, VitalsRecordSize))
                AcceptVitalsReport(peers[1].assignedSlot, packet);
        }
        static float RewardStat(PlayerStats stats, PlayerStats.StatType stat)
        {
            var code = new[] {
                new CodeInstruction { opcode = stat == PlayerStats.StatType.Curse ? OpCodes.Ldc_I4_S : OpCodes.Ldc_I4_4, operand = (sbyte)stat },
                new CodeInstruction { opcode = OpCodes.Callvirt, operand = typeof(PlayerStats).GetMethod("GetStatValue") }
            };
            CodeInstruction call = RoomRewardCoolnessTranspiler(code).Last();
            if (call.opcode != OpCodes.Call) throw new Exception("room reward not intercepted");
            return ((Func<PlayerStats,PlayerStats.StatType,float>)Delegate.CreateDelegate(typeof(Func<PlayerStats,PlayerStats.StatType,float>),
                (MethodInfo)call.operand))(stats, stat);
        }
        static int failures;
        static void Check(bool condition, string label)
        {
            if (!condition) { failures++; Console.WriteLine("FAIL " + label); }
        }
        static bool Near(float first, float second) { return Math.Abs(first - second) < 0.000001f; }
        static float Contribution(float local, float remote)
        {
            var client = new EtgMultiplayerPlugin { mySlot = 1 };
            var host = new EtgMultiplayerPlugin { hosting = true };
            host.peers[1] = new Peer { assignedSlot = 1 };
            Time.unscaledTime = 1;
            client.game.IsLoadingLevel = true;
            client.Tick(remote);
            Check(client.sent == null, "loading gate");
            client.game.IsLoadingLevel = false;
            client.Tick(remote);
            byte[] report = client.sent;
            Check(report.Length == 128 && report[7] == 1 && BitConverter.ToSingle(report, 20 + VitalsRecordSize) == remote,
                "signed 0x34 tail and finite ammo flag");
            host.Tick(local);
            host.Receive(report.Take(124).ToArray());
            host.Receive(report.Take(report.Length-1).ToArray());
            Check(!host.playerVitals.ContainsKey(1), "legacy and truncated report");
            foreach (float invalid in new[] { float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            {
                byte[] damaged = (byte[])report.Clone();
                ProjectileWire.WriteSingle(damaged, 20 + VitalsRecordSize, invalid);
                host.Receive(damaged);
                Check(!host.playerVitals.ContainsKey(1) && !host.curseBySlot.ContainsKey(1) && !host.vitalsEquipment.ContainsKey(1),
                    "nonfinite report rejected before assembly");
            }
            host.Receive(report); host.Receive(report);
            PlayerVitals accepted = host.playerVitals[1];
            int integer = Mathf.Clamp((int)Math.Floor(remote), 0, 255);
            int expectedAverage = (int)Math.Round((integer + Mathf.Clamp((int)Math.Floor(local), 0, 255)) / 2f);
            Check(accepted.curse == integer && host.curseBySlot[1] == integer && host.AverageCurse() == expectedAverage,
                "integer consumers " + remote);
            Check(accepted.hasFiniteAmmoGun && accepted.minorBlankCount == 2 && accepted.statusBits == MeterWire.Fire,
                "ammo, synergy and meter isolation");
            bool mimic = false;
            UnityEngine.Random.value = 0.101f;
            Check(!MimicChanceAverageCursePrefix(new SharedDungeonSettings(), -1, ref mimic) && mimic == (expectedAverage > 0),
                "mimic integer roll " + remote);
            float value = RewardStat(host.primary, PlayerStats.StatType.Curse);
            Check(Near(RewardStat(host.primary, PlayerStats.StatType.Coolness), 3.75f), "coolness independent");
            host.peers[1].recoveryRequired = true;
            Check(Near(RewardStat(host.primary, PlayerStats.StatType.Curse), local), "recovering peer ignored");
            return value;
        }
        public static int Main()
        {
            foreach (float raw in new[] { -1f, -0.25f, -0.004f, 0f, 0.01f, 1.25f, 9.99f, 1.004f, 1.999f, 255f, 255.75f, 256.5f })
            {
                float onHost = Contribution(raw, 0), onClient = Contribution(0, raw);
                Console.WriteLine("raw={0} host={1} client={2} normalDelta={3:F6} evilDelta={4:F6}", raw, onHost, onClient,
                    (onClient-onHost)/100f, (onHost-onClient)/50f);
                Check(Near(onHost, raw) && Near(onClient, raw), "signed room contribution " + raw);
                foreach (float factor in new[] { -1f, 2f })
                    Check(Near(0.2f + factor * onHost / 100f, 0.2f + factor * onClient / 100f), "threshold factor " + factor + " raw " + raw);
            }
            var sender = new EtgMultiplayerPlugin { mySlot = 1 };
            var receiver = new EtgMultiplayerPlugin { hosting = true };
            receiver.peers[1] = new Peer { assignedSlot = 1 };
            sender.Tick(0); byte[] zero = sender.sent;
            receiver.Tick(0); receiver.Receive(zero);
            sender.Tick(-1);
            Check(sender.sent != null, "zero to negative triggers report without waiting for heartbeat");
            if (sender.sent != null) receiver.Receive(sender.sent);
            receiver.Receive(zero);
            Check(Near(RewardStat(receiver.primary, PlayerStats.StatType.Curse), -1f), "old zero must not replace new negative");
            byte[] heartbeat = (byte[])sender.sent.Clone();
            ProjectileWire.WriteSingle(heartbeat, 20 + VitalsRecordSize, -1.125f);
            heartbeat[7] = 0;
            receiver.Receive(heartbeat);
            Check(Near(RewardStat(receiver.primary, PlayerStats.StatType.Curse), -1.125f)
                && !receiver.playerVitals[1].hasFiniteAmmoGun && receiver.curseBySlot[1] == 0, "same sequence heartbeat");
            sender.Tick(1.001f); receiver.Receive(sender.sent);
            sender.Tick(1.002f); receiver.Receive(sender.sent);
            Check(RewardStat(receiver.primary, PlayerStats.StatType.Curse) == 1.002f && receiver.curseBySlot[1] == 1,
                "sub-hundredth change triggers a fresh sequence");
            Console.WriteLine("Room reward failures=" + failures);
            return failures;
        }
    }
}
