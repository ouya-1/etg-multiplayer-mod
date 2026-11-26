using System;
using System.Collections;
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
    public class MonoBehaviour : Component { }
    public partial struct Vector3
    {
        public static Vector3 up { get { return new Vector3(0, 1, 0); } }
        public static explicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0); }
    }
    public partial struct Vector2
    {
        public static Vector2 zero { get { return new Vector2(); } }
        public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
        public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
        public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
        public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
    }
    public struct Color
    {
        public float r, g, b, a;
        public Color(float red, float green, float blue, float alpha) { r = red; g = green; b = blue; a = alpha; }
        public Color WithAlpha(float alpha) { return new Color(r, g, b, alpha); }
    }
    public static partial class Mathf
    {
        public static float Lerp(float left, float right, float amount) { return left + (right - left) * amount; }
        public static float Clamp01(float value) { return Math.Max(0, Math.Min(1, value)); }
        public static int FloorToInt(float value) { return (int)Math.Floor(value); }
    }
}

public enum VectorConversions { Floor }
public struct PeerHandle : IEquatable<PeerHandle>
{
    private readonly int value;
    public PeerHandle(int value) { this.value = value; }
    public bool Equals(PeerHandle other) { return value == other.value; }
    public override bool Equals(object value) { return value is PeerHandle && Equals((PeerHandle)value); }
    public override int GetHashCode() { return value; }
    public static bool operator ==(PeerHandle left, PeerHandle right) { return left.Equals(right); }
    public static bool operator !=(PeerHandle left, PeerHandle right) { return !left.Equals(right); }
    public static implicit operator PeerHandle(int value) { return new PeerHandle(value); }
}
public enum SendResult { Sent, Dropped, Failed, BufferConsumed, WouldBlock, NotConnected, InvalidPacket }
public static class RageBoundaryVectors
{
    public static Vector3 Quantize(this Vector3 value, float step, VectorConversions mode) { return value.QuantizeFloor(step); }
    public static Vector3 QuantizeFloor(this Vector3 value, float step)
    { return new Vector3((float)Math.Floor(value.x / step) * step, (float)Math.Floor(value.y / step) * step, (float)Math.Floor(value.z / step) * step); }
    public static Vector3 ToVector3ZUp(this Vector2 value) { return new Vector3(value.x, value.y, 0); }
    public static Vector3 ToVector3ZisY(this Vector2 value) { return new Vector3(value.x, value.y, value.y); }
}
public class BraveBehaviour : MonoBehaviour
{
    public tk2dSprite sprite { get { return GetComponent<tk2dSprite>(); } }
    public SpeculativeRigidbody specRigidbody;
}
public class SpeculativeRigidbody : UnityEngine.Object { public PixelCollider HitboxPixelCollider; }
public class PixelCollider { public Vector2 UnitCenter; }
public partial class GameActor : BraveBehaviour { }
public class DebrisObject : Component { }
public class PassiveItem : BraveBehaviour
{
    protected bool m_pickedUp;
    public bool m_pickedUpThisRun;
    public int PickupObjectId;
    public virtual void Pickup(PlayerController player) { m_pickedUp = true; player.passiveItems.Add(this); }
    public virtual DebrisObject Drop(PlayerController player)
    { player.passiveItems.Remove(this); m_pickedUp = false; return gameObject.GetOrAddComponent<DebrisObject>(); }
    protected virtual void OnDestroy() { }
}
public class PlayerController : GameActor
{
    public event Action<PlayerController> OnReceivedDamage;
    public readonly List<PassiveItem> passiveItems = new List<PassiveItem>();
    public readonly List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public readonly PlayerStats stats = new PlayerStats();
    public readonly HealthHaver healthHaver = new HealthHaver();
    public readonly Gun CurrentGun = new Gun();
    public Color baseFlatColorOverride;
    public bool IsVisible = true, IsFalling;
    private readonly List<IEnumerator> coroutines = new List<IEnumerator>();
    public void StartCoroutine(IEnumerator routine) { if (routine.MoveNext()) coroutines.Add(routine); }
    public void Damage() { if (OnReceivedDamage != null) OnReceivedDamage(this); }
    public void Step(float elapsed)
    {
        BraveTime.DeltaTime = elapsed; Time.unscaledTime += elapsed;
        foreach (IEnumerator routine in coroutines.ToArray()) if (!routine.MoveNext()) coroutines.Remove(routine);
    }
}
public class HealthHaver { public bool IsDead; }
public class Gun { public int Reloads; public void ForceImmediateReload() { Reloads++; } }
public class StatModifier { public float amount; public ModifyMethod modifyType; public PlayerStats.StatType statToBoost; public enum ModifyMethod { MULTIPLICATIVE } }
public class PlayerStats { public enum StatType { Damage } public int Recalculations; public void RecalculateStats(PlayerController player) { Recalculations++; } }
public static class BraveTime { public static float DeltaTime; }
public class GameOptions { public enum GenericHighMedLowOption { LOW, MEDIUM, HIGH, VERY_LOW } public GenericHighMedLowOption ShaderQuality; }
public class GameManager
{
    public static readonly GameManager Instance = new GameManager();
    public static readonly GameOptions Options = new GameOptions();
    public PlayerController PrimaryPlayer;
    public bool IsLoadingLevel;
}
public class GameUIRoot
{
    public static readonly GameUIRoot Instance = new GameUIRoot();
    public readonly ReloadBar Bar = new ReloadBar();
    public ReloadBar GetReloadBarForPlayer(PlayerController player) { return Bar; }
}
public class ReloadBar { public bool Visible; public bool AnyStatusBarVisible() { return Visible; } }
public static class GlobalSparksDoer
{
    public enum SparksType { BLACK_PHANTOM_SMOKE }
    public static void DoRandomParticleBurst(int count, Vector3 min, Vector3 max, Vector3 direction, float angle, float speed,
        object one, object two, object three, SparksType type) { }
}
public partial class tk2dBaseSprite : Component
{
    public enum Anchor { MiddleCenter }
    public bool ignoresTiltworldDepth, IsPerpendicular = true;
    public float HeightOffGround;
    public Vector3 scale = Vector3.one;
    public bool FlipX, FlipY;
    public Color32 color = new Color32(255, 255, 255, 255);
    public int spriteId;
    public tk2dSpriteCollectionData Collection;
    public Vector2 WorldCenter { get { return new Vector2(transform.position.x + 0.25f, transform.position.y + 0.5f); } }
    public Vector2 WorldBottomLeft { get { return WorldCenter; } }
    public Vector2 WorldTopRight { get { return WorldCenter; } }
    private Transform m_transform { get { return transform; } }
    private readonly List<tk2dBaseSprite> attached = new List<tk2dBaseSprite>();
    public void AttachRenderer(tk2dBaseSprite child) { attached.Add(child); child.IsPerpendicular = IsPerpendicular; }
    public void PlaceAtPositionByAnchor(Vector3 position, Anchor anchor) { transform.position = position; }
    public void ForceRotationRebuild() { }
    public void Depth()
    { foreach (tk2dBaseSprite child in attached) if (child != null) child.UpdateZDepthAttached(transform.position.z, transform.position.y, IsPerpendicular); }
    private void UpdateZDepthInternal(float depth, float currentY)
    { Vector3 position = transform.position; position.z = depth; transform.position = position; }
}
public class tk2dSprite : tk2dBaseSprite
{ public void SetSprite(tk2dSpriteCollectionData collection, int id) { Collection = collection; spriteId = id; } }
public class tk2dSpriteCollectionData { }
public class tk2dSpriteAnimationClip { public string name; public int[] sprites; }
public partial class tk2dSpriteAnimator : BraveBehaviour
{
    public tk2dSpriteAnimationClip CurrentClip;
    public int CurrentFrame;
    public bool Playing;
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> AnimationCompleted;
    private Action m_onDestroyAction;
    public static readonly tk2dSpriteAnimationClip In = new tk2dSpriteAnimationClip { name = "rage_face_vfx", sprites = Enumerable.Range(190, 11).ToArray() };
    public static readonly tk2dSpriteAnimationClip Out = new tk2dSpriteAnimationClip { name = "rage_face_vfx_out", sprites = Enumerable.Range(201, 5).ToArray() };
    public int GetClipIdByName(string name) { return name == In.name ? 25 : 26; }
    public void Play() { Play(In.name); }
    public void Play(string name) { CurrentClip = name == In.name ? In : Out; Playing = true; Frame(0); }
    public void Stop() { Playing = false; }
    public void Frame(int index) { CurrentFrame = index; sprite.SetSprite(sprite.Collection, CurrentClip.sprites[index]); }
    public void Complete() { if (AnimationCompleted != null) AnimationCompleted(this, CurrentClip); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public virtual void LateUpdate() { }
}
public static class PickupObjectDatabase
{ public static RagePassiveItem Item; public static object GetById(int id) { return id == 353 ? Item : null; } }
public static class SpawnManager
{
    public static readonly List<GameObject> Spawned = new List<GameObject>();
    public static GameObject SpawnVFX(GameObject prefab)
    {
        GameObject root = UnityEngine.Object.Instantiate(prefab);
        root.AddComponent<SmartOverheadVFXController>();
        root.AddComponent<tk2dSpriteAnimator>().Play();
        Spawned.Add(root); return root;
    }
    public static void Despawn(GameObject root)
    {
        foreach (Component component in root.components.ToArray())
        {
            MethodInfo method = component.GetType().GetMethod("OnDespawned", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
            if (method != null) method.Invoke(component, null);
        }
        root.SetActive(false);
    }
}

namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        private sealed class Peer { internal int assignedSlot = 1, floor = 2; internal PeerHandle handle = new PeerHandle(1); internal uint originBinding = 51; }
        private sealed class PlayerVitals { }
        private static EtgMultiplayerPlugin Instance;
        private const byte ProtocolRevision = 255;
        private const float ProjectileSnapshotInterval = 0.05f;
        private bool sessionStarted = true, IsClient, ClientRecoveryBlocked;
        private byte mySlot;
        private PeerHandle manualPeer = new PeerHandle(1);
        private int hostFloorCounter = 2, myFloor = 2;
        private uint currentEnvelopeBinding = 51;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<int, GameObject> ghosts = new Dictionary<int, GameObject>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly List<byte[]> sent = new List<byte[]>();
        private int rejectEventAttempts;
        private bool LocalVitalsReady() { return sessionStarted && !ClientRecoveryBlocked && !GameManager.Instance.IsLoadingLevel; }
        private Peer PlayerShotPeer(int slot) { return peers.Values.FirstOrDefault(peer => peer.assignedSlot == slot); }
        private tk2dBaseSprite BodySpriteFor(int slot, GameObject ghost) { return ghost.GetComponent<tk2dSprite>(); }
        private void SendWorldPacket(byte[] packet, PeerHandle peer) { sent.Add(WrapPoseForOrigin(packet, (ushort)myFloor, 51)); }
        private void BroadcastWorldPacket(byte[] packet) { sent.Add(WrapPoseForOrigin(packet, (ushort)hostFloorCounter, 51)); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint binding)
        { return EnvelopeCodec.Write(packet, WireProtocol.ScopeFloor, floor, 7, Guid.Parse("12345678-1234-1234-1234-123456789012"), binding); }
        private SendResult TrySendTo(byte[] packet, PeerHandle peer)
        {
            if (packet.Length > WireProtocol.EnvelopeSize + 4 && packet[WireProtocol.EnvelopeSize + 4] == PlayerRageFaceWire.EventMessage
                && rejectEventAttempts > 0) { rejectEventAttempts--; return SendResult.WouldBlock; }
            sent.Add(packet); return SendResult.Sent;
        }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, PeerHandle peer)
        {
            if (packet.Length > 4 && packet[4] == PlayerRageFaceWire.EventMessage && rejectEventAttempts > 0)
            { rejectEventAttempts--; return SendResult.WouldBlock; }
            sent.Add(WrapPoseForOrigin(packet, (ushort)myFloor, 51)); return SendResult.Sent;
        }
        private void SendTo(byte[] packet, PeerHandle peer) { sent.Add(packet); }
        private static int checks, failures;
        private static void Check(bool condition, string label) { checks++; if (!condition) { failures++; Console.WriteLine("FAIL " + label); } }
        private static bool Near(float left, float right) { return Math.Abs(left - right) < 0.0001f; }
        private static GameObject Root(RagePassiveItem item) { return (GameObject)rageFaceRootField.GetValue(item); }
        private static void Smart(GameObject root)
        { typeof(SmartOverheadVFXController).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(root.GetComponent<SmartOverheadVFXController>(), null); }
        private static void Pump(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver)
        {
            foreach (byte[] wrapped in sender.sent.ToArray())
            {
                WireEnvelope envelope; string reason;
                Check(EnvelopeCodec.TryRead(wrapped, wrapped.Length, out envelope, out reason) && envelope.OriginBindingId == 51,
                    "real envelope retains source binding");
                byte[] packet = wrapped.Skip(WireProtocol.EnvelopeSize).ToArray();
                bool valid = PlayerRageFaceWire.Valid(packet, 255);
                Check(valid, "boundary rage shape accepts source");
                if (!valid) continue;
                if (receiver.IsClient) receiver.ReceivePlayerRageFace(packet);
                else receiver.HandlePlayerRageFaceUplink(packet,
                    receiver.peers.Values.Single(peer => peer.assignedSlot == packet[5]));
            }
            sender.sent.Clear(); receiver.TickPlayerRageFace();
        }
        private static RageFaceView View(EtgMultiplayerPlugin receiver, byte slot, uint instance)
        { RageFaceView view; return receiver.rageFaceViews.TryGetValue(((ulong)slot << 32) | instance, out view) ? view : null; }
        private static uint Sequence(byte[] wrapped)
        { return BitConverter.ToUInt32(wrapped, WireProtocol.EnvelopeSize + 8); }
        private static PlayerRageFaceWire.Frame SentFrame(byte[] wrapped)
        { return PlayerRageFaceWire.ReadValidated(wrapped.Skip(WireProtocol.EnvelopeSize).ToArray()); }
        private static void Sample(EtgMultiplayerPlugin sender, EtgMultiplayerPlugin receiver, PlayerController owner, GameObject root)
        {
            LocalSample(sender, owner, root); Pump(sender, receiver);
        }
        private static void LocalSample(EtgMultiplayerPlugin sender, PlayerController owner, GameObject root)
        {
            Instance = sender; GameManager.Instance.PrimaryPlayer = owner;
            Time.unscaledTime += 0.06f; owner.sprite.Depth();
            root.GetComponent<tk2dSpriteAnimator>().LateUpdate(); sender.TickPlayerRageFace();
        }

