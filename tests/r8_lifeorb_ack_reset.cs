using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace UnityEngine
{
    public class Object
    {
        public static implicit operator bool(Object value) { return !ReferenceEquals(value, null); }
    }
    public class GameObject : Object
    {
        public readonly Transform transform = new Transform();
    }
    public class Transform { public Vector3 localPosition; }
    public struct Vector3
    {
        public Vector3(float horizontal, float vertical, float depth) { }
        public static Vector3 up { get { return new Vector3(); } }
        public Vector3 Quantize(float step) { return this; }
    }
}

namespace HarmonyLib
{
    public static class AccessTools
    {
        public static MethodInfo Method(Type type, string name, Type[] parameters)
        {
            return type.GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic, null, parameters, null);
        }
    }
}

public class Gun : UnityEngine.Object
{
    public int PickupObjectId = 595;
    public string idleAnimation;
    public LifeOrbGunModifier modifier;
    public T GetComponent<T>() where T : class { return modifier as T; }
    public void PlayIdleAnimation() { }
}
public class PlayerController : UnityEngine.Object
{
    public Gun CurrentGun;
    public GameObject PlayEffectOnActor(GameObject prefab, Vector3 offset) { return new GameObject(); }
}
public class HealthHaver : UnityEngine.Object { public AIActor aiActor; }
public class AIActor : UnityEngine.Object
{
    public HealthHaver healthHaver;
    public void PlayEffectOnActor(GameObject prefab, Vector3 offset, bool attached) { }
}
public class GameManager
{
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public PlayerController PrimaryPlayer;
}
public class LifeOrbGunModifier
{
    __NATIVE_MEMBERS__

    public void Configure(Gun gun)
    {
        m_gun = gun;
        OverheadVFX = new GameObject();
        gun.modifier = this;
    }
    public float StoredSoul { get { return m_storedSoulDamage; } }
}

namespace EtgMultiplayer
{
    public static class WireProtocol
    {
        __WIRE_MEMBERS__
    }
    public struct PeerHandle { }
    public class EtgMultiplayerPlugin
    {
        __PRODUCT_MEMBERS__

        private static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, IsClient = true;
        private const byte TeleporterNone = 0;
        private sealed class PendingEnemyHit { public byte[] packet; }
        private sealed class EnemyState { public AIActor actor; }
        private readonly Dictionary<uint, PendingEnemyHit> pendingEnemyHits = new Dictionary<uint, PendingEnemyHit>();
        private readonly Dictionary<int, EnemyState> enemyStates = new Dictionary<int, EnemyState>();
        private readonly List<object> activeItemPending = new List<object>(), activeItemWatermarks = new List<object>(),
            activeItemRetiredBits = new List<object>(), activeItemAnswers = new List<object>(),
            activeItemAnswerOrder = new List<object>(), activeItemAnswerIncarnation = new List<object>(),
            activeItemAckPackets = new List<object>(), activeItemAckOrder = new List<object>(),
            activeItemNextAllowed = new List<object>(), activeItemShieldUntil = new List<object>(),
            activeItemLocalShields = new List<object>(), activeItemShieldRemovals = new List<object>(),
            activeItemHealAppliedKeys = new List<object>(), activeItemEscapeAppliedKeys = new List<object>(),
            teleporterUses = new List<object>(), teleporterFlashApplied = new List<object>(),
            activeItemRopeAppliedKeys = new List<object>(), summonedEntities = new List<object>();
        private uint activeItemAnswerGeneration, activeItemUseOrdinal, damageCreditSequence, damageCreditAppliedSequence;
        private string activeItemUseLastReplay, activeItemUseLastUnknown, activeItemUseLast,
            activeItemUseLastReject, activeItemUseLastAccepted, activeItemRopeRule;
        private object pendingEscapeFrom, pendingEscapeTo, pendingSummonPrefab, pendingSummonRoom,
            pendingRoomObjectCell, pendingRopeFrom, pendingRopeTo;
        private byte pendingTeleporterResult, damageCreditGeneration, damageCreditAppliedGeneration;
        private float damageCreditLedgerTotal, damageCreditSentTotal, damageCreditNextSendAt,
            activeItemDamageCreditAmount, activeItemDamageCreditAppliedTotal, damageCreditAppliedTotal;
        private long damageCreditLedgerEvents, activeItemDamageCreditEvents, activeItemSummonLive;
        private static int failures, checks;
        private readonly LifeOrbGunModifier modifier;

