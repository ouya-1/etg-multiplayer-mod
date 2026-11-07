using System;
using System.Collections.Generic;
using System.Reflection;

public sealed class CoopPastController { }

public class GameManager
{
    public enum LevelOverrideState { NONE, CHARACTER_PAST }
    public static GameManager Instance;
    public static bool HasInstance;
    public static bool PVP_ENABLED;
    public static bool IsCoopPast;
    public bool IsFoyer;
    public bool IsLoadingLevel;
    public PlayerController PrimaryPlayer;
    public LevelOverrideState CurrentLevelOverrideState;
    public DungeonMusicController DungeonMusicController = new DungeonMusicController();
    public Dungeon Dungeon = new Dungeon();
    public int pauses;
    public void PauseRaw(bool preventUnpausing) { pauses++; }
}

public sealed class DungeonMusicController
{
    public int BossMusicStarts;
    public void SwitchToBossMusic(string track, GameObject source) { BossMusicStarts++; }
}

public sealed class Dungeon { public GameObject gameObject = new GameObject(); }

public sealed class Pixelator
{
    public static Pixelator Instance;
    public int PastFades;
    public int BlackFades;
    public void TriggerPastFadeIn() { PastFades++; }
    public void FadeToBlack(float duration) { BlackFades++; }
}

public static class PastCameraUtility
{
    public static int Locked;
    public static Vector2 At;
    public static void LockConversation(Vector2 at)
    {
        Locked++;
        At = at;
        GameManager.Instance.PrimaryPlayer.SetInputOverride("past");
    }
    public static void UnlockConversation()
    {
        Locked = 0;
        GameManager.Instance.PrimaryPlayer.ClearInputOverride("past");
    }
}

public sealed class PlayerController
{
    public Transform transform = new Transform();
    public HealthHaver healthHaver = new HealthHaver();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public GameObject gameObject = new GameObject();
    public bool IsGhost;
    public readonly HashSet<string> inputOverrides = new HashSet<string>();
    public int gunHidden;
    public int handHidden;
    public GameObject CurrentGun;
    public void SetInputOverride(string reason) { inputOverrides.Add(reason); }
    public void ClearInputOverride(string reason) { inputOverrides.Remove(reason); }
    public void ToggleGunRenderers(bool value, string reason) { gunHidden = value ? 0 : 1; }
    public void ToggleHandRenderers(bool value, string reason) { handHidden = value ? 0 : 1; }
    public void ForceIdleFacePoint(Vector2 direction) { }
}

public sealed class HealthHaver
{
    public float health = 6f;
    public float armor;
    public bool PreventAllDamage;
    public int damageCalls;
    public float lastDamage;
    public string lastSource;
    public CoreDamageTypes lastTypes;
    public bool IsDead { get { return health <= 0f && armor <= 0f; } }
    public void ApplyDamage(float damage, Vector2 direction, string source, CoreDamageTypes types,
        DamageCategory category, bool ignoreInvulnerability, PixelCollider collider, bool ignoreCaps)
    {
        if (PreventAllDamage || IsDead) return;
        damageCalls++;
        lastDamage = damage;
        lastSource = source;
        lastTypes = types;
        health -= damage;
        if (health < 0f) health = 0f;
    }
}

public sealed class SpeculativeRigidbody
{
    public PixelCollider HitboxPixelCollider = new PixelCollider();
    public bool CollideWithOthers = true;
    public Vector2 Velocity;
}

public sealed class PixelCollider
{
    public Vector2 UnitDimensions = new Vector2(0.8f, 0.8f);
}

public sealed class GameObject
{
    public Transform transform = new Transform();
    public T GetComponent<T>() where T : class { return null; }
}

public sealed class Transform
{
    public Vector3 position;
}

