using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Mono.Cecil;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        private static int nextId;
        private readonly int id = ++nextId;
        internal bool destroyed;
        public int GetInstanceID() { return id; }
        public static implicit operator bool(Object value) { return value != null; }
        public static bool operator ==(Object left, Object right)
        {
            bool absentLeft = ReferenceEquals(left, null) || left.destroyed;
            bool absentRight = ReferenceEquals(right, null) || right.destroyed;
            return absentLeft || absentRight ? absentLeft == absentRight : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return id; }
        public static GameObject Instantiate(GameObject prefab)
        {
            var clone = new GameObject(prefab.name);
            clone.transform.localPosition = prefab.transform.localPosition;
            clone.transform.localScale = prefab.transform.localScale;
            clone.transform.localRotation = prefab.transform.localRotation;
            tk2dSprite source = prefab.GetComponent<tk2dSprite>();
            if (source != null)
            {
                tk2dSprite sprite = clone.AddComponent<tk2dSprite>();
                sprite.SetSprite(source.Collection, source.spriteId);
                sprite.scale = source.scale;
                sprite.HeightOffGround = source.HeightOffGround;
                sprite.IsPerpendicular = source.IsPerpendicular;
                sprite.color = source.color;
                sprite.gameObject.layer = source.gameObject.layer;
                sprite.renderer.sortingLayerID = source.renderer.sortingLayerID;
                sprite.renderer.sortingOrder = source.renderer.sortingOrder;
            }
            foreach (Transform child in prefab.transform.children.ToArray()) Instantiate(child.gameObject).transform.SetParent(clone.transform, false);
            return clone;
        }
        public static void Destroy(Object value)
        {
            if (value == null) return;
            value.destroyed = true;
            GameObject gameObject = value as GameObject;
            if (ReferenceEquals(gameObject, null)) return;
            gameObject.SetActive(false);
            foreach (Transform child in gameObject.transform.children.ToArray()) Destroy(child.gameObject);
            foreach (Component component in gameObject.components) component.destroyed = true;
        }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class { return gameObject.GetComponentInChildren<T>(); }
        public Renderer renderer { get { return GetComponent<Renderer>(); } }
    }
    public class GameObject : Object
    {
        public readonly string name;
        public int layer;
        private bool active = true;
        public bool activeInHierarchy { get { return active && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public readonly Transform transform;
        internal readonly List<Component> components = new List<Component>();
        public GameObject(string name) { this.name = name; transform = new Transform { gameObject = this }; components.Add(transform); }
        public void SetActive(bool value) { active = value; }
        public T AddComponent<T>() where T : Component, new()
        {
            var component = new T { gameObject = this }; components.Add(component);
            if (component is tk2dSprite) AddComponent<Renderer>();
            return component;
        }
        public T GetComponent<T>() where T : class { return components.FirstOrDefault(component => component is T) as T; }
        public T GetComponentInChildren<T>() where T : class { return GetComponentsInChildren<T>().FirstOrDefault(); }
        public T[] GetComponentsInChildren<T>() where T : class
        {
            return components.OfType<T>().Concat(transform.children.SelectMany(child => child.gameObject.GetComponentsInChildren<T>())).ToArray();
        }
        public T GetOrAddComponent<T>() where T : Component, new() { return GetComponent<T>() ?? AddComponent<T>(); }
    }
    public class Transform : Component
    {
        private Transform parentValue;
        public readonly List<Transform> children = new List<Transform>();
        public Transform parent { get { return parentValue; } set { SetParent(value, true); } }
        public Vector3 localPosition, localScale = new Vector3(1f, 1f, 1f);
        public Quaternion localRotation = Quaternion.Euler(Vector3.zero);
        public Vector3 localEulerAngles { get { return localRotation.eulerAngles; } set { localRotation = Quaternion.Euler(value); } }
        public Quaternion rotation { get { return parent == null ? localRotation : parent.rotation * localRotation; } set { localRotation = parent == null ? value : Quaternion.Inverse(parent.rotation) * value; } }
        public Vector3 lossyScale { get { return parent == null ? localScale : Vector3.Scale(parent.lossyScale, localScale); } }
        public Vector3 position { get { return parent == null ? localPosition : parent.TransformPoint(localPosition); } set { localPosition = parent == null ? value : parent.InverseTransformPoint(value); } }
        public Vector3 TransformPoint(Vector3 point) { return position + rotation.Rotate(Vector3.Scale(lossyScale, point)); }
        public Vector3 InverseTransformPoint(Vector3 point)
        {
            Vector3 rotated = Quaternion.Inverse(rotation).Rotate(point - position), scale = lossyScale;
            return new Vector3(rotated.x / scale.x, rotated.y / scale.y, rotated.z / scale.z);
        }
        public void SetParent(Transform target, bool worldPositionStays)
        {
            Vector3 world = position; Quaternion worldRotation = rotation;
            if (parentValue != null) parentValue.children.Remove(this);
            parentValue = target;
            if (parentValue != null) parentValue.children.Add(this);
            if (worldPositionStays) { position = world; rotation = worldRotation; }
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
        public static Vector3 Scale(Vector3 left, Vector3 right) { return new Vector3(left.x * right.x, left.y * right.y, left.z * right.z); }
        public Vector3 WithX(float value) { return new Vector3(value, y, z); }
        public Vector3 WithY(float value) { return new Vector3(x, value, z); }
    }
    public struct Vector2 { public float x, y; public Vector2(float x, float y) { this.x = x; this.y = y; } }
    public struct Quaternion
    {
        private float angle;
        public Vector3 eulerAngles { get { return new Vector3(0f, 0f, angle); } }
        public static Quaternion Euler(Vector3 angles) { return new Quaternion { angle = angles.z }; }
        public static Quaternion operator *(Quaternion left, Quaternion right) { return new Quaternion { angle = left.angle + right.angle }; }
        public static Quaternion Inverse(Quaternion value) { return new Quaternion { angle = -value.angle }; }
        internal Vector3 Rotate(Vector3 value)
        {
            double radians = angle * Math.PI / 180;
            return new Vector3((float)(value.x * Math.Cos(radians) - value.y * Math.Sin(radians)),
                (float)(value.x * Math.Sin(radians) + value.y * Math.Cos(radians)), value.z);
        }
    }
    public struct Color32
    {
        public byte r, g, b, a;
        public Color32(byte r, byte g, byte b, byte a) { this.r = r; this.g = g; this.b = b; this.a = a; }
    }
    public class Renderer : Component { public bool enabled = true; public int sortingLayerID, sortingOrder; }
    public static class Time { public static float unscaledTime; public static int frameCount; }
    public static class Mathf
    {
        public static int Max(int left, int right) { return Math.Max(left, right); }
        public static float Sign(float value) { return value < 0f ? -1f : 1f; }
    }
    public static class Debug { public static void LogError(string value) { throw new InvalidOperationException(value); } }
    public class ParticleSystem : Component { }
}

public partial class tk2dBaseSprite : Component
{
    public bool ignoresTiltworldDepth, IsPerpendicular = true, independentOrientation;
    public float HeightOffGround;
    public Vector3 scale = new Vector3(1f, 1f, 1f);
    public bool FlipX { get { return scale.x < 0; } set { scale.x = Math.Abs(scale.x) * (value ? -1f : 1f); } }
    public bool FlipY { get { return scale.y < 0; } set { scale.y = Math.Abs(scale.y) * (value ? -1f : 1f); } }
    public Color32 color = new Color32(255, 255, 255, 255);
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    private readonly List<tk2dBaseSprite> attached = new List<tk2dBaseSprite>();
    private Transform m_transform { get { return transform; } }
    public void AttachRenderer(tk2dBaseSprite sprite) { attached.Add(sprite); sprite.IsPerpendicular = IsPerpendicular; }
    public void ForceRotationRebuild() { }
    public void UpdateZDepth()
    {
        if (!ignoresTiltworldDepth) UpdateZDepthInternal(transform.position.y - HeightOffGround, transform.position.y);
    }
    private void UpdateZDepthInternal(float depth, float currentY)
    {
        Vector3 position = transform.position; position.z = depth; transform.position = position;
        foreach (tk2dBaseSprite sprite in attached) if (sprite != null) sprite.UpdateZDepthAttached(depth, currentY, IsPerpendicular);
    }
}
public class tk2dSprite : tk2dBaseSprite
{
    public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; }
    public void SetSprite(string name) { spriteId = name == "battle_standard_back_001" ? 60 : 34; }
}
public class tk2dSpriteCollectionData
{
    public readonly Dictionary<int, tk2dSpriteDefinition.AttachPoint[]> Points = new Dictionary<int, tk2dSpriteDefinition.AttachPoint[]>();
    public tk2dSpriteDefinition.AttachPoint[] GetAttachPoints(int id)
    { tk2dSpriteDefinition.AttachPoint[] result; return Points.TryGetValue(id, out result) ? result : null; }
}
public class tk2dSpriteDefinition
{
    public class AttachPoint { public string name; public Vector3 position; public float angle; }
}
public partial class tk2dSpriteAttachPoint : Component
{
    public tk2dBaseSprite sprite;
    public Transform jetpack;
    public bool ignorePosition, ignoreScale, ignoreRotation, disableEmissionOnUnusedParticleSystems;
    public Transform GetAttachPointByName(string name) { return name == "jetpack" ? jetpack : null; }
    public void ApplyDefinition(Vector3 position, float angle)
    { UpdateAttachPointTransform(new tk2dSpriteDefinition.AttachPoint { position = position, angle = angle }, jetpack); }
}
public static class BraveUtility { public static void EnableEmission(ParticleSystem system, bool enabled) { } }
public static class BraveMathCollege
{
    public static float Atan2Degrees(Vector2 value) { return (float)(Math.Atan2(value.y, value.x) * 180 / Math.PI); }
}
public static class BraveTime { public static void ClearMultiplier(GameObject owner) { } }
public class DebrisObject : Component { }
public class PassiveItem : Component
{
    protected PlayerController m_owner;
    protected bool m_pickedUp;
    public bool m_pickedUpThisRun;
    public int PickupObjectId;
    public static readonly Dictionary<PlayerController, Dictionary<Type, int>> ActiveFlagItems = new Dictionary<PlayerController, Dictionary<Type, int>>();
    protected virtual void Update() { }
    public virtual void Pickup(PlayerController player) { m_owner = player; m_pickedUp = true; player.passiveItems.Add(this); }
    public virtual DebrisObject Drop(PlayerController player)
    { player.passiveItems.Remove(this); m_pickedUp = false; m_owner = null; return gameObject.GetOrAddComponent<DebrisObject>(); }
    protected virtual void OnDestroy() { if (m_owner != null) m_owner.passiveItems.Remove(this); }
}
public class ActorBoundary : Component { public tk2dSprite sprite; }
public sealed partial class PlayerController : ActorBoundary
{
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    private readonly List<tk2dBaseSprite> m_attachedSprites = new List<tk2dBaseSprite>();
    private readonly List<float> m_attachedSpriteDepths = new List<float>();
    public bool IsFalling, IsDodgeRolling, m_handlingQueuedAnimation;
    public float m_currentGunAngle;
    public Vector2 lockedDodgeRollDirection;
    internal int LateCalls;
    internal Vector3 LateTranslation;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void LateUpdate() { LateCalls++; sprite.transform.position += LateTranslation; }
    internal void Depth() { HandleAttachedSpriteDepth(m_currentGunAngle); sprite.UpdateZDepth(); }
}
public sealed class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
    public LevelOverrideState CurrentLevelOverrideState;
}
public static class PickupObjectDatabase
{
    public static BattleStandardItem item;
    public static object GetById(int id) { return id == 529 ? item : null; }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot = 1, floor = 2; internal uint originBinding = 51; internal int handle; }
        private static EtgMultiplayerPlugin Instance;
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 255;
        private const float ProjectileSnapshotInterval = 0.05f;
        private const float GameplayHeartbeatInterval = 1f;
        private bool sessionStarted = true, IsClient, ClientRecoveryBlocked;
        private byte mySlot;
        private int manualPeer, hostFloorCounter = 2, myFloor = 2;
        private uint currentEnvelopeBinding = 51;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private bool LocalVitalsReady() { return sessionStarted && !GameManager.Instance.IsLoadingLevel && !ClientRecoveryBlocked; }
        private Peer PlayerShotPeer(int slot) { Peer owner; return peers.TryGetValue(slot, out owner) ? owner : null; }
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return ghost.GetComponent<tk2dSprite>(); }
        private void SendWorldPacket(byte[] packet, int peer) { sent.Add(WrapPoseForOrigin(packet, (ushort)myFloor, 51)); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(WrapPoseForOrigin(packet, (ushort)hostFloorCounter, 51)); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor, 7, Guid.Parse("12345678-1234-1234-1234-123456789012"), binding); }
        private void SendTo(byte[] packet, int peer) { sent.Add(packet); }
        private static int checks, failures;
        private static string mutation;
        private static void Check(bool condition, string label) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static bool Near(Vector3 left, Vector3 right) { return Near(left.x, right.x) && Near(left.y, right.y) && Near(left.z, right.z); }

        private static PlayerController Owner()
        {
            PlayerController owner = new GameObject("owner").AddComponent<PlayerController>();
            owner.sprite = new GameObject("PlayerSprite").AddComponent<tk2dSprite>();
            owner.sprite.transform.position = new Vector3(12f, 8f, 3f);
            tk2dSpriteAttachPoint attach = owner.sprite.gameObject.AddComponent<tk2dSpriteAttachPoint>();
            attach.sprite = owner.sprite;
            attach.jetpack = new GameObject("jetpack").transform;
            attach.jetpack.SetParent(owner.sprite.transform, false);
            attach.ApplyDefinition(new Vector3(0.125f, 0.875f, 0.25f), 17f);
            return owner;
        }

        private static BattleStandardItem Item()
        {
            BattleStandardItem item = new GameObject("BattleStandard").AddComponent<BattleStandardItem>();
            item.PickupObjectId = 529; item.CharmDurationMultiplier = 1.5f; item.CompanionDamageMultiplier = 1.8f;
            item.OverheadVFXSprite = new GameObject("BattleStandardAttachment");
            tk2dSprite template = new GameObject("sprite#0").AddComponent<tk2dSprite>();
            template.transform.SetParent(item.OverheadVFXSprite.transform, false);
            template.transform.localPosition = new Vector3(-0.375f, -0.25f, -0.25f);
            template.SetSprite(new tk2dSpriteCollectionData(), 34); template.gameObject.layer = 22;
            template.renderer.sortingLayerID = 7; template.renderer.sortingOrder = 9;
            template.color = new Color32(190, 175, 140, 211);
            return item;
        }

        private static void UpdateItem(BattleStandardItem item)
        { typeof(BattleStandardItem).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(item, new object[0]); }
        private static GameObject Root(BattleStandardItem item) { return (GameObject)battleStandardRootField.GetValue(item); }
        private static tk2dSprite SourceSprite(BattleStandardItem item) { return (tk2dSprite)battleStandardSpriteField.GetValue(item); }

        private static byte[] Sample(EtgMultiplayerPlugin sender, PlayerController owner, bool expectPacket = true, float elapsed = 0.1f)
        {
            Instance = sender; GameManager.Instance.PrimaryPlayer = owner;
            Time.unscaledTime += elapsed; Time.frameCount++;
            sender.sent.Clear(); owner.Depth(); owner.LateUpdate();
            Check(sender.sent.Count == (expectPacket ? 1 : 0), expectPacket ? "postfix samples actual current instance after LateUpdate" : "absent source does not flood state channel");
            if (sender.sent.Count == 0) return null;
            byte[] wrapped = sender.sent[0]; WireEnvelope envelope; string reason;
            Check(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out reason), "actual envelope codec accepts floor sample");
            Check(envelope.Floor == 2 && envelope.SessionEpoch == 7 && envelope.OriginBindingId == 51,
                "owner binding floor and session survive envelope");
            byte[] packet = wrapped.Skip(WireProtocol.EnvelopeSize).ToArray();
            Check(PlayerBattleStandardWire.Valid(packet, 255), "actual state validator accepts source sample");
            return packet;
        }

        private static void Deliver(EtgMultiplayerPlugin observer, byte[] packet)
        {
            if (!PlayerBattleStandardWire.Valid(packet, 255)) return;
            if (!observer.IsClient)
            {
                observer.sent.Clear();
                observer.HandlePlayerBattleStandardUplink(packet, observer.peers[packet[5]]);
                WireEnvelope relay; string reason;
                Check(observer.sent.Count == 1 && EnvelopeCodec.TryRead(observer.sent[0], observer.sent[0].Length, out relay, out reason)
                    && relay.OriginBindingId == 51 && relay.Floor == 2 && relay.SessionEpoch == 7, "relay preserves original owner binding");
            }
            else observer.ReceivePlayerBattleStandard(packet);
            observer.TickPlayerBattleStandard();
        }

        private static tk2dSprite Visual(EtgMultiplayerPlugin observer, int slot)
        { return observer.battleStandardViews[slot] == null ? null : observer.battleStandardViews[slot].Visual.Sprite; }

        private static void Matches(EtgMultiplayerPlugin observer, int slot, BattleStandardItem item, PlayerController owner, string label)
        {
            tk2dSprite visual = Visual(observer, slot), source = SourceSprite(item);
            Check(visual != null && source != null, label + " exists");
            if (visual == null || source == null) return;
            tk2dBaseSprite body = observer.ghosts[slot].GetComponent<tk2dSprite>();
            Check(visual.Collection == source.Collection && visual.spriteId == source.spriteId && visual.FlipX == source.FlipX,
                "actual front back sprite and flip reach consumer");
            Transform sourceAnchor = Root(item).transform.parent, currentAnchor = visual.transform.parent;
            Vector3 expected = currentAnchor.TransformPoint(sourceAnchor.InverseTransformPoint(source.transform.position));
            Vector3 sourceDelta = source.transform.position - owner.sprite.transform.position;
            float residual = sourceDelta.z + (owner.sprite.IsPerpendicular ? sourceDelta.y : -sourceDelta.y);
            float deltaY = expected.y - body.transform.position.y;
            expected.z = body.transform.position.z + residual + (body.IsPerpendicular ? -deltaY : deltaY);
            Check(Near(visual.transform.position, expected),
                "actual final body pose and native depth are consumed once");
            Check(Near(visual.transform.localRotation.eulerAngles, (Quaternion.Inverse(sourceAnchor.rotation) * source.transform.rotation).eulerAngles),
                "actual attachment rotation survives transport");
            Check(Near(visual.scale, source.scale) && Near(visual.HeightOffGround, source.HeightOffGround)
                && visual.IsPerpendicular == source.IsPerpendicular && visual.renderer.enabled == (source.gameObject.activeInHierarchy && source.renderer.enabled && body.renderer.enabled),
                "actual renderer visibility height and sprite scale reach consumer");
            Check(visual.renderer.sortingLayerID == source.renderer.sortingLayerID && visual.renderer.sortingOrder == source.renderer.sortingOrder
                && visual.color.a == source.color.a && visual.gameObject.layer == source.gameObject.layer,
                "actual sorting color and layer reach consumer");
            Check(currentAnchor.parent == body.transform && visual.gameObject.components.Count == 3,
                "ghost owns only transform sprite renderer without player or buff");
            Vector3 before = visual.transform.position; visual.UpdateZDepth();
            Check(Near(before, visual.transform.position), "consumer does not recompute native depth");
        }

        private static void Lifecycle(bool clientOwner)
        {
            Time.unscaledTime = 0f;
            int slot = clientOwner ? 1 : 0;
            var sender = new EtgMultiplayerPlugin { IsClient = clientOwner, mySlot = (byte)slot };
            var observer = new EtgMultiplayerPlugin { IsClient = !clientOwner, mySlot = (byte)(clientOwner ? 0 : 1) };
            observer.peers[slot] = new Peer { assignedSlot = slot };
            observer.peers[2] = new Peer { assignedSlot = 2, handle = 2 };
            observer.ghosts[slot] = new GameObject("ghost");
            tk2dSprite body = observer.ghosts[slot].AddComponent<tk2dSprite>();
            body.spriteId = 733; body.transform.position = new Vector3(-4f, 10f, 8f); body.HeightOffGround = 0.65f;
            body.Collection = new tk2dSpriteCollectionData();
            body.Collection.Points[733] = new[] { new tk2dSpriteDefinition.AttachPoint {
                name = "jetpack", position = new Vector3(0.625f, 1.375f, 0f), angle = 41f } };
            body.Collection.Points[734] = new[] { new tk2dSpriteDefinition.AttachPoint {
                name = "jetpack", position = new Vector3(-0.25f, 0.625f, 0.25f), angle = -23f } };
            Vector3 bodyPose = body.transform.position;
            PlayerController owner = Owner();
            BattleStandardItem item = Item(); PickupObjectDatabase.item = item;
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
            var harmony = new Harmony("etgm.banner.fixture." + clientOwner);
            sender.InstallPlayerBattleStandardHooks(harmony);
            try
            {
                Deliver(observer, Sample(sender, owner, false));
                Check(Visual(observer, slot) == null, "no actual native instance means no invented flag");
                owner.passiveItems.Add(item);
                Deliver(observer, Sample(sender, owner, false));
                Check(Visual(observer, slot) == null, "equipment membership alone cannot create a flag");
                for (int frame = 0; frame < 120; frame++) Sample(sender, owner, false, 1f / 60f);
                owner.passiveItems.Clear(); item.Pickup(owner); UpdateItem(item);
                owner.LateTranslation = new Vector3(0.0625f, 0.03125f, -0.125f);
                byte[] first = Sample(sender, owner); Deliver(observer, first);
                Matches(observer, slot, item, owner, "pickup");
                if (first == null) return;
                tk2dSprite anchored = Visual(observer, slot);
                body.spriteId = 734; body.scale = new Vector3(-1f, 1f, 1f);
                observer.TickPlayerBattleStandard();
                Transform expectedJetpack = new GameObject("expected jetpack").transform;
                expectedJetpack.SetParent(body.transform, false);
                var nativePoints = new GameObject("native attach math").AddComponent<tk2dSpriteAttachPoint>();
                nativePoints.sprite = body; nativePoints.jetpack = expectedJetpack;
                nativePoints.ApplyDefinition(body.Collection.Points[734][0].position, body.Collection.Points[734][0].angle);
                Check(anchored != null && Visual(observer, slot) == anchored
                    && Near(anchored.transform.parent.localPosition, expectedJetpack.localPosition)
                    && Near(anchored.transform.parent.localEulerAngles, expectedJetpack.localEulerAngles)
                    && Near(anchored.transform.parent.localScale, expectedJetpack.localScale),
                    "current body frame moves jetpack before a new flag packet");
                Matches(observer, slot, item, owner, "new body frame same packet");
                tk2dSpriteCollectionData oldCollection = body.Collection;
                var costume = new tk2dSpriteCollectionData();
                costume.Points[734] = new[] { new tk2dSpriteDefinition.AttachPoint {
                    name = "jetpack", position = new Vector3(0.875f, -0.25f, 0.125f), angle = 63f } };
                body.Collection = costume; body.IsPerpendicular = false;
                observer.TickPlayerBattleStandard();
                Check(Visual(observer, slot) != null && Near(Visual(observer, slot).transform.parent.localPosition,
                    Vector3.Scale(costume.Points[734][0].position, body.scale)), "current costume collection changes anchor without a new flag packet");
                Matches(observer, slot, item, owner, "costume depth same packet");
                body.Collection = oldCollection; body.IsPerpendicular = true;
                body.spriteId = 733; body.scale = Vector3.one;
                Check(owner.LateCalls > 0, "patched original LateUpdate executes before sample");
                Check(Near(BattleStandardItem.BattleStandardCharmDurationMultiplier, 1.5f)
                    && Near(BattleStandardItem.BattleStandardCompanionDamageMultiplier, 1.8f), "native buff values remain unchanged by observer");
                owner.LateTranslation = Vector3.zero;
                owner.m_currentGunAngle = -90f; owner.IsDodgeRolling = true; owner.m_handlingQueuedAnimation = true;
                owner.lockedDodgeRollDirection = new Vector2(0f, 1f); owner.sprite.FlipX = true;
                owner.sprite.gameObject.GetComponent<tk2dSpriteAttachPoint>().ApplyDefinition(new Vector3(0.375f, 1.125f, 0.5f), 29f);
                UpdateItem(item); byte[] back = Sample(sender, owner); Deliver(observer, back);
                Check(SourceSprite(item).spriteId == 60 && SourceSprite(item).FlipX, "native roll lock overrides unrelated aim input");
                Matches(observer, slot, item, owner, "back roll flip");
                Check(!observer.ReceivePlayerBattleStandard(first), "older frame cannot replace current lifecycle");
                owner.IsFalling = true; UpdateItem(item); byte[] fall = Sample(sender, owner); Deliver(observer, fall);
                Check(Visual(observer, slot) != null && !Visual(observer, slot).renderer.enabled, "fall hides without ending actual instance");
                Matches(observer, slot, item, owner, "fall");
                owner.IsFalling = false; owner.IsDodgeRolling = false; owner.m_handlingQueuedAnimation = false; owner.m_currentGunAngle = -90f;
                owner.sprite.FlipX = false; UpdateItem(item); Deliver(observer, Sample(sender, owner));
                Check(Visual(observer, slot) != null && Visual(observer, slot).renderer.enabled && SourceSprite(item).spriteId == 34,
                    "native fall recovery restores visible front");
                GameObject lost = Root(item); tk2dSprite retired = Visual(observer, slot);
                lost.transform.SetParent(null, true);
                Deliver(observer, Sample(sender, owner));
                Check(Visual(observer, slot) != null && Visual(observer, slot).transform.parent == null
                    && Near(Visual(observer, slot).transform.position, SourceSprite(item).transform.position),
                    "actual parentless instance is represented before native rebuild");
                Time.frameCount = 20; UpdateItem(item); Deliver(observer, Sample(sender, owner));
                Check(Root(item) != null && Root(item) != lost && lost == null && retired == null,
                    "native lost parent rebuild replaces actual identity");
                Matches(observer, slot, item, owner, "lost parent rebuild");
                GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
                UpdateItem(item); byte[] ended = Sample(sender, owner, true, 0.001f);
                Check(ended != null && ended[7] == 0, "terminal sends before the next normal sample");
                Check(Root(item) == null && owner.passiveItems.Contains(item), "native END_TIMES removes attachment while item stays owned");
                Sample(sender, owner, false);
                Deliver(observer, Sample(sender, owner, true, GameplayHeartbeatInterval));
                Check(Visual(observer, slot) == null, "periodic absent state converges after a dropped terminal sample");
                Check(!observer.ReceivePlayerBattleStandard(back), "preterminal old snapshot stays rejected");
                GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
                UpdateItem(item); Deliver(observer, Sample(sender, owner)); Matches(observer, slot, item, owner, "END_TIMES recovery");
                SourceSprite(item).gameObject.SetActive(false); Deliver(observer, Sample(sender, owner));
                Check(Visual(observer, slot) != null && !Visual(observer, slot).renderer.enabled, "inactive source retains identity and hides");
                SourceSprite(item).gameObject.SetActive(true);
                body.renderer.enabled = false; Deliver(observer, Sample(sender, owner));
                Check(Visual(observer, slot) != null && !Visual(observer, slot).renderer.enabled, "hidden final body cannot expose flag");
                body.renderer.enabled = true; observer.TickPlayerBattleStandard();
                tk2dSprite oldVisual = Visual(observer, slot);
                observer.ClearPlayerBattleStandardSlot(slot);
                Check(oldVisual == null && Visual(observer, slot) == null, "ghost retirement clears slot visual and snapshot");
                Deliver(observer, Sample(sender, owner)); Matches(observer, slot, item, owner, "new ghost state");
                oldVisual = Visual(observer, slot);
                observer.ghosts[slot] = new GameObject("replacement ghost");
                tk2dSprite replacement = observer.ghosts[slot].AddComponent<tk2dSprite>();
                replacement.SetSprite(body.Collection, body.spriteId);
                observer.TickPlayerBattleStandard();
                Check(oldVisual == null && Visual(observer, slot) != null && Visual(observer, slot).transform.parent.parent == observer.ghosts[slot].transform,
                    "replacement final body rebinds without stale parent");
                observer.peers[slot].floor = 3; observer.TickPlayerBattleStandard();
                Check(Visual(observer, slot) == null, "floor change retires old visual");
                observer.peers[slot].floor = 2;
                Deliver(observer, Sample(sender, owner));
                observer.ClearPlayerBattleStandard();
                Check(Visual(observer, slot) == null, "session and floor clear remove snapshots");
                Deliver(observer, Sample(sender, owner));
                item.Drop(owner); Deliver(observer, Sample(sender, owner, true, 0.001f));
                Check(Visual(observer, slot) == null, "native Drop ends current attachment");
                item = Item(); PickupObjectDatabase.item = item; item.Pickup(owner); UpdateItem(item); Deliver(observer, Sample(sender, owner));
                typeof(BattleStandardItem).GetMethod("OnDestroy", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(item, new object[0]);
                Deliver(observer, Sample(sender, owner, true, 0.001f));
                Check(Visual(observer, slot) == null, "native Destroy ends current attachment");
                Check(body.spriteId == 733 && Near(body.transform.position, bodyPose) && Near(body.HeightOffGround, 0.65f),
                    "observer preserves final body pose sprite and height");
                byte[] wrong = (byte[])first.Clone(); wrong[5] = (byte)(clientOwner ? 3 : 1);
                Check(!observer.ReceivePlayerBattleStandard(wrong), "unbound or local slot cannot create a flag");
                observer.currentEnvelopeBinding = 999;
                Check(!observer.ReceivePlayerBattleStandard(first), "wrong owner binding cannot consume state");
                Check(PlayerBattleStandardWire.Valid(ended, 255) && ended.Length == PlayerBattleStandardWire.HeaderSize, "absent frame has canonical terminal representation");
                InvalidPackets(first);
            }
            finally { harmony.UnpatchSelf(); observer.ClearPlayerBattleStandard(); }
        }

        private static void InvalidPackets(byte[] present)
        {
            Check(!PlayerBattleStandardWire.Valid(null, 255), "null rejected at boundary");
            foreach (int offset in new[] { 0, 4, 5, 6, 7, 20, 22, 23 })
            {
                byte[] packet = (byte[])present.Clone(); packet[offset] = offset == 6 ? (byte)254 : (byte)255;
                Check(!PlayerBattleStandardWire.Valid(packet, 255), "invalid boundary field " + offset);
            }
            byte[] nan = (byte[])present.Clone(); ProjectileWire.WriteSingle(nan, 32, float.NaN);
            Check(!PlayerBattleStandardWire.Valid(nan, 255), "nonfinite pose rejected at boundary");
            Check(!PlayerBattleStandardWire.Valid(present.Take(40).ToArray(), 255), "truncated pose rejected at boundary");
        }

        private static bool Calls(MethodDefinition method, string type, string name)
        { return method.Body.Instructions.Any(instruction => instruction.Operand is MethodReference && ((MethodReference)instruction.Operand).DeclaringType.Name == type && ((MethodReference)instruction.Operand).Name == name); }

        private static void NativeMetadata(string gameRoot)
        {
            using (ModuleDefinition native = ModuleDefinition.ReadModule(Path.Combine(gameRoot, "EtG_Data/Managed/Assembly-CSharp.dll")))
            {
                TypeDefinition item = native.Types.Single(type => type.Name == "BattleStandardItem");
                Check(item.Fields.Any(field => field.Name == "m_instanceOverhead" && field.FieldType.Name == "GameObject")
                    && item.Fields.Any(field => field.Name == "m_instanceOverheadSprite" && field.FieldType.Name == "tk2dSprite"),
                    "actual assembly exposes exact native source fields");
                MethodDefinition update = item.Methods.Single(method => method.Name == "Update");
                Check(Calls(update, "GameActor", "get_IsFalling") && Calls(update, "PlayerController", "IsBackfacing")
                    && Calls(update, "BattleStandardItem", "DisengageEffect") && Calls(update, "BattleStandardItem", "EngageEffect"),
                    "actual native update contains visibility pose and rebuild lifecycle");
                MethodDefinition engage = item.Methods.Single(method => method.Name == "EngageEffect");
                Check(Calls(engage, "PlayerController", "RegisterAttachedObject") && engage.Body.Instructions.Any(instruction => Equals(instruction.Operand, "jetpack")),
                    "actual native resource registers at jetpack");
                Check(Calls(item.Methods.Single(method => method.Name == "Drop"), "BattleStandardItem", "DisengageEffect")
                    && Calls(item.Methods.Single(method => method.Name == "OnDestroy"), "BattleStandardItem", "DisengageEffect"),
                    "actual Drop and Destroy share native attachment retirement");
                MethodDefinition late = native.Types.Single(type => type.Name == "PlayerController").Methods.Single(method => method.Name == "LateUpdate");
                Check(late.Parameters.Count == 0 && !late.IsStatic, "shipping LateUpdate postfix target has exact signature");
            }
        }

        public static int Main(string[] args)
        {
            mutation = args[0];
            try { NativeMetadata(args[1]); Lifecycle(true); Lifecycle(false); }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
            Console.WriteLine("PLAYER_BATTLE_STANDARD checks=" + checks + " failures=" + failures + " mutation=" + mutation);
            return failures == 0 ? 0 : 1;
        }
    }
}
