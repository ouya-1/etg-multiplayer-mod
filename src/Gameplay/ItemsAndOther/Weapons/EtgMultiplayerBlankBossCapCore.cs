using System;
using System.Collections.Generic;
using System.Globalization;

namespace EtgMultiplayer
{
    public static class BlankBossCapPolicy
    {
        public static int GetPerPlayerBossBlankCap(RunDifficultyRules rules, int frozenPlayerCount)
        {
            if (frozenPlayerCount <= 1) return 0;
            DifficultyPresetId preset = rules.ClassifyPreset();
            if (preset != DifficultyPresetId.Hard && preset != DifficultyPresetId.Hell) return 0;
            return frozenPlayerCount == 2 ? 2 : 1;
        }

        public static bool IsExemptContext(int tilesetId, bool isBossRush, bool isPastOrDuel,
            bool isTutorial, bool isPunchout, bool isRoomCleared)
        {
            return !DifficultyBossRegistry.IsAllowedCombatTileset(tilesetId)
                || isBossRush || isPastOrDuel || isTutorial || isPunchout || isRoomCleared;
        }

        // Pass only confirmed bosses. Named keys are scoped by the state's run and floor.
        public static string ResolveEncounterGroupKey(string enemyGuid, bool isKillPillars,
            int floorGeneration, int roomId)
        {
            if (isKillPillars) return "kill_pillars";
            if (string.IsNullOrEmpty(enemyGuid)) return null;
            switch (enemyGuid)
            {
                case "ea40fcc863d34b0088f490f4e57f8913":
                case "c00390483f394a849c36143eb878998f": return "twins";
                case "465da2bb086a4a88a803f79fe3a27677":
                case "05b8afe0b6cc4fffa9dc6036fa24c8ec": return "dragun";
                case "cd88c3ce60c442e9aa5b3904d31652bc":
                case "68a238ed6a82467ea85474c595c49c6e":
                case "7c5d5f09911e49b78ae644d2b50ff3bf": return "lich";
                case "6868795625bd46f3ae3e4377adce288b":
                case "4d164ba3f62648809a4a82c90fc22cae": return "rat";
                default:
                    return string.Format(CultureInfo.InvariantCulture, "{0}:{1}:{2}",
                        floorGeneration, roomId, enemyGuid);
            }
        }
    }

    // One instance per run/floor. End only on completion of the logical fight, not a phase change.
    public sealed class BlankBossEncounterState
    {
        private readonly Dictionary<Guid, int> used = new Dictionary<Guid, int>();
        private int lastEncounterId;
        private string activeGroup;

        public Guid RunId { get; private set; }
        public int FloorGeneration { get; private set; }
        public int ActiveEncounterId { get; private set; }
        public int PerPlayerCap { get; private set; }

        public BlankBossEncounterState(Guid runId, int floorGeneration)
        {
            if (runId == Guid.Empty) throw new ArgumentException("Missing run id", "runId");
            if (floorGeneration < 0) throw new ArgumentOutOfRangeException("floorGeneration");
            RunId = runId;
            FloorGeneration = floorGeneration;
        }

        public int BeginOrContinueEncounter(string groupKey, int perPlayerCap)
        {
            if (string.IsNullOrEmpty(groupKey)) return 0;
            if (activeGroup == groupKey) return ActiveEncounterId;
            if (perPlayerCap <= 0)
            {
                EndEncounter();
                return 0;
            }
            if (perPlayerCap > 2) throw new ArgumentOutOfRangeException("perPlayerCap");
            Start(groupKey, checked(lastEncounterId + 1), perPlayerCap);
            return ActiveEncounterId;
        }

        private void Start(string groupKey, int encounterId, int cap)
        {
            used.Clear();
            activeGroup = groupKey;
            ActiveEncounterId = lastEncounterId = encounterId;
            PerPlayerCap = cap;
        }

        public void EndEncounter()
        {
            used.Clear();
            activeGroup = null;
            ActiveEncounterId = PerPlayerCap = 0;
        }

