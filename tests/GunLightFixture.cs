using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.Destroyed; }
        public static void Destroy(Object value)
        {
            value.Destroyed = true;
            GameObject root = value as GameObject;
            if (root != null) root.SetActive(false);
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }

    public class MonoBehaviour : Component { }
    public class GameObject : Object
    {
        private readonly List<Component> components = new List<Component>();
        private bool active = true;
        public readonly Transform transform;
        public int layer;
        public GameObject(string name) { transform = AddComponent<Transform>(); }
        public bool activeInHierarchy { get { return active && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public void SetActive(bool value) { active = value; }
        public T AddComponent<T>() where T : Component, new()
        {
            T component = new T { gameObject = this };
            components.Add(component);
            return component;
        }
        public T GetComponent<T>() where T : class { return components.OfType<T>().FirstOrDefault(); }
        public int ComponentCount { get { return components.Count; } }
    }

    public class Transform : Component
    {
        public Transform parent;
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public Vector3 position
        {
            get { return parent == null ? localPosition : parent.TransformPoint(localPosition); }
            set { localPosition = parent == null ? value : parent.InverseTransformPoint(value); }
        }
        public Quaternion rotation
        {
            get { return parent == null ? localRotation : parent.rotation * localRotation; }
        }
        public Vector3 lossyScale { get { return parent == null ? localScale : Vector3.Scale(parent.lossyScale, localScale); } }
        public bool IsChildOf(Transform target)
        {
            for (Transform current = this; current != null; current = current.parent) if (current == target) return true;
            return false;
        }
        public void SetParent(Transform target, bool worldPositionStays)
        {
            Vector3 world = position;
            parent = target;
            if (worldPositionStays) position = world;
        }
        public Vector3 TransformPoint(Vector3 value) { return position + rotation.Rotate(Vector3.Scale(lossyScale, value)); }
        public Vector3 InverseTransformPoint(Vector3 value)
        {
            Vector3 delta = Quaternion.Inverse(rotation).Rotate(value - position), scale = lossyScale;
            return new Vector3(delta.x / scale.x, delta.y / scale.y, delta.z / scale.z);
        }
    }

    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth) { x = horizontal; y = vertical; z = depth; }
        public static Vector3 one { get { return new Vector3(1f, 1f, 1f); } }
        public static Vector3 Scale(Vector3 left, Vector3 right) { return new Vector3(left.x * right.x, left.y * right.y, left.z * right.z); }
        public static Vector3 operator +(Vector3 left, Vector3 right) { return new Vector3(left.x + right.x, left.y + right.y, left.z + right.z); }
        public static Vector3 operator -(Vector3 left, Vector3 right) { return new Vector3(left.x - right.x, left.y - right.y, left.z - right.z); }
    }

    public struct Quaternion
    {
        public float x, y, z, w;
        public Quaternion(float horizontal, float vertical, float depth, float scalar) { x = horizontal; y = vertical; z = depth; w = scalar; }
        public static Quaternion identity { get { return new Quaternion(0f, 0f, 0f, 1f); } }
        public static Quaternion Euler(float horizontal, float vertical, float depth)
        {
            double radians = depth * Math.PI / 360.0;
            return new Quaternion(0f, 0f, (float)Math.Sin(radians), (float)Math.Cos(radians));
        }
        public static Quaternion Inverse(Quaternion value) { return new Quaternion(-value.x, -value.y, -value.z, value.w); }
        public static Quaternion operator *(Quaternion left, Quaternion right)
        {
            return new Quaternion(left.w * right.x + left.x * right.w + left.y * right.z - left.z * right.y,
                left.w * right.y - left.x * right.z + left.y * right.w + left.z * right.x,
                left.w * right.z + left.x * right.y - left.y * right.x + left.z * right.w,
                left.w * right.w - left.x * right.x - left.y * right.y - left.z * right.z);
        }
        internal Vector3 Rotate(Vector3 value)
        {
            Quaternion rotated = this * new Quaternion(value.x, value.y, value.z, 0f) * Inverse(this);
            return new Vector3(rotated.x, rotated.y, rotated.z);
        }
    }

    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
    }
    public enum LightType { Spot, Directional, Point, Area }
    public enum LightShadows { None, Hard, Soft }
    public enum LightRenderMode { Auto, ForcePixel, ForceVertex }
    public class Light : Component
    {
        public bool enabled = true;
        public LightType type;
        public LightShadows shadows;
        public LightRenderMode renderMode;
        public int cullingMask, shadowResolution;
        public Color color;
        public float intensity, range, spotAngle, bounceIntensity, cookieSize, shadowBias, shadowNormalBias, shadowNearPlane, shadowStrength;
        public Object cookie, flare;
    }
    public static class Time { public static float unscaledTime; }
    public class WaitForEndOfFrame { }
    public static class Mathf
    {
        public static float Lerp(float start, float end, float amount) { return start + (end - start) * Math.Max(0f, Math.Min(1f, amount)); }
        public static float InverseLerp(float start, float end, float value) { return start == end ? 0f : Math.Max(0f, Math.Min(1f, (value - start) / (end - start))); }
    }
}

