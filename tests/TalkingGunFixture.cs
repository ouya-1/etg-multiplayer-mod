using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null) && !value.Destroyed; }
        public static bool operator ==(Object left, Object right)
        {
            bool leftNull = ReferenceEquals(left, null) || left.Destroyed;
            bool rightNull = ReferenceEquals(right, null) || right.Destroyed;
            return leftNull || rightNull ? leftNull && rightNull : ReferenceEquals(left, right);
        }
        public static bool operator !=(Object left, Object right) { return !(left == right); }
        public override bool Equals(object value) { return ReferenceEquals(this, value); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static Object Instantiate(Object prefab) { return TextBoxManager.MakeBox(); }
        public static void Destroy(Object value)
        {
            if (!value) return;
            GameObject root = value as GameObject;
            if (root != null)
            {
                root.SetActive(false);
                foreach (Transform child in root.transform.Children.ToArray()) Destroy(child.gameObject);
                foreach (Component component in root.Components) component.Destroyed = true;
                root.transform.SetParent(null, true);
            }
            value.Destroyed = true;
        }
    }

    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
        public T GetComponentInChildren<T>() where T : class
        {
            T own = GetComponent<T>();
            if (own != null) return own;
            foreach (Transform child in transform.Children)
            {
                T found = child.GetComponentInChildren<T>();
                if (found != null) return found;
            }
            return null;
        }
    }

    public class MonoBehaviour : Component
    {
        public Coroutine StartCoroutine(IEnumerator routine) { return Clock.Start(this, routine); }
    }

    public class GameObject : Object
    {
        public readonly string name;
        public readonly List<Component> Components = new List<Component>();
        public readonly Transform transform;
        public bool activeSelf = true;
        public bool activeInHierarchy { get { return activeSelf && (transform.parent == null || transform.parent.gameObject.activeInHierarchy); } }
        public GameObject(string name) { this.name = name; transform = AddComponent<Transform>(); }
        public T AddComponent<T>() where T : Component, new()
        { T component = new T(); component.gameObject = this; Components.Add(component); return component; }
        public T GetComponent<T>() where T : class
        { return Components.OfType<T>().FirstOrDefault(value => !((Object)(object)value).Destroyed); }
        public void SetActive(bool value)
        {
            bool wasActive = activeInHierarchy;
            activeSelf = value;
            if (wasActive && !value)
                foreach (Component component in Components)
                {
                    MethodInfo method = component.GetType().GetMethod("OnDisable", BindingFlags.Instance | BindingFlags.NonPublic);
                    if (method != null) method.Invoke(component, null);
                }
        }
    }

    public class Transform : Component
    {
        private Transform parentValue;
        public readonly List<Transform> Children = new List<Transform>();
        public Transform parent { get { return parentValue; } set { SetParent(value, true); } }
        public Vector3 localPosition, localScale = Vector3.one;
        public Quaternion localRotation = Quaternion.identity;
        public int childCount { get { return Children.Count; } }
        public Transform GetChild(int index) { return Children[index]; }
        public Vector3 position { get { return parent == null ? localPosition : parent.TransformPoint(localPosition); } set { localPosition = parent == null ? value : parent.InverseTransformPoint(value); } }
        public Quaternion rotation { get { return parent == null ? localRotation : parent.rotation * localRotation; } set { localRotation = parent == null ? value : Quaternion.Inverse(parent.rotation) * value; } }
        public Vector3 lossyScale { get { return parent == null ? localScale : Vector3.Scale(parent.lossyScale, localScale); } }
        public Vector3 TransformPoint(Vector3 point) { return position + rotation.Rotate(Vector3.Scale(lossyScale, point)); }
        public Vector3 InverseTransformPoint(Vector3 point)
        {
            Vector3 delta = Quaternion.Inverse(rotation).Rotate(point - position), scale = lossyScale;
            return new Vector3(delta.x / scale.x, delta.y / scale.y, delta.z / scale.z);
        }
        public void SetParent(Transform value, bool keepWorld)
        {
            Vector3 world = position; Quaternion turn = rotation;
            if (parentValue != null) parentValue.Children.Remove(this);
            parentValue = value;
            if (value != null) value.Children.Add(this);
            if (keepWorld) { position = world; rotation = turn; }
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
        public static Vector3 operator *(Vector3 value, float scalar) { return new Vector3(value.x * scalar, value.y * scalar, value.z * scalar); }
        public static Vector3 Scale(Vector3 left, Vector3 right) { return new Vector3(left.x * right.x, left.y * right.y, left.z * right.z); }
        public static Vector3 Lerp(Vector3 start, Vector3 end, float ratio) { return start + (end - start) * Mathf.Clamp01(ratio); }
    }

    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static Vector2 Lerp(Vector2 start, Vector2 end, float ratio) { return new Vector2(Mathf.Lerp(start.x, end.x, ratio), Mathf.Lerp(start.y, end.y, ratio)); }
    }

    public struct Quaternion
    {
        public float Angle;
        public static Quaternion identity { get { return new Quaternion(); } }
        public static Quaternion Euler(Vector3 value) { return new Quaternion { Angle = value.z }; }
        public static Quaternion Inverse(Quaternion value) { return new Quaternion { Angle = -value.Angle }; }
        public static Quaternion operator *(Quaternion left, Quaternion right) { return new Quaternion { Angle = left.Angle + right.Angle }; }
        public Vector3 Rotate(Vector3 value)
        {
            double radians = Angle * Math.PI / 180.0;
            return new Vector3((float)(value.x * Math.Cos(radians) - value.y * Math.Sin(radians)),
                (float)(value.x * Math.Sin(radians) + value.y * Math.Cos(radians)), value.z);
        }
    }

    public static class Mathf
    {
        public static float Clamp01(float value) { return Math.Max(0f, Math.Min(1f, value)); }
        public static float Lerp(float start, float end, float ratio) { return start + (end - start) * Clamp01(ratio); }
        public static float SmoothStep(float start, float end, float ratio) { ratio = Clamp01(ratio); return Lerp(start, end, ratio * ratio * (3f - 2f * ratio)); }
    }
    public static class Time { public static float unscaledTime; }
    public class WaitForSeconds { public readonly float Seconds; public WaitForSeconds(float seconds) { Seconds = seconds; } }
    public static class Random { public static float Next = .25f; public static int Reads; public static float value { get { Reads++; return Next; } } }
    public sealed class Coroutine { internal MonoBehaviour Owner; internal IEnumerator Routine; internal float Resume; }
    public static class Clock
    {
        private static readonly List<Coroutine> routines = new List<Coroutine>();
        public static Coroutine Start(MonoBehaviour owner, IEnumerator routine)
        {
            Coroutine item = new Coroutine { Owner = owner, Routine = routine };
            Advance(item);
            return item;
        }
        private static void Advance(Coroutine item)
        {
            routines.Remove(item);
            if (!item.Owner || !item.Owner.gameObject.activeInHierarchy || !item.Routine.MoveNext()) return;
            WaitForSeconds wait = item.Routine.Current as WaitForSeconds;
            item.Resume = Time.unscaledTime + (wait == null ? .001f : wait.Seconds);
            routines.Add(item);
        }
        public static void Step(float delta)
        {
            Time.unscaledTime += delta;
            GameManager.INVARIANT_DELTA_TIME = delta;
            foreach (Coroutine routine in routines.ToArray()) if (routine.Resume <= Time.unscaledTime) Advance(routine);
        }
        public static void Reset() { routines.Clear(); Time.unscaledTime = 0f; }
    }
}

