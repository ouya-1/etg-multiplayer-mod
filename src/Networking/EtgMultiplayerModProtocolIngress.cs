#if !ETGM_DIFFICULTY_OFFLINE_TEST
using System;

namespace EtgMultiplayer
{
    internal sealed class ProtocolIngressRoutes
    {
        internal interface IPort
        {
            bool TryHandleControl(byte type, byte[] data);
            bool TryDownProgressAndActors(byte type, byte[] data, PeerHandle from);
            bool TryDownProjectilesAndEconomy(byte type, byte[] data, PeerHandle from);
            bool TryDownBossEffects(byte type, byte[] data);
            bool TryDownPlayerPresentation(byte type, byte[] data);
            bool TryDownSceneAndRoom(byte type, byte[] data, PeerHandle from);
            bool TryDownActionsAndCorpses(byte type, byte[] data, PeerHandle from);
            bool TryDownEnemyAndChallenge(byte type, byte[] data);
            bool TryDownRunAndEquipment(byte type, byte[] data, PeerHandle from);
            void RejectBatch();
            bool CanBorrowEnvelopeInner(byte opcode);
            bool ProfileEnabled { get; }
            long ElapsedTicks { get; }
            void DispatchClientWorldPacket(byte[] data, PeerHandle source);
            void HandleClientWorldPacket(byte[] data, PeerHandle source);
            void ProfileCoalescedChild(byte opcode, long ticks);
        }

        private readonly EtgMultiplayerIngressState ingressState = new EtgMultiplayerIngressState();
        internal StateFrameCoalesceWire.CoalescedSubPacket[] UnpackScratch
        {
            get { return ingressState.UnpackScratch; }
        }

        internal void HandleWorldPacket<Port>(Port port, byte[] data, PeerHandle from) where Port : struct, IPort
        {
            byte type = data[4];
            if (port.TryHandleControl(type, data)) return;
            if (type == StateFrameCoalesceWire.Message)
            {
                HandleStateCoalescedBatch(port, data, from, true);
                return;
            }

            if (port.TryDownProgressAndActors(type, data, from)) return;
            if (port.TryDownProjectilesAndEconomy(type, data, from)) return;
            if (port.TryDownBossEffects(type, data)) return;
            if (port.TryDownPlayerPresentation(type, data)) return;
            if (port.TryDownSceneAndRoom(type, data, from)) return;
            if (port.TryDownActionsAndCorpses(type, data, from)) return;
            if (port.TryDownEnemyAndChallenge(type, data)) return;
            port.TryDownRunAndEquipment(type, data, from);
        }

        internal void HandleStateCoalescedBatch<Port>(Port port, byte[] data, PeerHandle source, bool clientReceiving) where Port : struct, IPort
        {
            int count;
            if (!StateFrameCoalesceWire.TryUnpackSlices(data, 0, data.Length, UnpackScratch, out count))
            {
                port.RejectBatch();
                return;
            }
            DispatchStateCoalescedBatch(port, data, source, clientReceiving, count);
        }

        internal void DispatchStateCoalescedBatch<Port>(Port port, byte[] data, PeerHandle source, bool clientReceiving, int count, bool associatedPeer = false) where Port : struct, IPort
        {
            bool profileChildren = port.ProfileEnabled;
            for (int i = 0; i < count; i++)
            {
                StateFrameCoalesceWire.CoalescedSubPacket slice = UnpackScratch[i];
                bool valid;
                bool validated = PacketValidationDispatcher.TryValidatePacketShape(data, slice.Offset, slice.Length, slice.Opcode, out valid);
                if (associatedPeer && slice.Opcode == CompatBeamMeshWire.MsgPlayerMesh && slice.Length > 20 && data[slice.Offset+20] == 5)
                {
                    validated = true;
                    valid = CompatBeamMeshWire.IsAssociatedShape(data, slice.Offset, slice.Length, WireProtocol.Revision, true);
                }
                if (validated && !valid) continue;
                bool borrow = validated && port.CanBorrowEnvelopeInner(slice.Opcode);
                byte[] sub = borrow ? ingressState.RealtimeBuffers[slice.Length] : null;
                if (sub == null)
                {
                    sub = new byte[slice.Length];
                    if (borrow) ingressState.RealtimeBuffers[slice.Length] = sub;
                }
                Buffer.BlockCopy(data, slice.Offset, sub, 0, slice.Length);
                if (!validated && !PacketValidationDispatcher.IsCompletePacketCore(sub, 0, sub.Length, PacketEntry.Whole)) continue;
                long childStart = profileChildren ? port.ElapsedTicks : 0L;
                if (clientReceiving) port.DispatchClientWorldPacket(sub, source);
                else port.HandleClientWorldPacket(sub, source);
                if (profileChildren) port.ProfileCoalescedChild(slice.Opcode, port.ElapsedTicks - childStart);
            }
        }
    }
}
#endif