namespace HarmonyLib { public class Harmony { } }
public static class GunLightVectorExtensions
{
    public static Vector3 WithZ(this Vector3 value, float depth) { return new Vector3(value.x, value.y, depth); }
}
public partial class ObjectHeightController
{
    internal void Initialize() { Start(); }
    internal void Advance() { Update(); }
}
public class PickupObject : MonoBehaviour { public int PickupObjectId; }
public class PlayerItem : PickupObject { }
public class PassiveItem : PickupObject { }
public class CurrencyPickup : PickupObject { public bool IsMetaCurrency; }
public partial class Gun : PickupObject
{
    public Light light;
    public float baseLightIntensity;
    public ProjectileModule singleModule;
    public object Volley;
    internal void Charge(float time) { HandleChargeIntensity(singleModule, new ModuleShootData { chargeTime = time }); }
    internal void EndCharge() { EndChargeIntensity(); }
}
public partial class ProjectileModule
{
    public List<ChargeProjectile> chargeProjectiles;
    public partial class ChargeProjectile
    {
        public float ChargeTime, LightIntensity;
        public ChargeProjectileProperties UsedProperties;
    }
}
public class ModuleShootData { public float chargeTime; }
public class PlayerController : MonoBehaviour { public Gun CurrentGun, CurrentSecondaryGun; }
public class tk2dSprite : Component { public readonly FixtureRenderer renderer = new FixtureRenderer(); }
public class FixtureRenderer { public bool enabled = true; }
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public static class PickupObjectDatabase
{
    private static List<PickupObject> items;
    public static Gun GetById(int id) { return id >= 0 && id < items.Count ? items[id] as Gun : null; }
    internal static EtgMultiplayer.CompatPickupWireMap Install(Gun external)
    {
        items = new List<PickupObject>(new PickupObject[external.PickupObjectId + 1]);
        foreach (GunLightResource stock in GunLightResources.All) items[stock.Id] = stock.Create(null);
        items[external.PickupObjectId] = external;
        var catalog = new EtgMultiplayer.CompatPickupCatalog();
        catalog.Register("fixture:lamp", external.PickupObjectId);
        return EtgMultiplayer.CompatPickupWireMap.Build(items, catalog);
    }
}

internal sealed class GunLightResource
{
    internal int Id, CullingMask, Layer;
    internal float BaseIntensity, Intensity, Range, Height, SpotAngle, Bounce;
    internal bool Active;
    internal Color Color;
    internal Vector3 Position;
    internal LightType Type;
    internal LightShadows Shadows;
    internal LightRenderMode RenderMode;
    internal List<ProjectileModule.ChargeProjectile> Tiers;

