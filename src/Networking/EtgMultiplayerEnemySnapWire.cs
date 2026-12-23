using System;

namespace EtgMultiplayer
{
    /// <summary>
    /// Compact variable-length wire codec and dirty-filter helpers for MsgEnemySnap (0x10).
    /// Header (12 bytes):
    ///   [0..3]  Magic (U32)
    ///   [4]     MsgEnemySnap (0x10)
    ///   [5]     reserved (0)
    ///   [6]     count (U8)
    ///   [7]     ProtocolRevision (U8)
    ///   [8..11] batchSeq (U32) - shared sequence for all enemy records in this datagram
    ///
    /// Per-enemy record (10B base + 0..16B optional tail):
    ///   +0..1   id (U16)
    ///   +2..3   qx (I16, world x * 16)
    ///   +4..5   qy (I16, world y * 16)
    ///   +6      snapFlags (U8)
    ///   +7      clipIdx (U8)
    ///   +8      frameIdx (U8)
    ///   +9      optMask (U8)
    /// Optional tail in ascending bit order:
    ///   bit 0 (0x01): shadowSprite (U8, 1B)  - omitted when 255
    ///   bit 1 (0x02): height (I16 * 256, 2B) - omitted when quantized value == 0
    ///   bit 2 (0x04): gunPose (4B compact)   - omitted when empty
    ///   bit 3 (0x08): beamHold (U8, 1B)      - omitted when 0
    ///   bit 4 (0x10): clipFps (F32, 4B)      - omitted when 0f
    ///   bit 5 (0x20): timeScale (F32, 4B)    - omitted when ~1f
    /// </summary>
    public static class EnemySnapWire
    {
        internal const byte Message = 0x10;
        public const int HeaderSize = 12;
        public const int BaseRecordSize = 10;
        public const int MaxRecordSize = 26;
        public const int LegacyRecordSize = 32;

        public const byte OptShadowSprite = 0x01;
        public const byte OptHeight = 0x02;
        public const byte OptGunPose = 0x04;
        public const byte OptBeamHold = 0x08;
        public const byte OptClipFps = 0x10;
        public const byte OptTimeScale = 0x20;
        public const byte OptDefinedMask = 0x3F;

        public const byte DefaultShadowSprite = 255;
        public const float DefaultTimeScale = 1f;
        public const float HeightQuantScale = 256f;

        public static short QuantizeHeight(float height)
        {
            if (float.IsNaN(height) || float.IsInfinity(height)) return 0;
            float scaled = height * HeightQuantScale;
            if (scaled >= short.MaxValue) return short.MaxValue;
            if (scaled <= short.MinValue) return short.MinValue;
            return (short)Math.Round(scaled);
        }

        public static float DequantizeHeight(short qHeight)
        {
            return qHeight / HeightQuantScale;
        }

        public static byte ComputeOptMask(byte shadowSprite, float height, EnemyGunPose gunPose,
            byte beamHold, float clipFps, float timeScale)
        {
            byte mask = 0;
            if (shadowSprite != DefaultShadowSprite) mask |= OptShadowSprite;
            if (QuantizeHeight(height) != 0) mask |= OptHeight;
            if (!gunPose.IsEmpty) mask |= OptGunPose;
            if (beamHold != 0) mask |= OptBeamHold;
            // Zero selects authored FPS; even a tiny positive override can hold the clock.
            if (clipFps != 0f)
                mask |= OptClipFps;
            if (Math.Abs(timeScale - DefaultTimeScale) > 0.001f || float.IsNaN(timeScale) || float.IsInfinity(timeScale))
                mask |= OptTimeScale;
            return mask;
        }

        public static int OptionalTailSize(byte optMask)
        {
            int size = 0;
            if ((optMask & OptShadowSprite) != 0) size += 1;
            if ((optMask & OptHeight) != 0) size += 2;
            if ((optMask & OptGunPose) != 0) size += 4;
            if ((optMask & OptBeamHold) != 0) size += 1;
            if ((optMask & OptClipFps) != 0) size += 4;
            if ((optMask & OptTimeScale) != 0) size += 4;
            return size;
        }

        public static int RecordSize(byte optMask)
        {
            return BaseRecordSize + OptionalTailSize(optMask);
        }

        public static int RecordSizeFor(byte shadowSprite, float height, EnemyGunPose gunPose,
            byte beamHold, float clipFps, float timeScale)
        {
            return RecordSize(ComputeOptMask(shadowSprite, height, gunPose, beamHold, clipFps, timeScale));
        }

