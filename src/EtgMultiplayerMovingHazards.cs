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
        private static readonly MethodInfo PathMoverToNextMethod = AccessTools.Method(typeof(PathMover), "PathToNextNode");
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

        private readonly List<MovingPathHazardEntry> movingPathHazards = new List<MovingPathHazardEntry>();
        private readonly Dictionary<int, MovingPathHazardEntry> movingPathById = new Dictionary<int, MovingPathHazardEntry>();
        private readonly List<MovingSpinHazardEntry> movingSpinHazards = new List<MovingSpinHazardEntry>();
        private readonly Dictionary<int, MovingSpinHazardEntry> movingSpinById = new Dictionary<int, MovingSpinHazardEntry>();
        private readonly List<MovingHazardWire.Record> movingHazardScratch = new List<MovingHazardWire.Record>();
        private int movingHazardCacheFloor = -1;
        private int movingHazardCacheRoomCount = -1;
        private float movingHazardSampleTimer;
        private float movingHazardRebuildAt = -10f;
        private uint movingHazardTxSeq;
        private uint movingHazardRxSeq;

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
            if (movingHazardCacheFloor == myFloor)
            {
                if (movingHazardCacheRoomCount == roomCount
                    && (!forceMissing || Time.unscaledTime - movingHazardRebuildAt < 1f)) return;
            }
            movingHazardCacheFloor = myFloor;
            movingHazardCacheRoomCount = roomCount;
            movingHazardRebuildAt = Time.unscaledTime;
            movingPathHazards.Clear();
            movingPathById.Clear();
            movingSpinHazards.Clear();
            movingSpinById.Clear();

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
                    movingPathHazards.Add(entry);
                    movingPathById[id] = entry;
                }

                foreach (SpinningTrapController spin in room.hierarchyParent.GetComponentsInChildren<SpinningTrapController>(true))
                {
                    if (spin == null || spin.spinningObject == null) continue;
                    int id = MovingHazardId(MovingHazardWire.KindSpinningTrap, room.area.basePosition,
                        (Vector2)spin.transform.position, 0, 0);
                    MovingSpinHazardEntry entry = new MovingSpinHazardEntry { id = id, room = room, spin = spin };
                    movingSpinHazards.Add(entry);
                    movingSpinById[id] = entry;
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
            movingHazardSampleTimer += dt;
            if (movingHazardSampleTimer < MovingHazardWire.SampleInterval) return;
            movingHazardSampleTimer = 0f;

            EnsureMovingHazardCache(false);
            if (movingPathHazards.Count == 0 && movingSpinHazards.Count == 0) return;

            DungeonData data = GameManager.Instance.Dungeon != null ? GameManager.Instance.Dungeon.data : null;
            if (data == null) return;
            RoomHandler localRoom = GameManager.Instance.PrimaryPlayer != null ? GameManager.Instance.PrimaryPlayer.CurrentRoom : null;

            movingHazardScratch.Clear();
            for (int i = 0; i < movingPathHazards.Count && movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingPathHazardEntry entry = movingPathHazards[i];
                if (entry.mover == null || entry.body == null) continue;
                if (!IsOccupiedMovingHazardRoom(entry.room, localRoom, data, remotePlayers)) continue;
                int delta = PathMoverDeltaField != null ? (int)PathMoverDeltaField.GetValue(entry.mover) : 1;
                byte flags = (byte)((entry.mover.Paused ? MovingHazardWire.FlagPaused : 0)
                    | (delta < 0 ? MovingHazardWire.FlagDeltaNegative : 0));
                Vector3 pos = entry.mover.transform.position;
                movingHazardScratch.Add(new MovingHazardWire.Record {
                    Id = entry.id,
                    Kind = entry.kind,
                    Flags = flags,
                    CurrentIndex = (ushort)Mathf.Clamp(entry.mover.CurrentIndex, 0, ushort.MaxValue),
                    X = pos.x,
                    Y = pos.y,
                    Value = entry.mover.PathSpeed,
                });
            }

            for (int i = 0; i < movingSpinHazards.Count && movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingSpinHazardEntry entry = movingSpinHazards[i];
                if (entry.spin == null || entry.spin.spinningObject == null) continue;
                if (!IsOccupiedMovingHazardRoom(entry.room, localRoom, data, remotePlayers)) continue;
                float rot = SpinningTrapRotationField != null
                    ? (float)SpinningTrapRotationField.GetValue(entry.spin)
                    : entry.spin.spinningObject.transform.eulerAngles.z;
                Vector3 pos = entry.spin.transform.position;
                movingHazardScratch.Add(new MovingHazardWire.Record {
                    Id = entry.id,
                    Kind = MovingHazardWire.KindSpinningTrap,
                    Flags = 0,
                    CurrentIndex = 0,
                    X = pos.x,
                    Y = pos.y,
                    Value = rot,
                });
            }

            if (movingHazardScratch.Count == 0) return;
            uint seq = ++movingHazardTxSeq;
            if (seq == 0) seq = ++movingHazardTxSeq;
            byte[] packet = MovingHazardWire.Encode(seq, ProtocolRevision, movingHazardScratch);
            if (packet != null) BroadcastWorldPacket(packet);
        }

        private void HandleMovingHazards(byte[] data)
        {
            if (!IsClient || !sessionStarted || !GameManager.HasInstance || GameManager.Instance.IsLoadingLevel) return;
            uint seq;
            MovingHazardWire.Record[] records;
            if (!MovingHazardWire.TryRead(data, ProtocolRevision, out seq, out records)) return;
            if (movingHazardRxSeq != 0 && unchecked((int)(seq - movingHazardRxSeq)) <= 0) return;
            movingHazardRxSeq = seq;

            EnsureMovingHazardCache(false);
            for (int i = 0; i < records.Length; i++)
            {
                MovingHazardWire.Record rec = records[i];
                if (rec.Kind == MovingHazardWire.KindSpinningTrap)
                {
                    MovingSpinHazardEntry spinEntry;
                    if (!movingSpinById.TryGetValue(rec.Id, out spinEntry) || spinEntry.spin == null)
                    {
                        EnsureMovingHazardCache(true);
                        if (!movingSpinById.TryGetValue(rec.Id, out spinEntry) || spinEntry.spin == null) continue;
                    }
                    float localAngle = SpinningTrapRotationField != null
                        ? (float)SpinningTrapRotationField.GetValue(spinEntry.spin)
                        : spinEntry.spin.spinningObject.transform.eulerAngles.z;
                    if (ShouldCorrectSpinningTrapAngle(localAngle, rec.Value) && SpinningTrapRotationField != null)
                        SpinningTrapRotationField.SetValue(spinEntry.spin, rec.Value);
                    continue;
                }

                MovingPathHazardEntry pathEntry;
                if (!movingPathById.TryGetValue(rec.Id, out pathEntry) || pathEntry.mover == null || pathEntry.body == null)
                {
                    EnsureMovingHazardCache(true);
                    if (!movingPathById.TryGetValue(rec.Id, out pathEntry) || pathEntry.mover == null || pathEntry.body == null) continue;
                }
                PathMover mover = pathEntry.mover;
                mover.Paused = (rec.Flags & MovingHazardWire.FlagPaused) != 0;
                if (mover.Path == null || mover.Path.nodes == null || rec.CurrentIndex >= mover.Path.nodes.Count) continue;

                int targetDelta = (rec.Flags & MovingHazardWire.FlagDeltaNegative) != 0 ? -1 : 1;
                if (PathMoverDeltaField != null) PathMoverDeltaField.SetValue(mover, targetDelta);

                Vector3 curPos = mover.transform.position;
                float outX, outY;
                int mode = ComputeMovingHazardCorrection(curPos.x, curPos.y, rec.X, rec.Y,
                    mover.CurrentIndex, rec.CurrentIndex, out outX, out outY);
                if (mode == 0) continue;

                if (mover.CurrentIndex != rec.CurrentIndex && PathMoverIndexField != null)
                    PathMoverIndexField.SetValue(mover, (int)rec.CurrentIndex);
                mover.transform.position = new Vector3(outX, outY, curPos.z);
                pathEntry.body.Reinitialize();
                OnTeleportedObstacleReinitialized(pathEntry.body);
                if (PathMoverToNextMethod != null) PathMoverToNextMethod.Invoke(mover, null);
            }
        }

        private void ClearMovingHazards()
        {
            movingPathHazards.Clear();
            movingPathById.Clear();
            movingSpinHazards.Clear();
            movingSpinById.Clear();
            movingHazardScratch.Clear();
            movingHazardCacheFloor = -1;
            movingHazardCacheRoomCount = -1;
            movingHazardSampleTimer = 0f;
            movingHazardRebuildAt = -10f;
            movingHazardTxSeq = 0;
            movingHazardRxSeq = 0;
        }
    }
}
