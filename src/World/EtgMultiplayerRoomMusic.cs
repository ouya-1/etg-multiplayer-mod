using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Dungeonator;
using HarmonyLib;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        internal sealed class RoomPresentationState
        {
            internal readonly Dictionary<RoomHandler, int> occDiagRoomBlack = new Dictionary<RoomHandler, int>();
            internal readonly Dictionary<RoomHandler, int> occDiagRoomMapped = new Dictionary<RoomHandler, int>();
            internal readonly List<RoomPresentationFlow.OccDiagRoomStat> occDiagRooms = new List<RoomPresentationFlow.OccDiagRoomStat>();
            internal readonly HashSet<string> roomEventsLogged = new HashSet<string>();
            internal readonly CameraZoom.Service zoom = new CameraZoom.Service();
            internal float occDiagNextAt;
            internal string occDiagLast = "";
            internal int occDiagStable;
            internal long occDiagScans;

            internal readonly Dictionary<int, RoomPresentationFlow.RoomWater> roomWaterHelpers = new Dictionary<int, RoomPresentationFlow.RoomWater>();
            internal float roomPresentationTimer;
            internal float roomPresentationLogAt;
            internal long roomPresentationScans;
            internal long roomPresentationApplies;
            internal long roomPresentationFailures;
            internal long roomPresentationSuppressed;
            internal bool roomPresentationMissingLogged;
        }

        private readonly RoomPresentationState roomPresentationState = new RoomPresentationState();

        // Native camera owners keep their existing constants and entry points.
        private const int ZoomLeaseBossIntro = 1 << 0;
        private const int ZoomLeaseBossCombat = 1 << 1;
        private const int ZoomLeaseBossDeath = 1 << 2;
        private const int ZoomLeasePastScene = 1 << 3;
        private const int ZoomLeaseRatMech = 1 << 4;
        private const int ZoomLeaseMinigame = 1 << 5;
        private int activeZoomLeases { get { return roomPresentationState.zoom.ActiveLeases; } }
        private Dictionary<RoomHandler, int> occDiagRoomBlack { get { return roomPresentationState.occDiagRoomBlack; } }
        private Dictionary<RoomHandler, int> occDiagRoomMapped { get { return roomPresentationState.occDiagRoomMapped; } }
        private List<RoomPresentationFlow.OccDiagRoomStat> occDiagRooms { get { return roomPresentationState.occDiagRooms; } }
        private HashSet<string> roomEventsLogged { get { return roomPresentationState.roomEventsLogged; } }

        // A value port for this plugin only; no callbacks or owner state are cached globally.
        internal struct RoomPresentationPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal RoomPresentationPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal RoomPresentationState State { get { return owner.roomPresentationState; } }
            internal bool SessionStarted { get { return owner.sessionStarted; } }
            internal bool ClientBossIntro { get { return owner.clientBossIntro; } }
            internal bool HasBossDeath { get { return owner.bossDeathView != null; } }
            internal bool PastSceneActive { get { return owner.pastSceneActive; } }
            internal bool MinigameActive { get { return owner.minigameAuthority.IsActive; } }
            internal bool PunchoutActive { get { return owner.IsParallelPunchoutActive(); } }
            internal bool ClientMechCameraApplied { get { return owner.clientMechCameraApplied; } }
            internal bool BossCombatViewLeaseApplied { get { return owner.bossCombatViewLeaseApplied; } }
            internal bool HasBossChildrenRetirements { get { return owner.bossChildrenRetirements != null && owner.bossChildrenRetirements.Count > 0; } }
            internal void ReleaseMechCamera() { owner.ReleaseClientMechCamera(); }
            internal void ReleaseCombatView() { owner.ReleaseBossCombatViewLease(GameManager.HasInstance ? GameManager.Instance : null, false); }
            internal void ResetCombatView() { owner.bossRoomViewLease.ResetCombatView(); }
            internal void ResetMechLease() { owner.ratMechCameraLease.Reset(); }
            internal string Side { get { return owner.IsClient ? "client" : "host"; } }
            internal string PresentationTag { get { return owner.tag != null && owner.tag.Length > 0 ? owner.tag : "-"; } }
            internal void Log(string line) { owner.LogBoth(line); }
            internal static string RoomName(RoomHandler room) { return SafeRoomName(room); }
            internal static int RoomKey(IntVector2 origin) { return NetworkRoomKey(origin); }
            internal RoomHandler FootRoom(DungeonData data, PlayerController local)
            {
                try
                {
                    RoomFootprint footprint = SampleRoomFootprint(local);
                    if (!footprint.Present) return null;
                    int cx = (footprint.MinX + footprint.MaxX) / 2;
                    int cy = (footprint.MinY + footprint.MaxY) / 2;
                    CellData cell = FootprintCell(data, cx, cy);
                    if (cell != null && cell.parentRoom != null) return cell.parentRoom;
                    return owner.ResolveFootprintRoom(footprint, null);
                }
                catch (Exception)
                {
                    return null;
                }
            }
        }

        private int SpecialCameraZoomContextMask(GameManager gm)
        {
            return RoomPresentationFlow.SpecialCameraZoomContextMask(new RoomPresentationPort(this), gm);
        }

        private bool IsSpecialCameraZoomContextActive(GameManager gm)
        {
            return RoomPresentationFlow.IsSpecialCameraZoomContextActive(new RoomPresentationPort(this), gm);
        }

        private void TickCameraZoomBaseline()
        {
            RoomPresentationFlow.TickCameraZoomBaseline(new RoomPresentationPort(this));
        }

        private float NormalizeHostZoom(float rawZoom)
        {
            return RoomPresentationFlow.NormalizeHostZoom(new RoomPresentationPort(this), rawZoom);
        }

        private float LocalZoomBaselineTarget()
        {
            return RoomPresentationFlow.LocalZoomBaselineTarget(new RoomPresentationPort(this));
        }

        private void AcquireZoomLease(int leaseBit, CameraController cam)
        {
            RoomPresentationFlow.AcquireZoomLease(new RoomPresentationPort(this), leaseBit, cam);
        }

        private float ApplyZoomLeaseRelative(int leaseBit, CameraController cam, float ratioTarget, float ratioCurrent,
            bool applyCurrent, bool immediate)
        {
            return RoomPresentationFlow.ApplyZoomLeaseRelative(new RoomPresentationPort(this), leaseBit, cam, ratioTarget, ratioCurrent, applyCurrent, immediate);
        }

        private void ReleaseZoomLease(int leaseBit, CameraController cam, bool immediate, bool yieldedToOtherOwner)
        {
            RoomPresentationFlow.ReleaseZoomLease(new RoomPresentationPort(this), leaseBit, cam, immediate, yieldedToOtherOwner);
        }

        private void ResetCameraZoomLeases()
        {
            RoomPresentationFlow.ResetCameraZoomLeases(new RoomPresentationPort(this));
        }

        private void TickRoomPresentation(float dt)
        {
            RoomPresentationFlow.TickRoomPresentation(new RoomPresentationPort(this), dt);
        }

        private bool clientRoomMusicHooksReady;
        private RoomHandler clientMusicRoom;
        private bool clientMusicBattle;
        private bool clientMusicErrorLogged;

        private void InstallRoomMusicHooks(Harmony harmony)
        {
            clientRoomMusicHooksReady = false;
            try
            {
                Type hooks = typeof(EtgMultiplayerPlugin);
                foreach (string name in new string[] { "NotifyEnteredNewRoom", "NotifyRoomSuddenlyHasEnemies" })
                {
                    harmony.Patch(AccessTools.Method(typeof(DungeonFloorMusicController), name),
                        transpiler: new HarmonyMethod(hooks.GetMethod("RoomMusicEnemiesTranspiler")),
                        postfix: new HarmonyMethod(hooks.GetMethod("RoomMusicNotifiedPostfix")));
                }
                harmony.Patch(AccessTools.Method(typeof(RoomHandler), "DeregisterEnemy", new[] { typeof(AIActor), typeof(bool) }),
                    transpiler: new HarmonyMethod(hooks, "RoomClearedConsumersTranspiler"));
                clientRoomMusicHooksReady = true;
                LogBoth("Client room music native notification hooks installed.");
            }
            catch (Exception error) { LogBoth("Client room music hooks unavailable: " + error.Message); }
            InstallMagazineRackOverrideHooks(harmony);
        }

        // Preserve the native reinforcement checks and the ordering of clear events.
        private static IEnumerable<CodeInstruction> RoomClearedConsumersTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo music = AccessTools.Method(typeof(DungeonFloorMusicController), "NotifyCurrentRoomEnemiesCleared", Type.EmptyTypes);
            MethodInfo talk = AccessTools.Method(typeof(GameManager), "BroadcastRoomTalkDoerFsmEvent", new[] { typeof(string) });
            MethodInfo musicHere = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NotifyMusicForClearedRoom");
            MethodInfo talkHere = AccessTools.Method(typeof(EtgMultiplayerPlugin), "NotifyNpcsInClearedRoom");
            int musicSites = 0, talkSites = 0;
            CodeInstruction previous = null;
            foreach (CodeInstruction original in instructions)
            {
                MethodInfo replacement = null;
                if (original.Calls(music)) { replacement = musicHere; musicSites++; }
                else if (original.Calls(talk) && previous != null && previous.opcode == OpCodes.Ldstr
                    && Equals(previous.operand, "roomCleared")) { replacement = talkHere; talkSites++; }
                previous = original;
                if (replacement == null) { yield return original; continue; }
                CodeInstruction room = new CodeInstruction(original);
                room.opcode = OpCodes.Ldarg_0;
                room.operand = null;
                yield return room;
                yield return new CodeInstruction(OpCodes.Call, replacement);
            }
            if (musicSites != 1 || talkSites != 1) throw new InvalidOperationException("Unexpected DeregisterEnemy clear sites.");
        }

        private static void NotifyMusicForClearedRoom(DungeonFloorMusicController music, RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && plugin.sessionStarted)
            {
                PlayerController local = GameManager.Instance.PrimaryPlayer;
                if (local == null || local.CurrentRoom != room) return;
            }
            music.NotifyCurrentRoomEnemiesCleared();
        }

        private static void NotifyNpcsInClearedRoom(string eventName, RoomHandler room)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted)
            {
                GameManager.BroadcastRoomTalkDoerFsmEvent(eventName);
                return;
            }
            // Remote Blockner already gets this event from its dedicated postfix.
            PlayerController nativePlayer = GameManager.Instance.BestActivePlayer;
            bool remote = nativePlayer == null || nativePlayer.CurrentRoom != room;
            for (int i = 0; i < StaticReferenceManager.AllNpcs.Count; i++)
            {
                TalkDoerLite npc = StaticReferenceManager.AllNpcs[i];
                if (npc && npc.ParentRoom == room && (!remote || plugin.BindNpcBlockner(npc) == null))
                    npc.SendPlaymakerEvent(eventName);
            }
        }

        // Replace only the music controller's query. Gameplay callers, native
        // event ordering, custom music priorities and music timers stay native.
        public static IEnumerable<CodeInstruction> RoomMusicEnemiesTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            MethodInfo native = AccessTools.Method(typeof(RoomHandler), "HasActiveEnemies",
                new Type[] { typeof(RoomHandler.ActiveEnemyType) });
            MethodInfo replacement = typeof(EtgMultiplayerPlugin).GetMethod("RoomMusicHasEnemies");
            List<CodeInstruction> body = new List<CodeInstruction>();
            int count = 0;
            foreach (CodeInstruction original in instructions)
            {
                CodeInstruction instruction = new CodeInstruction(original);
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt)
                    && native != null && Equals(instruction.operand, native))
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = replacement;
                    count++;
                }
                body.Add(instruction);
            }
            if (count != 1 || replacement == null)
                throw new InvalidOperationException("Room music patch: expected exactly one native enemy query");
            return body;
        }

        private bool TryGetClientMusicState(RoomHandler room, out NetworkRoom state)
        {
            state = null;
            if (!clientRoomMusicHooksReady || !IsClient || !sessionStarted || room == null
                || !CanCreateEnemyDummies()) return false;
            GameManager gm = GameManager.Instance;
            if (gm.PrimaryPlayer.CurrentRoom != room || room.area == null) return false;
            return networkRooms.TryGetValue(NetworkRoomKey(room.area.basePosition), out state);
        }

        public static bool RoomMusicHasEnemies(RoomHandler room, RoomHandler.ActiveEnemyType type)
        {
            // Preserve native enemies, including any non-mirror local actors.
            if (room.HasActiveEnemies(type)) return true;
            EtgMultiplayerPlugin plugin = Instance;
            NetworkRoom state;
            return type == RoomHandler.ActiveEnemyType.RoomClear && plugin != null
                && plugin.TryGetClientMusicState(room, out state) && state.enemies > 0;
        }

        public static void RoomMusicNotifiedPostfix(RoomHandler __0)
        {
            EtgMultiplayerPlugin plugin = Instance;
            NetworkRoom state;
            if (plugin == null || !plugin.TryGetClientMusicState(__0, out state)) return;
            // An empty native notification does not deliver the clear event.
            // Keep that edge pending until TickClientRoomMusic delivers it.
            plugin.clientMusicBattle = state.enemies > 0
                || (plugin.clientMusicRoom == __0 && plugin.clientMusicBattle);
            plugin.clientMusicRoom = __0;
        }

        private void TickClientRoomMusic(RoomHandler room, NetworkRoom state)
        {
            NetworkRoom current;
            if (!TryGetClientMusicState(room, out current) || !ReferenceEquals(current, state)) return;
            DungeonFloorMusicController music = GameManager.Instance.DungeonMusicController;
            if (music == null) return;
            bool battle = state.enemies > 0;
            try
            {
                if (clientMusicRoom != room || (!clientMusicBattle && battle))
                {
                    // Also handles a snapshot arriving after native PlayerEnter.
                    // Use the full entry notification so custom/shop/foyer priority
                    // is preserved even when enemies appear after entry.
                    music.NotifyEnteredNewRoom(room);
                    clientMusicRoom = room;
                    clientMusicBattle = battle;
                }
                else if (clientMusicBattle && !battle && (state.flags & 1) == 0)
                {
                    music.NotifyCurrentRoomEnemiesCleared();
                    clientMusicBattle = false;
                }
            }
            catch (Exception error)
            {
                // Audio failure must not interrupt door or room-clear gameplay.
                if (!clientMusicErrorLogged)
                {
                    clientMusicErrorLogged = true;
                    LogBoth("Client room music notification failed: " + error.Message);
                }
            }
        }

        private void ClearClientRoomMusic()
        {
            clientMusicRoom = null;
            clientMusicBattle = false;
            clientMusicErrorLogged = false;
        }
    }
}