        public static int WriteRecord(byte[] buf, int off, ushort id, short qx, short qy,
            byte snapFlags, byte clipIdx, byte frameIdx,
            byte shadowSprite, float height, EnemyGunPose gunPose,
            byte beamHold, float clipFps, float timeScale)
        {
            byte optMask = ComputeOptMask(shadowSprite, height, gunPose, beamHold, clipFps, timeScale);
            ProjectileWire.WriteUInt16(buf, off, id);
            ProjectileWire.WriteUInt16(buf, off + 2, unchecked((ushort)qx));
            ProjectileWire.WriteUInt16(buf, off + 4, unchecked((ushort)qy));
            buf[off + 6] = snapFlags;
            buf[off + 7] = clipIdx;
            buf[off + 8] = frameIdx;
            buf[off + 9] = optMask;
            int cursor = off + BaseRecordSize;
            if ((optMask & OptShadowSprite) != 0)
            {
                buf[cursor++] = shadowSprite;
            }
            if ((optMask & OptHeight) != 0)
            {
                short qh = QuantizeHeight(height);
                ProjectileWire.WriteUInt16(buf, cursor, unchecked((ushort)qh));
                cursor += 2;
            }
            if ((optMask & OptGunPose) != 0)
            {
                gunPose.WriteCompact(buf, cursor);
                cursor += 4;
            }
            if ((optMask & OptBeamHold) != 0)
            {
                buf[cursor++] = beamHold;
            }
            if ((optMask & OptClipFps) != 0)
            {
                ProjectileWire.WriteSingle(buf, cursor, clipFps);
                cursor += 4;
            }
            if ((optMask & OptTimeScale) != 0)
            {
                ProjectileWire.WriteSingle(buf, cursor, timeScale);
                cursor += 4;
            }
            return cursor;
        }

        /// <summary>
        /// Validates packet framing and exact byte length without allocations.
        /// Rejects truncated packets, unknown optMask bits, or trailing garbage bytes.
        /// </summary>
        public static bool IsCompletePacket(byte[] data, byte expectedRevision)
        {
            return data != null && IsCompleteRange(data, 0, data.Length, expectedRevision);
        }

        internal static bool IsCompleteRange(byte[] data, int offset, int length, byte expectedRevision)
        {
            if (length < HeaderSize || data[offset + 5] != 0 || data[offset + 7] != expectedRevision) return false;
            int n = data[offset + 6];
            int end = offset + length;
            int off = offset + HeaderSize;
            for (int i = 0; i < n; i++)
            {
                if (off > end - BaseRecordSize) return false;
                byte optMask = data[off + 9];
                if ((optMask & ~OptDefinedMask) != 0) return false;
                int recSize = BaseRecordSize + OptionalTailSize(optMask);
                if (off > end - recSize) return false;
                off += recSize;
            }
            return off == end;
        }

        /// <summary>
        /// Decodes one variable-length record starting at ref off.
        /// Returns false if framing is truncated or optMask has undefined bits (fatal framing error).
        /// Sets recordValid=false if framing is intact (off advanced) but field values are invalid.
        /// </summary>
        public static bool TryReadRecord(byte[] data, int length, ref int off,
            out ushort id, out short qx, out short qy,
            out byte snapFlags, out byte clipIdx, out byte frameIdx,
            out byte shadowSprite, out float height, out EnemyGunPose gunPose,
            out bool beamHold, out float clipFps, out float timeScale,
            out bool recordValid, out bool undefinedFlag)
        {
            id = 0;
            qx = 0;
            qy = 0;
            snapFlags = 0;
            clipIdx = 0;
            frameIdx = 255;
            shadowSprite = DefaultShadowSprite;
            height = 0f;
            gunPose = new EnemyGunPose();
            beamHold = false;
            clipFps = 0f;
            timeScale = DefaultTimeScale;
            recordValid = false;
            undefinedFlag = false;

            if (data == null || off < 0 || off + BaseRecordSize > length) return false;
            byte optMask = data[off + 9];
            if ((optMask & ~OptDefinedMask) != 0)
            {
                undefinedFlag = true;
                return false;
            }
            int recSize = BaseRecordSize + OptionalTailSize(optMask);
            if (off + recSize > length) return false;

            id = BitConverter.ToUInt16(data, off);
            qx = BitConverter.ToInt16(data, off + 2);
            qy = BitConverter.ToInt16(data, off + 4);
            snapFlags = data[off + 6];
            clipIdx = data[off + 7];
            frameIdx = data[off + 8];
            int cursor = off + BaseRecordSize;
            off += recSize;

            bool valid = true;
            if ((optMask & OptShadowSprite) != 0)
            {
                shadowSprite = data[cursor++];
            }
            if ((optMask & OptHeight) != 0)
            {
                short qh = BitConverter.ToInt16(data, cursor);
                height = DequantizeHeight(qh);
                cursor += 2;
            }
            if ((optMask & OptGunPose) != 0)
            {
                bool gunUndefined;
                if (!EnemyGunPose.ReadCompact(data, cursor, out gunPose, out gunUndefined))
                {
                    if (gunUndefined) undefinedFlag = true;
                    valid = false;
                }
                cursor += 4;
            }
            if ((optMask & OptBeamHold) != 0)
            {
                byte bh = data[cursor++];
                if ((bh & 0xFE) != 0)
                {
                    undefinedFlag = true;
                    valid = false;
                }
                else
                {
                    beamHold = (bh & 1) != 0;
                }
            }
            if ((optMask & OptClipFps) != 0)
            {
                clipFps = ProjectileWire.ReadSingle(data, cursor);
                if (float.IsNaN(clipFps) || float.IsInfinity(clipFps)) valid = false;
                cursor += 4;
            }
            if ((optMask & OptTimeScale) != 0)
            {
                timeScale = ProjectileWire.ReadSingle(data, cursor);
                if (float.IsNaN(timeScale) || float.IsInfinity(timeScale) || timeScale < 0f) valid = false;
                cursor += 4;
            }

            recordValid = valid;
            return true;
        }

