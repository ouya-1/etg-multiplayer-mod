using System;
using System.Collections;
using System.Collections.Generic;
using Dungeonator;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class ChallengeRoomSnapshotPublisher
    {
        internal static void Broadcast<T>(IEtgWorldPacketRoute world, Dictionary<int, T>.ValueCollection groups,
            Func<T, ChallengeRoomWire.GroupRecord> capture, ChallengeSnapshotClockCore clock, Func<int> readMode)
        {
            List<ChallengeRoomWire.GroupRecord> records = new List<ChallengeRoomWire.GroupRecord>();
            foreach (T group in groups)
            {
                ChallengeRoomWire.GroupRecord record = capture(group);
                if (record != null) records.Add(record);
            }
            world.BroadcastWorldPacket(ChallengeRoomWire.WriteSnapshot(clock.NextSnapshot(), (byte)readMode(), records));
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private readonly ChallengeRoomEventSequenceCore challengeRoomEventSequence = new ChallengeRoomEventSequenceCore();
        private readonly Dictionary<int, uint> challengeWaveSequences = new Dictionary<int, uint>();

        // Cache the two stateless projections; snapshots do not allocate callbacks or box the group enumerator.
        private static readonly Func<ChallengeRoomGroup, ChallengeRoomWire.GroupRecord> captureChallengeGroup = CaptureChallengeGroup;
        private static readonly Func<int> readChallengeMode = CaptureRecoveryChallengeMode;

        private void BroadcastRoomChallengeSnapshot()
        {
            ChallengeRoomSnapshotPublisher.Broadcast(this, challengeRoomGroups.Values, captureChallengeGroup,
                challengeClock, readChallengeMode);
        }

        private static ChallengeRoomWire.GroupRecord CaptureChallengeGroup(ChallengeRoomGroup group)
        {
            if (group.ForceStopped) return null;
            ushort[] modifiers = new ushort[group.Bindings.Count];
            for (int index = 0; index < modifiers.Length; index++) modifiers[index] = group.Bindings[index].CatalogId;
            ChallengeRoomWire.Vector2Record[] boxes = new ChallengeRoomWire.Vector2Record[group.ZonePositions.Length];
            for (int index = 0; index < boxes.Length; index++)
                boxes[index] = new ChallengeRoomWire.Vector2Record(group.ZonePositions[index].x, group.ZonePositions[index].y);
            return new ChallengeRoomWire.GroupRecord
            {
                Room = NetworkRoomKey(group.Room.area.basePosition), Generation = group.Generation,
                Mode = (byte)group.Manager.ChallengeMode, Modifiers = modifiers,
                ZoneProgress = group.ZoneProgress, ZonePositions = boxes, ZoneOccupied = group.ZoneOccupied
            };
        }

        private void HandleRoomChallengePacket(byte[] packet)
        {
            if (packet[5] == ChallengePlaceableWire.Kind)
            {
                HandleRoomChallengePlaceables(packet);
                return;
            }
            if (packet[5] == ChallengeRoomWire.StoneWave)
            {
                int room = BitConverter.ToInt32(packet, 8);
                ChallengeRoomGroup group;
                uint previous;
                uint sequence = BitConverter.ToUInt32(packet, 16);
                if (!challengeRoomGroups.TryGetValue(room, out group)
                    || group.Generation != BitConverter.ToUInt32(packet, 12)
                    || (challengeWaveSequences.TryGetValue(room, out previous) && sequence <= previous)) return;
                ushort catalogId = BitConverter.ToUInt16(packet, 6);
                ChallengeBinding binding = group.Bindings.Find(entry => entry.CatalogId == catalogId
                    && entry.Modifier is FloorShockwaveChallengeModifier);
                if (binding == null) return;
                challengeWaveSequences[room] = sequence;
                Vector2 point = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
                group.Manager.StartCoroutine((IEnumerator)AccessTools.Method(typeof(FloorShockwaveChallengeModifier),
                    "LaunchWave").Invoke(binding.Modifier, new object[] { point }));
                return;
            }
            if (packet[5] != ChallengeRoomWire.Snapshot || !CanCreateEnemyDummies()) return;
            uint snapshot = BitConverter.ToUInt32(packet, 8);
            if (challengeClock.IsStaleSnapshot(snapshot) || !hasLockedFloorDifficulty
                || !DifficultyModesPolicy.ShouldAcceptChallengeSnapshot(activeFloorDifficultyRules.ChallengeMode, packet[7])) return;
            if (packet[7] == (byte)ChallengeModeType.None) challengeClock.AcceptSnapshot(snapshot);
            if (CaptureRecoveryChallengeMode() != packet[7])
            {
                ChallengeManager.ChallengeModeType = (ChallengeModeType)packet[7];
                return;
            }
            ChallengeManager root = packet[7] == (byte)ChallengeModeType.None ? null : ChallengeManager.Instance;
            if (root == null)
            {
                if (packet[7] == 0) ClearNetworkChallengeRooms();
                return;
            }
            List<ChallengeModifier> catalog = RoomChallengeCatalog(root);
            List<ChallengeRoomWire.GroupRecord> records = ChallengeRoomWire.ReadSnapshot(packet);
            Dictionary<int, RoomHandler> rooms = new Dictionary<int, RoomHandler>();
            foreach (ChallengeRoomWire.GroupRecord record in records)
            {
                RoomHandler room = GameManager.Instance.Dungeon.data.rooms.Find(
                    candidate => NetworkRoomKey(candidate.area.basePosition) == record.Room);
                if (room == null || record.Mode != (byte)root.ChallengeMode) return;
                foreach (ushort modifier in record.Modifiers) if (modifier >= catalog.Count) return;
                rooms.Add(record.Room, room);
            }
            challengeClock.AcceptSnapshot(snapshot);
            foreach (ChallengeRoomGroup group in new List<ChallengeRoomGroup>(challengeRoomGroups.Values))
            {
                ChallengeRoomWire.GroupRecord record = records.Find(entry => entry.Room == NetworkRoomKey(group.Room.area.basePosition));
                if (record == null || record.Generation != group.Generation) StopRoomChallengeGroup(group, false);
            }
            foreach (ChallengeRoomWire.GroupRecord record in records)
            {
                ChallengeRoomGroup group;
                if (!challengeRoomGroups.TryGetValue(record.Room, out group))
                {
                    group = CreateRoomChallengeGroup(rooms[record.Room], root, record.Generation);
                    foreach (ushort modifier in record.Modifiers)
                    {
                        ChallengeModifier instance = UnityEngine.Object.Instantiate(catalog[modifier].gameObject)
                            .GetComponent<ChallengeModifier>();
                        BindRoomChallenge(group, instance, catalog[modifier]);
                        group.Manager.ActiveChallenges.Add(instance);
                        if (instance is ZoneControlChallengeModifier) StartBoundRoomChallenge(group.Bindings[group.Bindings.Count - 1]);
                    }
                }
                ApplyRoomChallengeConsumerState(group, record);
            }
        }

        private void HandleClientRoomChallengePacket(byte[] packet, Peer connection)
        {
            Peer player;
            if (!remotePlayers.TryGetValue(connection.assignedSlot, out player)) return;
            RoomHandler room = ResolveRemoteRoom(player);
            if (room == null || NetworkRoomKey(room.area.basePosition) != BitConverter.ToInt32(packet, 8)) return;
            if (packet[5] == ChallengeRoomWire.OwnerProfile)
            {
                AcceptNpcGunslingTarget(BitConverter.ToInt32(packet, 28));
                challengeOwnerProfiles[connection.assignedSlot] = new ChallengeParticipant
                {
                    ReportedGunCount = BitConverter.ToUInt16(packet, 6),
                    ReportedEntryAge = BitConverter.ToSingle(packet, 20), ReportedAt = Time.realtimeSinceStartup
                };
                return;
            }
            if (packet[5] != ChallengeRoomWire.Overheat && packet[5] != ChallengeRoomWire.BlobImpact) return;
            ChallengeRoomGroup group;
            uint previous;
            uint sequence = BitConverter.ToUInt32(packet, 16);
            if (!challengeRoomGroups.TryGetValue(NetworkRoomKey(room.area.basePosition), out group)
                || group.ForceStopped || group.Generation != BitConverter.ToUInt32(packet, 12)
                || (group.OwnerEvents.TryGetValue(connection.assignedSlot, out previous) && sequence <= previous)) return;
            ushort modifier = BitConverter.ToUInt16(packet, 6);
            ChallengeBinding binding = group.Bindings.Find(entry => entry.CatalogId == modifier);
            Vector2 point = new Vector2(BitConverter.ToSingle(packet, 20), BitConverter.ToSingle(packet, 24));
            if (binding == null || point.GetAbsoluteRoom() != room
                || (packet[5] == ChallengeRoomWire.Overheat && !(binding.Modifier is GunOverheatChallengeModifier))
                || (packet[5] == ChallengeRoomWire.BlobImpact && !(binding.Modifier is BlobulinAmmoChallengeModifier))) return;
            group.OwnerEvents[connection.assignedSlot] = sequence;
            ApplyOwnerRoomChallengeEvent(binding, packet[5], point);
        }

        private void SendOwnerRoomChallengeEvent(ChallengeModifier modifier, PlayerController owner, byte kind, Vector2 point)
        {
            ChallengeBinding binding = challengeModifierBindings[modifier];
            if (!binding.Group.LocalActive || Array.IndexOf(binding.Subscribers, owner) < 0) return;
            if (!IsClient)
            {
                ApplyOwnerRoomChallengeEvent(binding, kind, point);
                return;
            }
            SendWorldPacket(ChallengeRoomWire.WriteEvent(kind, NetworkRoomKey(binding.Group.Room.area.basePosition),
                binding.Group.Generation, challengeClock.NextOwnerEvent(), binding.CatalogId, point.x, point.y), manualPeer);
        }

        private void ApplyOwnerRoomChallengeEvent(ChallengeBinding binding, byte kind, Vector2 point)
        {
            if (kind == ChallengeRoomWire.Overheat)
            {
                GunOverheatChallengeModifier modifier = (GunOverheatChallengeModifier)binding.Modifier;
                DeadlyDeadlyGoopManager.GetGoopManagerForGoopType(modifier.Goop).TimedAddGoopCircle(point, modifier.Radius);
                return;
            }
            BlobulinAmmoChallengeModifier blob = (BlobulinAmmoChallengeModifier)binding.Modifier;
            foreach (ChallengeParticipant participant in binding.Group.Participants)
                if (Vector2.Distance(participant.Position, point) < blob.SafeRadius) return;
            IntVector2 cell = point.ToIntVector2();
            if (GameManager.Instance.Dungeon.data.isFaceWallHigher(cell.x, cell.y)) cell += new IntVector2(0, -2);
            else if (GameManager.Instance.Dungeon.data.isFaceWallLower(cell.x, cell.y)) cell += new IntVector2(0, -1);
            Func<IntVector2, bool> valid = candidate =>
            {
                if (!GameManager.Instance.Dungeon.data.CheckInBoundsAndValid(candidate)) return false;
                CellData data = GameManager.Instance.Dungeon.data[candidate];
                return data != null && data.parentRoom == binding.Group.Room && data.type == CellType.FLOOR
                    && data.IsPassable && !data.isExitCell
                    && binding.Group.Room.HasActiveEnemies(RoomHandler.ActiveEnemyType.RoomClear);
            };
            bool found = valid(cell);
            for (int horizontal = -1; !found && horizontal < 2; horizontal++)
                for (int vertical = -1; !found && vertical < 2; vertical++)
                {
                    IntVector2 candidate = cell + new IntVector2(horizontal, vertical);
                    if (valid(candidate)) { cell = candidate; found = true; }
                }
            if (!found)
            {
                IntVector2? nearest = binding.Group.Room.GetNearestAvailableCell(point, IntVector2.One, CellTypes.FLOOR);
                if (nearest.HasValue && valid(nearest.Value)) { cell = nearest.Value; found = true; }
            }
            if (found && binding.BlobCooldown <= 0f)
            {
                binding.BlobCooldown = blob.CooldownBetweenSpawns;
                AIActor.Spawn(EnemyDatabase.GetOrLoadByGuid(blob.SpawnTargetGuid), cell, binding.Group.Room, true);
            }
        }

        public static void RoomChallengeStoneWavePostfix(FloorShockwaveChallengeModifier __instance, Vector2 startPoint)
        {
            ChallengeRoomGroup group = ChallengeGroupFor(__instance);
            if (group == null || Instance.IsClient) return;
            ChallengeBinding binding = Instance.challengeModifierBindings[__instance];
            Instance.BroadcastWorldPacket(ChallengeRoomWire.WriteEvent(ChallengeRoomWire.StoneWave,
                NetworkRoomKey(group.Room.area.basePosition), group.Generation, Instance.challengeRoomEventSequence.NextStoneWave(),
                binding.CatalogId, startPoint.x, startPoint.y));
        }

        public static bool RoomChallengeOverheatReloadPrefix(GunOverheatChallengeModifier __instance,
            PlayerController player, Gun playerGun)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            if (playerGun.ClipShotsRemaining == 0)
                Instance.SendOwnerRoomChallengeEvent(__instance, player, ChallengeRoomWire.Overheat, player.CenterPosition);
            return false;
        }

        public static bool RoomChallengeForceGoopPrefix(GunOverheatChallengeModifier __instance, PlayerController player)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            Instance.SendOwnerRoomChallengeEvent(__instance, player, ChallengeRoomWire.Overheat, player.CenterPosition);
            return false;
        }

        public static bool RoomChallengeBlobImpactPrefix(BlobulinAmmoChallengeModifier __instance, Projectile obj)
        {
            if (ChallengeGroupFor(__instance) == null) return true;
            if (obj != null && !obj.HasImpactedEnemy && !obj.HasDiedInAir && obj.Owner is PlayerController)
                Instance.SendOwnerRoomChallengeEvent(__instance, (PlayerController)obj.Owner,
                    ChallengeRoomWire.BlobImpact, obj.specRigidbody.UnitCenter);
            return false;
        }

        public static bool RoomChallengeBlobUpdatePrefix(BlobulinAmmoChallengeModifier __instance)
        {
            return ChallengeGroupFor(__instance) == null;
        }
    }
}
