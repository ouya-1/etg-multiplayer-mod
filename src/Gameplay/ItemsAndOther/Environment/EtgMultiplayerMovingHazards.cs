using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal sealed class MovingPathHazardEntry
    {
        public int id;
        public byte kind;
        public RoomHandler room;
        public PathMover mover;
        public SpeculativeRigidbody body;
    }

    internal sealed class MovingSpinHazardEntry
    {
        public int id;
        public RoomHandler room;
        public SpinningTrapController spin;
    }

    internal static class MovingHazardReplication
    {
        private static readonly FieldInfo SpinningTrapRotationField = AccessTools.Field(typeof(SpinningTrapController), "m_rotation");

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

        internal static uint NextSequence(ref uint sequence)
        {
            uint next = ++sequence;
            if (next == 0) next = ++sequence;
            return next;
        }

        internal static bool AcceptSequence(ref uint last, uint sequence)
        {
            if (last != 0 && unchecked((int)(sequence - last)) <= 0) return false;
            last = sequence;
            return true;
        }

        internal static void ApplySpinAngle(SpinningTrapController spin, float hostAngle)
        {
            float localAngle = SpinningTrapRotationField != null
                ? (float)SpinningTrapRotationField.GetValue(spin)
                : spin.spinningObject.transform.eulerAngles.z;
            if (ShouldCorrectSpinningTrapAngle(localAngle, hostAngle) && SpinningTrapRotationField != null)
                SpinningTrapRotationField.SetValue(spin, hostAngle);
        }

        internal static void RebuildMovingHazardCache(DungeonData data, int roomCount,
            List<MovingPathHazardEntry> movingPathHazards, Dictionary<int, MovingPathHazardEntry> movingPathById,
            List<MovingSpinHazardEntry> movingSpinHazards, Dictionary<int, MovingSpinHazardEntry> movingSpinById)
        {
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

        internal static void SampleMovingHazards(EtgMultiplayerPlugin owner, RoomHandler localRoom, DungeonData data,
            List<MovingPathHazardEntry> movingPathHazards, List<MovingSpinHazardEntry> movingSpinHazards,
            List<MovingHazardWire.Record> movingHazardScratch)
        {
            movingHazardScratch.Clear();
            for (int i = 0; i < movingPathHazards.Count && movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingPathHazardEntry entry = movingPathHazards[i];
                if (entry.mover == null || entry.body == null) continue;
                if (!owner.IsOccupiedMovingHazardRoom(entry.room, localRoom, data)) continue;
                int delta = entry.mover.m_currentIndexDelta;
                float deadline = 0f;
                uint waitSequence = 0;
                bool nodeDelayed = !entry.body.PathMode && entry.mover.IsInvoking("PathToNextNode")
                    && owner.TryReadMovingHazardWait(entry.mover, out deadline, out waitSequence);
                byte flags = (byte)((entry.mover.Paused ? MovingHazardWire.FlagPaused : 0)
                    | (delta < 0 ? MovingHazardWire.FlagDeltaNegative : 0)
                    | (entry.body.PathMode ? MovingHazardWire.FlagPathActive : 0)
                    | (nodeDelayed ? MovingHazardWire.FlagNodeDelay : 0));
                Vector3 pos = entry.mover.transform.position;
                movingHazardScratch.Add(new MovingHazardWire.Record {
                    Id = entry.id,
                    Kind = entry.kind,
                    Flags = flags,
                    CurrentIndex = (ushort)Mathf.Clamp(entry.mover.CurrentIndex, 0, ushort.MaxValue),
                    X = pos.x,
                    Y = pos.y,
                    Value = entry.mover.PathSpeed,
                    WaitSeconds = nodeDelayed ? Mathf.Max(0f, deadline - Time.time) : 0f,
                    WaitSequence = nodeDelayed ? waitSequence : 0u,
                });
            }

            for (int i = 0; i < movingSpinHazards.Count && movingHazardScratch.Count < MovingHazardWire.MaxRecords; i++)
            {
                MovingSpinHazardEntry entry = movingSpinHazards[i];
                if (entry.spin == null || entry.spin.spinningObject == null) continue;
                if (!owner.IsOccupiedMovingHazardRoom(entry.room, localRoom, data)) continue;
                float rot = entry.spin.m_rotation;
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
        }
    }
}
