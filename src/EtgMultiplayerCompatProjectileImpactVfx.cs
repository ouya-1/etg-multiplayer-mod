using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    internal static class CompatProjectileImpactVfxKind
    {
        internal const byte TileHorizontal = 1;
        internal const byte TileVertical = 2;
        internal const byte Enemy = 3;
        internal const byte Object = 4;
        internal const byte DieInAir = 5;
        internal const byte DieInAirEarly = 6;
        internal const byte ProjectileDeath = 7;

        internal static bool IsValid(byte kind)
        {
            return kind >= TileHorizontal && kind <= ProjectileDeath;
        }

        internal static bool IsDeath(byte kind)
        {
            return kind >= DieInAir && kind <= ProjectileDeath;
        }
    }

    internal struct CompatProjectileImpactVfxEvent
    {
        internal byte Slot;
        internal byte Kind;
        internal uint Sequence;
        internal uint ProjectileEventKey;
        internal ushort WireGunId;
        internal byte Flags;
        internal float PosX;
        internal float PosY;
        internal float NormalX;
        internal float NormalY;
        internal float VelX;
        internal float VelY;
        internal float RotationDeg;
    }

    internal static class CompatProjectileImpactVfxGuard
    {
        internal static bool ShouldCapture(
            bool sessionActive,
            bool isLocalPrimaryOwner,
            bool isShadowProjectile,
            bool isShadowPlayer,
            int shadowActionDepth,
            int shadowEffectDepth,
            int replayDepth,
            bool shadowDrawsPlayerShot,
            bool suppressHitEffects)
        {
            if (!sessionActive || !isLocalPrimaryOwner) return false;
            if (isShadowProjectile || isShadowPlayer) return false;
            if (shadowActionDepth > 0 || shadowEffectDepth > 0 || replayDepth > 0) return false;
            if (shadowDrawsPlayerShot || suppressHitEffects) return false;
            return true;
        }
    }

    internal static class CompatProjectileImpactVfxRules
    {
        internal const byte FlagPlayProjectileDeathVfx = 0x01;
        internal const byte FlagMidairInheritsRotation = 0x02;
        internal const byte FlagFlipX = 0x04;
        internal const byte FlagFlipY = 0x08;
        internal const byte ValidFlagsMask = 0x0F;
        internal const byte TerminalMaskBit = 0x80;

        // Independent impact and attached events may arrive out of order. Bit 0 is the
        // newest sequence; each channel owns a separate window for every sender.
        internal struct EventWindow
        {
            private uint latest;
            private ulong seen;

            internal bool TryMark(uint sequence)
            {
                int advance = seen == 0 ? 64 : unchecked((int)(sequence - latest));
                if (advance > 0)
                {
                    seen = advance >= 64 ? 1UL : (seen << advance) | 1UL;
                    latest = sequence;
                    return true;
                }
                if (advance <= -64) return false;
                ulong bit = 1UL << -advance;
                if ((seen & bit) != 0) return false;
                seen |= bit;
                return true;
            }
        }

        // Strictly deduplicates per projectile instance / stable event key:
        // - The same event kind can fire at most once per projectile.
        // - Once any death event (DieInAir / DieInAirEarly / ProjectileDeath) or a terminal
        //   impact carrying FlagPlayProjectileDeathVfx has fired, subsequent death or impact
        //   events for the same projectile are suppressed.
        internal static bool CanEmitAndMark(ref byte mask, byte kind, byte flags)
        {
            if (!CompatProjectileImpactVfxKind.IsValid(kind)) return false;
            byte bit = (byte)(1 << (kind - 1));
            if ((mask & bit) != 0) return false;
            if ((mask & TerminalMaskBit) != 0) return false;

            mask = (byte)(mask | bit);
            if (CompatProjectileImpactVfxKind.IsDeath(kind)
                || (flags & FlagPlayProjectileDeathVfx) != 0)
            {
                mask = (byte)(mask | TerminalMaskBit);
            }
            return true;
        }
    }

    internal static class CompatProjectileImpactVfxWire
    {
        internal const byte Message = 0x3C;
        internal const int PacketSize = 48;
        internal const byte MaxSlot = 3;
        internal const float MaxCoordinate = 10000f;
        internal const float MaxNormalComponent = 2f;
        internal const float MaxVelocityComponent = 1000f;
        internal const float MaxRotationDeg = 720f;

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatIntUnion
        {
            [FieldOffset(0)]
            internal float FloatValue;
            [FieldOffset(0)]
            internal uint UIntValue;
        }

        private static bool IsFiniteInRange(float value, float limit)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value)
                && value >= -limit && value <= limit;
        }

        private static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
            buffer[offset + 2] = (byte)(value >> 16);
            buffer[offset + 3] = (byte)(value >> 24);
        }

        private static void WriteUInt16(byte[] buffer, int offset, ushort value)
        {
            buffer[offset] = (byte)value;
            buffer[offset + 1] = (byte)(value >> 8);
        }

        private static void WriteSingle(byte[] buffer, int offset, float value)
        {
            FloatIntUnion u = default(FloatIntUnion);
            u.FloatValue = value;
            WriteUInt32(buffer, offset, u.UIntValue);
        }

        private static uint ReadUInt32(byte[] buffer, int offset)
        {
            return (uint)buffer[offset]
                | ((uint)buffer[offset + 1] << 8)
                | ((uint)buffer[offset + 2] << 16)
                | ((uint)buffer[offset + 3] << 24);
        }

        private static ushort ReadUInt16(byte[] buffer, int offset)
        {
            return (ushort)(buffer[offset] | (buffer[offset + 1] << 8));
        }

        private static float ReadSingle(byte[] buffer, int offset)
        {
            FloatIntUnion u = default(FloatIntUnion);
            u.UIntValue = ReadUInt32(buffer, offset);
            return u.FloatValue;
        }

        internal static bool IsEventValid(ref CompatProjectileImpactVfxEvent ev)
        {
            if (ev.Slot > MaxSlot) return false;
            if (!CompatProjectileImpactVfxKind.IsValid(ev.Kind)) return false;
            if (ev.Sequence == 0u || ev.ProjectileEventKey == 0u) return false;
            if ((ev.Flags & ~CompatProjectileImpactVfxRules.ValidFlagsMask) != 0) return false;
            if (!IsFiniteInRange(ev.PosX, MaxCoordinate) || !IsFiniteInRange(ev.PosY, MaxCoordinate)) return false;
            if (!IsFiniteInRange(ev.NormalX, MaxNormalComponent) || !IsFiniteInRange(ev.NormalY, MaxNormalComponent)) return false;
            if (!IsFiniteInRange(ev.VelX, MaxVelocityComponent) || !IsFiniteInRange(ev.VelY, MaxVelocityComponent)) return false;
            if (!IsFiniteInRange(ev.RotationDeg, MaxRotationDeg)) return false;
            return true;
        }

        internal static bool TryWrite(byte[] buffer, int offset, ref CompatProjectileImpactVfxEvent ev, byte revision)
        {
            if (buffer == null || offset < 0 || offset + PacketSize > buffer.Length) return false;
            if (!IsEventValid(ref ev)) return false;
            WriteUInt32(buffer, offset, WireProtocol.Magic);
            buffer[offset + 4] = Message;
            buffer[offset + 5] = ev.Slot;
            buffer[offset + 6] = ev.Kind;
            buffer[offset + 7] = revision;
            WriteUInt32(buffer, offset + 8, ev.Sequence);
            WriteUInt32(buffer, offset + 12, ev.ProjectileEventKey);
            WriteUInt16(buffer, offset + 16, ev.WireGunId);
            buffer[offset + 18] = ev.Flags;
            buffer[offset + 19] = 0;
            WriteSingle(buffer, offset + 20, ev.PosX);
            WriteSingle(buffer, offset + 24, ev.PosY);
            WriteSingle(buffer, offset + 28, ev.NormalX);
            WriteSingle(buffer, offset + 32, ev.NormalY);
            WriteSingle(buffer, offset + 36, ev.VelX);
            WriteSingle(buffer, offset + 40, ev.VelY);
            WriteSingle(buffer, offset + 44, ev.RotationDeg);
            return true;
        }

        internal static byte[] Build(ref CompatProjectileImpactVfxEvent ev, byte revision)
        {
            byte[] packet = new byte[PacketSize];
            if (!TryWrite(packet, 0, ref ev, revision)) return null;
            return packet;
        }

        internal static bool Valid(byte[] packet, byte expectedRevision)
        {
            CompatProjectileImpactVfxEvent ignored;
            return TryRead(packet, expectedRevision, out ignored);
        }

        internal static bool TryRead(byte[] packet, byte expectedRevision, out CompatProjectileImpactVfxEvent ev)
        {
            return TryReadRange(packet, 0, packet == null ? 0 : packet.Length, expectedRevision, out ev);
        }

        internal static bool TryReadRange(byte[] packet, int start, int packetLength, byte expectedRevision, out CompatProjectileImpactVfxEvent ev)
        {
            ev = default(CompatProjectileImpactVfxEvent);
            if (packet == null || packetLength != PacketSize) return false;
            if (ReadUInt32(packet, start) != WireProtocol.Magic) return false;
            if (packet[start + 4] != Message) return false;
            if (packet[start + 7] != expectedRevision) return false;
            if (packet[start + 19] != 0) return false;

            ev.Slot = packet[start + 5];
            ev.Kind = packet[start + 6];
            ev.Sequence = ReadUInt32(packet, start + 8);
            ev.ProjectileEventKey = ReadUInt32(packet, start + 12);
            ev.WireGunId = ReadUInt16(packet, start + 16);
            ev.Flags = packet[start + 18];
            ev.PosX = ReadSingle(packet, start + 20);
            ev.PosY = ReadSingle(packet, start + 24);
            ev.NormalX = ReadSingle(packet, start + 28);
            ev.NormalY = ReadSingle(packet, start + 32);
            ev.VelX = ReadSingle(packet, start + 36);
            ev.VelY = ReadSingle(packet, start + 40);
            ev.RotationDeg = ReadSingle(packet, start + 44);
            if (!IsEventValid(ref ev))
            {
                ev = default(CompatProjectileImpactVfxEvent);
                return false;
            }
            return true;
        }
    }

    internal sealed class CompatProjectileImpactVfxSenderState
    {
        internal const int MaxTrackedProjectiles = 512;

        private struct TrackedEntry
        {
            internal uint EventKey;
            internal byte EmittedMask;
            internal int RingSlot;
        }

        private readonly Dictionary<int, TrackedEntry> tracked =
            new Dictionary<int, TrackedEntry>(MaxTrackedProjectiles);
        // A hole must be distinct from every possible instance id, including zero.
        private readonly int?[] ringKeys = new int?[MaxTrackedProjectiles];
        private int ringCursor;
        private uint nextEventKey;
        private uint nextSequence;

        internal int TrackedCount { get { return tracked.Count; } }

        internal bool TryRecord(int projectileInstanceId, byte kind, byte flags,
            out uint eventKey, out uint sequence)
        {
            eventKey = 0u;
            sequence = 0u;
            if (!CompatProjectileImpactVfxKind.IsValid(kind)) return false;

            TrackedEntry entry;
            bool exists = tracked.TryGetValue(projectileInstanceId, out entry);
            if (!exists)
            {
                // A forget elsewhere can leave a hole without freeing this slot.
                int? oldest = ringKeys[ringCursor];
                if (oldest.HasValue) tracked.Remove(oldest.Value);
                entry.RingSlot = ringCursor;
                if (++nextEventKey == 0u) nextEventKey = 1u;
                entry.EventKey = nextEventKey;
                entry.EmittedMask = 0;
                ringKeys[ringCursor] = projectileInstanceId;
                ringCursor = (ringCursor + 1) % MaxTrackedProjectiles;
            }

            byte mask = entry.EmittedMask;
            if (!CompatProjectileImpactVfxRules.CanEmitAndMark(ref mask, kind, flags))
            {
                if (!exists)
                {
                    // Do not pollute table on invalid/rejected initial attempt.
                    return false;
                }
                return false;
            }

            entry.EmittedMask = mask;
            tracked[projectileInstanceId] = entry;
            if (++nextSequence == 0u) nextSequence = 1u;
            eventKey = entry.EventKey;
            sequence = nextSequence;
            return true;
        }

        internal void ForgetProjectile(int projectileInstanceId)
        {
            TrackedEntry entry;
            if (!tracked.TryGetValue(projectileInstanceId, out entry)) return;
            ringKeys[entry.RingSlot] = null;
            tracked.Remove(projectileInstanceId);
        }

        internal void Clear()
        {
            tracked.Clear();
            Array.Clear(ringKeys, 0, ringKeys.Length);
            ringCursor = 0;
        }
    }

    internal sealed class CompatProjectileImpactVfxReceiverState
    {
        internal const int MaxTrackedEvents = 512;

        private struct SlotSequenceState
        {
            internal uint OriginBinding;
            internal CompatProjectileImpactVfxRules.EventWindow Window;
        }

        private readonly SlotSequenceState[] slotStates =
            new SlotSequenceState[CompatProjectileImpactVfxWire.MaxSlot + 1];
        private readonly Dictionary<ulong, byte> seenMasks =
            new Dictionary<ulong, byte>(MaxTrackedEvents);
        private readonly ulong[] ringKeys = new ulong[MaxTrackedEvents];
        private int ringCursor;

        internal int TrackedKeyCount { get { return seenMasks.Count; } }

        private static ulong MakeKey(byte slot, uint projectileEventKey)
        {
            return ((ulong)slot << 32) | (ulong)projectileEventKey;
        }

        internal bool TryAccept(byte localSlot, uint originBinding, ref CompatProjectileImpactVfxEvent ev)
        {
            if (ev.Slot == localSlot || ev.Slot > CompatProjectileImpactVfxWire.MaxSlot) return false;
            if (!CompatProjectileImpactVfxWire.IsEventValid(ref ev)) return false;

            if (slotStates[ev.Slot].OriginBinding != originBinding) ClearSlot(ev.Slot);
            SlotSequenceState slotState = slotStates[ev.Slot];
            // Publish the updated window only after the projectile's own rules accept.
            if (!slotState.Window.TryMark(ev.Sequence)) return false;

            ulong key = MakeKey(ev.Slot, ev.ProjectileEventKey);
            byte mask;
            bool exists = seenMasks.TryGetValue(key, out mask);
            if (!CompatProjectileImpactVfxRules.CanEmitAndMark(ref mask, ev.Kind, ev.Flags))
            {
                return false;
            }

            if (!exists)
            {
                // ClearSlot may have freed a different slot. Event keys are nonzero.
                ulong oldest = ringKeys[ringCursor];
                if (oldest != 0UL) seenMasks.Remove(oldest);
                ringKeys[ringCursor] = key;
                ringCursor = (ringCursor + 1) % MaxTrackedEvents;
            }
            seenMasks[key] = mask;

            slotState.OriginBinding = originBinding;
            slotStates[ev.Slot] = slotState;
            return true;
        }

        internal void ClearSlot(int slot)
        {
            if (slot < 0 || slot > CompatProjectileImpactVfxWire.MaxSlot) return;
            slotStates[slot] = default(SlotSequenceState);
            for (int i = 0; i < MaxTrackedEvents; i++)
            {
                ulong key = ringKeys[i];
                if (key != 0UL && (int)(key >> 32) == slot)
                {
                    seenMasks.Remove(key);
                    ringKeys[i] = 0UL;
                }
            }
        }

        internal void Clear()
        {
            for (int i = 0; i < slotStates.Length; i++)
                slotStates[i] = default(SlotSequenceState);
            seenMasks.Clear();
            Array.Clear(ringKeys, 0, ringKeys.Length);
            ringCursor = 0;
        }
    }

    internal sealed class CompatProjectileImpactVfxBurstLimiter
    {
        internal const float CellSize = 2f;
        internal const float SpatialCoalesceSeconds = 0.04f;
        internal const float WindowSeconds = 0.05f;
        internal const int RingCapacity = 16;

        private struct Slot
        {
            internal ushort WireGunId;
            internal byte Kind;
            internal int CellX;
            internal int CellY;
            internal float At;
            internal bool Active;
        }

        private readonly int maxPerWindow;
        private readonly Slot[] ring = new Slot[RingCapacity];
        private int cursor;
        private float windowStart = float.NegativeInfinity;
        private int windowCount;

        internal CompatProjectileImpactVfxBurstLimiter(int maxPerWindow)
        {
            this.maxPerWindow = maxPerWindow > 0 ? maxPerWindow : 1;
        }

        internal bool Allow(float now, ushort wireGunId, byte kind, float posX, float posY)
        {
            if (float.IsNaN(now) || float.IsInfinity(now)) return false;
            if (windowStart == float.NegativeInfinity || now < windowStart || now - windowStart >= WindowSeconds)
            {
                windowStart = now;
                windowCount = 0;
            }
            if (windowCount >= maxPerWindow) return false;

            int cx = (int)Math.Floor((double)(posX / CellSize));
            int cy = (int)Math.Floor((double)(posY / CellSize));
            for (int i = 0; i < RingCapacity; i++)
            {
                if (!ring[i].Active) continue;
                if (ring[i].WireGunId == wireGunId && ring[i].Kind == kind
                    && ring[i].CellX == cx && ring[i].CellY == cy
                    && now >= ring[i].At && (now - ring[i].At) < SpatialCoalesceSeconds)
                {
                    return false;
                }
            }

            ring[cursor] = new Slot
            {
                WireGunId = wireGunId,
                Kind = kind,
                CellX = cx,
                CellY = cy,
                At = now,
                Active = true
            };
            cursor = (cursor + 1) % RingCapacity;
            windowCount++;
            return true;
        }

        internal void Clear()
        {
            Array.Clear(ring, 0, ring.Length);
            cursor = 0;
            windowStart = float.NegativeInfinity;
            windowCount = 0;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgCompatProjectileImpactVfx = CompatProjectileImpactVfxWire.Message;

        private readonly CompatProjectileImpactVfxSenderState compatProjectileImpactSender =
            new CompatProjectileImpactVfxSenderState();
        private readonly CompatProjectileImpactVfxReceiverState compatProjectileImpactReceiver =
            new CompatProjectileImpactVfxReceiverState();
        private readonly CompatProjectileImpactVfxBurstLimiter compatProjectileImpactSenderLimiter =
            new CompatProjectileImpactVfxBurstLimiter(12);
        private readonly CompatProjectileImpactVfxBurstLimiter compatProjectileImpactReceiverLimiter =
            new CompatProjectileImpactVfxBurstLimiter(16);
        private static int compatProjectileImpactReplayDepth;

        // HarmonyX rule: ZERO __state parameters on any Projectile.* hook so we can never
        // conflict with existing __state types on Projectile.OnRigidbodyCollision or Projectile.DieInAir.
        private void InstallCompatProjectileImpactVfxHooks(Harmony harmony)
        {
            Type hooks = typeof(EtgMultiplayerPlugin);

            MethodInfo tileImpact = AccessTools.Method(typeof(Projectile), "HandleHitEffectsTileMap");
            if (tileImpact != null)
            {
                harmony.Patch(tileImpact,
                    postfix: new HarmonyMethod(hooks, "CompatProjectileImpactTilePostfix"));
            }

            MethodInfo enemyImpact = AccessTools.Method(typeof(Projectile), "HandleHitEffectsEnemy");
            if (enemyImpact != null)
            {
                harmony.Patch(enemyImpact,
                    postfix: new HarmonyMethod(hooks, "CompatProjectileImpactEnemyPostfix"));
            }

            Type sharkType = typeof(Projectile).Assembly.GetType("SharkProjectile");
            if (sharkType != null)
            {
                MethodInfo sharkImpact = AccessTools.Method(sharkType, "HandleHitEffectsEnemy");
                if (sharkImpact != null && sharkImpact.DeclaringType == sharkType)
                {
                    harmony.Patch(sharkImpact,
                        postfix: new HarmonyMethod(hooks, "CompatProjectileImpactEnemyPostfix"));
                }
            }

            Type tigerType = typeof(Projectile).Assembly.GetType("TigerProjectile");
            if (tigerType != null)
            {
                MethodInfo tigerImpact = AccessTools.Method(tigerType, "HandleHitEffectsEnemy");
                if (tigerImpact != null && tigerImpact.DeclaringType == tigerType)
                {
                    harmony.Patch(tigerImpact,
                        postfix: new HarmonyMethod(hooks, "CompatProjectileImpactEnemyPostfix"));
                }
            }

            MethodInfo objectImpact = AccessTools.Method(typeof(Projectile), "HandleHitEffectsObject");
            if (objectImpact != null)
            {
                harmony.Patch(objectImpact,
                    postfix: new HarmonyMethod(hooks, "CompatProjectileImpactObjectPostfix"));
            }

            MethodInfo dieInAir = AccessTools.Method(
                typeof(Projectile),
                "DieInAir",
                new Type[] { typeof(bool), typeof(bool), typeof(bool), typeof(bool) });
            if (dieInAir != null)
            {
                harmony.Patch(dieInAir,
                    prefix: new HarmonyMethod(hooks, "CompatProjectileDieInAirPrefix"));
            }

            MethodInfo destruction = AccessTools.Method(typeof(Projectile), "HandleDestruction");
            if (destruction != null)
            {
                harmony.Patch(destruction,
                    prefix: new HarmonyMethod(hooks, "CompatProjectileDestructionPrefix"));
            }

            MethodInfo onSpawned = AccessTools.Method(typeof(Projectile), "OnSpawned");
            if (onSpawned != null)
            {
                harmony.Patch(onSpawned,
                    prefix: new HarmonyMethod(hooks, "CompatProjectileLifecycleResetPrefix"));
            }

            MethodInfo onDespawned = AccessTools.Method(typeof(Projectile), "OnDespawned");
            if (onDespawned != null)
            {
                harmony.Patch(onDespawned,
                    prefix: new HarmonyMethod(hooks, "CompatProjectileLifecycleResetPrefix"));
            }

            MethodInfo onDestroy = AccessTools.Method(typeof(Projectile), "OnDestroy");
            if (onDestroy != null)
            {
                harmony.Patch(onDestroy,
                    prefix: new HarmonyMethod(hooks, "CompatProjectileLifecycleResetPrefix"));
            }
        }

        public static void CompatProjectileLifecycleResetPrefix(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null)
            {
                plugin.compatProjectileImpactSender.ForgetProjectile(__instance.GetInstanceID());
            }
        }

        public static void CompatProjectileImpactTilePostfix(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || lcr == null) return;
            byte kind = Mathf.Abs(lcr.Normal.y) > 0.1f
                ? CompatProjectileImpactVfxKind.TileVertical
                : CompatProjectileImpactVfxKind.TileHorizontal;
            byte flags = playProjectileDeathVfx
                ? CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx : (byte)0;
            plugin.CaptureCompatProjectileImpactVfx(__instance, kind, flags, lcr.Contact, lcr.Normal);
        }

        public static void CompatProjectileImpactEnemyPostfix(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || lcr == null) return;
            byte flags = playProjectileDeathVfx
                ? CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx : (byte)0;
            plugin.CaptureCompatProjectileImpactVfx(__instance, CompatProjectileImpactVfxKind.Enemy,
                flags, lcr.Contact, lcr.Normal);
        }

        public static void CompatProjectileImpactObjectPostfix(Projectile __instance, CollisionData lcr,
            bool playProjectileDeathVfx)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || lcr == null) return;
            byte flags = playProjectileDeathVfx
                ? CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx : (byte)0;
            plugin.CaptureCompatProjectileImpactVfx(__instance, CompatProjectileImpactVfxKind.Object,
                flags, lcr.Contact, lcr.Normal);
        }

        public static void CompatProjectileDieInAirPrefix(Projectile __instance, bool suppressInAirEffects,
            bool killedEarly)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null || suppressInAirEffects) return;
            if (__instance.hitEffects == null) return;
            if (killedEarly && __instance.hitEffects.overrideEarlyDeathVfx == null
                && __instance.hitEffects.suppressMidairDeathVfx) return;
            if (!killedEarly && __instance.hitEffects.suppressMidairDeathVfx) return;

            byte kind = killedEarly
                ? CompatProjectileImpactVfxKind.DieInAirEarly
                : CompatProjectileImpactVfxKind.DieInAir;
            byte flags = 0;
            if (__instance.hitEffects.midairInheritsRotation)
                flags = (byte)(flags | CompatProjectileImpactVfxRules.FlagMidairInheritsRotation);
            if (__instance.hitEffects.midairInheritsFlip && __instance.sprite != null)
            {
                if (__instance.sprite.FlipX) flags = (byte)(flags | CompatProjectileImpactVfxRules.FlagFlipX);
                if (__instance.sprite.FlipY) flags = (byte)(flags | CompatProjectileImpactVfxRules.FlagFlipY);
            }
            Vector3 pos = __instance.transform != null ? __instance.transform.position : Vector3.zero;
            plugin.CaptureCompatProjectileImpactVfx(__instance, kind, flags,
                new Vector2(pos.x, pos.y), Vector2.zero);
        }

        public static void CompatProjectileDestructionPrefix(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || __instance == null) return;
            if (__instance.hitEffects == null || !__instance.hitEffects.HasProjectileDeathVFX) return;
            Vector2 pos = __instance.specRigidbody != null
                ? __instance.specRigidbody.UnitCenter
                : (__instance.transform != null
                    ? new Vector2(__instance.transform.position.x, __instance.transform.position.y)
                    : Vector2.zero);
            plugin.CaptureCompatProjectileImpactVfx(__instance, CompatProjectileImpactVfxKind.ProjectileDeath,
                0, pos, Vector2.zero);
        }

        private void CaptureCompatProjectileImpactVfx(Projectile projectile, byte kind, byte flags,
            Vector2 position, Vector2 normal)
        {
            GameManager gm = GameManager.HasInstance ? GameManager.Instance : null;
            PlayerController primary = gm != null ? gm.PrimaryPlayer : null;
            bool sessionActive = (IsClient || hosting) && sessionStarted
                && !settlementPending && !settlementFinalized && !CheckpointLocalBlocked
                && gm != null && !gm.IsLoadingLevel;
            GameActor owner = projectile.Owner;
            bool isPrimaryOwner = primary != null && object.ReferenceEquals(owner, primary);
            bool isShadowProj = IsShadowProjectile(projectile);
            bool isShadowOwner = IsShadowPlayer(owner);
            bool shadowDraws = isPrimaryOwner && ShadowDrawsPlayerShot(primary, projectile);

            if (!CompatProjectileImpactVfxGuard.ShouldCapture(
                sessionActive,
                isPrimaryOwner,
                isShadowProj,
                isShadowOwner,
                shadowActionDepth,
                shadowEffectDepth,
                compatProjectileImpactReplayDepth,
                shadowDraws,
                projectile.SuppressHitEffects))
            {
                return;
            }

            if (projectile.hitEffects == null) return;

            int localGunId = PlayerShotSourceId(projectile);
            if (localGunId < 0 && projectile.PossibleSourceGun != null)
                localGunId = projectile.PossibleSourceGun.PickupObjectId;
            ushort wireGunId = localGunId >= 0 ? ToWireGunId(localGunId) : NoRemoteGun;

            if (!compatProjectileImpactSenderLimiter.Allow(ImpactVfxNowSeconds(), wireGunId, kind, position.x, position.y))
            {
                return;
            }

            uint eventKey;
            uint sequence;
            if (!compatProjectileImpactSender.TryRecord(projectile.GetInstanceID(), kind, flags,
                out eventKey, out sequence))
            {
                return;
            }

            Vector2 velocity = projectile.specRigidbody != null
                ? projectile.specRigidbody.Velocity : Vector2.zero;
            float rotationDeg = normal != Vector2.zero
                ? Mathf.Atan2(normal.y, normal.x) * 57.29578f
                : (projectile.transform != null ? projectile.transform.eulerAngles.z : 0f);

            CompatProjectileImpactVfxEvent ev = new CompatProjectileImpactVfxEvent
            {
                Slot = IsClient ? mySlot : (byte)0,
                Kind = kind,
                Sequence = sequence,
                ProjectileEventKey = eventKey,
                WireGunId = wireGunId,
                Flags = flags,
                PosX = position.x,
                PosY = position.y,
                NormalX = normal.x,
                NormalY = normal.y,
                VelX = velocity.x,
                VelY = velocity.y,
                RotationDeg = rotationDeg
            };

            SendImpactVfxNow(ref ev);
        }

        private byte[] impactVfxScratch = new byte[CompatProjectileImpactVfxWire.PacketSize];

        private void SendImpactVfxNow(ref CompatProjectileImpactVfxEvent ev)
        {
            // World sends copy the inner bytes, including coalescing and reset retries.
            // Take the scratch out of circulation until synchronous fan-out finishes.
            byte[] packet = impactVfxScratch ?? new byte[CompatProjectileImpactVfxWire.PacketSize];
            impactVfxScratch = null;
            try
            {
                if (!CompatProjectileImpactVfxWire.TryWrite(packet, 0, ref ev, ProtocolRevision)) return;
                if (IsClient) SendWorldPacket(packet, manualPeer);
                else BroadcastWorldPacket(packet);
            }
            finally { impactVfxScratch = packet; }
        }

        private void HandleCompatProjectileImpactVfxUplink(byte[] packet, Peer connection)
        {
            if (connection == null || packet == null || packet.Length != CompatProjectileImpactVfxWire.PacketSize) return;
            if (packet[5] != connection.assignedSlot || currentEnvelopeBinding != connection.originBinding) return;
            if (!ReceiveCompatProjectileImpactVfx(packet)) return;

            RelayWrappedPoseForOrigin(packet, (ushort)hostFloorCounter, connection);
        }

        private bool ReceiveCompatProjectileImpactVfx(byte[] packet)
        {
            CompatProjectileImpactVfxEvent ev;
            if (!CompatProjectileImpactVfxWire.TryRead(packet, ProtocolRevision, out ev)) return false;

            byte localSlot = IsClient ? mySlot : (byte)0;
            Peer owner = PlayerShotPeer(ev.Slot);
            if (owner == null || owner.originBinding != currentEnvelopeBinding) return false;

            if (!compatProjectileImpactReceiver.TryAccept(localSlot, currentEnvelopeBinding, ref ev))
                return false;

            PlayCompatProjectileImpactVfxVisual(ref ev);
            return true;
        }

        private ProjectileImpactVFXPool ResolveCompatImpactVfxPool(ushort wireGunId)
        {
            if (wireGunId == NoRemoteGun) return null;
            Gun gun = ResolveWireGun(wireGunId);
            if (gun == null) return null;
            Projectile prefab = gun.DefaultModule != null ? gun.DefaultModule.GetCurrentProjectile() : null;
            if (prefab == null && gun.Volley != null && gun.Volley.projectiles != null
                && gun.Volley.projectiles.Count > 0 && gun.Volley.projectiles[0] != null)
            {
                prefab = gun.Volley.projectiles[0].GetCurrentProjectile();
            }
            return prefab != null ? prefab.hitEffects : null;
        }

        // Pure visual-only replay: never invokes OnRigidbodyCollision, DieInAir,
        // ForceDestruction, HealthHaver.ApplyDamage, or Exploder.Explode.
        private void PlayCompatProjectileImpactVfxVisual(ref CompatProjectileImpactVfxEvent ev)
        {
            if (!compatProjectileImpactReceiverLimiter.Allow(ImpactVfxNowSeconds(), ev.WireGunId, ev.Kind, ev.PosX, ev.PosY))
                return;
            ProjectileImpactVFXPool pool = ResolveCompatImpactVfxPool(ev.WireGunId);
            if (pool == null) return;

            Vector3 impact = new Vector3(ev.PosX, ev.PosY, ev.PosY - 1f);
            Vector2 normal = new Vector2(ev.NormalX, ev.NormalY);
            Vector2 velocity = new Vector2(ev.VelX, ev.VelY);
            bool playDeath = (ev.Flags & CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx) != 0;

            bool prevSuppressOffscreen = pool.suppressHitEffectsIfOffscreen;
            pool.suppressHitEffectsIfOffscreen = false;
            compatProjectileImpactReplayDepth++;
            shadowEffectDepth++;
            try
            {
                switch (ev.Kind)
                {
                    case CompatProjectileImpactVfxKind.TileHorizontal:
                        if (pool.alwaysUseMidair)
                            ReplayCompatMidairPoolVfx(pool, impact, ref ev, false);
                        else
                            pool.HandleTileMapImpactHorizontal(impact, ev.RotationDeg, normal, velocity, playDeath);
                        break;

                    case CompatProjectileImpactVfxKind.TileVertical:
                        if (pool.alwaysUseMidair)
                            ReplayCompatMidairPoolVfx(pool, impact, ref ev, false);
                        else
                            pool.HandleTileMapImpactVertical(impact, normal.y < -0.1f ? 0.5f : -0.25f,
                                ev.RotationDeg, normal, velocity, playDeath);
                        break;

                    case CompatProjectileImpactVfxKind.Enemy:
                        if (pool.alwaysUseMidair)
                            ReplayCompatMidairPoolVfx(pool, impact, ref ev, false);
                        else
                            pool.HandleEnemyImpact(impact, 0f, null, normal, velocity, playDeath);
                        break;

                    case CompatProjectileImpactVfxKind.Object:
                        if (pool.alwaysUseMidair)
                            ReplayCompatMidairPoolVfx(pool, impact, ref ev, false);
                        else if (Mathf.Abs(normal.x) > Mathf.Abs(normal.y))
                            pool.HandleTileMapImpactHorizontal(impact, ev.RotationDeg, normal, velocity, playDeath);
                        else
                            pool.HandleTileMapImpactVertical(impact, 0f, ev.RotationDeg, normal, velocity, playDeath);
                        break;

                    case CompatProjectileImpactVfxKind.DieInAir:
                        ReplayCompatMidairPoolVfx(pool, impact, ref ev, false);
                        break;

                    case CompatProjectileImpactVfxKind.DieInAirEarly:
                        ReplayCompatMidairPoolVfx(pool, impact, ref ev, true);
                        break;

                    case CompatProjectileImpactVfxKind.ProjectileDeath:
                        if (pool.HasProjectileDeathVFX)
                            pool.HandleProjectileDeathVFX(impact, 0f, null, Vector2.zero, velocity);
                        break;
                }
            }
            finally
            {
                if (shadowEffectDepth > 0) shadowEffectDepth--;
                if (compatProjectileImpactReplayDepth > 0) compatProjectileImpactReplayDepth--;
                pool.suppressHitEffectsIfOffscreen = prevSuppressOffscreen;
            }
        }

        private static void ReplayCompatMidairPoolVfx(ProjectileImpactVFXPool pool, Vector3 position,
            ref CompatProjectileImpactVfxEvent ev, bool killedEarly)
        {
            if (killedEarly && pool.overrideEarlyDeathVfx != null)
            {
                SpawnManager.SpawnVFX(pool.overrideEarlyDeathVfx, position, Quaternion.identity);
                return;
            }
            if (pool.suppressMidairDeathVfx) return;
            if (pool.overrideMidairDeathVFX != null || pool.alwaysUseMidair)
            {
                if (pool.overrideMidairDeathVFX == null) return;
                Quaternion rot = (ev.Flags & CompatProjectileImpactVfxRules.FlagMidairInheritsRotation) != 0
                    ? Quaternion.Euler(0f, 0f, ev.RotationDeg) : Quaternion.identity;
                GameObject visual = SpawnManager.SpawnVFX(pool.overrideMidairDeathVFX, position, rot);
                BraveBehaviour behaviour = visual != null ? visual.GetComponent<BraveBehaviour>() : null;
                if (behaviour != null && behaviour.sprite != null)
                {
                    if (pool.midairInheritsFlip)
                    {
                        behaviour.sprite.FlipX = (ev.Flags & CompatProjectileImpactVfxRules.FlagFlipX) != 0;
                        behaviour.sprite.FlipY = (ev.Flags & CompatProjectileImpactVfxRules.FlagFlipY) != 0;
                    }
                    if (pool.overrideMidairZHeight != -1)
                        behaviour.sprite.HeightOffGround = pool.overrideMidairZHeight;
                }
            }
            else
            {
                pool.HandleTileMapImpactVertical(position, 0f, 0f, Vector2.zero,
                    new Vector2(ev.VelX, ev.VelY), false);
            }
        }

        private void ClearCompatProjectileImpactVfxSlot(int slot)
        {
            compatProjectileImpactReceiver.ClearSlot(slot);
        }

        private static float ImpactVfxNowSeconds()
        {
            return (float)((double)System.Diagnostics.Stopwatch.GetTimestamp()
                / (double)System.Diagnostics.Stopwatch.Frequency);
        }

        private void ClearCompatProjectileImpactVfx()
        {
            compatProjectileImpactSender.Clear();
            compatProjectileImpactReceiver.Clear();
            compatProjectileImpactSenderLimiter.Clear();
            compatProjectileImpactReceiverLimiter.Clear();
            compatProjectileImpactReplayDepth = 0;
        }
    }
}