    internal Gun Create(Transform parent)
    {
        Gun gun = new GameObject("gun").AddComponent<Gun>();
        gun.PickupObjectId = Id; gun.baseLightIntensity = BaseIntensity;
        gun.singleModule = new ProjectileModule { chargeProjectiles = Tiers };
        gun.transform.SetParent(parent, false);
        gun.transform.localPosition = new Vector3(1.25f, 0.4f, -0.1f);
        gun.transform.localRotation = Quaternion.Euler(0f, 0f, 37f);
        Light light = new GameObject("light").AddComponent<Light>();
        light.transform.SetParent(gun.transform, false);
        light.transform.localPosition = Position;
        light.gameObject.layer = Layer; light.gameObject.SetActive(Active);
        light.intensity = Intensity; light.range = Range; light.color = Color;
        light.type = Type; light.shadows = Shadows; light.renderMode = RenderMode;
        light.cullingMask = CullingMask; light.spotAngle = SpotAngle; light.bounceIntensity = Bounce;
        ObjectHeightController controller = light.gameObject.AddComponent<ObjectHeightController>();
        controller.heightOffGround = Height; controller.Initialize(); controller.Advance();
        gun.light = light;
        return gun;
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const ushort NoRemoteGun = ushort.MaxValue;
        private CompatPickupWireMap pickupWireMap;
        private const byte ProtocolRevision = 255;
        private const float ProjectileSnapshotInterval = 0.05f, GameplayHeartbeatInterval = 1f;
        private bool sessionStarted = true, ClientRecoveryBlocked, IsClient;
        private byte mySlot = 1;
        private ushort localEquipmentRevision = 1;
        private int manualPeer, hostFloorCounter = 1, myFloor = 1;
        private uint currentEnvelopeBinding = 71;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> outbound = new List<byte[]>();
        private readonly List<int> recipients = new List<int>();
        private IEnumerator sourceCoroutine;
        private int wrapped;
        private readonly Dictionary<int, RemoteGunVisual> remoteGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteGunVisual> remoteSecondaryGunVisuals = new Dictionary<int, RemoteGunVisual>();
        private readonly Dictionary<int, RemoteWeaponDescriptor> descriptors = new Dictionary<int, RemoteWeaponDescriptor>();
        private sealed class Peer { internal byte assignedSlot; internal uint originBinding; internal int floor = 1, handle; }
        private sealed class RemoteGunVisual { internal GameObject go; internal tk2dSprite sprite; internal ushort gunId; internal bool drawReady; }
        private sealed class RemoteWeaponDescriptor { internal ushort equipmentRevision, gunId, secondaryGunId; internal byte secondaryFlags; }
        private void StartCoroutine(IEnumerator value) { sourceCoroutine = value; }
        private bool LocalVitalsReady() { return GameManager.Instance.PrimaryPlayer != null; }
        private void SendWorldPacket(byte[] packet, int handle) { outbound.Add(packet); }
        private void BroadcastWorldPacket(byte[] packet) { outbound.Add(packet); }
        private void SendTo(byte[] packet, int handle) { outbound.Add(packet); recipients.Add(handle); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { wrapped++; return packet; }
        private Peer PlayerShotPeer(int slot) { return peers.Values.FirstOrDefault(peer => peer.assignedSlot == slot); }
        private RemoteWeaponDescriptor DescriptorFor(int slot)
        { RemoteWeaponDescriptor descriptor; return descriptors.TryGetValue(slot, out descriptor) ? descriptor : null; }

        private static int checks, failures;
        private static void Check(bool passed, string name)
        {
            checks++;
            if (!passed) { failures++; Console.WriteLine("FAIL " + name); }
        }
        private static bool Near(float actual, float expected) { return Math.Abs(actual - expected) < 0.0002f; }
        private static float Intensity(Light light) { return light == null ? float.NaN : light.intensity; }
        private Light RemoteLight(int slot, int hand)
        {
            GunLightView view = gunLightViews[slot, hand];
            return view == null ? null : view.Visual.Light;
        }
        private void SetAnchor(int slot, int hand, int id, ushort revision)
        {
            GameObject root = new GameObject("finalGun");
            var visual = new RemoteGunVisual { go = root, sprite = root.AddComponent<tk2dSprite>(), gunId = (ushort)id, drawReady = true };
            (hand == 0 ? remoteGunVisuals : remoteSecondaryGunVisuals)[slot] = visual;
            root.transform.position = new Vector3(50f + hand * 4f, 90f + hand, -7f);
            root.transform.localRotation = Quaternion.Euler(0f, 0f, -53f);
            RemoteWeaponDescriptor descriptor = DescriptorFor(slot);
            if (descriptor == null) descriptor = descriptors[slot] = new RemoteWeaponDescriptor();
            descriptor.equipmentRevision = revision;
            if (hand == 0) descriptor.gunId = (ushort)id;
            else { descriptor.secondaryGunId = (ushort)id; descriptor.secondaryFlags = 1; }
        }
        private static void Deliver(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver)
        {
            foreach (byte[] packet in sender.outbound)
            {
                Check(GunLightWire.Valid(packet, ProtocolRevision), "source packet passes world boundary");
                Check(receiver.ReceiveGunLight(packet), "actual Receive accepts source state");
            }
            sender.outbound.Clear();
            receiver.TickGunLight();
        }

        internal static int RunFixture()
        {
            PlayerController owner = new GameObject("owner").AddComponent<PlayerController>();
            owner.transform.position = new Vector3(10f, 20f, 3f);
            GameManager.Instance.PrimaryPlayer = owner;
            var sender = new EtgMultiplayerPlugin { IsClient = true };
            var receiver = new EtgMultiplayerPlugin();
            receiver.peers.Add(1, new Peer { assignedSlot = 1, originBinding = 71, handle = 1 });
            GunLightResource mega = GunLightResources.All.First(resource => resource.Id == 36);
            GunLightResource steady = GunLightResources.All.First(resource => resource.Id == 125);
            Gun sourceExternal = steady.Create(owner.transform), localExternal = steady.Create(null);
            sourceExternal.PickupObjectId = 1100; localExternal.PickupObjectId = 1900;
            localExternal.light.cookie = new UnityEngine.Object();
            sender.pickupWireMap = PickupObjectDatabase.Install(sourceExternal);
            receiver.pickupWireMap = PickupObjectDatabase.Install(localExternal);
            Time.unscaledTime = 0f;
            sender.SampleGunLight(owner); Time.unscaledTime = 9f; sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 0, "never-active hands do not flood empty packets");

            foreach (GunLightResource resource in GunLightResources.All)
            {
                owner.CurrentGun = resource.Create(owner.transform);
                receiver.SetAnchor(1, 0, resource.Id, sender.localEquipmentRevision);
                sender.SampleGunLight(owner); Deliver(sender, receiver);
                Light light = receiver.RemoteLight(1, 0);
                Check(light != null && Near(light.intensity, resource.Intensity), "actual prefab intensity " + resource.Id);
                Check(light != null && Near(light.range, resource.Range) && Near(light.color.g, resource.Color.g), "actual prefab range/color " + resource.Id);
                Check(light != null && light.gameObject.ComponentCount == 2 && light.GetComponent<ObjectHeightController>() == null,
                    "pure Light without native gameplay scripts " + resource.Id);
                Check(light != null && Near(light.transform.position.z - light.transform.position.y, -resource.Height), "actual height residual " + resource.Id);
                Time.unscaledTime += 0.1f;
            }

            owner.CurrentGun = mega.Create(owner.transform);
            owner.CurrentSecondaryGun = mega.Create(owner.transform);
            Gun primary = owner.CurrentGun, secondary = owner.CurrentSecondaryGun;
            Check(primary.Volley == null && primary.singleModule.chargeProjectiles.Count > 1, "charge source is native singleModule with empty Volley");
            primary.Charge(0.42f); secondary.EndCharge();
            receiver.SetAnchor(1, 0, 36, 1); receiver.SetAnchor(1, 1, 36, 1);
            sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(Near(primary.light.intensity, 5f) && Near(Intensity(receiver.RemoteLight(1, 0)), 5f), "singleModule charge interpolates to receiver 5");
            Check(Near(Intensity(receiver.RemoteLight(1, 1)), 1f) && receiver.RemoteLight(1, 0) != receiver.RemoteLight(1, 1),
                "same ID primary/secondary instances retain separate intensity");
            primary.Charge(0.84f);
            Time.unscaledTime += 0.01f; sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 0, "continuous intensity obeys snapshot interval");
            Time.unscaledTime += 0.05f; sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(Near(Intensity(receiver.RemoteLight(1, 0)), 8f), "singleModule charge reaches receiver 8");
            primary.EndCharge();
            Time.unscaledTime += 0.06f; sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(Near(primary.light.intensity, 1f) && Near(Intensity(receiver.RemoteLight(1, 0)), 1f), "native EndChargeIntensity returns receiver to 1");

            primary.light.color = new Color(1.4f, 0.2f, 0.3f, 0.6f);
            primary.light.range = 2.7f;
            receiver.remoteGunVisuals[1].sprite.renderer.enabled = false;
            Time.unscaledTime += 0.06f; sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(receiver.RemoteLight(1, 0) != null && receiver.RemoteLight(1, 0).enabled, "hidden gun renderer preserves actual lit source");
            Check(receiver.RemoteLight(1, 0) != null && Near(receiver.RemoteLight(1, 0).color.r, 1.4f)
                && Near(receiver.RemoteLight(1, 0).color.a, 0.6f) && Near(receiver.RemoteLight(1, 0).range, 2.7f), "actual RGBA and range survive wire");
            Vector3 before = receiver.RemoteLight(1, 0).transform.position;
            receiver.remoteGunVisuals[1].go.transform.position += new Vector3(2f, 19f, -30f);
            receiver.TickGunLight();
            Light moved = receiver.RemoteLight(1, 0);
            Check(Near(moved.transform.position.z, moved.transform.position.y + 0.8f)
                && Near(moved.transform.position.y - before.y, 19f), "remote move restores final light depth");
            Check(Near(moved.transform.rotation.z, (receiver.remoteGunVisuals[1].go.transform.rotation *
                Quaternion.Inverse(primary.transform.rotation) * primary.light.transform.rotation).z), "actual relative rotation follows final anchor");
            primary.light.enabled = false;
            sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(!receiver.RemoteLight(1, 0).enabled, "source Light disable is immediate");
            primary.light.enabled = true; primary.light.gameObject.SetActive(false);
            Time.unscaledTime += 0.06f; sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(!receiver.RemoteLight(1, 0).enabled, "inactive source hierarchy stays dark");
            primary.light.gameObject.SetActive(true); sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(receiver.RemoteLight(1, 0).enabled, "source hierarchy reactivation is immediate");

            owner.CurrentGun = steady.Create(owner.transform);
            receiver.SetAnchor(1, 0, 125, 2);
            Transform pendingAnchor;
            bool pendingVisible;
            Check(!receiver.TryGetRemoteGunEffectAnchor(1, false, 125, 1, out pendingAnchor, out pendingVisible)
                && pendingAnchor == receiver.remoteGunVisuals[1].go.transform,
                "descriptor wait identifies the actual matching gun root");
            Check(!receiver.TryGetRemoteGunEffectAnchor(1, false, 36, 1, out pendingAnchor, out pendingVisible)
                && pendingAnchor == null, "different gun never supplies a pending anchor");
            sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(receiver.RemoteLight(1, 0) == null, "old revision cannot illuminate newly selected gun");
            sender.localEquipmentRevision = 2;
            sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 2 && sender.outbound.All(packet => GunLightWire.ReadValidated(packet).EquipmentRevision == 2),
                "revision advances are immediately restated for both hands");
            Deliver(sender, receiver);
            Check(Near(Intensity(receiver.RemoteLight(1, 0)), 5.28f), "steady source retains 5.28 after switch");
            owner.CurrentGun = steady.Create(owner.transform); owner.CurrentGun.light.intensity = 4.25f;
            sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 1, "same ID replacement light instance sends immediately");
            Deliver(sender, receiver);
            Check(Near(Intensity(receiver.RemoteLight(1, 0)), 4.25f), "replacement instance samples its own Light");
            RemoteWeaponDescriptor delayed = receiver.DescriptorFor(1);
            receiver.descriptors.Remove(1); receiver.TickGunLight();
            Check(receiver.RemoteLight(1, 0) == null && receiver.RemoteLight(1, 1) == null, "missing descriptor waits without attaching a light");
            receiver.descriptors[1] = delayed; receiver.TickGunLight();
            Check(Near(Intensity(receiver.RemoteLight(1, 0)), 4.25f) && Near(Intensity(receiver.RemoteLight(1, 1)), 1f),
                "late legitimate descriptor builds pending primary and secondary");
            receiver.remoteGunVisuals[1].drawReady = false; receiver.TickGunLight();
            Check(receiver.RemoteLight(1, 0) == null && receiver.RemoteLight(1, 1) != null, "unready primary leaves matching secondary independent");
            receiver.remoteGunVisuals[1].drawReady = true; receiver.TickGunLight();
            Light beforeGhost = receiver.RemoteLight(1, 0);
            receiver.SetAnchor(1, 0, 125, 2); receiver.TickGunLight();
            Check(receiver.RemoteLight(1, 0) != null && receiver.RemoteLight(1, 0) != beforeGhost && !beforeGhost.enabled,
                "replaced ghost gun retires old light and uses final new anchor");
            receiver.remoteGunVisuals[1].gunId = 36; receiver.TickGunLight();
            Check(receiver.RemoteLight(1, 0) == null && receiver.RemoteLight(1, 1) != null, "different final primary gun refuses old light frame");
            receiver.remoteGunVisuals[1].gunId = 125; receiver.TickGunLight();

            owner.CurrentGun.transform.SetParent(null, true);
            owner.CurrentSecondaryGun = null;
            sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 2 && sender.outbound.All(packet => (packet[7] & GunLightWire.Present) == 0),
                "dropped and unequipped hands send immediate terminals");
            sender.outbound.Clear();
            Check(receiver.RemoteLight(1, 0) != null && receiver.RemoteLight(1, 0).enabled, "lost terminal premise retains old receiver light");
            Time.unscaledTime += 1.01f; sender.SampleGunLight(owner); Deliver(sender, receiver);
            Check(receiver.RemoteLight(1, 0) == null && receiver.RemoteLight(1, 1) == null, "lost terminal repaired by absent heartbeat");

            owner.CurrentGun = mega.Create(owner.transform);
            receiver.SetAnchor(1, 0, 36, 2);
            sender.InstallGunLightHooks(new HarmonyLib.Harmony());
            Check(sender.sourceCoroutine.MoveNext() && sender.sourceCoroutine.Current is WaitForEndOfFrame, "capture waits for native LateUpdate completion");
            owner.CurrentGun.Charge(0.84f);
            owner.CurrentGun.light.GetComponent<ObjectHeightController>().Advance();
            sender.sourceCoroutine.MoveNext(); Deliver(sender, receiver);
            Check(Near(Intensity(receiver.RemoteLight(1, 0)), 8f), "frame-end sampling reads completed native charge");

            byte[] active = GunLightWire.Encode(sender.gunLightSources[0].Frame, ProtocolRevision);
            Check(!receiver.ReceiveGunLight(active), "duplicate sequence is rejected");
            byte[] invalid = (byte[])active.Clone(); invalid[5] = 4;
            Check(!GunLightWire.Valid(invalid, ProtocolRevision), "world boundary rejects invalid slot");
            invalid = (byte[])active.Clone(); ProjectileWire.WriteSingle(invalid, 84, float.NaN);
            Check(!GunLightWire.Valid(invalid, ProtocolRevision), "world boundary rejects invalid light float");
            receiver.peers.Add(2, new Peer { assignedSlot = 2, originBinding = 72, handle = 2 });
            GunLightWire.Frame another = GunLightWire.ReadValidated(active); another.Slot = 2;
            receiver.currentEnvelopeBinding = 72;
            receiver.SetAnchor(2, 0, 36, 2);
            Check(receiver.ReceiveGunLight(GunLightWire.Encode(another, ProtocolRevision)), "second origin accepts its own state");
            receiver.TickGunLight();
            Light otherSlot = receiver.RemoteLight(2, 0);
            receiver.ClearGunLightSlot(1);
            Check(receiver.RemoteLight(1, 0) == null && receiver.RemoteLight(2, 0) == otherSlot && otherSlot.enabled, "slot retirement leaves other origin intact");
            receiver.peers[2].floor = 2; receiver.TickGunLight();
            Check(receiver.RemoteLight(2, 0) == null && !otherSlot.enabled, "floor retirement disables old light");
            receiver.peers[2].floor = 1; receiver.currentEnvelopeBinding = 71;
            GunLightWire.Frame relayed = GunLightWire.ReadValidated(active); relayed.Sequence++;
            receiver.HandleGunLightUplink(GunLightWire.Encode(relayed, ProtocolRevision), receiver.peers[1]);
            Check(receiver.wrapped == 1 && receiver.recipients.SequenceEqual(new[] { 2 }), "uplink authenticates then relays to other peer");
            relayed.Slot = 2;
            receiver.HandleGunLightUplink(GunLightWire.Encode(relayed, ProtocolRevision), receiver.peers[1]);
            Check(receiver.wrapped == 1, "uplink refuses spoofed source slot");
            receiver.TickGunLight();
            Light retired = receiver.RemoteLight(1, 0);
            receiver.sessionStarted = false; receiver.TickGunLight();
            Check(receiver.RemoteLight(1, 0) == null && retired != null && !retired.enabled, "session retirement immediately disables light");
            receiver.sessionStarted = true;
            owner.CurrentGun = sourceExternal; sender.SampleGunLight(owner);
            byte[] externalPacket = sender.outbound.Single(); sender.outbound.Clear();
            GunLightWire.Frame external = GunLightWire.ReadValidated(externalPacket);
            Check(GunLightWire.Valid(externalPacket, ProtocolRevision) && external.GunId == CompatPickupWireMap.FirstExternal,
                "external light sends stable wire ID instead of sender local ID");
            receiver.SetAnchor(1, 0, localExternal.PickupObjectId, sender.localEquipmentRevision);
            receiver.HandleGunLightUplink(externalPacket, receiver.peers[1]); receiver.TickGunLight();
            Light kept = receiver.RemoteLight(1, 0);
            Check(kept != null && kept.enabled && kept.cookie == localExternal.light.cookie
                && kept.transform.parent == receiver.remoteGunVisuals[1].go.transform,
                "external light uses receiver local template and anchor");
            Check(receiver.wrapped == 2 && receiver.recipients.SequenceEqual(new[] { 2, 2 })
                && GunLightWire.ReadValidated(receiver.outbound.Last()).GunId == external.GunId,
                "accepted external light relays wire ID, not receiver local ID");

            GunLightWire.Frame unknown = external; unknown.Sequence++; unknown.GunId = (ushort)localExternal.PickupObjectId;
            byte[] bad = GunLightWire.Encode(unknown, ProtocolRevision);
            Check(GunLightWire.Valid(bad, ProtocolRevision), "unknown Present is structurally valid");
            int wraps = receiver.wrapped, sends = receiver.outbound.Count;
            receiver.HandleGunLightUplink(bad, receiver.peers[1]); receiver.TickGunLight();
            Check(receiver.wrapped == wraps && receiver.outbound.Count == sends, "unknown Present is not relayed");
            Check(receiver.gunLightViews[1, 0].Frame.Sequence == external.Sequence && receiver.RemoteLight(1, 0) == kept
                && kept != null && kept.enabled && !kept.gameObject.Destroyed, "unknown Present preserves accepted sequence and live light");
            unknown.Sequence++;
            Check(!receiver.ReceiveGunLight(GunLightWire.Encode(unknown, ProtocolRevision)), "unknown Present is rejected by Receive");
            unknown.Sequence--; unknown.Flags = 0; unknown.GunId = NoRemoteGun;
            byte[] absent = GunLightWire.Encode(unknown, ProtocolRevision);
            Check(GunLightWire.Valid(absent, ProtocolRevision), "explicit absent state passes wire validation");
            receiver.HandleGunLightUplink(absent, receiver.peers[1]);
            Check(receiver.wrapped == wraps + 1 && receiver.outbound.Count == sends + 1
                && receiver.RemoteLight(1, 0) == null && kept != null && !kept.enabled
                && receiver.gunLightViews[1, 0].Frame.Sequence == unknown.Sequence,
                "explicit absent at rejected sequence clears and relays");
            sender.ClearGunLight(); owner.CurrentGun = null;
            sender.SampleGunLight(owner);
            Check(sender.outbound.Count == 0, "retired source starts without empty heartbeat flood");
            Console.WriteLine("GUN_LIGHT checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}

internal static class GunLightFixture
{
    private static int Main()
    {
        try { return EtgMultiplayer.EtgMultiplayerPlugin.RunFixture(); }
        catch (Exception error) { Console.WriteLine("ERROR " + error); return 2; }
    }
}
