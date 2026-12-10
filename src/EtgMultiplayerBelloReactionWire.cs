using System;
using System.Text;

namespace EtgMultiplayer
{
    internal enum BelloShopState : byte
    {
        Default,
        GunDrawn,
        Hostile,
        PreTeleportAway,
        TeleportAway,
        Gone,
        RefuseService
    }

    internal struct BelloFiringFact
    {
        public byte Slot;
        public uint Sequence;
        public int Shop;
        public bool IsFiring;
    }

    internal struct BelloStealFailedFact
    {
        public byte Slot;
        public uint Sequence;
        public int Shop;
    }

    internal struct BelloPrice
    {
        public byte Index;
        public bool Locked;
        public int Current;
        public int? Override;
    }

    internal sealed class BelloReactionFrame
    {
        public int Shop;
        public uint Sequence;
        public BelloShopState State;
        public byte HitCount;
        public bool FsmEnabled, Interactable, CatActive, EmptyFutureShops, TeleportCompleted, PreventTeleport;
        public float Facing;
        public ushort AnimationFrame;
        public string Clip = "";
        public BelloPrice[] Prices = new BelloPrice[0];
    }

    internal static class BelloReactionWire
    {
        public const byte Message = 0xDF;
        public const byte KindFiring = 0, KindReaction = 1, KindStealFailed = 2;
        public const int FiringSize = 20, ReactionHeader = 28, PriceSize = 10;
        public const int MaxClipBytes = 96, MaxPrices = 64;
        public const int MaxPacketSize = ReactionHeader + MaxClipBytes + MaxPrices * PriceSize;
        public const float RefreshSeconds = 0.1f;

        public static byte[] WriteFiring(BelloFiringFact fact, byte revision)
        {
            byte[] packet = new byte[FiringSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = fact.Slot;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(fact.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(fact.Shop), 0, packet, 12, 4);
            packet[16] = fact.IsFiring ? (byte)1 : (byte)0;
            return packet;
        }

        public static bool TryReadFiring(byte[] packet, byte revision, out BelloFiringFact fact)
        {
            fact = new BelloFiringFact();
            if (packet == null || packet.Length != FiringSize
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] < 1 || packet[5] > 3
                || packet[6] != 0 || packet[7] != revision || packet[16] > 1
                || packet[17] != 0 || packet[18] != 0 || packet[19] != 0) return false;
            fact = new BelloFiringFact { Slot = packet[5], Sequence = BitConverter.ToUInt32(packet, 8),
                Shop = BitConverter.ToInt32(packet, 12), IsFiring = packet[16] != 0 };
            return fact.Sequence != 0 && fact.Shop >= 0 && (fact.Shop != 0 || !fact.IsFiring);
        }

        public static byte[] WriteStealFailed(BelloStealFailedFact fact, byte revision)
        {
            byte[] packet = new byte[FiringSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[5] = fact.Slot;
            packet[6] = KindStealFailed;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(fact.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(fact.Shop), 0, packet, 12, 4);
            return packet;
        }

        public static bool TryReadStealFailed(byte[] packet, byte revision, out BelloStealFailedFact fact)
        {
            fact = new BelloStealFailedFact();
            if (packet == null || packet.Length != FiringSize
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] < 1 || packet[5] > 3
                || packet[6] != KindStealFailed || packet[7] != revision
                || packet[16] != 0 || packet[17] != 0 || packet[18] != 0 || packet[19] != 0) return false;
            fact = new BelloStealFailedFact { Slot = packet[5], Sequence = BitConverter.ToUInt32(packet, 8),
                Shop = BitConverter.ToInt32(packet, 12) };
            return fact.Sequence != 0 && fact.Shop > 0;
        }

