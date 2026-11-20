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
            return data != null && data.Length == size && U32(data, 0) == WireProtocol.Magic
                && data[4] == type && data[5] == 0 && data[6] == 0 && data[7] == revision
                && U32(data, 8) != 0;
        }
        public static bool ValidState(byte[] data, byte revision)
        {
            if (!Header(data, StateSize, StateMessage, revision)) return false;
            if ((data[14] & ~StateFlags) != 0 || data[15] > 3 || data[5] != 0 || data[6] != 0) return false;
            int sprite = BitConverter.ToInt32(data, 20);
            if (sprite < -1 || (data[14] & CrawlSprite) != 0 && sprite < 0) return false;
            return Finite(F32(data, 16), 1f) && F32(data, 16) >= 0f
                && Finite(F32(data, 24), 10000f) && U32(data, 28) == 0;
        }
        public static bool ValidProjectile(byte[] data, byte revision)
        {
            if (!Header(data, ProjectileSize, ProjectileMessage, revision) || U32(data, 12) == 0) return false;
            if ((data[16] != ProjectileUv && data[16] != ProjectileArc) || data[17] > 1 || data[18] != 0 || data[19] != 0
                || U32(data, 52) != 0) return false;
            for (int at = 20; at < 52; at += 4) if (!Finite(F32(data, at), 10000f)) return false;
            if (data[16] == ProjectileUv) return F32(data, 20) >= -10000f;
            return F32(data, 28) > 0f && F32(data, 28) <= 256f && F32(data, 44) >= 0f
                && F32(data, 48) >= 0f && F32(data, 48) <= 3600f;
        }

        public static bool ValidAnimation(byte[] data, byte revision)
        {
            return Header(data, AnimationSize, AnimationMessage, revision)
                && data[14] == UnityAnimation && ValidAnimationFields(data);
        }

        public static bool ValidAnimationCommand(byte[] data, byte revision)
        {
            return Header(data, AnimationSize, EventMessage, revision)
                && data[14] != UnityAnimation && ValidAnimationFields(data);
        }

        private static bool ValidAnimationFields(byte[] data)
        {
            if (data[14] < 1 || data[14] > VfxStop
                || data[15] > 3 || !Finite(F32(data, 16), 10000f)) return false;
            if (data[14] <= UnityAnimation)
                return U32(data, 20) == 0 && F32(data, 16) >= 0f && F32(data, 16) <= 120f
                    && (data[14] != UnityAnimation || data[15] >= 1);
            if (data[14] == BodyCancelled || data[14] == BodyFinished)
                return U32(data, 20) != 0 && data[15] <= 2 && F32(data, 16) == 0f;
            if (data[14] == BodyEnd) return data[15] == 0 && F32(data, 16) == 0f;
            if (data[14] == BodyFacing) return data[15] <= 1 && U32(data, 20) == 0;
            if (data[14] == VfxPlay || data[14] == VfxStop)
                return data[15] == 0 && F32(data, 16) == 0f && U32(data, 20) != 0;
            return data[15] == 0 && F32(data, 16) == 0f;
        }

        public static bool ValidEvent(byte[] data, byte revision)
        {
            if (data != null && data.Length == AnimationSize) return ValidAnimationCommand(data, revision);
            if (!Header(data, EventSize, EventMessage, revision)) return false;
            if (data[14] != StoneDistortion || data[15] != 0) return false;
            for (int at = 16; at < 40; at += 4)
                if (!Finite(F32(data, at), 10000f)) return false;
            return F32(data, 16) > 0f && F32(data, 16) <= 30f
                && F32(data, 28) >= 0f && F32(data, 28) <= 1f
                && F32(data, 32) > 0f && F32(data, 32) <= 1f
                && F32(data, 36) > 0f && F32(data, 36) <= 128f;
        }
    }
}