public struct Vector2
{
    public float x;
    public float y;
    public Vector2(float positionX, float positionY) { x = positionX; y = positionY; }
    public float sqrMagnitude { get { return x * x + y * y; } }
    public float magnitude { get { return (float)Math.Sqrt(sqrMagnitude); } }
    public Vector2 normalized { get { float length = magnitude; return length > 0f ? new Vector2(x / length, y / length) : this; } }
    public void Normalize() { float length = magnitude; if (length > 0f) { x /= length; y /= length; } }
    public static Vector2 zero { get { return new Vector2(0f, 0f); } }
    public static Vector2 one { get { return new Vector2(1f, 1f); } }
    public static Vector2 operator +(Vector2 left, Vector2 right) { return new Vector2(left.x + right.x, left.y + right.y); }
    public static Vector2 operator -(Vector2 left, Vector2 right) { return new Vector2(left.x - right.x, left.y - right.y); }
    public static Vector2 operator *(Vector2 vector, float scalar) { return new Vector2(vector.x * scalar, vector.y * scalar); }
    public static bool operator ==(Vector2 left, Vector2 right) { return left.x == right.x && left.y == right.y; }
    public static bool operator !=(Vector2 left, Vector2 right) { return !(left == right); }
    public override bool Equals(object value) { return value is Vector2 && this == (Vector2)value; }
    public override int GetHashCode() { return x.GetHashCode() ^ y.GetHashCode(); }
}

public struct Vector3
{
    public float x;
    public float y;
    public float z;
    public Vector3(float positionX, float positionY, float positionZ) { x = positionX; y = positionY; z = positionZ; }
    public static implicit operator Vector2(Vector3 value) { return new Vector2(value.x, value.y); }
    public static implicit operator Vector3(Vector2 value) { return new Vector3(value.x, value.y, 0f); }
}

public static class Time
{
    public static float unscaledTime;
}

public enum CoreDamageTypes { None = 0, Fire = 1 }
public enum DamageCategory { Normal = 0 }

public sealed class Projectile
{
    public Transform transform = new Transform();
    public ProjectileData baseData;
    public CoreDamageTypes damageTypes;
}

public sealed class ProjectileData
{
    public float damage;
}

namespace EtgMultiplayer
{
    public sealed class Peer
    {
        public int assignedSlot;
        public float lastRx;
        public bool recoveryRequired;
        public PeerHandle handle;
    }

    public struct PeerHandle { public int id; }

    public static class WireProtocol
    {
        public const uint Magic = 0x4D475445;
        public const byte Revision = 215;
    }

    public partial class EtgMultiplayerPlugin
    {
        private sealed class PlayerVitals
        {
            public Vector2 hitboxOffset;
            public Vector2 hitboxSize;
            public float health;
            public float armor;
            public byte flags;
        }

        private sealed class PlayerShot
        {
            public NetworkProjectile frame;
            public PlayerShotOwnerLease ownerLease;
        }

        private sealed class PlayerShotOwnerLease { public int slot; }

        private sealed class NetworkProjectile
        {
            public uint id;
            public int owner;
            public int template;
            public Vector2 position;
            public Projectile projectile;
        }

        private sealed class FloorDescriptor { public string scene; }

        private bool sessionStarted;
        private bool hosting;
        private bool IsClient;
        private int mySlot;
        private FloorDescriptor currentFloorDescriptor;
        private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();
        private readonly Dictionary<Projectile, PlayerShot> localPlayerShots = new Dictionary<Projectile, PlayerShot>();
        private readonly Dictionary<ulong, PlayerShot> teammateShots = new Dictionary<ulong, PlayerShot>();
        private readonly Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        private readonly List<RecordedPacket> broadcastPackets = new List<RecordedPacket>();
        private readonly List<RecordedPacket> sentPackets = new List<RecordedPacket>();
        private int settlementRequests;
        private byte settlementReason;
        private bool victorySettlementRequested;
        private bool settlementPending;
        private bool settlementFinalized;
        private bool nativeDeathPageOwnsSettlement;
        private bool settlementPanelRetired;
        private bool settlementVisible;
        private bool panelOpen;
        private string deathSummaryOpenReport;
        private const float PeerTimeout = 8f;
        private const int MaxPeers = 3;

