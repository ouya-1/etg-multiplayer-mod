using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

// Issue #6 / C15: source-bound audit of the real submission entry.
//
// Every product member below this fixture's own stubs is *unmodified product source*, extracted from
// src/EtgMultiplayerActiveEffects.cs by tools/extract_product_members.ps1 (read-only Roslyn).  The three
// same-named SubmitActiveProfile overloads cannot be taken by that shared extractor (it selects members
// by name and refuses "found 3"), so the runner selects them by arity with the same Roslyn parser and
// appends them as a second partial-class block of the generated file; their spans are recorded in the
// identity JSON just like every other member's.
//
// The stand-ins below exist only for the Unity/game object boundaries (Vector2/Vector3/GameObject/
// PlayerController/PlayerItem families/RoomHandler/GameManager/EnemyDatabase/MineCartController/
// StaticReferenceManager), the plugin identity (Instance/IsClient/sessionStarted/HasManualPeer/
// mySlot) and the transport (SendWorldPacket/LogBoth).  Nothing here re-implements a product decision:
// the conditions, the ordinal allocation, the pending queue, the request encoding and every prefix's
// return value are the product's own code.
namespace UnityEngine
{
    public struct Vector2
    {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float magnitude { get { return (float)Math.Sqrt(x * x + y * y); } }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public Vector2 normalized
        {
            get
            {
                float m = magnitude;
                if (m < 0.0001f) return new Vector2(0f, 0f);
                return new Vector2(x / m, y / m);
            }
        }
        public static Vector2 zero { get { return new Vector2(0f, 0f); } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
        public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x + b.x, a.y + b.y); }
        public static Vector2 operator *(Vector2 a, float s) { return new Vector2(a.x * s, a.y * s); }
        public static Vector2 operator /(Vector2 a, float s)
        {
            return new Vector2(s == 0f ? 0f : a.x / s, s == 0f ? 0f : a.y / s);
        }
    }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; absoluteRoom = null; }
        public Vector2 XY() { return new Vector2(x, y); }
        // The corpse registry answers "which room is this position in"; the stand-in returns the room
        // the fixture attached to the position, so AnyCorpseInUserRoom's own comparison is what decides.
        public RoomHandler absoluteRoom;
        public RoomHandler GetAbsoluteRoom() { return absoluteRoom; }
        public static implicit operator Vector3(Vector2 v) { return new Vector3(v.x, v.y, 0f); }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public class Transform
    {
        public Vector3 position;
        public Transform parent;
    }
    public class Object { }
    public class GameObject : Object
    {
        public string name = "object";
        public Transform transform = new Transform();
        // A prefab is a real actor only when it carries the component; the fixture decides that.
        public object component;
        public T GetComponent<T>() where T : class { return component as T; }
        public T GetComponentInChildren<T>(bool includeInactive) where T : class { return component as T; }
    }
    public static class Time { public static float unscaledTime; }
}
public class Gun : PickupObject { }
public class PassiveItem : PickupObject { }
public class PickupObject { public int PickupObjectId; public string name = "item"; public GameObject gameObject = new GameObject(); }
public class PlayerItem : PickupObject
{
    internal static readonly PlayerItem[] Installed = {
        new TargetedAttackPlayerItem { PickupObjectId = 443 }, new DirectionalAttackActiveItem { PickupObjectId = 242 },
        new RadialSlowItem { PickupObjectId = 237 }, new ActiveShieldItem { PickupObjectId = 447 },
        new HealPlayerItem { PickupObjectId = 63 }, new TeleporterPrototypeItem { PickupObjectId = 449 },
        new SpawnObjectPlayerItem { PickupObjectId = 448 }, new FoldingTableItem { PickupObjectId = 644 },
        new EscapeRopeItem { PickupObjectId = 306 }, new CorpseExplodeActiveItem { PickupObjectId = 403 }
    };
    public PlayerController LastOwner;
}
public class ExplosionData { public float damage = 10f; }
public class GoopDefinition { }
public class tk2dBaseSprite { }
public class AIActor
{
    public string EnemyGuid = "enemy";
    public GameObject gameObject = new GameObject();
}
public class RoomHandler
{
    public bool CompletelyPreventLeaving;
}
public class PlayerController
{
    public Vector2 CenterPosition;
    public Vector3 unadjustedAimPoint;
    public RoomHandler CurrentRoom;
    public bool IsInMinecart, IsInCombat;
    public MineCartController currentMineCart;
    // The item's own synergy predicate: the fixture answers per requested synergy type, including the
    // "the call itself throws" case the corpse-blast prefix guards with try/catch.
    public bool throwOnSynergyCheck;
    public bool corpseExploShoot;
    public bool crisisRock;
    public bool doubleTeleporters;
    public bool HasActiveBonusSynergy(CustomSynergyType type)
    {
        if (throwOnSynergyCheck) throw new InvalidOperationException("fixture-induced synergy failure");
        if (type == CustomSynergyType.CORPSE_EXPLOSHOOT) return corpseExploShoot;
        if (type == CustomSynergyType.CRISIS_ROCK) return crisisRock;
        if (type == CustomSynergyType.DOUBLE_TELEPORTERS) return doubleTeleporters;
        return false;
    }
}
public enum CustomSynergyType { CORPSE_EXPLOSHOOT, CRISIS_ROCK, DOUBLE_TELEPORTERS }
public static class AkSoundEngine { public static void PostEvent(string name, GameObject target) { } }
public class MineCartController
{
    public int evacuations;
    public bool lastUsePitfallLogic;
    public void EvacuateSpecificPlayer(PlayerController user, bool usePitfallLogic)
    {
        evacuations++;
        lastUsePitfallLogic = usePitfallLogic;
    }
}
public class StaticReferenceManager
{
    public static List<GameObject> AllCorpses = new List<GameObject>();
}
public class GameManager
{
    public static bool HasInstance;
    public static GameManager Instance;
    public PlayerController PrimaryPlayer;
}
public class EnemyDatabase
{
    public static AIActor byGuid;
    public static AIActor GetOrLoadByGuid(string guid) { return byGuid; }
}
// ---- the item families the eleven prefixes are managed for (shape only) ----
public class TargetedAttackPlayerItem : PlayerItem
{
    public ExplosionData strikeExplosionData = new ExplosionData();
    public bool doesGoop = true;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public float goopRadius = 2f;
}
public class DirectionalAttackActiveItem : PlayerItem
{
    public bool doesGoop = true;
    public GoopDefinition goopDefinition = new GoopDefinition();
    public float attackLength = 4f;
}
public class AffectEnemiesInRadiusItem : PlayerItem { }
public class RadialSlowItem : AffectEnemiesInRadiusItem
{
    public float EffectRadius = 5f;
    public float EffectTime;
}
public class ActiveShieldItem : PlayerItem { public float MaxShieldTime = 5f; public bool IsCurrentlyActive; }
public class TeleporterPrototypeItem : PlayerItem { }
public class PaydayDrillItem : PlayerItem { }
public class HealPlayerItem : PlayerItem
{
    public bool HealsBothPlayers = true;
    public float healingAmount = 1000f;
    public bool HasHealingSynergy;
    public bool DoesRevive;
    public bool ProvidesTemporaryDamageBuff;
}
public class SpawnObjectPlayerItem : PlayerItem
{
    public bool IsCigarettes;
    public bool IsKageBunshinItem;
    public bool SpawnRadialCopies;
    public bool HasOverrideSynergyItem;
    public string enemyGuidToSpawn = "";
    public GameObject objectToSpawn;
}
public class FoldingTableItem : PlayerItem { public GameObject TableToSpawn = new GameObject(); }
public class CorpseExplodeActiveItem : PlayerItem { public ExplosionData CorpseExplosionData = new ExplosionData(); }
public class EscapeRopeItem : PlayerItem { }

