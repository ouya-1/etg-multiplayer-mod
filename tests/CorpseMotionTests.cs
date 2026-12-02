using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.destroyed;
            return leftNull || rightNull ? leftNull == rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object other) { return ReferenceEquals(this, other); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object value) { if (!ReferenceEquals(value, null)) value.destroyed = true; }
    }
    public sealed class Transform { public Vector3 position; }
    public sealed class GameObject : Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        public static long IdentityReads;
        public readonly Transform transform = new Transform();
        public DebrisObject debris;
        public SpeculativeRigidbody body;
        public int GetInstanceID() { IdentityReads++; return id; }
        public T GetComponent<T>() where T : class { return (debris as T) ?? (body as T); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 operator *(Vector2 value, float scale) { return new Vector2(value.x * scale, value.y * scale); }
        public static Vector2 operator /(Vector2 value, float scale) { return value * (1f / scale); }
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float height) { x = horizontal; y = vertical; z = height; }
        public static Vector3 zero { get { return new Vector3(); } }
        public float sqrMagnitude { get { return x * x + y * y + z * z; } }
        public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 operator *(Vector3 value, float scale) { return new Vector3(value.x * scale, value.y * scale, value.z * scale); }
        public static Vector3 operator /(Vector3 value, float scale) { return value * (1f / scale); }
    }
    public static class Mathf
    {
        public static float Clamp(float value, float minimum, float maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static int Clamp(int value, int minimum, int maximum) { return Math.Max(minimum, Math.Min(maximum, value)); }
        public static float Max(float left, float right) { return Math.Max(left, right); }
        public static int RoundToInt(float value) { return (int)Math.Round(value); }
    }
    public static class Time { public static float unscaledTime; }
    public static class Random { public static int Range(int minimum, int maximum) { return minimum; } }
}
public static class VectorExtensions
{
    public static Vector2 XY(this Vector3 value) { return value; }
    public static Vector3 WithY(this Vector3 value, float vertical) { return new Vector3(value.x, vertical, value.z); }
    public static Vector3 Quantize(this Vector3 value, float step)
    {
        return new Vector3((float)Math.Round(value.x / step) * step, (float)Math.Round(value.y / step) * step,
            (float)Math.Round(value.z / step) * step);
    }
}
public class tk2dBaseSprite : UnityEngine.Object { public enum Anchor { MiddleCenter } }
public sealed class tk2dSprite : tk2dBaseSprite
{
    public float HeightOffGround;
    public readonly Transform transform = new Transform();
    public Vector3 WorldBottomCenter { get { return transform.position; } }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { transform.position = position; }
}
public sealed class SpeculativeRigidbody
{
    public Transform transform;
    public Vector3 Position;
    public int Reinitializations;
    public void Reinitialize() { Position = transform.position; Reinitializations++; }
}
public class BraveBehaviour : UnityEngine.Object
{
    public bool enabled = true;
    public GameObject gameObject;
    public Transform transform { get { return gameObject.transform; } }
    public SpeculativeRigidbody specRigidbody { get { return gameObject.body; } }
    public tk2dSprite sprite = new tk2dSprite();
}
public partial class DebrisObject : BraveBehaviour
{
    internal Vector3 m_currentPosition;
    protected Vector3 m_startPosition, m_velocity, m_frameVelocity;
    protected float m_startingHeightOffGround;
    protected Transform m_transform;
    protected bool m_hasBeenTriggered = true, isStatic, isPitFalling, onGround, isFalling, doesDecay;
    public bool ForceUpdateIfDisabled, shouldUseSRBMotion, IsPickupObject, canRotate, IsCorpse = true;
    public float GravityOverride, additionalHeightBoost, angularVelocity, inertialMass = 1f, motionMultiplier = 1f;
    public tk2dSprite shadowSprite;
    public Vector3 UnadjustedDebrisPosition { get { return m_currentPosition; } }
    public Vector3 StartPosition { get { return m_startPosition; } }
    public Vector3 Velocity { get { return m_velocity; } }
    public Vector3 FrameVelocity { get { return m_frameVelocity; } }
    public float StartingHeight { get { return m_startingHeightOffGround; } }
    public bool Grounded { get { return onGround; } }
    public bool Falling { get { return isFalling; } }
    public bool Static { get { return isStatic; } }
    public bool Decaying { get { return doesDecay; } }
    public DebrisObject(GameObject owner, float currentHeight, bool stationary, bool bodyMotion)
    {
        gameObject = owner;
        owner.debris = this;
        m_transform = owner.transform;
        m_startingHeightOffGround = 2.5f;
        m_startPosition = new Vector3(1f, 2f - m_startingHeightOffGround, m_startingHeightOffGround);
        m_currentPosition = new Vector3(1f, 2f, currentHeight);
        m_transform.position = new Vector3(1f, 2f + currentHeight, 9f);
        isStatic = stationary;
        onGround = currentHeight == 0f;
        isFalling = currentHeight < 0f;
        doesDecay = onGround && !stationary;
        shouldUseSRBMotion = bodyMotion;
        sprite.HeightOffGround = onGround ? -1.5f : currentHeight;
        m_velocity = new Vector3(4f, -2f, 0.5f);
        m_frameVelocity = new Vector3(1f, 1f, 0f);
    }
}
public sealed class AIActor { public readonly Transform transform = new Transform(); }
public static class StaticReferenceManager { public static readonly List<GameObject> AllCorpses = new List<GameObject>(); }
public static class SpawnManager { public static bool Despawn(GameObject value) { UnityEngine.Object.Destroy(value); return true; } }

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private bool hosting = true, sessionStarted = true, HasManualPeer;
        private byte mySlot;
        private object manualPeer;
        private const byte ProtocolRevision = 255;
        private sealed class EnemyVfxDyingBody { public AIActor actor; }
        private readonly Dictionary<ushort, EnemyVfxDyingBody> enemyVfxDying = new Dictionary<ushort, EnemyVfxDyingBody>();
        private readonly Dictionary<ushort, object> nativeCorpseOwners = new Dictionary<ushort, object>();
        private readonly List<byte[]> packets = new List<byte[]>();
        private void RememberNativeCorpseOwner(ushort entity) { }
        private void ResetNativeCorpseCapture() { nativeCorpseOwners.Clear(); }
        private void PruneNativeCorpseOwners() { }
        private void RegisterGullOutroReplica(int entity, GameObject corpse) { }
        private void RegisterGullOutroSource(int entity, GameObject corpse) { }
        private void ClearGullOutro() { }
        private void LogBoth(string message) { }
        private bool BroadcastWorldPacket(byte[] data) { packets.Add((byte[])data.Clone()); return true; }
        private byte[] WrapWorldPacket(byte[] data) { return (byte[])data.Clone(); }
        private void SendTo(byte[] data, object peer) { packets.Add(data); }
        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private AIActor EnemyVfxDyingBodyFor(ushort entity)
        {
            EnemyVfxDyingBody body;
            return enemyVfxDying.TryGetValue(entity, out body) ? body.actor : null;
        }
        private static int checks, failures, cases;
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static bool At(Vector3 value, float horizontal, float vertical, float height)
        { return Near(value.x, horizontal) && Near(value.y, vertical) && Near(value.z, height); }
        private static void Check(bool value, string name)
        { checks++; if (!value) { failures++; Console.WriteLine("FAIL " + name); } }
        private static GameObject Corpse(float height, bool stationary, bool bodyMotion, bool collider)
        {
            var corpse = new GameObject();
            new DebrisObject(corpse, height, stationary, bodyMotion);
            if (collider)
                corpse.body = new SpeculativeRigidbody { transform = corpse.transform, Position = corpse.transform.position };
            return corpse;
        }
        private void Deliver(ushort entity, float horizontal, float vertical)
        {
            byte[] packet = new byte[8 + CorpseRecordSize];
            packet[6] = 1;
            Array.Copy(BitConverter.GetBytes(entity), 0, packet, 8, 2);
            Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(horizontal)), 0, packet, 10, 2);
            Array.Copy(BitConverter.GetBytes(QuantiseCorpsePosition(vertical)), 0, packet, 12, 2);
            HandleCorpseState(packet);
        }
        private static void ReceiveAndContinue(bool stationary, bool bodyMotion, bool collider)
        {
            var plugin = new EtgMultiplayerPlugin { hosting = false };
            GameObject corpse = Corpse(0f, stationary, bodyMotion, collider);
            DebrisObject debris = corpse.debris;
            plugin.RegisterCorpseFollower(0, corpse);
            Time.unscaledTime = 2f;
            plugin.Deliver(0, 12.3f, 7.8f);
            Check(At(corpse.transform.position, 12.3f, 7.8f, 9f), "packet applies visual coordinates");
            Check(At(debris.UnadjustedDebrisPosition, 12.3f, 7.8f, 0f), "packet aligns settled native internal coordinates");
            Check(Near(debris.StartingHeight, 2.5f) && At(debris.StartPosition, 1f, -0.5f, 2.5f), "packet preserves native starting height and origin");
            Check(debris.Static == stationary && debris.Grounded && debris.Decaying == !stationary && !debris.Falling,
                "packet preserves settled motion stage");
            Check(debris.Velocity.sqrMagnitude == 0f && debris.FrameVelocity.sqrMagnitude == 0f, "packet clears both native velocities");
            if (collider) Check(At(corpse.body.Position, 12.3f, 7.8f, 9f), "packet immediately moves collider even when native update is static");
            for (int tick = 0; tick < 3; tick++) debris.AdvanceNativeMotion(0.05f);
            Check(At(corpse.transform.position, 12.3f, 7.8f, 9f) && Near(debris.UnadjustedDebrisPosition.z, 0f),
                "continued native motion neither snaps back nor relaunches the corpse");
            Check(Near(debris.sprite.HeightOffGround, -1.5f), "settled depth stays at native final depth");
            debris.ApplyVelocity(new Vector2(4f, -2f));
            debris.AdvanceNativeMotion(0.05f);
            Check(At(corpse.transform.position, 12.5f, 7.7f, 9f), "next native kick starts at the authoritative position");
            Check(Near(plugin.corpseFollowerAligned[0].x, 12.3f) && Near(plugin.corpseFollowerAlignedAt[0], 2f),
                "kick reporting keeps authoritative alignment bookkeeping");
        }
        private static void Airborne(bool bodyMotion, bool falling)
        {
            var plugin = new EtgMultiplayerPlugin { hosting = false };
            float height = falling ? -0.25f : 0.75f;
            GameObject corpse = Corpse(height, false, bodyMotion, bodyMotion);
            DebrisObject debris = corpse.debris;
            plugin.RegisterCorpseFollower(65535, corpse);
            plugin.Deliver(65535, -3.2f, 8.4f);
            Check(At(debris.UnadjustedDebrisPosition, -3.2f, 8.4f - height, height), "packet inverts native y plus z projection using current height");
            Check(!debris.Static && !debris.Grounded && debris.Falling == falling, "airborne or falling stage survives alignment");
            debris.AdvanceNativeMotion(0.1f);
            Check(At(corpse.transform.position, -3.2f, 8.4f, 9f), "first native airborne update retains corrected world position");
            debris.AdvanceNativeMotion(0.05f);
            float displacement = falling ? 0f : -0.05f;
            Check(At(corpse.transform.position, -3.2f, 8.4f + displacement, 9f)
                && Near(debris.UnadjustedDebrisPosition.z, height + displacement), "subsequent native gravity continues from preserved height");
            if (bodyMotion) Check(At(corpse.body.Position, -3.2f, 8.4f + displacement, 9f), "native SRB continuation tracks the corrected position");
            if (!falling) Check(Near(debris.sprite.HeightOffGround, height + displacement), "native airborne sprite height follows continued motion");
        }
        private static void SameTransform()
        {
            var plugin = new EtgMultiplayerPlugin { hosting = false };
            GameObject corpse = Corpse(0f, false, true, true);
            corpse.transform.position = new Vector3(5f, 6f, 9f);
            plugin.RegisterCorpseFollower(7, corpse);
            plugin.Deliver(7, 5f, 6f);
            Check(plugin.corpseFollowersMoved == 0, "equal Transform retains existing moved counter semantics");
            corpse.debris.AdvanceNativeMotion(0.05f);
            Check(At(corpse.transform.position, 5f, 6f, 9f), "equal Transform still repairs stale internal native position");
            plugin.Deliver(7, 5f, 6f);
            Check(Near(corpse.debris.StartingHeight, 2.5f) && Near(corpse.debris.UnadjustedDebrisPosition.z, 0f), "duplicate packet does not restore starting height");
        }
        private static void ForceReinitializeCounterexample()
        {
            GameObject corpse = Corpse(0f, false, false, false);
            corpse.transform.position = new Vector3(5f, 6f, 9f);
            corpse.debris.ClearVelocity();
            corpse.debris.ForceReinitializePosition();
            Check(Near(corpse.debris.UnadjustedDebrisPosition.z, 2.5f), "native ForceReinitializePosition restores starting height instead of current height");
            corpse.debris.AdvanceNativeMotion(0.1f);
            Check(corpse.debris.Velocity.z < 0f && corpse.debris.Grounded,
                "native ForceReinitializePosition reenters gravity while retaining grounded stage");
            corpse.debris.AdvanceNativeMotion(0.1f);
            Check(At(corpse.transform.position, 5f, 5.903f, 9f) && Near(corpse.debris.UnadjustedDebrisPosition.z, 2.403f),
                "native ForceReinitializePosition makes a settled corpse move vertically again");
        }
        private static void OtherReceivePaths()
        {
            var plugin = new EtgMultiplayerPlugin { hosting = false };
            var plain = new GameObject(); plain.transform.position = new Vector3(1f, 2f, 3f);
            plugin.RegisterCorpseFollower(2, plain);
            plugin.Deliver(2, 4f, 5f);
            Check(At(plain.transform.position, 4f, 5f, 3f), "follower without Debris keeps position-only behavior");
            var dying = new AIActor(); dying.transform.position = new Vector3(0f, 0f, 7f);
            plugin.enemyVfxDying[3] = new EnemyVfxDyingBody { actor = dying };
            plugin.Deliver(3, 8f, -9f);
            Check(At(dying.transform.position, 8f, -9f, 7f) && plugin.corpseDyingSamplesApplied == 1, "no-corpse dying body retains existing receiver");
            plugin.Deliver(4, 1f, 2f);
            Check(plugin.corpseFollowMissing == 1 && plugin.corpseRecordsReceived == 3, "missing follower retains counters");
        }
        private void Bind(ushort entity, GameObject corpse)
        {
            int instance = corpse.GetInstanceID();
            corpseEntityByInstance[instance] = entity;
            corpseBoundObjects[instance] = corpse;
            corpseObjectByEntity[entity] = corpse;
        }
        private static void ScanCost()
        {
            foreach (int count in new[] { 16, 32, 64, 128 })
            {
                StaticReferenceManager.AllCorpses.Clear();
                var plugin = new EtgMultiplayerPlugin();
                for (ushort entity = 0; entity < count; entity++)
                {
                    GameObject corpse = Corpse(0f, true, false, false);
                    StaticReferenceManager.AllCorpses.Add(corpse);
                    plugin.Bind(entity, corpse);
                }
                GameObject.IdentityReads = 0;
                plugin.TickCorpseSync(0f);
                Check(GameObject.IdentityReads == 0 && plugin.packets.Count == 0,
                    "registry stays idle before send deadline for " + count + " bound corpses");
                plugin.TickCorpseSync(CorpseSendInterval);
                long identityReads = GameObject.IdentityReads;
                Console.WriteLine("SCAN count=" + count + " identityReads=" + identityReads + " oldTriangular=" + (count * (count + 1) / 2));
                Check(identityReads > 0 && identityReads <= 2 * count, "registry identity query cost is linear for " + count + " bound corpses");
                Check(plugin.corpseBoundObjects.Count == count && plugin.corpseRemovals.Count == 0,
                    "send tick keeps all live bindings");
            }
        }
        private static void RemovalAndReset()
        {
            StaticReferenceManager.AllCorpses.Clear();
            var plugin = new EtgMultiplayerPlugin();
            GameObject live = Corpse(0f, true, false, false);
            GameObject unregistered = Corpse(0f, true, false, false);
            GameObject destroyed = Corpse(0f, true, false, false);
            plugin.Bind(0, live); plugin.Bind(1, unregistered); plugin.Bind(2, destroyed);
            plugin.corpseLastSample[live.GetInstanceID()] = live.transform.position;
            StaticReferenceManager.AllCorpses.Add(live);
            StaticReferenceManager.AllCorpses.Add(live);
            StaticReferenceManager.AllCorpses.Add(null);
            StaticReferenceManager.AllCorpses.Add(destroyed);
            UnityEngine.Object.Destroy(destroyed);
            plugin.TickCorpseSync(0f);
            Check(plugin.corpseBoundObjects.Count == 3 && plugin.packets.Count == 0, "retirement waits for the send tick");
            plugin.TickCorpseSync(CorpseSendInterval);
            Check(plugin.corpseBoundObjects.Count == 1 && plugin.corpseObjectByEntity.ContainsKey(0), "duplicate and null registry rows preserve sole live binding");
            Check(plugin.corpseRemovalJournal.Count == 2 && !plugin.corpseObjectByEntity.ContainsKey(1)
                && !plugin.corpseObjectByEntity.ContainsKey(2), "unregistered and destroyed corpses retire together");
            Check(plugin.packets.Count == 1 && plugin.packets[0][4] == MsgCorpseRemove && plugin.packets[0][6] == 2,
                "retirement sends both removals on the send tick");
            StaticReferenceManager.AllCorpses.Clear();
            plugin.TickCorpseSync(0f);
            plugin.TickCorpseSync(CorpseSendInterval);
            Check(plugin.corpseBoundObjects.Count == 0 && plugin.packets.Count == 2
                && plugin.packets[1][4] == MsgCorpseRemove && plugin.packets[1][6] == 1,
                "next send tick refreshes membership and removes the last corpse");
            Check(plugin.corpseRemovals.Count == 0 && plugin.corpseRemovalJournal.Count == 3, "sent removals retain replay journal");
            var replacement = Corpse(0f, true, false, false);
            StaticReferenceManager.AllCorpses.Add(replacement);
            plugin.FillCorpseScan();
            plugin.ResetCorpseState("fixture floor");
            Check(plugin.corpseScan.Count == 0 && plugin.corpseRemovalJournal.Count == 0 && plugin.corpseObjectByEntity.Count == 0,
                "reset releases original scan and binding state");
            bool membershipCleared = true;
            foreach (FieldInfo field in typeof(EtgMultiplayerPlugin).GetFields(BindingFlags.Instance | BindingFlags.NonPublic))
                if (field.FieldType == typeof(HashSet<int>))
                    membershipCleared &= ((HashSet<int>)field.GetValue(plugin)).Count == 0;
            Check(membershipCleared, "reset releases retained instance membership cache");
        }
        private static void ClaimAndRemovalCadence()
        {
            StaticReferenceManager.AllCorpses.Clear();
            var plugin = new EtgMultiplayerPlugin();
            GameObject corpse = Corpse(0f, true, false, false);
            StaticReferenceManager.AllCorpses.Add(corpse);
            plugin.NoteCorpseClaim(9, corpse.transform.position);
            plugin.TickCorpseSync(0f);
            Check(plugin.corpseClaimsBound == 0, "fallback claim waits for the send tick");
            plugin.TickCorpseSync(CorpseSendInterval);
            Check(plugin.corpseClaimsBound == 1 && plugin.corpseObjectByEntity[9] == corpse, "fallback claim binds on the send tick");
            StaticReferenceManager.AllCorpses.Clear();
            plugin.TickCorpseSync(CorpseSendInterval);
            Check(!plugin.corpseObjectByEntity.ContainsKey(9) && plugin.packets.Count == 2
                && plugin.packets[1][4] == MsgCorpseRemove, "newly bound corpse can retire on the next send tick");
        }
        private static void AccumulateSmallMotion(bool dyingBody)
        {
            StaticReferenceManager.AllCorpses.Clear();
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { hosting = false };
            var sourceActor = new AIActor();
            var targetActor = new AIActor();
            GameObject sourceCorpse = Corpse(0f, true, false, false);
            GameObject targetCorpse = Corpse(0f, true, false, false);
            Transform source = dyingBody ? sourceActor.transform : sourceCorpse.transform;
            Transform target = dyingBody ? targetActor.transform : targetCorpse.transform;
            source.position = new Vector3(0f, 0f, 9f);
            target.position = source.position;
            if (dyingBody)
            {
                host.enemyVfxDying[9] = new EnemyVfxDyingBody { actor = sourceActor };
                client.enemyVfxDying[9] = new EnemyVfxDyingBody { actor = targetActor };
            }
            else
            {
                StaticReferenceManager.AllCorpses.Add(sourceCorpse);
                host.Bind(9, sourceCorpse);
                client.RegisterCorpseFollower(9, targetCorpse);
            }
            int delivered = 0;
            foreach (float direction in new[] { 1f, -1f })
            {
                float origin = source.position.x;
                int frames = direction > 0f ? 120 : 180;
                for (int frame = 0; frame <= frames; frame++)
                {
                    source.position = new Vector3(origin + direction * .005f * frame, 0f, 9f);
                    host.TickCorpseSync(dyingBody ? 0f : CorpseSendInterval);
                    while (delivered < host.packets.Count) client.HandleCorpseState(host.packets[delivered++]);
                }
                Check(Math.Abs(source.position.x - target.position.x) <= .051f,
                    "small motion accumulates into authoritative position packets dying=" + dyingBody + " direction=" + direction);
            }
            Check(delivered > 2, "continuous subthreshold motion emits cumulative updates dying=" + dyingBody);
            int beforeStill = host.packets.Count;
            for (int frame = 0; frame < 4; frame++) host.TickCorpseSync(dyingBody ? 0f : CorpseSendInterval);
            Check(host.packets.Count == beforeStill, "stationary source does not emit duplicates dying=" + dyingBody);
            host.ResetCorpseState("small motion reset");
            Check(host.corpseLastSample.Count == 0 && host.corpseDyingLastSample.Count == 0,
                "reset releases motion emission positions dying=" + dyingBody);
        }
        private static bool ValidReceiverCorpsePacket(byte[] data)
        {
            if (data == null || data.Length < 8 || data[7] != ProtocolRevision) return false;
            if (data[4] == MsgCorpseState)
                return data[6] <= CorpseMaxRecordsPerPacket && data.Length == 8 + data[6] * CorpseRecordSize;
            if (data[4] == MsgCorpseRemove)
                return data[6] <= CorpseRemovalMaxPerPacket && data.Length == 8 + data[6] * 2;
            return false;
        }
        private static void PacketRecordCaps()
        {
            StaticReferenceManager.AllCorpses.Clear();
            var host = new EtgMultiplayerPlugin();
            var client = new EtgMultiplayerPlugin { hosting = false };
            for (ushort entity = 1; entity <= 61; entity++)
            {
                GameObject src = Corpse(0f, true, false, false);
                src.transform.position = new Vector3(entity * 0.5f, 2f, 9f);
                StaticReferenceManager.AllCorpses.Add(src);
                host.Bind(entity, src);
                GameObject dst = Corpse(0f, true, false, false);
                dst.transform.position = new Vector3(0f, 0f, 9f);
                client.RegisterCorpseFollower(entity, dst);
            }
            host.TickCorpseSync(CorpseSendInterval);
            Check(host.packets.Count == 1 && host.packets[0][4] == MsgCorpseState
                && host.packets[0][6] == 60 && ValidReceiverCorpsePacket(host.packets[0]),
                "61 moving corpses cap first MsgCorpseState packet at 60 and pass receiver check");
            host.TickCorpseSync(CorpseSendInterval);
            Check(host.packets.Count == 2 && host.packets[1][4] == MsgCorpseState
                && host.packets[1][6] == 1 && ValidReceiverCorpsePacket(host.packets[1]),
                "remaining 61st corpse emits in follow-up valid packet");
            foreach (byte[] pkt in host.packets) client.HandleCorpseState(pkt);
            Check(client.corpseRecordsReceived == 61 && client.corpseFollowersMoved == 61,
                "all 61 corpses accepted and applied by receiver");

            var dyingHost = new EtgMultiplayerPlugin();
            for (ushort entity = 1; entity <= 61; entity++)
            {
                var actor = new AIActor();
                actor.transform.position = new Vector3(entity * 0.5f, 3f, 7f);
                dyingHost.enemyVfxDying[entity] = new EnemyVfxDyingBody { actor = actor };
            }
            dyingHost.TickCorpseSync(0f);
            Check(dyingHost.packets.Count == 2 && dyingHost.packets[0][6] == 60 && dyingHost.packets[1][6] == 1
                && ValidReceiverCorpsePacket(dyingHost.packets[0]) && ValidReceiverCorpsePacket(dyingHost.packets[1]),
                "61 moving dying bodies split into 60+1 valid packets");

            var removeHost = new EtgMultiplayerPlugin();
            var ids = new List<ushort>();
            for (ushort entity = 1; entity <= 300; entity++) ids.Add(entity);
            int sent = removeHost.SendCorpseRemovalIds(ids);
            Check(sent == 300 && removeHost.packets.Count == 3
                && removeHost.packets[0][6] == 120 && removeHost.packets[1][6] == 120 && removeHost.packets[2][6] == 60
                && ValidReceiverCorpsePacket(removeHost.packets[0])
                && ValidReceiverCorpsePacket(removeHost.packets[1])
                && ValidReceiverCorpsePacket(removeHost.packets[2]),
                "300 corpse removals split into 120+120+60 valid packets without byte truncation");
            ushort expected = 1;
            foreach (byte[] packet in removeHost.packets)
                for (int index = 0; index < packet[6]; index++)
                    Check(BitConverter.ToUInt16(packet, 8 + 2 * index) == expected++, "removal id retained until consumption");
            Check(removeHost.SendCorpseKick(72, new Vector2(-4.3f, 6.7f))
                && removeHost.SendCorpseKick(73, new Vector2(2.2f, -7.9f)), "both kicks are sent");
            byte[] firstKick = removeHost.packets[3], secondKick = removeHost.packets[4];
            Check(firstKick.Length == 14 && secondKick.Length == 14 && firstKick[4] == MsgCorpseKick
                && BitConverter.ToUInt16(firstKick, 8) == 72 && BitConverter.ToInt16(firstKick, 10) == -43
                && BitConverter.ToInt16(firstKick, 12) == 67 && BitConverter.ToUInt16(secondKick, 8) == 73
                && BitConverter.ToInt16(secondKick, 10) == 22 && BitConverter.ToInt16(secondKick, 12) == -79,
                "kick writer preserves signed velocity and previously sent bytes");
            Console.WriteLine("CORPSE_CAPS stateMax=" + CorpseMaxRecordsPerPacket + " removeMax=" + CorpseRemovalMaxPerPacket);
        }
        private static void Run(string name, Action action)
        {
            cases++;
            int previous = failures;
            try { action(); } catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + " " + error); }
            Console.WriteLine((previous == failures ? "PASS " : "FAILED ") + name);
        }
        public static int Main()
        {
            Console.WriteLine("BOUNDARY product Corpses plus native motion slice; Unity object, collider and transport are models; no native runtime or WINDOW evidence.");
            Run("sliding corpse with SRB", delegate { ReceiveAndContinue(false, true, true); });
            Run("sliding corpse without SRB", delegate { ReceiveAndContinue(false, false, false); });
            Run("static corpse collider and next kick", delegate { ReceiveAndContinue(true, true, true); });
            Run("airborne SRB", delegate { Airborne(true, false); });
            Run("airborne transform", delegate { Airborne(false, false); });
            Run("falling height", delegate { Airborne(false, true); });
            Run("same Transform stale clock", SameTransform);
            Run("native ForceReinitialize counterexample", ForceReinitializeCounterexample);
            Run("plain and dying body", OtherReceivePaths);
            Run("scan cost", ScanCost);
            Run("retirement and reset", RemovalAndReset);
            Run("claim and removal cadence", ClaimAndRemovalCadence);
            Run("slow dying body position stream", delegate { AccumulateSmallMotion(true); });
            Run("slow corpse position stream", delegate { AccumulateSmallMotion(false); });
            Run("packet record caps", PacketRecordCaps);
            Console.WriteLine("CORPSE_MOTION checks=" + checks + " failures=" + failures + " cases=" + cases);
            return failures == 0 ? 0 : 1;
        }
    }
}