        public int GetPlayerUsedCount(Guid playerId)
        {
            int count;
            return used.TryGetValue(playerId, out count) ? count : 0;
        }

        public int GetRemainingForPlayer(Guid playerId)
        {
            return PerPlayerCap - GetPlayerUsedCount(playerId);
        }

        // One call per distinct successful action. Use the cumulative overload for replayable reports.
        public bool RecordPlayerUse(Guid playerId, int encounterId)
        {
            return RecordPlayerUse(playerId, encounterId, GetPlayerUsedCount(playerId) + 1);
        }

        public bool RecordPlayerUse(Guid playerId, int encounterId, int cumulativeUsedCount)
        {
            if (playerId == Guid.Empty || encounterId <= 0 || encounterId != ActiveEncounterId
                || cumulativeUsedCount > PerPlayerCap || cumulativeUsedCount <= GetPlayerUsedCount(playerId))
                return false;
            used[playerId] = cumulativeUsedCount;
            return true;
        }

        public bool CanLocalPlayerUseManualBlank(Guid localPlayerId, bool isPassiveOrExempt,
            out int remainingBeforeUse)
        {
            remainingBeforeUse = GetRemainingForPlayer(localPlayerId);
            return isPassiveOrExempt || ActiveEncounterId == 0
                || (localPlayerId != Guid.Empty && remainingBeforeUse > 0);
        }

        // Only successfully executed, metered inputs. Elder Blank and passives are unmarked.
        public bool ConsumeLocalManualBlank(Guid localPlayerId)
        {
            return RecordPlayerUse(localPlayerId, ActiveEncounterId);
        }

        public static string FormatHudCapLabel(int remaining, int cap, bool chinese)
        {
            return string.Format(CultureInfo.InvariantCulture, chinese ? "Boss \u666e\u901a\u7a7a\u54cd {0}/{1}" : "Boss: Normal Blanks {0}/{1}",
                remaining, cap);
        }

        // Guid.Empty broadcasts begin/end. End carries the retired id to disambiguate delayed packets.
        public BlankBossCapPacket CreatePacket(Guid playerId)
        {
            return new BlankBossCapPacket
            {
                Active = ActiveEncounterId != 0, IsSnapshot = playerId != Guid.Empty,
                RunId = RunId, FloorGeneration = FloorGeneration, EncounterId = lastEncounterId,
                PerPlayerCap = PerPlayerCap, PlayerId = playerId, UsedCount = GetPlayerUsedCount(playerId)
            };
        }

        public bool ApplyHostSnapshot(BlankBossCapPacket packet, Guid localPlayerId)
        {
            if (!BlankBossCapWire.IsValid(packet) || packet.RunId != RunId
                || packet.FloorGeneration != FloorGeneration || packet.EncounterId < lastEncounterId
                || (packet.IsSnapshot && packet.PlayerId != localPlayerId)) return false;
            if (!packet.Active)
            {
                EndEncounter();
                lastEncounterId = packet.EncounterId;
                return true;
            }
            if (packet.EncounterId > lastEncounterId)
                Start(null, packet.EncounterId, packet.PerPlayerCap);
            else if (ActiveEncounterId == 0 || PerPlayerCap != packet.PerPlayerCap)
                return false; // A stale begin cannot reopen a completed encounter.
            if (packet.IsSnapshot)
                RecordPlayerUse(localPlayerId, packet.EncounterId, packet.UsedCount);
            return true;
        }
    }

    public struct BlankBossCapPacket
    {
        public bool Active;
        public bool IsSnapshot;
        public int PerPlayerCap;
        public Guid RunId;
        public int FloorGeneration;
        public int EncounterId;
        public Guid PlayerId;
        public int UsedCount;
    }

    public static class BlankBossCapWire
    {
        public const int WireByteLength = 52;
        public const byte Version = 1;
        private const byte ActiveFlag = 1, SnapshotFlag = 2;

