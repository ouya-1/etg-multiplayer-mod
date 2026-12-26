using System;
using System.Collections.Generic;

namespace EtgMultiplayer
{
    /// <summary>
    /// Pure rules, ordinal bit-tagging, and wire codec for personal wallet-spilled
    /// coins (e.g., BankBagItem / Loot Bag via LootEngine.SpawnCurrencyManual).
    /// These coins remain visible and pickupable across peers, but any collection
    /// returns value strictly to the spilling owner rather than entering the team
    /// income ledger (preventing infinite currency duplication).
    /// </summary>
    internal static class PersonalCoinRules
    {
        public const byte MsgCoinPersonalCredit = 0x1C;
        public const int PacketSize = 35;

        public const byte SubTypeCredit = 1;
        public const byte SubTypeAck = 2;

        public const float DefaultLifespanSeconds = 6f;

        private const uint PersonalFlag = 0x80000000u;
        private const uint OwnerSlotMask = 0x0F000000u;
        private const int OwnerSlotShift = 24;
        public const uint SequenceMask = 0x00FFFFFFu;

        public static bool IsPersonalOrdinal(uint ordinal)
        {
            return (ordinal & PersonalFlag) != 0u;
        }

        public static int PersonalOwnerSlot(uint ordinal)
        {
            if ((ordinal & PersonalFlag) == 0u) return -1;
            return (int)((ordinal & OwnerSlotMask) >> OwnerSlotShift);
        }

        public static uint EncodePersonalOrdinal(int ownerSlot, uint sequence)
        {
            uint clampedSlot = (uint)(ownerSlot & 0x0F);
            return PersonalFlag | (clampedSlot << OwnerSlotShift) | (sequence & SequenceMask);
        }

        public static bool ShouldAttractToRemote(bool isMeta, int personalOwnerSlot)
        {
            return !isMeta && personalOwnerSlot < 0;
        }

        public static float ResolveLifespanSeconds(float cachedLifespan)
        {
            if (float.IsNaN(cachedLifespan) || float.IsInfinity(cachedLifespan) || cachedLifespan <= 0.5f)
                return DefaultLifespanSeconds;
            return cachedLifespan;
        }

        public static bool ShouldFlickerHide(float elapsed, float lifespan)
        {
            if (lifespan <= 0f || elapsed < lifespan * 0.75f || elapsed >= lifespan) return false;
            float flicker = elapsed - lifespan * 0.75f;
            return (flicker % 0.2f) <= 0.15f;
        }

        public static byte[] BuildPacket(uint magic, byte protocolRevision, byte subType,
            byte ownerSlot, byte collectorSlot, Guid branch, uint coinId, uint revision, int amount)
        {
            byte[] packet = new byte[PacketSize];
            WriteUInt32(packet, 0, magic);
            packet[4] = MsgCoinPersonalCredit;
            packet[5] = protocolRevision;
            packet[6] = subType;
            packet[7] = ownerSlot;
            packet[8] = collectorSlot;
            byte[] branchBytes = branch.ToByteArray();
            Buffer.BlockCopy(branchBytes, 0, packet, 9, 16);
            WriteUInt32(packet, 25, coinId);
            WriteUInt32(packet, 29, revision);
            ushort clampedAmount = (ushort)(amount < 0 ? 0 : (amount > 10000 ? 10000 : amount));
            WriteUInt16(packet, 33, clampedAmount);
            return packet;
        }

        public static bool IsValidSlice(byte[] data, int offset, int length, byte expectedRevision)
        {
            if (data == null || offset < 0 || length != PacketSize || offset + length > data.Length) return false;
            if (data[offset + 4] != MsgCoinPersonalCredit || data[offset + 5] != expectedRevision) return false;
            byte subType = data[offset + 6];
            if (subType != SubTypeCredit && subType != SubTypeAck) return false;
            uint coinId = ReadUInt32(data, offset + 25);
            return coinId != 0u && data[offset + 7] <= 15 && data[offset + 8] <= 15;
        }

        public static bool TryRead(byte[] packet, byte expectedRevision, out byte subType,
            out byte ownerSlot, out byte collectorSlot, out Guid branch,
            out uint coinId, out uint revision, out int amount)
        {
            subType = 0;
            ownerSlot = 0;
            collectorSlot = 0;
            branch = Guid.Empty;
            coinId = 0u;
            revision = 0u;
            amount = 0;
            if (packet == null || !IsValidSlice(packet, 0, packet.Length, expectedRevision)) return false;
            subType = packet[6];
            ownerSlot = packet[7];
            collectorSlot = packet[8];
            byte[] branchBytes = new byte[16];
            Buffer.BlockCopy(packet, 9, branchBytes, 0, 16);
            branch = new Guid(branchBytes);
            coinId = ReadUInt32(packet, 25);
            revision = ReadUInt32(packet, 29);
            amount = packet[33] | (packet[34] << 8);
            return true;
        }

