using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static readonly FieldInfo PathMoverIndexField = AccessTools.Field(typeof(PathMover), "m_currentIndex");
        private static readonly FieldInfo PathMoverDeltaField = AccessTools.Field(typeof(PathMover), "m_currentIndexDelta");
        private static readonly FieldInfo SpinningTrapRotationField = AccessTools.Field(typeof(SpinningTrapController), "m_rotation");

        private sealed class MovingPathHazardEntry
        {
            public int id;
            public byte kind;
            public RoomHandler room;
            public PathMover mover;
            public SpeculativeRigidbody body;
        }

        private sealed class MovingSpinHazardEntry
        {
            public int id;
            public RoomHandler room;
            public SpinningTrapController spin;
        }

        private sealed class MovingHazardsState
        {
            internal readonly List<MovingPathHazardEntry> movingPathHazards = new List<MovingPathHazardEntry>();
            internal readonly Dictionary<int, MovingPathHazardEntry> movingPathById = new Dictionary<int, MovingPathHazardEntry>();
            internal readonly List<MovingSpinHazardEntry> movingSpinHazards = new List<MovingSpinHazardEntry>();
            internal readonly Dictionary<int, MovingSpinHazardEntry> movingSpinById = new Dictionary<int, MovingSpinHazardEntry>();
            internal readonly List<MovingHazardWire.Record> movingHazardScratch = new List<MovingHazardWire.Record>();
            internal int movingHazardCacheFloor = -1;
            internal int movingHazardCacheRoomCount = -1;
            internal float movingHazardSampleTimer;
            internal float movingHazardRebuildAt = -10f;
            internal uint movingHazardTxSeq;
            internal uint movingHazardRxSeq;
        }

        private readonly MovingHazardsState movingHazardsState = new MovingHazardsState();

        internal static int ComputeMovingHazardCorrection(float localX, float localY, float hostX, float hostY,
            int localIndex, int hostIndex, out float outX, out float outY)
        {
            float dx = hostX - localX;
            float dy = hostY - localY;
            float distSq = dx * dx + dy * dy;
            if (localIndex == hostIndex && distSq <= 0.35f * 0.35f)
            {
                outX = localX;
                outY = localY;
                return 0;
            }
            if (localIndex != hostIndex || distSq > 2.5f * 2.5f)
            {
                outX = hostX;
                outY = hostY;
                return 2;
            }
            outX = (localX + hostX) * 0.5f;
            outY = (localY + hostY) * 0.5f;
            return 1;
        }

        internal static bool ShouldCorrectSpinningTrapAngle(float localAngle, float hostAngle)
        {
            float d = ((hostAngle - localAngle) % 360f + 540f) % 360f - 180f;
            return d > 5f || d < -5f;
        }

        private static int MovingHazardId(byte kind, IntVector2 roomBase, Vector2 anchor, int extraX, int extraY)
        {
            unchecked
            {
                uint h = 2166136261u;
                h = (h ^ kind) * 16777619u;
                h = (h ^ (uint)roomBase.x) * 16777619u;
                h = (h ^ (uint)roomBase.y) * 16777619u;
                h = (h ^ (uint)Mathf.RoundToInt(anchor.x * 16f)) * 16777619u;
                h = (h ^ (uint)Mathf.RoundToInt(anchor.y * 16f)) * 16777619u;
                h = (h ^ (uint)extraX) * 16777619u;
                h = (h ^ (uint)extraY) * 16777619u;
                int id = (int)(h & 0x7FFFFFFFu);
                return id == 0 ? 1 : id;
            }
        }

        private void EnsureMovingHazardCache(bool forceMissing)
        {
            if (!GameManager.HasInstance || GameManager.Instance.Dungeon == null || GameManager.Instance.Dungeon.data == null)
                return;
            DungeonData data = GameManager.Instance.Dungeon.data;
            int roomCount = data.rooms == null ? 0 : data.rooms.Count;
            if (movingHazardsState.movingHazardCacheFloor == myFloor)
            {
                if (movingHazardsState.movingHazardCacheRoomCount == roomCount
                    && (!forceMissing || Time.unscaledTime - movingHazardsState.movingHazardRebuildAt < 1f)) return;
            }
            movingHazardsState.movingHazardCacheFloor = myFloor;
            movingHazardsState.movingHazardCacheRoomCount = roomCount;
            movingHazardsState.movingHazardRebuildAt = Time.unscaledTime;
            movingHazardsState.movingPathHazards.Clear();
            movingHazardsState.movingPathById.Clear();
            movingHazardsState.movingSpinHazards.Clear();
            movingHazardsState.movingSpinById.Clear();

            for (int roomIndex = 0; roomIndex < roomCount; roomIndex++)
            {
                RoomHandler room = data.rooms[roomIndex];
                if (room == null || room.area == null || room.hierarchyParent == null) continue;
                foreach (PathMover mover in room.hierarchyParent.GetComponentsInChildren<PathMover>(true))
                {
                    if (mover == null || mover.Path == null || mover.Path.nodes == null || mover.Path.nodes.Count < 2)
                        continue;
                    byte kind;
                    int ex = 0, ey = 0;
                    PathingTrapController trap = mover.GetComponent<PathingTrapController>();
                    if (trap != null) kind = MovingHazardWire.KindPathingTrap;
                    else
                    {
                        MovingPlatform platform = mover.GetComponent<MovingPlatform>();
                        if (platform == null || platform.StaticForPitfall) continue;
                        kind = MovingHazardWire.KindMovingPlatform;
                        ex = platform.Size.x;
                        ey = platform.Size.y;
                    }
                    SpeculativeRigidbody body = mover.specRigidbody;
                    if (body == null) continue;
                    int startNode = Mathf.Clamp(mover.PathStartNode, 0, mover.Path.nodes.Count - 1);
                    Vector2 anchor = mover.Path.nodes[startNode].RoomPosition + mover.nodeOffset;
                    int id = MovingHazardId(kind, room.area.basePosition, anchor, ex, ey);
                    MovingPathHazardEntry entry = new MovingPathHazardEntry {
                        id = id, kind = kind, room = room, mover = mover, body = body,
                    };
                    movingHazardsState.movingPathHazards.Add(entry);
                    movingHazardsState.movingPathById[id] = entry;
                }

                foreach (SpinningTrapController spin in room.hierarchyParent.GetComponentsInChildren<SpinningTrapController>(true))
                {
                    if (spin == null || spin.spinningObject == null) continue;
                    int id = MovingHazardId(MovingHazardWire.KindSpinningTrap, room.area.basePosition,
                        (Vector2)spin.transform.position, 0, 0);
                    MovingSpinHazardEntry entry = new MovingSpinHazardEntry { id = id, room = room, spin = spin };
                    movingHazardsState.movingSpinHazards.Add(entry);
                    movingHazardsState.movingSpinById[id] = entry;
                }
            }
        }

        private static bool IsOccupiedMovingHazardRoom(RoomHandler room, RoomHandler localRoom,
            DungeonData data, Dictionary<int, Peer> peers)
        {
            if (room == null) return false;
            if (ReferenceEquals(room, localRoom)) return true;
            foreach (Peer p in peers.Values)
            {
                if (p == null || !p.hasPos) continue;
                RoomHandler pr = data.GetAbsoluteRoomFromPosition(p.netPos.IntXY(VectorConversions.Floor));
                if (ReferenceEquals(pr, room)) return true;
            }
            return false;
        }

        private void TickMovingHazards(float dt)
        {
            if (IsClient || !hosting || !sessionStarted || !CanCreateEnemyDummies()) return;
            if (!GameManager.HasInstance || GameManager.Instance.IsLoadingLevel || GameManager.Instance.IsPaused) return;
            movingHazardsState.movingHazardSampleTimer += dt;
            if (movingHazardsState.movingHazardSampleTimer < MovingHazardWire.SampleInterval) return;
            movingHazardsState.movingHazardSampleTimer = 0f;

            EnsureMovingHazardCache(false);
            if (movingHazardsState.movingPathHazards.Count == 0 && movingHazardsState.movingSpinHazards.Count == 0) return;

            DungeonData data = GameManager.Instance.Dungeon != null ? GameManager.Instance.Dungeon.data : null;
            if (data == null) return;
            RoomHandler localRoom = GameManager.Instance.PrimaryPlayer != null ? GameManager.Instance.PrimaryPlayer.CurrentRoom : null;

            movingHazardsState.movingHazardScratch.Clear();
            for (int i = 0; i < movingHazardsState.movingPathHazards.Count && movingHazardsState.movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingPathHazardEntry entry = movingHazardsState.movingPathHazards[i];
                if (entry.mover == null || entry.body == null) continue;
                if (!IsOccupiedMovingHazardRoom(entry.room, localRoom, data, remotePlayers)) continue;
                int delta = entry.mover.m_currentIndexDelta;
                MovingHazardNodeWait nodeWait = null;
                bool nodeDelayed = !entry.body.PathMode && entry.mover.IsInvoking("PathToNextNode")
                    && movingHazardNodeWaits.TryGetValue(entry.mover, out nodeWait);
                byte flags = (byte)((entry.mover.Paused ? MovingHazardWire.FlagPaused : 0)
                    | (delta < 0 ? MovingHazardWire.FlagDeltaNegative : 0)
                    | (entry.body.PathMode ? MovingHazardWire.FlagPathActive : 0)
                    | (nodeDelayed ? MovingHazardWire.FlagNodeDelay : 0));
                Vector3 pos = entry.mover.transform.position;
                movingHazardsState.movingHazardScratch.Add(new MovingHazardWire.Record {
                    Id = entry.id,
                    Kind = entry.kind,
                    Flags = flags,
                    CurrentIndex = (ushort)Mathf.Clamp(entry.mover.CurrentIndex, 0, ushort.MaxValue),
                    X = pos.x,
                    Y = pos.y,
                    Value = entry.mover.PathSpeed,
                    WaitSeconds = nodeDelayed ? Mathf.Max(0f, nodeWait.deadline - Time.time) : 0f,
                    WaitSequence = nodeDelayed ? nodeWait.sequence : 0u,
                });
            }

            for (int i = 0; i < movingHazardsState.movingSpinHazards.Count && movingHazardsState.movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingSpinHazardEntry entry = movingHazardsState.movingSpinHazards[i];
                if (entry.spin == null || entry.spin.spinningObject == null) continue;
                if (!IsOccupiedMovingHazardRoom(entry.room, localRoom, data, remotePlayers)) continue;
                float rot = entry.spin.m_rotation;
                Vector3 pos = entry.spin.transform.position;
                movingHazardsState.movingHazardScratch.Add(new MovingHazardWire.Record {
                    Id = entry.id,
                    Kind = MovingHazardWire.KindSpinningTrap,
                    Flags = 0,
                    CurrentIndex = 0,
                    X = pos.x,
                    Y = pos.y,
                    Value = rot,
                });
            }

            if (movingHazardsState.movingHazardScratch.Count == 0) return;
            uint seq = ++movingHazardsState.movingHazardTxSeq;
            if (seq == 0) seq = ++movingHazardsState.movingHazardTxSeq;
            byte[] packet = MovingHazardWire.Encode(seq, ProtocolRevision, movingHazardsState.movingHazardScratch);
            if (packet != null) BroadcastWorldPacket(packet);
        }

        private void HandleMovingHazards(byte[] data)
        {
            if (!IsClient || !sessionStarted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return;
            uint seq;
            MovingHazardWire.Record[] records;
            if (!MovingHazardWire.TryRead(data, ProtocolRevision, out seq, out records)) return;
            if (movingHazardsState.movingHazardRxSeq != 0 && unchecked((int)(seq - movingHazardsState.movingHazardRxSeq)) <= 0) return;
            movingHazardsState.movingHazardRxSeq = seq;

            EnsureMovingHazardCache(false);
            for (int i = 0; i < records.Length; i++)
            {
                MovingHazardWire.Record rec = records[i];
                if (rec.Kind == MovingHazardWire.KindSpinningTrap)
                {
                    MovingSpinHazardEntry spinEntry;
                    if (!movingHazardsState.movingSpinById.TryGetValue(rec.Id, out spinEntry) || spinEntry.spin == null)
                    {
                        EnsureMovingHazardCache(true);
                        if (!movingHazardsState.movingSpinById.TryGetValue(rec.Id, out spinEntry) || spinEntry.spin == null) continue;
                    }
                    float localAngle = SpinningTrapRotationField != null
                        ? (float)SpinningTrapRotationField.GetValue(spinEntry.spin)
                        : spinEntry.spin.spinningObject.transform.eulerAngles.z;
                    if (ShouldCorrectSpinningTrapAngle(localAngle, rec.Value) && SpinningTrapRotationField != null)
                        SpinningTrapRotationField.SetValue(spinEntry.spin, rec.Value);
                    continue;
                }

                MovingPathHazardEntry pathEntry;
                if (!movingHazardsState.movingPathById.TryGetValue(rec.Id, out pathEntry) || pathEntry.mover == null || pathEntry.body == null)
                {
                    EnsureMovingHazardCache(true);
                    if (!movingHazardsState.movingPathById.TryGetValue(rec.Id, out pathEntry) || pathEntry.mover == null || pathEntry.body == null) continue;
                }
                PathMover mover = pathEntry.mover;
                if (mover.Path == null || mover.Path.nodes == null || rec.CurrentIndex >= mover.Path.nodes.Count) continue;
                QueueMovingHazardCorrection(pathEntry, rec);
            }
        }

        private void ClearMovingHazards()
        {
            ClearMovingHazardCorrections();
            movingHazardsState.movingPathHazards.Clear();
            movingHazardsState.movingPathById.Clear();
            movingHazardsState.movingSpinHazards.Clear();
            movingHazardsState.movingSpinById.Clear();
            movingHazardsState.movingHazardScratch.Clear();
            movingHazardsState.movingHazardCacheFloor = -1;
            movingHazardsState.movingHazardCacheRoomCount = -1;
            movingHazardsState.movingHazardSampleTimer = 0f;
            movingHazardsState.movingHazardRebuildAt = -10f;
            movingHazardsState.movingHazardTxSeq = 0;
            movingHazardsState.movingHazardRxSeq = 0;
        }
    }
}
