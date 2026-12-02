using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace UnityEngine
{
    public static class Time { public static float unscaledTime; }
}

public enum CustomSynergyType { THE_TRUE_HERO }
public class HealthHaver
{
    public bool IsDead;
    public static implicit operator bool(HealthHaver value) { return value != null; }
}
public class PassiveItem
{
    public StatModifier[] passiveStatModifiers;
    public bool HasBeenStatProcessed;
}
public class BasicStatPickup : PassiveItem { public List<StatModifier> modifiers = new List<StatModifier>(); }
public class CoopPassiveItem : BasicStatPickup { }
public class MetronomeItem : PassiveItem { public float GetCurrentMultiplier() { return 1f; } }
public class Dungeon
{
    public float newPlayerMultiplier = 1f;
    public float GetNewPlayerSpeedMultiplier() { return newPlayerMultiplier; }
}
public class GameManager
{
    public enum GameType { SINGLE_PLAYER, COOP_2_PLAYER }
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public static bool IsTurboMode;
    public PlayerController PrimaryPlayer, SecondaryPlayer;
    public GameType CurrentGameType;
    public float COOP_ENEMY_PROJECTILE_SPEED_MULTIPLIER = 0.9f;
    public Dungeon Dungeon = new Dungeon();
    public PlayerController GetOtherPlayer(PlayerController owner)
    {
        return owner == PrimaryPlayer ? SecondaryPlayer : PrimaryPlayer;
    }
}
public static class TurboModeController
{
    public static float sPlayerSpeedMultiplier = 1.4f, sPlayerRollSpeedMultiplier = 1.4f;
    public static float sEnemyBulletSpeedMultiplier = 1.3f;
}
public partial class StatModifier
{
    public enum ModifyMethod { ADDITIVE, MULTIPLICATIVE }
    public PlayerStats.StatType statToBoost;
    public ModifyMethod modifyType;
    public float amount;
    public bool hasBeenOwnerlessProcessed, ignoredForSaveData;
}
public partial class PlayerStats
{
    public List<float> BaseStatValues = new List<float>();
    protected List<float> StatValues;
    public int Recalculations;
    public PlayerStats()
    {
        for (int position = 0; position < 31; position++) BaseStatValues.Add(1f);
    }
}
public partial class PlayerController
{
    public PlayerStats stats = new PlayerStats();
    public List<StatModifier> ownerlessStatModifiers = new List<StatModifier>();
    public List<PassiveItem> passiveItems = new List<PassiveItem>();
    public HealthHaver healthHaver = new HealthHaver();
    private StatModifier m_turboSpeedModifier, m_turboRollSpeedModifier, m_turboEnemyBulletModifier;
    public bool IsPrimaryPlayer { get { return this == GameManager.Instance.PrimaryPlayer; } }
    public bool HasActiveBonusSynergy(CustomSynergyType synergy) { return false; }
    public void ApplyTurbo() { UpdateTurboModeStats(); }
    public static implicit operator bool(PlayerController value) { return value != null; }
}
public partial class Projectile
{
    private static float s_enemyBulletSpeedModfier = 1f, s_baseEnemyBulletSpeedMultiplier = 1f;
    public static float Speed { get { return s_enemyBulletSpeedModfier; } }
    public static void SetBase(float value) { s_baseEnemyBulletSpeedMultiplier = value; }
}

namespace EtgMultiplayer
{
    public enum SendResult { Sent, BufferConsumed, WouldBlock }
    public partial class EtgMultiplayerPlugin
    {
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true, hosting, IsClient, ready = true;
        private int mySlot = 1, myFloor = 1, hostFloorCounter = 1;
        private object manualPeer;
        private readonly Dictionary<int, Peer> peers = new Dictionary<int, Peer>();
        private readonly Dictionary<int, Peer> remotePlayers = new Dictionary<int, Peer>();
        private readonly List<byte[]> reports = new List<byte[]>(), snapshots = new List<byte[]>();
        private SendResult transportResult = SendResult.Sent;
        private sealed class Peer
        {
            public int assignedSlot;
            public Guid participantId = Guid.NewGuid();
            public float lastRx;
            public bool recoveryRequired;
        }
        private bool LocalVitalsReady() { return ready; }
        private void LogBoth(string message) { }
        private string DescribeMeterAuthority() { return "fixture"; }
        private bool verboseLogs = false, perfReportAlways = false;
        private int MeterDiagnosticState(out long faults, out int stealthSlots) { faults = 0; stealthSlots = 0; return 0; }
        private SendResult TrySendWorldPacketToPeer(byte[] packet, object destination)
        {
            if (transportResult == SendResult.Sent || transportResult == SendResult.BufferConsumed) reports.Add(packet);
            return transportResult;
        }
        private void BroadcastWorldPacket(byte[] packet) { snapshots.Add(packet); }
        private long statRecalcObserved, statRecalcPushes, peerSeatsReleased;
        private float vitalsSendTimer, vitalsBroadcastTimer;
        private sealed class PlayerVitals { public int sequence; }
        private PlayerVitals localVitals = new PlayerVitals();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private uint vitalsRevision;
        private bool hasReceivedVitals, hasPlayerArmorDropSequence;
        private readonly List<int> pendingProjectileContacts = new List<int>(), localProjectileContacts = new List<int>();
        // Only the lifecycle calls touch these; inventory assembly and heart storage are outside the speed fixture.
        private readonly HashSet<int> vitalsEquipment = new HashSet<int>();
        private int vitalsReportPage, vitalsSnapshotPage;
        private void ResetHeartStorageSlot(byte slot) { }
        private void ResetMeterSession() { }
        private readonly Dictionary<Guid, Peer> participants = new Dictionary<Guid, Peer>();
        private readonly Dictionary<int, Guid> statsSlotOwners = new Dictionary<int, Guid>();
        private readonly Dictionary<Guid, int> statsLastSentRevision = new Dictionary<Guid, int>();
        private readonly Dictionary<int, int> curseBySlot = new Dictionary<int, int>(), rescueSequences = new Dictionary<int, int>();
        private readonly Dictionary<int, int> finalReadyVitals = new Dictionary<int, int>();
        private readonly Dictionary<Peer, int> hitHistories = new Dictionary<Peer, int>();
        private sealed class CoopLife { public uint lifeRevision; }
        private readonly Dictionary<int, CoopLife> coopLives = new Dictionary<int, CoopLife>();
        private CoopLife GetCoopLife(int slot) { return coopLives.ContainsKey(slot) ? coopLives[slot] : new CoopLife(); }
        private sealed class PickupOutcome
        {
            public readonly HashSet<Guid> beneficiaries = new HashSet<Guid>(), acknowledged = new HashSet<Guid>();
        }
        private readonly Dictionary<int, PickupOutcome> pickupOutcomes = new Dictionary<int, PickupOutcome>();
        private void ReleaseSteamParticipant(Guid identity) { }
        private void InvalidatePingSlot(int slot) { }
    }
}

public static class EnemyProjectileSpeedEntry
{
    public static int Main(string[] arguments)
    {
        string dependencyDirectory = arguments[0];
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request)
        {
            string dependency = Path.Combine(dependencyDirectory, new AssemblyName(request.Name).Name + ".dll");
            return File.Exists(dependency) ? Assembly.LoadFrom(dependency) : null;
        };
        return Execute();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Execute() { return EtgMultiplayer.EtgMultiplayerPlugin.EnemyProjectileSpeedMain(); }
}
