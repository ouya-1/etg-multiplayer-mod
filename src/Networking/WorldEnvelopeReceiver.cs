namespace EtgMultiplayer
{
    internal enum WorldEnvelopeStatus { Invalid, Complete, NeedsOwnedInner }

    internal static class WorldEnvelopeReceiver
    {
        internal static bool Accepts(byte opcode, byte scope)
        {
            TransportOpcodePolicy policy;
            return (scope == WireProtocol.ScopeRun || scope == WireProtocol.ScopeFloor)
                && EtgMultiplayerTransportPolicy.TryGet(opcode, out policy);
        }

        internal static bool IsComplete(byte[] data, int offset, int length)
        {
            WireEnvelope envelope;
            int batchCount;
            return Read(data, offset, length, null, out envelope, out batchCount) == WorldEnvelopeStatus.Complete;
        }

        internal static WorldEnvelopeStatus Read(byte[] data, int offset, int length,
            StateFrameCoalesceWire.CoalescedSubPacket[] slices, out WireEnvelope envelope, out int batchCount, bool associatedPeer = false)
        {
            batchCount = 0;
            string error;
            if (!EnvelopeCodec.TryRead(data, offset, length, out envelope, out error)) return WorldEnvelopeStatus.Invalid;
            int innerOffset = envelope.InnerOffset, innerLength = envelope.InnerLength;
            byte innerType = data[innerOffset + 4];
            if (!Accepts(innerType, envelope.Scope)) return WorldEnvelopeStatus.Invalid;

            bool valid;
            if (ShotRecordLayout.IsPackedAt(data, innerOffset, innerLength, innerType))
                valid = ShotRecordLayout.IsCompleteAt(data, innerOffset, innerLength, innerType);
            else if (innerType == WireProtocol.MsgEnemyHitBatchAck)
                valid = EnemyHitBatchAckWire.ValidRange(data, innerOffset, innerLength);
            else if (innerType == StateFrameCoalesceWire.Message && slices != null)
                valid = StateFrameCoalesceWire.TryUnpackSlices(data, innerOffset, innerLength, slices, out batchCount);
            else if (associatedPeer && innerType == CompatBeamMeshWire.MsgPlayerMesh && innerLength > 20 && data[innerOffset+20] == 5)
            {
                byte checkedOpcode;
                valid = envelope.Scope == WireProtocol.ScopeFloor
                    && PacketValidationDispatcher.TryReadPacketOpcode(data, innerOffset, innerLength, out checkedOpcode)
                    && CompatBeamMeshWire.IsAssociatedShape(data, innerOffset, innerLength, WireProtocol.Revision, true);
            }
            else if (!PacketValidationDispatcher.TryValidatePacketRange(data, innerOffset, innerLength, out valid))
                return WorldEnvelopeStatus.NeedsOwnedInner;
            return valid ? WorldEnvelopeStatus.Complete : WorldEnvelopeStatus.Invalid;
        }
    }
}
