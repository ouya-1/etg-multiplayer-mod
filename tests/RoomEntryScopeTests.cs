using System;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // Harmony runs against the native-shaped stand-in below, never the game.
    // The real Assembly-CSharp body is validated separately before a runtime run.
    public partial class EtgMultiplayerPlugin
    {
        private static void InstallEntryScopeTestHooks()
        {
            Type type = typeof(EtgMultiplayerPlugin);
            MethodInfo transpiler = type.GetMethod("RemoteRoomEnteredPhysicsTranspiler");
            if (transpiler == null) return; // Lets the old product produce behavioral red cases.
            Harmony harmony = new Harmony("etgm.offline.room-entry-scope");
            HarmonyMethod prefix = new HarmonyMethod(type.GetMethod("RemoteRoomEnteredScopePrefix"));
            prefix.priority = Priority.First;
            harmony.Patch(NativeRoomEntered, prefix: prefix,
                postfix: new HarmonyMethod(type.GetMethod("ClientRoomEnteredPostfix")),
                transpiler: new HarmonyMethod(transpiler),
                finalizer: new HarmonyMethod(type.GetMethod("RemoteRoomEnteredScopeFinalizer")),
                ilmanipulator: null);
            type.GetField("remoteRoomEntryPhysicsReady", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        }
        private static bool SkipEntryPhysics(RoomHandler room, PlayerController player)
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("ShouldSkipRemoteRoomEntryPhysics");
            return method != null && (bool)method.Invoke(null, new object[] { room, player });
        }
        private static void InvokeSyntheticEntry(EtgMultiplayerPlugin plugin, RoomHandler room)
        {
            MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("InvokeRemoteRoomEntered",
                BindingFlags.Instance | BindingFlags.NonPublic);
            if (method != null) { method.Invoke(plugin, new object[] { room, GameManager.Instance.PrimaryPlayer }); return; }
            plugin.remoteRoomEntryDepth++;
            try { NativeRoomEntered.Invoke(room, new object[] { GameManager.Instance.PrimaryPlayer }); }
            finally { plugin.remoteRoomEntryDepth--; }
        }
        private static bool inEarlierEntryPrefix;
        private static int earlierEntryPrefixCalls;
        public static void EarlierEntryPrefix(RoomHandler __instance, PlayerController __0)
        {
            if (inEarlierEntryPrefix) return;
            earlierEntryPrefixCalls++;
            inEarlierEntryPrefix = true;
            try { NativeRoomEntered.Invoke(__instance, new object[] { __0 }); }
            finally { inEarlierEntryPrefix = false; }
        }
        private static void RoomEntryScopeCases()
        {
            foreach (bool remoteOverride in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Setup();
                object localMap = new object(), mainMap = new object();
                RoomHandler local = new RoomHandler { name = "local-map-owner", OverrideTilemap = localMap };
                RoomHandler remote = new RoomHandler { name = "remote-entry", OverrideTilemap = remoteOverride ? new object() : null };
                GameManager.Instance.Dungeon.MainTilemap = mainMap;
                SetLocal(local, Box(32, 32, 16, 16)); Four(remote);
                PhysicsEngine.Instance.TileMap = localMap;
                int clears = PhysicsEngine.Instance.cacheClears;
                plugin.AddPeer(1, Box(0, 0, 16, 16));
                plugin.ObserveNetworkRooms(); plugin.ObserveNetworkRooms();
                Check(Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, localMap)
                    && PhysicsEngine.Instance.cacheClears == clears,
                    "synthetic remote entry leaves local TileMap and cache untouched override=" + remoteOverride);
                Check(remote.entries == 1 && remote.nativeEvents == 1 && remote.wakes > 0,
                    "synthetic remote entry retains native activation and events override=" + remoteOverride);
                PhysicsEngine.Instance.TileMap = localMap;
                int nativeClears = PhysicsEngine.Instance.cacheClears;
                NativeRoomEntered.Invoke(remote, new object[] { GameManager.Instance.PrimaryPlayer });
                Check(Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, remoteOverride ? remote.OverrideTilemap : mainMap)
                    && PhysicsEngine.Instance.cacheClears == nativeClears + 1 && remote.entries == 2,
                    "ordinary local entry keeps original physics block override=" + remoteOverride);
            }
            foreach (string invalid in new[] { "dead", "ghost", "downed", "doorframe", "missing-body", "missing-game" })
            {
                EtgMultiplayerPlugin plugin = Setup(); RoomHandler room = new RoomHandler { name = invalid, sealOnEnter = true };
                Four(room); SetLocal(room, Box(0, 0, 16, 16));
                if (invalid == "dead") GameManager.Instance.PrimaryPlayer.healthHaver.IsDead = true;
                if (invalid == "ghost") GameManager.Instance.PrimaryPlayer.IsGhost = true;
                if (invalid == "downed") plugin.localDowned = true;
                if (invalid == "doorframe") GameManager.Instance.Dungeon.data.cells["1,1"].isDoorFrameCell = true;
                if (invalid == "missing-body") GameManager.Instance.PrimaryPlayer.specRigidbody = null;
                if (invalid == "missing-game")
                {
                    plugin.remoteRoomEntryDepth = 1; GameManager saved = GameManager.Instance; GameManager.Instance = null;
                    Check(!RemoteEntrySealGuard(room, RoomEventTriggerAction.SEAL_ROOM), "remote sealing fails closed with missing game");
                    GameManager.Instance = saved; plugin.remoteRoomEntryDepth = 0; continue;
                }
                InvokeSyntheticEntry(plugin, room);
                Check(room.seals == 0 && !room.IsSealed, invalid + " local body cannot authorize synthetic host seal");
                Check(RemoteEntrySealGuard(room, RoomEventTriggerAction.SEAL_ROOM), invalid + " scope exit restores ordinary native seal guard");
            }
            {
                EtgMultiplayerPlugin plugin = Setup(); RoomHandler room = new RoomHandler { name = "living", sealOnEnter = true };
                Four(room); SetLocal(room, Box(0, 0, 16, 16));
                InvokeSyntheticEntry(plugin, room);
                Check(room.seals == 1, "living primary four corners authorize synthetic host seal");
                plugin.remoteRoomEntryDepth = 1;
                Check(RemoteEntrySealGuard(room, RoomEventTriggerAction.OTHER), "remote scope preserves non-seal native events");
                plugin.remoteRoomEntryDepth = 0;
            }
            foreach (bool sameRoom in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Setup(); object localMap = new object();
                RoomHandler outer = new RoomHandler { name = "outer", OverrideTilemap = new object(), sealOnEnter = true };
                RoomHandler nested = sameRoom ? outer : new RoomHandler { name = "real-local-reentry", OverrideTilemap = new object(), sealOnEnter = true };
                SetLocal(new RoomHandler { name = "corpse" }, Box(0, 0, 16, 16)); plugin.localDowned = true;
                GameManager.Instance.Dungeon.MainTilemap = new object(); PhysicsEngine.Instance.TileMap = localMap;
                int clears = PhysicsEngine.Instance.cacheClears;
                bool outerSkipBefore = false, outerSkipAfter = false, nestedSkip = true;
                outer.onEntered = delegate {
                    outer.onEntered = null;
                    outerSkipBefore = SkipEntryPhysics(outer, GameManager.Instance.PrimaryPlayer);
                    Check(!SkipEntryPhysics(new RoomHandler(), GameManager.Instance.PrimaryPlayer)
                        && !SkipEntryPhysics(outer, new PlayerController()),
                        "synthetic physics gate matches exact room and player sameRoom=" + sameRoom);
                    Check(!RemoteBossWalkInGuard(new Component()), "synthetic entry suppresses native boss walk-in sameRoom=" + sameRoom);
                    nested.onEntered = delegate {
                        nestedSkip = SkipEntryPhysics(nested, GameManager.Instance.PrimaryPlayer);
                        Check(RemoteBossWalkInGuard(new Component()), "nested genuine entry retains native boss walk-in sameRoom=" + sameRoom);
                        plugin.bossOwnsArrival = true;
                        Check(!RemoteBossWalkInGuard(new Component()), "nested walk-in still respects boss assembly arrival sameRoom=" + sameRoom);
                        plugin.bossOwnsArrival = false;
                    };
                    NativeRoomEntered.Invoke(nested, new object[] { GameManager.Instance.PrimaryPlayer });
                    nested.onEntered = null;
                    outerSkipAfter = SkipEntryPhysics(outer, GameManager.Instance.PrimaryPlayer);
                };
                InvokeSyntheticEntry(plugin, outer);
                Check(PhysicsEngine.Instance.cacheClears == clears + 1 && Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, nested.OverrideTilemap),
                    "nested genuine native entry retains physics even inside remote scope sameRoom=" + sameRoom);
                Check(nested.seals == 1, "nested genuine native entry retains original seal even with corpse sameRoom=" + sameRoom);
                Check(outerSkipBefore && outerSkipAfter && !nestedSkip && !SkipEntryPhysics(outer, GameManager.Instance.PrimaryPlayer),
                    "remote invocation token is single-use and nested scope restores sameRoom=" + sameRoom);
            }
            {
                EtgMultiplayerPlugin plugin = Setup(); RoomHandler room = new RoomHandler { OverrideTilemap = new object() };
                object before = new object(); PhysicsEngine.Instance.TileMap = before;
                room.onEntered = delegate { throw new InvalidOperationException("fixture-native-entry-failure"); };
                bool failed = false;
                try { InvokeSyntheticEntry(plugin, room); } catch (TargetInvocationException) { failed = true; }
                Check(failed && plugin.remoteRoomEntryDepth == 0 && !SkipEntryPhysics(room, GameManager.Instance.PrimaryPlayer),
                    "native entry exception restores remote scope and depth");
                Check(Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, before), "native entry exception never exposes remote physics map");
                room.onEntered = null; NativeRoomEntered.Invoke(room, new object[] { GameManager.Instance.PrimaryPlayer });
                Check(Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, room.OverrideTilemap), "native entry after exception still performs original physics");
            }
            {
                EtgMultiplayerPlugin plugin = Setup(); bool failed = false;
                try { InvokeSyntheticEntry(plugin, null); } catch (Exception) { failed = true; }
                FieldInfo pending = typeof(EtgMultiplayerPlugin).GetField("pendingRemoteRoomEntry", BindingFlags.Instance | BindingFlags.NonPublic);
                Check(failed && plugin.remoteRoomEntryDepth == 0 && (pending == null || pending.GetValue(plugin) == null),
                    "pre-prefix invocation failure cannot leak pending synthetic token");
            }
            {
                EtgMultiplayerPlugin plugin = Setup(); RoomHandler room = new RoomHandler { OverrideTilemap = new object() };
                FieldInfo ready = typeof(EtgMultiplayerPlugin).GetField("remoteRoomEntryPhysicsReady", BindingFlags.Static | BindingFlags.NonPublic);
                if (ready != null)
                {
                    ready.SetValue(null, false); bool refused = false;
                    try { InvokeSyntheticEntry(plugin, room); } catch (TargetInvocationException) { refused = true; }
                    Check(refused && room.entries == 0 && plugin.remoteRoomEntryDepth == 0,
                        "missing physics hook refuses synthetic entry before any native event");
                    NativeRoomEntered.Invoke(room, new object[] { GameManager.Instance.PrimaryPlayer });
                    Check(room.entries == 1 && Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, room.OverrideTilemap),
                        "missing synthetic hook never disables ordinary native entry");
                    ready.SetValue(null, true);
                }
            }
            foreach (bool beforeConstraint in new[] { false, true })
            {
                EtgMultiplayerPlugin plugin = Setup(); RoomHandler room = new RoomHandler { OverrideTilemap = new object() };
                object before = new object(); PhysicsEngine.Instance.TileMap = before;
                int clears = PhysicsEngine.Instance.cacheClears;
                Harmony earlier = new Harmony("etgm.offline.earlier-entry-prefix");
                MethodInfo method = typeof(EtgMultiplayerPlugin).GetMethod("EarlierEntryPrefix");
                HarmonyMethod prefix = new HarmonyMethod(method);
                prefix.priority = beforeConstraint ? Priority.Last : Priority.First + 1;
                if (beforeConstraint) prefix.before = new[] { "etgm.offline.room-entry-scope" };
                earlierEntryPrefixCalls = 0;
                try
                {
                    earlier.Patch(NativeRoomEntered, prefix: prefix);
                    Patches info = Harmony.GetPatchInfo(NativeRoomEntered);
                    Patch[] patches = new Patch[info.Prefixes.Count]; info.Prefixes.CopyTo(patches, 0);
                    Check(PatchProcessor.GetSortedPatchMethods(NativeRoomEntered, patches)[0] == method,
                        "fixture prefix really sorts before scope prefix constraint=" + beforeConstraint);
                    bool refused = false;
                    try { InvokeSyntheticEntry(plugin, room); } catch (TargetInvocationException) { refused = true; }
                    Check(refused && earlierEntryPrefixCalls == 0 && room.entries == 0 && plugin.remoteRoomEntryDepth == 0,
                        "earlier prefix refuses synthetic invocation before any callback constraint=" + beforeConstraint);
                    Check(PhysicsEngine.Instance.cacheClears == clears && Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, before),
                        "unsupported earlier prefix cannot expose wrong map or cache clear constraint=" + beforeConstraint);
                    room.entries = 0;
                    NativeRoomEntered.Invoke(room, new object[] { GameManager.Instance.PrimaryPlayer });
                    Check(room.entries == 2 && Object.ReferenceEquals(PhysicsEngine.Instance.TileMap, room.OverrideTilemap),
                        "unsupported synthetic ordering never disables ordinary native re-entry constraint=" + beforeConstraint);
                }
                finally { earlier.Unpatch(NativeRoomEntered, HarmonyPatchType.Prefix, earlier.Id); }
                int entries = room.entries;
                InvokeSyntheticEntry(plugin, room);
                Check(room.entries == entries + 1, "synthetic entry recovers after earlier prefix is removed constraint=" + beforeConstraint);
            }
            Console.WriteLine("ROOM-ENTRY-SCOPE nativeUnityExecution=false harmonyStandInExecution="
                + (typeof(EtgMultiplayerPlugin).GetMethod("RemoteRoomEnteredPhysicsTranspiler") != null).ToString().ToLowerInvariant());
        }
    }
}
