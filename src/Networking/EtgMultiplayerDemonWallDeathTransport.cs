using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class DemonWallDeathStream
        {
            public bool Terminal, Closed;
            public AIActor Actor;
            public Dungeonator.RoomHandler Room;
            public DemonWallDeathResources Resources;
            public DemonWallDeathVisual View;
            public uint Drawn;
        }

        private readonly Dictionary<ushort, DemonWallDeathStream> demonWallDeathStreams =
            new Dictionary<ushort, DemonWallDeathStream>();
        private sealed class DemonWallDeathTransportTailState
        {
            internal readonly DemonWallDeathReplay demonWallDeathReplay = new DemonWallDeathReplay();
            internal Dungeonator.Dungeon demonWallDeathWorld;
            internal int demonWallDeathFloor;
            internal uint demonWallDeathEpoch;
            internal Guid demonWallDeathSession;
            internal float demonWallDeathClock;
        }
        private readonly DemonWallDeathTransportTailState demonWallDeathTransportTailState = new DemonWallDeathTransportTailState();
        private int demonWallDeathErrors;

        private bool EnsureDemonWallDeathScope()
        {
            var gm = GameManager.Instance;
            if (!IsClient || !sessionStarted || sessionEpoch == 0 || wireSessionId == Guid.Empty
                || gm == null || gm.IsLoadingLevel || gm.Dungeon == null)
            {
                if (!object.ReferenceEquals(demonWallDeathTransportTailState.demonWallDeathWorld, null) || demonWallDeathStreams.Count != 0)
                    ClearDemonWallDeathStreams();
                return false;
            }
            if (!object.ReferenceEquals(demonWallDeathTransportTailState.demonWallDeathWorld, gm.Dungeon) || demonWallDeathTransportTailState.demonWallDeathFloor != myFloor
                || demonWallDeathTransportTailState.demonWallDeathEpoch != sessionEpoch || demonWallDeathTransportTailState.demonWallDeathSession != wireSessionId)
            {
                ClearDemonWallDeathStreams();
                demonWallDeathTransportTailState.demonWallDeathWorld = gm.Dungeon;
                demonWallDeathTransportTailState.demonWallDeathFloor = myFloor;
                demonWallDeathTransportTailState.demonWallDeathEpoch = sessionEpoch;
                demonWallDeathTransportTailState.demonWallDeathSession = wireSessionId;
            }
            return true;
        }

        private bool AdvanceDemonWallDeathClock()
        {
            float now = Time.unscaledTime;
            if (!DemonWallDeathWire.Finite(now) || now < demonWallDeathTransportTailState.demonWallDeathClock) return false;
            demonWallDeathTransportTailState.demonWallDeathClock = now;
            return true;
        }

        private DemonWallDeathStream FindDemonWallDeathStream(ushort id)
        {
            DemonWallDeathStream stream;
            if (demonWallDeathStreams.TryGetValue(id, out stream)) return stream;
            if (demonWallDeathStreams.Count >= DemonWallDeathReplay.MaxOwners) return null;
            stream = new DemonWallDeathStream();
            demonWallDeathStreams.Add(id, stream);
            return stream;
        }

        // The common world envelope authenticates source/session/floor before this entry.
        private void HandleDemonWallDeath(byte[] data)
        {
            if (!CanCreateEnemyDummies() || !DemonWallDeathWire.Validate(data, ProtocolRevision)
                || !EnsureDemonWallDeathScope() || !AdvanceDemonWallDeathClock()) return;
            ushort id = DemonWallDeathWire.EnemyOf(data);
            var stream = FindDemonWallDeathStream(id);
            if (stream == null || stream.Closed) return;
            EnemyState state;
            if ((!stream.Terminal && IsEnemyTombstoned(id))
                || (enemyStates.TryGetValue(id, out state) && state != null
                    && (state.floor != myFloor || (state.actor != null
                        && (state.actor.EnemyGuid != DemonWallDeathSampler.Guid
                            || (stream.Terminal && !object.ReferenceEquals(state.actor, stream.Actor)))))))
            {
                CloseDemonWallDeathStream(id, stream);
                return;
            }
            DemonWallDeathWire.Frame frame;
            if (demonWallDeathTransportTailState.demonWallDeathReplay.Receive(data, ProtocolRevision, Time.unscaledTime, out frame)
                && frame.Ended) CloseDemonWallDeathStream(id, stream);
        }

        // A gameplay terminal is the provenance for a retained visual. It always
        // consumes this exact boss, even on admission failure: never run its native
        // occupancy/reward/death controller as a fallback on the client.
        private bool TryRetainDemonWallDeath(int id, EnemyState state)
        {
            if (!IsClient || state == null || state.actor == null
                || state.actor.EnemyGuid != DemonWallDeathSampler.Guid) return false;
            AIActor actor = state.actor;
            DemonWallDeathStream stream = null;
            try
            {
                if (id < 0 || id > ushort.MaxValue || !EnsureDemonWallDeathScope()
                    || !AdvanceDemonWallDeathClock()) return true;
                stream = FindDemonWallDeathStream((ushort)id);
                if (stream == null || stream.Closed || stream.Terminal) return true;
                stream.Terminal = true;
                stream.Actor = actor;
                var gm = GameManager.Instance;
                var data = gm.Dungeon.data;
                EnemyState current;
                if (state.floor != myFloor || !enemyStates.TryGetValue(id, out current)
                    || !object.ReferenceEquals(current, state) || data == null
                    || !DemonWallDeathWire.Finite(state.net.x) || !DemonWallDeathWire.Finite(state.net.y))
                {
                    CloseDemonWallDeathStream((ushort)id, stream);
                    return true;
                }
                var cell = new IntVector2(Mathf.FloorToInt(state.net.x), Mathf.FloorToInt(state.net.y));
                if (data.CheckInBoundsAndValid(cell)) stream.Room = data.GetAbsoluteRoomFromPosition(cell);
                if (stream.Room == null || gm.PrimaryPlayer == null
                    || !object.ReferenceEquals(gm.PrimaryPlayer.CurrentRoom, stream.Room))
                    CloseDemonWallDeathStream((ushort)id, stream);
            }
            catch (Exception error)
            {
                if (stream != null) CloseDemonWallDeathStream((ushort)id, stream);
                DemonWallDeathStreamFailed(error);
            }
            finally { DisposeDemonWallDeathReplica(actor); }
            return true;
        }

        private void DisposeDemonWallDeathReplica(AIActor actor)
        {
            try
            {
                foreach (var body in actor.GetComponentsInChildren<SpeculativeRigidbody>(true))
                {
                    body.Velocity = Vector2.zero;
                    body.CollideWithOthers = false;
                    body.CollideWithTileMap = false;
                    body.enabled = false;
                }
                foreach (var renderer in actor.GetComponentsInChildren<Renderer>(true)) renderer.enabled = false;
            }
            catch (Exception error) { DemonWallDeathStreamFailed(error); }
            finally
            {
                if (actor != null && actor.gameObject != null) UnityEngine.Object.Destroy(actor.gameObject);
            }
        }

        private void TickDemonWallDeathStreams()
        {
            if (!EnsureDemonWallDeathScope() || !AdvanceDemonWallDeathClock()) return;
            demonWallDeathTransportTailState.demonWallDeathReplay.Expire(Time.unscaledTime);
            var gm = GameManager.Instance;
            foreach (var pair in demonWallDeathStreams)
            {
                var stream = pair.Value;
                if (stream.Closed || !stream.Terminal) continue;
                EnemyState state;
                if (gm.PrimaryPlayer == null || !object.ReferenceEquals(gm.PrimaryPlayer.CurrentRoom, stream.Room)
                    || (enemyStates.TryGetValue(pair.Key, out state) && state != null
                        && (state.floor != myFloor || (state.actor != null
                            && !object.ReferenceEquals(state.actor, stream.Actor)))))
                {
                    CloseDemonWallDeathStream(pair.Key, stream);
                    continue;
                }
                DemonWallDeathWire.Frame frame;
                float received;
                if (!CanCreateEnemyDummies() || !demonWallDeathTransportTailState.demonWallDeathReplay.TryGet(pair.Key, out frame, out received))
                {
                    DisposeDemonWallDeathView(stream);
                    continue;
                }
                if (stream.View != null && stream.Drawn == frame.Sequence) continue;
                try
                {
                    if (stream.Resources == null)
                    {
                        AIActor prefab = ResolveEnemyResourcePrefab(DemonWallDeathSampler.Guid);
                        if (prefab == null) continue;
                        stream.Resources = new DemonWallDeathResources(prefab);
                    }
                    if (stream.View == null) stream.View = new DemonWallDeathVisual(pair.Key, stream.Resources);
                    if (!stream.View.Apply(frame)) throw new InvalidOperationException("DemonWall death view rejected");
                    stream.Drawn = frame.Sequence;
                }
                catch (Exception error)
                {
                    CloseDemonWallDeathStream(pair.Key, stream);
                    DemonWallDeathStreamFailed(error);
                }
            }
        }

        private static void DisposeDemonWallDeathView(DemonWallDeathStream stream)
        {
            if (stream.View != null) stream.View.Dispose();
            stream.View = null;
            stream.Drawn = 0;
        }

        private void CloseDemonWallDeathStream(ushort id, DemonWallDeathStream stream)
        {
            DisposeDemonWallDeathView(stream);
            stream.Closed = true;
            stream.Resources = null;
            stream.Actor = null;
            stream.Room = null;
            demonWallDeathTransportTailState.demonWallDeathReplay.Retire(id);
        }

        private void DemonWallDeathStreamFailed(Exception error)
        {
            if (++demonWallDeathErrors <= 8)
                try { LogBoth("DemonWall death stream failed: " + error); } catch { }
        }

        private void ClearDemonWallDeathStreams()
        {
            foreach (var pair in demonWallDeathStreams) CloseDemonWallDeathStream(pair.Key, pair.Value);
            demonWallDeathStreams.Clear();
            demonWallDeathTransportTailState.demonWallDeathReplay.Clear();
            demonWallDeathTransportTailState.demonWallDeathWorld = null;
            demonWallDeathTransportTailState.demonWallDeathFloor = 0;
            demonWallDeathTransportTailState.demonWallDeathEpoch = 0;
            demonWallDeathTransportTailState.demonWallDeathSession = Guid.Empty;
            demonWallDeathTransportTailState.demonWallDeathClock = 0;
            demonWallDeathErrors = 0;
        }
    }
}
