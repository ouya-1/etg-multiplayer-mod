using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 25f; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
    }
}

public static class Exploder
{
    public static void DoRadialKnockback(Vector2 position, float force, float radius)
    { throw new InvalidOperationException("Revival is outside this fixture."); }
}

namespace EtgMultiplayer
{
    internal enum CoopRevivalKind { Ordinary, HeroSacrifice, Chest, ChestImmediate, Boss }
    public partial class EtgMultiplayerPlugin
    {
        public class PlayerVitals
        {
            public byte flags, curse, statusBits;
            public uint sequence = 4;
            public float health = 3f, maximum = 3f, armor, lastPacket = 20f;
            public double damageTaken, armorLost;
            public int deaths;
            public Vector2 hitboxOffset, hitboxSize = new Vector2(1f, 1f);
            public string equipText = "";
            public uint equipmentRevision;
            public bool equipmentComplete;
        }
        public class PlayerRunStats
        {
            public double damageTaken;
            public int deaths;
            public uint revision;
            public uint equipmentRevision;
            public string cardItemsText = "";
            public readonly List<int> cardItems = new List<int>();
        }
        private class CoopLife
        {
            public int deaths;
            public byte phase;
            public CoopRevivalKind revival;
        }
        private const int MaxPeers = 3;
        private const byte LifePhaseAlive = 0, LifeReasonRecovered = 7;
        private int heroSacrificeSlot = -1, hostFloorCounter = 1;
        private float coopLifeSendTimer;
        private readonly CoopLife life = new CoopLife();
        public bool settlementFinalized;
        public readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        public readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        public uint statsRevision, vitalsRevision;
        public float statsTimer = 5f, vitalsBroadcastTimer = 5f;
        public int observations;
        public byte curse, meters;
        private void NotePlayerCurse(int slot, byte value) { curse = value; }
        private void NotePlayerMeters(int slot, byte value) { meters = value; }
        private PlayerRunStats GetRunStats(int slot) { return runStats[slot]; }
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
        public void Accept(int slot, PlayerVitals value) { AcceptPlayerVitals(slot, value); }
    }
}

public static class VitalsEquipmentTests
{
    private static int checks;
    private static void Check(bool condition, string label)
    {
        if (!condition) throw new Exception(label);
        checks++;
    }
    private static EtgMultiplayer.EtgMultiplayerPlugin Setup()
    {
        var mod = new EtgMultiplayer.EtgMultiplayerPlugin();
        mod.playerVitals[1] = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals();
        mod.runStats[0] = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerRunStats();
        mod.runStats[1] = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerRunStats { cardItemsText = "99" };
        mod.runStats[1].cardItems.Add(99);
        return mod;
    }
    public static int Main()
    {
        try
        {
            var mod = Setup();
            var original = mod.playerVitals[1];
            var stats = mod.runStats[1];
            var heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals {
                lastPacket = 25f, equipText = "15,24,15,0,-1,bad,100", curse = 2, statusBits = 3
            };
            mod.Accept(1, heartbeat);
            Check(stats.cardItemsText == heartbeat.equipText && stats.cardItems.SequenceEqual(new[] { 15, 24, 100 }),
                "same-sequence equipment updates parsed card items");
            Check(stats.revision == 1 && mod.statsRevision == 1 && mod.vitalsRevision == 1
                && mod.statsTimer == 0f && mod.vitalsBroadcastTimer == 0f,
                "equipment change revises slot and global state and schedules sends");
            Check(ReferenceEquals(original, mod.playerVitals[1]) && original.lastPacket == 25f
                && original.equipText == heartbeat.equipText && original.health == 3f
                && stats.damageTaken == 0d && stats.deaths == 0 && mod.observations == 0
                && mod.curse == 2 && mod.meters == 3 && mod.runStats[0].cardItems.Count == 0,
                "equipment heartbeat preserves life state, counters and other slots");
            mod.statsTimer = 4f;
            mod.vitalsBroadcastTimer = 3f;
            mod.Accept(1, heartbeat);
            Check(stats.revision == 1 && mod.statsRevision == 1 && mod.vitalsRevision == 1
                && mod.statsTimer == 4f && mod.vitalsBroadcastTimer == 3f
                && stats.cardItems.SequenceEqual(new[] { 15, 24, 100 })
                && stats.damageTaken == 0d && stats.deaths == 0 && mod.observations == 0,
                "duplicate heartbeat does not revise, reschedule or accumulate stats");
            mod.Accept(1, new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { lastPacket = 25f });
            Check(stats.cardItems.SequenceEqual(new[] { 15, 24, 100 }) && stats.revision == 1
                && mod.statsRevision == 1 && mod.vitalsRevision == 1
                && mod.statsTimer == 4f && mod.vitalsBroadcastTimer == 3f,
                "empty equipment heartbeat preserves existing card and cadence");
            var changes = new Action<EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals>[] {
                value => value.sequence--, value => value.flags = 1, value => value.health = 2f,
                value => value.maximum = 4f, value => value.armor = 1f, value => value.damageTaken = 1d,
                value => value.armorLost = 1d, value => value.deaths = 1,
                value => value.hitboxOffset = new Vector2(.1f, 0f), value => value.hitboxSize = new Vector2(2f, 1f),
                value => value.lastPacket = 19f, value => value.lastPacket = 26f,
                value => value.lastPacket = float.NaN
            };
            foreach (var change in changes)
            {
                mod = Setup();
                heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { lastPacket = 25f, equipText = "15,24" };
                change(heartbeat);
                mod.Accept(1, heartbeat);
                Check(mod.playerVitals[1].lastPacket == 20f && mod.runStats[1].cardItems.SequenceEqual(new[] { 99 })
                    && mod.statsRevision == 0 && mod.vitalsRevision == 0 && mod.runStats[1].revision == 0
                    && mod.observations == 0 && mod.statsTimer == 5f && mod.vitalsBroadcastTimer == 5f,
                    "contradictory, stale or invalid heartbeat cannot update equipment or life");
            }
            mod = Setup();
            heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals {
                sequence = 5, lastPacket = 25f, health = 2f, damageTaken = 1d, deaths = 1, equipText = "24,100"
            };
            mod.Accept(1, heartbeat);
            Check(ReferenceEquals(mod.playerVitals[1], heartbeat) && mod.runStats[1].damageTaken == 1d
                && mod.runStats[1].deaths == 1 && mod.runStats[1].cardItems.SequenceEqual(new[] { 24, 100 })
                && mod.runStats[1].revision == 1 && mod.statsRevision == 1 && mod.vitalsRevision == 1
                && mod.statsTimer == 0f && mod.vitalsBroadcastTimer == 0f && mod.observations == 1,
                "new sequence still accepts life, equipment and accumulated stats once");
            mod.Accept(1, heartbeat);
            Check(mod.runStats[1].damageTaken == 1d && mod.runStats[1].deaths == 1
                && mod.runStats[1].revision == 1 && mod.statsRevision == 1 && mod.vitalsRevision == 1 && mod.observations == 1,
                "duplicate new-sequence report does not accumulate stats again");
            Console.WriteLine("PASS VITALS_EQUIPMENT checks=" + checks);
            return 0;
        }
        catch (Exception error)
        {
            Console.WriteLine("FAIL: " + error.Message);
            return 1;
        }
    }
}