namespace EtgMultiplayer
{
    public struct PeerHandle { public int id; public PeerHandle(int value) { id = value; } }

    public partial class EtgMultiplayerPlugin
    {
        // ---- plugin identity and transport: the boundaries this audit does not test ----
        public static EtgMultiplayerPlugin Instance;
        private bool sessionStarted = true;
        private static readonly CompatPickupWireMap pickupWireMap = InstalledPickupFixture.Build(PlayerItem.Installed);
        private bool hosting { get { return !clientMode; } }
        // Host-local healing belongs to test_host_shared_heal, never to these client submission cases.
        private Guid EnsureLocalIncarnation() { throw new NotSupportedException("host-local heal"); }
        private object ActiveItemAnswerTable(int slot, Guid incarnation) { throw new NotSupportedException("host-local heal"); }
        private bool EnsureActiveItemAnswerRoom(Guid incarnation, object table) { throw new NotSupportedException("host-local heal"); }
        private void AnswerActiveItemUse(int slot, Guid incarnation, int id, uint ordinal, byte profile, byte flags,
            Vector2 point, Vector2 applied, byte result, byte reason) { throw new NotSupportedException("host-local heal"); }
        private bool clientMode = true;
        private bool IsClient { get { return clientMode; } }
        private byte mySlot = 2;
        private bool hasManualPeer = true;
        private PeerHandle manualPeer = new PeerHandle(7);
        private bool HasManualPeer { get { return hasManualPeer; } }
        private bool recoveryRuntimeEnabled = true;
        private bool ClientRecoveryBlocked { get { return false; } }
        private uint DurableActiveItemOrdinal() { return uint.MaxValue; }
        internal readonly List<byte[]> sentPackets = new List<byte[]>();
        private void SendWorldPacket(byte[] packet, PeerHandle target) { sentPackets.Add(packet); }
        internal readonly List<string> logs = new List<string>();
        private void LogBoth(string message) { logs.Add(message); }
        private bool ExecuteCookieRevival(Vector2 origin, int slot)
        {
            throw new NotSupportedException("Cookie revival is outside this submission fixture.");
        }

