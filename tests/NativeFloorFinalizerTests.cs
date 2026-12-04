using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Dungeonator;
using HarmonyLib;

namespace UnityEngine
{
    public class Component { }
    public struct Vector2 { }
}
namespace Dungeonator
{
    public sealed class RoomHandler { public bool IsSealed; }
    public static class Dungeon { public static bool IsGenerating; }
}
public sealed class PlayerController
{
    public readonly HashSet<string> Locks = new HashSet<string>();
    public void ClearInputOverride(string name) { Locks.Remove(name); }
}
public sealed class DungeonDoorController
{
    public int unseals;
    public RoomHandler lastRoom;
    public void DoUnseal(RoomHandler room) { unseals++; lastRoom = room; }
}
public sealed class GameManager
{
    public enum GameMode { NORMAL, SHORTCUT, BOSSRUSH, SUPERBOSSRUSH }
    public GameMode CurrentGameMode = GameMode.BOSSRUSH;
    public static bool IsCoopPast, IsGunslingerPast, IsReturningToBreach, IsReturningToFoyerWithPlayer;
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public readonly PlayerController PrimaryPlayer = new PlayerController();
    public bool IsLoadingLevel;
    public Action<string> NativeLoad;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LoadNextLevel() { NativeLoad("LoadNextLevel"); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LoadCustomLevel(string custom) { NativeLoad("LoadCustomLevel"); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LoadCustomFlowForDebug(string flowpath, string dungeonPrefab, string sceneName)
    { NativeLoad("LoadCustomFlowForDebug"); }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const string ResourcefulRatScene = "ss_resourcefulrat";
        private const int DeferredFloorCustomLevel = 1;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting = true, IsClient, followingHostLoad, hostFloorLoading;
        private bool coordinatedRestart, hostContinuationPending, nextFloorRestartsRun, checkpointDeferred, applicationQuitting;
        private byte teamCloneSlot, mySlot = 1, lobbyFoyerMask;
        private uint sessionEpoch, rosterRevision;
        private int hostSeed, hostFloorCounter, beginCalls, afterCalls, afterDepth, discardCalls, expiredCalls;
        private FloorDescriptor clientLoadingFloor;
        private Exception postfixFault;
        private sealed class Checkpoint { public FloorDescriptor floor; }
        private Checkpoint continuingHostCheckpoint;

        private bool FlushRecoveryWrites(bool urgent, bool teardown) { return true; }
        private void LogBoth(string text) { }
        private void InitializeSeed(int seed) { }
        private void NotifyHostCustomLevelLoadedForSequentialPast(string scene) { }
        private void DeferNativeFloorRequest(int kind, float delay, string custom) { }
        private FloorDescriptor DescribeNativeDestination(string custom, bool next) { return new FloorDescriptor { scene = custom }; }
        private bool TryBeginHostCheckpoint(FloorDescriptor floor, bool next, string custom) { return checkpointDeferred; }
        private void OnBeforeLoadNextLevel() { beginCalls++; }
        private void BeginHostFloor(FloorDescriptor floor) { beginCalls++; }
        private static int DerivedSeed(int seed, int floor) { return seed + floor; }
        private void OnAfterLoadNextLevel()
        {
            afterCalls++;
            afterDepth = nativeFloorLoadDepth;
            if (postfixFault != null) throw postfixFault;
        }

        private struct PeerHandle { }
        private sealed class Peer { public int assignedSlot; public Guid participantId; }
        private sealed class HybridTransport { public void ForgetPeer(PeerHandle handle) { } }
        private enum LinkState { Connected, Connecting }
        private LinkState link = LinkState.Connected;
        private string linkError;
        private HybridTransport hybridHostTransport, activeTransport;
        private object gunSoulReset;
        private bool hasRosterRevision = true;
        private readonly HashSet<Peer> hitHistories = new HashSet<Peer>();
        private readonly HashSet<int> pendingDrillRoomEvents = new HashSet<int> { 1 }, pendingEnemyHits = new HashSet<int> { 2 };
        private readonly Dictionary<int, object> remotePlayers = new Dictionary<int, object>(), lobbyNames = new Dictionary<int, object>();
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private void ResetLobbyReadiness() { }
        private void DiscardConnectionWork(Peer old) { discardCalls++; }
        private void BeginGunSoulWorldRecovery() { }
        private void ClearPastScene() { }
        private void HandleSteamClientPeerTimeout() { }
        private void CloseHostPeer(PeerHandle handle, string reason) { }
        private void CancelLocalClone() { }
        private void ClearPingSnapshot() { }
        private void ClearPlayerShotState() { }
        private void ClearCoopPastDuel() { }
        private void ClearSuperhotClock() { }
        private void RemoveDoctorParticipant(int slot) { }
        private void ClearRemotePlayers() { remotePlayers.Clear(); }
        private void ClearGhosts() { }
        private void ResetMidRunJoinState() { }
        private void RemoveRemotePlayer(int slot) { remotePlayers.Remove(slot); }
        private void DumpLinkLedger(Peer old, string reason) { expiredCalls++; }

        private static int checks, failures;
        private static readonly string[] Entries = { "LoadNextLevel", "LoadCustomLevel", "LoadCustomFlowForDebug" };
        private static readonly InvalidOperationException Fault = new InvalidOperationException("native or postfix fault");

        private static void Check(bool passed, string name)
        { checks++; if (!passed) { failures++; Console.WriteLine("FAIL " + name); } }

        private static EtgMultiplayerPlugin Fresh()
        {
            Instance = new EtgMultiplayerPlugin();
            Dungeon.IsGenerating = false;
            GameManager.Instance = new GameManager();
            return Instance;
        }

        private static void Invoke(GameManager manager, int entry)
        {
            if (entry == 0) manager.LoadNextLevel();
            else if (entry == 1) manager.LoadCustomLevel("tt_sewer");
            else manager.LoadCustomFlowForDebug("Bossrush_01_Castle", "Base_Castle", "tt_castle");
        }

        private static bool PropagatesFault(GameManager manager, int entry)
        {
            try { Invoke(manager, entry); return false; }
            catch (InvalidOperationException error) { return ReferenceEquals(error, Fault); }
        }

        private static void NativeException(int entry)
        {
            EtgMultiplayerPlugin plugin = Fresh();
            GameManager manager = GameManager.Instance;
            int depth = -1;
            manager.NativeLoad = delegate { depth = plugin.nativeFloorLoadDepth; throw Fault; };
            Check(PropagatesFault(manager, entry) && depth == 1 && plugin.beginCalls == 1
                && plugin.afterCalls == 0, Entries[entry] + " preserves native exception without postfix");
            Check(plugin.nativeFloorLoadDepth == 0, Entries[entry] + " releases after native exception");
        }

        private static void LoaderCases(int entry)
        {
            NativeException(entry);
            EtgMultiplayerPlugin plugin = Instance;
            GameManager manager = GameManager.Instance;
            manager.NativeLoad = delegate { };
            Invoke(manager, entry);
            Check(plugin.beginCalls == 2 && plugin.afterCalls == 1 && plugin.afterDepth == 1
                && plugin.nativeFloorLoadDepth == 0, Entries[entry] + " can authorize and finish the next successful load");

            plugin = Fresh(); manager = GameManager.Instance;
            plugin.postfixFault = Fault;
            manager.NativeLoad = delegate { };
            Check(PropagatesFault(manager, entry) && plugin.afterCalls == 1 && plugin.nativeFloorLoadDepth == 0,
                Entries[entry] + " releases after a throwing postfix");

            int inner = (entry + 1) % Entries.Length, leaf = (entry + 2) % Entries.Length;
            plugin = Fresh(); manager = GameManager.Instance;
            int entries = 0;
            manager.NativeLoad = delegate(string observed) {
                entries++;
                Check(plugin.nativeFloorLoadDepth == 1, Entries[entry] + " nested depth in " + observed);
                if (observed == Entries[entry])
                {
                    Check(PropagatesFault(manager, inner) && plugin.nativeFloorLoadDepth == 1
                        && plugin.afterCalls == 0, Entries[entry] + " keeps the outer scope after caught inner exception");
                    Invoke(manager, leaf);
                    Check(plugin.nativeFloorLoadDepth == 1 && plugin.afterCalls == 0,
                        Entries[entry] + " keeps the outer scope after inner success");
                }
                else if (observed == Entries[inner]) throw Fault;
            };
            Invoke(manager, entry);
            Check(entries == 3 && plugin.beginCalls == 1 && plugin.afterCalls == 1 && plugin.afterDepth == 1
                && plugin.nativeFloorLoadDepth == 0, Entries[entry] + " nested chain commits only its outer entry");

            plugin = Fresh(); manager = GameManager.Instance;
            plugin.checkpointDeferred = true;
            manager.NativeLoad = delegate { throw Fault; };
            Invoke(manager, entry);
            Check(plugin.beginCalls == 0 && plugin.afterCalls == 0 && plugin.nativeFloorLoadDepth == 0,
                Entries[entry] + " checkpoint skip neither loads nor releases another scope");
        }

        private BossAssembly Boarding()
        {
            BossAssembly gate = new BossAssembly { key = 7, phase = 1, door = new DungeonDoorController(), room = new RoomHandler() };
            bossAssemblies.Add(7, gate);
            localBossBoardingKey = 7;
            bossAssemblySequence = nextBossBoardingToken = 9;
            bossAssemblyTimer = 3f;
            return gate;
        }

        private static void DisconnectCases()
        {
            for (int scenario = 0; scenario < 6; scenario++)
            {
                EtgMultiplayerPlugin plugin = Fresh();
                GameManager manager = GameManager.Instance;
                plugin.IsClient = scenario != 5;
                plugin.hosting = !plugin.IsClient;
                BossAssembly gate = plugin.Boarding();
                BossAssembly completed = new BossAssembly { phase = 2, door = new DungeonDoorController(), room = new RoomHandler() };
                BossAssembly sealedGate = new BossAssembly { phase = 1, door = new DungeonDoorController(), room = new RoomHandler { IsSealed = true } };
                plugin.bossAssemblies.Add(8, completed);
                plugin.bossAssemblies.Add(9, sealedGate);
                manager.PrimaryPlayer.Locks.Add("etgm-boss-assembly");
                manager.PrimaryPlayer.Locks.Add("another-lock");
                manager.IsLoadingLevel = scenario == 1;
                Dungeon.IsGenerating = scenario == 2;
                plugin.applicationQuitting = scenario == 3;
                if (scenario == 4) GameManager.Instance = null;
                plugin.DropConnection(new PeerHandle(), new Peer { assignedSlot = 1 }, "expired");
                Check(plugin.discardCalls == 1 && plugin.expiredCalls == 1, "disconnect still discards connection work " + scenario);
                if (scenario == 5)
                {
                    Check(plugin.bossAssemblies.Count == 3 && plugin.localBossBoardingKey == 7
                        && manager.PrimaryPlayer.Locks.Contains("etgm-boss-assembly") && gate.door.unseals == 0,
                        "host does not cancel boarding on a peer timeout");
                    continue;
                }
                Check(plugin.bossAssemblies.Count == 0 && plugin.localBossBoardingKey == 0 && plugin.bossAssemblySequence == 0
                    && plugin.nextBossBoardingToken == 0 && plugin.bossAssemblyTimer == 0f && plugin.mySlot == 0
                    && plugin.link == LinkState.Connecting && !plugin.hasRosterRevision, "client disconnect resets assembly and reconnect state " + scenario);
                Check(manager.PrimaryPlayer.Locks.Contains("another-lock")
                    && manager.PrimaryPlayer.Locks.Contains("etgm-boss-assembly") == (scenario >= 3)
                    && gate.door.unseals == (scenario == 0 ? 1 : 0) && (scenario != 0 || gate.door.lastRoom == gate.room)
                    && completed.door.unseals == 0 && sealedGate.door.unseals == 0,
                    "client disconnect releases only eligible native lock and door " + scenario);
            }
        }

        internal static int Run(string variant)
        {
            Harmony harmony = new Harmony("etgm.fixture.nativefloor." + variant);
            InstallFixturePatches(harmony);
            for (int entry = 0; entry < Entries.Length; entry++)
            {
                MethodInfo target = AccessTools.Method(typeof(GameManager), Entries[entry]);
                Patches patches = Harmony.GetPatchInfo(target);
                Check(patches != null && patches.Prefixes.Count == 1 && patches.Postfixes.Count == 1
                    && patches.Finalizers.Count == 1 && patches.Finalizers[0].PatchMethod.Name == "NativeFloorLoadFinalizer",
                    Entries[entry] + " production registration binds a real finalizer");
                if (variant == "without-finalizers") harmony.Unpatch(target, HarmonyPatchType.Finalizer, harmony.Id);
            }
            for (int entry = 0; entry < Entries.Length; entry++)
                if (variant == "without-finalizers") NativeException(entry); else LoaderCases(entry);
            if (variant == "candidate") DisconnectCases();
            Console.WriteLine("NATIVE_FLOOR_FINALIZERS checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }

    public static class FixtureProgram
    {
        public static int Main(string[] arguments)
        {
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
                string path = Path.Combine(arguments[0], new AssemblyName(request.Name).Name + ".dll");
                return File.Exists(path) ? Assembly.LoadFrom(path) : null;
            };
            return EtgMultiplayerPlugin.Run(arguments[1]);
        }
    }
}
