using System;

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static class PacketCombat
        {
            internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
                PacketEntry entry, out bool valid)
            {
                switch (opcode)
                {
                    case ProjectileDescriptorWire.MsgEnemyTerminalDefinition:
                        ushort owner;
                        uint catalog, fingerprint;
                        ProjectileDescriptorWire.DescriptorError descriptorError;
                        valid = ProjectileDescriptorWire.ValidateTerminalDefinitionRange(data, offset, length,
                            ProtocolRevision, out owner, out catalog, out fingerprint, out descriptorError);
                        return true;
                    case ProjectileDescriptorCatalog.MsgTemplateCatalogRequest:
                        valid = length == ProjectileDescriptorCatalog.RequestSize && data[offset + 5] == ProtocolRevision;
                        return true;
                    case ProjectileDescriptorCatalog.MsgTemplateCatalog:
                        valid = ProjectileDescriptorCatalog.ValidateCatalogShape(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgEnemyHit:
                        valid = IsCompleteEnemyHit(data, offset, length);
                        return true;
                    case MsgEnemyHitAck:
                    case MsgProjectileContact:
                    case MsgProjectileContactAck:
                        valid = length >= PacketSize;
                        return true;
                    case InstantSlowWire.Message:
                        valid = InstantSlowWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgBlackHoleState:
                    case MsgBlackHoleEnd:
                        valid = BlackHolePresentationWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    // Packed 0x30/0x77 are admitted only by the world envelope, never here.
                    case MsgProjectileSnapshot:
                        valid = ShotRecordLayout.IsCompleteProjectileAt(data, offset, length);
                        return true;
                    case MsgProjectileRemove:
                        valid = IsCompleteProjectileRemoveRange(data, offset, length);
                        return true;
                    case MsgInstantSingleVisual:
                        valid = InstantSingleVisualWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    // Shape must decline both: envelope preparation owns 0x39 and borrows 0x3A.
                    case WireProtocol.MsgEnemyHitBatch:
                        if (entry == PacketEntry.Shape) break;
                        valid = ValidateEnemyHitBatchPacket(PacketInput.Exact(data, offset, length));
                        return true;
                    case WireProtocol.MsgEnemyHitBatchAck:
                        if (entry == PacketEntry.Shape) break;
                        valid = ValidateEnemyHitBatchAckRange(data, offset, length);
                        return true;
                    case CompatAttachedVfxWire.Message:
                        valid = CompatAttachedVfxWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgCompatProjectileImpactVfx:
                        CompatProjectileImpactVfxEvent impact;
                        valid = CompatProjectileImpactVfxWire.TryReadRange(data, offset, length, ProtocolRevision, out impact);
                        return true;
                    case CompatExploderVfxWire.Message:
                        CompatExploderVfxWire.Frame explosion;
                        valid = CompatExploderVfxWire.TryReadRange(data, offset, length, ProtocolRevision, out explosion);
                        return true;
                    case MsgCompatPersistentVisual:
                        valid = CompatPersistentVisualWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case CompatWorldPointVfxWire.Message:
                        valid = CompatWorldPointVfxWire.ValidateRange(data, offset, length, ProtocolRevision);
                        return true;
                    case ProjectileDestroyAudioWire.Message:
                        valid = ProjectileDestroyAudioWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case BigShotgunWire.Message:
                        valid = BigShotgunWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MsgRocketState:
                    case MsgRocketEnd:
                        valid = IsCompleteRocketPacketSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case MsgRocketAck:
                        valid = length == PacketSize;
                        return true;
                    case MsgPlayerShots:
                    case MsgPlayerShotEnds:
                        valid = IsCompletePlayerShotPacket(data, opcode == MsgPlayerShotEnds, offset, length);
                        return true;
                    case MsgPlayerMesh:
                        valid = IsCompletePlayerMeshSlice(PacketInput.Slice(data, offset, length));
                        return true;
                    case MsgPlayerMeshEnds:
                        int count = data[offset + 6];
                        valid = count > 0 && count <= 240 && data[offset + 7] == ProtocolRevision && length == 8 + count * 4;
                        return true;
                    case MsgBlankUsed:
                        valid = length >= BlankDatagramSize && data[offset + 7] == ProtocolRevision
                            && length == Math.Max(BlankDatagramSize,
                                BlankCapabilityIdsOffset + data[offset + BlankCapabilityCountOffset] * 4);
                        return true;
                    case MsgBlankAck:
                        valid = length == 16 && data[offset + 7] == ProtocolRevision && data[offset + 6] <= 2;
                        return true;
                    case EnemyLaserWire.MsgEnemyLaser:
                        valid = EnemyLaserWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case DaggerReticleWire.Message:
                        valid = DaggerReticleWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case MimicBeamWire.Message:
                        // Whole decodes a frame; even an exact-array Slice only validates a fragment.
                        valid = entry == PacketEntry.Whole
                            ? MimicBeamWire.Valid(PacketInput.Exact(data, offset, length), ProtocolRevision)
                            : MimicBeamWire.ValidRange(data, offset, length, ProtocolRevision);
                        return true;
                    case AuthoredAudioDeliveryWire.Message:
                    case AuthoredAudioDeliveryWire.AckMessage:
                        valid = AuthoredAudioDeliveryWire.Validate(data, offset, length, ProtocolRevision);
                        return true;
                    case ProjectileReflectionTransportWire.Message:
                        valid = ProjectileReflectionTransportWire.Validate(data, offset, length);
                        return true;
                    case GhostShotWire.MsgGhostShotIntent:
                    case GhostShotWire.MsgGhostShotState:
                    case GhostShotWire.MsgGhostShotEnd:
                        valid = GhostShotWire.ValidateShapeSlice(PacketInput.Slice(data, offset, length), ProtocolRevision);
                        return true;
                    case ChallengeFriendlyFireWire.Message:
                        valid = ChallengeFriendlyFireWire.IsCompleteSlice(PacketInput.Slice(data, offset, length),
                            Magic, ProtocolRevision);
                        return true;
                    case MsgBlankBossCap:
                        valid = length == WireProtocol.BlankBossCapPacketSize && data[offset + 7] == ProtocolRevision
                            && data[offset + 5] == 0 && data[offset + 6] == 0;
                        return true;
                }
                valid = false;
                return false;
            }

            private static bool IsCompleteEnemyHit(byte[] data, int offset, int length)
            {
                if (length < 32) return false;
                PacketSlice packet = PacketInput.Slice(data, offset, length);
                switch (packet[6] & 0xFC)
                {
                    case EnemyHitInstantSingle:
                        return length == 36 && IsFinite(packet.ReadSingle(32));
                    case EnemyHitBlackHoleNova:
                    case EnemyHitNativeBlueGuon:
                        return length == 32;
                    case EnemyHitWolf:
                        return length == 32 || (length == 52 && packet[32] == 8
                            && packet[33] == 0 && packet[34] == 0 && packet[35] == 0);
                    case EnemyHitNativePlayerExplosion:
                        return length == 32 || (length == 52 && packet[32] == 1
                            && FreezeHitPacketValid(data, offset, length));
                    case EnemyHitFreeze:
                        return FreezeHitPacketValid(data, offset, length);
                    case EnemyHitDevolver:
                        return length >= 48 && length <= WireProtocol.MaxInnerPayload && (length - 32) % 16 == 0;
                    default:
                        return (packet[6] & EnemyHitNativePlayerSword) == 0 || length >= 36;
                }
            }
        }
    }
}
