using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin : DragunIntroCaptureLoop.IHost
    {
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

        // Freshness hides a stalled view but retains ordering. Only a newer complete
        // frame can resume it. Terminal/world/actor/room departure closes the owner
        // until reset; an arbitrary timer must not truncate a live boss's effects.
        private sealed class DragunIntroStream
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

        private const int DragunIntroMaxStreams = 32;
        private const float DragunIntroFreshSeconds = 0.35f;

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


        // #20261210-r2 #12: do not create/bind a DragunIntroStream while the client has accepted
        // a new logical floor descriptor but has not yet loaded the target physical Dungeon.
        // Uses FloorAlreadyStandsHere (physical floor/room match without input-lock or IsFalling
        // checks) so Boss intro input overrides ("etgm-boss-intro"), BossDeathView, or pit falls
        // never drop valid 0xBB frames once the target floor is physically loaded.
        internal static bool ShouldAcceptDragunIntroForWorld(bool hasGameManager, bool isLoadingLevel,
            bool hasDungeon, bool hasFloorDescriptor, bool followingHostLoad,
            bool hasClientLoadingFloor, bool floorStandsHere)
        {
            if (!hasGameManager || isLoadingLevel || !hasDungeon) return false;
            if (hasFloorDescriptor && (followingHostLoad || hasClientLoadingFloor || !floorStandsHere))
                return false;
            return true;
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

        // Host: publish one assembled frame. The frame is already built by the
        // capture sampler from authored identities; this method only transports it.
        private void PublishDragunIntroFrame(byte[][] packets)
        {
            if (IsClient || !hosting || !sessionStarted) return;
            for (int i = 0; i < packets.Length; i++)
                BroadcastWorldPacket(packets[i]);
        }

        // Client: accept an assembled chunk.
        private void HandleDragunIntro(byte[] data)
        {
            if (!IsClient || !sessionStarted) return;
            if (data == null || !DragunIntroWire.Valid(data, ProtocolRevision)) return;
            GameManager gameManager = GameManager.Instance;
            if (!IsClientDragunWorldReady(gameManager)) return;
            int id = BitConverter.ToUInt16(data, 12);
            if (IsEnemyTombstoned(id)) return;
            DragunIntroStream stream;
            if (!dragunIntroStreams.TryGetValue(id, out stream))
            {
                if (dragunIntroStreams.Count >= DragunIntroMaxStreams)
                {
                    dragunIntroTransportState.dragunIntroStreamsDropped++;
                    return;
                }
                stream = new DragunIntroStream
                {
                    Assembler = new DragunIntroWire.Assembler((ushort)id),
                    World = null,
                };
                dragunIntroStreams[id] = stream;
            }
            // A closed owner is a retained tombstone: late chunks never revive it.
            if (stream.Closed) return;
            DragunIntroWire.Frame frame = stream.Assembler.Accept(data, ProtocolRevision);
            if (frame == null) return;
            stream.Frame = frame;
            stream.FreshUntil = Time.unscaledTime + DragunIntroFreshSeconds;
            if (frame.Ended)
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
            }
        }

        private int DragunIntroRoomAmbientMirrors()
        {
            int total = 0;
            foreach (KeyValuePair<int, DragunIntroStream> pair in dragunIntroStreams)
                if (pair.Value != null && pair.Value.View != null) total += pair.Value.View.RoomAmbientMirrors;
            return total;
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

        private void TickDragunIntroStreams()
        {
            if (!IsClient) return;
            LogDragunIntroApply();
            if (dragunIntroStreams.Count == 0) return;
            GameManager gameManager = GameManager.Instance;
            foreach (KeyValuePair<int, DragunIntroStream> entry in dragunIntroStreams)
            {
                DragunIntroStream stream = entry.Value;
                if (stream.Closed) continue;
                EnemyState state;
                bool leave = false;
                if (gameManager == null || gameManager.IsLoadingLevel || gameManager.Dungeon == null) leave = true;
                else if (stream.World != null && !object.ReferenceEquals(gameManager.Dungeon, stream.World)) leave = true;
                else if (stream.Room != null && gameManager.PrimaryPlayer != null
                    && !object.ReferenceEquals(gameManager.PrimaryPlayer.CurrentRoom, stream.Room)) leave = true;
                else if (IsEnemyTombstoned(entry.Key)) leave = true;
                else if (stream.Actor != null && (!enemyStates.TryGetValue(entry.Key, out state)
                    || state.actor != stream.Actor)) leave = true;
                if (leave)
                {
                    if (stream.World == null && stream.Actor == null)
                    {
                        // Stream never bound to a target-world Dragun actor: discard cleanly instead
                        // of leaving a permanent Closed tombstone that blocks the real target floor.
                        DisposeDragunIntroView(stream);
                        dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Add(entry.Key);
                        continue;
                    }
                    // Retain the bound owner as a closed tombstone until world reset so a
                    // late chunk cannot resurrect it.
                    stream.Closed = true;
                    DisposeDragunIntroView(stream);
                    continue;
                }
                if (stream.Frame == null || stream.Frame.Ended) continue;
                if (Time.unscaledTime > stream.FreshUntil)
                {
                    DisposeDragunIntroView(stream);
                    continue;
                }
                TryApplyDragunIntroFrame(entry.Key, stream);
            }
            if (dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Count > 0)
            {
                for (int i = 0; i < dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Count; i++)
                    dragunIntroStreams.Remove(dragunIntroTransportState.dragunIntroUnboundRemoveScratch[i]);
                dragunIntroTransportState.dragunIntroUnboundRemoveScratch.Clear();
            }
        }

        private static void DisposeDragunIntroView(DragunIntroStream stream)
        {
            if (stream.View != null)
            {
                stream.View.Dispose();
                stream.View = null;
            }
            if (stream.Closed)
            {
                stream.World = null;
                stream.Room = null;
                stream.Actor = null;
            }
        }

        private bool TryApplyDragunIntroFrame(int id, DragunIntroStream stream)
        {
            if (stream.Closed || stream.Frame == null || stream.Frame.Ended
                || Time.unscaledTime > stream.FreshUntil || IsEnemyTombstoned(id)) return false;
            // The counter sits on its own line so the existing mutation target
            // (`if (stream.LastDrawnSequence == stream.Frame.Sequence) return false;`) stays
            // byte-identical in tests/test_dragun_intro_transport.ps1.
            if (stream.LastDrawnSequence == stream.Frame.Sequence) dragunIntroTransportState.dragunIntroApplySameSeq++;
            if (stream.LastDrawnSequence == stream.Frame.Sequence) return false;
            AIActor actor;
            if (!TryGetBossChildrenActor(id, out actor) || actor == null) { dragunIntroTransportState.dragunIntroApplyActorMissing++; return false; }
            if (actor.GetComponent<DraGunIntroDoer>() == null && actor.GetComponent<DraGunController>() == null) { dragunIntroTransportState.dragunIntroApplyActorMissing++; return false; }
            GameManager gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.PrimaryPlayer == null) return false;
            EnemyState state;
            if (!enemyStates.TryGetValue(id, out state) || state.actor != actor
                || !DragunIntroReplicaInRoom(state, gameManager.PrimaryPlayer.CurrentRoom))
            { dragunIntroTransportState.dragunIntroApplyRoomMiss++; return false; }
            // Reject actor replacement: the lane binds to one actor instance.
            if (stream.Actor == null) stream.Actor = actor;
            else if (!object.ReferenceEquals(stream.Actor, actor))
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
                dragunIntroTransportState.dragunIntroApplyWrongActor++;
                return false;
            }
            if (stream.World == null) stream.World = gameManager.Dungeon;
            if (stream.Room == null) stream.Room = gameManager.PrimaryPlayer.CurrentRoom;
            if (stream.View == null)
            {
                AIActor prefab = ResolveEnemyResourcePrefab(state.guid) as AIActor;
                if (prefab == null) { dragunIntroTransportState.dragunIntroApplyResourceMissing++; return false; }
                DragunIntroResources resources = null;
                // An authored-resource refusal is not a reason to drop the near-death screen state:
                // Ambient/Fade are host-state snapshots that need no resources. The view is built
                // either way and skips only the parts it cannot resolve.
                try { resources = new DragunIntroResources(prefab); }
                catch (InvalidOperationException) { dragunIntroTransportState.dragunIntroApplyResourceMissing++; }
                stream.View = new DragunIntroVisual(stream.Frame.Enemy, resources);
                // #318/room-customAmbient: the visual owns no actor, and the native consumer of
                // `usesCustomAmbient` reads the per-room prototype, so the room comes from here.
                stream.View.CurrentRoom = stream.Room;
                // #92 G1: the authoritative 0xAF death view owns Pixelator during the death
                // sequence; the near-death lane yields instead of fighting it for the fade.
                stream.View.YieldToDeathView = delegate { return bossDeathView != null; };
            }
            try
            {
                stream.View.Apply(stream.Frame, assembled: true);
            }
            catch (Exception error)
            {
                stream.Closed = true;
                DisposeDragunIntroView(stream);
                dragunIntroTransportState.dragunIntroApplyThrew++;
                LogBoth("dragun-intro apply threw: " + error.Message);
                return false;
            }
            stream.LastDrawnSequence = stream.Frame.Sequence;
            dragunIntroTransportState.dragunIntroApplyOk++;
            for (int i = 0; i < stream.Frame.Parts.Length; i++)
            {
                if (stream.Frame.Parts[i].Kind == DragunIntroWire.KindAmbient) dragunIntroTransportState.dragunIntroScreenAmbient++;
                else if (stream.Frame.Parts[i].Kind == DragunIntroWire.KindFade) dragunIntroTransportState.dragunIntroScreenFade++;
            }
            return true;
        }

        private static bool DragunIntroReplicaInRoom(EnemyState state, Dungeonator.RoomHandler room)
        {
            GameManager gm = GameManager.Instance;
            if (room == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return false;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
            return gm.Dungeon.data.CheckInBoundsAndValid(cell)
                && gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell) == room;
        }

        // World reset only: drop the retained closed-owner/order history.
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
                DisposeDragunIntroView(entry.Value);
            dragunIntroStreams.Clear();
            dragunIntroTransportState.dragunIntroStreamsDropped = 0;
        }
    }
}
