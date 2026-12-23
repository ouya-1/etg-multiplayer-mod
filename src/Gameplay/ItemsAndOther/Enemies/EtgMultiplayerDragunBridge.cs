using System;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : DragunIntroCaptureLoop.IHost, DragunIntroTransportController.IPort
    {
        private const byte EnvironmentDragunBridge = 7;
        private static readonly System.Reflection.FieldInfo DragunDeathBridge =
            AccessTools.Field(typeof(DraGunRoomPlaceable), "m_deathBridge");

        public static void DragunDeathBridgePostfix(DraGunRoomPlaceable __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || plugin.IsClient
                || __instance == null || !__instance.DraGunKilled) return;
            MovingPlatform bridge = DragunDeathBridge.GetValue(__instance) as MovingPlatform;
            if (bridge == null || bridge.specRigidbody == null || !bridge.specRigidbody.enabled) return;
            int id = EnvironmentId(EnvironmentDragunBridge, __instance);
            if (id <= 0) return;
            EnvironmentState state;
            if (plugin.environmentState.environmentStates.TryGetValue(id, out state))
            {
                if (state.kind != EnvironmentDragunBridge || state.terminalTrigger) return;
            }
            else
            {
                state = new EnvironmentState { id = id, kind = EnvironmentDragunBridge,
                    position = __instance.transform.position };
                plugin.environmentState.environmentStates[id] = state;
            }
            state.terminalTrigger = true;
            state.revision++;
            if (state.revision == 0) state.revision = 1;
            plugin.PublishEnvironmentState(state, EnvironmentTriggered);
            plugin.LogBoth("Dragun death bridge published: id=" + id + " revision=" + state.revision);
        }

        private bool TryReplayDragunBridge(EnvironmentState state)
        {
            if (!IsClient || state == null || state.kind != EnvironmentDragunBridge
                || state.lastStatus != EnvironmentTriggered) return false;
            if (state.terminalTrigger) return true;
            float now = Time.unscaledTime;
            if (now < state.dragunBridgeDiscoveryAt || !EnvironmentReplayAllowed()) return false;
            DraGunRoomPlaceable target = state.waitingDragunBridge;
            if (MatchesDragunBridge(target, state))
            {
                MovingPlatform waiting = DragunDeathBridge.GetValue(target) as MovingPlatform;
                if (waiting == null || waiting.specRigidbody == null) return false;
            }
            state.waitingDragunBridge = null;
            target = FindDragunBridge(state);
            if (target == null)
            {
                state.dragunBridgeDiscoveryAt = now + 0.5f;
                return false;
            }
            MovingPlatform bridge = DragunDeathBridge.GetValue(target) as MovingPlatform;
            if (bridge == null || bridge.specRigidbody == null)
            {
                state.waitingDragunBridge = target;
                return false;
            }
            try
            {
                target.ExtendDeathBridge();
                target.DraGunKilled = true;
                state.terminalTrigger = true;
                LogBoth("Dragun death bridge replayed: id=" + state.id + " revision=" + state.revision);
                return true;
            }
            catch (Exception error)
            {
                EnvironmentLogThrottled("dragun-bridge", "Dragun bridge replay deferred: " + error.Message);
                return false;
            }
        }

        private static bool MatchesDragunBridge(DraGunRoomPlaceable candidate, EnvironmentState state)
        {
            return candidate != null && candidate.gameObject.activeInHierarchy
                && ((Vector2)candidate.transform.position - state.position).sqrMagnitude <= 64f
                && EnvironmentId(EnvironmentDragunBridge, candidate) == state.id;
        }

        private static DraGunRoomPlaceable FindDragunBridge(EnvironmentState state)
        {
            DraGunRoomPlaceable target = null;
            foreach (DraGunRoomPlaceable candidate in UnityEngine.Object.FindObjectsOfType<DraGunRoomPlaceable>())
            {
                if (!MatchesDragunBridge(candidate, state)) continue;
                if (target != null) return null;
                target = candidate;
            }
            return target;
        }

        private void TickClientDragunBridge()
        {
            // Keep terminal state until the native placeable finishes Start; floor reset clears this ledger.
            foreach (KeyValuePair<int, EnvironmentState> entry in environmentState.environmentStates)
            {
                EnvironmentState state = entry.Value;
                if (state.kind == EnvironmentDragunBridge && !state.terminalTrigger)
                    TryReplayDragunBridge(state);
            }
        }

        private sealed class DragunIntroCaptureState
        {
            public object dragunIntroCaptureGeneration = new object();
            public readonly Dictionary<int, DragunIntroCapture> dragunIntroCaptures =
                new Dictionary<int, DragunIntroCapture>();
            public int dragunIntroCaptureErrors;
        }

        private readonly DragunIntroCaptureState dragunIntroCaptureState = new DragunIntroCaptureState();

        private void TickDragunIntroCaptures()
        {
            DragunIntroCaptureLoop.Tick(this, dragunIntroCaptureState.dragunIntroCaptures);
        }

        bool DragunIntroCaptureLoop.IHost.Running { get { return !IsClient && hosting && sessionStarted; } }
        bool DragunIntroCaptureLoop.IHost.HasLiveBosses { get { return HasLiveBosses; } }
        int DragunIntroCaptureLoop.IHost.Floor { get { return hostFloorCounter; } }
        object DragunIntroCaptureLoop.IHost.Generation { get { return dragunIntroCaptureState.dragunIntroCaptureGeneration; } }
        bool DragunIntroCaptureLoop.IHost.CanCreateEnemyDummies() { return CanCreateEnemyDummies(); }
        bool DragunIntroCaptureLoop.IHost.IsEnemyTombstoned(int id) { return IsEnemyTombstoned(id); }
        void DragunIntroCaptureLoop.IHost.Publish(byte[][] packets) { PublishDragunIntroFrame(packets); }

        bool DragunIntroCaptureLoop.IHost.OwnerMatches(DragunIntroCapture capture)
        {
            EnemyState state;
            return enemyStates.TryGetValue(capture.id, out state) && state.actor == capture.actor
                && state.floor == capture.floor && capture.actor != null && !IsEnemyTombstoned(capture.id);
        }

        void DragunIntroCaptureLoop.IHost.ObserveCandidates(float now)
        {
            foreach (KeyValuePair<int, EnemyState> pair in hostBossCandidates)
                DragunIntroCaptureLoop.Observe(this, dragunIntroCaptureState.dragunIntroCaptures,
                    pair.Key, pair.Value.actor, pair.Value.floor, now);
        }

        void DragunIntroCaptureLoop.IHost.Failed(Exception error)
        {
            if (++dragunIntroCaptureState.dragunIntroCaptureErrors <= 8)
                try { LogBoth("Dragun intro observation failed: " + error); } catch { }
        }

        private void ClearDragunIntroCaptures()
        {
            ClearDragunIntroStreams();
            dragunIntroCaptureState.dragunIntroCaptureGeneration = new object();
            dragunIntroCaptureState.dragunIntroCaptures.Clear();
            dragunIntroCaptureState.dragunIntroCaptureErrors = 0;
        }

        internal sealed class DragunIntroStream
        {
            public DragunIntroWire.Assembler Assembler;
            public DragunIntroWire.Frame Frame;
            public float FreshUntil;
            public bool Closed;
            public DragunIntroVisual View;
            public Dungeonator.RoomHandler Room;
            public Dungeonator.Dungeon World;
            public AIActor Actor;
            public uint LastDrawnSequence;
        }

        private readonly Dictionary<int, DragunIntroStream> dragunIntroStreams = new Dictionary<int, DragunIntroStream>();

        private sealed class DragunIntroTransportState
        {
            internal readonly List<int> dragunIntroUnboundRemoveScratch = new List<int>();
            internal int dragunIntroStreamsDropped;
            // #318/room-customAmbient：0xBB 收到的帧被**应用**了多少次、被哪一层拒了多少次。
            // `clientParts` 读的是收到的 Frame，应用与否看不见；不记这一组，通道"活着"和
            // "画面真的变了"就分不开。
            internal int dragunIntroApplyOk, dragunIntroApplyActorMissing, dragunIntroApplyWrongActor,
                dragunIntroApplyResourceMissing, dragunIntroApplyRoomMiss, dragunIntroApplySameSeq,
                dragunIntroApplyThrew, dragunIntroScreenAmbient, dragunIntroScreenFade;
            internal float dragunIntroApplyLogAt;
            internal int dragunIntroLoggedFaultKinds;
            internal long dragunIntroLoggedFaults;
        }

        private readonly DragunIntroTransportState dragunIntroTransportState = new DragunIntroTransportState();

        internal static bool ShouldAcceptDragunIntroForWorld(bool hasGameManager, bool isLoadingLevel,
            bool hasDungeon, bool hasFloorDescriptor, bool followingHostLoad,
            bool hasClientLoadingFloor, bool floorStandsHere)
        {
            return DragunIntroTransportController.ShouldAcceptDragunIntroForWorld(hasGameManager, isLoadingLevel, hasDungeon,
                hasFloorDescriptor, followingHostLoad, hasClientLoadingFloor, floorStandsHere);
        }

        private bool IsClientDragunWorldReady(GameManager gameManager)
        {
            bool hasDesc = currentFloorDescriptor != null;
            return ShouldAcceptDragunIntroForWorld(
                gameManager != null,
                gameManager != null && gameManager.IsLoadingLevel,
                gameManager != null && gameManager.Dungeon != null,
                hasDesc,
                followingHostLoad,
                clientLoadingFloor != null,
                !hasDesc || FloorAlreadyStandsHere(currentFloorDescriptor));
        }

        private void PublishDragunIntroFrame(byte[][] packets)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            for (int i = 0; i < packets.Length; i++)
                BroadcastWorldPacket(packets[i]);
        }

        private void LogDragunIntroApply()
        {
            int faultKinds = (dragunIntroTransportState.dragunIntroApplyActorMissing != 0 ? 1 : 0)
                | (dragunIntroTransportState.dragunIntroApplyWrongActor != 0 ? 2 : 0) | (dragunIntroTransportState.dragunIntroApplyResourceMissing != 0 ? 4 : 0)
                | (dragunIntroTransportState.dragunIntroApplyRoomMiss != 0 ? 8 : 0) | (dragunIntroTransportState.dragunIntroApplyThrew != 0 ? 16 : 0)
                | (dragunIntroTransportState.dragunIntroStreamsDropped != 0 ? 32 : 0);
            long faults = (long)dragunIntroTransportState.dragunIntroApplyActorMissing + dragunIntroTransportState.dragunIntroApplyWrongActor + dragunIntroTransportState.dragunIntroApplyResourceMissing
                + dragunIntroTransportState.dragunIntroApplyRoomMiss + dragunIntroTransportState.dragunIntroApplyThrew + dragunIntroTransportState.dragunIntroStreamsDropped;
            bool kindsChanged = faultKinds != dragunIntroTransportState.dragunIntroLoggedFaultKinds;
            float now = Time.unscaledTime;
            if (now < dragunIntroTransportState.dragunIntroApplyLogAt && (verboseLogs || !kindsChanged)) return;
            if (!verboseLogs && !kindsChanged && faults == dragunIntroTransportState.dragunIntroLoggedFaults) return;
            dragunIntroTransportState.dragunIntroApplyLogAt = now + 10f;
            dragunIntroTransportState.dragunIntroLoggedFaultKinds = faultKinds;
            dragunIntroTransportState.dragunIntroLoggedFaults = faults;
            LogBoth("dragun-intro apply ok=" + dragunIntroTransportState.dragunIntroApplyOk
                + " sameSeq=" + dragunIntroTransportState.dragunIntroApplySameSeq
                + " actorMissing=" + dragunIntroTransportState.dragunIntroApplyActorMissing
                + " wrongActor=" + dragunIntroTransportState.dragunIntroApplyWrongActor
                + " resourceMissing=" + dragunIntroTransportState.dragunIntroApplyResourceMissing
                + " roomMiss=" + dragunIntroTransportState.dragunIntroApplyRoomMiss
                + " threw=" + dragunIntroTransportState.dragunIntroApplyThrew
                + " screenAmbient=" + dragunIntroTransportState.dragunIntroScreenAmbient
                + " screenFade=" + dragunIntroTransportState.dragunIntroScreenFade
                + " roomAmbient=" + DragunIntroRoomAmbientMirrors()
                + " dropped=" + dragunIntroTransportState.dragunIntroStreamsDropped);
        }

        private int DragunIntroRoomAmbientMirrors()
        {
            int total = 0;
            foreach (KeyValuePair<int, DragunIntroStream> pair in dragunIntroStreams)
                if (pair.Value != null && pair.Value.View != null) total += pair.Value.View.RoomAmbientMirrors;
            return total;
        }

        private static bool DragunIntroReplicaInRoom(EnemyState state, Dungeonator.RoomHandler room)
        {
            GameManager gm = GameManager.Instance;
            if (room == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            return gm.Dungeon.data.CheckInBoundsAndValid(cell)
                && gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) == room;
        }

        private void HandleDragunIntro(byte[] data)
        {
            if (IsClient && sessionStarted) DragunIntroTransportController.Handle(this, dragunIntroStreams, data, ProtocolRevision);
        }

        private void TickDragunIntroStreams()
        {
            if (!IsClient) return;
            LogDragunIntroApply();
            DragunIntroTransportController.Tick(this, dragunIntroStreams, dragunIntroTransportState.dragunIntroUnboundRemoveScratch);
        }

        bool DragunIntroTransportController.IPort.Ready(GameManager gm) { return IsClientDragunWorldReady(gm); }
        bool DragunIntroTransportController.IPort.Tombstone(int id) { return IsEnemyTombstoned(id); }
        bool DragunIntroTransportController.IPort.Matches(int id, AIActor actor)
        {
            EnemyState state;
            return enemyStates.TryGetValue(id, out state) && state.actor == actor;
        }
        bool DragunIntroTransportController.IPort.InRoom(int id, AIActor actor, Dungeonator.RoomHandler room, out string guid)
        {
            EnemyState state;
            guid = null;
            if (!enemyStates.TryGetValue(id, out state) || state.actor != actor || !DragunIntroReplicaInRoom(state, room)) return false;
            guid = state.guid;
            return true;
        }
        bool DragunIntroTransportController.IPort.Boss(int id, out AIActor actor) { return TryGetBossChildrenActor(id, out actor); }
        AIActor DragunIntroTransportController.IPort.Prefab(string guid) { return ResolveEnemyResourcePrefab(guid) as AIActor; }
        bool DragunIntroTransportController.IPort.YieldToDeathView() { return bossDeathView != null; }
        void DragunIntroTransportController.IPort.Fault(string text) { LogBoth(text); }
        void DragunIntroTransportController.IPort.Count(DragunIntroTransportController.Counter c)
        {
            switch (c)
            {
                case DragunIntroTransportController.Counter.StreamsDropped: dragunIntroTransportState.dragunIntroStreamsDropped++; break;
                case DragunIntroTransportController.Counter.ApplySameSeq: dragunIntroTransportState.dragunIntroApplySameSeq++; break;
                case DragunIntroTransportController.Counter.ApplyActorMissing: dragunIntroTransportState.dragunIntroApplyActorMissing++; break;
                case DragunIntroTransportController.Counter.ApplyRoomMiss: dragunIntroTransportState.dragunIntroApplyRoomMiss++; break;
                case DragunIntroTransportController.Counter.ApplyWrongActor: dragunIntroTransportState.dragunIntroApplyWrongActor++; break;
                case DragunIntroTransportController.Counter.ApplyResourceMissing: dragunIntroTransportState.dragunIntroApplyResourceMissing++; break;
                case DragunIntroTransportController.Counter.ApplyThrew: dragunIntroTransportState.dragunIntroApplyThrew++; break;
                case DragunIntroTransportController.Counter.ApplyOk: dragunIntroTransportState.dragunIntroApplyOk++; break;
                case DragunIntroTransportController.Counter.ScreenAmbient: dragunIntroTransportState.dragunIntroScreenAmbient++; break;
                case DragunIntroTransportController.Counter.ScreenFade: dragunIntroTransportState.dragunIntroScreenFade++; break;
            }
        }

        private void ClearDragunIntroStreams()
        {
            dragunIntroTransportState.dragunIntroApplyLogAt = 0f;
            dragunIntroTransportState.dragunIntroLoggedFaultKinds = 0;
            dragunIntroTransportState.dragunIntroLoggedFaults = 0;
            if (dragunIntroStreams.Count == 0) { dragunIntroTransportState.dragunIntroStreamsDropped = 0; return; }
            dragunIntroTransportState.dragunIntroApplyOk = dragunIntroTransportState.dragunIntroApplySameSeq = dragunIntroTransportState.dragunIntroApplyActorMissing =
                dragunIntroTransportState.dragunIntroApplyWrongActor = dragunIntroTransportState.dragunIntroApplyResourceMissing = dragunIntroTransportState.dragunIntroApplyRoomMiss =
                dragunIntroTransportState.dragunIntroApplyThrew = dragunIntroTransportState.dragunIntroScreenAmbient = dragunIntroTransportState.dragunIntroScreenFade = 0;
            foreach (KeyValuePair<int, DragunIntroStream> entry in dragunIntroStreams)
                DragunIntroTransportController.DisposeDragunIntroView(entry.Value);
            dragunIntroStreams.Clear();
            dragunIntroTransportState.dragunIntroStreamsDropped = 0;
        }
    }
}