public class GameActor : MonoBehaviour { }
public class PlayerController : GameActor
{
    public Gun CurrentGun, CurrentSecondaryGun;
    public bool IsInCombat;
    public Dungeonator.RoomHandler CurrentRoom = new Dungeonator.RoomHandler();
    public event Action<PlayerController> OnRoomClearEvent;
    public void ClearRoom() { if (OnRoomClearEvent != null) OnRoomClearEvent(this); }
}
public class Gun : MonoBehaviour
{
    public int PickupObjectId = 338;
    public GameActor CurrentOwner;
    public tk2dSprite sprite;
    public Action<Projectile> PostProcessProjectile;
    public Action<GameActor> OnInitializedWithOwner;
    public Action OnDropped;
    public void AddAdditionalFlipTransform(Transform point) { }
    public void Drop() { if (OnDropped != null) OnDropped(); CurrentOwner = null; }
}
public class tk2dSprite : Component { public bool FlipY; public bool RendererVisible = true; }
public class Projectile : Component { public ProjectileData baseData = new ProjectileData(); }
public class ProjectileData { public float damage, speed; }
public class BounceProjModifier : Component { public int numberOfBounces; }
public class PierceProjModifier : Component { public enum BeastModeStatus { BEAST_MODE_LEVEL_ONE } public int penetration; public BeastModeStatus BeastModeLevel; }
public class HomingModifier : Component { public float HomingRadius, AngularVelocity; }
public interface IGunInheritable { }
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static float INVARIANT_DELTA_TIME = .02f;
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public static class BraveTime { public static float DeltaTime { get { return GameManager.INVARIANT_DELTA_TIME; } } }
public static class BraveResources { public static UnityEngine.Object Load(string name) { return null; } }
public static class StringTableManager
{
    public static int Calls;
    public static string LastKey, LastText;
    public static string GetStringSequential(string key, ref int index, bool repeatLast)
    { Calls++; LastKey = key; LastText = "已选对白/" + key + "/" + index; index++; return LastText; }
}
namespace Dungeonator
{
    public class RoomHandler { public enum ActiveEnemyType { All } public bool IsSealed; public bool HasActiveEnemies(ActiveEnemyType type) { return IsSealed; } }
}
public sealed class BoxSprite { public Vector2 dimensions = new Vector2(16f, 8f); }
public partial class TextBoxManager
{
    private BoxSprite boxSprite = new BoxSprite();
    private float boxPadding;
    private string audioTag;
    private bool m_isRevealingText;
    public bool IsScalingUp { get; set; }
    public bool IsScalingDown { get; set; }
    private float ScaleFactor { get { return 1f; } }
    public string Text;
    public static int Shows;
    public static float RevealSeconds = .5f;
    public static GameObject MakeBox() { return new GameObject("TextBox").AddComponent<TextBoxManager>().gameObject; }
    public static TextBoxManager Box(Transform point) { GameObject value; return extantTextBoxMap.TryGetValue(point, out value) ? value.GetComponent<TextBoxManager>() : null; }
    public static void Reset() { extantTextPointList.Clear(); extantTextBoxMap.Clear(); Shows = 0; }
    public void SetText(string text, Vector3 worldPosition, bool instant, BoxSlideOrientation slide, bool continueText, bool alien, bool thought)
    {
        Shows++; Text = text; transform.position = worldPosition;
        m_isRevealingText = !instant;
        if (!instant) StartCoroutine(Reveal());
    }
    private IEnumerator Reveal() { yield return new WaitForSeconds(RevealSeconds); m_isRevealingText = false; }
    public void ShowContinueText() { }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private const int MaxPeers = 3;
        private const byte ProtocolRevision = 255;
        private const float ProjectileSnapshotInterval = .05f, GameplayHeartbeatInterval = 1f;
        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient, ClientRecoveryBlocked, vitalsReady = true;
        private byte mySlot;
        private int hostFloorCounter = 2, myFloor = 2, manualPeer;
        private uint currentEnvelopeBinding = 51;
        private ushort localEquipmentRevision = 1;
        private sealed class Peer { internal int assignedSlot, floor = 2, handle; internal uint originBinding = 51; }
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private readonly Transform[] finalGuns = new Transform[2];
        private readonly ushort[] finalRevisions = new ushort[] { 1, 1 };
        private readonly bool[] finalVisible = new bool[] { true, true };
        private ushort relayedFloor;
        private uint relayedBinding;
        private bool LocalVitalsReady() { return sessionStarted && !ClientRecoveryBlocked && !GameManager.Instance.IsLoadingLevel && vitalsReady; }
        private Peer PlayerShotPeer(int slot) { Peer peer; return peers.TryGetValue(slot, out peer) ? peer : null; }
        private void SendWorldPacket(byte[] packet, int target) { sent.Add(packet); }
        private bool BroadcastWorldPacket(byte[] packet) { sent.Add(packet); return true; }
        private void SendTo(byte[] packet, int target) { sent.Add(packet); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding) { relayedFloor = floor; relayedBinding = binding; return packet; }
        private bool TryGetRemoteGunEffectAnchor(int slot, bool secondary, ushort gunId, ushort equipmentRevision, out Transform anchor, out bool visible)
        {
            int hand = secondary ? 1 : 0;
            anchor = finalGuns[hand]; visible = finalVisible[hand];
            return anchor != null && equipmentRevision == finalRevisions[hand] && gunId == 338;
        }

