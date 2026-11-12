using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 20f; }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
    }
}
namespace Dungeonator { public class RoomHandler { public void HandleBossClearReward() { } } }
public class AIActor
{
    public Dungeonator.RoomHandler room = new Dungeonator.RoomHandler();
    public HealthHaver healthHaver;
    public Dungeonator.RoomHandler GetAbsoluteParentRoom() { return room; }
    public void HandleLootPinata(int additionalMetas = 0) { }
    public void HandleRewards() { }
}
public partial class HealthHaver
{
    public bool IsDead, IsBoss;
    public float health = 1f;
    public AIActor aiActor = new AIActor();
    public float GetCurrentHealth() { return health; }
    public bool NativeCheck(float damage) { return BossHealthSanityCheck(damage); }
}
public class PlayerController
{
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public static implicit operator bool(PlayerController value) { return value != null; }
}
public partial class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance = new GameManager();
    public GameType CurrentGameType;
    public PlayerController PrimaryPlayer = new PlayerController(), SecondaryPlayer;
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public class Peer
        {
            public int assignedSlot = 1, floor = 1;
            public bool hasPos = true, recoveryRequired;
            public float lastRx, lastPacketTime = 20f;
            public Guid participantId;
            public Dungeonator.RoomHandler room;
        }
        public class PlayerVitals
        {
            public byte flags, curse, statusBits;
            public uint sequence = 4;
            public float health = 3f, maximum = 3f, armor, lastPacket = 20f;
            public double damageTaken, armorLost;
            public int deaths;
            public Vector2 hitboxOffset, hitboxSize = new Vector2(1f, 1f);
            public string equipText = "";
        }
        public class PlayerRunStats
        {
            public double damageTaken;
            public int deaths;
            public uint revision;
            public string cardItemsText = "";
        }
        public class CoopLife
        {
            public Guid identity;
            public bool downed;
            public byte phase;
            public int deaths, revivedDeaths;
        }
        const int MaxPeers = 3;
        const float PeerTimeout = 10f;
        const byte LifePhaseDowned = 1, LifePhaseReviving = 2, LifePhaseCancelled = 3;
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, hosting = true, ready = true, settlementPending, settlementFinalized, localDowned = true;
        public int hostFloorCounter = 1;
        public Dictionary<int, Peer> peers = new Dictionary<int, Peer>(), remotePlayers = new Dictionary<int, Peer>();
        public Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        public Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        public Guid identity = Guid.NewGuid();
        public PlayerRunStats stats = new PlayerRunStats();
        public uint statsRevision, vitalsRevision;
        public float statsTimer = 5f, vitalsBroadcastTimer = 5f;
        public int observations;
        public byte curse, meters;
        private void NotePlayerCurse(int slot, byte value) { curse = value; }
        private void NotePlayerMeters(int slot, byte value) { meters = value; }
        private PlayerRunStats GetRunStats(int slot) { return stats; }
        private void ApplyCardItemsText(PlayerRunStats value, string text) { value.cardItemsText = text; }
        private void ObserveCoopVitals(int slot, int deaths, bool down, Vector2? anchor, float speed) { observations++; }
        public void Accept(int slot, PlayerVitals value) { AcceptPlayerVitals(slot, value); }
        private bool LocalVitalsReady() { return ready; }
        private Guid ParticipantForSlot(int slot) { return identity; }
        private Dungeonator.RoomHandler ResolveRemoteRoom(Peer peer) { return peer.room; }
    }
}
public static class BossCoopDeathTests
{
    static int checks;
    static EtgMultiplayer.EtgMultiplayerPlugin mod;
    static HealthHaver boss;
    static void Check(bool value, string label)
    {
        if (!value) throw new Exception(label);
        checks++;
    }
    static void Reset()
    {
        Time.unscaledTime = 20f;
        GameManager.Instance = new GameManager();
        GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
        boss = new HealthHaver { IsBoss = true };
        boss.aiActor.healthHaver = boss;
        mod = new EtgMultiplayer.EtgMultiplayerPlugin();
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = mod;
        mod.peers[1] = new EtgMultiplayer.EtgMultiplayerPlugin.Peer { participantId = mod.identity };
        mod.remotePlayers[1] = new EtgMultiplayer.EtgMultiplayerPlugin.Peer { participantId = mod.identity, room = boss.aiActor.room };
        mod.playerVitals[1] = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals();
        mod.coopLives[1] = new EtgMultiplayer.EtgMultiplayerPlugin.CoopLife { identity = mod.identity };
    }
    static bool Verdict()
    {
        bool result = boss.NativeCheck(1f);
        EtgMultiplayer.EtgMultiplayerPlugin.CoopBossHealthSanityPostfix(boss, ref result);
        return result;
    }
    static void Reject(string name, Action change)
    {
        Reset();
        change();
        Check(!Verdict(), name);
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) == null,
            name + " cannot authorize boss reward fallback");
    }
    static void TestRewards()
    {
        Reset();
        Check(GameManager.Instance.BestActivePlayer == null, "native LAN counterexample: no active native reward player");
        PlayerController primary = GameManager.Instance.PrimaryPlayer;
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) == primary,
            "living LAN survivor allows native boss reward metadata");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRoomRewardPlayer(GameManager.Instance, boss.aiActor.room) == primary,
            "living LAN survivor allows native boss clear reward metadata");
        Check(primary.healthHaver.IsDead && mod.localDowned, "reward context does not revive the host");
        GameManager.Instance.SecondaryPlayer = new PlayerController();
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) ==
            GameManager.Instance.SecondaryPlayer, "preserve nonnull native active player");
        Reset();
        GameManager other = new GameManager();
        other.PrimaryPlayer.healthHaver.IsDead = true;
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(other, boss.aiActor) == null,
            "different manager cannot reuse current run survivor");
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, null) == null, "no actor fallback");
        boss.aiActor.healthHaver = null;
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) == null,
            "no health component fallback");
        Reset();
        GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = false;
        mod.localDowned = false;
        Check(EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) ==
            GameManager.Instance.PrimaryPlayer, "living host reward behavior unchanged");
    }
    static void TestTranspiler()
    {
        MethodInfo getter = AccessTools.PropertyGetter(typeof(GameManager), "BestActivePlayer");
        foreach (string name in new[] { "HandleRewards", "HandleLootPinata", "HandleBossClearReward" })
        {
            bool actor = name != "HandleBossClearReward";
            int count = name == "HandleLootPinata" ? 3 : 1;
            MethodInfo caller = AccessTools.Method(actor ? typeof(AIActor) : typeof(Dungeonator.RoomHandler), name);
            var original = new List<CodeInstruction>();
            for (int i = 0; i < count; i++) original.Add(new CodeInstruction(OpCodes.Callvirt, getter));
            Label label = new DynamicMethod("labels", typeof(void), Type.EmptyTypes).GetILGenerator().DefineLabel();
            original[0].labels.Add(label);
            original[0].blocks.Add(new ExceptionBlock(ExceptionBlockType.BeginExceptionBlock));
            original[0].blocks.Add(new ExceptionBlock(ExceptionBlockType.EndExceptionBlock));
            var result = EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayerTranspiler(original, caller).ToList();
            Check(result.Count == count * 2, name + " injects one receiver argument per call");
            for (int i = 0; i < count; i++)
            {
                Check(result[i * 2].opcode == OpCodes.Ldarg_0, name + " loads native reward owner");
                Check(result[i * 2 + 1].opcode == OpCodes.Call &&
                    Equals(result[i * 2 + 1].operand, AccessTools.Method(typeof(EtgMultiplayer.EtgMultiplayerPlugin),
                        actor ? "CoopBossRewardPlayer" : "CoopBossRoomRewardPlayer")), name + " targets static context adapter");
            }
            Check(result[0].labels.Count == 1 && result[0].labels[0].Equals(label) && result[1].labels.Count == 0,
                name + " branch targets include inserted receiver");
            Check(result[0].blocks.Count == 1 && result[0].blocks[0].blockType == ExceptionBlockType.BeginExceptionBlock &&
                result[1].blocks.Count == 1 && result[1].blocks[0].blockType == ExceptionBlockType.EndExceptionBlock,
                name + " preserves exception block boundaries");
            Check(original.Count == count && original[0].labels.Count == 1 && original[0].blocks.Count == 2 &&
                original[0].opcode == OpCodes.Callvirt, name + " leaves source instructions intact");
            bool rejected = false;
            try { EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayerTranspiler(new CodeInstruction[0], caller).ToList(); }
            catch (InvalidOperationException) { rejected = true; }
            Check(rejected, name + " rejects changed native call counts");
        }
        Reset();
        var body = new[] { new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Callvirt, getter),
            new CodeInstruction(OpCodes.Ret) };
        var patched = EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayerTranspiler(body,
            AccessTools.Method(typeof(AIActor), "HandleRewards"));
        var method = new DynamicMethod("reward", typeof(PlayerController), new[] { typeof(AIActor), typeof(GameManager) });
        ILGenerator il = method.GetILGenerator();
        foreach (CodeInstruction instruction in patched)
            if (instruction.operand is MethodInfo) il.Emit(instruction.opcode, (MethodInfo)instruction.operand);
            else il.Emit(instruction.opcode);
        var reward = (Func<AIActor, GameManager, PlayerController>)method.CreateDelegate(typeof(Func<AIActor, GameManager, PlayerController>));
        Check(reward(boss.aiActor, GameManager.Instance) == GameManager.Instance.PrimaryPlayer, "emitted IL supplies both adapter arguments");
        bool unsupported = false;
        try { EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayerTranspiler(body, getter).ToList(); }
        catch (InvalidOperationException) { unsupported = true; }
        Check(unsupported, "unrelated callers cannot be patched");
    }
    static void TestVitalsHeartbeat()
    {
        Reset();
        var original = mod.playerVitals[1];
        Time.unscaledTime = 25f;
        mod.remotePlayers[1].lastPacketTime = 25f;
        Check(!Verdict(), "old life receipt alone cannot authorize lethal damage");
        var heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { lastPacket = 25f };
        mod.Accept(1, heartbeat);
        Check(original.lastPacket == 25f && ReferenceEquals(original, mod.playerVitals[1]),
            "unchanged heartbeat refreshes receipt without replacing life state");
        Check(Verdict() && EtgMultiplayer.EtgMultiplayerPlugin.CoopBossRewardPlayer(GameManager.Instance, boss.aiActor) != null,
            "unchanged living survivor authorizes lethal hit and delayed native reward");
        for (int i = 0; i < 50; i++)
        {
            Time.unscaledTime += .2f;
            heartbeat.lastPacket = Time.unscaledTime;
            mod.Accept(1, heartbeat);
        }
        Check(mod.statsRevision == 0 && mod.vitalsRevision == 0 && mod.stats.revision == 0 &&
            mod.stats.damageTaken == 0 && mod.stats.deaths == 0 && mod.observations == 0 &&
            mod.statsTimer == 5f && mod.vitalsBroadcastTimer == 5f,
            "heartbeats do not duplicate stats, life transitions or broadcasts");
        heartbeat.curse = 2;
        heartbeat.statusBits = 3;
        heartbeat.equipText = "new equipment";
        mod.Accept(1, heartbeat);
        Check(mod.curse == 2 && mod.meters == 3 && mod.stats.cardItemsText == "",
            "existing independent curse/meter and equipment sequence behavior preserved");
        var changes = new Action<EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals>[] {
            v => v.sequence--, v => v.flags = 1, v => v.health = 2f, v => v.maximum = 4f,
            v => v.armor = 1f, v => v.damageTaken = 1d, v => v.armorLost = 1d,
            v => v.deaths = 1, v => v.hitboxOffset = new Vector2(.1f, 0f),
            v => v.hitboxSize = new Vector2(2f, 1f), v => v.lastPacket = 19f,
            v => v.lastPacket = 26f, v => v.lastPacket = float.NaN
        };
        for (int i = 0; i < changes.Length; i++)
        {
            Reset();
            Time.unscaledTime = 25f;
            heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { lastPacket = 25f };
            changes[i](heartbeat);
            mod.Accept(1, heartbeat);
            Check(mod.playerVitals[1].lastPacket == 20f && mod.observations == 0 &&
                mod.statsRevision == 0, "contradictory, old or invalid heartbeat rejected " + i);
        }
        Reset();
        Time.unscaledTime = 25f;
        heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals {
            sequence = 5, lastPacket = 25f, health = 2f, damageTaken = 1d, deaths = 1
        };
        mod.Accept(1, heartbeat);
        Check(ReferenceEquals(mod.playerVitals[1], heartbeat) && mod.stats.damageTaken == 1d &&
            mod.stats.deaths == 1 && mod.observations == 1 && mod.statsRevision == 1,
            "new sequence still applies life state and stats once");
        var duplicate = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals {
            sequence = 5, lastPacket = 25f, health = 2f, damageTaken = 1d, deaths = 1
        };
        mod.Accept(1, duplicate);
        Check(mod.stats.damageTaken == 1d && mod.stats.deaths == 1 && mod.observations == 1,
            "changed-state duplicate cannot reapply accumulated stats");
        Reset();
        mod.playerVitals[1].sequence = uint.MaxValue;
        heartbeat = new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { sequence = 1 };
        mod.Accept(1, heartbeat);
        Check(ReferenceEquals(mod.playerVitals[1], heartbeat), "sequence wrap remains accepted");
        Reset();
        mod.settlementFinalized = true;
        Time.unscaledTime = 25f;
        mod.Accept(1, new EtgMultiplayer.EtgMultiplayerPlugin.PlayerVitals { lastPacket = 25f });
        Check(mod.playerVitals[1].lastPacket == 20f, "settled run rejects heartbeat refresh");
    }
    public static int Main()
    {
        try
        {
            Reset();
            Check(!boss.NativeCheck(1f), "native LAN counterexample: host down blocks lethal boss hit");
            Check(Verdict(), "living LAN survivor can finish boss after host down");
            TestRewards();
            TestTranspiler();
            TestVitalsHeartbeat();
            Reset();
            Check(boss.NativeCheck(.5f), "native nonlethal damage unaffected");
            GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = false;
            Check(Verdict(), "native alive host unaffected");
            Reset();
            GameManager.Instance.CurrentGameType = GameManager.GameType.COOP_2_PLAYER;
            GameManager.Instance.SecondaryPlayer = new PlayerController();
            Check(boss.NativeCheck(1f) && Verdict(), "native local coop survivor unaffected");
            Reject("no plugin", delegate { EtgMultiplayer.EtgMultiplayerPlugin.Instance = null; });
            Reject("client has no damage authority", delegate { mod.IsClient = true; });
            Reject("not hosting", delegate { mod.hosting = false; });
            Reject("session/world not ready", delegate { mod.ready = false; });
            Reject("settlement pending", delegate { mod.settlementPending = true; });
            Reject("settlement final", delegate { mod.settlementFinalized = true; });
            Reject("not a cooperative downing", delegate { mod.localDowned = false; });
            Reject("not a boss", delegate { boss.IsBoss = false; });
            Reject("no boss actor", delegate { boss.aiActor = null; });
            Reject("no boss room", delegate { boss.aiActor.room = null; mod.remotePlayers[1].room = null; });
            Reject("no connected peers", delegate { mod.peers.Clear(); });
            Reject("host slot is not remote survivor", delegate { mod.peers[1].assignedSlot = 0; });
            Reject("out of range slot", delegate { mod.peers[1].assignedSlot = 4; });
            Reject("disconnected peer", delegate { mod.peers[1].lastRx = 10f; });
            Reject("recovering connection", delegate { mod.peers[1].recoveryRequired = true; });
            Reject("unknown identity", delegate {
                mod.identity = mod.peers[1].participantId = mod.remotePlayers[1].participantId = mod.coopLives[1].identity = Guid.Empty;
            });
            Reject("reassigned identity", delegate { mod.identity = Guid.NewGuid(); });
            Reject("missing remote position", delegate { mod.remotePlayers.Clear(); });
            Reject("null remote", delegate { mod.remotePlayers[1] = null; });
            Reject("remote slot mismatch", delegate { mod.remotePlayers[1].assignedSlot = 2; });
            Reject("remote identity mismatch", delegate { mod.remotePlayers[1].participantId = Guid.NewGuid(); });
            Reject("position not initialized", delegate { mod.remotePlayers[1].hasPos = false; });
            Reject("wrong world", delegate { mod.remotePlayers[1].floor = 2; });
            Reject("stale position", delegate { mod.remotePlayers[1].lastPacketTime = 18f; });
            Reject("missing vitals", delegate { mod.playerVitals.Clear(); });
            Reject("dead vitals", delegate { mod.playerVitals[1].flags = 1; });
            Reject("zero health and armor", delegate { mod.playerVitals[1].health = 0f; });
            Reject("stale vitals", delegate { mod.playerVitals[1].lastPacket = 18f; });
            Reject("future vitals", delegate { mod.playerVitals[1].lastPacket = 21f; });
            Reject("nonfinite vitals clock", delegate { mod.playerVitals[1].lastPacket = float.NaN; });
            Reject("missing lifecycle", delegate { mod.coopLives.Clear(); });
            Reject("old lifecycle identity", delegate { mod.coopLives[1].identity = Guid.NewGuid(); });
            Reject("downed lifecycle", delegate { mod.coopLives[1].downed = true; });
            foreach (byte phase in new byte[] { 1, 2, 3 })
                Reject("downed phase " + phase, delegate { mod.coopLives[1].phase = phase; });
            Reject("uncommitted death generation", delegate { mod.coopLives[1].deaths = 1; });
            Reject("different room", delegate { mod.remotePlayers[1].room = new Dungeonator.RoomHandler(); });
            Reset();
            mod.playerVitals[1].health = 0f;
            mod.playerVitals[1].armor = 2f;
            Check(Verdict(), "living armored survivor");
            mod.coopLives[1].deaths = mod.coopLives[1].revivedDeaths = 2;
            mod.coopLives[1].phase = 5;
            Check(Verdict(), "committed recovering survivor");
            Reset();
            bool granted = true;
            mod.peers.Clear();
            EtgMultiplayer.EtgMultiplayerPlugin.CoopBossHealthSanityPostfix(boss, ref granted);
            Check(granted, "never revoke native allowed hit");
            Console.WriteLine("PASS " + checks + " boss coop death checks");
            return 0;
        }
        catch (Exception ex) { Console.WriteLine("FAIL: " + ex); return 1; }
    }
}