        public static byte[] WriteReaction(BelloReactionFrame frame, byte revision)
        {
            byte[] clip = Encoding.UTF8.GetBytes(frame.Clip ?? "");
            int clipLength = clip.Length > MaxClipBytes ? MaxClipBytes : clip.Length;
            if (clipLength < clip.Length)
            {
                while (clipLength > 0 && (clip[clipLength] & 0xC0) == 0x80) clipLength--;
            }
            int priceCount = frame.Prices == null ? 0 : (frame.Prices.Length > MaxPrices ? MaxPrices : frame.Prices.Length);
            byte[] packet = new byte[ReactionHeader + clipLength + priceCount * PriceSize];
            Array.Copy(BitConverter.GetBytes(WireProtocol.Magic), packet, 4);
            packet[4] = Message;
            packet[6] = 1;
            packet[7] = revision;
            Array.Copy(BitConverter.GetBytes(frame.Sequence), 0, packet, 8, 4);
            Array.Copy(BitConverter.GetBytes(frame.Shop), 0, packet, 12, 4);
            packet[16] = (byte)frame.State;
            packet[17] = frame.HitCount;
            packet[18] = (byte)((frame.FsmEnabled ? 1 : 0) | (frame.Interactable ? 2 : 0)
                | (frame.CatActive ? 4 : 0) | (frame.EmptyFutureShops ? 8 : 0)
                | (frame.TeleportCompleted ? 16 : 0) | (frame.PreventTeleport ? 32 : 0));
            packet[19] = (byte)clipLength;
            Array.Copy(BitConverter.GetBytes(frame.AnimationFrame), 0, packet, 20, 2);
            packet[22] = (byte)priceCount;
            Array.Copy(BitConverter.GetBytes(frame.Facing), 0, packet, 24, 4);
            Array.Copy(clip, 0, packet, ReactionHeader, clipLength);
            for (int index = 0; index < priceCount; index++)
            {
                BelloPrice price = frame.Prices[index];
                int offset = ReactionHeader + clipLength + index * PriceSize;
                packet[offset] = price.Index;
                packet[offset + 1] = (byte)((price.Locked ? 1 : 0) | (price.Override.HasValue ? 2 : 0));
                Array.Copy(BitConverter.GetBytes(price.Current), 0, packet, offset + 2, 4);
                Array.Copy(BitConverter.GetBytes(price.Override.GetValueOrDefault()), 0, packet, offset + 6, 4);
            }
            return packet;
        }

        public static bool TryReadReaction(byte[] packet, byte revision, out BelloReactionFrame frame)
        {
            frame = null;
            if (packet == null || packet.Length < ReactionHeader
                || BitConverter.ToUInt32(packet, 0) != WireProtocol.Magic
                || packet[4] != Message || packet[5] != 0 || packet[6] != 1 || packet[7] != revision
                || packet[16] > (byte)BelloShopState.RefuseService || packet[18] > 63
                || packet[19] > MaxClipBytes || packet[22] > MaxPrices || packet[23] != 0
                || packet.Length != ReactionHeader + packet[19] + packet[22] * PriceSize) return false;
            BelloReactionFrame candidate = new BelloReactionFrame {
                Shop = BitConverter.ToInt32(packet, 12), Sequence = BitConverter.ToUInt32(packet, 8),
                State = (BelloShopState)packet[16], HitCount = packet[17],
                FsmEnabled = (packet[18] & 1) != 0, Interactable = (packet[18] & 2) != 0,
                CatActive = (packet[18] & 4) != 0, EmptyFutureShops = (packet[18] & 8) != 0,
                TeleportCompleted = (packet[18] & 16) != 0, PreventTeleport = (packet[18] & 32) != 0,
                AnimationFrame = BitConverter.ToUInt16(packet, 20), Facing = BitConverter.ToSingle(packet, 24),
                Clip = Encoding.UTF8.GetString(packet, ReactionHeader, packet[19]),
                Prices = new BelloPrice[packet[22]]
            };
            if (candidate.Shop <= 0 || candidate.Sequence == 0
                || float.IsNaN(candidate.Facing) || float.IsInfinity(candidate.Facing)) return false;
            ulong seen = 0;
            for (int index = 0; index < candidate.Prices.Length; index++)
            {
                int offset = ReactionHeader + packet[19] + index * PriceSize;
                byte slot = packet[offset], flags = packet[offset + 1];
                if (slot >= MaxPrices || (seen & (1UL << slot)) != 0 || flags > 3) return false;
                seen |= 1UL << slot;
                candidate.Prices[index] = new BelloPrice { Index = slot, Locked = (flags & 1) != 0,
                    Current = BitConverter.ToInt32(packet, offset + 2),
                    Override = (flags & 2) != 0 ? (int?)BitConverter.ToInt32(packet, offset + 6) : null };
            }
            frame = candidate;
            return true;
        }
    }
}
