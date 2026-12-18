using System;
using System.Collections.Generic;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class CannonbalrogSmokeTransport
    {
        // The shell projects the plugin's private enemy record by value. A present
        // but null record is deliberately different from an unknown id.
        internal struct Replica
        {
            internal readonly bool Valid;
            internal readonly AIActor Actor;
            internal readonly int Floor;
            internal readonly Vector3 Net;

            internal Replica(AIActor actor, int floor, Vector3 net)
            {
                Valid = true;
                Actor = actor;
                Floor = floor;
                Net = net;
            }
        }

        internal interface IHost
        {
            bool IsClient { get; }
            bool SessionStarted { get; }
            int MyFloor { get; }
            bool CanCreateEnemyDummies();
            bool TryGetReplica(ushort id, out Replica replica);
            bool IsEnemyTombstoned(ushort id);
            AIActor ResolveTemplate();
            void LogBoth(string message);
        }

        internal sealed class CannonbalrogSmokeStream
        {
            public Dungeonator.Dungeon World;
            public Dungeonator.RoomHandler Room;
            public AIActor Actor;
            public int Floor;
            public bool Bound, Closed;
            public uint Drawn;
            public CannonbalrogSmokeVisual View;
        }

        private sealed class CannonbalrogSmokeTransportState
        {
            public readonly CannonbalrogSmokeReplay cannonbalrogSmokeReplay = new CannonbalrogSmokeReplay();
            public readonly Dictionary<ushort, CannonbalrogSmokeStream> cannonbalrogSmokeStreams;
            internal CannonbalrogSmokeTransportState(Dictionary<ushort, CannonbalrogSmokeStream> streams)
            {
                cannonbalrogSmokeStreams = streams;
            }
            public float cannonbalrogSmokeClientClock;
            public int cannonbalrogSmokeStreamErrors;
            public float cannonbalrogSmokeClientDiagAt;
            public long cannonbalrogSmokeCompleted, cannonbalrogSmokeApplied;
        }

        private readonly CannonbalrogSmokeTransportState cannonbalrogSmokeTransportState;
        internal CannonbalrogSmokeTransport(Dictionary<ushort, CannonbalrogSmokeStream> streams)
        {
            cannonbalrogSmokeTransportState = new CannonbalrogSmokeTransportState(streams);
        }

        private bool AdvanceCannonbalrogSmokeClock(float now)
        {
            if (!CannonbalrogSmokeWire.Finite(now) || now < cannonbalrogSmokeTransportState.cannonbalrogSmokeClientClock) return false;
            cannonbalrogSmokeTransportState.cannonbalrogSmokeClientClock = now;
            return true;
        }

        // Only reached after the existing world envelope has authenticated the
        // authority, session and floor. A digest is not an authority check.
        internal void HandleCannonbalrogSmoke(IHost host, byte revision, byte[] data)
        {
            if (!host.IsClient || !host.SessionStarted || !host.CanCreateEnemyDummies()) return;
            CannonbalrogSmokeWire.Header header;
            if (!CannonbalrogSmokeWire.TryHeader(data, revision, out header)) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null
                || !AdvanceCannonbalrogSmokeClock(Time.unscaledTime)) return;
            CannonbalrogSmokeStream stream;
            if (!cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.TryGetValue(header.EnemyId, out stream))
            {
                if (cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Count >= CannonbalrogSmokeReplay.MaxTracked) return;
                stream = new CannonbalrogSmokeStream { World = gm.Dungeon, Floor = host.MyFloor };
                cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Add(header.EnemyId, stream);
            }
            if (!CannonbalrogSmokeStreamAlive(host, header.EnemyId, stream, gm)) return;
            CannonbalrogSmokeCodec.Frame complete;
            if (cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Receive(data, revision, Time.unscaledTime, out complete))
            {
                cannonbalrogSmokeTransportState.cannonbalrogSmokeCompleted++;
                if (complete.Ended) CloseCannonbalrogSmokeStream(header.EnemyId, stream);
            }
        }

        private bool CannonbalrogSmokeStreamAlive(IHost host, ushort id, CannonbalrogSmokeStream stream, GameManager gm)
        {
            if (stream.Closed) return false;
            Replica state;
            bool hasState = host.TryGetReplica(id, out state);
            if (gm == null || gm.IsLoadingLevel || gm.Dungeon == null || gm.Dungeon.data == null
                || !object.ReferenceEquals(stream.World, gm.Dungeon) || stream.Floor != host.MyFloor
                || host.IsEnemyTombstoned(id)
                || (hasState && (!state.Valid || state.Floor != host.MyFloor || state.Actor == null
                    || state.Actor.EnemyGuid != CannonbalrogSmokeResources.Guid))
                || (stream.Bound && (!hasState || !object.ReferenceEquals(stream.Actor, state.Actor)
                    || gm.PrimaryPlayer == null
                    || !object.ReferenceEquals(stream.Room, gm.PrimaryPlayer.CurrentRoom)
                    || !CannonbalrogSmokeReplicaInRoom(state, stream.Room))))
            {
                CloseCannonbalrogSmokeStream(id, stream);
                return false;
            }
            return true;
        }

        internal void TickCannonbalrogSmokeStreams(IHost host)
        {
            if (!host.IsClient || !host.SessionStarted)
            {
                ClearCannonbalrogSmokeStreams();
                return;
            }
            if (!AdvanceCannonbalrogSmokeClock(Time.unscaledTime)) return;
            cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Expire(Time.unscaledTime);
            GameManager gm = GameManager.Instance;
            bool ready = host.CanCreateEnemyDummies();
            foreach (var pair in cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams)
            {
                CannonbalrogSmokeStream stream = pair.Value;
                if (!CannonbalrogSmokeStreamAlive(host, pair.Key, stream, gm)) continue;
                CannonbalrogSmokeCodec.Frame frame;
                float received;
                if (!ready || !cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.TryGet(pair.Key, out frame, out received))
                {
                    HideCannonbalrogSmokeStream(stream);
                    continue;
                }
                Replica state;
                if (!host.TryGetReplica(pair.Key, out state) || gm.PrimaryPlayer == null
                    || !CannonbalrogSmokeReplicaInRoom(state, gm.PrimaryPlayer.CurrentRoom)) continue;
                if (!stream.Bound)
                {
                    stream.Bound = true;
                    stream.Actor = state.Actor;
                    stream.Room = gm.PrimaryPlayer.CurrentRoom;
                }
                if (stream.Drawn == frame.Sequence) continue;
                try
                {
                    if (stream.View == null)
                    {
                        AIActor template = host.ResolveTemplate();
                        if (template == null) continue;
                        stream.View = new CannonbalrogSmokeVisual(pair.Key, template);
                    }
                    if (!stream.View.Apply(frame))
                        throw new InvalidOperationException("Cannonbalrog smoke view rejected complete frame");
                    stream.Drawn = frame.Sequence;
                    cannonbalrogSmokeTransportState.cannonbalrogSmokeApplied++;
                }
                catch (Exception error)
                {
                    CloseCannonbalrogSmokeStream(pair.Key, stream);
                    if (++cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors <= 8)
                        try { host.LogBoth("Cannonbalrog smoke replay failed: " + error); } catch { }
                }
            }
            if (cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Count != 0
                && Time.unscaledTime - cannonbalrogSmokeTransportState.cannonbalrogSmokeClientDiagAt >= 10f)
            {
                cannonbalrogSmokeTransportState.cannonbalrogSmokeClientDiagAt = Time.unscaledTime;
                int views = 0;
                foreach (var stream in cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Values)
                    if (stream.View != null) views++;
                try
                {
                    host.LogBoth("Cannonbalrog smoke client complete=" + cannonbalrogSmokeTransportState.cannonbalrogSmokeCompleted
                        + " applied=" + cannonbalrogSmokeTransportState.cannonbalrogSmokeApplied + " views=" + views
                        + " errors=" + cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors);
                }
                catch { }
            }
        }

        private static bool CannonbalrogSmokeReplicaInRoom(Replica state, Dungeonator.RoomHandler room)
        {
            GameManager gm = GameManager.Instance;
            if (!state.Valid || room == null || gm == null || gm.Dungeon == null || gm.Dungeon.data == null
                || !CannonbalrogSmokeWire.Finite(state.Net.x) || !CannonbalrogSmokeWire.Finite(state.Net.y))
                return false;
            IntVector2 cell = new IntVector2(Mathf.FloorToInt(state.Net.x), Mathf.FloorToInt(state.Net.y));
            return gm.Dungeon.data.CheckInBoundsAndValid(cell)
                && object.ReferenceEquals(gm.Dungeon.data.GetAbsoluteRoomFromPosition(cell), room);
        }

        private void CloseCannonbalrogSmokeStream(ushort id, CannonbalrogSmokeStream stream)
        {
            cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Retire(id);
            stream.Closed = true;
            HideCannonbalrogSmokeStream(stream);
            stream.Actor = null;
            stream.Room = null;
            stream.World = null;
        }

        private static void HideCannonbalrogSmokeStream(CannonbalrogSmokeStream stream)
        {
            if (stream.View != null) stream.View.Dispose();
            stream.View = null;
            stream.Drawn = 0;
        }

        internal void ClearCannonbalrogSmokeStreams()
        {
            foreach (CannonbalrogSmokeStream stream in cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Values)
                HideCannonbalrogSmokeStream(stream);
            cannonbalrogSmokeTransportState.cannonbalrogSmokeStreams.Clear();
            cannonbalrogSmokeTransportState.cannonbalrogSmokeReplay.Clear();
            cannonbalrogSmokeTransportState.cannonbalrogSmokeClientClock = 0;
            cannonbalrogSmokeTransportState.cannonbalrogSmokeStreamErrors = 0;
            cannonbalrogSmokeTransportState.cannonbalrogSmokeCompleted = cannonbalrogSmokeTransportState.cannonbalrogSmokeApplied = 0;
            cannonbalrogSmokeTransportState.cannonbalrogSmokeClientDiagAt = 0;
        }
    }
}
