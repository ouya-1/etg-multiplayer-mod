using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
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
        internal byte SourceKind, SourceModule, SourceVariant;
        internal bool GenericEnemy { get { return Kind == CompatProjectileImpactVfxKind.Enemy && EnemyPool == 0; } }
        internal float PosX;
        internal float PosY;
        internal float NormalX;
        internal float NormalY;
        internal float VelX;
        internal float VelY;
        internal float RotationDeg;
        internal uint PackedScale;

        internal int EnemyPool
        {
            get { return Kind == CompatProjectileImpactVfxKind.Enemy ? Flags & CompatProjectileImpactVfxRules.EnemyPoolMask : 0; }
        }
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
        // Enemy never uses the midair bits. Keep bit 0 for terminal dedup.
        internal const byte EnemyPoolMask = 0x06;
        internal const byte SharkSurvived = 0x02;
        internal const byte SharkKilled = 0x04;
        internal const byte Tiger = 0x06;
        internal const byte ContactRight = 0x08;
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
        internal const int GenericEnemySize = PacketSize + 3;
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

        // Directional enemy VFX have zero rotation. Reuse +44 for three signed
        // hundredths biased by 512 (10 bits each). Even legacy float readers
        // see a finite, in-range word; sprite flips retain their sign.
        internal static uint ScaleCode(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value)) return 0;
            int magnitude = (int)Math.Round(Math.Min(3.5f, Math.Max(0.01f, Math.Abs(value))) * 100f);
            return (uint)(512 + (value < 0f ? -magnitude : magnitude));
        }

        internal static float ScaleValue(uint packed)
        {
            return ((int)(packed & 1023u) - 512) / 100f;
        }

        internal static bool IsEventValid(ref CompatProjectileImpactVfxEvent ev)
        {
            if (ev.Slot > MaxSlot) return false;
            if (ev.GenericEnemy && (ev.SourceKind != 1 && ev.SourceKind != 2)) return false;
            if (!CompatProjectileImpactVfxKind.IsValid(ev.Kind)) return false;
            if (ev.Sequence == 0u || ev.ProjectileEventKey == 0u) return false;
            if ((ev.Flags & ~CompatProjectileImpactVfxRules.ValidFlagsMask) != 0) return false;
            if (!IsFiniteInRange(ev.PosX, MaxCoordinate) || !IsFiniteInRange(ev.PosY, MaxCoordinate)) return false;
            if (!IsFiniteInRange(ev.NormalX, MaxNormalComponent) || !IsFiniteInRange(ev.NormalY, MaxNormalComponent)) return false;
            if (!IsFiniteInRange(ev.VelX, MaxVelocityComponent) || !IsFiniteInRange(ev.VelY, MaxVelocityComponent)) return false;
            if (ev.EnemyPool >= CompatProjectileImpactVfxRules.SharkKilled)
            {
                uint scale = ev.PackedScale;
                for (int axis = 0; axis < 3; axis++, scale >>= 10)
                {
                    int size = Math.Abs((int)(scale & 1023u) - 512);
                    if (size == 0 || size > 350) return false;
                }
                if (scale != 0) return false;
            }
            else
            {
                if (ev.Kind == CompatProjectileImpactVfxKind.Enemy
                    && (ev.Flags & CompatProjectileImpactVfxRules.ContactRight) != 0) return false;
                if (!IsFiniteInRange(ev.RotationDeg, MaxRotationDeg)) return false;
            }
            return true;
        }

        internal static bool TryWrite(byte[] buffer, int offset, ref CompatProjectileImpactVfxEvent ev, byte revision)
        {
            int size = ev.GenericEnemy ? GenericEnemySize : PacketSize;
            if (buffer == null || offset < 0 || offset > buffer.Length - size) return false;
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
            if (ev.EnemyPool >= CompatProjectileImpactVfxRules.SharkKilled)
                WriteUInt32(buffer, offset + 44, ev.PackedScale);
            else WriteSingle(buffer, offset + 44, ev.RotationDeg);
            if (ev.GenericEnemy)
            {
                buffer[offset + 48] = ev.SourceKind;
                buffer[offset + 49] = ev.SourceModule;
                buffer[offset + 50] = ev.SourceVariant;
            }
            return true;
        }

        internal static byte[] Build(ref CompatProjectileImpactVfxEvent ev, byte revision)
        {
            byte[] packet = new byte[ev.GenericEnemy ? GenericEnemySize : PacketSize];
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
            if (packet == null || (packetLength != PacketSize && packetLength != GenericEnemySize)
                || start < 0 || start > packet.Length - packetLength) return false;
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
            if (packetLength != (ev.GenericEnemy ? GenericEnemySize : PacketSize)) return false;
            if (ev.GenericEnemy)
            {
                ev.SourceKind = packet[start + 48];
                ev.SourceModule = packet[start + 49];
                ev.SourceVariant = packet[start + 50];
            }
            ev.PosX = ReadSingle(packet, start + 20);
            ev.PosY = ReadSingle(packet, start + 24);
            ev.NormalX = ReadSingle(packet, start + 28);
            ev.NormalY = ReadSingle(packet, start + 32);
            ev.VelX = ReadSingle(packet, start + 36);
            ev.VelY = ReadSingle(packet, start + 40);
            if (ev.EnemyPool >= CompatProjectileImpactVfxRules.SharkKilled)
                ev.PackedScale = ReadUInt32(packet, start + 44);
            else ev.RotationDeg = ReadSingle(packet, start + 44);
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
            out uint eventKey, out uint sequence, bool deferSequence = false)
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
            eventKey = entry.EventKey;
            if (!deferSequence) sequence = NextSequence();
            return true;
        }

        internal uint NextSequence()
        {
            if (++nextSequence == 0u) nextSequence = 1u;
            return nextSequence;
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
            harmony.Patch(AccessTools.Method(typeof(Gun), "ShootSingleProjectile"),
                transpiler: new HarmonyMethod(hooks, "ObserveImpactSourceSpawn"));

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

        // Both normal and mirrored discharges use SpawnProjectile(..., ignoresPools:true).
        // Capture its actual prefab argument after native critical/charged substitutions.
        private readonly Dictionary<GameObject, GameObject> impactShotSources = new Dictionary<GameObject, GameObject>();

        public static IEnumerable<CodeInstruction> ObserveImpactSourceSpawn(IEnumerable<CodeInstruction> input)
        {
            MethodInfo spawn = AccessTools.Method(typeof(SpawnManager), "SpawnProjectile",
                new Type[] { typeof(GameObject), typeof(Vector3), typeof(Quaternion), typeof(bool) });
            foreach (CodeInstruction instruction in input)
            {
                if (instruction.opcode == OpCodes.Call && Equals(instruction.operand, spawn))
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0).MoveLabelsFrom(instruction).MoveBlocksFrom(instruction);
                    instruction.operand = AccessTools.Method(typeof(EtgMultiplayerPlugin), "SpawnImpactSourceShot");
                }
                yield return instruction;
            }
        }

        public static GameObject SpawnImpactSourceShot(GameObject prefab, Vector3 position, Quaternion rotation, bool ignoresPools, Gun gun)
        {
            GameObject result = SpawnManager.SpawnProjectile(prefab, position, rotation, ignoresPools);
            EtgMultiplayerPlugin plugin = Instance;
            if (result != null && plugin != null && plugin.sessionStarted && GameManager.HasInstance
                && gun.CurrentOwner is PlayerController && gun.CurrentOwner == GameManager.Instance.PrimaryPlayer)
                plugin.impactShotSources[result] = prefab;
            return result;
        }

        public static void CompatProjectileLifecycleResetPrefix(Projectile __instance)
        {
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin != null && __instance != null)
            {
                plugin.compatProjectileImpactSender.ForgetProjectile(__instance.GetInstanceID());
                plugin.impactShotSources.Remove(__instance.gameObject);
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
                flags, lcr.Contact, lcr.Normal, lcr.OtherRigidbody);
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
            Vector2 position, Vector2 normal, SpeculativeRigidbody target = null)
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

            bool shark = kind == CompatProjectileImpactVfxKind.Enemy && projectile is SharkProjectile
                && !projectile.hitEffects.alwaysUseMidair;
            bool tiger = kind == CompatProjectileImpactVfxKind.Enemy && projectile is TigerProjectile;
            PendingEnemyHit deferred = null;
            uint packedScale = 0;
            if (shark || tiger)
            {
                if (target == null || target.gameActor == null || wireGunId == NoRemoteGun) return;
                if (shark && IsClient)
                {
                    if (currentSharkHit == null || currentSharkHit.projectileId != projectile.GetInstanceID()
                        || !IsCurrentHit(currentSharkHit.ticket, out deferred)) return;
                }
                if (shark && !IsClient && (target.healthHaver == null || target.healthHaver.GetCurrentHealth() > 0f))
                {
                    flags |= CompatProjectileImpactVfxRules.SharkSurvived;
                    position = target.UnitCenter;
                }
                else
                {
                    if (tiger) flags |= CompatProjectileImpactVfxRules.Tiger;
                    else if (!IsClient) flags |= CompatProjectileImpactVfxRules.SharkKilled;
                    if (position.x > target.UnitCenter.x) flags |= CompatProjectileImpactVfxRules.ContactRight;
                    position = target.UnitBottomCenter;
                    Vector3 scale = projectile.sprite != null ? projectile.sprite.scale : Vector3.one;
                    packedScale = CompatProjectileImpactVfxWire.ScaleCode(scale.x)
                        | (CompatProjectileImpactVfxWire.ScaleCode(scale.y) << 10)
                        | (CompatProjectileImpactVfxWire.ScaleCode(scale.z) << 20);
                }
            }

            CompatProjectileImpactVfxEvent ev = new CompatProjectileImpactVfxEvent { Kind = kind, Flags = flags };
            // Unresolved births must not consume a burst slot or mark this projectile terminal.
            if (ev.GenericEnemy && !shark && !tiger)
            {
                GameObject emitted;
                if (wireGunId == NoRemoteGun || !impactShotSources.TryGetValue(projectile.gameObject, out emitted)
                    || !DescribeImpactSource(ResolveWireGun(wireGunId), emitted, ref ev)) return;
            }
            if (deferred == null && !compatProjectileImpactSenderLimiter.Allow(
                ImpactVfxNowSeconds(), wireGunId, kind, position.x, position.y)) return;

            // Reserve the projectile now so the shark's next-frame destruction
            // cannot overtake its impact. Allocate sequence and budget at send.
            uint eventKey;
            uint sequence;
            byte maskFlags = deferred == null ? flags : CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx;
            if (!compatProjectileImpactSender.TryRecord(projectile.GetInstanceID(), kind, maskFlags,
                out eventKey, out sequence, deferred != null))
            {
                return;
            }

            Vector2 velocity = projectile.specRigidbody != null
                ? projectile.specRigidbody.Velocity : Vector2.zero;
            float rotationDeg = normal != Vector2.zero
                ? Mathf.Atan2(normal.y, normal.x) * 57.29578f
                : (projectile.transform != null ? projectile.transform.eulerAngles.z : 0f);

            ev.Slot = IsClient ? mySlot : (byte)0;
            ev.Sequence = sequence;
            ev.ProjectileEventKey = eventKey;
            ev.WireGunId = wireGunId;
            ev.PosX = position.x;
            ev.PosY = position.y;
            ev.NormalX = normal.x;
            ev.NormalY = normal.y;
            ev.VelX = velocity.x;
            ev.VelY = velocity.y;
            ev.RotationDeg = shark || tiger ? 0f : rotationDeg;
            ev.PackedScale = packedScale;

            if (deferred != null)
                DeferSharkImpact(deferred, currentSharkHit.enemyId, ev, target.UnitCenter);
            else SendImpactVfxNow(ref ev);
        }

        // The captured values outlive despawn/pooling; no Unity target is needed at ACK time.
        private void DeferSharkImpact(PendingEnemyHit hit, int enemyId, CompatProjectileImpactVfxEvent ev, Vector2 center)
        {
            hit.confirmSharkImpact = delegate(byte[] ack)
            {
                PendingEnemyHit confirmed;
                if (ack.Length < 22 || !TryGetAckHit(BitConverter.ToUInt32(ack, 8), out confirmed)
                    || BitConverter.ToUInt16(ack, 20) != enemyId || !sessionStarted
                    || settlementPending || settlementFinalized || CheckpointLocalBlocked) return;
                float applied = BitConverter.ToSingle(ack, 12);
                float remaining = BitConverter.ToSingle(ack, 16);
                if (!IsFinite(applied) || applied <= 0f || !IsFinite(remaining)) return;

                confirmed.confirmSharkImpact = null;
                if (remaining <= 0f) ev.Flags |= CompatProjectileImpactVfxRules.SharkKilled;
                else
                {
                    ev.Flags = (byte)((ev.Flags & CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx)
                        | CompatProjectileImpactVfxRules.SharkSurvived);
                    ev.PosX = center.x;
                    ev.PosY = center.y;
                }
                if (!compatProjectileImpactSenderLimiter.Allow(
                    ImpactVfxNowSeconds(), ev.WireGunId, ev.Kind, ev.PosX, ev.PosY)) return;
                ev.Sequence = compatProjectileImpactSender.NextSequence();
                SendImpactVfxNow(ref ev);
            };
        }

        private byte[] impactVfxScratch = new byte[CompatProjectileImpactVfxWire.PacketSize];
        private byte[] impactGenericScratch = new byte[CompatProjectileImpactVfxWire.GenericEnemySize];

        private void SendImpactVfxNow(ref CompatProjectileImpactVfxEvent ev)
        {
            // World sends copy the inner bytes, including coalescing and reset retries.
            // Take the scratch out of circulation until synchronous fan-out finishes.
            byte[] packet = ev.GenericEnemy
                ? impactGenericScratch ?? new byte[CompatProjectileImpactVfxWire.GenericEnemySize]
                : impactVfxScratch ?? new byte[CompatProjectileImpactVfxWire.PacketSize];
            if (ev.GenericEnemy) impactGenericScratch = null; else impactVfxScratch = null;
            try
            {
                if (!CompatProjectileImpactVfxWire.TryWrite(packet, 0, ref ev, ProtocolRevision)) return;
                if (IsClient) SendWorldPacket(packet, manualPeer);
                else BroadcastWorldPacket(packet);
            }
            finally { if (ev.GenericEnemy) impactGenericScratch = packet; else impactVfxScratch = packet; }
        }

        private void HandleCompatProjectileImpactVfxUplink(byte[] packet, Peer connection)
        {
            if (connection == null || packet == null || packet.Length < CompatProjectileImpactVfxWire.PacketSize) return;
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

            Projectile prefab;
            ProjectileImpactVFXPool pool = ResolveCompatImpactVfxPool(ref ev, out prefab);
            // A generic enemy hit names its exact source; an unresolved address is not an event.
            if (ev.GenericEnemy && pool == null) return false;

            if (!compatProjectileImpactReceiver.TryAccept(localSlot, currentEnvelopeBinding, ref ev))
                return false;

            if (pool != null && compatProjectileImpactReceiverLimiter.Allow(
                ImpactVfxNowSeconds(), ev.WireGunId, ev.Kind, ev.PosX, ev.PosY))
                PlayCompatProjectileImpactVfxVisual(ref ev, prefab, pool);
            return true;
        }

        private static bool DescribeImpactSource(Gun gun, GameObject emitted, ref CompatProjectileImpactVfxEvent ev)
        {
            if (gun == null || emitted == null) return false;
            for (int m = 0; m <= byte.MaxValue; m++)
            {
                ProjectileModule module;
                if (!TryGunShotModule(gun, m, out module)) break;
                if (module == null) continue;
                for (int pass = 0; pass < 2; pass++)
                {
                    int k = module.shootStyle == ProjectileModule.ShootStyle.Charged ? 2 - pass : 1 + pass;
                    int n = k == 2 ? (module.chargeProjectiles == null ? 0 : module.chargeProjectiles.Count)
                        : (module.projectiles == null ? 0 : module.projectiles.Count) + (module.finalProjectile == null ? 0 : 1);
                    for (int v = 0; v < n && v <= byte.MaxValue; v++)
                    {
                        Projectile p = GunShotProjectileAt(module, k, v);
                        if (p == null || p.gameObject != emitted) continue;
                        ev.SourceKind = (byte)k; ev.SourceModule = (byte)m; ev.SourceVariant = (byte)v;
                        return true;
                    }
                }
            }
            return false;
        }

        private ProjectileImpactVFXPool ResolveCompatImpactVfxPool(ref CompatProjectileImpactVfxEvent ev, out Projectile prefab)
        {
            prefab = null;
            if (ev.WireGunId == NoRemoteGun) return null;
            Gun gun = ResolveWireGun(ev.WireGunId);
            if (gun == null) return null;
            if (ev.GenericEnemy)
            {
                ProjectileModule m;
                if (TryGunShotModule(gun, ev.SourceModule, out m) && m != null)
                    prefab = GunShotProjectileAt(m, ev.SourceKind, ev.SourceVariant);
                return prefab == null ? null : prefab.hitEffects;
            }
            prefab = gun.DefaultModule != null ? gun.DefaultModule.GetCurrentProjectile() : null;
            if (prefab == null && gun.Volley != null && gun.Volley.projectiles != null
                && gun.Volley.projectiles.Count > 0 && gun.Volley.projectiles[0] != null)
            {
                prefab = gun.Volley.projectiles[0].GetCurrentProjectile();
            }
            return prefab != null ? prefab.hitEffects : null;
        }

        // Pure visual-only replay: never invokes OnRigidbodyCollision, DieInAir,
        // ForceDestruction, HealthHaver.ApplyDamage, or Exploder.Explode.
        private void PlayCompatProjectileImpactVfxVisual(ref CompatProjectileImpactVfxEvent ev,
            Projectile prefab, ProjectileImpactVFXPool pool)
        {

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
                        // A taped module can report its held gun's ordinary projectile prefab.
                        if (ev.EnemyPool != 0 && TryReplayCompatAnimalImpact(prefab, ref ev, normal, velocity))
                            break;
                        if (pool.alwaysUseMidair)
                        {
                            // Animal pool/side bits overlap the midair rotation/flip bits.
                            CompatProjectileImpactVfxEvent midair = ev;
                            midair.Flags &= CompatProjectileImpactVfxRules.FlagPlayProjectileDeathVfx;
                            ReplayCompatMidairPoolVfx(pool, impact, ref midair, false);
                        }
                        else
                            ReplayCompatEnemyImpact(pool, impact, normal, velocity, playDeath);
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

        // Choose once: VFXPool.SpawnAtPosition would call GetEffect again, advancing
        // SequentialGroups or re-rolling RandomGroups after we validated a different group.
        private static VFXComplex SelectCompatImpactEffect(VFXPool pool)
        {
            if (pool == null || pool.type == VFXPoolType.None) return null;
            return FilterCompatImpactEffect(pool.GetEffect());
        }

        private static VFXComplex FilterCompatImpactEffect(VFXComplex group)
        {
            if (group == null || group.effects == null) return null;

            bool playable = false;
            bool hasNullEntry = false;
            foreach (VFXObject entry in group.effects)
            {
                if (entry == null) hasNullEntry = true;
                else if (entry.effect != null) playable = true;
            }
            if (!playable) return null;
            if (!hasNullEntry) return group;

            // Native VFXComplex skips missing prefabs but dereferences every entry.
            // Filter malformed groups only, without changing the shared template.
            return new VFXComplex { effects = Array.FindAll(group.effects, entry => entry != null) };
        }

        private static void ReplayCompatEnemyImpact(ProjectileImpactVFXPool pool, Vector3 impact,
            Vector2 normal, Vector2 velocity, bool playDeath)
        {
            if (pool.enemy == null) return;
            // Match HandleEnemyImpact's non-object depth and death callback. A missing
            // or unusable death group must not suppress a valid ordinary impact.
            float? height = Projectile.CurrentProjectileDepth == 0.8f ? (float?)null : Projectile.CurrentProjectileDepth;
            VFXComplex hit = SelectCompatImpactEffect(pool.enemy);
            if (hit != null) hit.SpawnAtPosition(impact, 0f, null, normal, velocity, height);
            if (!playDeath || !pool.HasProjectileDeathVFX) return;
            VFXComplex death = SelectCompatImpactEffect(pool.deathEnemy);
            if (death != null) death.SpawnAtPosition(impact, 0f, null, normal, velocity, height, false, pool.SpawnVFXEnemy);
        }

        // A false result means no specialized VFX was dispatched; generic replay may take over.
        private static bool TryReplayCompatAnimalImpact(Projectile prefab, ref CompatProjectileImpactVfxEvent ev,
            Vector2 normal, Vector2 velocity)
        {
            SharkProjectile shark = prefab as SharkProjectile;
            bool tiger = ev.EnemyPool == CompatProjectileImpactVfxRules.Tiger;
            if (tiger ? !(prefab is TigerProjectile) : shark == null) return false;
            Vector3 position = new Vector3(ev.PosX, ev.PosY, 0f);
            if (ev.EnemyPool == CompatProjectileImpactVfxRules.SharkSurvived)
            {
                VFXComplex survived = SelectCompatImpactEffect(shark.enemyNotKilledPool);
                if (survived == null) return false;
                survived.SpawnAtPosition(position, 0f, null, normal, velocity);
                return true;
            }

            VFXPool pool = tiger ? prefab.hitEffects.deathEnemy : prefab.hitEffects.enemy;
            bool right = (ev.Flags & CompatProjectileImpactVfxRules.ContactRight) != 0;
            int side = right ? 0 : 1;
            if (pool == null || pool.effects == null || pool.effects.Length <= side
                || pool.effects[side] == null || pool.effects[0] == null) return false;
            VFXComplex group = pool.effects[side];
            VFXObject[] selected = group.effects;
            if (selected == null || selected.Length == 0 || selected[0] == null || selected[0].effect == null) return false;
            VFXObject[] anchor = pool.effects[0].effects;
            if (anchor == null || anchor.Length == 0 || anchor[0] == null || anchor[0].effect == null) return false;
            tk2dSprite sprite = anchor[0].effect.GetComponent<tk2dSprite>();
            if (sprite == null) return false;
            group = FilterCompatImpactEffect(group);
            if (group == null) return false;
            Vector3 scale = new Vector3(CompatProjectileImpactVfxWire.ScaleValue(ev.PackedScale),
                CompatProjectileImpactVfxWire.ScaleValue(ev.PackedScale >> 10),
                CompatProjectileImpactVfxWire.ScaleValue(ev.PackedScale >> 20));
            position -= (Vector3)sprite.GetRelativePositionFromAnchor(tk2dBaseSprite.Anchor.MiddleCenter);
            position += tiger ? new Vector3(right ? 1f : -1f, 2f, 0f) : new Vector3(1.125f, 0.5f, 0f);
            position -= Vector3.Scale(tiger ? new Vector3(2f, 4f, 0f) : new Vector3(2.25f, 1f, 0f),
                scale - Vector3.one);

            group.SpawnAtPosition(position, 0f, null, normal, velocity, -3f, false,
                delegate(GameObject effect, Vector3 pos, Quaternion rotation, bool ignoresPools)
                {
                    GameObject visual = SpawnManager.SpawnVFX(effect, pos, rotation, ignoresPools);
                    tk2dBaseSprite instance = visual != null ? visual.GetComponent<tk2dBaseSprite>() : null;
                    if (instance != null)
                    {
                        instance.scale = scale;
                        if (!tiger)
                        {
                            instance.depthUsesTrimmedBounds = true;
                            instance.HeightOffGround = -3f;
                        }
                        instance.UpdateZDepth();
                    }
                    return visual;
                });
            if (!tiger && shark.ParticlesPrefab != null)
            {
                GameObject particles = SpawnManager.SpawnParticleSystem(shark.ParticlesPrefab.gameObject,
                    new Vector3(ev.PosX, ev.PosY, ev.PosY), Quaternion.identity);
                if (particles != null) particles.GetComponent<ParticleSystem>().Play();
            }
            return true;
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
            impactShotSources.Clear();
            compatProjectileImpactSender.Clear();
            compatProjectileImpactReceiver.Clear();
            compatProjectileImpactSenderLimiter.Clear();
            compatProjectileImpactReceiverLimiter.Clear();
            compatProjectileImpactReplayDepth = 0;
        }

        private bool corpseShadersPrewarmed;
        private readonly List<GameObject> deathFxCorpses = new List<GameObject>();
        // Why a corpse was not presented, counted by cause: a claim that says "this end presented the
        // corpse the authority left" must be able to tell a wrong policy from a missing sprite.
        private long deathFxCorpseSkips, deathFxCorpseBodyMissing, deathFxCorpseRendererMissing;
        private long deathFxCorpsesBuilt;
        // R10.3 (plan 13.4.1): the clip this end's presentation really resolved for the last death, by
        // name.  The cause branch's claim is that the timeline the authority's own chain selected is the
        // one this end played, and a play *count* cannot tell one clip from another.
        private string deathLastClipName = "none";
        // Which native variant that clip belongs to, read from the body's own `FreezeOnDeath` names: the
        // ordinary directional death, the freeze branch, the shatter branch or the quick shatter.  The
        // receiving side has no variant selection today, so this reports what it really did.
        private string deathLastVariant = "normal";
        // Why a variant timeline could not be presented, and how often each one was: a claim that says
        // "this end ran the authority's own variant" must be able to tell a missing clip from a missing
        // controller.
        private long deathVariantFreezePlays, deathVariantShatterPlays, deathVariantQuickShatterPlays;
        private long deathVariantClipMissing, deathVariantControllerMissing;
        // R10.3 (plan 13.5 ice row, "fragments/VFX"): the freeze family's own VFX is the part of its
        // timeline this build really has - the body's `FreezeOnDeath.shatterVfx` - so it is spawned here
        // on the receiving end and counted, with the two reasons it could not be.
        private long deathShatterVfxSpawned, deathShatterVfxMissing;
        private sealed class DeathFxState
        {
            // R10/R11（§11.86）：死亡粒子那两条通道各自的"真的做了 / 为什么没做"。
            public long deathEffectSpawned, deathEffectMissing;
            public long deathEmberBursts, deathEmberBurstsSkipped;
            // 仅保留旧 FourPlayerLifecycleScenario 反射字段；不作为现役原生 Trigger stream 的验收证据。
            public long deathExplosionFlagsSeen, deathExplosionVfxSpawned, deathExplosionVfxMissing;
        }

        private readonly DeathFxState deathFxState = new DeathFxState();
        private string deathLastVariantVfx = "none";
        // R10.3 (plan 13.5 dissolve row): the shader timeline the receiving end really ran, its endpoint,
        // and the two reasons it could not run it.  `lastValue` is kept because the body itself is gone by
        // the time a run reads its facts.
        private long deathDissolvePlays, deathDissolveMissing;
        private float deathDissolveLastValue = -1f;
        // What the descriptor asked this end to present, kept apart from what it really presented.
        private string deathVariantWanted = "none";
        private long deathFxReplays, deathFxAnimations;
        // The profile's own accounting: which path resolved the clip, and whether the timeline ended on the
        // clip's own end or on its bound.  These are read as evidence; the assertion is the body itself.
        private long deathDirectionalPlays, deathAnglePlays, deathLegacyPlays;
        // 无描述符（丢包）时按尸体自身朝向解析成功的次数，以及那一次走的是哪条路径
        // （`directional` = 游戏方向表选的 clip；`by-angle` = 角度表；`override` = 本体指定）。
        private long deathFacingPlays;
        private string deathLastFallbackPath = "-";
        private long deathTimelineClipDone, deathTimelineTimeouts;
        // R5 (plan 8.5.4/8.6, E01/E02): the presentation's lifecycle accounting and
        // its terminal->disposed latency.  The ledger is Unity-free so every exit
        // path (clip done, missing entry, timeout, floor change, disconnect) is
        // offline-tested, and the gauge can never go negative or stay stuck.
        private readonly RetiringVisualLedger retiringVisuals = new RetiringVisualLedger();
        // The other two R5 metrics of plan 8.6: spawnReceived -> renderer/colliderReady
        // and terminalReceived -> collisionOff (the harm-end target is "within two
        // frames of receipt", so the collision number is the handler's own work).
        private float enemySpawnToReadyMs, enemySpawnToReadyMaxMs;
        private float terminalToCollisionOffMs, terminalToCollisionOffMaxMs;
        // The token of the presentation this coroutine owns: the *instance id* of the
        // native body, never just the wire id, so an entity that is handed the same
        // id after a floor change can never be destroyed by an old presentation (E02).
        private struct PendingEnemyDeathVisual
        {
            public EnemyState state;
            public EnemyDeathDescriptor? descriptor;
        }
        private readonly Queue<PendingEnemyDeathVisual> pendingEnemyDeathVisuals = new Queue<PendingEnemyDeathVisual>();
        private sealed class EnemyDeathPlayback
        {
            public GameObject body;
            public System.Collections.IEnumerator routine;
        }
        private readonly Dictionary<int, EnemyDeathPlayback> activeEnemyDeaths =
            new Dictionary<int, EnemyDeathPlayback>();

        // 本端建出来的原生尸体（session/场景清理时要一起收，和产品自己创建别的对象一样）。
        private readonly List<GameObject> corpseObjects = new List<GameObject>();
        private long deathFxNativeCorpses;
        private long deathFxCorpseNoPrefab;
        // R10.3（计划 13.5「火死」行）：权威端送来的死亡色有没有真的落到尸体材质上。
        private long deathCorpseTintApplied, deathCorpseTintMissing;


        private struct DeathFxEnemy : EnemyDeathFxFlow.IEnemy
        {
            internal EnemyState state;
            public bool Exists { get { return state != null; } }
            public AIActor Actor { get { return state.actor; } }
            public ushort Id { get { return state.wireId; } }
            public string Guid { get { return state.guid; } }
            public bool Displacer { get { return state.displacerImage; } }
            public void Restore()
            {
                if (state.replica != null && state.replica.rootPlayback != null) state.replica.rootPlayback.Restore();
            }
        }
        internal struct DeathFxPort
        {
            private readonly EtgMultiplayerPlugin owner;
            internal DeathFxPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
            internal RetiringVisualLedger Ledger { get { return owner.retiringVisuals; } }
            internal List<GameObject> Corpses { get { return owner.corpseObjects; } }
            internal List<GameObject> Clones { get { return owner.deathFxCorpses; } }
            internal byte EffectTint { get { return DeathFlagEffectTint; } }
            internal byte ZeroDirection { get { return DeathFlagZeroCorpseDirection; } }
            internal void Start(System.Collections.IEnumerator routine) { owner.StartCoroutine(routine); }
            internal void BeginPlayback(int token, GameObject body, System.Collections.IEnumerator routine)
            {
                owner.activeEnemyDeaths.Add(token, new EnemyDeathPlayback { body = body, routine = routine });
                owner.StartCoroutine(routine);
            }
            internal void RemovePlayback(int token) { owner.activeEnemyDeaths.Remove(token); }
            internal void ClearPending()
            {
                owner.pendingDeathDescriptors.Clear();
                while (owner.pendingEnemyDeathVisuals.Count != 0)
                {
                    EnemyState state = owner.pendingEnemyDeathVisuals.Dequeue().state;
                    if (state != null && state.actor != null) UnityEngine.Object.Destroy(state.actor.gameObject);
                }
                foreach (EnemyDeathPlayback playback in owner.activeEnemyDeaths.Values)
                {
                    owner.StopCoroutine(playback.routine);
                    if (playback.body != null) UnityEngine.Object.Destroy(playback.body);
                }
                owner.activeEnemyDeaths.Clear();
                owner.bulletKingNativeShows.Clear();
            }
            internal void RegisterCorpseFollower(ushort id, GameObject corpse) { owner.RegisterCorpseFollower(id, corpse); }
            internal void ReplayPendingDyingPosition(ushort id) { owner.ReplayPendingDyingPosition(id); }
            internal void PresentBlackPhantomDeath(AIActor actor, EnemyDeathDescriptor? descriptor) { owner.PresentBlackPhantomDeath(actor, descriptor); }
            internal void LogBoth(string message) { owner.LogBoth(message); }
            internal void CountDeathFxReplays() { owner.deathFxReplays++; }
            internal void CountDeathDescriptorsApplied() { owner.deathDescriptorsApplied++; }
            internal void CountDeathEffectMissing() { owner.deathFxState.deathEffectMissing++; }
            internal void CountDeathEffectSpawned() { owner.deathFxState.deathEffectSpawned++; }
            internal void CountDeathEmberBurstsSkipped() { owner.deathFxState.deathEmberBurstsSkipped++; }
            internal void CountDeathEmberBursts() { owner.deathFxState.deathEmberBursts++; }
            internal void CountDeathDissolvePlays() { owner.deathDissolvePlays++; }
            internal void CountDeathDissolveMissing() { owner.deathDissolveMissing++; }
            internal void CountDeathVariantFreezePlays() { owner.deathVariantFreezePlays++; }
            internal void CountDeathVariantShatterPlays() { owner.deathVariantShatterPlays++; }
            internal void CountDeathVariantQuickShatterPlays() { owner.deathVariantQuickShatterPlays++; }
            internal void CountDeathDirectionalPlays() { owner.deathDirectionalPlays++; }
            internal void CountDeathAnglePlays() { owner.deathAnglePlays++; }
            internal void CountDeathLegacyPlays() { owner.deathLegacyPlays++; }
            internal void CountDeathFacingPlays() { owner.deathFacingPlays++; }
            internal void CountDeathFxAnimations() { owner.deathFxAnimations++; }
            internal void CountDeathTimelineClipDone() { owner.deathTimelineClipDone++; }
            internal void CountDeathTimelineTimeouts() { owner.deathTimelineTimeouts++; }
            internal void CountDeathFxCorpseSkips() { owner.deathFxCorpseSkips++; }
            internal void CountDeathFxCorpseBodyMissing() { owner.deathFxCorpseBodyMissing++; }
            internal void CountDeathFxCorpseRendererMissing() { owner.deathFxCorpseRendererMissing++; }
            internal void CountDeathFxCorpsesBuilt() { owner.deathFxCorpsesBuilt++; }
            internal void CountDeathFxCorpseNoPrefab() { owner.deathFxCorpseNoPrefab++; }
            internal void CountDeathCorpseTintApplied() { owner.deathCorpseTintApplied++; }
            internal void CountDeathCorpseTintMissing() { owner.deathCorpseTintMissing++; }
            internal void CountDeathFxNativeCorpses() { owner.deathFxNativeCorpses++; }
            internal void CountDeathShatterVfxMissing() { owner.deathShatterVfxMissing++; }
            internal void CountDeathShatterVfxSpawned() { owner.deathShatterVfxSpawned++; }
            internal void CountDeathVariantControllerMissing() { owner.deathVariantControllerMissing++; }
            internal void CountDeathVariantClipMissing() { owner.deathVariantClipMissing++; }
            internal float DeathDissolveLastValue { set { owner.deathDissolveLastValue = value; } }
            internal string DeathLastClipName { set { owner.deathLastClipName = value; } }
            internal string DeathLastVariant { set { owner.deathLastVariant = value; } }
            internal string DeathLastVariantVfx { set { owner.deathLastVariantVfx = value; } }
            internal string DeathVariantWanted { set { owner.deathVariantWanted = value; } }
            internal string DeathLastFallbackPath { set { owner.deathLastFallbackPath = value; } }
            internal bool CorpseShadersPrewarmed { set { owner.corpseShadersPrewarmed = value; } }
        }

        private void QueueEnemyDeathVisuals(EnemyState state, EnemyDeathDescriptor? descriptor)
        {
            pendingEnemyDeathVisuals.Enqueue(new PendingEnemyDeathVisual { state = state, descriptor = descriptor });
        }

        private void TickEnemyDeathPresentations()
        {
            while (pendingEnemyDeathVisuals.Count != 0)
            {
                PendingEnemyDeathVisual pending = pendingEnemyDeathVisuals.Dequeue();
                ReplayEnemyDeathVisuals(pending.state, pending.descriptor);
            }
        }

        private void ReplayEnemyDeathVisuals(EnemyState st, EnemyDeathDescriptor? descriptor)
        {
            EnemyDeathFxFlow.ReplayEnemyDeathVisuals(new DeathFxPort(this), new DeathFxEnemy { state = st }, descriptor);
        }

        private static bool IsDisplacerImage(EnemyState state, AIActor actor)
        {
            return EnemyDeathFxFlow.IsDisplacerImage(new DeathFxEnemy { state = state }, actor);
        }

        private void PresentDeathParticles(AIActor actor, EnemyDeathDescriptor? descriptor)
        {
            EnemyDeathFxFlow.PresentDeathParticles(new DeathFxPort(this), actor, descriptor);
        }

        private System.Collections.IEnumerator PlayDeathAnimationThenCorpse(AIActor actor, string guid, int token,
            EnemyDeathDescriptor? descriptor, ushort entityId, bool displacerImage)
        {
            return EnemyDeathFxFlow.PlayDeathAnimationThenCorpse(new DeathFxPort(this), actor, guid, token, descriptor, entityId, displacerImage);
        }

        private bool BuildNativeCorpse(AIActor actor, tk2dBaseSprite body, string guid, ushort entityId,
            EnemyDeathDescriptor? descriptor)
        {
            return EnemyDeathFxFlow.BuildNativeCorpse(new DeathFxPort(this), actor, body, guid, entityId, descriptor);
        }

        private static void TransferNativeCorpseShadow(AIActor actor, GameObject corpse)
        {
            EnemyDeathFxFlow.TransferNativeCorpseShadow(actor, corpse);
        }

        private void ReleaseNativeCorpses(string reason)
        {
            EnemyDeathFxFlow.ReleaseNativeCorpses(new DeathFxPort(this), reason);
        }

        private System.Collections.IEnumerator DissolveTimeline(AIActor actor, Action<bool, float> report)
        {
            return EnemyDeathFxFlow.DissolveTimeline(new DeathFxPort(this), actor, report);
        }

        private void SpawnVariantVfx(AIActor actor, byte variant)
        {
            EnemyDeathFxFlow.SpawnVariantVfx(new DeathFxPort(this), actor, variant);
        }

        private tk2dSpriteAnimationClip VariantClip(AIActor actor, tk2dSpriteAnimator animator, byte variant)
        {
            return EnemyDeathFxFlow.VariantClip(new DeathFxPort(this), actor, animator, variant);
        }

        private static string DeathVariantOf(AIActor actor, tk2dSpriteAnimationClip clip)
        {
            return EnemyDeathFxFlow.DeathVariantOf(actor, clip);
        }

        private tk2dSpriteAnimationClip FindDeathClip(AIActor actor, tk2dSpriteAnimator animator)
        {
            return EnemyDeathFxFlow.FindDeathClip(actor, animator);
        }

        private System.Collections.IEnumerator FadeDeathFxCorpse(GameObject corpse)
        {
            return EnemyDeathFxFlow.FadeDeathFxCorpse(new DeathFxPort(this), corpse);
        }

        private void PrewarmCorpseShaders()
        {
            EnemyDeathFxFlow.PrewarmCorpseShaders(new DeathFxPort(this));
        }

        private void ClearDeathFx()
        {
            EnemyDeathFxFlow.ClearDeathFx(new DeathFxPort(this));
        }
    }
}