        private EtgMultiplayerPlugin()
        {
            Instance = this;
            Gun gun = new Gun();
            modifier = new LifeOrbGunModifier();
            modifier.Configure(gun);
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController { CurrentGun = gun } };
            enemyStates[7] = new EnemyState { actor = new AIActor { healthHaver = new HealthHaver() } };
        }
        private void LogBoth(string message) { }
        private void Ack(uint sequence, float amount, bool fatal, byte flags = 0, bool removePending = true)
        {
            byte[] request = new byte[WorldEnvelopeSize + 32];
            request[WorldEnvelopeSize + 6] = flags;
            pendingEnemyHits[sequence] = new PendingEnemyHit { packet = request };
            byte[] ack = new byte[22];
            ack[4] = MsgEnemyHitAck;
            Array.Copy(BitConverter.GetBytes(sequence), 0, ack, 8, 4);
            Array.Copy(BitConverter.GetBytes(amount), 0, ack, 12, 4);
            Array.Copy(BitConverter.GetBytes(fatal ? 0f : 100f), 0, ack, 16, 4);
            Array.Copy(BitConverter.GetBytes((ushort)7), 0, ack, 20, 2);
            if (!LifeOrbHitAckPrefix(ack, new PeerHandle())) throw new Exception("Prefix suppressed dispatcher");
            if (removePending) HandleEnemyHitAck(ack);
        }
        private void NewWorld()
        {
            pendingEnemyHits.Clear();
            ClearActiveItemState();
            Gun gun = new Gun();
            LifeOrbGunModifier fresh = new LifeOrbGunModifier();
            fresh.Configure(gun);
            GameManager.Instance.PrimaryPlayer.CurrentGun = gun;
        }
        private LifeOrbGunModifier CurrentModifier
        {
            get { return GameManager.Instance.PrimaryPlayer.CurrentGun.modifier; }
        }
        private static void Check(bool condition, string message)
        {
            checks++;
            if (!condition) throw new Exception(message);
        }
        private static void Case(string name, Action action)
        {
            try { action(); Console.WriteLine("PASS " + name); }
            catch (Exception error) { failures++; Console.WriteLine("FAIL " + name + ": " + error.Message); }
        }
        public static void Run()
        {
            Case("same-world-ack-dedup", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, false, removePending: false);
                plugin.Ack(2, 5f, false, removePending: false);
                plugin.Ack(3, 7f, true);
                Check(plugin.modifier.StoredSoul == 12f, "Duplicate damage reached native accumulation");
                Check(plugin.lifeOrbConfirmDelivered == 2 && plugin.lifeOrbConfirmDedup == 1, "ACK counters differ");
            });
            Case("world-reset-clears-ring-and-cursor", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                Check(Array.TrueForAll(plugin.lifeOrbAckRing, sequence => sequence == 0), "Old ACK ids survived ClearActiveItemState");
                Check(plugin.lifeOrbAckCursor == 0, "Old ring cursor survived reset");
            });
            Case("new-session-ack2-before-ack1-stores-soul", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                plugin.Ack(2, 7f, true);
                Check(plugin.CurrentModifier.StoredSoul == 7f, "New-session fatal ACK2 swallowed by old ring");
                Check(plugin.lifeOrbConfirmDelivered == 2, "New-session confirmed hit not delivered");
            });
            Case("new-session-nonfatal-damage-before-fatal", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                plugin.Ack(2, 4f, false);
                plugin.Ack(3, 6f, true);
                Check(plugin.CurrentModifier.StoredSoul == 10f, "New-session nonfatal damage missing from stored soul");
            });
            Case("new-session-burst-ack1-does-not-hide-ack2", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                plugin.Ack(1, 20f, true, EnemyHitNativePlayerLifeOrbBurst);
                Check(plugin.CurrentModifier.StoredSoul == 0f, "Burst fed itself");
                plugin.Ack(2, 8f, true);
                Check(plugin.CurrentModifier.StoredSoul == 8f, "ACK1 burst bypass left old ACK2 in ring");
            });
            Case("new-session-nonlifeorb-ack1-is-control", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                Gun gun = GameManager.Instance.PrimaryPlayer.CurrentGun;
                gun.PickupObjectId = 1;
                plugin.Ack(1, 20f, true);
                gun.PickupObjectId = 595;
                plugin.Ack(2, 8f, true);
                Check(plugin.CurrentModifier.StoredSoul == 8f, "Normal ACK1 control failed");
            });
            Case("wrapped-ring-reset-admits-old-id", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                for (uint sequence = 2; sequence <= 65; sequence++) plugin.Ack(sequence, 1f, true);
                Check(plugin.lifeOrbAckCursor == 0, "Ring did not wrap in setup");
                plugin.NewWorld();
                plugin.Ack(65, 9f, true);
                Check(plugin.CurrentModifier.StoredSoul == 9f, "Wrapped ring retained new-session id");
            });
            Case("post-reset-ack2-dedup-still-works", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                long before = plugin.lifeOrbConfirmDelivered;
                plugin.Ack(2, 4f, false, removePending: false);
                plugin.Ack(2, 4f, false, removePending: false);
                plugin.Ack(3, 6f, true);
                Check(plugin.CurrentModifier.StoredSoul == 10f, "Reset removed within-world dedup");
                Check(plugin.lifeOrbConfirmDelivered - before == 2, "Wrong number of native deliveries after reset");
            });
            Case("ordinary-floor-reset-keeps-new-sequence", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(10, 5f, true);
                plugin.NewWorld();
                plugin.Ack(11, 6f, true);
                Check(plugin.CurrentModifier.StoredSoul == 6f, "Normal floor sequence continuation changed");
            });
            Case("new-session-zero-applied-ack1-then-ack2-stores-soul", delegate {
                EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
                plugin.Ack(2, 5f, true);
                plugin.NewWorld();
                long before = plugin.lifeOrbConfirmDelivered;
                plugin.Ack(1, 0f, false);
                Check(plugin.CurrentModifier.StoredSoul == 0f, "Zero-applied ACK1 stored a soul");
                Check(plugin.lifeOrbConfirmDelivered == before, "Zero-applied ACK1 reached native handler");
                Check(!plugin.pendingEnemyHits.ContainsKey(1), "Zero-applied ACK1 did not retire pending");
                plugin.Ack(2, 8f, true);
                Check(plugin.CurrentModifier.StoredSoul == 8f, "Zero-applied ACK1 left old ACK2 in ring");
                Check(plugin.lifeOrbConfirmDelivered == before + 1, "New-session fatal ACK2 not delivered once");
            });
            Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures);
            if (failures != 0) throw new Exception("Life Orb ACK reset failures=" + failures);
        }
    }
}