        private static void WriteUInt16(byte[] dst, int offset, ushort value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static void WriteUInt32(byte[] dst, int offset, uint value)
        {
            dst[offset] = (byte)(value & 0xFF);
            dst[offset + 1] = (byte)((value >> 8) & 0xFF);
            dst[offset + 2] = (byte)((value >> 16) & 0xFF);
            dst[offset + 3] = (byte)((value >> 24) & 0xFF);
        }

        private static uint ReadUInt32(byte[] src, int offset)
        {
            return (uint)(src[offset]
                | (src[offset + 1] << 8)
                | (src[offset + 2] << 16)
                | (src[offset + 3] << 24));
        }
    }

    internal sealed class PersonalCoinCreditDedup
    {
        private Guid activeBranch = Guid.Empty;
        private readonly HashSet<uint> creditedCoins = new HashSet<uint>();

        public void Reset(Guid branch)
        {
            activeBranch = branch;
            creditedCoins.Clear();
        }

        public bool TryClaimCredit(Guid packetBranch, Guid localBranch, int localSlot,
            int ownerSlot, uint coinId, int amount)
        {
            if (localBranch == Guid.Empty || packetBranch != localBranch) return false;
            if (localSlot <= 0 || ownerSlot != localSlot || coinId == 0u || amount <= 0) return false;
            if (activeBranch != localBranch)
            {
                activeBranch = localBranch;
                creditedCoins.Clear();
            }
            return creditedCoins.Add(coinId);
        }
    }

    public struct PersonalCoinPitfallRespawnState
    {
        public bool Active;
        public uint CoinId;
        public int OldInstanceId;
        public bool Rebound;
    }

    public struct PersonalCoinRespawnGuard
    {
        public bool Entered;
        public PersonalCoinPitfallRespawnState Previous;
    }

    internal static class PersonalCoinPitfallRespawnScope
    {
        private const int RetiredRingCapacity = 256;
        private static PersonalCoinPitfallRespawnState current;
        private static readonly HashSet<int> retiredInstances = new HashSet<int>();
        private static readonly int[] retiredRing = new int[RetiredRingCapacity];
        private static int retiredRingCursor;

        public static bool HasPending
        {
            get { return current.Active && !current.Rebound && current.CoinId != 0u; }
        }

        public static PersonalCoinPitfallRespawnState Enter(uint coinId, int oldInstanceId)
        {
            PersonalCoinPitfallRespawnState previous = current;
            current = new PersonalCoinPitfallRespawnState
            {
                Active = coinId != 0u,
                CoinId = coinId,
                OldInstanceId = oldInstanceId,
                Rebound = false
            };
            return previous;
        }

        public static bool TryTake(out uint coinId, out int oldInstanceId)
        {
            if (!current.Active || current.Rebound || current.CoinId == 0u)
            {
                coinId = 0u;
                oldInstanceId = 0;
                return false;
            }
            coinId = current.CoinId;
            oldInstanceId = current.OldInstanceId;
            current.Rebound = true;
            return true;
        }

        public static void Leave(PersonalCoinPitfallRespawnState previous)
        {
            current = previous;
        }

        public static void NoteRetiredInstance(int instanceId)
        {
            if (instanceId == 0 || !retiredInstances.Add(instanceId)) return;
            int evicted = retiredRing[retiredRingCursor];
            if (evicted != 0 && evicted != instanceId) retiredInstances.Remove(evicted);
            retiredRing[retiredRingCursor] = instanceId;
            retiredRingCursor = (retiredRingCursor + 1) % RetiredRingCapacity;
        }

        public static void ClearRetiredInstance(int instanceId)
        {
            if (instanceId != 0) retiredInstances.Remove(instanceId);
        }

        public static bool IsRetiredInstance(int instanceId)
        {
            return instanceId != 0 && retiredInstances.Contains(instanceId);
        }

        public static void Reset()
        {
            current = default(PersonalCoinPitfallRespawnState);
            retiredInstances.Clear();
            Array.Clear(retiredRing, 0, retiredRing.Length);
            retiredRingCursor = 0;
        }
    }
}