        private sealed class RecordedPacket
        {
            public byte[] packet;
            public PeerHandle target;
        }

        private static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        private void LogBoth(string text) { }
        private void BeginSettlement(byte reason) { settlementRequests++; settlementReason = reason; }
        private void CaptureSettlementPortraits() { }
        private void CaptureRuntimeWeaponIcons() { }
        private void FreezeLocalRunControls() { }

        private bool TryCoopPosition(int slot, out Vector2 position)
        {
            position = Vector2.zero;
            PlayerVitals vitals;
            if (!playerVitals.TryGetValue(slot, out vitals)) return false;
            position = vitals.hitboxOffset;
            return true;
        }

        private Projectile ResolvePlayerShotPrefab(NetworkProjectile frame)
        {
            if (frame == null || frame.template != 77) return null;
            return new Projectile { baseData = new ProjectileData { damage = 4.75f } };
        }

        private Peer FindPeerBySlot(int slot)
        {
            foreach (Peer peer in peers.Values)
                if (peer.assignedSlot == slot) return peer;
            return null;
        }

        private byte[] WrapWorldPacket(byte[] packet) { return packet; }
        private void BroadcastPacket(byte[] packet)
        {
            broadcastPackets.Add(new RecordedPacket { packet = packet });
        }
        private void SendWorldPacket(byte[] packet, PeerHandle target)
        {
            sentPackets.Add(new RecordedPacket { packet = packet, target = target });
        }

        private PlayerVitals AddVitals(int slot, Vector2 offset, float health)
        {
            PlayerVitals vitals = new PlayerVitals {
                hitboxOffset = offset,
                hitboxSize = new Vector2(1f, 1f),
                health = health
            };
            playerVitals[slot] = vitals;
            return vitals;
        }

        private static int checks;

        private static void Check(bool value, string label)
        {
            checks++;
            if (!value) throw new Exception("FAIL " + label);
        }

        private static T Get<T>(EtgMultiplayerPlugin plugin, string name)
        {
            return (T)typeof(EtgMultiplayerPlugin).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic).GetValue(plugin);
        }

        private static void Set(EtgMultiplayerPlugin plugin, string name, object value)
        {
            typeof(EtgMultiplayerPlugin).GetField(name,
                BindingFlags.Instance | BindingFlags.NonPublic).SetValue(plugin, value);
        }