        private static void Run(bool clientSender)
        {
            byte slot = clientSender ? (byte)1 : (byte)0;
            var sender = new EtgMultiplayerPlugin { IsClient = clientSender, mySlot = slot };
            var receiver = new EtgMultiplayerPlugin { IsClient = !clientSender, mySlot = clientSender ? (byte)0 : (byte)1 };
            if (!clientSender) sender.peers[1] = new Peer { assignedSlot = 1, handle = 1, originBinding = 51 };
            receiver.peers[slot] = new Peer { assignedSlot = slot };
            receiver.peers[2] = new Peer { assignedSlot = 2, handle = 2 };
            GameObject ghost = new GameObject("ghost");
            tk2dSprite body = ghost.AddComponent<tk2dSprite>(); body.SetSprite(new tk2dSpriteCollectionData(), 7);
            ghost.transform.position = new Vector3(30, 20, 4);
            receiver.ghosts[slot] = ghost; receiver.playerVitals[slot] = new PlayerVitals();
            PlayerController owner = new GameObject("owner").AddComponent<PlayerController>();
            owner.gameObject.AddComponent<tk2dSprite>().SetSprite(new tk2dSpriteCollectionData(), 1);
            owner.transform.position = new Vector3(12, 8, 3);
            var item = new GameObject("Rage353").AddComponent<RagePassiveItem>(); item.PickupObjectId = 353; item.Duration = 5;
            item.OverheadVFX = new GameObject("VFX_Rage");
            item.OverheadVFX.AddComponent<tk2dSprite>().SetSprite(new tk2dSpriteCollectionData(), 190);
            PickupObjectDatabase.Item = item; Instance = sender; GameManager.Instance.PrimaryPlayer = owner;
            BraveTime.DeltaTime = 0; GameUIRoot.Instance.Bar.Visible = false;
            item.Pickup(owner); owner.Damage();
            GameObject first = Root(item);
            Check(first != null && sender.rageFaceSources.Count == 1, "first native damage registers source");
            if (sender.rageFaceSources.Count == 0) return;
            uint firstId = sender.rageFaceSources.Values.Single().Instance;
            Smart(first); Sample(sender, receiver, owner, first);
            RageFaceView firstView = View(receiver, slot, firstId);
            Check(firstView != null && firstView.Visual.Sprite != null, "first native source reaches observer");
            if (firstView == null) return;
            Check(Near(firstView.Frame.Position.y, 1.875f), "native GameActor placement uses real center and overhead offset");
            first.GetComponent<tk2dSpriteAnimator>().Frame(7);
            owner.Step(0.75f); owner.Damage(); owner.Step(0.65f);
            Check(Root(item) == first && first.GetComponent<tk2dSpriteAnimator>().CurrentFrame == 7,
                "damage with existing face refreshes elapsed without replaying animation");
            Sample(sender, receiver, owner, first);
            Check(firstView.Visual.Sprite != null && firstView.Visual.Sprite.spriteId == 197, "sampled entry frame reaches visual");
            GameUIRoot.Instance.Bar.Visible = true; Smart(first); Sample(sender, receiver, owner, first);
            Check(firstView.Visual.Sprite != null && Near(firstView.Visual.Sprite.transform.position.y - ghost.transform.position.y, 3.125f),
                "real SmartOverhead UI offset reaches visual");
            GameUIRoot.Instance.Bar.Visible = false; Smart(first);
            owner.Step(0.4f); Sample(sender, receiver, owner, first);
            Check(Root(item) == null && firstView.Frame.Clip == 26 && firstView.Visual.Sprite != null,
                "cleared item reference retains outgoing instance");
            first.GetComponent<tk2dSpriteAnimator>().Frame(2); Sample(sender, receiver, owner, first);
            Check(firstView.Visual.Sprite != null && firstView.Visual.Sprite.spriteId == 203, "sampled outgoing frame reaches visual");
            owner.Damage(); GameObject second = Root(item);
            Check(second != null && second != first && sender.rageFaceSources.Count == 2, "damage after release creates second face during first exit");
            uint secondId = sender.rageFaceSources.Values.Single(source => source.Animator.gameObject == second).Instance;
            Sample(sender, receiver, owner, second); RageFaceView secondView = View(receiver, slot, secondId);
            sender.rejectEventAttempts = 1;
            sender.sent.Clear(); first.GetComponent<tk2dSpriteAnimator>().Complete();
            owner.Step(1.1f); second.GetComponent<tk2dSpriteAnimator>().Frame(2); LocalSample(sender, owner, second);
            Check(sender.sent.Count == 0, "rejected terminal stays pending and blocks newer lifecycle before retry");
            owner.Damage(); GameObject third = Root(item);
            LocalSample(sender, owner, third);
            Check(sender.sent.Count == 0, "new lifecycle remains blocked behind rejected terminal");
            Time.unscaledTime += 0.15f;
            sender.TickPlayerRageFace();
            Check(sender.sent.Count == 3 && Sequence(sender.sent[0]) < Sequence(sender.sent[1])
                && Sequence(sender.sent[1]) < Sequence(sender.sent[2]),
                "retry sends first END, second OUT, and third birth in sequence");
            if (sender.sent.Count == 3)
            {
                PlayerRageFaceWire.Frame firstEnd = SentFrame(sender.sent[0]);
                PlayerRageFaceWire.Frame secondOut = SentFrame(sender.sent[1]);
                PlayerRageFaceWire.Frame thirdBirth = SentFrame(sender.sent[2]);
                Check(firstEnd.Instance == firstId && firstEnd.Clip == 0
                    && (firstEnd.Flags & PlayerRageFaceWire.Alive) == 0,
                    "first END retains its instance and terminal shape");
                Check(secondOut.Instance == secondId && secondOut.Clip == 26 && secondOut.AnimationFrame == 2
                    && (secondOut.Flags & PlayerRageFaceWire.Alive) != 0 && secondOut.Sprite == 203,
                    "second lifecycle reports the actual outgoing frame");
                Check(thirdBirth.Instance != firstId && thirdBirth.Instance != secondId && thirdBirth.Clip == 25
                    && thirdBirth.AnimationFrame == 0 && (thirdBirth.Flags & PlayerRageFaceWire.Alive) != 0,
                    "third lifecycle reports a new native birth");
            }
            Pump(sender, receiver);
            uint thirdId = sender.rageFaceSources.Values.Single(source => source.Animator.gameObject == third).Instance;
            RageFaceView thirdView = View(receiver, slot, thirdId);
            Check(firstView.Visual.Sprite == null && secondView.Visual.Sprite != null && thirdView.Visual.Sprite != null,
                "terminal removes only completed face");
            item.Drop(owner); Check(owner.passiveItems.Count == 0, "actual Drop removes inventory");
            third.GetComponent<tk2dSpriteAnimator>().Frame(5); Sample(sender, receiver, owner, third);
            Check(thirdView.Visual.Sprite != null && thirdView.Visual.Sprite.spriteId == 195, "dropped item coroutine continues source capture");
            tk2dSprite prior = thirdView.Visual.Sprite;
            GameObject replacement = new GameObject("replacement");
            replacement.AddComponent<tk2dSprite>().SetSprite(new tk2dSpriteCollectionData(), 88);
            replacement.transform.position = new Vector3(40, 25, 6); receiver.ghosts[slot] = replacement;
            receiver.TickPlayerRageFace();
            Check(prior == null && thirdView.Visual.Sprite != null && thirdView.Visual.Sprite.transform.parent == replacement.transform,
                "body replacement retires old visual");
            Check(thirdView.Visual.Sprite == null || thirdView.Visual.Sprite.ignoresTiltworldDepth, "consumer does not recalculate attached depth");
            owner.Step(1.1f); third.GetComponent<tk2dSpriteAnimator>().Frame(2); Sample(sender, receiver, owner, third);
            Check(thirdView.Frame.Clip == 26 && thirdView.Frame.AnimationFrame == 2 && thirdView.Frame.Sprite == 203,
                "Drop does not stop native player coroutine outgoing frame");
            third.GetComponent<tk2dSpriteAnimator>().Complete(); sender.TickPlayerRageFace(); Pump(sender, receiver);
            Check(thirdView.Visual.Sprite == null, "Drop exit completes with source terminal");
            owner.Step(4f); owner.Step(0);
            Check(owner.ownerlessStatModifiers.Count == 0 && owner.CurrentGun.Reloads == 1, "only actual local gameplay ran");
            int count = sender.rageFaceSources.Count; owner.Damage();
            Check(sender.rageFaceSources.Count == count && Root(item) == null, "Drop unsubscribes real damage source");
            item.Pickup(owner); owner.Damage(); GameObject thirdAgain = Root(item); Sample(sender, receiver, owner, thirdAgain);
            uint thirdAgainId = sender.rageFaceSources.Values.Single(source => source.Animator.gameObject == thirdAgain).Instance;
            RageFaceView thirdAgainView = View(receiver, slot, thirdAgainId);
            owner.healthHaver.IsDead = true; Smart(thirdAgain); sender.TickPlayerRageFace(); Pump(sender, receiver);
            Check(thirdAgainView.Visual.Sprite == null, "real SmartOverhead death despawn ends source");
            Check(!sender.rageFaceSources.ContainsKey(thirdAgain.GetComponent<tk2dSpriteAnimator>()), "pool return removes captured identity");
            owner.healthHaver.IsDead = false;
            receiver.ClearPlayerRageFaceSlot(slot); Check(receiver.rageFaceViews.Count == 0, "slot retirement clears snapshots and tombstones");
            sender.ClearPlayerRageFace(); receiver.ClearPlayerRageFace();
            Check(sender.rageFaceSources.Count == 0 && receiver.rageFaceViews.Count == 0, "floor and session reset release tracking");
        }

