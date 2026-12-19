namespace EtgMultiplayer
{
    // Called after the entry's minimum header and range checks.
    internal static class PacketActors
    {
        internal static bool TryValidate(byte[] data, int offset, int length, byte opcode,
            PacketEntry entry, out bool valid)
        {
            switch (opcode)
            {
                case EnemySnapWire.Message:
                    valid = EnemySnapWire.IsCompleteRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case ActorPacketWire.MsgEnemyRemove:
                    valid = ValidEnemyRemove(data, offset, length, data[offset + 6]);
                    return true;
                case ActorPacketWire.MsgEnemySpawn:
                    valid = length >= 9 && data[offset + 8] > 0 && length >= 9 + data[offset + 8];
                    return true;
                case ActorPacketWire.MsgEnemyRequest:
                    valid = length >= 8 + 2 * data[offset + 6];
                    return true;
                case DeathStreamWire.MsgEnemyDeath:
                    valid = length == DeathStreamWire.DeathHeaderSize + DeathStreamWire.DeathRecordSize * data[offset + 6]
                        + DeathStreamWire.StreamSeqSize;
                    return true;
                case EnemyShardFxWire.Message:
                    valid = EnemyShardFxWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyChildAnimationWire.Message:
                    valid = EnemyChildAnimationWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyTransmogrifyWire.Message:
                    valid = EnemyTransmogrifyWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BabyDragunWire.MsgBabyDragunPose:
                    valid = BabyDragunWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case ActorPacketWire.MsgBossState:
                    valid = IsCompleteBossState(length, data[offset + 6], data[offset + 7]);
                    return true;
                case ActorPacketWire.MsgBossAssembly:
                    valid = length == ActorPacketWire.BossAssemblyPacketSize && data[offset + 7] == WireProtocol.Revision;
                    return true;
                case ActorPacketWire.MsgBossAssemblyAck:
                    valid = length == WireProtocol.BasePacketSize;
                    return true;
                case EnemyStatusWire.Message:
                    valid = EnemyStatusWire.Validate(PacketInput.Slice(data, offset, length));
                    return true;
                case JammedRules.MsgAssign:
                    valid = JammedRules.IsAssignShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case JammedRules.MsgState:
                    valid = JammedRules.IsStateShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case LordOfTheJammedRules.MsgPulse:
                    valid = LordOfTheJammedRules.IsPulseShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case LordOfTheJammedRules.MsgState:
                    valid = LordOfTheJammedRules.IsStateShapeSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case DeathStreamWire.MsgDeathAck:
                    valid = length == DeathStreamWire.AckSize && data[offset + 7] == WireProtocol.Revision;
                    return true;
                case BossPartsWire.MsgBossParts:
                    valid = BossPartsWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BossChildrenWire.MsgBossChildren:
                    valid = BossChildrenWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BossDeathViewWire.MsgBossDeathView:
                    valid = BossDeathViewWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BeholsterChargeWire.Message:
                    valid = BeholsterChargeWire.ValidRange(data, offset, length, WireProtocol.Revision, opcode);
                    return true;
                case EnemyExplosionWire.Message:
                    valid = EnemyExplosionWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case StatueEyeWire.Message:
                    // Whole includes the authored variant check; Slice/Shape retain their own variant route.
                    if (entry == PacketEntry.Whole)
                    {
                        valid = StatueEyeWire.Valid(PacketInput.Exact(data, offset, length), WireProtocol.Revision);
                        return true;
                    }
                    var slice = new PacketSlice(data, offset, length);
                    valid = slice.Length > 5 && (slice[5] == StatueTrailWire.Variant
                        ? StatueTrailWire.ValidChunkRange(data, offset, length, WireProtocol.Revision)
                        : BeholsterChargeWire.ValidRange(data, offset, length, WireProtocol.Revision, opcode, true));
                    return true;
                case GullOutroWire.Message:
                    valid = GullOutroWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BashelliskDeathWire.Message:
                    // Only Whole updates the legacy rejection diagnostic.
                    if (entry == PacketEntry.Whole)
                    {
                        valid = BashelliskDeathWire.Valid(PacketInput.Exact(data, offset, length), WireProtocol.Revision);
                        return true;
                    }
                    valid = BashelliskDeathWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case DragunIntroWire.Message:
                    valid = DragunIntroWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MineFlayerTrailWire.Message:
                    // Preserve the original whole-frame validator and borrowed-range entry.
                    if (entry == PacketEntry.Whole)
                    {
                        valid = MineFlayerTrailWire.Validate(PacketInput.Exact(data, offset, length), WireProtocol.Revision);
                        return true;
                    }
                    valid = MineFlayerTrailWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case CannonbalrogSmokeWire.Message:
                    // Preserve the original whole-frame validator and borrowed-range entry.
                    if (entry == PacketEntry.Whole)
                    {
                        valid = CannonbalrogSmokeWire.Validate(PacketInput.Exact(data, offset, length), WireProtocol.Revision);
                        return true;
                    }
                    valid = CannonbalrogSmokeWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case DemonWallDeathWire.Message:
                    valid = DemonWallDeathWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyHealthWire.Message:
                    valid = EnemyHealthWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemySubPartsWire.Message:
                    valid = EnemySubPartsWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyChildAnimWire.Message:
                    valid = EnemyChildAnimWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyChildPoseWire.Message:
                    valid = EnemyChildPoseWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MeduziCorpseWire.Message:
                    valid = MeduziCorpseWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MeduziPresentationWire.StateMessage:
                    valid = MeduziPresentationWire.ValidStateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MeduziPresentationWire.EventMessage:
                    valid = MeduziPresentationWire.ValidEventRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MeduziPresentationWire.ProjectileMessage:
                    valid = MeduziPresentationWire.ValidProjectileRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case MeduziPresentationWire.AnimationMessage:
                    valid = MeduziPresentationWire.ValidAnimationRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BulletKingToadieWire.Message:
                    valid = BulletKingToadieWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BossMusicWire.Message:
                    valid = BossMusicWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BossActorVisualWire.Message:
                    valid = BossActorVisualWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyVfxWire.Message:
                    valid = EnemyVfxWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyChildAnimatorWire.Message:
                    valid = EnemyChildAnimatorWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyDeathDropWire.Message:
                    valid = EnemyDeathDropWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case EnemyFormWire.Message:
                    valid = EnemyFormWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case TreadnaughtPresentationWire.Message:
                    valid = TreadnaughtPresentationWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case BossDialogueWire.Message:
                    valid = BossDialogueWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case StatusCrystalsWire.Message:
                    valid = StatusCrystalsWire.ValidateRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case GripMasterBanishWire.Message:
                    valid = length == GripMasterBanishWire.Size;
                    return true;
                case FuselierTrapWire.Message:
                    valid = FuselierTrapWire.ValidSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case BabyDragunWire.Message:
                    valid = BabyDragunWire.ValidRange(data, offset, length, WireProtocol.Revision);
                    return true;
                case DoorLordSceneWire.Message:
                    DoorLordSceneWire.Frame frame;
                    valid = DoorLordSceneWire.TryReadSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision, out frame);
                    return true;
                case HelicopterDeathWire.Message:
                    valid = HelicopterDeathWire.ValidSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case LichCosmicWire.Message:
                    valid = LichCosmicWire.ValidSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                case ReinforcementVfxWire.Message:
                    valid = ReinforcementVfxWire.ValidSlice(PacketInput.Slice(data, offset, length), WireProtocol.Revision);
                    return true;
                default:
                    valid = false;
                    return false;
            }
        }

        private static bool IsCompleteBossState(int length, int count, byte revision)
        {
            return length >= 12 && count <= 12 && revision == WireProtocol.Revision
                && length == 12 + count * ActorPacketWire.BossRecordSize;
        }

        private static bool ValidEnemyRemove(byte[] data, int offset, int length, int count)
        {
            if (length != 8 + 3 * count) return false;
            for (int record = 0; record < count; record++)
            {
                byte flags = data[offset + 10 + 3 * record];
                if (flags != ActorPacketWire.DeathFlagsSilentRetire
                    && (flags & ~(byte)(3 | ActorPacketWire.DeathFlagsDisplacerImage)) != 0) return false;
            }
            return true;
        }
    }
}
