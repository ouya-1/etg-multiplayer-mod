using System;

namespace EtgMultiplayer
{
    // No Unity or transport dependency: both entry points use the same gate.
    public static class FoyerLobbyRules
    {
        public static int Count(byte members)
        {
            int count = 0;
            for (int i = 0; i < 4; i++)
                if ((members & (1 << i)) != 0) count++;
            return count;
        }

        // 设计 §5.1/§5.2：房间规则由房主编辑、作为权威共享状态随快照下发。
        // 首版只有一条可编辑规则：同角色策略（默认允许，与首版原有行为一致）。
        public const byte RuleSameCharacter = 0x01;
        public const byte RuleFriendlyGoopDamage = 0x02;
        public const byte KnownRulesMask = RuleSameCharacter | RuleFriendlyGoopDamage;
        public const byte DefaultRules = RuleSameCharacter | RuleFriendlyGoopDamage;

        public static bool SameCharacterAllowed(byte rules)
        {
            return (rules & RuleSameCharacter) != 0;
        }

        public static byte ToggleSameCharacter(byte rules)
        {
            return (byte)(rules ^ RuleSameCharacter);
        }

        public static bool FriendlyGoopDamageAllowed(byte rules)
        {
            return (rules & RuleFriendlyGoopDamage) != 0;
        }

        public static byte ToggleFriendlyGoopDamage(byte rules)
        {
            return (byte)(rules ^ RuleFriendlyGoopDamage);
        }

        public static bool RulesValid(byte rules)
        {
            return (rules & ~KnownRulesMask) == 0;
        }

        // 同角色策略的权威判据：`characterOfSlot[slot]` 是"角色 ID + 1"（0 = 未知/空位）。
        // 返回与**更低席位**重复的席位掩码——席位序是稳定权威，低席位保留自己的选择。
        // 纯函数：房主用它决定清谁的准备，不在这里改任何状态。
        public static byte CharacterConflictMask(byte members, byte[] characterOfSlot)
        {
            if (characterOfSlot == null) return 0;
            byte conflicts = 0;
            int slots = characterOfSlot.Length < 4 ? characterOfSlot.Length : 4;
            for (int slot = 0; slot < slots; slot++)
            {
                if ((members & (1 << slot)) == 0 || characterOfSlot[slot] == 0) continue;
                for (int other = 0; other < slot; other++)
                {
                    if ((members & (1 << other)) == 0) continue;
                    if (characterOfSlot[other] != characterOfSlot[slot]) continue;
                    conflicts |= (byte)(1 << slot);
                    break;
                }
            }
            return conflicts;
        }

        public static bool CanStart(bool host, bool inRun, bool foyerReady, byte stage,
            byte members, byte ready)
        {
            return host && !inRun && foyerReady && stage == 0 && (members & 1) != 0
                && (members & 0xF0) == 0 && Count(members) >= 2
                && (ready & members) == members;
        }

        public static bool CanCommit(byte frozenMembers, byte currentMembers, byte ready,
            byte acknowledged, bool foyerReady)
        {
            return foyerReady && Count(currentMembers) >= 2
                && frozenMembers == currentMembers && (ready & currentMembers) == currentMembers
                && (acknowledged & currentMembers) == currentMembers;
        }

        public static bool CanBeginGameplay(byte frozenMembers, byte currentMembers,
            byte loadedMembers, bool hostLoaded)
        {
            return hostLoaded && Count(frozenMembers) >= 2
                && frozenMembers == currentMembers
                && (loadedMembers & frozenMembers) == frozenMembers;
        }

        // Ready packets have already passed ValidateShape.
        public static bool ReadyMatchesConfig(byte[] packet, uint currentRevision)
        {
            return BitConverter.ToUInt32(packet, 16) == currentRevision;
        }

        // Called after the shared magic check. Exact lengths prevent tail data
        // from becoming a second interpretation of the same control datagram.
        public static bool ValidateShape(byte[] data, byte revision)
        {
            if (data == null || data.Length < 8 || data[7] != revision) return false;
            switch (data[4])
            {
                case 0xA5: // ready
                    return data.Length == 24 && data[5] >= 1 && data[5] <= 3
                        && data[6] <= 1 && BitConverter.ToUInt32(data, 8) != 0
                        && BitConverter.ToUInt32(data, 12) != 0;
                case 0xA6: // full snapshot（尾部追加规则字节 [144]，[145] 为 Steam 起源掩码且必须为成员子集，[146..147] 保留为 0）
                    if (data.Length != 184 || data[5] != 0 || (data[6] & 1) == 0
                        || (data[6] & 0xF0) != 0 || (data[16] & ~data[6]) != 0
                        || data[17] > 2 || data[18] > 3
                        || (data[19] & ~data[6]) != 0
                        || (data[140] & ~data[6]) != 0
                        || data[141] > 30 || data[142] > 30 || data[143] > 30
                        || !RulesValid(data[144])
                        || (data[145] & 0xF0) != 0 || (data[145] & ~data[6]) != 0
                        || data[146] != 0 || data[147] != 0
                        || BitConverter.ToUInt32(data, 8) == 0) return false;
                    for (int i = 0; i < 4; i++)
                        if (data[24 + 25 * i] > 24) return false;
                    // Framing only. AcceptLobbyState validates the complete rules before applying any state.
                    return data[148] == 1 && data[149] == 32 && data[153] == 0;
                case 0xA7: // prepare acknowledgement
                    return data.Length == 24 && data[5] >= 1 && data[5] <= 3
                        && BitConverter.ToUInt32(data, 8) != 0
                        && BitConverter.ToUInt32(data, 12) != 0;
                case 0xA8: // display name
                    return data.Length >= 9 && data.Length == 8 + data[6]
                        && data[6] <= 24 && data[5] >= 1 && data[5] <= 3;
                case 0xA9: // local foyer loaded
                    return data.Length == 24 && data[5] >= 1 && data[5] <= 3
                        && data[6] == 0 && BitConverter.ToUInt32(data, 8) != 0;
                case 0xAA: // gameplay begin, bound to run epoch and first floor
                    return data.Length == 24 && data[5] == 0 && data[6] == 0
                        && BitConverter.ToUInt32(data, 8) != 0
                        && BitConverter.ToInt32(data, 12) == 1;
                case 0xAB: // host removes an admitted foyer member
                    if (data.Length != 40 || data[5] != 0 || data[6] > 1 || data[12] > 3) return false;
                    byte[] attempt = new byte[16];
                    Array.Copy(data, 24, attempt, 0, 16);
                    return new Guid(attempt) != Guid.Empty;
                default:
                    return false;
            }
        }
    }
}
