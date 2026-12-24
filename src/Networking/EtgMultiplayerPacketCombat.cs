using System;

namespace EtgMultiplayer
{
    using Port = EtgMultiplayerPlugin.CombatPacketAccess;

    // The caller has already checked the common header and range.
    internal static class CombatPacketRules
    {
        internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
            bool whole, bool shape, out bool valid)
        {
            switch (opcode)
            {
                case ProjectileDescriptorWire.MsgEnemyTerminalDefinition:
                    ushort owner;
                    uint catalog, fingerprint;
                    ProjectileDescriptorWire.DescriptorError descriptorError;
                    valid = ProjectileDescriptorWire.ValidateTerminalDefinitionRange(data, offset, length,
                        WireProtocol.Revision, out owner, out catalog, out fingerprint, out descriptorError);
                    return true;
                case ProjectileDescriptorCatalog.MsgTemplateCatalogRequest:
                    valid = length == ProjectileDescriptorCatalog.RequestSize && data[offset + 5] == WireProtocol.Revision;
                    return true;
                case ProjectileDescriptorCatalog.MsgTemplateCatalog:
                    valid = ProjectileDescriptorCatalog.ValidateCatalogShape(data, offset, length, WireProtocol.Revision);
                    return true;
                case Port.MsgEnemyHit:
                    valid = IsCompleteEnemyHit(data, offset, length);
                    return true;
                case Port.MsgEnemyHitAck:
                    valid = EnemyHitBatchAckWire.ValidSingle(data, offset, length);
                    return true;
                case Port.MsgProjectileContact:
                case Port.MsgProjectileContactAck:
                    valid = length >= Port.PacketSize;
                    return true;
                case InstantSlowWire.Message:
                    valid = InstantSlowWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BlackHolePresentationWire.StateMessage:
                case BlackHolePresentationWire.EndMessage:
                    valid = BlackHolePresentationWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                // Packed 0x30/0x77 are admitted only by the world envelope, never here.
                case Port.MsgProjectileSnapshot:
                    valid = ShotRecordLayout.IsCompleteProjectileAt(data, offset, length);
                    return true;
                case Port.MsgProjectileRemove:
                    valid = IsCompleteProjectileRemoveRange(data, offset, length);
                    return true;
                case InstantSingleVisualWire.Message:
                    valid = InstantSingleVisualWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                // Shape must decline both: envelope preparation owns 0x39 and borrows 0x3A.
                case WireProtocol.MsgEnemyHitBatch:
                    if (shape) break;
                    valid = ValidateEnemyHitBatchPacket(PacketInput.Exact(data, offset, length));
                    return true;
                case WireProtocol.MsgEnemyHitBatchAck:
                    if (shape) break;
                    valid = EnemyHitBatchAckWire.ValidRange(data, offset, length);
                    return true;
                case CompatAttachedVfxWire.Message:
                    valid = CompatAttachedVfxWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case CompatProjectileImpactVfxWire.Message:
                    CompatProjectileImpactVfxEvent impact;
                    valid = CompatProjectileImpactVfxWire.TryReadRange(data, offset, length, WireProtocol.Revision, out impact);
                    return true;
                case CompatExploderVfxWire.Message:
                    CompatExploderVfxWire.Frame explosion;
                    valid = CompatExploderVfxWire.TryReadRange(data, offset, length, WireProtocol.Revision, out explosion);
                    return true;
                case CompatPersistentVisualWire.Message:
                    valid = CompatPersistentVisualWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case CompatWorldPointVfxWire.Message:
                    valid = CompatWorldPointVfxWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case ProjectileDestroyAudioWire.Message:
                    valid = ProjectileDestroyAudioWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BigShotgunWire.Message:
                    valid = BigShotgunWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case RocketPacketWire.State:
                case RocketPacketWire.End:
                    valid = RocketPacketWire.IsComplete(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case RocketPacketWire.Ack:
                    valid = length == Port.PacketSize;
                    return true;
                case Port.MsgPlayerShots:
                case Port.MsgPlayerShotEnds:
                    valid = PlayerShotShapeWire.IsComplete(data, opcode == Port.MsgPlayerShotEnds, offset, length, Port.MaxPeers);
                    return true;
                case Port.MsgPlayerMesh:
                    valid = CompatBeamMeshWire.IsCompleteShape(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case Port.MsgPlayerMeshEnds:
                    int count = data[offset + 6];
                    valid = count > 0 && count <= 240 && data[offset + 7] == WireProtocol.Revision && length == 8 + count * 4;
                    return true;
                case Port.MsgBlankUsed:
                    valid = length >= Port.BlankDatagramSize && data[offset + 7] == WireProtocol.Revision
                        && length == Math.Max(Port.BlankDatagramSize,
                            Port.BlankCapabilityIdsOffset + data[offset + Port.BlankCapabilityCountOffset] * 4);
                    return true;
                case Port.MsgBlankAck:
                    valid = length == 16 && data[offset + 7] == WireProtocol.Revision && data[offset + 6] <= 2;
                    return true;
                case EnemyLaserWire.MsgEnemyLaser:
                    valid = EnemyLaserWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case DaggerReticleWire.Message:
                    valid = DaggerReticleWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MimicBeamWire.Message:
                    // Whole decodes a frame; even an exact-array Slice only validates a fragment.
                    valid = whole
                        ? MimicBeamWire.Valid(PacketInput.Exact(data, offset, length), WireProtocol.Revision)
                        : MimicBeamWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case AuthoredAudioDeliveryWire.Message:
                case AuthoredAudioDeliveryWire.AckMessage:
                    valid = AuthoredAudioDeliveryWire.Validate(data, offset, length, WireProtocol.Revision);
                    return true;
                case ProjectileReflectionTransportWire.Message:
                    valid = ProjectileReflectionTransportWire.Validate(data, offset, length);
                    return true;
                case GhostShotWire.MsgGhostShotIntent:
                case GhostShotWire.MsgGhostShotState:
                case GhostShotWire.MsgGhostShotEnd:
                    valid = GhostShotWire.ValidateShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case ChallengeFriendlyFireWire.Message:
                    valid = ChallengeFriendlyFireWire.IsCompleteSlice(PacketInput.Slice(data, offset, length),
                        Port.Magic, WireProtocol.Revision);
                    return true;
                case WireProtocol.MsgBlankBossCap:
                    valid = length == WireProtocol.BlankBossCapPacketSize && data[offset + 7] == WireProtocol.Revision
                        && data[offset + 5] == 0 && data[offset + 6] == 0;
                    return true;
            }
            valid = false;
            return false;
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

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        internal static bool ValidateEnemyHitBatchPacket(byte[] data)
        {
            if (data == null || data.Length < 8 || data.Length > WireProtocol.MaxInnerPayload
                || BitConverter.ToUInt32(data, 0) != WireProtocol.Magic || data[4] != WireProtocol.MsgEnemyHitBatch
                || data[6] == 0 || data[6] > 32 || data[7] != WireProtocol.Revision
                || data[5] == 0 || data[5] > Port.MaxPeers) return false;
            int cursor = 8;
            for (int record = 0; record < data[6]; record++)
            {
                if (cursor >= data.Length) return false;
                int length = data[cursor++];
                if ((length != 32 && length != 36 && length != 52) || cursor + length > data.Length) return false;
                PacketSlice hit = PacketInput.Slice(data, cursor, length);
                if (hit[4] != Port.MsgEnemyHit || hit[5] != data[5] || hit.ReadUInt32(0) != WireProtocol.Magic
                    || !IsCompleteEnemyHit(data, cursor, length)
                    || hit[7] > Port.MaxDamageCategory || hit.ReadUInt32(12) == 0
                    || !IsFinite(hit.ReadSingle(20)) || !IsFinite(hit.ReadSingle(24))) return false;
                int flags = hit[6] & 0xFC;
                bool force = (flags & Port.EnemyHitNativePlayerSword) != 0 || flags == Port.EnemyHitInstantSingle;
                bool extended = flags == Port.EnemyHitDevolver || flags == Port.EnemyHitFreeze
                    || flags == Port.EnemyHitWolf || flags == Port.EnemyHitNativePlayerExplosion;
                if (force ? length != 36 || !IsFinite(hit.ReadSingle(32)) : !extended && length != 32) return false;
                float damage = hit.ReadSingle(16);
                if (!IsFinite(damage) || damage < 0f || damage > 1000000f
                    || (damage == 0f && flags != Port.EnemyHitDevolver && flags != Port.EnemyHitFreeze
                        && flags != Port.EnemyHitWolf && flags != Port.EnemyHitNativeBlueGuon && flags != Port.EnemyHitInstantSingle
                        && !(flags == Port.EnemyHitNativePlayerExplosion && length == 52))) return false;
                cursor += length;
            }
            return cursor == data.Length;
        }

        private static bool IsCompleteEnemyHit(byte[] data, int offset, int length)
        {
            if (length < 32) return false;
            PacketSlice packet = PacketInput.Slice(data, offset, length);
            switch (packet[6] & 0xFC)
            {
                case Port.EnemyHitInstantSingle:
                    return length == 36 && IsFinite(packet.ReadSingle(32));
                case Port.EnemyHitBlackHoleNova:
                case Port.EnemyHitNativeBlueGuon:
                    return length == 32;
                case Port.EnemyHitWolf:
                    return length == 32 || (length == 52 && packet[32] == 8
                        && packet[33] == 0 && packet[34] == 0 && packet[35] == 0);
                case Port.EnemyHitNativePlayerExplosion:
                    return length == 32 || (length == 52 && packet[32] == 1
                        && FreezeHitWire.IsValid(data, offset, length));
                case Port.EnemyHitFreeze:
                    return FreezeHitWire.IsValid(data, offset, length);
                case Port.EnemyHitDevolver:
                    return length >= 48 && length <= WireProtocol.MaxInnerPayload && (length - 32) % 16 == 0;
                default:
                    return (packet[6] & Port.EnemyHitNativePlayerSword) == 0 || length >= 36;
            }
        }
    }
}
