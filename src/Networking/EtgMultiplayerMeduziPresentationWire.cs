using System;

namespace EtgMultiplayer
{
    // #84: independent Meduzi presentation, never a tail on the generic boss record.
    // State 32B: magic/type/reserved/revision/flags, sequence, enemy, visual flags,
    // underwater state, shadow alpha, crawl sprite/rotation, reserved.
    // Event 40B: stone distortion. Projectile 56B: network id/kind/reset plus bounded UV/arc values.
    // Revision 139: additive #84 state/event/projectile types. The 0xC5 opcode remains retired.
    public static class MeduziPresentationWire
    {
        public const byte StateMessage = 0xCA;
        public const byte EventMessage = 0xCB;
        public const byte ProjectileMessage = 0xCC;
        public const byte AnimationMessage = 0xCD;
        public const uint Magic = 0x4d475445; // on-wire ASCII ETGM, little-endian read as uint
        public const int StateSize = 32;
        public const int EventSize = 40;
        public const byte GunHand = 1, Transparency = 2, Outline = 4, Shadow = 8;
        public const byte Crawl = 16, CrawlSprite = 32;
        public const byte StateFlags = GunHand | Transparency | Outline | Shadow | Crawl | CrawlSprite;
        public const byte StoneDistortion = 1;
        public const byte ProjectileUv = 1, ProjectileArc = 2;
        public const int ProjectileSize = 56;
        public const int AnimationSize = 24;
        public const byte UnderwaterDisappear = 1, UnderwaterReappear = 2, UnityAnimation = 3;
        // Body events carry a hash of the actual AIAnimator name in bytes 20..23.
        // They are resolved against the client's authored animation resources, never against bullet names.
        public const byte BodyCancelled = 4, BodyFinished = 5, BodyEnd = 6;
        public const byte BodyFacing = 7, BodyIdleOverride = 8, BodyMoveOverride = 9;
        public const byte VfxPlay = 10, VfxStop = 11;

        private static uint U32(byte[] data, int at) { return BitConverter.ToUInt32(data, at); }
        private static float F32(byte[] data, int at) { return BitConverter.ToSingle(data, at); }
        private static bool Finite(float value, float bound)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && Math.Abs(value) <= bound;
        }
        private static bool Header(byte[] data, int size, byte type, byte revision)
        {
            return HeaderRange(data, 0, data == null ? 0 : data.Length, size, type, revision);
        }

        private static bool HeaderRange(byte[] data, int packetOffset, int packetLength, int size, byte type, byte revision)
        {
            return data != null && packetLength == size && U32(data, packetOffset + 0) == WireProtocol.Magic
                && data[packetOffset + 4] == type && data[packetOffset + 5] == 0 && data[packetOffset + 6] == 0 && data[packetOffset + 7] == revision
                && U32(data, packetOffset + 8) != 0;
        }
        public static bool ValidState(byte[] data, byte revision)
        {
            return ValidStateRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidStateRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (!HeaderRange(data, packetOffset, packetLength, StateSize, StateMessage, revision)) return false;
            if ((data[packetOffset + 14] & ~StateFlags) != 0 || data[packetOffset + 15] > 3 || data[packetOffset + 5] != 0 || data[packetOffset + 6] != 0) return false;
            int sprite = BitConverter.ToInt32(data, packetOffset + 20);
            if (sprite < -1 || (data[packetOffset + 14] & CrawlSprite) != 0 && sprite < 0) return false;
            return Finite(F32(data, packetOffset + 16), 1f) && F32(data, packetOffset + 16) >= 0f
                && Finite(F32(data, packetOffset + 24), 10000f) && U32(data, packetOffset + 28) == 0;
        }
        internal struct ProjectileVisual
        {
            internal uint Id, Sequence;
            internal byte Kind, Reset;
            internal float OffsetOrCenterX, CenterY, Velocity, Radius, StartAngle, EndAngle;
        }

        internal static bool TryReadProjectile(byte[] data, byte revision, out ProjectileVisual visual)
        {
            visual = new ProjectileVisual();
            if (!ValidProjectile(data, revision)) return false;
            visual.Sequence = U32(data, 8);
            visual.Id = U32(data, 12);
            visual.Kind = data[16];
            visual.Reset = data[17];
            visual.OffsetOrCenterX = F32(data, 20);
            if (visual.Kind == ProjectileArc)
            {
                visual.CenterY = F32(data, 24);
                visual.Velocity = F32(data, 28);
                visual.Radius = F32(data, 32);
                visual.StartAngle = F32(data, 36);
                visual.EndAngle = F32(data, 40);
            }
            return true;
        }

