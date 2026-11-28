using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public bool Destroyed;
        public static implicit operator bool(Object value) { return value != null && !value.Destroyed; }
        public static bool operator !(Object value) { return value == null || value.Destroyed; }
        public static void Destroy(Object value) { if (value != null) value.Destroyed = true; }
    }
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public static Vector2 zero { get { return new Vector2(); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 first, Vector2 second) { return new Vector2(first.x - second.x, first.y - second.y); }
    }
    public struct Vector3
    {
        public float x, y, z;
        public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    }
    public class Transform : Object
    {
        public Transform parent;
        public GameObject gameObject;
        public Vector3 position;
    }
    public class GameObject : Object
    {
        public Transform transform;
        public tk2dSprite Sprite;
        public GameObject() { transform = new Transform { gameObject = this }; }
        public T GetComponentInChildren<T>() where T : class
        {
            if (Sprite == null) Sprite = new tk2dSprite();
            return Sprite as T;
        }
    }
    public static class Time { public static float unscaledTime; }
    public class Renderer { public bool enabled = true; }
}
public class tk2dSprite : UnityEngine.Object
{
    public tk2dSpriteAnimator spriteAnimator = new tk2dSpriteAnimator();
    public Renderer renderer = new Renderer();
    public float HeightOffGround;
    public void UpdateZDepth() { }
}
public class tk2dSpriteAnimator : UnityEngine.Object
{
    public Transform transform = new Transform();
    public Action<tk2dSpriteAnimator, tk2dSpriteAnimationClip> AnimationCompleted;
    public string Clip;
    public void Play(string clip) { Clip = clip; }
}
public class tk2dSpriteAnimationClip { }
public class PixelCollider { }
public class AIActor : UnityEngine.Object { }
public class KnockbackDoer : UnityEngine.Object
{
    public void ApplyKnockback(Vector2 direction, float force) { }
}
public class Projectile : UnityEngine.Object
{
    public Transform transform = new Transform();
    public int Deaths;
    public void DieInAir() { Deaths++; }
}
public class SpeculativeRigidbody
{
    public delegate void OnPreRigidbodyCollisionDelegate(SpeculativeRigidbody first, PixelCollider firstCollider, SpeculativeRigidbody second, PixelCollider secondCollider);
    public OnPreRigidbodyCollisionDelegate OnPreRigidbodyCollision;
    public bool BlockBeams;
    public Projectile projectile;
    public AIActor aiActor;
    public KnockbackDoer knockbackDoer;
    public Vector2 UnitCenter;
}
public static class PassiveReflectItem
{
    public static void ReflectBullet(Projectile projectile, bool retargetReflectedBullet, PlayerController owner, float speed) { }
}
public static class PhysicsEngine { public static bool SkipCollision; }
public static class BraveTime
{
    public static float DeltaTime = 0.1f;
    public static float ScaledTimeSinceStartup;
}
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public enum CustomSynergyType { MIRROR_SHIELD }
public class PickupObject : UnityEngine.Object { public int PickupObjectId = 447; }
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public static class PickupObjectDatabase
{
    internal static readonly ActiveShieldItem Shield = new ActiveShieldItem { MaxShieldTime = 5f };
    public static PickupObject GetById(int id) { return id == Shield.PickupObjectId ? Shield : null; }
}
public class PlayerItem : PickupObject
{
    public PlayerController LastOwner;
    public bool IsCurrentlyActive;
    public GameObject gameObject = new GameObject();
    protected float m_activeElapsed, m_activeDuration;
    protected virtual void DoEffect(PlayerController user) { }
    protected virtual void DoActiveEffect(PlayerController user) { }
    protected virtual void OnPreDrop(PlayerController user) { }
    public virtual void OnItemSwitched(PlayerController user) { }
    protected virtual void OnDestroy() { Destroyed = true; }
}
public class PlayerController : UnityEngine.Object
{
    public delegate void MovementModifier(ref Vector2 voluntary, ref Vector2 involuntary);
    public MovementModifier MovementModifiers;
    public Action<PlayerController> OnPreDodgeRoll, OnTriedToInitiateAttack;
    public Vector2 CenterPosition;
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public bool IsStationary, IsGunLocked, MirrorSynergy;
    public int Attached, Detached;
    public IEnumerator Duration;
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return MirrorSynergy; }
    public GameObject RegisterAttachedObject(GameObject prefab, string key)
    {
        Attached++;
        GameObject attached = new GameObject();
        attached.transform.parent = new Transform();
        return attached;
    }
    public void ChangeAttachedSpriteDepth(tk2dSprite sprite, float depth) { }
    public void DeregisterAttachedObject(GameObject attached, bool completeDestruction) { Detached++; }
    public void StartCoroutine(IEnumerator routine) { Duration = routine; Duration.MoveNext(); }
    public void Attack() { if (OnTriedToInitiateAttack != null) OnTriedToInitiateAttack(this); }
    public void Roll() { if (OnPreDodgeRoll != null) OnPreDodgeRoll(this); }
    public void StepDuration(float seconds)
    {
        BraveTime.DeltaTime = seconds;
        if (Duration != null) Duration.MoveNext();
    }
}
public class GameManager
{
    public enum LevelOverrideState { NONE, END_TIMES }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public LevelOverrideState CurrentLevelOverrideState;
    public PlayerController PrimaryPlayer;
}
public struct PeerHandle
{
    public int Value;
    public PeerHandle(int value) { Value = value; }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private static readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(PickupObjectDatabase.Shield);
        public bool IsClient;
        private bool sessionStarted = true, hosting, HasManualPeer = true;
        private byte mySlot = 2;
        private PeerHandle manualPeer = new PeerHandle(1);
        private sealed class Peer { public int assignedSlot; public Guid incarnationId; }
        private sealed class ActiveItemAnswer { public bool confirmed; }
        private sealed class NetworkProjectile { public Projectile projectile; }
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<uint, NetworkProjectile> hostProjectiles = new Dictionary<uint, NetworkProjectile>();
        private readonly Dictionary<uint, object> teleporterUses = new Dictionary<uint, object>();
        public readonly List<byte[]> Sent = new List<byte[]>();
        public int NativeDeaths;
        public EtgMultiplayerPlugin(bool client)
        {
            IsClient = client;
            hosting = !client;
            peers[manualPeer] = new Peer { assignedSlot = 2, incarnationId = Guid.NewGuid() };
        }
        private void LogBoth(string message) { }
        private void SendWorldPacket(byte[] packet, PeerHandle target) { Sent.Add((byte[])packet.Clone()); }
        private bool TryCoopPosition(int slot, out Vector2 position) { position = Vector2.zero; return true; }
        private void RetireHostProjectileAfterNativeDeath(uint identity)
        {
            hostProjectiles[identity].projectile.DieInAir();
            NativeDeaths++;
            hostProjectiles.Remove(identity);
        }
        private void ResendUnconfirmedActiveItemAnswers(Dictionary<uint, ActiveItemAnswer> answers, float now) { throw new NotSupportedException(); }
        private bool IsActiveItemAnswerSettled(ActiveItemAnswer answer) { throw new NotSupportedException(); }
        private void HandleActiveItemAnswerConfirmation(Peer connection, byte[] packet, int itemId, uint ordinal, Vector2 point, byte profile, byte flags) { throw new NotSupportedException(); }
        private void SendActiveItemReceipt(PendingActiveItemRequest pending, byte kind) { }
        public byte[] Take(byte flags, uint ordinal = 0)
        {
            for (int index = Sent.Count - 1; index >= 0; index--)
                if (Sent[index][26] == flags && (ordinal == 0 || BitConverter.ToUInt32(Sent[index], 12) == ordinal))
                { byte[] packet = Sent[index]; Sent.RemoveAt(index); return packet; }
            throw new InvalidOperationException("Missing phase packet: " + flags);
        }
        public void Begin(byte[] packet, ActiveShieldItem item)
        {
            ActiveItemAnswerTable(2, peers[manualPeer].incarnationId);
            ExecuteShieldForTest(2, item.PickupObjectId, item, packet[24], Vector2.zero, Vector2.zero, BitConverter.ToUInt32(packet, 12));
        }
        public void End(byte[] packet) { ReceiveEndForTest(packet, manualPeer); }
        public void Retry() { TickActiveItemRequests(0.1f); }
        public void TickShield() { TickActiveItemShieldBlock(); }
        public void AddProjectile(uint identity) { hostProjectiles[identity] = new NetworkProjectile { projectile = new Projectile() }; }
        public int LiveProjectiles { get { return hostProjectiles.Count; } }
        public int PendingEnds
        {
            get
            {
                int count = 0;
                foreach (PendingActiveItemRequest pending in activeItemPending)
                    if (pending.flags == ActiveItemRequestFlagsShieldEnded) count++;
                return count;
            }
        }
        public int LocalShields { get { return activeItemLocalShields.Count; } }
        public int Windows { get { return activeItemShieldUntil.Count; } }
        public float RemainingShieldTime { get { return activeItemShieldRemainingForTest; } }
        public byte[] StartAnswer(byte[] packet)
        {
            return BuildActiveItemUsedPacket(2, BitConverter.ToInt32(packet, 8), BitConverter.ToUInt32(packet, 12), packet[24], Vector2.zero, ActiveItemResultExecuted, ActiveItemReasonNone);
        }
        public void Rebind() { peers[manualPeer].incarnationId = Guid.NewGuid(); }
    }
}
public static class ActiveItemShieldLifecycleTests
{
    private static int failures, checks;
    private static void Check(string name, bool condition)
    {
        checks++;
        if (!condition) failures++;
        Console.WriteLine((condition ? "PASS " : "FAIL ") + name);
    }
    private static void Native(ActiveShieldItem shield, string method, PlayerController owner)
    {
        MethodInfo target = AccessTools.Method(typeof(ActiveShieldItem), method);
        target.Invoke(shield, target.GetParameters().Length == 0 ? new object[0] : new object[] { owner });
    }
    private static ActiveShieldItem NewShield(out EtgMultiplayerPluginPair pair)
    {
        Time.unscaledTime = 0f;
        BraveTime.DeltaTime = 0.1f;
        BraveTime.ScaledTimeSinceStartup = 0f;
        PlayerController owner = new PlayerController();
        GameManager.Instance = new GameManager { PrimaryPlayer = owner };
        pair = new EtgMultiplayerPluginPair
        {
            Owner = owner,
            Client = new EtgMultiplayer.EtgMultiplayerPlugin(true),
            Host = new EtgMultiplayer.EtgMultiplayerPlugin(false)
        };
        return new ActiveShieldItem { LastOwner = owner, prefabToAttachToPlayer = new GameObject() };
    }
    private sealed class EtgMultiplayerPluginPair
    {
        public PlayerController Owner;
        public EtgMultiplayer.EtgMultiplayerPlugin Client, Host;
        public void ClientActive() { EtgMultiplayer.EtgMultiplayerPlugin.Instance = Client; }
    }
    private static void NativeEndings()
    {
        foreach (string cause in new string[] { "attack", "roll", "switch", "drop", "destroy", "timeout", "second-press" })
        {
            EtgMultiplayerPluginPair pair;
            ActiveShieldItem shield = NewShield(out pair);
            pair.ClientActive();
            Native(shield, "DoEffect", pair.Owner);
            byte[] start = pair.Client.Take(0);
            pair.Host.Begin(start, shield);
            pair.Host.AddProjectile(1);
            pair.Host.TickShield();
            Check(cause + " active shield removes one host projectile", pair.Host.NativeDeaths == 1 && shield.IsCurrentlyActive);
            if (cause == "attack") pair.Owner.Attack();
            else if (cause == "roll") pair.Owner.Roll();
            else if (cause == "switch") shield.OnItemSwitched(pair.Owner);
            else if (cause == "drop") { shield.LastOwner = null; Native(shield, "OnPreDrop", pair.Owner); }
            else if (cause == "destroy") Native(shield, "OnDestroy", pair.Owner);
            else if (cause == "second-press") Native(shield, "DoActiveEffect", pair.Owner);
            else { pair.Owner.StepDuration(8f); pair.Owner.StepDuration(0.1f); }
            Check(cause + " native shutdown removes collision and motion locks", !shield.IsCurrentlyActive && !pair.Owner.specRigidbody.BlockBeams
                && !pair.Owner.IsStationary && !pair.Owner.IsGunLocked && pair.Owner.Detached == 1);
            byte[] end = pair.Client.Take(0x40);
            Check(cause + " terminal carries the original use ordinal", BitConverter.ToUInt32(start, 12) == BitConverter.ToUInt32(end, 12)
                && end[24] == 5 && BitConverter.ToInt32(end, 8) == shield.PickupObjectId);
            pair.Host.End(end);
            pair.Host.AddProjectile(2);
            pair.Host.TickShield();
            Check(cause + " terminal leaves the next host projectile alive", pair.Host.NativeDeaths == 1 && pair.Host.LiveProjectiles == 1);
            pair.Client.ReceiveResultForTest(pair.Host.StartAnswer(start));
            Check(cause + " delayed start result leaves terminal pending", pair.Client.PendingEnds == 1);
            byte[] answer = pair.Host.Take(0x40);
            pair.Client.ReceiveResultForTest(answer);
            Check(cause + " terminal result retires its pending", pair.Client.PendingEnds == 0);
            pair.Host.End(end);
            pair.Host.TickShield();
            Check(cause + " duplicate end remains terminal", pair.Host.NativeDeaths == 1);
            pair.Client.ReceiveResultForTest(pair.Host.Take(0x40));
            pair.Owner.Attack();
            pair.Owner.Roll();
            Check(cause + " native event unsubscription produces no second end", pair.Client.PendingEnds == 0 && pair.Client.LocalShields == 0);
        }
    }
    private static void DeliveryAndNextUse()
    {
        EtgMultiplayerPluginPair pair;
        ActiveShieldItem shield = NewShield(out pair);
        pair.ClientActive();
        Native(shield, "DoEffect", pair.Owner);
        byte[] firstStart = pair.Client.Take(0);
        uint firstOrdinal = BitConverter.ToUInt32(firstStart, 12);
        pair.Owner.Attack();
        byte[] firstEnd = pair.Client.Take(0x40);
        pair.Host.End(firstEnd);
        pair.Host.Begin(firstStart, shield);
        pair.Host.AddProjectile(10);
        pair.Host.TickShield();
        Check("end before start never opens an ended use", pair.Host.NativeDeaths == 0);
        Time.unscaledTime = 1f;
        Native(shield, "DoEffect", pair.Owner);
        byte[] secondStart = pair.Client.Take(0);
        uint secondOrdinal = BitConverter.ToUInt32(secondStart, 12);
        pair.Host.Begin(secondStart, shield);
        pair.Host.End(firstEnd);
        pair.Host.AddProjectile(11);
        pair.Host.TickShield();
        Check("old end does not cancel the next use", pair.Host.NativeDeaths == 2);
        pair.Host.Begin(firstStart, shield);
        pair.Host.AddProjectile(12);
        pair.Host.TickShield();
        Check("old start does not replace the next use", pair.Host.NativeDeaths == 3);
        pair.Owner.Roll();
        byte[] secondEnd = pair.Client.Take(0x40);
        Time.unscaledTime = 1.2f;
        pair.Client.Retry();
        byte[] retry = pair.Client.Take(0x40, secondOrdinal);
        Check("lost end retries its own phase and ordinal", BitConverter.ToUInt32(retry, 12) == BitConverter.ToUInt32(secondStart, 12));
        pair.Host.End(retry);
        pair.Host.Take(0x40, secondOrdinal);
        Time.unscaledTime = 1.4f;
        pair.Client.Retry();
        pair.Host.End(pair.Client.Take(0x40, secondOrdinal));
        pair.Client.ReceiveResultForTest(pair.Host.Take(0x40, secondOrdinal));
        Check("lost terminal answer is recovered by the end retry", pair.Client.PendingEnds == 1);
        pair.Client.ReceiveResultForTest(pair.Host.Take(0x40, firstOrdinal));
        Check("late first terminal answer only retires the first use", pair.Client.PendingEnds == 0);
        pair.Host.AddProjectile(13);
        pair.Host.TickShield();
        Check("second terminal stops host clearing", pair.Host.NativeDeaths == 3 && pair.Host.LiveProjectiles == 1);
        pair.Client.ReceiveResultForTest(pair.Host.StartAnswer(firstStart));
        pair.Client.ReceiveResultForTest(pair.Host.StartAnswer(secondStart));
        Check("start results after both ends do not reopen windows", pair.Host.LiveProjectiles == 1 && pair.Client.PendingEnds == 0);
    }
    private static void ExpiryAndBoundaries()
    {
        EtgMultiplayerPluginPair pair;
        ActiveShieldItem shield = NewShield(out pair);
        pair.ClientActive();
        Native(shield, "DoEffect", pair.Owner);
        byte[] start = pair.Client.Take(0);
        pair.Host.Begin(start, shield);
        BraveTime.ScaledTimeSinceStartup = 6f;
        pair.Host.Begin(start, shield);
        BraveTime.ScaledTimeSinceStartup = 7.1f;
        pair.Host.AddProjectile(20);
        pair.Host.TickShield();
        Check("duplicate start does not extend MaxShieldTime", pair.Host.NativeDeaths == 0);
        pair.Host.Begin(start, shield);
        pair.Host.TickShield();
        Check("expired use cannot be reopened by a late start", pair.Host.NativeDeaths == 0);
        pair.Host.Rebind();
        pair.Host.Begin(start, shield);
        pair.Host.TickShield();
        Check("existing connection rebind admits ordinal one", pair.Host.NativeDeaths == 1);
        pair.Client.ResetShieldForTest();
        pair.Host.ResetShieldForTest();
        Check("world reset clears window and native-instance association", pair.Client.LocalShields == 0 && pair.Host.Windows == 0);
        pair.Owner.Attack();
        Check("old native end after reset creates no new request", pair.Client.PendingEnds == 0);
        pair.Client.ResetShieldForTest();
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.END_TIMES;
        Native(shield, "DoEffect", pair.Owner);
        Check("native END_TIMES refusal creates no host window request", pair.Client.LocalShields == 0 && pair.Client.Sent.Count == 0);
        GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.NONE;
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = pair.Host;
        shield.LastOwner = pair.Owner;
        Native(shield, "DoEffect", pair.Owner);
        pair.Owner.Attack();
        Check("host owner keeps native shield without remote requests", !shield.IsCurrentlyActive && pair.Host.Sent.Count == 0);
    }
    private static void ShieldClockUsesGameTime()
    {
        EtgMultiplayerPluginPair pair;
        ActiveShieldItem shield = NewShield(out pair);
        shield.MaxShieldTime = 2f;
        BraveTime.ScaledTimeSinceStartup = 10f;
        pair.ClientActive();
        Native(shield, "DoEffect", pair.Owner);
        byte[] start = pair.Client.Take(0);
        pair.Host.Begin(start, shield);
        pair.Host.AddProjectile(30);
        Time.unscaledTime = 60f;
        pair.Host.TickShield();
        Check("paused BraveTime keeps the host shield active as wall time advances",
            pair.Host.NativeDeaths == 1 && pair.Host.RemainingShieldTime == 2f && shield.IsCurrentlyActive);
        pair.Host.AddProjectile(31);
        Time.unscaledTime = 600f;
        BraveTime.ScaledTimeSinceStartup = 11.5f;
        pair.Host.TickShield();
        Check("slow BraveTime advances the host shield by game time only",
            pair.Host.NativeDeaths == 2 && Math.Abs(pair.Host.RemainingShieldTime - 0.5f) < 0.001f);
        pair.Host.AddProjectile(32);
        Time.unscaledTime = 6000f;
        BraveTime.ScaledTimeSinceStartup = 12f;
        pair.Host.TickShield();
        Check("host shield expires at MaxShieldTime in BraveTime despite later wall time",
            pair.Host.NativeDeaths == 2 && pair.Host.LiveProjectiles == 1
                && pair.Host.RemainingShieldTime == 0f);
    }
    public static int Main()
    {
        Harmony harmony = new Harmony("etgm.tests.active-shield-1580");
        try
        {
            EtgMultiplayer.EtgMultiplayerPlugin installer = new EtgMultiplayer.EtgMultiplayerPlugin(true);
            Check("real installation registers native shield start and end", installer.InstallShieldForTest(harmony) == 1);
            NativeEndings();
            DeliveryAndNextUse();
            ExpiryAndBoundaries();
            ShieldClockUsesGameTime();
        }
        catch (Exception error) { failures++; Console.WriteLine("ERROR " + error); }
        finally { harmony.UnpatchSelf(); }
        Console.WriteLine("CHECKS=" + checks + " FAILURES=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
