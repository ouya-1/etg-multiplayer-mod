using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine;

namespace EtgMultiplayer
{
    // PR20: Generic Exploder.Explode visual-only presentation exit for long-tail vanilla
    // items and external content mods.
    //
    // Ownership boundary with PR18:
    //   - PR18 (ProjectileHitOrDeath) owns projectile impact / midair death VFX.
    //   - PR20 (ExploderBlast) owns generic Exploder.Explode visual broadcasts.
    //   - Dedicated channels (e.g. enemy ExplodeOnDeath 0xB5) retain ownership when active.
    //
    // Receiver contract:
    //   - Pure visual/audio/screen-shake replay only.
    //   - NEVER invokes Exploder.Explode, DoDefaultExplosion, DoExplode, HandleExplosion,
    //     DoRadialDamage, DoRadialKnockback, DoRadialPush, DoRadialIgnite or
    //     DoRadialMajorBreakableDamage.
    public enum CompatVfxEventOwner : byte
    {
        None = 0,
        ProjectileHitOrDeath = 1,
        ExploderBlast = 2
    }

    public enum CompatExploderSuppressReason : byte
    {
        None = 0,
        ShadowPlayer = 1,
        ShadowProjectile = 2,
        ShadowActionDepth = 3,
        ShadowEffectDepth = 4,
        ReplayReentrant = 5,
        DedicatedChannel = 6,
        OwnedByPr18 = 7,
        DuplicateEvent = 8,
        InvalidFrame = 9,
        OwnSlot = 10
    }

    public static class CompatExploderVfxWire
    {
        public const byte Message = 0x3D;
        public const int Size = 44;
        public const byte MaxOwnerSlot = 3;
        public const byte WorldOwnerSlot = 255;

        public const byte FlagPlayDefaultSfx = 0x01;
        public const byte FlagRotateToNormal = 0x02;
        public const byte FlagDoScreenShake = 0x04;
        public const byte FlagIsFreeze = 0x08;
        public const byte FlagUseDefaultExplosion = 0x10;
        public const byte ValidFlagsMask = 0x1F;

        public const float MaxCoord = 65536f;
        public const float MaxNormal = 65536f;
        public const float MaxRadius = 64f;
        public const float MaxShakeMagnitude = 10f;
        public const float MaxShakeTime = 5f;

        public struct Frame
        {
            public byte OwnerSlot;
            public byte Flags;
            public uint Sequence;
            public float X;
            public float Y;
            public float NormalX;
            public float NormalY;
            public float Radius;
            public float ShakeMagnitude;
            public float ShakeTime;
            public uint EffectHash;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct FloatBits
        {
            [FieldOffset(0)] public float Float;
            [FieldOffset(0)] public uint Bits;
        }

        private static bool IsFiniteBounded(float value, float maxAbs)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= -maxAbs && value <= maxAbs;
        }

        private static bool IsFiniteNonNegativeBounded(float value, float max)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f && value <= max;
        }

        public static bool ValidFrame(ref Frame frame)
        {
            if (frame.Sequence == 0) return false;
            if (frame.OwnerSlot > MaxOwnerSlot && frame.OwnerSlot != WorldOwnerSlot) return false;
            if ((frame.Flags & ~ValidFlagsMask) != 0) return false;
            if (!IsFiniteBounded(frame.X, MaxCoord) || !IsFiniteBounded(frame.Y, MaxCoord)) return false;
            if (!IsFiniteBounded(frame.NormalX, MaxNormal) || !IsFiniteBounded(frame.NormalY, MaxNormal)) return false;
            if (!IsFiniteNonNegativeBounded(frame.Radius, MaxRadius)) return false;
            if (!IsFiniteNonNegativeBounded(frame.ShakeMagnitude, MaxShakeMagnitude)) return false;
            if (!IsFiniteNonNegativeBounded(frame.ShakeTime, MaxShakeTime)) return false;
            return true;
        }

        public static uint HashEffectName(string name)
        {
            if (string.IsNullOrEmpty(name)) return 0u;
            uint hash = 2166136261u;
            for (int i = 0; i < name.Length; i++)
            {
                hash ^= (uint)name[i];
                hash *= 16777619u;
            }
            return hash == 0u ? 1u : hash;
        }

        private static void WriteUInt32(byte[] buffer, int offset, uint value)
        {
            buffer[offset] = (byte)(value & 0xFFu);
            buffer[offset + 1] = (byte)((value >> 8) & 0xFFu);
            buffer[offset + 2] = (byte)((value >> 16) & 0xFFu);
            buffer[offset + 3] = (byte)((value >> 24) & 0xFFu);
        }

