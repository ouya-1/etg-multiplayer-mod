namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private static bool TryValidateBWorldRange(byte[] data, int offset, int length, byte opcode, out bool valid)
        {
            switch (opcode)
            {
                case EnemyLaserWire.MsgEnemyLaser:
                    valid = EnemyLaserWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case DaggerReticleWire.Message:
                    valid = DaggerReticleWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BeholsterChargeWire.Message:
                    valid = BeholsterChargeWire.ValidRange(data, offset, length, ProtocolRevision, opcode);
                    return true;
                case EnemyExplosionWire.Message:
                    valid = EnemyExplosionWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case StatueEyeWire.Message:
                    var slice = new PacketSlice(data, offset, length);
                    valid = slice.Length > 5 && (slice[5] == StatueTrailWire.Variant
                        ? StatueTrailWire.ValidChunkRange(data, offset, length, ProtocolRevision)
                        : BeholsterChargeWire.ValidRange(data, offset, length, ProtocolRevision, opcode, true));
                    return true;
                case GullOutroWire.Message:
                    valid = GullOutroWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case RoomLightingWire.Message:
                    valid = RoomLightingWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case BashelliskDeathWire.Message:
                    valid = BashelliskDeathWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MimicBeamWire.Message:
                    valid = MimicBeamWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case DragunIntroWire.Message:
                    valid = DragunIntroWire.ValidRange(data, offset, length, ProtocolRevision);
                    return true;
                case MineFlayerTrailWire.Message:
                    valid = MineFlayerTrailWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case CannonbalrogSmokeWire.Message:
                    valid = CannonbalrogSmokeWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                case DemonWallDeathWire.Message:
                    valid = DemonWallDeathWire.ValidateRange(data, offset, length, ProtocolRevision);
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }
    }
}
