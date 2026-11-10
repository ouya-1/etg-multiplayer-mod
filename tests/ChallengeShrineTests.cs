using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Dungeonator;
using EtgMultiplayer;
using HarmonyLib;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime = 10f; }
}

namespace Dungeonator
{
    public sealed class RoomHandler
    {
        public enum NPCSealState { SealNone, SealAll }
        public enum ActiveEnemyType { RoomClear }
        public NPCSealState npcSealState = NPCSealState.SealAll;
        public bool IsSealed = true, Enemies = true;
        public int Unseals, Waves, EnemyQueries;
        public void UnsealRoom() { Unseals++; IsSealed = false; }
        public void TriggerNextReinforcementLayer() { Waves++; }
        public bool HasActiveEnemies(ActiveEnemyType kind) { EnemyQueries++; return Enemies; }
    }
}

public static class BraveTime { public static float DeltaTime = 0.25f; }
public sealed class HealthHaver { public bool IsDead; }
public sealed class PlayerController
{
    public bool IsGhost;
    public HealthHaver healthHaver = new HealthHaver();
    public RoomHandler CurrentRoom;
}
public sealed class GameManager
{
    public static GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
}

public sealed class ChallengeShrineController
{
    private RoomHandler m_parentRoom;
    private float m_noEnemySealTime;
    public int NativeUpdates;
    public float Timer { get { return m_noEnemySealTime; } }
    public ChallengeShrineController(RoomHandler room, float timer)
    {
        m_parentRoom = room;
        m_noEnemySealTime = timer;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Update() { NativeUpdates++; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Frame() { Update(); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        public bool IsClient, localDowned;
        public bool sessionStarted = true, ShrineAuthorityEnabled = true;
        public int hostFloorCounter = 1, myFloor = 1;
        public int roomProbeNoPosition, roomProbeFloorMismatch, roomProbeStale, roomProbeCellInvalid;
        public readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        public readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        public sealed class Peer
        {
            public int assignedSlot, floor = 1, remoteOccupiedFloor;
            public bool hasPos = true;
            public float lastPacketTime = 10f;
            public RoomHandler roomFootprint, remoteOccupiedRoom;
        }
        public sealed class PlayerVitals { public byte flags; public float health = 3f, armor; }
        private RoomHandler ResolveFootprintRoom(RoomHandler footprint, RoomHandler previous) { return footprint; }
    }
}

public static class ChallengeShrineTests
{
    private static int checks, failures;

    private static void Check(bool condition, string name)
    {
        checks++;
        if (condition) return;
        failures++;
        Console.WriteLine("FAIL: " + name);
    }

    private static EtgMultiplayerPlugin Setup(RoomHandler localRoom)
    {
        GameManager.Instance.PrimaryPlayer = new PlayerController { CurrentRoom = localRoom };
        BraveTime.DeltaTime = 0.25f;
        EtgMultiplayerPlugin.Instance = new EtgMultiplayerPlugin();
        return EtgMultiplayerPlugin.Instance;
    }

    private static EtgMultiplayerPlugin.Peer AddRemote(EtgMultiplayerPlugin plugin, int slot, RoomHandler room)
    {
        EtgMultiplayerPlugin.Peer peer = new EtgMultiplayerPlugin.Peer { assignedSlot = slot, roomFootprint = room };
        plugin.remotePlayers.Add(slot, peer);
        plugin.playerVitals.Add(slot, new EtgMultiplayerPlugin.PlayerVitals());
        return peer;
    }

    private static int NativeContract(string assemblyPath)
    {
        using (AssemblyDefinition assembly = AssemblyDefinition.ReadAssembly(assemblyPath))
        {
            TypeDefinition shrine = assembly.MainModule.Types.Single(type => type.Name == "ChallengeShrineController");
            MethodDefinition update = shrine.Methods.Single(method => method.Name == "Update");
            Check(update.IsPrivate && !update.IsStatic && update.Parameters.Count == 0
                && update.ReturnType.FullName == "System.Void", "native private Update ABI");
            FieldDefinition room = shrine.Fields.Single(field => field.Name == "m_parentRoom");
            FieldDefinition timer = shrine.Fields.Single(field => field.Name == "m_noEnemySealTime");
            Check(room.IsPrivate && room.FieldType.FullName == "Dungeonator.RoomHandler", "native room field ABI");
            Check(timer.IsPrivate && timer.FieldType.FullName == "System.Single", "native timer field ABI");
            float[] thresholds = update.Body.Instructions.Where(instruction => instruction.OpCode.Code == Code.Ldc_R4)
                .Select(instruction => (float)instruction.Operand).ToArray();
            Check(thresholds.Contains(3f) && thresholds.Contains(5f), "native three and five second thresholds");
            MethodReference[] calls = update.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
                .Where(method => method != null).ToArray();
            Check(calls.Count(method => method.Name == "get_PrimaryPlayer") == 3,
                "native Update directly uses primary player three times");
            Check(calls.Count(method => method.Name == "UnsealRoom") == 2, "native empty and abandoned unseals");
            Check(calls.Count(method => method.Name == "TriggerNextReinforcementLayer") == 1, "native wave compensation");
            foreach (string name in new[] { "DoShrineEffect", "HandleEnemiesClearedA", "HandleEnemiesClearedB", "HandleFinalEnemiesCleared" })
                Check(shrine.Methods.Count(method => method.Name == name && method.HasBody) == 1, "native callback exists " + name);
            MethodDefinition reward = shrine.Methods.Single(method => method.Name == "HandleFinalEnemiesCleared");
            Check(reward.Body.Instructions.Select(instruction => instruction.Operand as MethodReference)
                .Any(method => method != null && method.Name == "SpawnRewardChestAt"), "native final reward stays authored");
        }
        Console.WriteLine("CHALLENGE-SHRINE NATIVE-IL checks=" + checks + " failures=" + failures + " readOnly=true nativeExecution=false");
        return failures == 0 ? 0 : 1;
    }

    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "native-contract") return NativeContract(args[1]);
        Harmony harmony = new Harmony("etgm701.challenge-shrine");
        if (args.Length == 0) EtgMultiplayerPlugin.InstallProjectedChallengeShrine(harmony);

        RoomHandler room = new RoomHandler();
        RoomHandler other = new RoomHandler();
        ChallengeShrineController shrine = new ChallengeShrineController(room, 2f);
        EtgMultiplayerPlugin.Instance = null;
        shrine.Frame();
        Check(shrine.NativeUpdates == 1 && shrine.Timer == 2f, "no plugin passes through");
        EtgMultiplayerPlugin plugin = Setup(other);
        plugin.sessionStarted = false;
        shrine.Frame();
        Check(shrine.NativeUpdates == 2, "offline and local coop pass through");
        plugin.sessionStarted = true;
        plugin.ShrineAuthorityEnabled = false;
        shrine.Frame();
        Check(shrine.NativeUpdates == 3, "disabled authority passes through");

        plugin.ShrineAuthorityEnabled = true;
        plugin.IsClient = true;
        room.Enemies = false;
        shrine.Frame();
        Check(shrine.NativeUpdates == 3 && shrine.Timer == 2f && room.Waves == 0 && room.Unseals == 0,
            "client never advances or unseals natively");

        for (int slot = 1; slot <= 3; slot++)
        {
            room = new RoomHandler();
            plugin = Setup(other);
            EtgMultiplayerPlugin.Peer peer = AddRemote(plugin, slot, room);
            shrine = new ChallengeShrineController(room, 2f);
            shrine.Frame();
            Check(shrine.NativeUpdates == 0 && room.IsSealed && shrine.Timer == 0f && room.EnemyQueries == 1,
                "remote slot sustains shared challenge " + slot);
            Check(peer.remoteOccupiedRoom == room, "actual occupancy resolver used " + slot);
        }

        foreach (string state in new[] { "downed", "ghost", "dead", "absent", "roomless" })
        {
            room = new RoomHandler();
            plugin = Setup(room);
            AddRemote(plugin, 2, room);
            if (state == "downed") plugin.localDowned = true;
            if (state == "ghost") GameManager.Instance.PrimaryPlayer.IsGhost = true;
            if (state == "dead") GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
            if (state == "absent") GameManager.Instance.PrimaryPlayer = null;
            if (state == "roomless") GameManager.Instance.PrimaryPlayer.CurrentRoom = null;
            shrine = new ChallengeShrineController(room, 2f);
            shrine.Frame();
            Check(room.IsSealed && shrine.Timer == 0f && shrine.NativeUpdates == 0, "remote survives local " + state);
        }

        foreach (string state in new[] { "no-vitals", "downed", "dead", "no-pose", "old-floor", "stale", "other-room", "no-room" })
        {
            room = new RoomHandler();
            plugin = Setup(other);
            EtgMultiplayerPlugin.Peer peer = AddRemote(plugin, 1, room);
            if (state == "no-vitals") plugin.playerVitals.Clear();
            if (state == "downed") plugin.playerVitals[1].flags = 1;
            if (state == "dead") plugin.playerVitals[1].health = 0f;
            if (state == "no-pose") peer.hasPos = false;
            if (state == "old-floor") peer.floor = 2;
            if (state == "stale") peer.lastPacketTime = 8.49f;
            if (state == "other-room") peer.roomFootprint = other;
            if (state == "no-room") peer.roomFootprint = null;
            shrine = new ChallengeShrineController(room, 2f);
            shrine.Frame();
            Check(!room.IsSealed && room.npcSealState == RoomHandler.NPCSealState.SealNone
                && room.Unseals == 1 && shrine.Timer == 2f, "invalid remote cannot keep seal " + state);
        }

        room = new RoomHandler();
        plugin = Setup(other);
        EtgMultiplayerPlugin.Peer survivor = AddRemote(plugin, 3, room);
        survivor.lastPacketTime = 8.5f;
        plugin.playerVitals[3].health = 0f;
        plugin.playerVitals[3].armor = 1f;
        shrine = new ChallengeShrineController(room, 1f);
        shrine.Frame();
        Check(room.IsSealed && shrine.Timer == 0f, "armor survivor and existing freshness boundary remain valid");
        AddRemote(plugin, 1, other);
        shrine.Frame();
        Check(room.IsSealed, "original interactor elsewhere does not cancel teammate challenge");
        plugin.playerVitals[3].flags = 1;
        shrine.Frame();
        Check(room.Unseals == 1 && !room.IsSealed, "last living occupant lost releases native seal");
        shrine.Frame();
        Check(room.Unseals == 1 && room.Waves == 0, "already unsealed shrine does no further work");

        room = new RoomHandler { Enemies = false };
        plugin = Setup(room);
        shrine = new ChallengeShrineController(room, 2.75f);
        shrine.Frame();
        Check(shrine.Timer == 3f && room.Waves == 0, "exactly three seconds does not advance");
        shrine.Frame();
        Check(shrine.Timer == 3.25f && room.Waves == 1 && room.Unseals == 0, "over three seconds advances");
        shrine = new ChallengeShrineController(room, 4.75f);
        shrine.Frame();
        Check(shrine.Timer == 5f && room.Unseals == 0, "exactly five seconds stays sealed");
        shrine.Frame();
        Check(shrine.Timer == 5.25f && room.Unseals == 1 && room.Waves == 3, "over five seconds advances then unseals");

        room = new RoomHandler();
        plugin = Setup(room);
        shrine = new ChallengeShrineController(room, 4f);
        shrine.Frame();
        Check(shrine.Timer == 0f && room.Waves == 0 && room.IsSealed, "enemies returning reset original timer");
        GameManager.Instance.PrimaryPlayer.CurrentRoom = other;
        shrine.Frame();
        Check(!room.IsSealed && room.Unseals == 1, "host last occupant leaving releases room");
        Console.WriteLine("CHALLENGE-SHRINE HOOKS checks=" + checks + " failures=" + failures + " fake targets, real Harmony");
        return failures == 0 ? 0 : 1;
    }
}