        private static uint ReadUInt32(byte[] buffer, int offset)
        {
            return (uint)buffer[offset]
                | ((uint)buffer[offset + 1] << 8)
                | ((uint)buffer[offset + 2] << 16)
                | ((uint)buffer[offset + 3] << 24);
        }

        private static void WriteSingle(byte[] buffer, int offset, float value)
        {
            FloatBits fb = new FloatBits();
            fb.Float = value;
            WriteUInt32(buffer, offset, fb.Bits);
        }

        private static float ReadSingle(byte[] buffer, int offset)
        {
            FloatBits fb = new FloatBits();
            fb.Bits = ReadUInt32(buffer, offset);
            return fb.Float;
        }

        public static bool TryEncode(ref Frame frame, byte revision, byte[] buffer)
        {
            if (buffer == null || buffer.Length < Size || !ValidFrame(ref frame)) return false;
            WriteUInt32(buffer, 0, WireProtocol.Magic);
            buffer[4] = Message;
            buffer[5] = frame.OwnerSlot;
            buffer[6] = frame.Flags;
            buffer[7] = revision;
            WriteUInt32(buffer, 8, frame.Sequence);
            WriteSingle(buffer, 12, frame.X);
            WriteSingle(buffer, 16, frame.Y);
            WriteSingle(buffer, 20, frame.NormalX);
            WriteSingle(buffer, 24, frame.NormalY);
            WriteSingle(buffer, 28, frame.Radius);
            WriteSingle(buffer, 32, frame.ShakeMagnitude);
            WriteSingle(buffer, 36, frame.ShakeTime);
            WriteUInt32(buffer, 40, frame.EffectHash);
            return true;
        }

        public static byte[] Encode(Frame frame, byte revision)
        {
            if (!ValidFrame(ref frame)) return null;
            byte[] buffer = new byte[Size];
            return TryEncode(ref frame, revision, buffer) ? buffer : null;
        }

        public static bool TryRead(byte[] data, byte revision, out Frame frame)
        {
            return TryReadRange(data, 0, data == null ? 0 : data.Length, revision, out frame);
        }

        internal static bool TryReadRange(byte[] data, int start, int packetLength, byte revision, out Frame frame)
        {
            frame = new Frame();
            if (data == null || packetLength != Size) return false;
            if (ReadUInt32(data, start) != WireProtocol.Magic) return false;
            if (data[start + 4] != Message || data[start + 7] != revision) return false;
            frame.OwnerSlot = data[start + 5];
            frame.Flags = data[start + 6];
            frame.Sequence = ReadUInt32(data, start + 8);
            frame.X = ReadSingle(data, start + 12);
            frame.Y = ReadSingle(data, start + 16);
            frame.NormalX = ReadSingle(data, start + 20);
            frame.NormalY = ReadSingle(data, start + 24);
            frame.Radius = ReadSingle(data, start + 28);
            frame.ShakeMagnitude = ReadSingle(data, start + 32);
            frame.ShakeTime = ReadSingle(data, start + 36);
            frame.EffectHash = ReadUInt32(data, start + 40);
            return ValidFrame(ref frame);
        }