        // ---- fixtures seams: read-only accessors and the two injection points the boundaries need ----
        public void TestConfigure(bool client, bool session, bool hostPeer, byte slot)
        {
            clientMode = client;
            sessionStarted = session;
            hasManualPeer = hostPeer;
            mySlot = slot;
            activeItemUseOrdinal = 0;
            activeItemPending.Clear();
            sentPackets.Clear();
            logs.Clear();
            activeItemHealAppliedKeys.Clear();
            activeItemUseSent = 0;
            activeItemUseInvalid = 0;
            activeItemStrikeSuppressed = 0;
            activeItemHealApplied = 0;
            activeItemUseLast = "none";
        }
        public int TestPendingCount { get { return activeItemPending.Count; } }
        public int TestOrdinal { get { return (int)activeItemUseOrdinal; } }
        public long TestSent { get { return activeItemUseSent; } }
        public long TestInvalid { get { return activeItemUseInvalid; } }
        public long TestStrikeSuppressed { get { return activeItemStrikeSuppressed; } }
        public long TestHealAppliedCount { get { return activeItemHealApplied; } }
        public int TestPacketCount { get { return sentPackets.Count; } }
        public byte[] TestPacket(int index) { return index < sentPackets.Count ? sentPackets[index] : null; }
        public int TestLogCount { get { return logs.Count; } }
        public string TestLastLog() { return logs.Count == 0 ? "" : logs[logs.Count - 1]; }
        public bool TestHasLog(string fragment)
        {
            for (int i = 0; i < logs.Count; i++) if (logs[i].Contains(fragment)) return true;
            return false;
        }
        public float TestPendingNextAttemptAt(int index) { return activeItemPending[index].nextAttemptAt; }
        public float TestPendingDeadline(int index) { return activeItemPending[index].deadline; }
        public byte TestPendingFlags(int index) { return activeItemPending[index].flags; }
        public uint TestPendingOrdinal(int index) { return activeItemPending[index].ordinal; }
        public int TestPendingAttempts(int index) { return activeItemPending[index].attempts; }
        public bool TestHealKeyPresent(int slot, uint ordinal)
        {
            return activeItemHealAppliedKeys.Contains(ActiveItemHealKey(slot, ordinal));
        }
        // The revision the requests carry is the product's own constant (sourced from
        // WireProtocol.Revision); the runner pins both ends instead of hardcoding the number here.
        public byte TestProtocolRevision { get { return ProtocolRevision; } }
        public bool TestManagedProfile(PlayerItem item, byte profile) { return IsManagedActiveProfile(item, profile); }
        public bool TestTeleporterUseMatches(uint ordinal, PlayerItem item)
        {
            TeleporterUse use;
            return teleporterUses.TryGetValue(ordinal, out use) && use.Item == item;
        }
        // The real five-argument overload, reached the way every prefix reaches it.
        public uint TestSubmit(PlayerItem item, byte profile, Vector2 point)
        {
            return SubmitActiveProfile(item, profile, point);
        }
        public uint TestSubmitReplacing(PlayerItem item, byte profile, Vector2 point, bool replaced)
        {
            return SubmitActiveProfile(item, profile, point, replaced);
        }
        public void TestSendPendingAgain(int index) { SendActiveItemRequest(activeItemPending[index]); }
    }
}

// The audit itself.  Every check either reads a product decision (a prefix's return value, the pending
// queue, the request bytes) or a product counter; the fixture only supplies the object graph.
public class ActiveItemSubmitProfileTest
{
    private static int checks;
    private static int failures;
    private static readonly List<string> failedNames = new List<string>();