        private static int checks, failures;
        private static void Check(bool condition, string message)
        { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + message); } }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < .0001f; }
        private static object Native(object target, string name, params object[] arguments)
        { return target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(target, arguments); }
        private static void Friendship(TalkingGunModifier modifier, int value)
        { AccessTools.Field(typeof(TalkingGunModifier), "m_friendship").SetValue(modifier, value); }
        private static int[] Integers(TalkingGunModifier modifier)
        { List<object> values = new List<object>(); modifier.MidGameSerialize(values, 0); return values.Cast<int>().ToArray(); }
        private static TalkingGunModifier MakeGun(PlayerController owner, bool secondary, int id)
        {
            GameObject root = new GameObject("nativeGun");
            Gun gun = root.AddComponent<Gun>(); gun.CurrentOwner = owner; gun.PickupObjectId = id; gun.sprite = root.AddComponent<tk2dSprite>();
            TalkingGunModifier modifier = root.AddComponent<TalkingGunModifier>();
            modifier.roomsToRankUp = TalkingGunResource.Rooms; modifier.ChanceToGainFriendship = TalkingGunResource.Chance;
            modifier.talkPoint = new GameObject("actualTalkPoint").transform;
            modifier.talkPoint.SetParent(root.transform, false); modifier.talkPoint.localPosition = TalkingGunResource.Point;
            if (secondary) owner.CurrentSecondaryGun = gun; else owner.CurrentGun = gun;
            Native(modifier, "Start"); Native(modifier, "Update");
            return modifier;
        }
        private static void Pump(EtgMultiplayerPlugin source, EtgMultiplayerPlugin receiver)
        {
            Instance = source; source.TickTalkingGun();
            foreach (byte[] packet in source.sent.ToArray())
            {
                Check(TalkingGunWire.Valid(packet, ProtocolRevision), "actual emitted state validates");
                receiver.currentEnvelopeBinding = 51;
                Instance = receiver;
                receiver.ReceiveTalkingGun(packet);
            }
            source.sent.Clear(); Instance = receiver; receiver.TickTalkingGun();
        }

        private static void Scenario(bool clientOwner, bool secondary, int stage)
        {
            Clock.Reset(); TextBoxManager.Reset(); StringTableManager.Calls = 0; UnityEngine.Random.Reads = 0;
            GameManager.Instance.IsLoadingLevel = false;
            PlayerController owner = new GameObject("owner").AddComponent<PlayerController>();
            GameManager.Instance.PrimaryPlayer = owner;
            int sourceSlot = clientOwner ? 2 : 0, hand = secondary ? 1 : 0;
            EtgMultiplayerPlugin source = new EtgMultiplayerPlugin { IsClient = clientOwner, mySlot = (byte)sourceSlot };
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            receiver.peers[sourceSlot] = new Peer { assignedSlot = sourceSlot };
            receiver.finalGuns[hand] = new GameObject("finalGun").transform;
            receiver.finalGuns[hand].position = new Vector3(4f, 7f, 1f);
            receiver.finalGuns[hand].rotation = Quaternion.Euler(new Vector3(0f, 0f, 65f));
            Instance = source;
            TalkingGunModifier modifier = MakeGun(owner, secondary, 338);
            Friendship(modifier, stage == 0 ? 0 : stage * TalkingGunResource.Rooms - 1);
            UnityEngine.Random.Next = .25f; owner.ClearRoom();
            Clock.Step(1.1f);
            Check(StringTableManager.Calls == 1 && UnityEngine.Random.Reads == 1, "native room clear selects once with prefab probability");
            string expectedKey = stage == 0 ? "#MASKGUN_ROOMCLEAR_ENMITY" : stage == 1 ? "#MASKGUN_ROOMCLEAR_BEGRUDGING" : "#MASKGUN_ROOMCLEAR_FRIENDS";
            Check(StringTableManager.LastKey == expectedKey, "actual prefab friendship interval selects expected native key");
            string selected = StringTableManager.LastText;
            int[] before = Integers(modifier);
            TextBoxManager nativeBox = TextBoxManager.Box(modifier.talkPoint);
            Check(nativeBox != null, "real native ShowBoxInternal registers owner text");
            Pump(source, receiver);
            TalkingGunView view = receiver.talkingGunViews[sourceSlot, hand];
            Check(view != null && view.Frame.Text == selected, "real native selected text reaches capture");
            if (view == null) return;
            Transform point = view.Visual.Point;
            Check(point != null && TextBoxManager.Box(point).Text == selected, "actual receive displays selected text through native ShowTextBox");
            Check(point.parent == receiver.finalGuns[hand] && Near(point.localPosition.x, .875f)
                && Near(point.localPosition.y, 1.3125f) && Near(point.rotation.Angle, 0f), "final gun relative anchor keeps world rotation identity");
            int shows = TextBoxManager.Shows;
            Clock.Step(.1f); Pump(source, receiver);
            Check(TextBoxManager.Shows == shows && view.Visual.Point == point, "same text instance never rebuilds box");
            Check(Integers(modifier).SequenceEqual(before) && StringTableManager.Calls == 1 && UnityEngine.Random.Reads == 1,
                "receiver never rerolls text probability or advances four integers");
            modifier.GetComponent<Gun>().sprite.FlipY = true;
            modifier.GetComponent<Gun>().sprite.RendererVisible = false;
            Native(modifier, "Update");
            receiver.finalGuns[hand].rotation = Quaternion.Euler(new Vector3(0f, 0f, 145f));
            receiver.finalVisible[hand] = false;
            Clock.Step(.1f); Pump(source, receiver);
            Check(view.Visual.Point == point && point.gameObject.activeInHierarchy && TextBoxManager.HasTextBox(point)
                && Near(point.localPosition.y, -1.3125f) && Near(point.rotation.Angle, 0f), "renderer hiding preserves live upright dialogue while aim flips");
            source.localEquipmentRevision = 2;
            shows = TextBoxManager.Shows;
            Clock.Step(.1f); Pump(source, receiver);
            Check(view.Frame.EquipmentRevision == 2 && point && object.ReferenceEquals(view.Visual.Point, point)
                && TextBoxManager.Shows == shows,
                "existing dialogue survives same gun descriptor wait without restarting");
            receiver.finalRevisions[hand] = 2;
            receiver.TickTalkingGun();
            Check(point && object.ReferenceEquals(view.Visual.Point, point) && TextBoxManager.Shows == shows,
                "late matching descriptor keeps the existing text reveal");
            Transform ending = view.Visual.Point;
            Instance = source; modifier.gameObject.SetActive(false);
            Pump(source, receiver);
            Check(!TextBoxManager.HasTextBox(modifier.talkPoint) && modifier.talkPoint.childCount == 0,
                "actual native OnDisable removes owner registration and children");
            Check(!ending && ending.childCount == 0 && !TextBoxManager.HasTextBox(ending),
                "native OnDisable also retires remote point and box");
            Check(receiver.talkingGunViews[sourceSlot, hand].Visual.Point == null, "terminal applies to selected slot and hand");
        }

        private static void NaturalAndDrop()
        {
            Clock.Reset(); TextBoxManager.Reset(); TextBoxManager.RevealSeconds = 2f;
            PlayerController owner = new GameObject("naturalOwner").AddComponent<PlayerController>(); GameManager.Instance.PrimaryPlayer = owner;
            EtgMultiplayerPlugin source = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            receiver.peers[0] = new Peer { assignedSlot = 0 }; receiver.finalGuns[0] = new GameObject("naturalFinal").transform;
            Instance = source;
            TalkingGunModifier modifier = MakeGun(owner, false, 338);
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_ENMITY", 4f, 0);
            Pump(source, receiver);
            TalkingGunView view = receiver.talkingGunViews[0, 0];
            Check(view != null, "natural dialogue captured");
            if (view == null) return;
            Transform point = view.Visual.Point;
            TextBoxManager ownerBox = TextBoxManager.Box(modifier.talkPoint);
            for (int step = 0; step < 44; step++) { Clock.Step(.1f); Pump(source, receiver); }
            Check(TextBoxManager.HasTextBox(modifier.talkPoint) && TextBoxManager.HasTextBox(point), "native reveal plus duration survives showAt plus four seconds");
            for (int step = 0; step < 23; step++)
            {
                Clock.Step(.1f);
                if (!TextBoxManager.HasTextBox(modifier.talkPoint)) break;
            }
            Check(!TextBoxManager.HasTextBox(modifier.talkPoint) && ownerBox && ownerBox.IsScalingDown,
                "actual lifespan unregisters before scale down destroys owner box");
            Pump(source, receiver);
            TextBoxManager remoteTail = point.GetComponentInChildren<TextBoxManager>();
            Check(!TextBoxManager.HasTextBox(point) && remoteTail && remoteTail.IsScalingDown,
                "native clear drives remote scale down without a fresh four second life");
            Clock.Step(.1f); Pump(source, receiver); Clock.Step(.1f); Pump(source, receiver);
            Check(!ownerBox && !remoteTail && view.Visual.Point == null, "natural end removes remote tail and terminal point");

            Instance = source; modifier.DoAmbientTalk(modifier.talkPoint, new Vector3(.25f, .5f, 0f), "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 1);
            Pump(source, receiver); point = view.Visual.Point;
            Check(point != null && Near(TextBoxManager.Box(point).transform.localPosition.x, .25f), "actual selected ShowTextBox offset survives transport");
            modifier.GetComponent<Gun>().Drop(); owner.CurrentGun = null;
            Pump(source, receiver);
            Check(!point && view.Visual.Point == null, "native Drop retires remote dialogue even before owner OnDisable");
            byte[] absent = TalkingGunWire.Encode(view.Frame, ProtocolRevision);
            source.sent.Clear(); Clock.Step(1.1f); Instance = source; source.TickTalkingGun();
            Check(source.sent.Count > 0 && (source.sent[0][7] & TalkingGunWire.Present) == 0,
                "absent heartbeat restates after a dropped terminal");
            Check(!receiver.ReceiveTalkingGun(absent), "same sequence cannot revive retired instance");
            TextBoxManager.RevealSeconds = .5f;
        }

        private static void ScopeAndRelay()
        {
            Clock.Reset(); TextBoxManager.Reset();
            PlayerController owner = new GameObject("scopeOwner").AddComponent<PlayerController>(); GameManager.Instance.PrimaryPlayer = owner;
            EtgMultiplayerPlugin source = new EtgMultiplayerPlugin { IsClient = true, mySlot = 2 };
            Instance = source;
            TalkingGunModifier modifier = MakeGun(owner, false, 338);
            Transform hud = new GameObject("privateHud").transform;
            TextBoxManager.ShowTextBox(Vector3.zero, hud, 4f, "private");
            source.TickTalkingGun(); Check(source.sent.Count == 0, "unrelated HUD cannot enter TalkingGun channel");
            TextBoxManager.ShowTextBox(modifier.talkPoint.position, modifier.talkPoint, 4f, "outside ambient");
            source.TickTalkingGun(); Check(source.sent.Count == 0, "talk point alone cannot impersonate DoAmbientTalk");
            modifier.GetComponent<Gun>().PickupObjectId = 337;
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "unrelated", 4f, 0);
            source.TickTalkingGun(); Check(source.sent.Count == 0, "non338 gun with fixture modifier is excluded");
            modifier.GetComponent<Gun>().PickupObjectId = 338;
            UnityEngine.Random.Next = .75f; int[] before = Integers(modifier);
            owner.ClearRoom(); Clock.Step(1.1f); source.TickTalkingGun();
            Check(source.sent.Count == 0 && before.SequenceEqual(Integers(modifier)), "native failed probability does not fabricate dialogue");
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_ENMITY", 4f, 2);
            source.TickTalkingGun();
            Check(source.sent.Count == 1, "client owner sends actual uplink");
            if (source.sent.Count == 0) return;
            byte[] packet = source.sent[0];
            EtgMultiplayerPlugin host = new EtgMultiplayerPlugin();
            Peer sender = new Peer { assignedSlot = 2, handle = 2 };
            host.peers[2] = sender; host.peers[1] = new Peer { assignedSlot = 1, handle = 1 };
            host.HandleTalkingGunUplink(packet, sender);
            Check(host.sent.Count == 1 && host.relayedBinding == 51 && host.relayedFloor == 2,
                "actual uplink relays once preserving source floor and binding");
            host.currentEnvelopeBinding = 52; host.HandleTalkingGunUplink(packet, sender);
            Check(host.sent.Count == 1, "uplink rejects wrong source binding");
            byte[] bad = (byte[])packet.Clone(); bad[16] = 1;
            Check(!TalkingGunWire.Valid(bad, ProtocolRevision), "codec excludes arbitrary gun identities");
            bad = (byte[])packet.Clone(); bad[44]++;
            Check(!TalkingGunWire.Valid(bad, ProtocolRevision), "codec validates text framing at ingress");
            bad = (byte[])packet.Clone(); ProjectileWire.WriteSingle(bad, 20, float.NaN);
            Check(!TalkingGunWire.Valid(bad, ProtocolRevision), "codec rejects invalid transform at ingress");
            Check(!TalkingGunWire.Valid(new byte[5], ProtocolRevision), "codec rejects truncated header");
        }

        private static void DualLifecycle()
        {
            Clock.Reset(); TextBoxManager.Reset();
            PlayerController owner = new GameObject("dualOwner").AddComponent<PlayerController>(); GameManager.Instance.PrimaryPlayer = owner;
            EtgMultiplayerPlugin source = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            receiver.peers[0] = new Peer { assignedSlot = 0 };
            receiver.finalGuns[0] = new GameObject("primaryFinal").transform;
            receiver.finalGuns[1] = new GameObject("secondaryFinal").transform;
            Instance = source;
            TalkingGunModifier primary = MakeGun(owner, false, 338), secondary = MakeGun(owner, true, 338);
            primary.DoAmbientTalk(primary.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_ENMITY", 4f, 0);
            secondary.DoAmbientTalk(secondary.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 2);
            Pump(source, receiver);
            TalkingGunView first = receiver.talkingGunViews[0, 0], second = receiver.talkingGunViews[0, 1];
            Check(first != null && second != null, "simultaneous native talking guns capture both hands");
            if (first == null || second == null) return;
            Check(first.Frame.Instance != second.Frame.Instance && first.Frame.Text != second.Frame.Text
                && first.Visual.Point.parent == receiver.finalGuns[0] && second.Visual.Point.parent == receiver.finalGuns[1],
                "same id talking guns retain independent text instances and final roots");
            Transform firstPoint = first.Visual.Point, secondPoint = second.Visual.Point;
            Instance = source; primary.gameObject.SetActive(false);
            Pump(source, receiver);
            Check(!firstPoint && second.Visual.Point == secondPoint && TextBoxManager.HasTextBox(secondPoint),
                "primary switch clears primary without touching secondary dialogue");
            secondary.talkPoint.gameObject.SetActive(false); Pump(source, receiver);
            Check(second.Visual.Point == null && !secondPoint, "actual inactive talk parent retires remote bubble");
            secondary.talkPoint.gameObject.SetActive(true); Pump(source, receiver);
            Check(second.Visual.Point != null && TextBoxManager.HasTextBox(second.Visual.Point),
                "active talk parent restates still registered native box");
            Transform combatPoint = second.Visual.Point;
            owner.CurrentRoom.IsSealed = true;
            for (int step = 0; step < 5; step++)
            {
                Clock.Step(.1f); Instance = source; Native(secondary, "Update"); Pump(source, receiver);
            }
            Check(!TextBoxManager.HasTextBox(secondary.talkPoint) && secondary.talkPoint.childCount == 0
                && !combatPoint && second.Visual.Point == null, "actual native combat clear ends remote box and children");
        }

        private static void PendingRevisionAndCleanup()
        {
            Clock.Reset(); TextBoxManager.Reset();
            PlayerController owner = new GameObject("pendingOwner").AddComponent<PlayerController>(); GameManager.Instance.PrimaryPlayer = owner;
            EtgMultiplayerPlugin source = new EtgMultiplayerPlugin();
            EtgMultiplayerPlugin receiver = new EtgMultiplayerPlugin { IsClient = true, mySlot = 1 };
            receiver.peers[0] = new Peer { assignedSlot = 0 };
            receiver.finalGuns[0] = new GameObject("newDescriptorGun").transform; receiver.finalRevisions[0] = 9;
            Instance = source;
            TalkingGunModifier modifier = MakeGun(owner, false, 338);
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_ENMITY", 4f, 0);
            Pump(source, receiver);
            TalkingGunView view = receiver.talkingGunViews[0, 0];
            Check(view != null, "prefooter talk captures pending state");
            if (view == null) return;
            Check(view.Visual.Point == null && view.Frame.EquipmentRevision == 1, "prefooter talk waits with original revision");
            source.localEquipmentRevision = 9;
            Pump(source, receiver);
            Check(view.Frame.EquipmentRevision == 9 && view.Visual.Point != null,
                "next footer revision restates same text instance immediately");
            Transform point = view.Visual.Point;
            int shows = TextBoxManager.Shows;
            receiver.finalRevisions[0] = 8;
            Instance = source; TextBoxManager.ClearTextBox(modifier.talkPoint);
            Pump(source, receiver);
            Check(point && object.ReferenceEquals(view.Visual.Point, point)
                && !TextBoxManager.HasTextBox(point) && TextBoxManager.Shows == shows,
                "native clear still retires registration while descriptor waits");
            receiver.finalRevisions[0] = 9;
            Clock.Step(.1f); Pump(source, receiver);
            Instance = source;
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 0);
            Pump(source, receiver); point = view.Visual.Point;
            receiver.finalGuns[0] = new GameObject("replacementPendingGun").transform;
            receiver.finalRevisions[0] = 8;
            receiver.TickTalkingGun();
            Check(!point && view.Visual.Point == null, "changed gun root cannot keep old dialogue during descriptor wait");
            receiver.finalRevisions[0] = 9; receiver.TickTalkingGun(); point = view.Visual.Point;
            Instance = source; modifier.GetComponent<Gun>().Drop(); owner.CurrentGun = null;
            source.TickTalkingGun(); source.sent.Clear();
            Check(view.Visual.Point == point && TextBoxManager.HasTextBox(point), "dropped terminal leaves observer waiting for repeated truth");
            Clock.Step(1.1f); Pump(source, receiver);
            Check(!point && view.Visual.Point == null, "actual repeated absence recovers deliberately dropped terminal");

            Instance = source;
            modifier = MakeGun(owner, false, 338);
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 0);
            Pump(source, receiver); point = view.Visual.Point;
            receiver.peers[0].floor = 3; Instance = receiver; receiver.TickTalkingGun();
            Check(!point && receiver.talkingGunViews[0, 0] == null, "floor change clears all talk views in source slot");
            receiver.peers[0].floor = 2;
            Clock.Step(.1f); Pump(source, receiver);
            point = receiver.talkingGunViews[0, 0].Visual.Point;
            receiver.peers[0].originBinding = 52; receiver.TickTalkingGun();
            Check(!point && receiver.talkingGunViews[0, 0] == null, "source binding retirement clears talk views");
            receiver.peers[0].originBinding = 51;
            Clock.Step(.1f); Pump(source, receiver);
            point = receiver.talkingGunViews[0, 0].Visual.Point;
            receiver.ClientRecoveryBlocked = true; receiver.TickTalkingGun();
            Check(!point && receiver.talkingGunViews[0, 0] == null, "recovery clears native remote textbox registration and point");
            Instance = source; source.ClearTalkingGun();
            Check(source.talkingGunSources.Count == 0, "bulk clear releases captured native sources");

            receiver.ClientRecoveryBlocked = false;
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 1);
            Pump(source, receiver); point = receiver.talkingGunViews[0, 0].Visual.Point;
            Instance = source; modifier.gameObject.SetActive(false); GameManager.Instance.PrimaryPlayer = null;
            Pump(source, receiver);
            Check(!point && receiver.talkingGunViews[0, 0].Visual.Point == null,
                "missing owner after native OnDisable sends empty hand terminal");
            GameManager.Instance.PrimaryPlayer = owner;
            Instance = source; modifier = MakeGun(owner, false, 338);
            modifier.DoAmbientTalk(modifier.talkPoint, Vector3.zero, "#MASKGUN_ROOMCLEAR_FRIENDS", 4f, 2);
            Pump(source, receiver); point = receiver.talkingGunViews[0, 0].Visual.Point;
            source.vitalsReady = false;
            Pump(source, receiver);
            Check(!point && receiver.talkingGunViews[0, 0].Visual.Point == null,
                "unready vitals emits actual empty hands instead of keeping old infinite box");
        }

        private static void IntervalEdges()
        {
            Clock.Reset(); TextBoxManager.Reset();
            PlayerController owner = new GameObject("edgeOwner").AddComponent<PlayerController>(); GameManager.Instance.PrimaryPlayer = owner;
            Instance = new EtgMultiplayerPlugin();
            TalkingGunModifier modifier = MakeGun(owner, false, 338);
            foreach (int friendship in new[] { 0, 2, 3, 5, 6, 9 })
            {
                Friendship(modifier, friendship);
                IEnumerator routine = (IEnumerator)Native(modifier, "HandleDelayedTalk", owner);
                routine.MoveNext(); routine.MoveNext();
                string key = friendship < 3 ? "#MASKGUN_ROOMCLEAR_ENMITY" : friendship < 6 ? "#MASKGUN_ROOMCLEAR_BEGRUDGING" : "#MASKGUN_ROOMCLEAR_FRIENDS";
                Check(StringTableManager.LastKey == key, "actual native interval edge " + friendship);
            }
        }

        public static int Main()
        {
            Harmony harmony = new Harmony("etgm.r15.talkinggun.clr");
            try
            {
                new EtgMultiplayerPlugin().InstallTalkingGunHooks(harmony);
                Check(TalkingGunResource.Rooms == 3 && Near(TalkingGunResource.Chance, .5f), "actual prefab overrides decompiled default ten");
                foreach (bool clientOwner in new[] { false, true })
                    foreach (bool secondary in new[] { false, true })
                        for (int stage = 0; stage < 3; stage++) Scenario(clientOwner, secondary, stage);
                NaturalAndDrop(); ScopeAndRelay(); DualLifecycle(); PendingRevisionAndCleanup(); IntervalEdges();
            }
            catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
            finally { harmony.UnpatchSelf(); }
            Console.WriteLine("TALKING_GUN checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