        /// <summary>
        /// Determines whether an enemy should be included in the current 0x10 snapshot tick.
        /// Stationary enemies whose only change is normal frameIdx progression are NOT marked dirty;
        /// clients let tk2dSpriteAnimator advance locally and resync on the idleRefreshInterval heartbeat.
        /// </summary>
        public static bool ShouldMarkDirty(
            bool hasPublishedPosition, float now, float lastSentAt, float idleRefreshInterval,
            bool posMoved, bool prevMoved,
            byte snapFlags, byte prevFlags,
            byte clipIdx, byte prevClip,
            byte frameIdx, byte prevFrame,
            byte shadowSprite, byte prevShadow,
            byte beamHold, byte prevBeamHold,
            float height, float prevHeight,
            float clipFps, float prevClipFps,
            float timeScale, float prevTimeScale,
            EnemyGunPose gunPose, EnemyGunPose prevGunPose)
        {
            return !hasPublishedPosition
                || now - lastSentAt >= idleRefreshInterval
                || posMoved || prevMoved
                || snapFlags != prevFlags
                || clipIdx != prevClip
                || (frameIdx == 255) != (prevFrame == 255)
                || shadowSprite != prevShadow
                || beamHold != prevBeamHold
                || Math.Abs(height - prevHeight) > 0.001f
                || (clipFps > 0f && clipFps <= 0.001f) != (prevClipFps > 0f && prevClipFps <= 0.001f)
                || (timeScale == 0f) != (prevTimeScale == 0f)
                || Math.Abs(clipFps - prevClipFps) > 0.01f
                || Math.Abs(timeScale - prevTimeScale) > 0.001f
                || gunPose.flags != prevGunPose.flags
                || gunPose.rotation != prevGunPose.rotation
                || gunPose.heightTier != prevGunPose.heightTier
                || gunPose.left != prevGunPose.left
                || gunPose.right != prevGunPose.right;
        }
    }

    /// <summary>
    /// Zero-allocation adaptive rate scheduler for MsgEnemySnap (0x10).
    ///   <= 6 active enemies (including boss rooms) & no recent State loss/backpressure -> 120 Hz
    ///   7..14 active enemies & no recent State loss/backpressure                     -> 60 Hz
    ///   >= 15 active enemies OR recent State loss/backpressure                       -> 30 Hz
    /// </summary>
    public static class EnemySnapRatePolicy
    {
        public const float Interval120Hz = 1f / 120f;
        public const float Interval60Hz = 1f / 60f;
        public const float Interval30Hz = 1f / 30f;
        public const int HighRateMaxActive = 6;
        public const int MidRateMaxActive = 14;
        public const float BackpressureHoldSeconds = 1.5f;

        public static float SelectInterval(int activeCount, bool recentStateLossOrBackpressure)
        {
            if (recentStateLossOrBackpressure || activeCount > MidRateMaxActive)
                return Interval30Hz;
            if (activeCount <= HighRateMaxActive)
                return Interval120Hz;
            return Interval60Hz;
        }

        public static float SelectInterval(int activeCount, float now, float lastStateLossAt, bool peerCongested)
        {
            bool degraded = peerCongested || (lastStateLossAt >= 0f && now - lastStateLossAt < BackpressureHoldSeconds);
            return SelectInterval(activeCount, degraded);
        }
    }
}
