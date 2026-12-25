using System;
using System.Collections.Generic;
using System.Reflection;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class NormalDoorRemoteCrossingCore
    {
        public const float DoorOpenProximityRadius = 0.85f;
        public const float MaxContinuousStepDistance = 6.0f;

        public struct DoorEligibilityInput
        {
            public bool IsHost;
            public bool SessionStarted;
            public bool RemotePlayerLiving;
            public bool RemotePlayerDowned;
            public bool DoorIsOpen;
            public bool DoorIsSealed;
            public bool DoorIsLocked;
            public bool DoorOneWay;
            public bool DoorClosesAfterEveryOpen;
            public bool DoorIsDestroyed;
            public bool IsOrdinaryDoorMode;
            public bool HasBlockingModuleCollider;
            public bool SubsidiaryBlockerSealed;
            public bool SubsidiaryDoorBlocked;
            public bool ParentDoorBlocked;
            public bool UpstreamRoomSealed;
            public bool DownstreamRoomSealed;
            public bool UpstreamSecretRoom;
            public bool DownstreamSecretRoom;
            public bool UpstreamBossAssemblyHolding;
            public bool DownstreamBossAssemblyHolding;
        }

        public static bool IsOrdinaryDoorEligible(DoorEligibilityInput input)
        {
            return input.IsHost
                && input.SessionStarted
                && input.RemotePlayerLiving
                && !input.RemotePlayerDowned
                && !input.DoorIsOpen
                && !input.DoorIsSealed
                && !input.DoorIsLocked
                && !input.DoorOneWay
                && !input.DoorClosesAfterEveryOpen
                && !input.DoorIsDestroyed
                && input.IsOrdinaryDoorMode
                && input.HasBlockingModuleCollider
                && !input.SubsidiaryBlockerSealed
                && !input.SubsidiaryDoorBlocked
                && !input.ParentDoorBlocked
                && !input.UpstreamRoomSealed
                && !input.DownstreamRoomSealed
                && !input.UpstreamSecretRoom
                && !input.DownstreamSecretRoom
                && !input.UpstreamBossAssemblyHolding
                && !input.DownstreamBossAssemblyHolding;
        }

        public static float DistancePointToAabbSqr(float px, float py,
            float minX, float minY, float maxX, float maxY)
        {
            float dx = px < minX ? minX - px : (px > maxX ? px - maxX : 0f);
            float dy = py < minY ? minY - py : (py > maxY ? py - maxY : 0f);
            return dx * dx + dy * dy;
        }

        private static bool ClipSegmentAxis(float p, float d, float min, float max,
            ref float tMin, ref float tMax)
        {
            if (Math.Abs(d) < 1e-6f)
            {
                return p >= min && p <= max;
            }
            float inv = 1f / d;
            float t1 = (min - p) * inv;
            float t2 = (max - p) * inv;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }
            if (t1 > tMin) tMin = t1;
            if (t2 < tMax) tMax = t2;
            return tMin <= tMax;
        }

        private static bool TryClipSegmentToAabb(float x0, float y0, float dx, float dy,
            float minX, float minY, float maxX, float maxY, out float tMin, out float tMax)
        {
            tMin = 0f;
            tMax = 1f;
            return ClipSegmentAxis(x0, dx, minX, maxX, ref tMin, ref tMax)
                && ClipSegmentAxis(y0, dy, minY, maxY, ref tMin, ref tMax);
        }

        public static bool ShouldOpenForRemoteMovement(DoorEligibilityInput input,
            bool hasContinuousPrev, float prevX, float prevY, float currX, float currY,
            float minX, float minY, float maxX, float maxY)
        {
            if (!IsOrdinaryDoorEligible(input)) return false;
            if (minX > maxX || minY > maxY) return false;
            float radius = DoorOpenProximityRadius;
            float maxDistSqr = radius * radius;
            if (DistancePointToAabbSqr(currX, currY, minX, minY, maxX, maxY) <= maxDistSqr)
                return true;
            if (!hasContinuousPrev) return false;
            float dx = currX - prevX;
            float dy = currY - prevY;
            float stepSqr = dx * dx + dy * dy;
            if (stepSqr <= 1e-6f || stepSqr > MaxContinuousStepDistance * MaxContinuousStepDistance)
                return false;
            float t0, t1;
            if (TryClipSegmentToAabb(prevX, prevY, dx, dy, minX, minY, maxX, maxY, out t0, out t1))
                return true;
            if (!TryClipSegmentToAabb(prevX, prevY, dx, dy,
                minX - radius, minY - radius, maxX + radius, maxY + radius, out t0, out t1))
                return false;
            float tm = 0.5f * (t0 + t1);
            if (DistancePointToAabbSqr(prevX + dx * tm, prevY + dy * tm, minX, minY, maxX, maxY) <= maxDistSqr)
                return true;
            if (DistancePointToAabbSqr(prevX + dx * t0, prevY + dy * t0, minX, minY, maxX, maxY) <= maxDistSqr)
                return true;
            return DistancePointToAabbSqr(prevX + dx * t1, prevY + dy * t1, minX, minY, maxX, maxY) <= maxDistSqr;
        }

        public static bool ComputeDoorOpenFlipped(bool northSouth,
            float doorCenterX, float doorCenterY, float approachX, float approachY)
        {
            float normalX = doorCenterX - approachX;
            float normalY = doorCenterY - approachY;
            return northSouth ? (normalY < 0f) : (normalX < 0f);
        }

        public static bool DetachFromRoomHierarchy(Transform target, Transform roomHierarchyParent)
        {
            if (target == null || roomHierarchyParent == null) return false;
            Transform current = target;
            while (current.parent != null)
            {
                if (current.parent == roomHierarchyParent)
                {
                    current.parent = null;
                    return true;
                }
                current = current.parent;
            }
            return false;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private struct RemoteNormalDoorTrack
        {
            public bool hasPos;
            public int floor;
            public Vector2 pos;
            public RoomHandler room;
        }

        private static readonly FieldInfo DoorClosesAfterEveryOpenField =
            AccessTools.Field(typeof(DungeonDoorController), "doorClosesAfterEveryOpen");
        private static readonly FieldInfo DoorIsDestroyedField =
            AccessTools.Field(typeof(DungeonDoorController), "m_isDestroyed");

        private readonly RemoteNormalDoorTrack[] remoteNormalDoorTracks = new RemoteNormalDoorTrack[8];

        private void ClearRemoteNormalDoorState()
        {
            Array.Clear(remoteNormalDoorTracks, 0, remoteNormalDoorTracks.Length);
        }

        private static bool ReadDoorBoolField(FieldInfo field, DungeonDoorController door)
        {
            if (field == null || door == null) return false;
            object value = field.GetValue(door);
            return value is bool && (bool)value;
        }

        private void TickRemoteNormalDoors()
        {
            if (IsClient || !hosting || !sessionStarted || !EnvironmentSceneReady()) return;
            GameManager gm = GameManager.Instance;
            if (gm == null || gm.Dungeon == null || gm.Dungeon.data == null) return;
            int expectedFloor = hostFloorCounter;
            uint activeSlotMask = 0u;
            foreach (KeyValuePair<int, Peer> pair in remotePlayers)
            {
                int slot = pair.Key;
                if (slot < 0 || slot >= remoteNormalDoorTracks.Length) continue;
                Peer peer = pair.Value;
                if (peer == null) continue;
                PlayerVitals vitals;
                bool living = playerVitals.TryGetValue(slot, out vitals)
                    && (vitals.flags & 1) == 0
                    && (vitals.health > 0f || vitals.armor > 0f)
                    && !IsCoopDown(slot);
                if (!living || !peer.hasPos || peer.floor != expectedFloor
                    || Time.unscaledTime - peer.lastPacketTime > 1.5f)
                    continue;
                Vector2 currPos;
                SpeculativeRigidbody targetBody;
                if (remoteTargetBodies.TryGetValue(slot, out targetBody) && targetBody != null)
                    currPos = targetBody.UnitCenter;
                else
                    currPos = (Vector2)peer.netPos;
                if (!IsFinite(currPos.x) || !IsFinite(currPos.y)) continue;

                activeSlotMask |= 1u << slot;
                RemoteNormalDoorTrack prev = remoteNormalDoorTracks[slot];
                bool hasContinuousPrev = prev.hasPos && prev.floor == expectedFloor;
                RoomHandler currentRoom = ResolveRemoteRoom(peer);
                if (currentRoom == null) currentRoom = ((Vector3)currPos).GetAbsoluteRoom();
                RoomHandler previousRoom = hasContinuousPrev ? prev.room : null;

                if (currentRoom != null)
                    CheckRoomOrdinaryDoorsForRemote(currentRoom, hasContinuousPrev, prev.pos, currPos);
                if (previousRoom != null && previousRoom != currentRoom)
                    CheckRoomOrdinaryDoorsForRemote(previousRoom, hasContinuousPrev, prev.pos, currPos);

                remoteNormalDoorTracks[slot] = new RemoteNormalDoorTrack
                {
                    hasPos = true,
                    floor = expectedFloor,
                    pos = currPos,
                    room = currentRoom != null ? currentRoom : previousRoom
                };
            }
            for (int i = 0; i < remoteNormalDoorTracks.Length; i++)
            {
                if ((activeSlotMask & (1u << i)) == 0u && remoteNormalDoorTracks[i].hasPos)
                    remoteNormalDoorTracks[i] = default(RemoteNormalDoorTrack);
            }
        }

        private void CheckRoomOrdinaryDoorsForRemote(RoomHandler room, bool hasContinuousPrev,
            Vector2 prevPos, Vector2 currPos)
        {
            if (room == null || room.connectedDoors == null) return;
            for (int i = 0; i < room.connectedDoors.Count; i++)
            {
                DungeonDoorController door = room.connectedDoors[i];
                if (door == null) continue;
                TryOpenSingleOrdinaryDoorForRemote(door, hasContinuousPrev, prevPos, currPos);
                if (door.subsidiaryDoor != null && door.subsidiaryDoor != door)
                    TryOpenSingleOrdinaryDoorForRemote(door.subsidiaryDoor, hasContinuousPrev, prevPos, currPos);
                if (door.parentDoor != null && door.parentDoor != door)
                    TryOpenSingleOrdinaryDoorForRemote(door.parentDoor, hasContinuousPrev, prevPos, currPos);
            }
        }

        private void TryOpenSingleOrdinaryDoorForRemote(DungeonDoorController door,
            bool hasContinuousPrev, Vector2 prevPos, Vector2 currPos)
        {
            if (door == null || door.IsOpen || door.IsSealed || door.isLocked || door.OneWayDoor) return;
            if (door.doorModules == null || door.doorModules.Length == 0) return;
            float minX = float.MaxValue, minY = float.MaxValue;
            float maxX = float.MinValue, maxY = float.MinValue;
            bool hasBlockingModule = false;
            for (int i = 0; i < door.doorModules.Length; i++)
            {
                DungeonDoorController.DoorModule module = door.doorModules[i];
                if (module == null || module.rigidbody == null || module.sprite == null || module.animator == null)
                    return;
                SpeculativeRigidbody body = module.rigidbody;
                Vector2 bl = body.UnitBottomLeft;
                Vector2 tr = body.UnitTopRight;
                if (!IsFinite(bl.x) || !IsFinite(bl.y) || !IsFinite(tr.x) || !IsFinite(tr.y)) return;
                if (bl.x < minX) minX = bl.x;
                if (bl.y < minY) minY = bl.y;
                if (tr.x > maxX) maxX = tr.x;
                if (tr.y > maxY) maxY = tr.y;
                if (body.enabled) hasBlockingModule = true;
            }
            if (!hasBlockingModule || minX > maxX || minY > maxY) return;

            DungeonDoorController sub = door.subsidiaryDoor;
            DungeonDoorController parent = door.parentDoor;
            RuntimeExitDefinition exitDefinition = door.exitDefinition;
            if (exitDefinition == null && parent != null)
                exitDefinition = parent.exitDefinition;
            RoomHandler upstreamRoom = exitDefinition == null ? door.upstreamRoom : exitDefinition.upstreamRoom;
            RoomHandler downstreamRoom = exitDefinition == null ? door.downstreamRoom : exitDefinition.downstreamRoom;
            if (upstreamRoom == null && door.upstreamRoom != null) upstreamRoom = door.upstreamRoom;
            if (downstreamRoom == null && door.downstreamRoom != null) downstreamRoom = door.downstreamRoom;
            if (upstreamRoom == null && parent != null) upstreamRoom = parent.upstreamRoom;
            if (downstreamRoom == null && parent != null) downstreamRoom = parent.downstreamRoom;
            NormalDoorRemoteCrossingCore.DoorEligibilityInput input =
                new NormalDoorRemoteCrossingCore.DoorEligibilityInput
                {
                    IsHost = !IsClient && hosting,
                    SessionStarted = sessionStarted,
                    RemotePlayerLiving = true,
                    RemotePlayerDowned = false,
                    DoorIsOpen = door.IsOpen,
                    DoorIsSealed = door.IsSealed,
                    DoorIsLocked = door.isLocked,
                    DoorOneWay = door.OneWayDoor,
                    DoorClosesAfterEveryOpen = ReadDoorBoolField(DoorClosesAfterEveryOpenField, door),
                    DoorIsDestroyed = ReadDoorBoolField(DoorIsDestroyedField, door),
                    IsOrdinaryDoorMode = door.Mode == DungeonDoorController.DungeonDoorMode.COMPLEX
                        || door.Mode == DungeonDoorController.DungeonDoorMode.SINGLE_DOOR,
                    HasBlockingModuleCollider = hasBlockingModule,
                    SubsidiaryBlockerSealed = door.subsidiaryBlocker != null && door.subsidiaryBlocker.isSealed,
                    SubsidiaryDoorBlocked = sub != null && (sub.IsSealed || sub.isLocked || sub.OneWayDoor
                        || (sub.subsidiaryBlocker != null && sub.subsidiaryBlocker.isSealed)),
                    ParentDoorBlocked = parent != null && (parent.IsSealed || parent.isLocked || parent.OneWayDoor
                        || (parent.subsidiaryBlocker != null && parent.subsidiaryBlocker.isSealed)),
                    UpstreamRoomSealed = upstreamRoom != null && upstreamRoom.IsSealed,
                    DownstreamRoomSealed = downstreamRoom != null && downstreamRoom.IsSealed,
                    UpstreamSecretRoom = upstreamRoom != null && upstreamRoom.IsSecretRoom,
                    DownstreamSecretRoom = downstreamRoom != null && downstreamRoom.IsSecretRoom,
                    UpstreamBossAssemblyHolding = upstreamRoom != null && BossAssemblyHolding(upstreamRoom),
                    DownstreamBossAssemblyHolding = downstreamRoom != null && BossAssemblyHolding(downstreamRoom)
                };
            if (!NormalDoorRemoteCrossingCore.ShouldOpenForRemoteMovement(input,
                hasContinuousPrev, prevPos.x, prevPos.y, currPos.x, currPos.y,
                minX, minY, maxX, maxY))
                return;

            Vector2 approach = hasContinuousPrev ? prevPos : currPos;
            bool flipped = NormalDoorRemoteCrossingCore.ComputeDoorOpenFlipped(
                door.northSouth, 0.5f * (minX + maxX), 0.5f * (minY + maxY), approach.x, approach.y);
            door.Open(flipped);
        }

        static partial void DetachKickableFromRoomHierarchy(KickableBinding binding)
        {
            if (binding == null || binding.item == null || binding.item.transform == null) return;
            Transform target = binding.item.transform;
            if (target.parent == null) return;
            if (binding.placementRoom != null
                && NormalDoorRemoteCrossingCore.DetachFromRoomHierarchy(target, binding.placementRoom.hierarchyParent))
                return;
            RoomHandler preMoveRoom = target.position.GetAbsoluteRoom();
            if (preMoveRoom != null && preMoveRoom != binding.placementRoom
                && NormalDoorRemoteCrossingCore.DetachFromRoomHierarchy(target, preMoveRoom.hierarchyParent))
                return;
            if (binding.placementRoom == null)
            {
                RoomHandler initialRoom = binding.initialPosition.GetAbsoluteRoom();
                if (initialRoom != null)
                    NormalDoorRemoteCrossingCore.DetachFromRoomHierarchy(target, initialRoom.hierarchyParent);
            }
        }
    }
}