        private static void QueueCases()
        {
            var host = new EtgMultiplayerPlugin { IsClient = false };
            host.peers[1] = new Peer { assignedSlot = 1, handle = 1, originBinding = 51 };
            host.peers[2] = new Peer { assignedSlot = 2, handle = 2, originBinding = 52 };
            PlayerRageFaceWire.Frame birth = new PlayerRageFaceWire.Frame { Slot = 1, Instance = 77, Sequence = 1,
                Flags = PlayerRageFaceWire.Alive | PlayerRageFaceWire.Visible, Sprite = 190, Clip = 25 };
            host.QueuePlayerRageFaceEvent(PlayerRageFaceWire.Encode(birth, 255, true), null);
            host.ClearPlayerRageFaceSlot(2);
            Check(host.rageFaceSends.Count == 1 && host.rageFaceSends[0].Targets.All(target => target.Slot != 2),
                "slot retirement removes pending target by saved source slot");
            host.peers.Remove(2);
            host.peers[9] = new Peer { assignedSlot = 2, handle = 9, originBinding = 99 };
            host.ClearPlayerRageFaceSlot(2);
            Check(host.rageFaceSends.Count == 1 && host.rageFaceSends[0].Targets.All(target => target.Slot != 2),
                "peer handle reuse cannot revive retired pending target");

            var receiver = new EtgMultiplayerPlugin { IsClient = false };
            receiver.peers[1] = new Peer { assignedSlot = 1, handle = 1, originBinding = 51 };
            PlayerRageFaceWire.Frame end = new PlayerRageFaceWire.Frame { Slot = 1, Instance = 88, Sequence = 10 };
            PlayerRageFaceWire.Frame state = new PlayerRageFaceWire.Frame { Slot = 1, Instance = 88, Sequence = 9,
                Flags = PlayerRageFaceWire.Alive | PlayerRageFaceWire.Visible, Sprite = 190, Clip = 25 };
            byte[] endPacket = PlayerRageFaceWire.Encode(end, 255, true);
            byte[] statePacket = PlayerRageFaceWire.Encode(state, 255, false);
            Check(PlayerRageFaceWire.Valid(endPacket, 255) && PlayerRageFaceWire.Valid(statePacket, 255),
                "boundary accepts terminal and state shapes before receive");
            receiver.ReceivePlayerRageFace(endPacket);
            receiver.ReceivePlayerRageFace(statePacket);
            Check(receiver.rageFaceViews.Count == 0, "state after END cannot resurrect the same instance");
        }

        public static int Main(string[] args)
        {
            try
            {
                using (ModuleDefinition native = ModuleDefinition.ReadModule(Path.Combine(args[1], "EtG_Data/Managed/Assembly-CSharp.dll")))
                {
                    TypeDefinition item = native.Types.Single(type => type.Name == "RagePassiveItem");
                    Check(item.Methods.Any(method => method.Name == "HandleRage" && method.ReturnType.FullName == "System.Collections.IEnumerator"),
                        "passive native metadata confirms coroutine hook");
                    Check(item.Fields.Any(field => field.Name == "instanceVFX" && field.FieldType.Name == "GameObject"), "passive native metadata confirms instance source");
                }
                new EtgMultiplayerPlugin().InstallPlayerRageFaceHooks(new Harmony("etgm.rage.offline"));
                Run(true); Run(false);
                QueueCases();
            }
            catch (Exception exception) { failures++; Console.WriteLine("ERROR " + exception); }
            Console.WriteLine("PLAYER_RAGE_FACE checks=" + checks + " failures=" + failures);
            return failures == 0 ? 0 : 1;
        }
    }
}
