using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgRoomState = 0x74;
        private const int RoomRecordSize = 9;
        private static readonly MethodInfo NativeRoomEntered = AccessTools.Method(typeof(RoomHandler), "OnEntered");
        private static readonly MethodInfo NativeRoomExited = AccessTools.Method(typeof(RoomHandler), "OnExited");
        private const byte TimedWavePending = 64;
        private static readonly FieldInfo NativeRoomTriggerAreas = AccessTools.Field(typeof(RoomHandler), "eventTriggerAreas");
        private readonly Dictionary<int, NetworkRoom> networkRooms = new Dictionary<int, NetworkRoom>();
        private readonly Dictionary<int, long> publishedRoomSignatures = new Dictionary<int, long>();
        private sealed class HostRoomClear
        {
            public byte stamp, pendingSeats;
            public bool settled, pending;
            public float hostEntry;
        }
        private readonly Dictionary<RoomHandler, HostRoomClear> hostRoomClears = new Dictionary<RoomHandler, HostRoomClear>();
        private NetworkRoom notifyingRoomClear;
        private readonly Dictionary<RoomHandler, byte> remoteEntryDoorRevisions = new Dictionary<RoomHandler, byte>();
        private readonly Dictionary<int, RoomHandler> observedPlayerRooms = new Dictionary<int, RoomHandler>();
        private readonly Dictionary<int, RoomHandler> activatedPlayerRooms = new Dictionary<int, RoomHandler>();
        private readonly HashSet<RoomHandler> occupiedNetworkRooms = new HashSet<RoomHandler>();
        private readonly HashSet<RoomHandler> awakeNetworkRooms = new HashSet<RoomHandler>();
        // Alive-set convergence (plan V-6 / user ruling #7): the snapshot trim may only
        // trust an empty roster once ObserveNetworkRooms has produced one.  Before the
        // first observation - or while that path is not running - the trim fails open.
        private bool enemyScopeRosterObserved;
        // Revealing a room can reenter the receiver. Reuse one offset table per active depth.
        private readonly List<Dictionary<int, int>> roomPageOffsets = new List<Dictionary<int, int>>();
        private int roomPageDepth;
        private sealed class ClientRoomClearWitness
        {
            public bool seenEnemyCount, sawTerminal;
            public byte lastStamp;
            public int live;
            public uint birthAfterSequence, cycle, lastClearSequence;
        }
        private struct ClientRoomClearBirthStamp
        {
            public int roomKey;
            public bool hasRoom;
            public uint roomBirthSeq, cycle;
        }
        private struct PendingClientRoomClearTerminal : IEquatable<PendingClientRoomClearTerminal>
        {
            public ClientRoomClearBirthStamp stamp;
            public string guid;
            public Vector3 position;
            public bool hostRealBody;

            public bool Equals(PendingClientRoomClearTerminal other)
            {
                return guid == other.guid && hostRealBody == other.hostRealBody && stamp.cycle == other.stamp.cycle
                    && stamp.roomBirthSeq == other.stamp.roomBirthSeq && stamp.hasRoom == other.stamp.hasRoom
                    && (stamp.hasRoom ? stamp.roomKey == other.stamp.roomKey
                        : position.x == other.position.x && position.y == other.position.y);
            }

            public override int GetHashCode()
            {
                int location = stamp.hasRoom ? stamp.roomKey : position.x.GetHashCode() ^ position.y.GetHashCode();
                return location ^ (int)stamp.roomBirthSeq ^ (guid == null ? 0 : guid.GetHashCode());
            }
        }
        private readonly Dictionary<int, ClientRoomClearWitness> clientRoomClearWitnesses = new Dictionary<int, ClientRoomClearWitness>();
        private readonly Dictionary<int, KeyValuePair<int, uint>> clientRoomClearEnemyRooms = new Dictionary<int, KeyValuePair<int, uint>>();
        private readonly Dictionary<int, ClientRoomClearBirthStamp> pendingClientRoomClearBirths = new Dictionary<int, ClientRoomClearBirthStamp>();
        private readonly Queue<PendingClientRoomClearTerminal> pendingClientRoomClearTerminals = new Queue<PendingClientRoomClearTerminal>();
        private readonly HashSet<PendingClientRoomClearTerminal> pendingClientRoomClearKeys = new HashSet<PendingClientRoomClearTerminal>();

        private sealed class RoomsState
        {
            internal readonly Dictionary<int, uint> roomClearTerminalRoomsScratch = new Dictionary<int, uint>();
            // Reusable per-frame scratch (ObserveNetworkRooms runs every frame and
            // used to allocate four collections each time).
            internal readonly Dictionary<int, RoomHandler> scratchCurrentRooms = new Dictionary<int, RoomHandler>();
            internal readonly HashSet<RoomHandler> scratchEnteredRooms = new HashSet<RoomHandler>();
            internal readonly List<RoomHandler> scratchRoomList = new List<RoomHandler>();
            internal readonly List<int> scratchRoomSlots = new List<int>();

            // Why a remote entry was not counted.  The exploration scenario waits on
            // remoteRoomEntries >= 2 and a silent zero is the difference between "the
            // peer never moved" and "we refused to believe it moved".
            internal long roomProbeNoPosition;
            internal long roomProbeFloorMismatch;
            internal long roomProbeStale;
            internal long roomProbeCellInvalid;
            internal long roomEntryNotLiving;
            internal long roomEntryLocalRoom;
            internal float roomEntryDiagAt;
            internal float clientSealDiagAt;
        }

        private readonly RoomsState roomsState = new RoomsState();

        private readonly NetworkRoomApplyLedgerCore networkRoomLedger = new NetworkRoomApplyLedgerCore();
        private readonly Dictionary<int, byte[]> roomStateSendBuffers = new Dictionary<int, byte[]>();
        private bool publishingNetworkRoom;
        private float roomStateTimer;
        private float roomObservationTimer;
        private long remoteRoomEntries;

        internal sealed class NetworkRoom
        {
            public IntVector2 origin;
            public byte flags;
            public byte remoteDoorRevision;
            public byte clearStamp;
            public float? clearEntry;
            public int enemies;
            public uint sequence;
        }

        private void InstallNetworkRoomHooks(Harmony harmony)
        {
            InstallPersonalChallengeRevealHooks(harmony);
            InstallNetworkChallengeRoomHooks(harmony);
            InstallNetworkAdrenalineHooks(harmony);
            InstallForgeHammerHooks(harmony);
            InstallGripMasterBanishHooks(harmony);
            InstallBelloReactionHooks(harmony);
            InstallRoomLightingHooks(harmony);
            InstallRoomMusicHooks(harmony);
            InstallBossMusicHooks(harmony);
            InstallBossWallHooks(harmony);
            Type hooks = typeof(EtgMultiplayerPlugin);
            harmony.Patch(AccessTools.Method(typeof(ChallengeShrineController), "Update"),
                prefix: new HarmonyMethod(hooks.GetMethod("ChallengeShrineUpdatePrefix")));
            PatchRoomHook(harmony, "SetRoomActive", "KeepOccupiedRoomActive");
            PatchRoomHook(harmony, "SealRoom", "ClientRoomMutationGuard");
            PatchRoomHook(harmony, "UnsealRoom", "ClientRoomMutationGuard");
            PatchRoomHook(harmony, "OnBecameInvisible", "KeepOccupiedRoomVisible");
            PatchRoomHook(harmony, "PlayerExit", "KeepOccupiedRoomVisible");
            PatchRoomHook(harmony, "WillSealOnEntry", "ClientWillSealOnEntry");
            PatchRoomHook(harmony, "RegisterEnemy", "BeginRoomClearCombat");
            PatchRoomHook(harmony, "NotifyPlayerRoomCleared", "SettleRoomClearSeats");
            try
            {
                harmony.Patch(AccessTools.Method(typeof(ObjectVisibilityManager), "ToggleRenderers"),
                    prefix: new HarmonyMethod(hooks.GetMethod("NativeRoomVisibilityEngagementGuard")));
            }
            catch (Exception e) { LogBoth("Room visibility engagement hook failed: " + e.Message); }
            // #111: a client replica can be revealed by a native scene coroutine before its own
            // Start() ran, and AcquireRenderers dereferences the null owner.
            try
            {
                harmony.Patch(AccessTools.Method(typeof(ObjectVisibilityManager), "ChangeToVisibility"),
                    prefix: new HarmonyMethod(hooks.GetMethod("NativeRoomVisibilityOwnerPrefix")));
            }
            catch (Exception e) { LogBoth("Room visibility owner hook failed: " + e.Message); }
            try
            {
                harmony.Patch(typeof(GameManager).GetMethod("IsAnyPlayerInRoom"),
                    postfix: new HarmonyMethod(hooks.GetMethod("RemoteRoomOccupancyPostfix")));
            }
            catch (Exception e) { LogBoth("IsAnyPlayerInRoom hook failed: " + e.Message); }
            // Issue #21 取证：房间处理 gate 的四个真实分支。
            // HandleRoomProcessing 前/后记录"确实进入了原生房间处理"；但原生前门
            // 的真实判定不是 CurrentLevelOverrideState，而是 BraveUtility.isLoadingLevel
            // 与 GameManager.IsLoadingLevel 这两个加载态 —— 见 diagnostics partial 里
            // 记录的 Cecil 事实。PlayerEnter/PlayerExit 的 prefix 只记录调用来源，
            // 返回 void，不跳过原生方法体，也不改变其异常与返回值语义。
            InstallRoomProcessingGateHooks(harmony);
            try
            {
                PatchRoomHook(harmony, "PlayerEnter", "PlayerEnterTransitionPrefix");
                PatchRoomHook(harmony, "PlayerExit", "PlayerExitTransitionPrefix");
            }
            catch (Exception e) { LogBoth("Room transition observation hook failed: " + e.Message); }
            try
            {
                harmony.Patch(AccessTools.Method(typeof(RoomHandler), "HandleRoomAction"),
                    prefix: new HarmonyMethod(hooks.GetMethod("RemoteEntrySealGuard")));
            }
            catch (Exception e) { LogBoth("HandleRoomAction hook failed: " + e.Message); }
            try
            {
                // OnEntered is protected: plain GetMethod only sees public
                // members and returns null here.
                MethodInfo entered = AccessTools.Method(typeof(RoomHandler), "OnEntered");
                remoteRoomEntryPhysicsReady = false;
                if (entered != null)
                {
                    HarmonyMethod prefix = new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredScopePrefix"));
                    prefix.priority = Priority.First;
                    harmony.Patch(entered, prefix: prefix,
                        postfix: new HarmonyMethod(hooks.GetMethod("ClientRoomEnteredPostfix")),
                        transpiler: new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredPhysicsTranspiler")),
                        finalizer: new HarmonyMethod(hooks.GetMethod("RemoteRoomEnteredScopeFinalizer")),
                        ilmanipulator: null);
                    remoteRoomEntryPhysicsReady = true;
                    LogBoth("Native remote room entry scope/physics isolation installed.");
                }
                else LogBoth("OnEntered hook target missing");
            }
            catch (Exception e) { LogBoth("OnEntered hook failed: " + e.Message); }
            foreach (Type type in new Type[] { typeof(GenericIntroDoer), typeof(GatlingGullIntroDoer) })
            {
                try
                {
                    harmony.Patch(AccessTools.Method(type, "HandlePlayerWalkIn"),
                        prefix: new HarmonyMethod(hooks.GetMethod("RemoteBossWalkInGuard")));
                }
                catch (Exception e) { LogBoth("Intro hook failed for " + type.Name + ": " + e.Message); }
            }
            harmony.Patch(AccessTools.Method(typeof(RoomHandler), "TriggerReinforcementLayer"),
                postfix: new HarmonyMethod(hooks, "YellowChamberReinforcementPostfix"));
            InstallRoomTilemapPhysicsHooks(harmony);
            LogBoth("Per-room authority and remote room activation hooks applied.");
        }

        // R6-P13b (plan 9.4 step 6) was designed to index interactable registrations by
        // patching RoomHandler.RegisterInteractable / DeregisterInteractable.  Measured on
        // this build, Harmony refuses BOTH entry points ("IL Compile Error"), logged as
        //   Interactable registration index patch failed: RegisterInteractable(IPlayerInteractable) -> IL Compile Error
        //   Interactable registration index patch failed: DeregisterInteractable(IPlayerInteractable) -> IL Compile Error
        // so no index can be maintained from them.  The patch attempt and the field counters
        // that measure the walk it was meant to replace are recorded in
        // build/next-round/r6-p13b-interactable-index-20260914/; the detach path therefore
        // keeps the walk and reports its real cost (rooms scanned / rooms avoided).

        // Issue #21: HandleRoomProcessing 需要 prefix + postfix 成对安装，形状和
        // PatchRoomHook 的单 prefix 不同，所以走独立入口 —— 但安装证据一视同仁，
        // 两个 patch 都回读补丁表确认真的挂上去了才记录 OK。
        private void InstallRoomProcessingGateHooks(Harmony harmony)
        {
            try
            {
                MethodInfo processing = AccessTools.Method(typeof(PlayerController), "HandleRoomProcessing");
                if (processing == null)
                {
                    LogBoth("room hook installed: HandleRoomProcessing FAILED targetFound=false");
                    return;
                }
                MethodInfo enter = typeof(EtgMultiplayerPlugin).GetMethod(
                    "RoomProcessingEnterPrefix", RoomHookHandlerBinding);
                MethodInfo exit = typeof(EtgMultiplayerPlugin).GetMethod(
                    "RoomProcessingExitPostfix", RoomHookHandlerBinding);
                MethodInfo fin = typeof(EtgMultiplayerPlugin).GetMethod(
                    "RoomProcessingFinalizer", RoomHookHandlerBinding);
                if (enter == null || exit == null || fin == null)
                {
                    LogBoth("room hook installed: HandleRoomProcessing FAILED prefixFound="
                        + (enter != null) + " postfixFound=" + (exit != null)
                        + " finalizerFound=" + (fin != null));
                    return;
                }
                harmony.Patch(processing,
                    prefix: new HarmonyMethod(enter),
                    postfix: new HarmonyMethod(exit),
                    finalizer: new HarmonyMethod(fin));
                LogRoomHookInstalled(harmony, processing, enter, "prefix");
                LogRoomHookInstalled(harmony, processing, exit, "postfix");
                LogRoomHookInstalled(harmony, processing, fin, "finalizer");
            }
            catch (Exception e) { LogBoth("HandleRoomProcessing hook failed: " + e.Message); }
        }

        // Issue #21: Type.GetMethod(string) 的默认重载只匹配 public 实例/静态方法。
        // 本 partial 里新增的四个取证 handler 全部是 internal static，用默认重载
        // 会返回 null，补丁被下面这条 "target missing" 静默跳过 —— 那正是本轮要
        // 修掉的假接线。这里显式绑定可见性，并且在安装后回读 Harmony 的补丁表，
        // 把"handler 真的挂上去了"变成可观测事实而不是一次编译通过。
        private const BindingFlags RoomHookHandlerBinding =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

        private void PatchRoomHook(Harmony harmony, string targetName, string handlerName)
        {
            try
            {
                MethodInfo target = AccessTools.Method(typeof(RoomHandler), targetName);
                MethodInfo handler = typeof(EtgMultiplayerPlugin).GetMethod(handlerName, RoomHookHandlerBinding);
                if (target == null || handler == null)
                {
                    LogBoth("Room hook " + targetName + " target missing handler=" + handlerName
                        + " targetFound=" + (target != null) + " handlerFound=" + (handler != null));
                    return;
                }
                harmony.Patch(target, prefix: new HarmonyMethod(handler));
                LogRoomHookInstalled(harmony, target, handler, "prefix");
            }
            catch (Exception e) { LogBoth("Room hook " + targetName + " failed: " + e.Message); }
        }

        // 安装证据必须同时满足三条，缺一条都不算：
        //   1) 补丁表里那一条的 owner 就是本次这个 Harmony 实例（不是别的 owner 装的）；
        //   2) PatchMethod 的 DeclaringType 是 EtgMultiplayerPlugin（同名他者不算）；
        //   3) PatchMethod 与解析到的 handler 元数据 token 一致（参数签名也同）。
        // 只按方法名匹配会把"同名但来自别处/别人装的补丁"计成自己的安装证据。
        private void LogRoomHookInstalled(Harmony harmony, MethodBase target, MethodInfo handler, string kind)
        {
            try
            {
                Patches info = Harmony.GetPatchInfo(target);
                ReadOnlyCollection<Patch> list = null;
                if (info != null)
                {
                    if (kind == "postfix") list = info.Postfixes;
                    else if (kind == "finalizer") list = info.Finalizers;
                    else list = info.Prefixes;
                }
                string owner = harmony == null ? null : harmony.Id;
                int exact = 0;
                int foreignSameName = 0;
                int foreignOwner = 0;
                if (list != null)
                {
                    for (int i = 0; i < list.Count; i++)
                    {
                        Patch patch = list[i];
                        MethodInfo patchMethod = patch.PatchMethod;
                        bool sameName = patchMethod != null && handler != null
                            && patchMethod.Name == handler.Name;
                        bool sameOwner = owner != null && patch.owner == owner;
                        if (sameName && sameOwner && IsSameHandler(patchMethod, handler)) exact++;
                        else if (sameName && !sameOwner) foreignOwner++;
                        else if (sameName) foreignSameName++;
                    }
                }
                LogBoth("room hook installed: " + target.Name + " " + kind + "=" + handler.Name
                    + " exact=" + exact
                    + " foreignSameName=" + foreignSameName
                    + " foreignOwner=" + foreignOwner
                    + " declared=" + ((list == null) ? 0 : list.Count));
            }
            catch (Exception e) { LogBoth("room hook readback failed: " + e.Message); }
        }

        private static bool IsSameHandler(MethodInfo a, MethodInfo b)
        {
            if (a == null || b == null) return false;
            if (a.DeclaringType != typeof(EtgMultiplayerPlugin)) return false;
            if (a.DeclaringType != b.DeclaringType) return false;
            if (a.MetadataToken != b.MetadataToken) return false;
            ParameterInfo[] pa = a.GetParameters();
            ParameterInfo[] pb = b.GetParameters();
            if (pa.Length != pb.Length) return false;
            for (int i = 0; i < pa.Length; i++)
                if (pa[i].ParameterType != pb[i].ParameterType) return false;
            return true;
        }

        private static int NetworkRoomKey(IntVector2 origin)
        {
            return (origin.x << 16) | (origin.y & 65535);
        }

        // 0 = no remote seal observed; odd = suppressed physical seal; even = released.
        // Persist the revision in the periodic snapshot: it also carries a seal/open pair
        // whose immediate publications were both lost. Repeated native no-ops don't advance it.
        private void SetRemoteEntryDoorSealed(RoomHandler room, bool sealedNow)
        {
            byte previous;
            remoteEntryDoorRevisions.TryGetValue(room, out previous);
            if (((previous & 1) != 0) == sealedNow) return;
            remoteEntryDoorRevisions[room] = previous == byte.MaxValue ? (byte)2 : (byte)(previous + 1);
        }

        // While the host forwards a REMOTE player's room entry (to spawn that
        // room's enemies/reinforcements), the native ON_ENTER_WITH_ENEMIES
        // chain would also seal the room - locking the host out of a room
        // they never entered.  Sealing must only happen for a player who is
        // actually inside; other entry events (waves, music, encounter
        // tracking) still run for the remote entry.
        public static bool RemoteEntrySealGuard(RoomHandler __instance,
            RoomEventTriggerAction action)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsSyntheticRemoteRoomEvent()) return true;
            if (action != RoomEventTriggerAction.SEAL_ROOM) return true;
            GameManager gm = GameManager.Instance;
            PlayerController local = gm == null ? null : gm.PrimaryPlayer;
            if (plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == __instance
                && plugin.ResolveFootprintRoom(SampleRoomFootprint(local), null) == __instance) return true;
            plugin.SetRemoteEntryDoorSealed(__instance, true);
            plugin.PublishNetworkRoom(__instance);
            plugin.LogBoth("Remote entry did not seal " + __instance.GetRoomName()
                + " for the local player.");
            return false;  // suppress sealing only; keep the rest of the native event pass
        }

        public static bool ClientRoomMutationGuard(RoomHandler __instance, MethodBase __originalMethod)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient
                && __originalMethod != null && __originalMethod.Name == "SealRoom")
                return RemoteEntrySealGuard(__instance, RoomEventTriggerAction.SEAL_ROOM);
            return plugin == null || !plugin.sessionStarted || !plugin.IsClient || plugin.networkRoomLedger.IsApplying;
        }

        public static void KeepOccupiedRoomActive(RoomHandler __instance, ref bool active)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted && plugin.awakeNetworkRooms.Contains(__instance))
                active = true;
        }

        // Issue #21: 同一个 handler 装在 PlayerExit 与 OnBecameInvisible 两个目标上，
        // 两者的原生语义并不相同 —— PlayerExit 本身不是 visibility setter。
        // 所以这里只记「本 prefix 拦下了这次原生调用」，并按 __originalMethod
        // 分开计数；不声称原生一定会把房间标成 VISITED。
        public static bool KeepOccupiedRoomVisible(RoomHandler __instance, MethodBase __originalMethod)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient) return true;
            foreach (Peer peer in plugin.remotePlayers.Values)
            {
                if (plugin.ResolveRemoteRoom(peer) == __instance)
                {
                    NoteVisibilitySuppressed(plugin, __instance, peer.assignedSlot, __originalMethod);
                    return false;
                }
            }
            return true;
        }

        // 诊断发射的守卫：把"计数 + 记录"整块包住，任何失败都不得传播到原生
        // prefix 的返回值路径。这是产品代码，离线夹具会真调用它做正负控
        // （注入 RecordRoomVisibility 失败，验原返回值/原异常不变）。
        private static void NoteVisibilitySuppressed(EtgMultiplayerPlugin plugin, RoomHandler room,
            int peerSlot, MethodBase original)
        {
            try
            {
                if (plugin == null || !plugin.RoomVisibilityDiagnosticsEnabled) return;
                string target = original == null ? "unknown" : original.Name;
                plugin.roomVisCounters.NoteSuppression(target);
                EtgMultiplayerPlugin.TryRecordRoomVisibility(plugin, "suppressed",
                    "on=" + target + " room=" + SafeRoomName(room) + " peerSlot=" + peerSlot);
            }
            catch (Exception) { }
        }

        public static void RemoteRoomOccupancyPostfix(RoomHandler room, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result && plugin != null && plugin.sessionStarted && !plugin.IsClient)
            {
                __result = plugin.occupiedNetworkRooms.Contains(room);
                // IsAnyPlayerInRoom 是产品**主动谎报**"房里有玩家"的出口
                // （HandleRoomProcessing 的 59 个调用点里 0 次调用它）。
                if (__result && plugin.RoomVisibilityDiagnosticsEnabled)
                {
                    plugin.roomVisCounters.NoteForcedOccupancy();
                    EtgMultiplayerPlugin.TryRecordRoomVisibility(plugin, "occupancy-forced",
                        "room=" + SafeRoomName(room) + " src=occupiedNetworkRooms");
                }
            }
        }

        // DungeonDoorController.Open / CheckForPlayerCollision ask about either side
        // before entry. This is an authored prediction, not the host's current door bit.
        public static bool ClientWillSealOnEntry(RoomHandler __instance, ref bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted
                || plugin.networkRoomLedger.IsApplying) return true;
            if (plugin.BossAssemblyHolding(__instance)) { __result = false; return false; }
            NetworkRoom state;
            if (!plugin.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out state))
                return true;  // no authoritative data yet: keep native behavior
            __result = RoomEntrySealRules.WillSealOnEntry(__instance, state.enemies > 0);
            return false;
        }

        // OnEntered processes the events directly, not through WillSealOnEntry.
        // Native client door mutations are blocked; apply only the occupant's entry.
        public static void ClientRoomEnteredPostfix(RoomHandler __instance, PlayerController p)
        {
            EtgMultiplayerPlugin plugin = Instance;
            GameManager gm = GameManager.Instance;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && plugin.hosting
                && plugin.IsLivingLocalRoomOccupant(p)
                && plugin.ResolveFootprintRoom(SampleRoomFootprint(p), null) == __instance)
            {
                plugin.AdoptSilentBossRoomOnHostJoin(__instance);
                if (!IsPermanentSecretRoom(__instance) && plugin.ghostExploredRooms.Add(__instance))
                    plugin.PublishNetworkRoom(__instance);
            }
            if (plugin == null || !plugin.IsClient || !plugin.sessionStarted || plugin.networkRoomLedger.IsApplying
                || p == null || gm == null || gm.PrimaryPlayer != p || p.CurrentRoom != __instance) return;
            if (gm.Dungeon != null && gm.Dungeon.data != null && gm.Dungeon.data.rooms != null)
            {
                bool wasApplying = plugin.networkRoomLedger.BeginApply();
                try
                {
                    List<RoomHandler> allRooms = gm.Dungeon.data.rooms;
                    for (int i = 0; i < allRooms.Count; i++)
                    {
                        RoomHandler other = allRooms[i];
                        if (other != null && other != __instance && other.IsSealed)
                        {
                            try
                            {
                                if (other.npcSealState != RoomHandler.NPCSealState.SealNone)
                                    other.npcSealState = RoomHandler.NPCSealState.SealNone;
                                other.UnsealRoom();
                            }
                            catch (Exception e) { plugin.LogBoth("Client vacated-room unseal on entry failed: " + e.Message); }
                        }
                    }
                }
                finally { plugin.networkRoomLedger.RestoreApply(wasApplying); }
            }
            plugin.clientRoomEntryDoors.BeginEntry(__instance);
            NetworkRoom state;
            if (plugin.networkRooms.TryGetValue(NetworkRoomKey(__instance.area.basePosition), out state))
            {
                plugin.clientRoomEntryDoors.RememberEntryBaseline(state); // Don't replay a release from before this entry.
                plugin.SealClientEnteredRoom(__instance, state);
            }
        }

        public static bool RemoteBossWalkInGuard(Component __instance)
        {
            if (Instance == null || !Instance.sessionStarted) return true;
            // Boarding already assigned and acknowledged the native landing. Four
            // Pillars owns its intro at room level, not on any individual AIActor.
            return !Instance.IsSyntheticRemoteRoomEvent()
                && !Instance.BossAssemblyOwnsArrival(BossIntroRoom(__instance));
        }



        private static bool UpdateChallengeShrineRoom(RoomHandler room, ref float noEnemySealTime)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.ShrineAuthorityOn()) return true;
            if (plugin.IsClient || !room.IsSealed) return false;

            PlayerController local = GameManager.Instance.PrimaryPlayer;
            bool occupied = plugin.IsLivingLocalRoomOccupant(local) && local.CurrentRoom == room;
            if (!occupied)
                foreach (Peer peer in plugin.remotePlayers.Values)
                    if (plugin.ResolveRemoteRoom(peer) == room)
                    {
                        occupied = true;
                        break;
                    }

            ChallengeShrineSealTimer.Tick(room, occupied, ref noEnemySealTime);
            return false;
        }

        private RoomHandler ResolveRemoteRoom(Peer peer)
        {
            PlayerVitals vitals;
            if (!playerVitals.TryGetValue(peer.assignedSlot, out vitals) || (vitals.flags & 1) != 0
                || (vitals.health <= 0f && vitals.armor <= 0f))
            {
                peer.remoteOccupiedRoom = null;
                return null;
            }
            if (!peer.hasPos)
            {
                peer.remoteOccupiedRoom = null;
                roomsState.roomProbeNoPosition++;
                return null;
            }
            // Same convention the combat and lifecycle paths use: the host tracks
            // the floor generation in hostFloorCounter, a client tracks its own in
            // myFloor (hostFloorCounter stays 0 there, so comparing against it
            // rejected every peer on a client).
            int expectedFloor = IsClient ? myFloor : hostFloorCounter;
            if (peer.floor != expectedFloor)
            {
                peer.remoteOccupiedRoom = null;
                roomsState.roomProbeFloorMismatch++;
                return null;
            }
            if (Time.unscaledTime - peer.lastPacketTime > 1.5f)
            {
                peer.remoteOccupiedRoom = null;
                roomsState.roomProbeStale++;
                return null;
            }
            if (peer.remoteOccupiedFloor != expectedFloor) peer.remoteOccupiedRoom = null;
            peer.remoteOccupiedFloor = expectedFloor;
            peer.remoteOccupiedRoom = ResolveFootprintRoom(peer.roomFootprint, peer.remoteOccupiedRoom);
            if (peer.remoteOccupiedRoom == null) roomsState.roomProbeCellInvalid++;
            return peer.remoteOccupiedRoom;
        }

        private void ObserveNetworkRooms()
        {
            GameManager gm = GameManager.Instance;
            occupiedNetworkRooms.Clear();
            awakeNetworkRooms.Clear();
            RoomHandler visibleLocal = gm.PrimaryPlayer.CurrentRoom;
            RoomHandler local = IsLivingLocalRoomOccupant(gm.PrimaryPlayer)
                ? ResolveFootprintRoom(SampleRoomFootprint(gm.PrimaryPlayer), visibleLocal) : null;
            if (local != null) gunSoulVisitedRooms.Add(local);
            if (local != null) occupiedNetworkRooms.Add(local);
            Dictionary<int, RoomHandler> current = roomsState.scratchCurrentRooms;
            current.Clear();
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                RoomHandler room = ResolveRemoteRoom(pair.Value);
                if (room == null) continue;
                gunSoulVisitedRooms.Add(room);
                current[pair.Key] = room;
                occupiedNetworkRooms.Add(room);
            }
            foreach (RoomHandler room in occupiedNetworkRooms)
            {
                if (!IsPermanentSecretRoom(room) && ghostExploredRooms.Add(room)) PublishNetworkRoom(room);
                awakeNetworkRooms.Add(room);
                foreach (RoomHandler neighbor in room.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            // A local corpse can still own the camera, but it is not a living
            // occupant and must not suppress the survivor's entry/exit events.
            if (visibleLocal != null)
            {
                awakeNetworkRooms.Add(visibleLocal);
                foreach (RoomHandler neighbor in visibleLocal.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            foreach (RoomHandler room in awakeNetworkRooms) room.SetRoomActive(true);
            // Alive-set convergence: only now is the roster a real answer, so only now may
            // the snapshot trim act on an empty one (see ShouldSyncEnemy).
            enemyScopeRosterObserved = true;
            roomsState.scratchRoomList.Clear();
            foreach (RoomHandler previous in observedPlayerRooms.Values)
                if (!occupiedNetworkRooms.Contains(previous) && !roomsState.scratchRoomList.Contains(previous))
                    roomsState.scratchRoomList.Add(previous);
            if (roomsState.scratchRoomList.Count > 0)
            {
                networkRoomLedger.EnterRemoteEntry();
                try
                {
                    for (int i = 0; i < roomsState.scratchRoomList.Count; i++)
                        NativeRoomExited.Invoke(roomsState.scratchRoomList[i], new object[] { gm.PrimaryPlayer });
                }
                finally { networkRoomLedger.LeaveRemoteEntry(); }
            }
            HashSet<RoomHandler> entered = roomsState.scratchEnteredRooms;
            entered.Clear();
            foreach (KeyValuePair<int, RoomHandler> pair in current)
            {
                RoomHandler previous;
                bool changed = !activatedPlayerRooms.TryGetValue(pair.Key, out previous) || previous != pair.Value;
                PlayerVitals vitals;
                bool living = playerVitals.TryGetValue(pair.Key, out vitals) && (vitals.flags & 1) == 0;
                if (!living) roomsState.roomEntryNotLiving++;
                else if (pair.Value == local) roomsState.roomEntryLocalRoom++;
                if (changed && living && pair.Value != local && !BossAssemblyHolding(pair.Value) && entered.Add(pair.Value))
                {
                    // Forward native events, but never retarget local physics,
                    // player room/body/camera-cell, or position to a remote room.
                    Vector2? previousCenter = remoteRoomEnterCenter;
                    Peer entrant;
                    remoteRoomEnterCenter = remotePlayers.TryGetValue(pair.Key, out entrant) && entrant.hasPos
                        ? (Vector2?)((Vector2)entrant.netPos) : null;
                    try { InvokeRemoteRoomEntered(pair.Value, gm.PrimaryPlayer); }
                    finally { remoteRoomEnterCenter = previousCenter; }
                    remoteRoomEntries++;
                    LogBoth("Remote slot " + pair.Key + " entered " + pair.Value.GetRoomName());
                }
                else if (remoteRoomEntries == 0 && Time.unscaledTime - roomsState.roomEntryDiagAt > 2f)
                {
                    roomsState.roomEntryDiagAt = Time.unscaledTime;
                    LogBoth("room entry diag: slot=" + pair.Key + " changed=" + changed + " living=" + living
                        + " local=" + (pair.Value == local) + " boss=" + BossAssemblyHolding(pair.Value)
                        + " seen=" + entered.Contains(pair.Value) + " tracked=" + activatedPlayerRooms.Count
                        + " probe[noPos=" + roomsState.roomProbeNoPosition + " floor=" + roomsState.roomProbeFloorMismatch
                        + " stale=" + roomsState.roomProbeStale + " cell=" + roomsState.roomProbeCellInvalid
                        + "] notLiving=" + roomsState.roomEntryNotLiving + " localRoom=" + roomsState.roomEntryLocalRoom
                        + " entries=" + remoteRoomEntries);
                }
                if (living && !BossAssemblyHolding(pair.Value))
                {
                    activatedPlayerRooms[pair.Key] = pair.Value;
                    TickRemoteRoomEvents(pair.Key, pair.Value);
                    ActivateRemoteBossZone(pair.Key, pair.Value);
                }
            }
            observedPlayerRooms.Clear();
            foreach (KeyValuePair<int, RoomHandler> pair in current) observedPlayerRooms[pair.Key] = pair.Value;
            roomsState.scratchRoomSlots.Clear();
            foreach (int slot in activatedPlayerRooms.Keys) roomsState.scratchRoomSlots.Add(slot);
            for (int i = 0; i < roomsState.scratchRoomSlots.Count; i++)
                if (!current.ContainsKey(roomsState.scratchRoomSlots[i])) activatedPlayerRooms.Remove(roomsState.scratchRoomSlots[i]);
            ReplayDeferredRoomEngagement();
        }

        private void TickRemoteRoomEvents(int slot, RoomHandler room)
        {
            SpeculativeRigidbody body;
            List<RoomEventTriggerArea> areas = (List<RoomEventTriggerArea>)NativeRoomTriggerAreas.GetValue(room);
            if (remoteTargetBodies.TryGetValue(slot, out body) && body != null && areas != null)
            {
                IntVector2 cell = body.UnitCenter.ToIntVector2(VectorConversions.Floor);
                bool enteredRemoteScope = false;
                try
                {
                    for (int i = 0; i < areas.Count; i++)
                        if (areas[i].triggerCells.Contains(cell))
                            for (int eventIndex = 0; eventIndex < areas[i].events.Count; eventIndex++)
                                if (!(areas[i].events[eventIndex] is ArtfulDodgerCameraManipulator))
                                {
                                    if (!enteredRemoteScope)
                                    {
                                        networkRoomLedger.EnterRemoteEntry();
                                        enteredRemoteScope = true;
                                    }
                                    areas[i].events[eventIndex].Trigger(i);
                                }
                }
                finally
                {
                    if (enteredRemoteScope) networkRoomLedger.LeaveRemoteEntry();
                }
            }
            PlayerController local = GameManager.Instance.PrimaryPlayer;
            if (room == local.CurrentRoom && IsLivingLocalRoomOccupant(local)) return;
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            if (enemies != null)
                for (int i = enemies.Count - 1; i >= 0; i--)
                    if (enemies[i] == null) enemies.RemoveAt(i);
            byte remoteDoorRevision;
            remoteEntryDoorRevisions.TryGetValue(room, out remoteDoorRevision);
            if ((room.IsSealed || (remoteDoorRevision & 1) != 0)
                && room.npcSealState != RoomHandler.NPCSealState.SealAll
                && !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                && room.numberOfTimedWavesOnDeck <= 0
                && (room.area.IsProceduralRoom || room.area.runtimePrototypeData.DoesUnsealOnClear()))
            {
                // V-1 遗留③：清场打点。帧序列只有 ms、没有事件时间戳，"清场后是否回落"无法对齐；
                // 这一行让 `frame-events-*.csv` 里出现 `room-clear <房名>`，与帧序列同一时间轴。
                MarkFrameEvent("room-clear " + RoomName(room));
                room.UnsealRoom();
            }
        }

        private static readonly FieldInfo GenericIntroIsRunningField =
            AccessTools.Field(typeof(GenericIntroDoer), "m_isRunning");
        private static readonly FieldInfo GenericIntroWalkInField =
            AccessTools.Field(typeof(GenericIntroDoer), "m_hasTriggeredWalkIn");
        private readonly HashSet<int> hostTriggeredBossIntros = new HashSet<int>();

        private void ActivateRemoteBossZone(int slot, RoomHandler room)
        {
            if (room == null || GameManager.Instance.PreventPausing || BossAssemblyHolding(room)
                || IsBossIntroPending(room)) return;
            SpeculativeRigidbody target;
            if (!remoteTargetBodies.TryGetValue(slot, out target) || target == null) return;
            Vector2 position = target.UnitCenter;
            if (room.bossTriggerZones != null)
            {
                foreach (BossTriggerZone zone in room.bossTriggerZones)
                {
                    if (zone == null || zone.HasTriggered || zone.specRigidbody == null) continue;
                    Vector2 min = zone.specRigidbody.UnitBottomLeft, max = zone.specRigidbody.UnitTopRight;
                    if (position.x < min.x || position.x > max.x || position.y < min.y || position.y > max.y) continue;
                    foreach (EnemyState state in enemyStates.Values)
                    {
                        AIActor actor = state.actor;
                        if (actor == null || actor.ParentRoom != room) continue;
                        if (hostTriggeredBossIntros.Contains(actor.GetInstanceID())) continue;
                        GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                        if (intro == null || intro.triggerType != GenericIntroDoer.TriggerType.BossTriggerZone) continue;
                        ObjectVisibilityManager visibility = intro.GetComponent<ObjectVisibilityManager>();
                        if (visibility != null) visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT);
                        networkRoomLedger.EnterRemoteEntry();
                        hostTriggeredBossIntros.Add(actor.GetInstanceID());
                        try
                        {
                            PlayerController hp = GameManager.Instance.PrimaryPlayer;
                            if (hp == null || hp.CurrentRoom != room || localDowned) intro.SkipWalkIn();
                            intro.TriggerSequence(hp);
                            zone.HasTriggered = true;
                        }
                        finally { networkRoomLedger.LeaveRemoteEntry(); }
                        break;
                    }
                }
            }
            // #9/#18: When a client enters a boss room first (e.g. R&G Dept 4.5 floor Helicopter
            // or multi-phase boss room when host is downed), trigger any PlayerEnteredRoom / unstarted
            // GenericIntroDoer so the boss wakes up instead of standing frozen.
            if (room.area != null && room.area.PrototypeRoomCategory == PrototypeDungeonRoom.RoomCategory.BOSS)
            {
                foreach (EnemyState state in enemyStates.Values)
                {
                    AIActor actor = state.actor;
                    if (actor == null || actor.ParentRoom != room || actor.IsGone
                        || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                    if (hostTriggeredBossIntros.Contains(actor.GetInstanceID())) continue;
                    GenericIntroDoer intro = actor.GetComponent<GenericIntroDoer>();
                    if (intro == null) continue;
                    bool isRunning = GenericIntroIsRunningField != null && (bool)GenericIntroIsRunningField.GetValue(intro);
                    bool walkedIn = GenericIntroWalkInField != null && (bool)GenericIntroWalkInField.GetValue(intro);
                    SpecificIntroDoer specific = actor.GetComponent<SpecificIntroDoer>();
                    bool specFinished = specific != null && specific.IsIntroFinished;
                    if (isRunning || walkedIn || specFinished || hostTriggeredBossIntros.Contains(actor.GetInstanceID()))
                        continue;
                    bool isHeli = actor.GetComponent<HelicopterIntroDoer>() != null;
                    bool isMultiPhase = actor.GetComponent<MetalGearRatIntroDoer>() != null
                        || actor.GetComponent<MegalichIntroDoer>() != null
                        || actor.GetComponent<InfinilichIntroDoer>() != null
                        || actor.GetComponent<AdvancedDraGunIntroDoer>() != null;
                    if (!isHeli && !(isMultiPhase && localDowned)) continue;
                    ObjectVisibilityManager visibility = intro.GetComponent<ObjectVisibilityManager>();
                    if (visibility != null) visibility.ChangeToVisibility(RoomHandler.VisibilityStatus.CURRENT);
                    networkRoomLedger.EnterRemoteEntry();
                    hostTriggeredBossIntros.Add(actor.GetInstanceID());
                    try
                    {
                        PlayerController hp = GameManager.Instance.PrimaryPlayer;
                        if (hp == null || hp.CurrentRoom != room || localDowned) intro.SkipWalkIn();
                        intro.TriggerSequence(hp);
                    }
                    finally { networkRoomLedger.LeaveRemoteEntry(); }
                    break;
                }
            }
        }

        private static void YellowChamberReinforcementPostfix(RoomHandler __instance, bool __result)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (!__result || plugin == null || plugin.IsClient || !plugin.hosting || !plugin.sessionStarted) return;
            plugin.HostYellowChamberWave(__instance).Ended = true;
        }

        private RoomItemFloorSentinelsCore.YellowChamberWave HostYellowChamberWave(RoomHandler room)
        {
            if (roomItemFloors.EnterYellowChamberFloor(hostFloorCounter)) remoteYellowChamberCharmed.Clear();
            return roomItemFloors.YellowChamberWaveFor(NetworkRoomKey(room.area.basePosition));
        }

        private int LiveRoomClearEnemies(RoomHandler room)
        {
            List<AIActor> enemies = room.GetActiveEnemies(RoomHandler.ActiveEnemyType.All);
            int live = 0, pendingReinforcements = 0;
            RoomItemFloorSentinelsCore.YellowChamberWave firstWave = null;
            int present = 0, eligible = 0;
            for (int index = 0; enemies != null && index < enemies.Count; index++)
            {
                AIActor actor = enemies[index];
                if (actor == null || actor.IgnoreForRoomClear
                    || actor.healthHaver == null || actor.healthHaver.IsDead) continue;
                if (actor.IsGone)
                {
                    if (actor.IsInReinforcementLayer) pendingReinforcements++;
                    continue;
                }
                if (live == 0 && !IsClient) firstWave = HostYellowChamberWave(room);
                if (firstWave != null && firstWave.Registering
                    && firstWave.Observe(actor.GetInstanceID(), actor.IsInReinforcementLayer))
                {
                    present++;
                    if (actor.IsNormalEnemy && !actor.healthHaver.IsBoss && !actor.IsHarmlessEnemy) eligible++;
                }
                live++;
            }
            if (firstWave != null && firstWave.Registering)
            {
                if (present == 0 || present < firstWave.Members.Count) firstWave.Ended = true;
                else if (eligible >= 2) firstWave.Ready = true;
            }
            if (!IsClient && live == 0) roomItemFloors.NoteYellowChamberRoomEmpty(NetworkRoomKey(room.area.basePosition));
            return live + pendingReinforcements;
        }

        private static void BeginRoomClearCombat(RoomHandler __instance, AIActor __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            HostRoomClear clear;
            if (plugin != null && plugin.sessionStarted && !plugin.IsClient && !__0.IgnoreForRoomClear
                && plugin.hostRoomClears.TryGetValue(__instance, out clear)) clear.settled = false;
        }

        private static bool SettleRoomClearSeats(RoomHandler __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted) return true;
            if (plugin.IsClient) return false;
            HostRoomClear clear;
            if (!plugin.hostRoomClears.TryGetValue(__instance, out clear))
                plugin.hostRoomClears.Add(__instance, clear = new HostRoomClear());
            if (clear.settled) return false;

            PlayerController player = GameManager.Instance.PrimaryPlayer;
            int seats = plugin.IsLivingLocalRoomOccupant(player) && player.CurrentRoom == __instance ? 1 : 0;
            foreach (KeyValuePair<int, Peer> remote in plugin.remotePlayers)
                if (plugin.ResolveRemoteRoom(remote.Value) == __instance) seats |= 1 << remote.Key;
            clear.pendingSeats = (byte)seats;
            clear.hostEntry = (seats & 1) != 0 ? player.RealtimeEnteredCurrentRoom : 0f;
            clear.pending = __instance.numberOfTimedWavesOnDeck > 0 || __instance.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            if (clear.pending) return false;
            plugin.FinishRoomClear(__instance, clear);
            return (seats & 1) != 0;
        }

        private void FinishRoomClear(RoomHandler room, HostRoomClear clear)
        {
            int cycle = (clear.stamp >> 4) % 15 + 1;
            clear.stamp = (byte)((cycle << 4) | clear.pendingSeats);
            clear.pending = false;
            clear.settled = true;
            RecordRoomClearOwners(room, clear.stamp, networkRoomLedger.PeekNextHostSequence());
            PublishNetworkRoom(room);
        }

        private void SettlePendingRoomClear(RoomHandler room)
        {
            HostRoomClear clear;
            if (!hostRoomClears.TryGetValue(room, out clear) || !clear.pending || room.numberOfTimedWavesOnDeck > 0
                || room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)) return;
            FinishRoomClear(room, clear);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            if ((clear.stamp & 1) != 0 && IsLivingLocalRoomOccupant(player) && player.CurrentRoom == room
                && player.RealtimeEnteredCurrentRoom == clear.hostEntry) player.OnRoomCleared();
        }

        private byte[] BuildRoomStatePacket(List<RoomHandler> rooms, int start, int count, uint sequence,
            bool reuseBuffer = false, RoomHandler first = null, RoomHandler second = null)
        {
            int length = 12 + count * RoomRecordSize;
            // Keep hook sends separate from a one-room snapshot tail during reentry.
            int bufferKey = rooms == null ? -length : length;
            byte[] packet;
            if (!reuseBuffer || (!IsClient && gunSoulReset != null && gunSoulReset.worldStarted && gunSoulReset.frame.phase < 3))
                packet = new byte[length];
            else if (!roomStateSendBuffers.TryGetValue(bufferKey, out packet))
                roomStateSendBuffers[bufferKey] = packet = new byte[length];
            ProjectileWire.WriteUInt32(packet, 0, Magic);
            packet[4] = MsgRoomState;
            packet[5] = 0;
            packet[6] = (byte)count;
            packet[7] = ProtocolRevision;
            ProjectileWire.WriteUInt32(packet, 8, sequence);
            for (int i = 0; i < count; i++)
            {
                RoomHandler room = rooms != null ? rooms[start + i] : (i == 0 ? first : second);
                int offset = 12 + i * RoomRecordSize;
                ProjectileWire.WriteUInt16(packet, offset, unchecked((ushort)room.area.basePosition.x));
                ProjectileWire.WriteUInt16(packet, offset + 2, unchecked((ushort)room.area.basePosition.y));
                // Publish live enemies, not the raw list length: a room unseals
                // natively while its dead-but-not-yet-deregistered actors are still
                // listed, and a client gates its own doors on this number.  With the
                // raw count the occupant of a cleared room could never reopen it.
                int enemies = Math.Min(65535, LiveRoomClearEnemies(room));
                bool liveBossFallback = enemies == 0 && room.IsSealed && HasLiveBossInRoom(room);
                if (liveBossFallback) enemies = 1;
                bool hasAnyActive = room.HasActiveEnemies(RoomHandler.ActiveEnemyType.All) || liveBossFallback;
                packet[offset + 4] = (byte)((room.IsSealed ? 1 : 0)
                    | (room.visibility != RoomHandler.VisibilityStatus.OBSCURED ? 2 : 0)
                    | (hasAnyActive ? 4 : 0)
                    | (room.numberOfTimedWavesOnDeck > 0 ? TimedWavePending : 0)
                    | (room.RevealedOnMap ? 32 : 0)
                    | BossWallRoomFlag(room)
                    | (ghostExploredRooms.Contains(room) ? 16 : 0));
                remoteEntryDoorRevisions.TryGetValue(room, out packet[offset + 5]);
                ProjectileWire.WriteUInt16(packet, offset + 6, (ushort)enemies);
                HostRoomClear clear;
                packet[offset + 8] = hostRoomClears.TryGetValue(room, out clear) && clear.settled ? clear.stamp : (byte)0;
            }
            return packet;
        }

        private bool HasLiveBossInRoom(RoomHandler room)
        {
            if (room == null || hostBossCandidates == null || hostBossCandidates.Count == 0) return false;
            foreach (KeyValuePair<int, EnemyState> entry in hostBossCandidates)
            {
                AIActor actor = entry.Value != null ? entry.Value.actor : null;
                if (actor != null && actor.ParentRoom == room
                    && actor.gameObject != null && actor.gameObject.activeInHierarchy
                    && !actor.IgnoreForRoomClear && !actor.IsHarmlessEnemy
                    && actor.healthHaver != null && actor.healthHaver.IsBoss
                    && !actor.healthHaver.IsDead)
                    return true;
            }
            return false;
        }

        private void PublishNetworkRoom(RoomHandler room)
        {
            if (IsClient || !hosting || !sessionStarted || room == null || !CanCreateEnemyDummies()) return;
            bool nested = publishingNetworkRoom;
            publishingNetworkRoom = true;
            try
            {
                byte[] packet = BuildRoomStatePacket(null, 0, 1, networkRoomLedger.PeekNextHostSequence(), !nested, room);
                int key = NetworkRoomKey(room.area.basePosition);
                long signature = BitConverter.ToUInt32(packet, 16) | ((long)packet[20] << 32);
                long previous;
                // Only hook publications are deduped; periodic floor snapshots still repair loss.
                if (publishedRoomSignatures.TryGetValue(key, out previous) && previous == signature) return;
                publishedRoomSignatures[key] = signature;
                networkRoomLedger.AdvanceHostSequence();
                BroadcastWorldPacket(packet);
            }
            finally { publishingNetworkRoom = nested; }
        }

        private void HandleRoomState(byte[] packet)
        {
            if (packet == null || packet.Length < 12 || packet[6] > 128
                || packet.Length != 12 + packet[6] * RoomRecordSize) return;
            uint sequence = BitConverter.ToUInt32(packet, 8);
            if (sequence == 0) return;

            if (roomPageDepth == roomPageOffsets.Count)
                roomPageOffsets.Add(new Dictionary<int, int>(128));
            Dictionary<int, int> incoming = roomPageOffsets[roomPageDepth++];
            try
            {
                // Validate every record before exposing any changes. Last valid record wins.
                for (int i = 0; i < packet[6]; i++)
                {
                    int offset = 12 + i * RoomRecordSize;
                    IntVector2 origin = new IntVector2(BitConverter.ToInt16(packet, offset),
                        BitConverter.ToInt16(packet, offset + 2));
                    if (origin.x < 0 || origin.y < 0 || (packet[offset + 4] & ~127) != 0) return;
                    incoming[NetworkRoomKey(origin)] = offset;
                }
                if (!IsClient)
                {
                    if (Minimap.Instance == null) return;
                    List<RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
                    for (int i = 0; i < rooms.Count && incoming.Count != 0; i++)
                    {
                        RoomHandler room = rooms[i];
                        int offset;
                        if (incoming.TryGetValue(NetworkRoomKey(room.area.basePosition), out offset))
                            ReconcileRoomMapTeleport(room, packet[offset + 4]);
                    }
                    return;
                }

                networkRoomLedger.ObserveClientSequence(sequence);
                foreach (KeyValuePair<int, int> pair in incoming)
                {
                    NetworkRoom previous;
                    if (networkRooms.TryGetValue(pair.Key, out previous)
                        && unchecked((int)(sequence - previous.sequence)) <= 0) continue;

                    // Admission retains the previous edge baseline and music checks identity.
                    // Publish a distinct snapshot only for an accepted key, never mutate the old one.
                    int offset = pair.Value;
                    NetworkRoom state = new NetworkRoom();
                    state.origin = new IntVector2(BitConverter.ToInt16(packet, offset), BitConverter.ToInt16(packet, offset + 2));
                    state.flags = packet[offset + 4];
                    state.remoteDoorRevision = packet[offset + 5];
                    state.enemies = BitConverter.ToUInt16(packet, offset + 6);
                    state.sequence = sequence;
                    state.clearStamp = packet[offset + 8];
                    if ((state.clearStamp & (1 << mySlot)) != 0)
                    {
                        if (previous != null && previous.clearStamp == state.clearStamp) state.clearEntry = previous.clearEntry;
                        else
                        {
                            GameManager game = GameManager.Instance;
                            PlayerController player = game == null ? null : game.PrimaryPlayer;
                            if (IsLivingLocalRoomOccupant(player) && player.CurrentRoom != null
                                && NetworkRoomKey(player.CurrentRoom.area.basePosition) == pair.Key)
                                state.clearEntry = player.RealtimeEnteredCurrentRoom;
                        }
                    }
                    networkRooms[pair.Key] = state;
                    if (state.enemies > 0) GetClientRoomClearWitness(pair.Key).seenEnemyCount = true;
                }
            }
            finally
            {
                incoming.Clear();
                roomPageDepth--;
            }
        }

        private ClientRoomClearWitness GetClientRoomClearWitness(int key)
        {
            ClientRoomClearWitness witness;
            if (!clientRoomClearWitnesses.TryGetValue(key, out witness))
            {
                witness = new ClientRoomClearWitness();
                clientRoomClearWitnesses.Add(key, witness);
            }
            return witness;
        }

        private void NoteClientRoomClearBirth(int id, AIActor actor, Vector3 position)
        {
            if (!IsClient || !sessionStarted || actor == null || actor.IgnoreForRoomClear || actor.IsHarmlessEnemy
                || clientRoomClearEnemyRooms.ContainsKey(id)) return;
            ClientRoomClearBirthStamp stamp;
            if (!pendingClientRoomClearBirths.TryGetValue(id, out stamp)) stamp = CaptureClientRoomClearBirth(position);
            ClientRoomClearWitness witness = ResolveClientRoomClearBirth(ref stamp, position);
            if (witness == null) return;
            pendingClientRoomClearBirths.Remove(id);
            clientRoomClearEnemyRooms.Add(id, new KeyValuePair<int, uint>(stamp.roomKey, witness.cycle));
            witness.live++;
            AdvanceRoomClearBirthSequence(witness, stamp.roomBirthSeq);
        }

        private void NoteClientRoomClearTerminal(int id, bool silent)
        {
            pendingClientRoomClearBirths.Remove(id);
            KeyValuePair<int, uint> birth;
            if (!clientRoomClearEnemyRooms.TryGetValue(id, out birth)) return;
            clientRoomClearEnemyRooms.Remove(id);
            ClientRoomClearWitness witness = clientRoomClearWitnesses[birth.Key];
            if (birth.Value != witness.cycle) return;
            witness.live--;
            if (!silent) witness.sawTerminal = true;
        }

        private static bool TryReadRoomClearSpawnPosition(byte[] data, int offset, out Vector3 position)
        {
            position = Vector3.zero;
            if (data.Length < offset + 12) return false;
            position = new Vector3(BitConverter.ToSingle(data, offset), BitConverter.ToSingle(data, offset + 4),
                BitConverter.ToSingle(data, offset + 8));
            return IsFinite(position.x) && IsFinite(position.y);
        }

        private ClientRoomClearBirthStamp CaptureClientRoomClearBirth(Vector3 position)
        {
            var stamp = new ClientRoomClearBirthStamp { roomBirthSeq = networkRoomLedger.LatestClientSequence, cycle = networkRoomLedger.ClientClearCycle };
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || Dungeon.IsGenerating || gm.IsFoyer
                || pendingStartSeen || followLoadTimer >= 0f || gm.Dungeon == null || gm.Dungeon.data == null) return stamp;
            RoomHandler room = position.GetAbsoluteRoom();
            if (room == null) return stamp;
            stamp.hasRoom = true;
            stamp.roomKey = NetworkRoomKey(room.area.basePosition);
            NetworkRoom current;
            stamp.roomBirthSeq = networkRooms.TryGetValue(stamp.roomKey, out current) ? current.sequence : 0u;
            return stamp;
        }

        private ClientRoomClearWitness ResolveClientRoomClearBirth(ref ClientRoomClearBirthStamp stamp, Vector3 position)
        {
            if (!stamp.hasRoom)
            {
                RoomHandler room = position.GetAbsoluteRoom();
                if (room == null) return null;
                stamp.roomKey = NetworkRoomKey(room.area.basePosition);
            }
            ClientRoomClearWitness witness = GetClientRoomClearWitness(stamp.roomKey);
            if (unchecked((int)(witness.cycle - stamp.cycle)) > 0
                && (stamp.roomBirthSeq == 0 || unchecked((int)(stamp.roomBirthSeq - witness.lastClearSequence)) < 0)) return null;
            return witness;
        }

        private void QueuePendingClientRoomClearTerminal(int id, byte[] data, string guid)
        {
            if (!sessionStarted || clientRoomClearEnemyRooms.ContainsKey(id)) return;
            if (pendingClientRoomClearTerminals.Count >= 512) return;
            Vector3 position;
            int offset = 9 + data[8];
            if (!TryReadRoomClearSpawnPosition(data, offset, out position)) return;
            ClientRoomClearBirthStamp stamp;
            pendingClientRoomClearBirths.TryGetValue(id, out stamp);
            PendingClientRoomClearTerminal terminal = new PendingClientRoomClearTerminal
            {
                stamp = stamp,
                guid = guid,
                position = position,
                hostRealBody = data.Length > offset + 12 && (data[offset + 12] & 1) != 0
            };
            if (pendingClientRoomClearKeys.Add(terminal)) pendingClientRoomClearTerminals.Enqueue(terminal);
        }

        private void DrainPendingClientRoomClearTerminals()
        {
            roomsState.roomClearTerminalRoomsScratch.Clear();
            int remaining = 16;
            while (pendingClientRoomClearTerminals.Count != 0 && remaining-- > 0)
            {
                PendingClientRoomClearTerminal terminal = pendingClientRoomClearTerminals.Peek();
                ClientRoomClearBirthStamp stamp = terminal.stamp;
                if (!stamp.hasRoom)
                {
                    RoomHandler room = terminal.position.GetAbsoluteRoom();
                    if (room != null) stamp.roomKey = NetworkRoomKey(room.area.basePosition);
                }
                uint sequence;
                if (roomsState.roomClearTerminalRoomsScratch.TryGetValue(stamp.roomKey, out sequence) && sequence != stamp.roomBirthSeq) break;
                roomsState.roomClearTerminalRoomsScratch[stamp.roomKey] = stamp.roomBirthSeq;
                ApplyPendingClientRoomClearTerminal();
            }
        }

        private void ApplyPendingClientRoomClearTerminal()
        {
            PendingClientRoomClearTerminal birth = pendingClientRoomClearTerminals.Dequeue();
            pendingClientRoomClearKeys.Remove(birth);
            ClientRoomClearWitness witness = ResolveClientRoomClearBirth(ref birth.stamp, birth.position);
            if (witness == null) return;
            AIActor prefab;
            try { prefab = ResolveEnemyResourcePrefab(birth.guid); }
            catch { return; }
            AIActorDummy dummy = prefab as AIActorDummy;
            if (birth.hostRealBody && dummy != null)
            {
                AIActor realBody = FindEnemyDummyRealBody(dummy);
                if (realBody != null) prefab = realBody;
            }
            if (prefab == null || prefab.IgnoreForRoomClear || prefab.IsHarmlessEnemy) return;
            witness.sawTerminal = true;
            AdvanceRoomClearBirthSequence(witness, birth.stamp.roomBirthSeq);
        }

        private static void AdvanceRoomClearBirthSequence(ClientRoomClearWitness witness, uint roomBirthSeq)
        {
            if (roomBirthSeq != 0 && (witness.birthAfterSequence == 0
                || unchecked((int)(roomBirthSeq - witness.birthAfterSequence)) > 0))
                witness.birthAfterSequence = roomBirthSeq;
        }

        private static bool RoomCombatPending(NetworkRoom state)
        {
            return state.enemies != 0 || (state.flags & (1 | TimedWavePending)) != 0 || (state.remoteDoorRevision & 1) != 0;
        }

        private bool ConsumeClientRoomClear(int key, NetworkRoom state)
        {
            ClientRoomClearWitness witness;
            if (state.clearStamp == 0 || RoomCombatPending(state) || !clientRoomClearWitnesses.TryGetValue(key, out witness)
                || witness.lastStamp == state.clearStamp) return false;
            if (!witness.seenEnemyCount && (!witness.sawTerminal || witness.live != 0
                || (witness.birthAfterSequence != 0 && unchecked((int)(state.sequence - witness.birthAfterSequence)) <= 0))) return false;
            witness.seenEnemyCount = witness.sawTerminal = false;
            witness.live = 0;
            witness.birthAfterSequence = 0;
            witness.lastStamp = state.clearStamp;
            witness.lastClearSequence = state.sequence;
            witness.cycle = networkRoomLedger.AdvanceClientClearCycle();
            return true;
        }

        // Clients receive the same per-player positions the host does, so they can
        // observe — but must never apply — a teammate entering a room.  Without
        // this the entry counter is host-only, and a client asked to prove it was
        // not locked out by a remote entry has no way to say the entry happened.
        private void ObserveRemoteRoomEntriesOnClient()
        {
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.PrimaryPlayer == null) return;
            Dictionary<int, RoomHandler> current = roomsState.scratchCurrentRooms;
            current.Clear();
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                RoomHandler room = ResolveRemoteRoom(pair.Value);
                if (room == null) continue;
                current[pair.Key] = room;
            }
            RoomHandler local = gm.PrimaryPlayer.CurrentRoom;
            foreach (KeyValuePair<int, RoomHandler> pair in current)
            {
                RoomHandler previous;
                bool changed = !activatedPlayerRooms.TryGetValue(pair.Key, out previous) || previous != pair.Value;
                if (!changed) continue;
                PlayerVitals vitals;
                bool living = playerVitals.TryGetValue(pair.Key, out vitals) && (vitals.flags & 1) == 0;
                if (!living || BossAssemblyHolding(pair.Value)) continue;
                activatedPlayerRooms[pair.Key] = pair.Value;
                if (pair.Value == local) continue;
                remoteRoomEntries++;
                LogBoth("Remote slot " + pair.Key + " entered " + pair.Value.GetRoomName()
                    + " (client observation)");
            }
            if (remoteRoomEntries == 0 && Time.unscaledTime - roomsState.roomEntryDiagAt > 2f)
            {
                roomsState.roomEntryDiagAt = Time.unscaledTime;
                LogBoth("client room entry diag: tracked=" + activatedPlayerRooms.Count
                    + " remotes=" + remotePlayers.Count
                    + " probe[noPos=" + roomsState.roomProbeNoPosition + " floor=" + roomsState.roomProbeFloorMismatch
                    + " stale=" + roomsState.roomProbeStale + " cell=" + roomsState.roomProbeCellInvalid
                    + "] notLiving=" + roomsState.roomEntryNotLiving + " localRoom=" + roomsState.roomEntryLocalRoom
                    + " entries=" + remoteRoomEntries);
            }
            roomsState.scratchRoomSlots.Clear();
            foreach (int slot in activatedPlayerRooms.Keys) roomsState.scratchRoomSlots.Add(slot);
            for (int i = 0; i < roomsState.scratchRoomSlots.Count; i++)
                if (!current.ContainsKey(roomsState.scratchRoomSlots[i])) activatedPlayerRooms.Remove(roomsState.scratchRoomSlots[i]);
        }



        private void TickNetworkRooms(float dt)
        {
            TickDrillRooms();
            if (!sessionStarted || !CanCreateEnemyDummies()) return;
            if (!IsClient)
            {
                TickRemoteNormalDoors();
                roomObservationTimer -= dt;
                if (roomObservationTimer <= 0f)
                {
                    roomObservationTimer = 0.1f;
                    ObserveNetworkRooms();
                }
                roomStateTimer -= dt;
                if (roomStateTimer <= 0f)
                {
                    roomStateTimer = 0.35f;
                    List<RoomHandler> rooms = GameManager.Instance.Dungeon.data.rooms;
                    // Also retry dormant host pads when no new client reveal is received.
                    Minimap map = Minimap.Instance;
                    if (map != null)
                    {
                        for (int i = 0; i < map.roomsContainingTeleporters.Count; i++)
                            ReconcileRoomMapTeleport(map.roomsContainingTeleporters[i], 0);
                    }
                    for (int index = 0; index < rooms.Count; index++) SettlePendingRoomClear(rooms[index]);
                    uint sequence = networkRoomLedger.AdvanceHostSequence();
                    for (int i = 0; i < rooms.Count; i += 128)
                        BroadcastWorldPacket(BuildRoomStatePacket(rooms, i, Math.Min(128, rooms.Count - i), sequence, true));
                }
                return;
            }
            GameManager gm = GameManager.Instance;
            roomStateTimer -= dt;
            if (roomStateTimer <= 0f)
            {
                roomStateTimer = 0.35f;
                List<RoomHandler> rooms = gm.Dungeon.data.rooms;
                uint sequence = networkRoomLedger.AdvanceHostSequence();
                for (int index = 0; index < rooms.Count; index += 128)
                    SendWorldPacket(BuildRoomStatePacket(rooms, index, Math.Min(128, rooms.Count - index), sequence, true), manualPeer);
            }
            roomObservationTimer -= dt;
            if (roomObservationTimer <= 0f)
            {
                roomObservationTimer = 0.1f;
                ObserveRemoteRoomEntriesOnClient();
            }
            awakeNetworkRooms.Clear();
            if (gm.PrimaryPlayer.CurrentRoom != null)
            {
                awakeNetworkRooms.Add(gm.PrimaryPlayer.CurrentRoom);
                foreach (RoomHandler neighbor in gm.PrimaryPlayer.CurrentRoom.connectedRooms) awakeNetworkRooms.Add(neighbor);
            }
            networkRoomLedger.BeginApply();
            try
            {
                foreach (RoomHandler room in gm.Dungeon.data.rooms)
                {
                    NetworkRoom state;
                    int roomKey = NetworkRoomKey(room.area.basePosition);
                    if (!networkRooms.TryGetValue(roomKey, out state)) continue;
                    ReconcileRoomMapTeleport(room, state.flags);
                    // Room sealing is a local-player interaction.  The host's
                    // sealed bit is useful as a remote combat summary, but it
                    // must never lock this process's player out of the room.
                    // Only an actually entered local room can be sealed below;
                    // the host's sealed bit alone must never lock us outside.
                    // Keep remote sealed rooms awake for enemy/state work.
                    if ((state.flags & 1) != 0) awakeNetworkRooms.Add(room);
                    if (room != gm.PrimaryPlayer.CurrentRoom && room.IsSealed)
                    {
                        // Only the room the local client currently occupies may remain sealed.
                        // If the client was banished/teleported/escaped out of a sealed room
                        // (Gripmaster, Escape Rope, Teleporter Prototype, Portal Gun, etc.),
                        // unseal the vacated room locally so its doors never stay stuck shut.
                        try
                        {
                            if (room.npcSealState != RoomHandler.NPCSealState.SealNone)
                                room.npcSealState = RoomHandler.NPCSealState.SealNone;
                            room.UnsealRoom();
                        }
                        catch (Exception e) { LogBoth("Client vacated-room unseal failed: " + e.Message); }
                    }
                    bool cleared = ConsumeClientRoomClear(roomKey, state);
                    if (room == gm.PrimaryPlayer.CurrentRoom)
                    {
                        // Reconcile late host seals/clears and entry deferred at the doorway.
                        SealClientEnteredRoom(room, state);
                        TickClientRoomMusic(room, state);
                        if (cleared && state.clearEntry == gm.PrimaryPlayer.RealtimeEnteredCurrentRoom
                            && gm.PrimaryPlayer.CurrentRoom == room && IsLivingLocalRoomOccupant(gm.PrimaryPlayer))
                        {
                            try
                            {
                                notifyingRoomClear = state;
                                gm.PrimaryPlayer.OnRoomCleared();
                                LogBoth("Client applied the authoritative room clear of "
                                    + room.GetRoomName() + " (native chain owed by the frozen dummies).");
                            }
                            catch (Exception error)
                            {
                                LogBoth("Client room-clear notification failed: " + error.Message);
                            }
                            finally { notifyingRoomClear = null; }
                        }
                        else if ((state.flags & 1) != 0 && state.enemies == 0
                            && room.IsSealed && Time.unscaledTime - roomsState.clientSealDiagAt > 2f)
                        {
                            // The occupant's own doors are released by the host's
                            // authoritative "unsealed and empty" state.  When that
                            // never arrives the room stays locked for the player
                            // standing in it, so say which half disagreed.
                            roomsState.clientSealDiagAt = Time.unscaledTime;
                            LogBoth("client own-room seal: room=" + room.GetRoomName()
                                + " netSealed=" + ((state.flags & 1) != 0)
                                + " netEnemies=" + state.enemies
                                + " localEnemies=" + room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.RoomClear)
                                + " localAll=" + room.GetActiveEnemiesCount(RoomHandler.ActiveEnemyType.All));
                        }
                        currentRoomSealSnapshot.ReadBackNativeRoom(room);
                        continue;
                    }
                }
                currentRoomSealSnapshot.ReadBackNativeRoom(gm.PrimaryPlayer.CurrentRoom);
                foreach (RoomHandler room in awakeNetworkRooms) room.SetRoomActive(true);
            }
            finally { networkRoomLedger.RestoreApply(false); }
            TickBossWalls();
        }

        private void ClearNetworkRooms()
        {
            ClearSilentBossIntros();
            ClearNpcOxSources();
            foreach (NpcGunslingTask task in npcGunslingTasks)
            {
                AbandonNpcGunslingGround(task, "floor-cleared");
                if (task.king != null) NpcGunslingFsmDestroyed(task.king);
            }
            npcGunslingTasks.Clear();
            npcGunslingTargetRoom.Clear();
            challengeClock.ClearNetworkSnapshots();
            ClearNetworkChallengeRooms();
            ClearRoomChallengePlaceables();
            ClearForgeHammers();
            ClearGripMasterBanish();
            ClearBelloReactions();
            ClearDoctorPresentation();
            ClearGhostExploration();
            ResetNpcWinchesterGames();
            ghostExploredRooms.Clear();
            ClearDrillRooms();
            ClearRoomLightingObservation();
            ClearBossWalls();
            ClearClientRoomMusic();
            clientRoomEntryDoors.Reset();
            networkRooms.Clear();
            // A synchronous reset invalidates even outer map passes. Their finally blocks own depth.
            foreach (Dictionary<int, int> offsets in roomPageOffsets) offsets.Clear();
            roomStateSendBuffers.Clear();
            remoteEntryDoorRevisions.Clear();
            hostRoomClears.Clear();
            publishedRoomSignatures.Clear();
            observedPlayerRooms.Clear();
            activatedPlayerRooms.Clear();
            occupiedNetworkRooms.Clear();
            awakeNetworkRooms.Clear();
            mapPadBindings.Clear(); // Flush ready, deferred and negative discoveries together.
            networkRoomLedger.ResetTeleporterLog();
            admittedCombatRooms.Clear();
            deferredRoomEngagement.Clear();
            finishedRoomEngagement.Clear();
            hostTriggeredBossIntros.Clear();
            foreach (Peer peer in remotePlayers.Values) ResetRemotePoseSpatialState(peer);
            clientRoomClearEnemyRooms.Clear();
            clientRoomClearWitnesses.Clear();
            nativeCombatDeathOwners.Clear();
            networkRoomLedger.ResetHostSequence();
            roomStateTimer = roomObservationTimer = 0f;
            ClearRemoteNormalDoorState();
        }

        // Only the host confirms party exploration. The host uses its own occupancy
        // history, not a client's echo of bit 16. Neither empty nor unsealed implies seen.
        private void ReconcileRoomMapTeleport(RoomHandler room, byte flags)
        {
            if (!sessionStarted || room == null || room.area == null) return;
            if (IsClient && (flags & 16) != 0 && !IsPermanentSecretRoom(room))
                ghostExploredRooms.Add(room);
            if (!room.RevealedOnMap)
            {
                if (room.IsSecretRoom || ((flags & (2 | 32)) == 0 && !ghostExploredRooms.Contains(room))) return;
                Minimap map = Minimap.Instance;
                if (map == null || room.OverrideTilemap != null) return;
                try { map.RevealMinimapRoom(room, true, true, false); }
                catch (Exception e) { LogBoth("Remote minimap reveal failed: " + e.Message); }
            }
            // This must not be inside the one-time reveal: clear and registration may arrive later.
            ReconcileMapTeleporter(room);
        }

        internal bool IsNetworkRoomSealedOrOccupied(RoomHandler room, bool blockUnknown = false)
        {
            if (!IsClient || room == null) return false;
            NetworkRoom state;
            if (!networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state)) return blockUnknown;
            return MinimapCoopRules.ShouldBlockClientRemoteTeleporterByNetworkState(
                true, true, (state.flags & 1) != 0, state.enemies);
        }

        private bool MapTeleportRoomOpen(RoomHandler room, bool requireNetworkState = false)
        {
            return room != null && room.area != null && !room.IsSealed
                && !room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear)
                && !IsNetworkRoomSealedOrOccupied(room, requireNetworkState);
        }

        internal bool IsNetworkRoomAuthoritativelyCleared(RoomHandler room)
        {
            // On replicas, absence of a known blocker is not proof that a dormant pad is safe.
            return MapTeleportRoomOpen(room, true);
        }
    }
}
