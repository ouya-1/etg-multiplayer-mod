using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using UnityEngine;

namespace HarmonyLib
{
    public class HarmonyMethod { public HarmonyMethod(Type type, string method) { } }
    public class Harmony { public void Patch(MethodBase method, HarmonyMethod prefix = null, HarmonyMethod postfix = null, HarmonyMethod transpiler = null) { } }
    public static class AccessTools
    {
        private const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        public static MethodInfo Method(Type type, string name) { return type.GetMethod(name, Flags); }
        public static MethodInfo PropertyGetter(Type type, string name) { return type.GetProperty(name, Flags).GetGetMethod(true); }
        public static FieldInfo Field(Type type, string name) { return type.GetField(name, Flags); }
    }
    public class CodeInstruction
    {
        public OpCode opcode;
        public object operand;
        public CodeInstruction(OpCode code, object value = null) { opcode = code; operand = value; }
    }
}

namespace UnityEngine
{
    public class Object { }
    public class Transform { public Vector3 position; }
    public class GameObject : Object
    {
        public Transform transform = new Transform();
        private readonly Dictionary<Type, Component> components = new Dictionary<Type, Component>();
        public T Add<T>() where T : Component, new() { T component = new T(); component.gameObject = this; components[typeof(T)] = component; return component; }
        public T GetComponent<T>() where T : class { foreach (Component component in components.Values) if (component is T) return component as T; return null; }
    }
    public class Component : Object
    {
        public GameObject gameObject;
        public Transform transform { get { return gameObject.transform; } }
        public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float horizontal, float vertical) { x = horizontal; y = vertical; }
        public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
        public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
        public static float Distance(Vector2 left, Vector2 right) { Vector2 delta = left - right; return (float)Math.Sqrt(delta.x * delta.x + delta.y * delta.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float horizontal, float vertical, float depth = 0) { x = horizontal; y = vertical; z = depth; }
        public static explicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public static class Time { public static float unscaledTime; }
}

public enum ColliderType { HitBox }
public enum PlayerInputState { AllInput, FoyerInputOnly, NoInput }
public class SpeculativeRigidbody : Component
{
    public Vector2 UnitCenter, HitboxCenter;
    public Vector2 GetUnitCenter(ColliderType type) { return HitboxCenter; }
}
public class BraveBehaviour : Component
{
    public SpeculativeRigidbody specRigidbody { get { return GetComponent<SpeculativeRigidbody>(); } }
    public AIAnimator aiAnimator { get { return GetComponent<AIAnimator>(); } }
    public tk2dSpriteAnimator spriteAnimator { get { return GetComponent<tk2dSpriteAnimator>(); } }
}
public class AIAnimator : Component
{
    public bool LockFacingDirection;
    public float FacingDirection;
    public string Clip = "idle";
    public bool IsPlaying(string clip) { return Clip == clip; }
    public void PlayUntilCancelled(string clip) { Clip = clip; }
    public void EndAnimationIf(string clip) { if (Clip == clip) Clip = "idle"; }
}
public class tk2dSpriteAnimator : Component
{
    public string Clip = "idle";
    public void Play(string clip) { Clip = clip; }
    public bool IsPlaying(string clip) { return Clip == clip; }
}
public class PlayerController : BraveBehaviour
{
    public bool IsGhost, IsInCombat, IsDodgeRolling, m_handlingQueuedAnimation;
    public float m_petDirection;
    public PlayerInputState CurrentInputState;
    public CompanionController m_pettingTarget;
    public Vector2 CenterPosition { get { return specRigidbody.HitboxCenter; } }
    public bool IsPetting { get { return m_pettingTarget != null; } }
    public readonly HashSet<string> HiddenGuns = new HashSet<string>(), HiddenHands = new HashSet<string>();
    public void ToggleGunRenderers(bool visible, string reason) { if (visible) HiddenGuns.Remove(reason); else HiddenGuns.Add(reason); }
    public void ToggleHandRenderers(bool visible, string reason) { if (visible) HiddenHands.Remove(reason); else HiddenHands.Add(reason); }
    public void HandlePlayerInput() { }
    public void Update() { }
    public void DidUnstealthyAction() { }
}
public class CompanionController : BraveBehaviour
{
    public bool CanBePet;
    public PlayerController m_pettingDoer;
    public Vector2 m_petOffset;
    public bool IsBeingPet { get { return m_pettingDoer != null; } }
    public void DoPet(PlayerController player) { m_pettingDoer = player; }
    public void StopPet() { if (m_pettingDoer != null) { aiAnimator.EndAnimationIf("pet"); aiAnimator.LockFacingDirection = false; m_pettingDoer = null; } }
}
public class AIActor : BraveBehaviour { public bool IsNormalEnemy; public PlayerController CompanionOwner; }
public class CompanionFollowPlayerBehavior { public void Update() { } }
public static class StaticReferenceManager { public static List<AIActor> AllEnemies = new List<AIActor>(); }
public class GameManager { public static GameManager Instance = new GameManager(); public PlayerController PrimaryPlayer; }

namespace EtgMultiplayer
{
    internal static class WireProtocol { internal const uint Magic = 0x4D475445; }
    internal struct PeerHandle { internal byte Slot; }
    public partial class EtgMultiplayerPlugin
    {
        private const byte ProtocolRevision = 255, CompanionKindActor = 1;
        private const float GameplayHeartbeatInterval = 1;
        private static EtgMultiplayerPlugin Instance;
        private bool IsClient, ready = true;
        private byte mySlot;
        private int hostFloorCounter = 1;
        private uint binding, currentEnvelopeBinding;
        private PeerHandle manualPeer;
        private PlayerController localPlayer;
        private sealed class Peer { internal byte assignedSlot; internal uint originBinding; internal PeerHandle handle; internal bool hasPos = true; internal Vector3 netPos; }
        private sealed class LocalCompanion { internal uint key; internal byte kind; internal AIActor target; }
        private sealed class CompanionProxy { internal uint key; internal bool canBePet; internal GameObject go; internal Vector2 petBodyOffset, petHitboxOffset; }
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Dictionary<uint, CompanionProxy>> companionProxies = new Dictionary<int, Dictionary<uint, CompanionProxy>>();
        private readonly List<LocalCompanion> companionLocalLive = new List<LocalCompanion>();
        internal sealed class Delivery { internal byte From, To; internal uint Binding; internal byte[] Packet; }
        internal static readonly Queue<Delivery> Network = new Queue<Delivery>();
        internal static readonly Dictionary<byte, EtgMultiplayerPlugin> Endpoints = new Dictionary<byte, EtgMultiplayerPlugin>();
        internal int SendCount, DropKind = -1;
        internal bool Started { get { return localCompanionPet != null && localCompanionPet.Started; } }
        internal bool PendingStop { get { return localCompanionPet != null && localCompanionPet.Frame.Kind == CompanionPetWire.Stop; } }
        internal bool HasLocal { get { return localCompanionPet != null; } }
        internal PlayerController Player { get { return localPlayer; } }
        private bool CompanionLocalReady() { return ready; }
        private uint LocalOriginBinding() { return binding; }
        private Peer FindPeerBySlot(byte slot) { Peer peer; return remotePlayers.TryGetValue(slot, out peer) ? peer : null; }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { Enqueue(packet, target.Slot, binding); }
        private byte[] WrapPoseForOrigin(byte[] packet, ushort floor, uint origin)
        {
            byte[] wrapped = new byte[packet.Length + 4]; Array.Copy(BitConverter.GetBytes(origin), wrapped, 4); Array.Copy(packet, 0, wrapped, 4, packet.Length); return wrapped;
        }
        private void SendTo(byte[] wrapped, PeerHandle target)
        {
            byte[] packet = new byte[wrapped.Length - 4]; Array.Copy(wrapped, 4, packet, 0, packet.Length); Enqueue(packet, target.Slot, BitConverter.ToUInt32(wrapped, 0));
        }
        private void Enqueue(byte[] packet, byte target, uint origin)
        {
            SendCount++;
            if (packet[6] == DropKind) { DropKind = -1; return; }
            Network.Enqueue(new Delivery { From = mySlot, To = target, Binding = origin, Packet = packet });
        }
        internal static EtgMultiplayerPlugin Create(byte slot)
        {
            var plugin = new EtgMultiplayerPlugin { IsClient = slot != 0, mySlot = slot, binding = (uint)(100 + slot), manualPeer = new PeerHandle { Slot = 0 } };
            GameObject root = new GameObject(); plugin.localPlayer = root.Add<PlayerController>(); root.Add<SpeculativeRigidbody>(); root.Add<tk2dSpriteAnimator>();
            Endpoints[slot] = plugin;
            foreach (EtgMultiplayerPlugin other in Endpoints.Values)
            {
                if (other == plugin) continue;
                other.remotePlayers[slot] = new Peer { assignedSlot = slot, originBinding = plugin.binding, handle = new PeerHandle { Slot = slot } };
                plugin.remotePlayers[other.mySlot] = new Peer { assignedSlot = other.mySlot, originBinding = other.binding, handle = new PeerHandle { Slot = other.mySlot } };
            }
            return plugin;
        }
        internal void Enter() { Instance = this; GameManager.Instance.PrimaryPlayer = localPlayer; }
        internal static void PumpOne()
        {
            Delivery message = Network.Dequeue(); EtgMultiplayerPlugin target = Endpoints[message.To]; target.Enter(); target.currentEnvelopeBinding = message.Binding;
            if (!CompanionPetWire.Valid(message.Packet, ProtocolRevision)) throw new Exception("bad boundary packet");
            if (target.IsClient) target.HandleCompanionPet(message.Packet); else target.HandleCompanionPetUplink(message.Packet, target.remotePlayers[message.From]);
        }
        internal static void Pump() { int steps = 0; while (Network.Count > 0) { if (++steps > 30) throw new Exception("loopback cycle"); PumpOne(); } }
        internal void Proxy(byte owner, uint key, bool canPet, float hitbox, float body)
        {
            Dictionary<uint, CompanionProxy> table;
            if (!companionProxies.TryGetValue(owner, out table)) companionProxies[owner] = table = new Dictionary<uint, CompanionProxy>();
            table[key] = new CompanionProxy { key = key, canBePet = canPet, go = new GameObject(), petHitboxOffset = new Vector2(hitbox, 0), petBodyOffset = new Vector2(body, 0) };
        }
        internal CompanionController Dog(uint key, bool canPet, float hitbox, float body)
        {
            GameObject root = new GameObject(); AIActor actor = root.Add<AIActor>(); actor.CompanionOwner = localPlayer; var rigidbody = root.Add<SpeculativeRigidbody>();
            rigidbody.UnitCenter = new Vector2(body, 0); rigidbody.HitboxCenter = new Vector2(hitbox, 0); root.Add<AIAnimator>(); CompanionController companion = root.Add<CompanionController>(); companion.CanBePet = canPet;
            companionLocalLive.Add(new LocalCompanion { key = key, kind = CompanionKindActor, target = actor }); return companion;
        }
        internal void Input() { Enter(); CompanionPetNativeCandidates(localPlayer); }
        internal void Stop() { Enter(); StopLocalCompanionPet(true); }
        internal void Tick() { Enter(); TickCompanionPetting(); }
        internal void Clear() { Enter(); ClearCompanionPetting(); }
        internal void ClearSlot(int slot) { Enter(); ClearCompanionPetSlot(slot); }
        internal bool Follow(CompanionController companion) { Enter(); return CompanionPetFollowState(companion); }
        internal Vector2 FollowCenter(CompanionController companion) { Enter(); return CompanionPetFollowCenter(companion); }
        internal void Bind(int slot, uint origin) { remotePlayers[slot].originBinding = origin; }
    }
}