        public static bool Valid(byte[] data, byte revision)
        {
            Frame ignored;
            return TryRead(data, revision, out ignored);
        }
    }

    // Zero-allocation hot-path ownership, shadow-guard and deduplication gate shared
    // between runtime Exploder.Explode capture/replay and offline CLR tests.
    public sealed class CompatExploderVfxGate
    {
        public const uint SenderDedupWindowMs = 40u;
        public const uint OwnershipWindowMs = 250u;
        public const uint SenderBurstWindowMs = 50u;
        public const int SenderBurstMaxPerWindow = 6;
        private const int SenderRingSize = 16;
        private const int ReceiverRingSize = 64;
        private const int OwnershipRingSize = 32;

        private struct SenderDedupEntry
        {
            public bool Valid;
            public uint EffectHash;
            public int QX;
            public int QY;
            public int QRadius;
            public uint TimestampMs;
        }

        private struct ReceiverDedupEntry
        {
            public bool Valid;
            public byte OwnerSlot;
            public uint Binding;
            public uint Sequence;
        }

        private struct SourceClaimEntry
        {
            public bool Valid;
            public int SourceKey;
            public CompatVfxEventOwner Owner;
            public uint TimestampMs;
        }

        private readonly SenderDedupEntry[] senderRing = new SenderDedupEntry[SenderRingSize];
        private int senderCursor;
        private bool senderBurstActive;
        private uint senderBurstWindowStartMs;
        private int senderBurstWindowCount;
        private readonly ReceiverDedupEntry[] receiverRing = new ReceiverDedupEntry[ReceiverRingSize];
        private int receiverCursor;
        private readonly SourceClaimEntry[] ownershipRing = new SourceClaimEntry[OwnershipRingSize];
        private int ownershipCursor;

        public static CompatVfxEventOwner ResolveEventOwner(bool hasExplosion)
        {
            return hasExplosion ? CompatVfxEventOwner.ExploderBlast : CompatVfxEventOwner.ProjectileHitOrDeath;
        }

        public bool TryClaimSourceOwner(int sourceKey, CompatVfxEventOwner owner, uint nowMs)
        {
            if (sourceKey == 0 || owner == CompatVfxEventOwner.None) return true;
            for (int i = 0; i < OwnershipRingSize; i++)
            {
                if (!ownershipRing[i].Valid || ownershipRing[i].SourceKey != sourceKey) continue;
                if (unchecked(nowMs - ownershipRing[i].TimestampMs) <= OwnershipWindowMs)
                {
                    if (ownershipRing[i].Owner != owner) return false;
                    ownershipRing[i].TimestampMs = nowMs;
                    return true;
                }
            }
            ownershipRing[ownershipCursor].Valid = true;
            ownershipRing[ownershipCursor].SourceKey = sourceKey;
            ownershipRing[ownershipCursor].Owner = owner;
            ownershipRing[ownershipCursor].TimestampMs = nowMs;
            ownershipCursor = (ownershipCursor + 1) % OwnershipRingSize;
            return true;
        }

        public bool IsSourceOwnedBy(int sourceKey, CompatVfxEventOwner owner, uint nowMs)
        {
            if (sourceKey == 0 || owner == CompatVfxEventOwner.None) return false;
            for (int i = 0; i < OwnershipRingSize; i++)
            {
                if (!ownershipRing[i].Valid || ownershipRing[i].SourceKey != sourceKey) continue;
                if (unchecked(nowMs - ownershipRing[i].TimestampMs) <= OwnershipWindowMs)
                    return ownershipRing[i].Owner == owner;
            }
            return false;
        }

        public bool ShouldSuppressCapture(
            bool isShadowPlayer,
            bool isShadowProjectile,
            int shadowActionDepth,
            int shadowEffectDepth,
            int replayDepth,
            bool ownedByDedicatedChannel,
            int sourceKey,
            uint nowMs,
            out CompatExploderSuppressReason reason)
        {
            if (isShadowPlayer) { reason = CompatExploderSuppressReason.ShadowPlayer; return true; }
            if (isShadowProjectile) { reason = CompatExploderSuppressReason.ShadowProjectile; return true; }
            if (shadowActionDepth > 0) { reason = CompatExploderSuppressReason.ShadowActionDepth; return true; }
            if (shadowEffectDepth > 0) { reason = CompatExploderSuppressReason.ShadowEffectDepth; return true; }
            if (replayDepth > 0) { reason = CompatExploderSuppressReason.ReplayReentrant; return true; }
            if (ownedByDedicatedChannel) { reason = CompatExploderSuppressReason.DedicatedChannel; return true; }
            if (sourceKey != 0 && IsSourceOwnedBy(sourceKey, CompatVfxEventOwner.ProjectileHitOrDeath, nowMs))
            {
                reason = CompatExploderSuppressReason.OwnedByPr18;
                return true;
            }
            reason = CompatExploderSuppressReason.None;
            return false;
        }

        public bool TryAcceptSend(ref CompatExploderVfxWire.Frame frame, int sourceKey, uint nowMs,
            out CompatExploderSuppressReason reason)
        {
            if (!CompatExploderVfxWire.ValidFrame(ref frame))
            {
                reason = CompatExploderSuppressReason.InvalidFrame;
                return false;
            }
            if (sourceKey != 0 && !TryClaimSourceOwner(sourceKey, CompatVfxEventOwner.ExploderBlast, nowMs))
            {
                reason = CompatExploderSuppressReason.OwnedByPr18;
                return false;
            }
            if (!senderBurstActive || unchecked(nowMs - senderBurstWindowStartMs) >= SenderBurstWindowMs)
            {
                senderBurstActive = true;
                senderBurstWindowStartMs = nowMs;
                senderBurstWindowCount = 0;
            }
            if (senderBurstWindowCount >= SenderBurstMaxPerWindow)
            {
                reason = CompatExploderSuppressReason.DuplicateEvent;
                return false;
            }
            int qx = (int)Math.Round(frame.X * 16f);
            int qy = (int)Math.Round(frame.Y * 16f);
            int qr = (int)Math.Round(frame.Radius * 16f);
            for (int i = 0; i < SenderRingSize; i++)
            {
                if (!senderRing[i].Valid) continue;
                if (unchecked(nowMs - senderRing[i].TimestampMs) > SenderDedupWindowMs) continue;
                if (senderRing[i].EffectHash == frame.EffectHash
                    && senderRing[i].QX == qx && senderRing[i].QY == qy && senderRing[i].QRadius == qr)
                {
                    reason = CompatExploderSuppressReason.DuplicateEvent;
                    return false;
                }
            }
            senderRing[senderCursor].Valid = true;
            senderRing[senderCursor].EffectHash = frame.EffectHash;
            senderRing[senderCursor].QX = qx;
            senderRing[senderCursor].QY = qy;
            senderRing[senderCursor].QRadius = qr;
            senderRing[senderCursor].TimestampMs = nowMs;
            senderCursor = (senderCursor + 1) % SenderRingSize;
            senderBurstWindowCount++;
            reason = CompatExploderSuppressReason.None;
            return true;
        }

        public bool TryAcceptReceive(ref CompatExploderVfxWire.Frame frame, byte localSlot, bool skipOwnSlot,
            out CompatExploderSuppressReason reason)
        {
            return TryAcceptReceive(ref frame, localSlot, skipOwnSlot, 0u, out reason);
        }

        internal bool TryAcceptReceive(ref CompatExploderVfxWire.Frame frame, byte localSlot, bool skipOwnSlot,
            uint binding, out CompatExploderSuppressReason reason)
        {
            if (!CompatExploderVfxWire.ValidFrame(ref frame))
            {
                reason = CompatExploderSuppressReason.InvalidFrame;
                return false;
            }
            if (skipOwnSlot && frame.OwnerSlot == localSlot)
            {
                reason = CompatExploderSuppressReason.OwnSlot;
                return false;
            }
            for (int i = 0; i < ReceiverRingSize; i++)
            {
                if (receiverRing[i].Valid && receiverRing[i].OwnerSlot == frame.OwnerSlot
                    && receiverRing[i].Binding == binding && receiverRing[i].Sequence == frame.Sequence)
                {
                    reason = CompatExploderSuppressReason.DuplicateEvent;
                    return false;
                }
            }
            receiverRing[receiverCursor].Valid = true;
            receiverRing[receiverCursor].OwnerSlot = frame.OwnerSlot;
            receiverRing[receiverCursor].Binding = binding;
            receiverRing[receiverCursor].Sequence = frame.Sequence;
            receiverCursor = (receiverCursor + 1) % ReceiverRingSize;
            reason = CompatExploderSuppressReason.None;
            return true;
        }

        internal void ClearReceiver()
        {
            Array.Clear(receiverRing, 0, receiverRing.Length);
            receiverCursor = 0;
        }

        public void Clear()
        {
            Array.Clear(senderRing, 0, senderRing.Length);
            senderCursor = 0;
            senderBurstActive = false;
            senderBurstWindowStartMs = 0u;
            senderBurstWindowCount = 0;
            ClearReceiver();
            Array.Clear(ownershipRing, 0, ownershipRing.Length);
            ownershipCursor = 0;
        }
    }

    public partial class EtgMultiplayerPlugin
    {
        private const byte MsgCompatExploderVfx = CompatExploderVfxWire.Message;
        private sealed class CompatExploderReferenceComparer : IEqualityComparer<object>
        {
            public static readonly CompatExploderReferenceComparer Instance = new CompatExploderReferenceComparer();
            public new bool Equals(object x, object y) { return object.ReferenceEquals(x, y); }
            public int GetHashCode(object obj) { return obj == null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(obj); }
        }

        private readonly CompatExploderVfxGate compatExploderVfxGate = new CompatExploderVfxGate();

        private sealed class CompatExploderVfxState
        {
            internal readonly Dictionary<uint, GameObject> compatExploderEffectPrefabs = new Dictionary<uint, GameObject>();
            internal readonly HashSet<object> compatExploderVisited = new HashSet<object>(CompatExploderReferenceComparer.Instance);
            internal int compatExploderNextPickup; // -1 after the one-time database pass
            internal object compatExploderIndexedSharedSettings;
            internal uint compatExploderVfxSequence;
            internal readonly GameObject[] compatExplosionSoundPool = new GameObject[CompatExplosionSoundPoolSize];
            internal int compatExplosionSoundCursor;
        }

        private readonly CompatExploderVfxState compatExploderState = new CompatExploderVfxState();

        private static readonly Dictionary<Type, System.Reflection.FieldInfo[]> compatExploderScanFields =
            new Dictionary<Type, System.Reflection.FieldInfo[]>();
        private static int compatExploderReplayDepth;

        private void RegisterCompatExploderEffect(ExplosionData data)
        {
            if (data == null || data.effect == null) return;
            uint hash = CompatExploderVfxWire.HashEffectName(data.effect.name);
            if (hash != 0u && !compatExploderState.compatExploderEffectPrefabs.ContainsKey(hash))
                compatExploderState.compatExploderEffectPrefabs[hash] = data.effect;
        }

        private static bool IsCompatExploderScanType(Type t)
        {
            if (t == null || t.IsPrimitive || t.IsEnum || t == typeof(string) || t.IsPointer) return false;
            if (t == typeof(ExplosionData) || t == typeof(GameObject)) return true;
            if (typeof(System.Collections.IList).IsAssignableFrom(t))
            {
                Type elem = t.IsArray ? t.GetElementType()
                    : (t.IsGenericType ? t.GetGenericArguments()[0] : null);
                return elem != null && IsCompatExploderScanType(elem);
            }
            string ns = t.Namespace;
            if (ns != null && (ns.StartsWith("System", StringComparison.Ordinal)
                || ns.StartsWith("UnityEngine", StringComparison.Ordinal)))
                return false;
            string name = t.Name;
            if (name == "Transform" || name == "VFXPool" || name == "VFXComplex" || name == "VFXObject"
                || name == "SpeculativeRigidbody" || name == "PlayerController" || name == "AIActor"
                || name == "HealthHaver" || name == "RoomHandler" || name == "Dungeon"
                || name == "tk2dSprite" || name == "tk2dBaseSprite" || name == "tk2dSpriteAnimator"
                || name == "tk2dSpriteCollectionData" || name == "tk2dSpriteAnimation"
                || name == "Material" || name == "Shader" || name == "Texture"
                || name == "AudioClip" || name == "ScreenShakeSettings")
                return false;
            return !t.IsValueType || name == "ChargeProjectile";
        }

        private static System.Reflection.FieldInfo[] GetCompatExploderScanFields(Type type)
        {
            System.Reflection.FieldInfo[] cached;
            if (compatExploderScanFields.TryGetValue(type, out cached)) return cached;
            List<System.Reflection.FieldInfo> list = new List<System.Reflection.FieldInfo>();
            const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance
                | System.Reflection.BindingFlags.Public
                | System.Reflection.BindingFlags.NonPublic
                | System.Reflection.BindingFlags.DeclaredOnly;
            for (Type t = type;
                t != null && t != typeof(object) && t != typeof(MonoBehaviour)
                && t != typeof(Component) && t != typeof(UnityEngine.Object);
                t = t.BaseType)
            {
                System.Reflection.FieldInfo[] declared = t.GetFields(flags);
                for (int i = 0; i < declared.Length; i++)
                {
                    if (IsCompatExploderScanType(declared[i].FieldType))
                        list.Add(declared[i]);
                }
            }
            cached = list.ToArray();
            compatExploderScanFields[type] = cached;
            return cached;
        }

        private void IndexCompatExploderFromObject(object root, HashSet<object> visited, int depth)
        {
            if (root == null || depth > 6) return;
            UnityEngine.Object uobj = root as UnityEngine.Object;
            if (!object.ReferenceEquals(uobj, null) && uobj == null) return;
            ExplosionData exp = root as ExplosionData;
            if (exp != null)
            {
                RegisterCompatExploderEffect(exp);
                return;
            }
            if (!visited.Add(root)) return;
            GameObject go = root as GameObject;
            if (go != null)
            {
                Component[] components = null;
                try { components = go.GetComponentsInChildren<Component>(true); }
                catch (Exception) { return; }
                if (components != null)
                {
                    for (int i = 0; i < components.Length; i++)
                    {
                        try
                        {
                            if (components[i] != null) IndexCompatExploderFromObject(components[i], visited, depth + 1);
                        }
                        catch (Exception) { }
                    }
                }
                return;
            }
            System.Reflection.FieldInfo[] fields;
            try { fields = GetCompatExploderScanFields(root.GetType()); }
            catch (Exception) { return; }
            for (int i = 0; i < fields.Length; i++)
            {
                object val;
                try { val = fields[i].GetValue(root); }
                catch (Exception) { continue; }
                if (val == null) continue;
                ExplosionData fieldExp = val as ExplosionData;
                if (fieldExp != null)
                {
                    try { RegisterCompatExploderEffect(fieldExp); }
                    catch (Exception) { }
                    continue;
                }
                System.Collections.IList list = val as System.Collections.IList;
                if (list != null)
                {
                    int count;
                    try { count = list.Count; }
                    catch (Exception) { continue; }
                    for (int j = 0; j < count; j++)
                    {
                        try
                        {
                            object item = list[j];
                            if (item != null) IndexCompatExploderFromObject(item, visited, depth + 1);
                        }
                        catch (Exception) { }
                    }
                    continue;
                }
                try
                {
                    Component comp = val as Component;
                    if (comp != null)
                    {
                        GameObject cgo = null;
                        try { cgo = comp.gameObject; }
                        catch (Exception) { }
                        IndexCompatExploderFromObject(cgo != null ? (object)cgo : (object)comp, visited, depth + 1);
                    }
                    else
                    {
                        IndexCompatExploderFromObject(val, visited, depth + 1);
                    }
                }
                catch (Exception) { }
            }
        }

        // Only from the world VFX tick, never receive. Walk at most one root per
        // frame; a missing hash uses the default until its prefab is discovered.
        private void TickCompatExploderIndex()
        {
            try
            {
                object shared = GameManager.HasInstance && GameManager.Instance != null
                    && GameManager.Instance.Dungeon != null
                    ? (object)GameManager.Instance.Dungeon.sharedSettingsPrefab : null;
                UnityEngine.Object sharedUnity = shared as UnityEngine.Object;
                if (!object.ReferenceEquals(sharedUnity, null) && sharedUnity == null)
                    shared = null;
                if (shared != null && !object.ReferenceEquals(shared, compatExploderState.compatExploderIndexedSharedSettings))
                {
                    compatExploderState.compatExploderIndexedSharedSettings = shared;
                    IndexCompatExploderFromObject(shared, compatExploderState.compatExploderVisited, 0);
                    return;
                }

                if (compatExploderState.compatExploderNextPickup < 0 || !PickupObjectDatabase.HasInstance
                    || PickupObjectDatabase.Instance == null) return;
                List<PickupObject> objects = PickupObjectDatabase.Instance.Objects;
                if (objects == null || objects.Count == 0) return;
                if (compatExploderState.compatExploderNextPickup >= objects.Count) { compatExploderState.compatExploderNextPickup = -1; return; }
                PickupObject pickup = objects[compatExploderState.compatExploderNextPickup++];
                if (compatExploderState.compatExploderNextPickup == objects.Count) compatExploderState.compatExploderNextPickup = -1;
                if (pickup == null) return;
                GameObject root = pickup.gameObject;
                IndexCompatExploderFromObject(root != null ? (object)root : pickup, compatExploderState.compatExploderVisited, 0);
            }
            catch (Exception) { }
            finally { if (compatExploderState.compatExploderVisited.Count != 0) compatExploderState.compatExploderVisited.Clear(); }
        }

        private void InstallCompatExploderVfxHooks(Harmony harmony)
        {
            MethodInfo explode = AccessTools.Method(typeof(Exploder), "Explode", new Type[] {
                typeof(Vector3), typeof(ExplosionData), typeof(Vector2), typeof(Action),
                typeof(bool), typeof(CoreDamageTypes), typeof(bool) });
            if (explode == null) return;
            // HarmonyX rule: Exploder.Explode is already patched by ShadowExplodePrefix without __state.
            // CompatExploderVfxPostfix intentionally declares NO __state parameter.
            harmony.Patch(explode, postfix: new HarmonyMethod(
                typeof(EtgMultiplayerPlugin), "CompatExploderVfxPostfix"));
        }

        // Exposed so PR18 hit/death hooks can query/claim ownership against PR20 explosions.
        internal bool TryClaimPr18HitOrDeathSource(int sourceKey)
        {
            return compatExploderVfxGate.TryClaimSourceOwner(
                sourceKey, CompatVfxEventOwner.ProjectileHitOrDeath, unchecked((uint)Environment.TickCount));
        }

        internal bool IsCompatExploderOwned(int sourceKey)
        {
            return compatExploderVfxGate.IsSourceOwnedBy(
                sourceKey, CompatVfxEventOwner.ExploderBlast, unchecked((uint)Environment.TickCount));
        }

        public static void CompatExploderVfxPostfix(Vector3 position, ExplosionData data, Vector2 sourceNormal,
            CoreDamageTypes damageTypes)
        {
            if (data == null) return;
            EtgMultiplayerPlugin plugin = Instance;
            if (plugin == null || !plugin.sessionStarted || (!plugin.hosting && !plugin.IsClient)) return;
            if (plugin.IsClient && plugin.mySlot <= 0) return;

            ExplosionData defaultData = GameManager.HasInstance && GameManager.Instance.Dungeon != null
                && GameManager.Instance.Dungeon.sharedSettingsPrefab != null
                ? GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData : null;
            // Exploder.Explode forwards useDefaultExplosion to DoDefaultExplosion -> Explode(defaultData).
            // Skip the outer redirect so we only observe the resolved call once.
            if (data.useDefaultExplosion && defaultData != null && !ReferenceEquals(data, defaultData)) return;

            PlayerController sourcePlayer = activePlayerExplosionSource != null ? activePlayerExplosionSource.player
                : (pendingPlayerExplosionSource != null ? pendingPlayerExplosionSource.player : null);
            bool isShadowPlayer = sourcePlayer != null && IsShadowPlayer(sourcePlayer);
            bool isShadowProjectile = false;
            if (shadowEffectFrames.Count > 0)
            {
                Projectile activeShadowProj = shadowEffectFrames[shadowEffectFrames.Count - 1] as Projectile;
                if (activeShadowProj != null && IsShadowProjectile(activeShadowProj))
                    isShadowProjectile = true;
            }
            bool ownedByDedicated = nativeExplosionScope != null;
            uint nowMs = unchecked((uint)Environment.TickCount);

            CompatExploderSuppressReason suppressed;
            if (plugin.compatExploderVfxGate.ShouldSuppressCapture(
                isShadowPlayer, isShadowProjectile, shadowActionDepth, shadowEffectDepth,
                compatExploderReplayDepth, ownedByDedicated, 0, nowMs, out suppressed))
                return;

            plugin.CaptureCompatExploderVfx(position, data, sourceNormal, damageTypes, defaultData, nowMs);
        }

        private void CaptureCompatExploderVfx(Vector3 position, ExplosionData data, Vector2 sourceNormal,
            CoreDamageTypes damageTypes, ExplosionData defaultData, uint nowMs)
        {
            uint effectHash = 0u;
            if (data.effect != null)
            {
                effectHash = CompatExploderVfxWire.HashEffectName(data.effect.name);
                if (effectHash != 0u && !compatExploderState.compatExploderEffectPrefabs.ContainsKey(effectHash))
                    compatExploderState.compatExploderEffectPrefabs[effectHash] = data.effect;
            }

            byte flags = 0;
            if (data.playDefaultSFX) flags |= CompatExploderVfxWire.FlagPlayDefaultSfx;
            if (data.rotateEffectToNormal) flags |= CompatExploderVfxWire.FlagRotateToNormal;
            if (data.doScreenShake) flags |= CompatExploderVfxWire.FlagDoScreenShake;
            if (data.isFreezeExplosion || (damageTypes & CoreDamageTypes.Ice) != 0)
                flags |= CompatExploderVfxWire.FlagIsFreeze;
            if (data.useDefaultExplosion || (defaultData != null && ReferenceEquals(data, defaultData)))
                flags |= CompatExploderVfxWire.FlagUseDefaultExplosion;

            float radius = data.damageRadius;
            if (float.IsNaN(radius) || float.IsInfinity(radius) || radius < 0f || radius > CompatExploderVfxWire.MaxRadius)
                return;

            float shakeMag = 0f;
            float shakeTime = 0f;
            if (data.doScreenShake && data.ss != null)
            {
                shakeMag = data.ss.magnitude;
                shakeTime = data.ss.time;
                if (float.IsNaN(shakeMag) || float.IsInfinity(shakeMag) || shakeMag < 0f) shakeMag = 0f;
                else if (shakeMag > CompatExploderVfxWire.MaxShakeMagnitude) shakeMag = CompatExploderVfxWire.MaxShakeMagnitude;
                if (float.IsNaN(shakeTime) || float.IsInfinity(shakeTime) || shakeTime < 0f) shakeTime = 0f;
                else if (shakeTime > CompatExploderVfxWire.MaxShakeTime) shakeTime = CompatExploderVfxWire.MaxShakeTime;
            }

            if (++compatExploderState.compatExploderVfxSequence == 0u) ++compatExploderState.compatExploderVfxSequence;
            CompatExploderVfxWire.Frame frame = new CompatExploderVfxWire.Frame
            {
                OwnerSlot = IsClient ? (byte)mySlot : (byte)0,
                Flags = flags,
                Sequence = compatExploderState.compatExploderVfxSequence,
                X = position.x,
                Y = position.y,
                NormalX = sourceNormal.x,
                NormalY = sourceNormal.y,
                Radius = radius,
                ShakeMagnitude = shakeMag,
                ShakeTime = shakeTime,
                EffectHash = effectHash
            };

            CompatExploderSuppressReason reason;
            if (!compatExploderVfxGate.TryAcceptSend(ref frame, 0, nowMs, out reason)) return;
            byte[] packet = CompatExploderVfxWire.Encode(frame, ProtocolRevision);
            if (packet == null) return;

            if (IsClient) TrySendWorldPacketToPeer(packet, manualPeer);
            else BroadcastWorldPacket(packet);
        }

        private void HandleCompatExploderVfxUplink(byte[] data, Peer connection)
        {
            if (!hosting || IsClient || !sessionStarted || connection == null) return;
            CompatExploderVfxWire.Frame frame;
            if (!CompatExploderVfxWire.TryRead(data, ProtocolRevision, out frame)) return;
            if (!AcceptCompatVisualOrigin(frame.OwnerSlot, connection)) return;
            uint binding = currentEnvelopeBinding;
            CompatExploderSuppressReason reason;
            if (!compatExploderVfxGate.TryAcceptReceive(ref frame, 0, false, binding, out reason)) return;
            RelayCompatVisual(data, connection, binding);
            ReplayCompatExploderVisual(ref frame);
        }

        private void HandleCompatExploderVfx(byte[] data)
        {
            if (!IsClient || !sessionStarted) return;
            CompatExploderVfxWire.Frame frame;
            if (!CompatExploderVfxWire.TryRead(data, ProtocolRevision, out frame)) return;
            int slot = frame.OwnerSlot == CompatExploderVfxWire.WorldOwnerSlot ? 0 : frame.OwnerSlot;
            if (!AcceptCompatVisualOrigin(slot, null)) return;
            CompatExploderSuppressReason reason;
            if (!compatExploderVfxGate.TryAcceptReceive(ref frame, (byte)mySlot, true, currentEnvelopeBinding, out reason)) return;
            ReplayCompatExploderVisual(ref frame);
        }

        // Pure visual/audio/screen-shake replay. NEVER calls Exploder.Explode or any damage/
        // knockback/projectile-clear/breakable-destroy helper.
        private void ReplayCompatExploderVisual(ref CompatExploderVfxWire.Frame frame)
        {
            compatExploderReplayDepth++;
            try
            {
                GameObject prefab = null;
                if (frame.EffectHash != 0u) compatExploderState.compatExploderEffectPrefabs.TryGetValue(frame.EffectHash, out prefab);
                if (prefab == null && GameManager.HasInstance && GameManager.Instance.Dungeon != null
                    && GameManager.Instance.Dungeon.sharedSettingsPrefab != null
                    && GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData != null)
                {
                    prefab = GameManager.Instance.Dungeon.sharedSettingsPrefab.DefaultExplosionData.effect;
                }

                Vector3 position = new Vector3(frame.X, frame.Y, frame.Y);
                Vector2 normal = new Vector2(frame.NormalX, frame.NormalY);
                if (prefab != null && ExplosionVisualPrefabSafe(prefab, 0))
                {
                    Quaternion rotation = (frame.Flags & CompatExploderVfxWire.FlagRotateToNormal) != 0 && normal != Vector2.zero
                        ? Quaternion.Euler(0f, 0f, normal.ToAngle()) : Quaternion.identity;
                    GameObject visual = SpawnManager.SpawnVFX(prefab, position, rotation);
                    if (visual != null)
                    {
                        ExplosionDebrisLauncher[] launchers = visual.GetComponentsInChildren<ExplosionDebrisLauncher>();
                        for (int i = 0; i < launchers.Length; i++)
                        {
                            if (normal == Vector2.zero) launchers[i].Launch();
                            else launchers[i].Launch(normal);
                        }
                        Transform scorch = visual.transform.Find("scorch");
                        if (scorch != null) scorch.gameObject.SetLayerRecursively(LayerMask.NameToLayer("BG_Critical"));
                    }
                }

                if ((frame.Flags & CompatExploderVfxWire.FlagPlayDefaultSfx) != 0)
                {
                    GameObject soundSource = RentCompatExplosionSoundEmitter(position);
                    if (soundSource != null)
                        AkSoundEngine.PostEvent("Play_WPN_grenade_blast_01", soundSource);
                }

                // #20261129-9: Remote teammate explosive weapons (e.g. Lil' Bomber) should not
                // shake other players' cameras.
            }
            finally
            {
                compatExploderReplayDepth--;
            }
        }

        private const int CompatExplosionSoundPoolSize = 8;

        private GameObject RentCompatExplosionSoundEmitter(Vector3 position)
        {
            int idx = compatExploderState.compatExplosionSoundCursor;
            compatExploderState.compatExplosionSoundCursor = (compatExploderState.compatExplosionSoundCursor + 1) % CompatExplosionSoundPoolSize;
            GameObject soundSource = compatExploderState.compatExplosionSoundPool[idx];
            if (soundSource == null)
            {
                soundSource = new GameObject("EtgmCompatExplosionSound_" + idx);
                compatExploderState.compatExplosionSoundPool[idx] = soundSource;
            }
            soundSource.transform.position = position;
            return soundSource;
        }

        private void ClearCompatExploderVfx()
        {
            compatExploderVfxGate.Clear();
            compatExploderState.compatExploderIndexedSharedSettings = null;
            for (int i = 0; i < CompatExplosionSoundPoolSize; i++)
            {
                if (compatExploderState.compatExplosionSoundPool[i] != null)
                {
                    UnityEngine.Object.Destroy(compatExploderState.compatExplosionSoundPool[i], 0f);
                    compatExploderState.compatExplosionSoundPool[i] = null;
                }
            }
            compatExploderState.compatExplosionSoundCursor = 0;
        }
    }
}