        public static bool ValidProjectile(byte[] data, byte revision)
        {
            return ValidProjectileRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidProjectileRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (!HeaderRange(data, packetOffset, packetLength, ProjectileSize, ProjectileMessage, revision) || U32(data, packetOffset + 12) == 0) return false;
            if ((data[packetOffset + 16] != ProjectileUv && data[packetOffset + 16] != ProjectileArc) || data[packetOffset + 17] > 1 || data[packetOffset + 18] != 0 || data[packetOffset + 19] != 0
                || U32(data, packetOffset + 52) != 0) return false;
            for (int at = 20; at < 52; at += 4) if (!Finite(F32(data, packetOffset + at), 10000f)) return false;
            if (data[packetOffset + 16] == ProjectileUv) return F32(data, packetOffset + 20) >= -10000f;
            return F32(data, packetOffset + 28) > 0f && F32(data, packetOffset + 28) <= 256f && F32(data, packetOffset + 44) >= 0f
                && F32(data, packetOffset + 48) >= 0f && F32(data, packetOffset + 48) <= 3600f;
        }

        public static bool ValidAnimation(byte[] data, byte revision)
        {
            return ValidAnimationRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidAnimationRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            return HeaderRange(data, packetOffset, packetLength, AnimationSize, AnimationMessage, revision)
                && data[packetOffset + 14] == UnityAnimation && ValidAnimationFieldsRange(data, packetOffset, packetLength);
        }

        public static bool ValidAnimationCommand(byte[] data, byte revision)
        {
            return ValidAnimationCommandRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        private static bool ValidAnimationCommandRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            return HeaderRange(data, packetOffset, packetLength, AnimationSize, EventMessage, revision)
                && data[packetOffset + 14] != UnityAnimation && ValidAnimationFieldsRange(data, packetOffset, packetLength);
        }

        private static bool ValidAnimationFields(byte[] data)
        {
            return ValidAnimationFieldsRange(data, 0, data == null ? 0 : data.Length);
        }

        private static bool ValidAnimationFieldsRange(byte[] data, int packetOffset, int packetLength)
        {
            if (data[packetOffset + 14] < 1 || data[packetOffset + 14] > VfxStop
                || data[packetOffset + 15] > 3 || !Finite(F32(data, packetOffset + 16), 10000f)) return false;
            if (data[packetOffset + 14] <= UnityAnimation)
                return U32(data, packetOffset + 20) == 0 && F32(data, packetOffset + 16) >= 0f && F32(data, packetOffset + 16) <= 120f
                    && (data[packetOffset + 14] != UnityAnimation || data[packetOffset + 15] >= 1);
            if (data[packetOffset + 14] == BodyCancelled || data[packetOffset + 14] == BodyFinished)
                return U32(data, packetOffset + 20) != 0 && data[packetOffset + 15] <= 2 && F32(data, packetOffset + 16) == 0f;
            if (data[packetOffset + 14] == BodyEnd) return data[packetOffset + 15] == 0 && F32(data, packetOffset + 16) == 0f;
            if (data[packetOffset + 14] == BodyFacing) return data[packetOffset + 15] <= 1 && U32(data, packetOffset + 20) == 0;
            if (data[packetOffset + 14] == VfxPlay || data[packetOffset + 14] == VfxStop)
                return data[packetOffset + 15] == 0 && F32(data, packetOffset + 16) == 0f && U32(data, packetOffset + 20) != 0;
            return data[packetOffset + 15] == 0 && F32(data, packetOffset + 16) == 0f;
        }

        public static bool ValidEvent(byte[] data, byte revision)
        {
            return ValidEventRange(data, 0, data == null ? 0 : data.Length, revision);
        }

        internal static bool ValidEventRange(byte[] data, int packetOffset, int packetLength, byte revision)
        {
            if (data != null && packetLength == AnimationSize) return ValidAnimationCommandRange(data, packetOffset, packetLength, revision);
            if (!HeaderRange(data, packetOffset, packetLength, EventSize, EventMessage, revision)) return false;
            if (data[packetOffset + 14] != StoneDistortion || data[packetOffset + 15] != 0) return false;
            for (int at = 16; at < 40; at += 4)
                if (!Finite(F32(data, packetOffset + at), 10000f)) return false;
            return F32(data, packetOffset + 16) > 0f && F32(data, packetOffset + 16) <= 30f
                && F32(data, packetOffset + 28) >= 0f && F32(data, packetOffset + 28) <= 1f
                && F32(data, packetOffset + 32) > 0f && F32(data, packetOffset + 32) <= 1f
                && F32(data, packetOffset + 36) > 0f && F32(data, packetOffset + 36) <= 128f;
        }
    }
}
