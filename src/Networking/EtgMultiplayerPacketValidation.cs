using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        // Bridge only data and operations still private to the host; do not expose its mutable state.
        internal static class PlayerPacketAccess
        {
            internal const byte MsgPlayerState = EtgMultiplayerPlugin.MsgPlayerState;
            internal const byte MsgWeaponDescriptor = EtgMultiplayerPlugin.MsgWeaponDescriptor;
            internal const byte MsgWeaponDescriptorRequest = EtgMultiplayerPlugin.MsgWeaponDescriptorRequest;
            internal const byte MsgRunStats = EtgMultiplayerPlugin.MsgRunStats;
            internal const byte MsgVitalsReport = EtgMultiplayerPlugin.MsgVitalsReport;
            internal const byte MsgVitalsSnapshot = EtgMultiplayerPlugin.MsgVitalsSnapshot;
            internal const byte MsgCoopLife = EtgMultiplayerPlugin.MsgCoopLife;
            internal const byte MsgRescuePulse = EtgMultiplayerPlugin.MsgRescuePulse;
            internal const byte MsgPlayerViewport = EtgMultiplayerPlugin.MsgPlayerViewport;
            internal const byte MsgSpectrePhase = EtgMultiplayerPlugin.MsgSpectrePhase;
            internal const byte MsgPlayerName = EtgMultiplayerPlugin.MsgPlayerName;
            internal const byte MsgSuperhotState = EtgMultiplayerPlugin.MsgSuperhotState;
            internal const byte MsgSuperhotReport = EtgMultiplayerPlugin.MsgSuperhotReport;
            internal const byte MsgHuntProgress = EtgMultiplayerPlugin.MsgHuntProgress;
            internal const byte MsgHuntProgressAck = EtgMultiplayerPlugin.MsgHuntProgressAck;
            internal const byte MsgEnemyKillProgress = EtgMultiplayerPlugin.MsgEnemyKillProgress;
            internal const byte MsgEnemyKillProgressAck = EtgMultiplayerPlugin.MsgEnemyKillProgressAck;
            internal const byte MsgBossFlagProgress = EtgMultiplayerPlugin.MsgBossFlagProgress;
            internal const byte MsgBossFlagProgressAck = EtgMultiplayerPlugin.MsgBossFlagProgressAck;
            internal const int PlayerStatePacketSize = EtgMultiplayerPlugin.PlayerStatePacketSize;
            internal const int WeaponFooterOffset = EtgMultiplayerPlugin.WeaponFooterOffset;
            internal const int CoopLifeRecordSize = EtgMultiplayerPlugin.CoopLifeRecordSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static bool PoseBatch(byte[] data)
            {
                return ValidatePlayerPoseBatchPacket(data);
            }

            internal static bool PoseBatchSlice(byte[] data, int offset, int length)
            {
                return ValidatePlayerPoseBatchPacket(CompletePacketScratch.Copy(data, offset, length));
            }

            internal static bool Name(byte[] data, int offset, int length)
            {
                return Instance != null && IsCompletePlayerNamePacketSlice(new PacketSlice(data, offset, length));
            }

            internal static bool Viewport(PacketSlice packet)
            {
                return IsCompletePlayerViewportSlice(packet);
            }

            internal static bool HuntProgress(PacketSlice packet)
            {
                return HuntProgressPacketValidSlice(packet);
            }

            internal static bool EnemyKillProgress(PacketSlice packet)
            {
                return EnemyKillProgressPacketValidSlice(packet);
            }

            internal static bool BossFlagProgress(PacketSlice packet)
            {
                return BossFlagProgressPacketValidSlice(packet);
            }
        }

        // Private, immutable inputs to the economy domain; packet definitions stay with their owners.
        internal static class EconomyPacketAccess
        {
            internal const byte MsgCoinSpawn = EtgMultiplayerPlugin.MsgCoinSpawn;
            internal const byte MsgCoinClaim = EtgMultiplayerPlugin.MsgCoinClaim;
            internal const byte MsgCoinGrant = EtgMultiplayerPlugin.MsgCoinGrant;
            internal const byte MsgCoinRemove = EtgMultiplayerPlugin.MsgCoinRemove;
            internal const byte MsgCoinGrantAck = EtgMultiplayerPlugin.MsgCoinGrantAck;
            internal const byte MsgCoinLedger = EtgMultiplayerPlugin.MsgCoinLedger;
            internal const byte MsgCoinAnnounce = EtgMultiplayerPlugin.MsgCoinAnnounce;
            internal const byte MsgCoinAdopt = EtgMultiplayerPlugin.MsgCoinAdopt;
            internal const byte MsgCoinResult = EtgMultiplayerPlugin.MsgCoinResult;
            internal const byte MsgCoinBaseline = EtgMultiplayerPlugin.MsgCoinBaseline;
            internal const byte MsgPickupDrop = EtgMultiplayerPlugin.MsgPickupDrop;
            internal const byte MsgPickupSpawn = EtgMultiplayerPlugin.MsgPickupSpawn;
            internal const byte MsgPickupRemove = EtgMultiplayerPlugin.MsgPickupRemove;
            internal const byte MsgPickupClaim = EtgMultiplayerPlugin.MsgPickupClaim;
            internal const byte MsgPickupAck = EtgMultiplayerPlugin.MsgPickupAck;
            internal const byte MsgPickupDropAck = EtgMultiplayerPlugin.MsgPickupDropAck;
            internal const byte MsgPickupReject = EtgMultiplayerPlugin.MsgPickupReject;
            internal const byte MsgPickupShare = EtgMultiplayerPlugin.MsgPickupShare;
            internal const byte MsgPickupShareResult = EtgMultiplayerPlugin.MsgPickupShareResult;
            internal const byte MsgPickupRetract = EtgMultiplayerPlugin.MsgPickupRetract;
            internal const byte MsgActiveItemUse = EtgMultiplayerPlugin.MsgActiveItemUse;
            internal const byte MsgActiveItemUsed = EtgMultiplayerPlugin.MsgActiveItemUsed;
            internal const byte MsgDamageCredit = EtgMultiplayerPlugin.MsgDamageCredit;
            internal const byte MsgCloverReport = EtgMultiplayerPlugin.MsgCloverReport;
            internal const byte MsgSellPickup = EtgMultiplayerPlugin.MsgSellPickup;
            internal const byte MsgSellControl = EtgMultiplayerPlugin.MsgSellControl;
            internal const byte MsgMagnificenceState = EtgMultiplayerPlugin.MsgMagnificenceState;
            internal const byte MsgMagnificencePickup = EtgMultiplayerPlugin.MsgMagnificencePickup;
            internal const byte MsgNpcTradeRequest = EtgMultiplayerPlugin.MsgNpcTradeRequest;
            internal const byte MsgNpcTradeReply = EtgMultiplayerPlugin.MsgNpcTradeReply;
            internal const byte MsgSpiceState = EtgMultiplayerPlugin.MsgSpiceState;
            internal const byte RewardPassiveHoldingMask = EtgMultiplayerPlugin.RewardPassiveHoldingMask;
            internal const byte SellBeginAck = EtgMultiplayerPlugin.SellBeginAck;
            internal const byte SellPitAck = EtgMultiplayerPlugin.SellPitAck;
            internal const byte SellPitStage = EtgMultiplayerPlugin.SellPitStage;
            internal const byte EnvironmentTriggered = EtgMultiplayerPlugin.EnvironmentTriggered;
            internal const byte EnvironmentSellPit = EtgMultiplayerPlugin.EnvironmentSellPit;
            internal const int CoinSpawnPacketSize = EtgMultiplayerPlugin.CoinSpawnPacketSize;
            internal const int CoinClaimPacketSize = EtgMultiplayerPlugin.CoinClaimPacketSize;
            internal const int CoinGrantPacketSize = EtgMultiplayerPlugin.CoinGrantPacketSize;
            internal const int CoinRemovePacketSize = EtgMultiplayerPlugin.CoinRemovePacketSize;
            internal const int CoinGrantAckPacketSize = EtgMultiplayerPlugin.CoinGrantAckPacketSize;
            internal const int CoinLedgerPacketSize = EtgMultiplayerPlugin.CoinLedgerPacketSize;
            internal const int CoinAnnouncePacketSize = EtgMultiplayerPlugin.CoinAnnouncePacketSize;
            internal const int CoinAdoptPacketSize = EtgMultiplayerPlugin.CoinAdoptPacketSize;
            internal const int CoinResultPacketSize = EtgMultiplayerPlugin.CoinResultPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int PickupSpawnLength = EtgMultiplayerPlugin.PickupSpawnLength;
            internal const int MaxPickupStateBytes = EtgMultiplayerPlugin.MaxPickupStateBytes;
            internal const int PickupHeaderSize = EtgMultiplayerPlugin.PickupHeaderSize;
            internal const int PickupStateMinimum = EtgMultiplayerPlugin.PickupStateMinimum;
            internal const int SellPickupTailSize = EtgMultiplayerPlugin.SellPickupTailSize;
            internal const int MagnificenceStateSize = EtgMultiplayerPlugin.MagnificenceStateSize;
            internal const int MagnificencePickupSize = EtgMultiplayerPlugin.MagnificencePickupSize;

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return PacketInput.Slice(data, offset, length);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }
        }

        // Only the actor domain needs this view of private host definitions.
        internal static class ActorPacketAccess
        {
            internal const byte MsgEnemySnap = EtgMultiplayerPlugin.MsgEnemySnap;
            internal const byte MsgEnemyRemove = EtgMultiplayerPlugin.MsgEnemyRemove;
            internal const byte MsgEnemySpawn = EtgMultiplayerPlugin.MsgEnemySpawn;
            internal const byte MsgEnemyRequest = EtgMultiplayerPlugin.MsgEnemyRequest;
            internal const byte MsgEnemyDeath = EtgMultiplayerPlugin.MsgEnemyDeath;
            internal const byte MsgEnemyShardBurst = EtgMultiplayerPlugin.MsgEnemyShardBurst;
            internal const byte MsgBossState = EtgMultiplayerPlugin.MsgBossState;
            internal const byte MsgBossAssembly = EtgMultiplayerPlugin.MsgBossAssembly;
            internal const byte MsgBossAssemblyAck = EtgMultiplayerPlugin.MsgBossAssemblyAck;
            internal const byte MsgEnemyStatus = EtgMultiplayerPlugin.MsgEnemyStatus;
            internal const byte MsgJammedAssign = EtgMultiplayerPlugin.MsgJammedAssign;
            internal const byte MsgJammedState = EtgMultiplayerPlugin.MsgJammedState;
            internal const byte MsgLotJPulse = EtgMultiplayerPlugin.MsgLotJPulse;
            internal const byte MsgLotJState = EtgMultiplayerPlugin.MsgLotJState;
            internal const int BossAssemblyPacketSize = EtgMultiplayerPlugin.BossAssemblyPacketSize;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;

            internal static byte[] Exact(byte[] data, int offset, int length)
            {
                return PacketInput.Exact(data, offset, length);
            }

            internal static PacketSlice Slice(byte[] data, int offset, int length)
            {
                return PacketInput.Slice(data, offset, length);
            }

            internal static bool EnemySpawn(byte[] data, int offset, int length)
            {
                return IsCompleteEnemySpawn(data, offset, length);
            }

            internal static bool BossState(int length, int count, byte revision)
            {
                return IsCompleteBossState(length, count, revision);
            }

            internal static bool ShardBurst(byte[] data, byte revision, int offset, int length)
            {
                return ValidateEnemyShardBurst(data, revision, offset, length);
            }

            internal static bool EnemyStatus(PacketSlice slice)
            {
                return ValidEnemyStatusPacketSlice(slice);
            }
        }

        // Immutable plugin definitions and private validators still owned by their subsystems.
        internal static class CombatPacketAccess
        {
            internal const byte MsgEnemyHit = EtgMultiplayerPlugin.MsgEnemyHit;
            internal const byte MsgEnemyHitAck = EtgMultiplayerPlugin.MsgEnemyHitAck;
            internal const byte MsgProjectileContact = EtgMultiplayerPlugin.MsgProjectileContact;
            internal const byte MsgProjectileContactAck = EtgMultiplayerPlugin.MsgProjectileContactAck;
            internal const byte MsgProjectileSnapshot = EtgMultiplayerPlugin.MsgProjectileSnapshot;
            internal const byte MsgProjectileRemove = EtgMultiplayerPlugin.MsgProjectileRemove;
            internal const byte MsgRocketState = EtgMultiplayerPlugin.MsgRocketState;
            internal const byte MsgRocketEnd = EtgMultiplayerPlugin.MsgRocketEnd;
            internal const byte MsgRocketAck = EtgMultiplayerPlugin.MsgRocketAck;
            internal const byte MsgPlayerShots = EtgMultiplayerPlugin.MsgPlayerShots;
            internal const byte MsgPlayerShotEnds = EtgMultiplayerPlugin.MsgPlayerShotEnds;
            internal const byte MsgPlayerMesh = EtgMultiplayerPlugin.MsgPlayerMesh;
            internal const byte MsgPlayerMeshEnds = EtgMultiplayerPlugin.MsgPlayerMeshEnds;
            internal const byte MsgBlankUsed = EtgMultiplayerPlugin.MsgBlankUsed;
            internal const byte MsgBlankAck = EtgMultiplayerPlugin.MsgBlankAck;
            internal const byte EnemyHitInstantSingle = EtgMultiplayerPlugin.EnemyHitInstantSingle;
            internal const byte EnemyHitBlackHoleNova = EtgMultiplayerPlugin.EnemyHitBlackHoleNova;
            internal const byte EnemyHitNativeBlueGuon = EtgMultiplayerPlugin.EnemyHitNativeBlueGuon;
            internal const byte EnemyHitWolf = EtgMultiplayerPlugin.EnemyHitWolf;
            internal const byte EnemyHitNativePlayerExplosion = EtgMultiplayerPlugin.EnemyHitNativePlayerExplosion;
            internal const byte EnemyHitFreeze = EtgMultiplayerPlugin.EnemyHitFreeze;
            internal const byte EnemyHitDevolver = EtgMultiplayerPlugin.EnemyHitDevolver;
            internal const byte EnemyHitNativePlayerSword = EtgMultiplayerPlugin.EnemyHitNativePlayerSword;
            internal const int PacketSize = EtgMultiplayerPlugin.PacketSize;
            internal const int BlankDatagramSize = EtgMultiplayerPlugin.BlankDatagramSize;
            internal const int BlankCapabilityCountOffset = EtgMultiplayerPlugin.BlankCapabilityCountOffset;
            internal const int BlankCapabilityIdsOffset = EtgMultiplayerPlugin.BlankCapabilityIdsOffset;
            internal const uint Magic = EtgMultiplayerPlugin.Magic;

            internal static bool ProjectileRemove(byte[] data, int offset, int length)
            {
                return IsCompleteProjectileRemoveRange(data, offset, length);
            }

            internal static bool HitBatch(byte[] data)
            {
                return ValidateEnemyHitBatchPacket(data);
            }

            internal static bool HitBatchAck(byte[] data, int offset, int length)
            {
                return ValidateEnemyHitBatchAckRange(data, offset, length);
            }

            internal static bool Rocket(PacketSlice packet)
            {
                return IsCompleteRocketPacketSlice(packet);
            }

            internal static bool PlayerShots(byte[] data, bool ending, int offset, int length)
            {
                return IsCompletePlayerShotPacket(data, ending, offset, length);
            }

            internal static bool PlayerMesh(PacketSlice packet)
            {
                return IsCompletePlayerMeshSlice(packet);
            }

            internal static bool Finite(float value)
            {
                return IsFinite(value);
            }

            internal static bool FreezeHit(byte[] data, int offset, int length)
            {
                return FreezeHitPacketValid(data, offset, length);
            }
        }

        private static class CompletePacketScratch
        {
            [ThreadStatic] private static byte[][] buffers;

            internal static byte[] Copy(byte[] data, int offset, int length)
            {
                if (buffers == null) buffers = new byte[WireProtocol.DatagramBudget + 1][];
                byte[] scratch = buffers[length];
                if (scratch == null) scratch = buffers[length] = new byte[length];
                Buffer.BlockCopy(data, offset, scratch, 0, length);
                return scratch;
            }
        }

        private static bool IsCompletePacket(byte[] data, int offset, int length)
        {
            return IsCompletePacketCore(data, offset, length, PacketEntry.Slice);
        }

        private static bool IsCompletePacketCore(byte[] data, int offset, int length, PacketEntry entry)
        {
            byte opcode;
            bool valid;
            return TryReadPacketOpcode(data, offset, length, out opcode)
                && TryValidatePacketCore(data, offset, length, opcode, entry, out valid) && valid;
        }

        private static byte[] CopyPacket(byte[] data, int offset, int length)
        {
            byte[] owned = new byte[length];
            Buffer.BlockCopy(data, offset, owned, 0, length);
            return owned;
        }

        private static bool TryReadPacketOpcode(byte[] data, int offset, int length, out byte opcode)
        {
            opcode = 0;
            if (data == null || length < 8 || offset < 0 || offset > data.Length - length
                || BitConverter.ToUInt32(data, offset) != Magic) return false;
            opcode = data[offset + 4];
            return true;
        }

        private static bool TryValidatePacketRange(byte[] data, int offset, int length, out bool valid)
        {
            valid = false;
            byte opcode;
            if (!TryReadPacketOpcode(data, offset, length, out opcode)) return true;

            // World handles packed shots and batch ACKs first. For a hit batch the pure
            // envelope check must decline; preparation owns and validates the inner copy.
            if (opcode == WireProtocol.MsgEnemyHitBatch) return false;
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Slice, out valid);
        }

        private static bool TryValidatePacketShape(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            return TryValidatePacketCore(data, offset, length, opcode, PacketEntry.Shape, out valid);
        }

        private static bool TryValidatePacketCore(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            // Short-circuit on ownership, not validity. No domain owns 0x00.
            return PacketPlayer.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketActors.TryValidate(data, offset, length, opcode, entry, out valid)
                || CombatPacketRules.TryValidate(data, offset, length, opcode,
                    entry == PacketEntry.Whole, entry == PacketEntry.Shape, out valid)
                || PacketWorld.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketEconomy.TryValidate(data, offset, length, opcode, entry, out valid)
                || PacketSession.TryValidate(data, offset, length, opcode, entry, out valid);
        }

        private static bool IsCompleteBossState(int length, int count, byte revision)
        {
            return length >= 12 && count <= 12 && revision == ProtocolRevision
                && length == 12 + count * BossRecordSize;
        }

        private static bool IsCompleteRoomStatePacket(int length, byte roomCount, byte revision)
        {
            return revision == WireProtocol.Revision && roomCount <= 128
                && length == 12 + roomCount * RoomRecordSize;
        }

        internal static bool IsCompleteRunStatsPacket(int length, byte count, byte revision)
        {
            return revision == WireProtocol.Revision && count <= StatsMaxRecordsPerPacket
                && length == 12 + count * StatsRecordSize;
        }

        internal static bool IsCompleteSpectrePhasePacket(int length, byte revision)
        {
            return length == PacketSize && revision == WireProtocol.Revision;
        }

        internal static bool IsCompleteVitals0x34Packet(int length)
        {
            return length == 20 + VitalsRecordSize;
        }

        internal static bool IsCompleteVitals0x35Packet(int length, byte count)
        {
            // Snapshots allow trailing bytes, unlike fixed-size reports.
            return count <= 4 && length >= 12 + count * VitalsRecordSize;
        }

        internal static bool IsCompleteSuperhotPacket(byte[] data, int offset, int length, byte opcode)
        {
            if (length != PacketSize || data[offset + 7] != WireProtocol.Revision || data[offset + 6] > 1)
                return false;
            float multiplier = BitConverter.ToSingle(data, offset + 12);
            // Only reports carry a signed watch count. State uses byte 16 as a cadence marker.
            return BitConverter.ToUInt32(data, offset + 8) != 0 && IsFinite(multiplier)
                && multiplier >= 0f && multiplier <= 1f
                && (opcode != MsgSuperhotReport || BitConverter.ToInt32(data, offset + 16) >= 0);
        }

        private static bool IsCompleteEnemySpawn(byte[] data, int offset, int length)
        {
            return length >= 9 && data[offset + 8] > 0 && length >= 9 + data[offset + 8];
        }

        private static bool IsCompleteProjectileRemoveRange(byte[] data, int offset, int length)
        {
            int count = data[offset + 6], flags = data[offset + 7];
            if (count != 1) return flags == 0 && length == 8 + count * 4;
            if (length == 12) return (flags & 1) == 0;
            if (length != 28 && length != 44) return false;
            if (length == 44 && (flags & 1) == 0) return false;
            if (length == 28 && ((flags & 1) != 0 || (flags & 56) == 0)) return false;
            for (int field = 12; field < length; field += 4)
            {
                if (field < 28 && (flags & 56) == 0)
                {
                    if (BitConverter.ToUInt32(data, offset + field) != 0) return false;
                }
                else if (!IsFinite(BitConverter.ToSingle(data, offset + field))) return false;
            }
            return true;
        }
    }
}