        internal static bool IsValid(BlankBossCapPacket p)
        {
            if (p.RunId == Guid.Empty || p.FloorGeneration < 0 || p.EncounterId < 0
                || p.IsSnapshot != (p.PlayerId != Guid.Empty) || (!p.IsSnapshot && p.UsedCount != 0))
                return false;
            if (!p.Active) return p.PerPlayerCap == 0 && p.UsedCount == 0;
            return p.EncounterId > 0 && (p.PerPlayerCap == 1 || p.PerPlayerCap == 2)
                && p.UsedCount >= 0 && p.UsedCount <= p.PerPlayerCap;
        }

        public static byte[] Encode(BlankBossCapPacket packet)
        {
            return Encode(packet, 0);
        }

        internal static byte[] Encode(BlankBossCapPacket packet, int offset)
        {
            if (!IsValid(packet)) throw new ArgumentException("Invalid boss blank packet", "packet");
            byte[] data = new byte[offset + WireByteLength];
            data[offset] = (byte)'B';
            data[offset + 1] = (byte)'B';
            data[offset + 2] = (byte)'C';
            data[offset + 3] = (byte)'1';
            data[offset + 4] = Version;
            if (packet.Active) data[offset + 5] |= ActiveFlag;
            if (packet.IsSnapshot) data[offset + 5] |= SnapshotFlag;
            data[offset + 6] = (byte)packet.PerPlayerCap;
            packet.RunId.ToByteArray().CopyTo(data, offset + 8);
            WriteInt32(data, offset + 24, packet.FloorGeneration);
            WriteInt32(data, offset + 28, packet.EncounterId);
            packet.PlayerId.ToByteArray().CopyTo(data, offset + 32);
            WriteInt32(data, offset + 48, packet.UsedCount);
            return data;
        }

        public static bool TryDecode(byte[] data, out BlankBossCapPacket packet)
        {
            return TryDecode(data, 0, data == null ? 0 : data.Length, out packet);
        }

        internal static bool TryDecode(byte[] data, int offset, int length, out BlankBossCapPacket packet)
        {
            packet = new BlankBossCapPacket();
            if (data == null || length != WireByteLength || offset < 0 || offset > data.Length - length
                || data[offset] != 'B' || data[offset + 1] != 'B' || data[offset + 2] != 'C' || data[offset + 3] != '1'
                || data[offset + 4] != Version || (data[offset + 5] & ~(ActiveFlag | SnapshotFlag)) != 0
                || data[offset + 7] != 0)
                return false;
            BlankBossCapPacket value = new BlankBossCapPacket
            {
                Active = (data[offset + 5] & ActiveFlag) != 0,
                IsSnapshot = (data[offset + 5] & SnapshotFlag) != 0,
                PerPlayerCap = data[offset + 6], RunId = ReadGuid(data, offset + 8),
                FloorGeneration = ReadInt32(data, offset + 24), EncounterId = ReadInt32(data, offset + 28),
                PlayerId = ReadGuid(data, offset + 32), UsedCount = ReadInt32(data, offset + 48)
            };
            if (!IsValid(value)) return false;
            packet = value;
            return true;
        }

        private static Guid ReadGuid(byte[] data, int offset)
        {
            return new Guid(ReadInt32(data, offset),
                unchecked((short)(data[offset + 4] | data[offset + 5] << 8)),
                unchecked((short)(data[offset + 6] | data[offset + 7] << 8)),
                data[offset + 8], data[offset + 9], data[offset + 10], data[offset + 11],
                data[offset + 12], data[offset + 13], data[offset + 14], data[offset + 15]);
        }

        private static void WriteInt32(byte[] data, int offset, int value)
        {
            for (int i = 0; i < 4; i++) data[offset + i] = (byte)((value >> (8 * i)) & 255);
        }

        private static int ReadInt32(byte[] data, int offset)
        {
            return data[offset] | (data[offset + 1] << 8) | (data[offset + 2] << 16) | (data[offset + 3] << 24);
        }
    }
}