    private static void Check(string name, bool ok)
    {
        checks++;
        if (ok) Console.WriteLine("PASS " + name);
        else
        {
            failures++;
            failedNames.Add(name);
            Console.WriteLine("FAIL " + name);
        }
    }

    private static EtgMultiplayer.EtgMultiplayerPlugin NewPlugin()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = new EtgMultiplayer.EtgMultiplayerPlugin();
        plugin.TestConfigure(true, true, true, 2);
        EtgMultiplayer.EtgMultiplayerPlugin.Instance = plugin;
        GameManager.HasInstance = true;
        GameManager.Instance = new GameManager();
        StaticReferenceManager.AllCorpses = new List<GameObject>();
        EnemyDatabase.byGuid = null;
        Time.unscaledTime = 10f;
        return plugin;
    }

    private static PlayerController NewOwner(float x, float y)
    {
        PlayerController owner = new PlayerController();
        owner.CenterPosition = new Vector2(x, y);
        owner.unadjustedAimPoint = new Vector3(x, y, 0f);
        GameManager.Instance.PrimaryPlayer = owner;
        return owner;
    }

    private static T Owned<T>(T item, PlayerController owner) where T : PlayerItem
    {
        foreach (PlayerItem prototype in PlayerItem.Installed)
            if (prototype.GetType() == item.GetType()) item.PickupObjectId = prototype.PickupObjectId;
        item.LastOwner = owner;
        return item;
    }

    private static GameObject Corpse(RoomHandler room, bool withSprite)
    {
        GameObject corpse = new GameObject();
        corpse.transform.position.absoluteRoom = room;
        if (withSprite) corpse.component = new tk2dBaseSprite();
        return corpse;
    }

    private static int PacketInt(byte[] packet, int offset)
    {
        return BitConverter.ToInt32(packet, offset);
    }

    private static float PacketFloat(byte[] packet, int offset)
    {
        return BitConverter.ToSingle(packet, offset);
    }

    // ---- 1. who may submit at all -------------------------------------------------------------
    private static void OwnerResolutionGatesEverySubmission()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        TargetedAttackPlayerItem strike = Owned(new TargetedAttackPlayerItem(), owner);
        Check("session-gate-submits-when-started",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(strike, new Vector2(12f, 10f))
            && plugin.TestPendingCount == 1 && plugin.TestOrdinal == 1);
        plugin.TestConfigure(true, false, true, 2);
        Check("session-gate-refuses-before-the-session-started",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(strike, new Vector2(12f, 10f))
            && plugin.TestPendingCount == 0 && plugin.TestOrdinal == 0);
        plugin.TestConfigure(false, true, true, 2);
        Check("session-gate-refuses-on-the-host",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(strike, new Vector2(12f, 10f))
            && plugin.TestPendingCount == 0 && plugin.TestOrdinal == 0);
        plugin.TestConfigure(true, true, true, 2);
        TargetedAttackPlayerItem orphan = Owned(new TargetedAttackPlayerItem(), null);
        Check("owner-falls-back-to-the-primary-player",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(orphan, new Vector2(12f, 10f))
            && plugin.TestPendingCount == 1);
        PlayerController other = new PlayerController();
        orphan.LastOwner = other;
        plugin.TestConfigure(true, true, true, 2);
        Check("owner-fixture-keeps-last-owner-distinct-from-primary",
            ReferenceEquals(GameManager.Instance.PrimaryPlayer, owner)
            && !ReferenceEquals(orphan.LastOwner, GameManager.Instance.PrimaryPlayer));
        Check("owner-refuses-when-last-owner-is-not-the-primary-player",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(orphan, new Vector2(12f, 10f))
            && plugin.TestPendingCount == 0);
    }

    // ---- 2. the additive profiles keep the native call ----------------------------------------
    private static void AdditivePrefixesKeepTheNativeCallRunning()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        ActiveShieldItem shield = Owned(new ActiveShieldItem(), owner);
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemShieldPostfix(shield, owner);
        Check("shield-postfix-does-not-report-an-inactive-native-call", plugin.TestPendingCount == 0);
        shield.IsCurrentlyActive = true;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemShieldPostfix(shield, owner);
        Check("shield-postfix-reports-the-native-window",
            plugin.TestPendingCount == 1 && plugin.TestPacketCount == 1
            && plugin.TestPacket(0)[24] == 5 && plugin.TestStrikeSuppressed == 0);
        HealPlayerItem heal = Owned(new HealPlayerItem(), owner);
        Check("heal-prefix-lets-the-native-call-run",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemHealPrefix(heal, owner));
        Check("heal-prefix-reports-one-ordinal",
            plugin.TestPendingCount == 2 && plugin.TestOrdinal == 2 && plugin.TestPacket(1)[24] == 6);
        Check("heal-prefix-marks-this-process-as-already-healed",
            plugin.TestHealKeyPresent(2, 2u) && plugin.TestHealAppliedCount == 0);
        plugin.TestConfigure(true, true, true, 2);
        Check("heal-prefix-ignores-another-owner",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemHealPrefix(heal, NewOwner(3f, 3f))
            && plugin.TestPendingCount == 0 && plugin.TestOrdinal == 0);
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemShieldPostfix(shield, new PlayerController());
        Check("shield-postfix-ignores-another-owner", plugin.TestPendingCount == 0);
    }

    // ---- 3. the replacing profiles suppress the native call -----------------------------------
    private static void ReplacingPrefixesSuppressTheNativeCall()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        Check("strike-prefix-suppresses-the-native-explosion",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(
                Owned(new TargetedAttackPlayerItem(), owner), new Vector2(12f, 10f)));
        Check("strike-prefix-carries-profile-one-and-the-target",
            plugin.TestPacket(0)[24] == 1 && PacketFloat(plugin.TestPacket(0), 16) == 12f
            && plugin.TestStrikeSuppressed == 1);
        Check("goop-circle-prefix-suppresses-and-carries-profile-two",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemGoopCirclePrefix(
                Owned(new TargetedAttackPlayerItem(), owner), new Vector2(11f, 10f))
            && plugin.TestPacket(1)[24] == 2 && plugin.TestStrikeSuppressed == 2);
        Check("goop-line-prefix-suppresses-and-carries-profile-three",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemGoopLinePrefix(
                Owned(new DirectionalAttackActiveItem(), owner), new Vector2(13f, 10f))
            && plugin.TestPacket(2)[24] == 3);
        Check("radial-prefix-suppresses-and-carries-profile-four",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRadialControlPrefix(
                Owned(new RadialSlowItem(), owner), owner)
            && plugin.TestPacket(3)[24] == 4
            && PacketFloat(plugin.TestPacket(3), 16) == 10f);
        Check("escape-prefix-suppresses-and-carries-profile-seven",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapePrefix(
                Owned(new TeleporterPrototypeItem(), owner), owner)
            && plugin.TestPacket(4)[24] == 7);
        SpawnObjectPlayerItem turret = new SpawnObjectPlayerItem();
        AIActor prefabActor = new AIActor();
        prefabActor.gameObject.component = new AIActor();
        EnemyDatabase.byGuid = prefabActor;
        turret.enemyGuidToSpawn = "turret";
        Check("summon-prefix-suppresses-and-carries-profile-eight",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemSummonPrefix(Owned(turret, owner), owner)
            && plugin.TestPacket(5)[24] == 8);
        Check("room-object-prefix-suppresses-and-carries-profile-nine",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRoomObjectPrefix(
                Owned(new FoldingTableItem(), owner), owner)
            && plugin.TestPacket(6)[24] == 9);
        Check("rope-prefix-suppresses-and-carries-profile-ten",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapeRopePrefix(
                Owned(new EscapeRopeItem(), owner), owner)
            && plugin.TestPacket(7)[24] == 10);
        int corpseAnswers = plugin.TestPacketCount;
        owner.CurrentRoom = new RoomHandler();
        StaticReferenceManager.AllCorpses.Add(Corpse(owner.CurrentRoom, true));
        Check("corpse-blast-prefix-suppresses-and-carries-profile-eleven",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(
                Owned(new CorpseExplodeActiveItem(), owner), owner)
            && plugin.TestPacketCount == corpseAnswers + 1
            && plugin.TestPacket(corpseAnswers)[24] == 11);
    }

    // ---- 4. each prefix is gated by its own item shape -----------------------------------------
    private static void EachPrefixIsGatedByItsOwnItemShape()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        TargetedAttackPlayerItem deadStrike = new TargetedAttackPlayerItem();
        deadStrike.strikeExplosionData.damage = 0f;
        Check("strike-shape-needs-real-explosion-data",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemStrikePrefix(Owned(deadStrike, owner), Vector2.zero)
            && plugin.TestPendingCount == 0);
        TargetedAttackPlayerItem dry = new TargetedAttackPlayerItem();
        dry.doesGoop = false;
        Check("goop-circle-shape-needs-goop-data",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemGoopCirclePrefix(Owned(dry, owner), Vector2.zero)
            && plugin.TestPendingCount == 0);
        DirectionalAttackActiveItem shortLine = new DirectionalAttackActiveItem();
        shortLine.attackLength = 0f;
        Check("goop-line-shape-needs-a-length",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemGoopLinePrefix(Owned(shortLine, owner), Vector2.zero)
            && plugin.TestPendingCount == 0);
        RadialSlowItem overTime = new RadialSlowItem();
        overTime.EffectTime = 3f;
        Check("radial-shape-excludes-the-over-time-form",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRadialControlPrefix(Owned(overTime, owner), owner)
            && plugin.TestPendingCount == 0);
        ActiveShieldItem inertShield = new ActiveShieldItem();
        inertShield.MaxShieldTime = 0f;
        inertShield.IsCurrentlyActive = true;
        EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemShieldPostfix(Owned(inertShield, owner), owner);
        Check("shield-shape-needs-a-window", plugin.TestPendingCount == 0);
        HealPlayerItem synergyHeal = new HealPlayerItem();
        synergyHeal.HasHealingSynergy = true;
        Check("heal-shape-excludes-the-synergy-form",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemHealPrefix(Owned(synergyHeal, owner), owner)
            && plugin.TestPendingCount == 0);
        Check("escape-shape-needs-the-teleporter-family",
            !plugin.TestManagedProfile(Owned(new PlayerItem(), owner), 7) && plugin.TestPendingCount == 0);
        SpawnObjectPlayerItem cigarettes = new SpawnObjectPlayerItem();
        cigarettes.IsCigarettes = true;
        cigarettes.objectToSpawn = new GameObject();
        cigarettes.objectToSpawn.component = new AIActor();
        Check("summon-shape-excludes-cigarettes",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemSummonPrefix(Owned(cigarettes, owner), owner)
            && plugin.TestPendingCount == 0);
        FoldingTableItem emptyTable = new FoldingTableItem();
        emptyTable.TableToSpawn = null;
        Check("room-object-shape-needs-its-prefab",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRoomObjectPrefix(Owned(emptyTable, owner), owner)
            && plugin.TestPendingCount == 0);
        CorpseExplodeActiveItem dryBlast = new CorpseExplodeActiveItem();
        dryBlast.CorpseExplosionData = null;
        Check("corpse-blast-shape-needs-explosion-data",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(Owned(dryBlast, owner), owner)
            && plugin.TestPendingCount == 0);
        Check("rope-shape-needs-the-rope-item",
            !plugin.TestManagedProfile(Owned(new PlayerItem(), owner), 10) && plugin.TestPendingCount == 0);
    }

    // ---- 5. the corpse blast's local rule ------------------------------------------------------
    private static void CorpseBlastKeepsTheNativePathWithoutACorpse()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        owner.CurrentRoom = new RoomHandler();
        CorpseExplodeActiveItem blast = Owned(new CorpseExplodeActiveItem(), owner);
        Check("corpse-blast-lets-the-native-path-run-in-an-empty-room",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingCount == 0 && plugin.TestOrdinal == 0);
        StaticReferenceManager.AllCorpses.Add(Corpse(owner.CurrentRoom, false));
        Check("corpse-blast-ignores-a-corpse-without-a-sprite",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingCount == 0);
        StaticReferenceManager.AllCorpses.Clear();
        StaticReferenceManager.AllCorpses.Add(Corpse(new RoomHandler(), true));
        Check("corpse-blast-ignores-a-corpse-in-another-room",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingCount == 0);
        StaticReferenceManager.AllCorpses.Clear();
        StaticReferenceManager.AllCorpses.Add(Corpse(owner.CurrentRoom, true));
        Check("corpse-blast-replaces-the-native-path-with-a-corpse-present",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingCount == 1 && plugin.TestPendingFlags(0) == 0);
        plugin.TestConfigure(true, true, true, 2);
        owner.corpseExploShoot = true;
        owner.crisisRock = true;
        StaticReferenceManager.AllCorpses.Clear();
        StaticReferenceManager.AllCorpses.Add(Corpse(owner.CurrentRoom, true));
        Check("corpse-blast-carries-the-initiators-synergy-flags",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingFlags(0) == 3 && plugin.TestHasLog("synergies on the initiator"));
        plugin.TestConfigure(true, true, true, 2);
        owner.throwOnSynergyCheck = true;
        Check("corpse-blast-still-submits-when-the-synergy-check-throws",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemCorpseBlastPrefix(blast, owner)
            && plugin.TestPendingCount == 1 && plugin.TestPendingFlags(0) == 0
            && plugin.TestHasLog("synergy check failed"));
        owner.throwOnSynergyCheck = false;
    }

    // ---- 6. the room object's own placement rule ------------------------------------------------
    private static void RoomObjectPlacementPointFollowsTheAimRule()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        FoldingTableItem table = Owned(new FoldingTableItem(), owner);
        Check("room-object-placement-falls-back-to-the-body-when-the-aim-is-degenerate",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRoomObjectPrefix(table, owner)
            && PacketFloat(plugin.TestPacket(0), 16) == 10f
            && PacketFloat(plugin.TestPacket(0), 20) == 10f);
        plugin.TestConfigure(true, true, true, 2);
        owner.unadjustedAimPoint = new Vector3(30f, 10f, 0f);
        Check("room-object-placement-steps-one-unit-along-the-aim",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemRoomObjectPrefix(table, owner)
            && PacketFloat(plugin.TestPacket(0), 16) == 11f
            && PacketFloat(plugin.TestPacket(0), 20) == 10f);
    }

    // ---- 7. the rope's local cart half -----------------------------------------------------------
    private static void EscapeRopeKeepsTheCartHalfLocal()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        EscapeRopeItem rope = Owned(new EscapeRopeItem(), owner);
        owner.IsInMinecart = true;
        owner.CurrentRoom = new RoomHandler();
        owner.CurrentRoom.CompletelyPreventLeaving = true;
        owner.currentMineCart = new MineCartController();
        Check("rope-prefix-lets-the-native-path-run-in-a-room-that-prevents-leaving",
            EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapeRopePrefix(rope, owner)
            && owner.currentMineCart.evacuations == 0 && plugin.TestPendingCount == 0);
        owner.CurrentRoom.CompletelyPreventLeaving = false;
        Check("rope-prefix-evacuates-the-native-cart-before-submitting",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapeRopePrefix(rope, owner)
            && owner.currentMineCart.evacuations == 1 && owner.currentMineCart.lastUsePitfallLogic
            && plugin.TestPendingCount == 1);
        plugin.TestConfigure(true, true, true, 2);
        owner.currentMineCart = null;
        Check("rope-prefix-submits-without-a-cart",
            !EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapeRopePrefix(rope, owner)
            && plugin.TestPendingCount == 1);
    }

    // ---- 8. the submission's own bookkeeping ------------------------------------------------------
    private static void PrototypeSubmissionRetainsItsActivation()
    {
        foreach (bool synergy in new[] { false, true })
        foreach (bool combat in new[] { false, true })
        {
            EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
            PlayerController owner = NewOwner(10f, 10f);
            owner.doubleTeleporters = synergy;
            owner.IsInCombat = combat;
            TeleporterPrototypeItem item = Owned(new TeleporterPrototypeItem(), owner);
            string suffix = "-" + synergy + "-" + combat;
            bool native = EtgMultiplayer.EtgMultiplayerPlugin.ActiveItemEscapePrefix(item, owner);
            byte[] packet = plugin.TestPacket(0);
            Check("prototype-submit-carries-owner-flags" + suffix,
                !native && plugin.TestPendingCount == 1 && packet != null && packet[24] == 7
                && packet[26] == ((synergy ? 1 : 0) | (combat ? 2 : 0)));
            Check("prototype-submit-retains-item" + suffix,
                plugin.TestOrdinal == 1 && plugin.TestTeleporterUseMatches(1, item)
                && packet != null && PacketInt(packet, 12) == 1);
        }
    }

    private static void SubmissionNumbersRequestsAndDropsWithoutAHost()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        Time.unscaledTime = 20f;
        TargetedAttackPlayerItem strike = Owned(new TargetedAttackPlayerItem(), owner);
        uint first = plugin.TestSubmit(strike, 1, new Vector2(12f, 10f));
        uint second = plugin.TestSubmit(strike, 1, new Vector2(12f, 10f));
        Check("ordinals-are-allocated-per-submission", first == 1 && second == 2);
        Check("every-submission-queues-exactly-one-pending", plugin.TestPendingCount == 2);
        Check("the-deadline-is-the-giveup-window", Math.Abs(plugin.TestPendingDeadline(0) - 26f) < 0.001f);
        Check("the-first-send-arms-the-retry-interval",
            plugin.TestPendingAttempts(0) == 1
            && Math.Abs(plugin.TestPendingNextAttemptAt(0) - 20.15f) < 0.001f);
        byte[] packet = plugin.TestPacket(0);
        Check("request-carries-the-magic", PacketInt(packet, 0) == 0x4D475445);
        Check("request-carries-the-request-opcode", packet[4] == 0x5B);
        Check("request-carries-this-processes-slot", packet[5] == 2);
        Check("request-carries-the-protocol-revision", packet[7] == plugin.TestProtocolRevision);
        Check("request-carries-the-item-and-ordinal",
            PacketInt(packet, 8) == strike.PickupObjectId && PacketInt(packet, 12) == 1);
        Check("request-carries-the-point", PacketFloat(packet, 16) == 12f && PacketFloat(packet, 20) == 10f);
        Check("request-carries-the-profile-and-flags", packet[24] == 1 && packet[26] == 0);
        Time.unscaledTime = 21f;
        plugin.TestSendPendingAgain(0);
        byte[] again = plugin.TestPacket(plugin.TestPacketCount - 1);
        Check("a-repeated-send-bumps-the-attempt-and-the-interval",
            plugin.TestPendingAttempts(0) == 2
            && Math.Abs(plugin.TestPendingNextAttemptAt(0) - 21.15f) < 0.001f);
        Check("a-repeated-send-repeats-the-same-bytes",
            again.Length == packet.Length && again[12] == packet[12] && again[16] == packet[16]);
        plugin.TestConfigure(true, true, false, 2);
        uint orphan = plugin.TestSubmit(strike, 1, new Vector2(12f, 10f));
        Check("a-submission-without-a-host-consumes-an-ordinal",
            orphan == 1 && plugin.TestOrdinal == 1);
        Check("a-submission-without-a-host-drops-its-pending",
            plugin.TestPendingCount == 0 && plugin.TestSent == 1 && plugin.TestInvalid == 1);
        Check("a-submission-without-a-host-sends-nothing", plugin.TestPacketCount == 0);
        Check("a-submission-without-a-host-says-so",
            plugin.TestHasLog("dropped: no host connection"));
    }

    // ---- 9. the non-finite point is rejected before any ordinal -----------------------------------
    private static void NonFinitePointIsRejectedBeforeAnyOrdinal()
    {
        EtgMultiplayer.EtgMultiplayerPlugin plugin = NewPlugin();
        PlayerController owner = NewOwner(10f, 10f);
        TargetedAttackPlayerItem strike = Owned(new TargetedAttackPlayerItem(), owner);
        Check("a-nan-point-is-refused-with-ordinal-zero",
            plugin.TestSubmit(strike, 1, new Vector2(float.NaN, 10f)) == 0
            && plugin.TestInvalid == 1 && plugin.TestOrdinal == 0 && plugin.TestPendingCount == 0);
        Check("an-infinite-point-is-refused-with-ordinal-zero",
            plugin.TestSubmit(strike, 1, new Vector2(1f, float.PositiveInfinity)) == 0
            && plugin.TestInvalid == 2 && plugin.TestOrdinal == 0);
        Check("a-refused-point-does-not-consume-an-ordinal",
            plugin.TestSubmit(strike, 1, new Vector2(1f, 2f)) == 1 && plugin.TestOrdinal == 1);
        Check("the-refusal-is-logged", plugin.TestHasLog("had a non-finite point"));
    }

    public static int Main(string[] args)
    {
        try
        {
            Console.WriteLine("ACTIVE_ITEM_SUBMIT_PROFILE_START");
            Console.Out.Flush();
            OwnerResolutionGatesEverySubmission();
            AdditivePrefixesKeepTheNativeCallRunning();
            ReplacingPrefixesSuppressTheNativeCall();
            EachPrefixIsGatedByItsOwnItemShape();
            CorpseBlastKeepsTheNativePathWithoutACorpse();
            RoomObjectPlacementPointFollowsTheAimRule();
            EscapeRopeKeepsTheCartHalfLocal();
            PrototypeSubmissionRetainsItsActivation();
            SubmissionNumbersRequestsAndDropsWithoutAHost();
            NonFinitePointIsRejectedBeforeAnyOrdinal();
        }
        catch (Exception exception)
        {
            failures++;
            failedNames.Add("harness-exception");
            Console.WriteLine("HARNESS-EXCEPTION " + exception.GetType().Name + ": " + exception.Message);
        }
        Console.WriteLine("SUMMARY checks=" + checks + " failures=" + failures
            + " nativeUnityExecution=false sourceBoundSubmitEntry=true failed="
            + string.Join(",", failedNames.ToArray()));
        Console.Out.Flush();
        return failures == 0 ? 0 : 1;
    }
}