        private static T Call<T>(EtgMultiplayerPlugin plugin, string name, params object[] args)
        {
            return (T)typeof(EtgMultiplayerPlugin).GetMethod(name,
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(plugin, args);
        }

        private static void Call(EtgMultiplayerPlugin plugin, string name, params object[] args)
        {
            typeof(EtgMultiplayerPlugin).GetMethod(name,
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(plugin, args);
        }

        public static int Main()
        {
            try
            {
                CheckClientHitDedupAndStateSequence();
                CheckOldRoundHitCannotRewindHostState();
                CheckClientPhaseIsHostDriven();
                CheckClientFightUnlocksNativeConversation();
                CheckClaimsDeathOnlyForPendingAuthorizedHit();
                CheckSpectatorRoleHidesGunAndInput();
                CheckClearRestoresRoleAndResetsState();
                CheckHostRealShotUsesProjectileDamageAndHitbox();
                CheckHostRealShotCanResolveDamageAfterFirstSample();
                CheckDoubleKnockoutAdvancesSurvivingSpectators();
                CheckDoubleKnockoutLeavesNoChampion();
                CheckClientNoChampionTerminalRemainsHostOwned();
                CheckDoubleKnockoutAwardsOnlyActualSurvivor();
                CheckDisconnectDoesNotSkipSurvivingSlots();
                CheckScenePredicateAlsoSuppressesNativeDirector();
                CheckExistingVictorySettlementDefaultIsUnchanged();
                Console.WriteLine("COOPPAST_DUEL_RUNTIME PASS checks=" + checks);
                return 0;
            }
            catch (Exception error)
            {
                Exception detail = error.InnerException ?? error;
                Console.Error.WriteLine("COOPPAST_DUEL_RUNTIME FAIL checks=" + checks
                    + " " + detail.GetType().Name + ": " + detail.Message);
                return 1;
            }
        }

        private static void CheckClientHitDedupAndStateSequence()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            GameManager.Instance.PrimaryPlayer.healthHaver.health = 6f;
            byte[] first = CoopPastDuelWire.BuildHit(10, 1, 0, 1, 0x03, 0, 1, 44u, 2f, 1,
                1f, 0f, 1f, 0f, 215);
            byte[] newerState = CoopPastDuelWire.BuildState(11, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 215);
            byte[] sameHitAgain = CoopPastDuelWire.BuildHit(12, 1, 0, 1, 0x03, 0, 1, 44u, 2f, 1,
                1f, 0f, 1f, 0f, 215);
            Call(plugin, "HandleCoopPastDuel", first);
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 1
                && GameManager.Instance.PrimaryPlayer.healthHaver.lastDamage == 2f,
                "authorized hit applies real packet damage once");
            Call(plugin, "HandleCoopPastDuel", newerState);
            Call(plugin, "HandleCoopPastDuel", sameHitAgain);
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 1,
                "newer state does not reject a unique later hit and duplicate hit does not replay damage");
            byte[] newerHit = CoopPastDuelWire.BuildHit(13, 1, 0, 1, 0x03, 0, 1, 45u, 1.5f, 1,
                -1f, 0f, 1f, 0f, 215);
            Call(plugin, "HandleCoopPastDuel", newerHit);
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 2,
                "unique shot id still applies after a newer state sequence");
            byte[] newestState = CoopPastDuelWire.BuildState(15, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 215);
            byte[] hitBeforeNewestState = CoopPastDuelWire.BuildHit(14, 1, 0, 1, 0x03, 0, 1,
                46u, 0.5f, 1, 1f, 0f, 1f, 0f, 215);
            Call(plugin, "HandleCoopPastDuel", newestState);
            Call(plugin, "HandleCoopPastDuel", hitBeforeNewestState);
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 3,
                "state delivered first does not consume an older unique authorized hit");
        }

        private static void CheckClientPhaseIsHostDriven()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            byte[] intro = CoopPastDuelWire.BuildState(20, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseIntro, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", intro);
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseIntro,
                "client adopts host intro phase");
            Time.unscaledTime = 5f;
            Call(plugin, "TickCoopPastDuel");
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseIntro,
                "client tick never advances the local phase timer");
            byte[] outro = CoopPastDuelWire.BuildWinner(21, 1, 0, 1, 0x03, 1, 215);
            Call(plugin, "HandleCoopPastDuel", outro);
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseOutro
                && Get<int>(plugin, "coopPastDuelWinner") == 1,
                "client outro and winner come from host packet");
            Time.unscaledTime = 60f;
            Call(plugin, "TickCoopPastDuel");
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseOutro,
                "client does not locally complete the host outro");
        }

        private static void CheckOldRoundHitCannotRewindHostState()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            byte[] secondRound = CoopPastDuelWire.BuildState(25, 2, 0, 1, 0x03,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", secondRound);
            byte[] oldRoundHit = CoopPastDuelWire.BuildHit(24, 1, 0, 1, 0x03, 0, 1,
                47u, 2f, 1, 1f, 0f, 1f, 0f, 215);
            Call(plugin, "HandleCoopPastDuel", oldRoundHit);
            Check(Get<ushort>(plugin, "coopPastDuelRound") == 2,
                "delayed prior-round hit does not rewind the latest host state");
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 0,
                "delayed prior-round hit cannot apply damage in a new match");
        }

        private static void CheckClaimsDeathOnlyForPendingAuthorizedHit()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            GameManager.Instance.PrimaryPlayer.healthHaver.health = 1f;
            byte[] hit = CoopPastDuelWire.BuildHit(30, 1, 0, 1, 0x03, 0, 1, 50u, 2f, 1,
                1f, 0f, 1f, 0f, 215);
            Call(plugin, "HandleCoopPastDuel", hit);
            Check(Get<bool>(plugin, "coopPastDuelLocalDeath"),
                "authorized lethal hit records local duel death");
            Check(!plugin.CoopPastDuelClaimsDeath(GameManager.Instance.PrimaryPlayer),
                "claims death is false outside the ApplyDamage call");
            Check(GameManager.Instance.PrimaryPlayer.healthHaver.damageCalls == 1,
                "lethal authorized hit applies exactly once");
        }

        private static void CheckClientFightUnlocksNativeConversation()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            byte[] intro = CoopPastDuelWire.BuildState(31, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseIntro, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", intro);
            Check(player.inputOverrides.Contains("past"),
                "intro fixture models the native past input override");
            byte[] fight = CoopPastDuelWire.BuildState(32, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", fight);
            Check(!player.inputOverrides.Contains("past") && player.inputOverrides.Count == 0,
                "host fight state releases both conversation and duelist input overrides");
        }

        private static void CheckSpectatorRoleHidesGunAndInput()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            Set(plugin, "mySlot", 2);
            byte[] state = CoopPastDuelWire.BuildState(40, 1, 0, 1, 0x07,
                CoopPastDuelWire.PhaseFight, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", state);
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            Check(player.inputOverrides.Count > 0 && player.gunHidden == 1 && player.handHidden == 1,
                "spectator slot gets input and renderer suppression");
            Check(player.healthHaver.PreventAllDamage && !player.specRigidbody.CollideWithOthers,
                "spectator cannot take damage or collide");
            Call(plugin, "ClearCoopPastDuel");
            Check(player.inputOverrides.Count == 0 && player.gunHidden == 0 && player.handHidden == 0,
                "clear restores spectator input and renderers");
        }

        private static void CheckClearRestoresRoleAndResetsState()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            PlayerController player = GameManager.Instance.PrimaryPlayer;
            player.healthHaver.PreventAllDamage = false;
            player.specRigidbody.CollideWithOthers = true;
            byte[] state = CoopPastDuelWire.BuildState(50, 1, 0, 1, 0x07,
                CoopPastDuelWire.PhaseOutro, 1, 215);
            Call(plugin, "HandleCoopPastDuel", state);
            Call(plugin, "ClearCoopPastDuel");
            Check(!Get<bool>(plugin, "coopPastDuelActive")
                && Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseWaiting
                && Get<int>(plugin, "coopPastDuelWinner") == -1
                && Get<int>(plugin, "coopPastDuelSlotA") == -1,
                "clear resets duel lifecycle state");
            Check(!player.healthHaver.PreventAllDamage && player.specRigidbody.CollideWithOthers,
                "clear restores saved damage and collision flags");
        }

        private static void CheckHostRealShotUsesProjectileDamageAndHitbox()
        {
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            GameManager.HasInstance = true;
            Set(plugin, "hosting", true);
            Set(plugin, "sessionStarted", true);
            Set(plugin, "coopPastDuelActive", true);
            Set(plugin, "coopPastDuelConnectedMask", (byte)0x03);
            Set(plugin, "coopPastDuelSlotA", 0);
            Set(plugin, "coopPastDuelSlotB", 1);
            Set(plugin, "coopPastDuelRound", (ushort)1);
            Set(plugin, "coopPastDuelPhase", CoopPastDuelWire.PhaseFight);
            AddVitals(plugin, 0, new Vector2(0f, 0f), 6f);
            AddVitals(plugin, 1, new Vector2(10f, 0f), 6f);
            Peer peer = new Peer { assignedSlot = 1 };
            Get<Dictionary<PeerHandle, Peer>>(plugin, "peers")[peer.handle] = peer;
            Projectile projectile = new Projectile {
                baseData = new ProjectileData { damage = 4.75f },
                damageTypes = CoreDamageTypes.Fire
            };
            projectile.transform.position = new Vector3(10f, 0f, 0f);
            Get<Dictionary<Projectile, PlayerShot>>(plugin, "localPlayerShots")[projectile] = new PlayerShot {
                ownerLease = new PlayerShotOwnerLease { slot = 0 },
                frame = new NetworkProjectile { id = 77u, owner = 0, projectile = projectile }
            };
            Call(plugin, "CoopPastDuelScanHostHits");
            List<RecordedPacket> sent = Get<List<RecordedPacket>>(plugin, "sentPackets");
            Check(sent.Count == 1,
                "host emits one directed hit from a real local shot");
            CoopPastDuelWire.Packet packet;
            Check(CoopPastDuelWire.TryRead(sent[0].packet, 215, out packet)
                && packet.Damage == 4.75f && packet.ShotId == 77u
                && packet.Attacker == 0 && packet.Target == 1,
                "host hit carries native projectile damage and shot identity");
            Call(plugin, "CoopPastDuelScanHostHits");
            Check(sent.Count == 1,
                "same real shot cannot authorize a second hit");
        }

        private static void CheckHostRealShotCanResolveDamageAfterFirstSample()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            Set(plugin, "IsClient", false);
            Set(plugin, "hosting", true);
            Peer peer = new Peer { assignedSlot = 1 };
            Get<Dictionary<PeerHandle, Peer>>(plugin, "peers")[peer.handle] = peer;
            Projectile projectile = new Projectile();
            projectile.transform.position = new Vector3(10f, 0f, 0f);
            PlayerShot shot = new PlayerShot {
                ownerLease = new PlayerShotOwnerLease { slot = 0 },
                frame = new NetworkProjectile { id = 78u, owner = 0, projectile = projectile }
            };
            Get<Dictionary<Projectile, PlayerShot>>(plugin, "localPlayerShots")[projectile] = shot;
            Call(plugin, "CoopPastDuelScanHostHits");
            Check(Get<List<RecordedPacket>>(plugin, "sentPackets").Count == 0,
                "unresolved projectile data does not authorize fabricated damage");
            projectile.baseData = new ProjectileData { damage = 4.75f };
            Call(plugin, "CoopPastDuelScanHostHits");
            Check(Get<List<RecordedPacket>>(plugin, "sentPackets").Count == 1,
                "an unresolved first sample does not consume the real shot hit identity");
        }

        private static void CheckDoubleKnockoutAdvancesSurvivingSpectators()
        {
            EtgMultiplayerPlugin plugin = HostPlugin(0x0F);
            GameManager.Instance.PrimaryPlayer.healthHaver.health = 0f;
            Get<Dictionary<int, PlayerVitals>>(plugin, "playerVitals")[1].health = 0f;
            Call(plugin, "CoopPastDuelResolveWinner");
            Check(Get<bool[]>(plugin, "coopPastDuelEliminated")[0]
                && Get<bool[]>(plugin, "coopPastDuelEliminated")[1],
                "double knockout eliminates both actual dead duelists");
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseOutro
                && !Get<bool>(plugin, "coopPastDuelFinalPending")
                && Get<int>(plugin, "coopPastDuelWinner") == -1,
                "two surviving spectators retain a no-winner match outro");
            Time.unscaledTime = 3f;
            Call(plugin, "TickCoopPastDuelHost");
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseIntro
                && Get<int>(plugin, "coopPastDuelSlotA") == 2
                && Get<int>(plugin, "coopPastDuelSlotB") == 3
                && Get<ushort>(plugin, "coopPastDuelRound") == 2,
                "remaining third and fourth slots actually enter the next match");
            Check(Get<int>(plugin, "settlementRequests") == 0,
                "double knockout does not fabricate an early whole-tournament victory");
        }

        private static void CheckDoubleKnockoutLeavesNoChampion()
        {
            EtgMultiplayerPlugin plugin = HostPlugin(0x03);
            GameManager.Instance.PrimaryPlayer.healthHaver.health = 0f;
            Get<Dictionary<int, PlayerVitals>>(plugin, "playerVitals")[1].health = 0f;
            Call(plugin, "CoopPastDuelResolveWinner");
            Check(Get<bool>(plugin, "coopPastDuelFinished")
                && Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseComplete
                && Get<int>(plugin, "coopPastDuelFinalWinner") == -1,
                "all dead has a complete state with no surviving champion");
            Time.unscaledTime = 8f;
            Call(plugin, "TickCoopPastDuelHost");
            Check(Get<ushort>(plugin, "coopPastDuelRound") == 1
                && Get<int>(plugin, "settlementRequests") == 1
                && Get<byte>(plugin, "settlementReason") == 3,
                "no-champion terminal ends once as a duel result rather than victory");
            List<RecordedPacket> packets = Get<List<RecordedPacket>>(plugin, "broadcastPackets");
            CoopPastDuelWire.Packet terminal;
            Check(packets.Count > 0 && CoopPastDuelWire.TryRead(packets[packets.Count - 1].packet,
                215, out terminal) && terminal.Phase == CoopPastDuelWire.PhaseComplete
                && terminal.Winner == CoopPastDuelWire.NoSlot,
                "host publishes the no-champion terminal state");
            Get<Dictionary<PeerHandle, Peer>>(plugin, "peers").Remove(new PeerHandle { id = 1 });
            Call(plugin, "TickCoopPastDuelHost");
            Check(Get<int>(plugin, "settlementRequests") == 1
                && Get<ushort>(plugin, "coopPastDuelRound") == 1
                && Get<int>(plugin, "coopPastDuelFinalWinner") == -1,
                "terminal roster refresh does not fabricate a champion or a new settlement");
        }

        private static void CheckClientNoChampionTerminalRemainsHostOwned()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            byte[] terminal = CoopPastDuelWire.BuildState(70, 1, 0, 1, 0x03,
                CoopPastDuelWire.PhaseComplete, CoopPastDuelWire.NoSlot, 215);
            Call(plugin, "HandleCoopPastDuel", terminal);
            Check(Get<bool>(plugin, "coopPastDuelFinished")
                && Get<int>(plugin, "coopPastDuelFinalWinner") == -1,
                "client preserves the host no-champion terminal fact");
            Time.unscaledTime = 20f;
            Call(plugin, "TickCoopPastDuel");
            Check(Get<byte>(plugin, "coopPastDuelPhase") == CoopPastDuelWire.PhaseComplete
                && Get<ushort>(plugin, "coopPastDuelRound") == 1,
                "client no-champion result never locally restarts a match");
        }

        private static void CheckDoubleKnockoutAwardsOnlyActualSurvivor()
        {
            EtgMultiplayerPlugin plugin = HostPlugin(0x07);
            GameManager.Instance.PrimaryPlayer.healthHaver.health = 0f;
            Get<Dictionary<int, PlayerVitals>>(plugin, "playerVitals")[1].health = 0f;
            Call(plugin, "CoopPastDuelResolveWinner");
            Check(Get<int>(plugin, "coopPastDuelFinalWinner") == 2,
                "single actual surviving spectator becomes the final champion");
            Time.unscaledTime = 3f;
            Call(plugin, "TickCoopPastDuelHost");
            Check(Get<bool>(plugin, "coopPastDuelFinished")
                && Get<int>(plugin, "settlementRequests") == 1
                && Get<byte>(plugin, "settlementReason") == 3,
                "champion is settled once only after the final outro");
        }

        private static void CheckDisconnectDoesNotSkipSurvivingSlots()
        {
            EtgMultiplayerPlugin plugin = HostPlugin(0x0F);
            Get<Dictionary<PeerHandle, Peer>>(plugin, "peers").Remove(new PeerHandle { id = 1 });
            Call(plugin, "TickCoopPastDuelHost");
            Check(Get<byte>(plugin, "coopPastDuelConnectedMask") == 0x0D
                && Get<bool[]>(plugin, "coopPastDuelEliminated")[1],
                "disconnected duelist forfeits and leaves the connected roster");
            Check(Get<int>(plugin, "coopPastDuelSlotA") == 2
                && Get<int>(plugin, "coopPastDuelSlotB") == 3
                && !Get<bool>(plugin, "coopPastDuelFinalPending"),
                "forfeit continues with the least-played surviving slots rather than ending early");
            Check(Get<int>(plugin, "settlementRequests") == 0,
                "forfeit with other survivors is not a whole-tournament victory");
        }

        private static void CheckScenePredicateAlsoSuppressesNativeDirector()
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            Set(plugin, "currentFloorDescriptor", null);
            GameManager.IsCoopPast = true;
            GameManager.Instance.CurrentLevelOverrideState = GameManager.LevelOverrideState.CHARACTER_PAST;
            Check(Call<bool>(plugin, "CoopPastDuelSceneActive")
                && Call<bool>(plugin, "CoopPastDuelSuppressNative"),
                "native past scene facts use the same tick and director ownership predicate");
            GameManager.IsCoopPast = false;
        }

        private static void CheckExistingVictorySettlementDefaultIsUnchanged()
        {
            EtgMultiplayerPlugin plugin = HostPlugin(0x03);
            plugin.RequestVictorySettlement();
            Check(Get<byte>(plugin, "settlementReason") == 2
                && Get<int>(plugin, "settlementRequests") == 1
                && Get<string>(plugin, "deathSummaryOpenReport") == "custom-victory",
                "existing no-argument victory callers preserve reason two and ordinary presentation");
            plugin.RequestVictorySettlement();
            Check(Get<int>(plugin, "settlementRequests") == 1,
                "existing settlement setup still executes once");
        }

        private static EtgMultiplayerPlugin HostPlugin(byte connectedMask)
        {
            EtgMultiplayerPlugin plugin = ClientPlugin();
            Set(plugin, "IsClient", false);
            Set(plugin, "hosting", true);
            Set(plugin, "mySlot", 0);
            Set(plugin, "coopPastDuelConnectedMask", connectedMask);
            Time.unscaledTime = 0f;
            Dictionary<PeerHandle, Peer> peers = Get<Dictionary<PeerHandle, Peer>>(plugin, "peers");
            for (int slot = 0; slot < 4; slot++)
            {
                if ((connectedMask & (1 << slot)) == 0) continue;
                AddVitals(plugin, slot, new Vector2(slot * 10f, 0f), 6f);
                if (slot == 0) continue;
                PeerHandle handle = new PeerHandle { id = slot };
                peers[handle] = new Peer { assignedSlot = slot, handle = handle };
            }
            return plugin;
        }

        private static void AddVitals(EtgMultiplayerPlugin plugin, int slot, Vector2 offset, float health)
        {
            PlayerVitals vitals = new PlayerVitals {
                hitboxOffset = offset,
                hitboxSize = new Vector2(1f, 1f),
                health = health
            };
            Get<Dictionary<int, PlayerVitals>>(plugin, "playerVitals")[slot] = vitals;
        }

        private static EtgMultiplayerPlugin ClientPlugin()
        {
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            GameManager.HasInstance = true;
            Pixelator.Instance = new Pixelator();
            EtgMultiplayerPlugin plugin = new EtgMultiplayerPlugin();
            Set(plugin, "IsClient", true);
            Set(plugin, "sessionStarted", true);
            Set(plugin, "mySlot", 1);
            Set(plugin, "currentFloorDescriptor", new FloorDescriptor { scene = "fs_coop" });
            Set(plugin, "coopPastDuelActive", true);
            Set(plugin, "coopPastDuelPhase", CoopPastDuelWire.PhaseFight);
            Set(plugin, "coopPastDuelConnectedMask", (byte)3);
            Set(plugin, "coopPastDuelSlotA", 0);
            Set(plugin, "coopPastDuelSlotB", 1);
            Set(plugin, "coopPastDuelRound", (ushort)1);
            AddVitals(plugin, 0, new Vector2(0f, 0f), 6f);
            AddVitals(plugin, 1, new Vector2(10f, 0f), 6f);
            return plugin;
        }
    }
}
