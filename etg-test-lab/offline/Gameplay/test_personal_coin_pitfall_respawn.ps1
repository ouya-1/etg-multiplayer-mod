#requires -Version 7
# Offline test for P0-2: personal wallet-spilled coins (BankBagItem / SpawnCurrencyManual)
# retain owner/source/amount/remaining lifespan across pitfall respawn (DebrisObject.MaybeRespawnIfImportant).
# Compiles actual production WorldCoinPresentation, WorldCoinViewPort, PersonalCoinRules, and ledgers in C# 5.
$ErrorActionPreference = 'Stop'

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$srcRoot = Join-Path $repoRoot 'src'
$economy = 'Gameplay/ItemsAndOther/Economy'
$loot = 'Gameplay/ItemsAndOther/Loot'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)

function Read-Source($rel) { [IO.File]::ReadAllText((Join-Path $srcRoot $rel)) }
function Tree([string]$body, [string]$name) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($body, $parse, $name) }
$cache = @{}
function Top($file, $name = 'EtgMultiplayerPlugin') {
    if (!$cache.ContainsKey($file)) { $cache[$file] = (Tree (Read-Source $file) $file).GetRoot() }
    $nodes = @($cache[$file].Members.Members | Where-Object { $_.Identifier.ValueText -ceq $name -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' })
    if ($nodes.Count -ne 1) { throw "Expected one EtgMultiplayer.$name in $file" }
    $nodes[0]
}
function Find-Member($type, [string]$name) {
    $members = @($type.Members | Where-Object { $null -eq $_.ExplicitInterfaceSpecifier -and
        ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if ($members.Count -ne 1) { throw "Expected one $($type.Identifier).$name" }
    $members[0]
}
function Select-Members($type, [string]$names) {
    foreach ($name in $names.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)) { (Find-Member $type $name).ToString() }
}
function Edge($path, $name, $body) {
    $m = Find-Member (Top $path) $name
    return "$($m.Modifiers) $($m.ReturnType) $($m.Identifier)$($m.ParameterList) { $body }"
}

$leafPath = "$economy/EtgMultiplayerCurrencyWorldView.cs"
$adapterPath = "$loot/EtgMultiplayerPickupState.cs"
$currencyPath = "$economy/EtgMultiplayerCurrency.cs"
$statePath = "$economy/EtgMultiplayerCurrencyState.cs"
$worldLoot = 'World/EtgMultiplayerWorldLoot.cs'
$claimsPath = "$economy/EtgMultiplayerCurrencyClaims.cs"
$attractPath = "$economy/EtgMultiplayerCoinAttract.cs"

$adapter = Top $adapterPath
$entries = 'ObserveWorldCoin CoinWirePickupId CoinPickupFromWire ContainsAnnouncedCoin RegisterHostWorldCoin HandleCoinSpawn FollowCoinWirePose HandleCoinRemove CreateCoinReplica DestroyCoinReplica CoinPickupEventName PersonalCoinPickupEventName TryPlayCoinAudio StartCoinFlight CoinCollectorPosition RetireCoinView TryExpireWorldCoin ResendGroundedCoinSpawns'
$adapterMembers = (Select-Members $adapter ("WorldCoinViewPort " + $entries)) -join [Environment]::NewLine
$adapterUnit = $cache[$adapterPath].Usings.ToFullString() + "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $adapterMembers } }"

$currency = Top $currencyPath
$state = Top $statePath EtgMultiplayerCurrencyState
$stateFields = 'worldCoins coinIdByObject announcedCoins rejectedCoinObjects pendingAnnounceSendQueue personalSpawnedCoinIds localCollectedMetaCoins pendingCoinExpirations coinFlights coinRegistration incomeLedger coinTerminals coinIncomeProgress nextCoinId nextPersonalCoinSeq localCoinSourceEventId lastCoinSoundAt coinSpawnResendIds coinSpawnResendAt coinSpawnsObserved coinObserveEntryLog metaReplicasMade coinTerminalStaleRejects coinSpawnResends pendingPersonalCoinCredits personalCoinsReturned coinClaimTerminalRejects'
$selectedState = (Select-Members $state $stateFields) -join [Environment]::NewLine
$stateUnit = $cache[$statePath].Usings.ToFullString() + "namespace EtgMultiplayer { internal sealed partial class EtgMultiplayerCurrencyState { $selectedState } }"

$claims = Top $claimsPath CurrencyClaimCoordinator
$claimMethods = (Select-Members $claims 'GrantPersonalCoinReturn FinishCoin PreparePersonalCredit') -join [Environment]::NewLine
$claimUnit = $cache[$claimsPath].Usings.ToFullString() + @"
namespace EtgMultiplayer {
    using Port = global::EtgMultiplayer.EtgMultiplayerPlugin.CurrencyClaimPort;
    using Peer = global::EtgMultiplayer.EtgMultiplayerPlugin.Peer;
    using PendingPersonalCoinCredit = global::EtgMultiplayer.EtgMultiplayerPlugin.PendingPersonalCoinCredit;
    using WorldCoin = global::EtgMultiplayer.EtgMultiplayerPlugin.WorldCoin;
    internal sealed class CurrencyClaimCoordinator {
        $claimMethods
        private void RecordAndSendClaimAnswer(Port port, CoinClaimResult result, PeerHandle claimant) { }
    }
}
"@
$claimWrapper = (Find-Member (Top $attractPath) 'GrantPersonalCoinReturn').ToString()
$pendingCredit = (Find-Member $currency 'PendingPersonalCoinCredit').ToString()

$pickups = Top "$loot/EtgMultiplayerPickups.cs"
$peer = Find-Member (Top 'Session/EtgMultiplayerModNetworkHeartbeat.cs') Peer
$respawnHooks = (Select-Members (Top $worldLoot) 'ClientDebrisRespawnPrefix ClientDebrisRespawnFinalizer') -join [Environment]::NewLine
$realOwner = @(
    Select-Members $currency 'WorldCoin CoinFlight AnnouncedCoin currencyState CoinSpawnPacketSize CoinRemovePacketSize CoinPhaseGrounded CoinPhaseExpired CoinAnnounceRetrySeconds CoinWirePoseDeadZone CoinWirePoseDeadZoneSq CoinAudioThrottleSeconds CoinSpawnResendSeconds CoinSpawnResendWindowSeconds CoinSpawnResendBudget'
    Select-Members (Top 'Session/EtgMultiplayerSessionAuthorityAccess.cs') 'sessionAuthority sessionStarted hosting hostFloorCounter mySlot myFloor'
    Select-Members $pickups 'pickupsLocalState spawningSharedPickup pendingLocalDrops netPickupsByObject'
    'private sealed class PickupsLocalState { ' + (Select-Members (Find-Member $pickups PickupsLocalState) 'spawn') + ' }'
    'internal sealed class Peer { ' + ((Select-Members $peer 'hasPos netPos handle assignedSlot lastRx participantId') -join ' ') + ' }'
    $pendingCredit
    'private readonly Dictionary<PeerHandle, Peer> peers = new Dictionary<PeerHandle, Peer>();'
    'private readonly CurrencyClaimCoordinator currencyClaims = new CurrencyClaimCoordinator();'
    'private CurrencyClaimCoordinator CurrencyClaims { get { return currencyClaims; } }'
    'internal struct CurrencyClaimPort {
        private readonly EtgMultiplayerPlugin owner;
        internal CurrencyClaimPort(EtgMultiplayerPlugin owner) { this.owner = owner; }
        internal EtgMultiplayerCurrencyState State { get { return owner.currencyState; } }
        internal Dictionary<PeerHandle, Peer> Peers { get { return owner.peers; } }
        internal void TryRolloverHostCoins() { }
        internal void StartCoinFlight(uint coinId, byte collectorSlot) { WorldCoinPresentation.StartCoinFlight(new WorldCoinViewPort(owner), coinId, collectorSlot); }
        internal void HostAnnounceCoinRemoval(uint coinId) { owner.announcedRemoval = coinId; }
        internal Guid IncomeBranch() { return Guid.Empty; }
        internal CurrencyPickup CoinPickupFromWire(ushort pickupId) { return PickupObjectDatabase.GetById(pickupId) as CurrencyPickup; }
        internal string PersonalCoinPickupEventName(uint coinId, uint revision, byte ownerSlot, int amount) { return WorldCoinPresentation.PersonalCoinPickupEventName(new WorldCoinViewPort(owner), coinId, revision, ownerSlot, amount); }
        internal static string CoinPickupEventName(int pickupId) { return WorldCoinPresentation.CoinPickupEventName(pickupId); }
        internal void TryPlayCoinAudio(string eventName, GameObject target) { }
        internal void SendRunPacket(byte[] packet, PeerHandle target) { }
        internal void LogBoth(string message) { owner.logs++; }
        internal const float CoinClaimRetrySeconds = 0.35f;
        internal const byte CoinPhaseCollected = 3;
        internal const float PeerTimeout = 10f;
        internal const byte ProtocolRevision = 19;
        internal const uint Magic = 0x4554474Du;
    }'
    $claimWrapper
    Select-Members (Top 'Session/EtgMultiplayerSession.cs') 'remotePlayers'
    Select-Members (Top 'Session/EtgMultiplayerSessionAuthorityAccess.cs') 'pickupWireMap recoveryReadiness'
    Select-Members (Top 'World/EtgMultiplayerNpcCoopFixes.cs') 'coinBaselineDeliveries'
    Select-Members (Top $worldLoot) 'personalWalletCoinDepth groundLootTracePath groundLootTraceLines IsLoadingLevelForCoins'
    Select-Members (Top 'Gameplay/Combat/EtgMultiplayerCombat.cs') 'IsFinite'
    $respawnHooks
    Edge $worldLoot 'SweepTrace' 'traces++;'
    Edge 'Diagnostics/EtgMultiplayerPerfSwitches.cs' 'LogBoth' 'logs++;'
    Edge "$loot/EtgMultiplayerPersonalLootDedup.cs" 'AcceptCoinPacket' 'return packet != null && accept;'
    Edge 'World/EtgMultiplayerNpcCoopFixes.cs' 'TryAdvanceHostCoinCut' 'cuts++; return false;'
    Edge 'World/EtgMultiplayerNpcPersonalRewards.cs' 'RecordHostRecentTeamMint' 'teamMints++;'
    Edge $currencyPath 'BuildCoinSpawn' 'lastSent = coin; lastSentPacket = MakeSpawnPacket(coin); return lastSentPacket;'
    Edge 'World/EtgMultiplayerWorld.cs' 'BroadcastWorldPacket' 'published++; if (onBroadcast != null) onBroadcast(packet); return true;'
    Edge 'World/EtgMultiplayerNpcPersonalRewards.cs' 'TryCompleteAdoptedCoinsForId' 'adopts++;'
    Edge 'World/EtgMultiplayerShopStealable.cs' 'RequestIncomeBaseline' 'requested = reason;'
    Edge $currencyPath 'HostAnnounceCoinRemoval' 'announcedRemoval = coinId;'
    Edge "$economy/EtgMultiplayerCoinAttract.cs" 'CoinAttractRoomAt' 'return roomA;'
) -join [Environment]::NewLine

$key = (Top 'Networking/EtgMultiplayerProtocol.cs' WireSessionKey).ToString()
$trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($file in @('Networking/CoinWire.cs', "$economy/EtgMultiplayerIncome.cs", "$economy/EtgMultiplayerCoinIncomeProgressCore.cs",
    "$economy/EtgMultiplayerMetaCoinRules.cs", "$economy/EtgMultiplayerPersonalCoinRules.cs", "$economy/EtgMultiplayerCoinRegistrationCore.cs",
    "$economy/EtgMultiplayerCoinAnnounceRingRules.cs", "$economy/EtgMultiplayerIncomeBaselineGateCore.cs",
    "$loot/EtgMultiplayerSharedPickupSpawnScopeCore.cs", 'Session/EtgMultiplayerSessionAuthorityCore.cs', $leafPath)) {
    $trees.Add((Tree (Read-Source $file) $file))
}
$trees.Add((Tree $stateUnit 'state.selected.cs'))
$trees.Add((Tree $adapterUnit 'adapters.selected.cs'))
$trees.Add((Tree $claimUnit 'claims.selected.cs'))
$trees.Add((Tree ("using System; namespace EtgMultiplayer { $key }") 'WireSessionKey.selected.cs'))
$trees.Add((Tree ("using System; using UnityEngine; using Dungeonator; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $realOwner } }") 'edges.selected.cs'))

$fixture = @'
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine {
    public class Object {
        internal bool dead;
        public static Action<GameObject> OnDestroy;
        static bool Missing(Object o) { return ReferenceEquals(o, null) || o.dead; }
        public static bool operator ==(Object a, Object b) { return ReferenceEquals(a, b) || (Missing(a) && Missing(b)); }
        public static bool operator !=(Object a, Object b) { return !(a == b); }
        public override bool Equals(object o) { return ReferenceEquals(this, o); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o) {
            GameObject g = (GameObject)o;
            if (OnDestroy != null) OnDestroy(g);
            g.destroys++; g.dead = true;
            if (!ReferenceEquals(g.pickup, null)) g.pickup.dead = true;
        }
    }
    public struct Vector2 {
        public float x, y;
        public Vector2(float x, float y) { this.x = x; this.y = y; }
        public float sqrMagnitude { get { return x * x + y * y; } }
        public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x - b.x, a.y - b.y); }
    }
    public struct Vector3 {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }
        public static Vector3 zero { get { return new Vector3(); } }
        public static implicit operator Vector2(Vector3 v) { return new Vector2(v.x, v.y); }
    }
    public struct Quaternion { public static Quaternion identity { get { return new Quaternion(); } } }
    public struct Color { public int value; public static Color white { get { return new Color { value = 1 }; } } }
    public class Transform { public Vector3 position; }
    public class Renderer { public bool enabled = true; }
    public class GameObject : Object {
        public CurrencyPickup pickup;
        public DebrisObject debris;
        public PickupMover mover;
        public int destroys;
        public T GetComponent<T>() where T : class {
            if (typeof(T) == typeof(CurrencyPickup)) return pickup as T;
            if (typeof(T) == typeof(DebrisObject)) return debris as T;
            return mover as T;
        }
    }
    public static class Mathf { public static int Clamp(int value, int min, int max) { return Math.Min(max, Math.Max(value, min)); } }
    public static class Time { public static float unscaledTime; }
}
namespace BepInEx {
    public static class FixtureComponentExtensions {
        public static DebrisT GetOrAddComponent<DebrisT>(this GameObject go) where DebrisT : class {
            if (go.debris == null) go.debris = new DebrisObject { go = go };
            return go.debris as DebrisT;
        }
    }
}
namespace Dungeonator { public class RoomHandler {} }
public class PickupMover { public bool enabled = true; }
public class tk2dBaseSprite { public Color color; }
public class SpeculativeRigidbody { public int resets; public void Reinitialize() { resets++; } }
public class EphemeralObject { public enum EphemeralPriority { Critical = 7 } }
public class DebrisObject {
    public static Action<GameObject> OnTrigger;
    public GameObject go;
    public bool Static, shouldUseSRBMotion, canRotate = true;
    public float angularVelocity = 3f, height;
    public EphemeralObject.EphemeralPriority Priority;
    public Vector3 speed;
    public T GetComponentInChildren<T>() where T : class { return go != null ? go.GetComponent<T>() : null; }
    public void Trigger(Vector3 velocity, float drop) {
        speed = velocity; height = drop;
        if (OnTrigger != null) OnTrigger(go);
    }
}
public class CurrencyPickup : UnityEngine.Object {
    static int nextId;
    public int id = ++nextId, PickupObjectId, currencyValue;
    public bool IsMetaCurrency, PreventPickup, RespawnsIfPitfall = true;
    public GameObject gameObject;
    public Transform transform = new Transform();
    public Renderer renderer = new Renderer();
    public tk2dBaseSprite sprite = new tk2dBaseSprite();
    public SpeculativeRigidbody specRigidbody = new SpeculativeRigidbody();
    public DebrisObject debris { get { return gameObject.debris; } }
    public CurrencyPickup() {
        gameObject = new GameObject { pickup = this, mover = new PickupMover() };
        gameObject.debris = new DebrisObject { go = gameObject };
    }
    public int GetInstanceID() { return id; }
    public T GetComponent<T>() where T : class { return gameObject.GetComponent<T>(); }
}
public class CarriedConsumables { public int Currency; }
public class PlayerController {
    public Transform transform = new Transform();
    public GameObject gameObject = new GameObject();
    public CarriedConsumables carriedConsumables = new CarriedConsumables();
    public Vector2 CenterPosition { get { return new Vector2(transform.position.x, transform.position.y); } }
}
public class GameManager {
    public static GameManager Instance;
    public static bool HasInstance { get { return Instance != null; } }
    public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer;
}
public static class BankBagItem { public static float cachedCoinLifespan = 6f; }
public static class PickupObjectDatabase {
    public static bool HasInstance = true;
    public static Dictionary<int, object> items = new Dictionary<int, object>();
    public static object GetById(int id) { object v; return items.TryGetValue(id, out v) ? v : null; }
}
public static class SpawnManager {
    public static int count;
    public static GameObject SpawnDebris(GameObject prefab, Vector3 pos, Quaternion rot) {
        count++;
        CurrencyPickup tpl = prefab.pickup;
        CurrencyPickup c = new CurrencyPickup { PickupObjectId = tpl.PickupObjectId, currencyValue = tpl.currencyValue, IsMetaCurrency = tpl.IsMetaCurrency };
        c.transform.position = pos;
        return c.gameObject;
    }
}
public static class AkSoundEngine { public static void PostEvent(string e, GameObject o) {} }

namespace EtgMultiplayer {
    public struct PeerHandle { public int id; public bool IsValid { get { return id != 0; } } }
    internal class CompatPickupWireMap {
        internal int ToWirePickupId(int id, bool gunOnly = false) { return items.Contains(id) ? id + 1000 : -1; }
        internal int FromWirePickupId(ushort wire, bool gunOnly = false) { int id = wire - 1000; return items.Contains(id) ? id : -1; }
        public HashSet<int> items = new HashSet<int> { 68, 70, 74, 500 };
    }
    public sealed class RecoveryReadiness {
        public bool GameplayAllowed = true;
        public string cancellation;
        public void CancelInstall(string why) { cancellation = why; }
    }
    public partial class EtgMultiplayerPlugin {
        private sealed class NetPickup {}
        private sealed class LocalDrop {}
        private sealed class CoinBaselineDelivery {}
        public static EtgMultiplayerPlugin Instance;
        static readonly Dungeonator.RoomHandler roomA = new Dungeonator.RoomHandler();
        bool IsClient, pendingStartSeen, accept = true;
        float followLoadTimer = -1f;
        object clientLoadingFloor;
        static int traces;
        int logs, cuts, teamMints, published, adopts;
        uint announcedRemoval;
        string requested;
        WorldCoin lastSent;
        byte[] lastSentPacket;
        Action<byte[]> onBroadcast;
        static int checks;

        static void Check(bool ok, string label) {
            checks++;
            if (!ok) throw new Exception("FAIL: " + label);
        }

        static CurrencyPickup MakeCoin(int pickupId, int value, float x, float y, bool meta = false) {
            CurrencyPickup c = new CurrencyPickup { PickupObjectId = pickupId, currencyValue = value, IsMetaCurrency = meta };
            c.transform.position = new Vector3(x, y, 0f);
            return c;
        }

        static byte[] MakeSpawnPacket(WorldCoin c) {
            byte[] p = new byte[CoinSpawnPacketSize];
            BitConverter.GetBytes(c.coinId).CopyTo(p, 6);
            BitConverter.GetBytes(c.pickupObjectId).CopyTo(p, 10);
            BitConverter.GetBytes((ushort)c.amount).CopyTo(p, 12);
            BitConverter.GetBytes(c.position.x).CopyTo(p, 14);
            BitConverter.GetBytes(c.position.y).CopyTo(p, 18);
            BitConverter.GetBytes(c.revision).CopyTo(p, 22);
            BitConverter.GetBytes(c.sourceEventId).CopyTo(p, 26);
            BitConverter.GetBytes(c.ordinal).CopyTo(p, 34);
            return p;
        }

        static EtgMultiplayerPlugin NewPeer(bool isClient, byte slot) {
            EtgMultiplayerPlugin p = new EtgMultiplayerPlugin();
            p.IsClient = isClient;
            if (isClient) {
                p.sessionAuthority.PrepareJoin();
                p.sessionAuthority.AssignSlot(slot);
                p.sessionAuthority.PublishSessionStart();
            } else {
                p.sessionAuthority.RestoreHost();
            }
            p.sessionAuthority.PublishHostFloor(7);
            p.sessionAuthority.PublishClientFloor(7);
            p.pickupWireMap = new CompatPickupWireMap();
            p.currencyState.incomeLedger.Reset(Guid.NewGuid());
            return p;
        }

        // Simulates native DebrisObject.MaybeRespawnIfImportant -> LootEngine.SpawnItem -> DebrisObject.Trigger -> Destroy(old).
        static CurrencyPickup SimulatePitfallRespawn(EtgMultiplayerPlugin activePlugin, CurrencyPickup fallingCoin,
            Vector3 safePos, bool throwInsideSpawn = false) {
            Instance = activePlugin;
            PersonalCoinRespawnGuard guard;
            bool runOriginal = ClientDebrisRespawnPrefix(fallingCoin.debris, out guard);
            Exception caught = null;
            CurrencyPickup replacement = null;
            try {
                if (runOriginal) {
                    // Matches native DebrisObject.MaybeRespawnIfImportant: if (!componentInChildren) return;
                    CurrencyPickup nativePickup = fallingCoin.debris.GetComponentInChildren<CurrencyPickup>();
                    if (nativePickup == null || !nativePickup.RespawnsIfPitfall) return null;
                    if (throwInsideSpawn) throw new InvalidOperationException("injected-spawn-error");
                    // Native LootEngine.SpawnItem instantiates a fresh prefab (with PickupMover.enabled == true!)
                    // and invokes DebrisObject.Trigger before returning.
                    CurrencyPickup template = (CurrencyPickup)PickupObjectDatabase.GetById(fallingCoin.PickupObjectId);
                    replacement = MakeCoin(template.PickupObjectId, template.currencyValue, safePos.x, safePos.y, template.IsMetaCurrency);
                    replacement.gameObject.mover.enabled = true;
                    // DebrisTriggerPostfix -> ObserveWorldCoin (first observation)
                    activePlugin.ObserveWorldCoin(replacement);
                    // WorldLootSpawnPostfix -> ObserveWorldCoin (second observation; must deduplicate)
                    activePlugin.ObserveWorldCoin(replacement);
                    // CoinStartPostfix -> ObserveWorldCoin (third observation; must deduplicate)
                    activePlugin.ObserveWorldCoin(replacement);
                }
            }
            catch (Exception ex) { caught = ex; throw; }
            finally { ClientDebrisRespawnFinalizer(caught, guard); }
            // The ground scan can observe the old entity while native FallIntoPit
            // is still between respawn and Destroy. It must remain retired here.
            activePlugin.ObserveWorldCoin(fallingCoin);
            // Native FallIntoPit always destroys the fallen debris after MaybeRespawnIfImportant.
            UnityEngine.Object.Destroy(fallingCoin.gameObject);
            return replacement;
        }

        // Uses the production host claim entry for personal coins. Team control
        // assertions below stop at registration so this fixture never settles a
        // wallet in test-only code.
        static void CollectOnHost(EtgMultiplayerPlugin host, CurrencyPickup touched, byte collectorSlot,
            int[] wallets, ref long teamLedger) {
            uint coinId;
            if (!host.currencyState.coinIdByObject.TryGetValue(touched.GetInstanceID(), out coinId)) return;
            WorldCoin coin;
            if (!host.currencyState.worldCoins.TryGetValue(coinId, out coin)) return;
            if (coin.personalOwnerSlot < 0) return;
            int before = GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency;
            host.GrantPersonalCoinReturn(coin, collectorSlot, 0u, default(PeerHandle));
            wallets[0] += GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency - before;
        }

        public static int RunAll() {
            checks = 0;
            PersonalCoinPitfallRespawnScope.Reset();
            PickupObjectDatabase.items[68] = MakeCoin(68, 1, 0f, 0f);
            PickupObjectDatabase.items[70] = MakeCoin(70, 5, 0f, 0f);
            PickupObjectDatabase.items[74] = MakeCoin(74, 50, 0f, 0f);
            PickupObjectDatabase.items[500] = MakeCoin(500, 1, 0f, 0f, true);
            GameManager.Instance = new GameManager { PrimaryPlayer = new PlayerController() };
            GameManager.Instance.PrimaryPlayer.carriedConsumables.Currency = 100;
            Time.unscaledTime = 10f;

            EtgMultiplayerPlugin host = NewPeer(false, 0);
            EtgMultiplayerPlugin client = NewPeer(true, 1);
            host.onBroadcast = delegate(byte[] pkt) { client.HandleCoinSpawn(pkt); };
            PeerHandle clientHandle = new PeerHandle { id = 1 };
            Guid clientParticipant = Guid.NewGuid();
            host.peers[clientHandle] = new Peer { assignedSlot = 1, lastRx = 0f,
                participantId = clientParticipant, handle = clientHandle };

            int[] wallets = new int[] { 100, 50 };
            long teamLedger = 0L;

            // --- POSITIVE 1 & 2: Host injured with Loot Bag, partial pitfall respawn, self pickup + teammate rescue ---
            // Host loses 20 -> spills 4 x 5g personal coins via SpawnCurrencyManual (personalWalletCoinDepth > 0).
            wallets[0] -= 20;
            personalWalletCoinDepth = 1;
            CurrencyPickup hCoin1 = MakeCoin(70, 5, 10f, 10f);
            CurrencyPickup hCoin2 = MakeCoin(70, 5, 11f, 10f);
            CurrencyPickup hCoin3 = MakeCoin(70, 5, 12f, 10f);
            CurrencyPickup hCoin4 = MakeCoin(70, 5, 13f, 10f);
            host.ObserveWorldCoin(hCoin1);
            host.ObserveWorldCoin(hCoin2);
            host.ObserveWorldCoin(hCoin3);
            host.ObserveWorldCoin(hCoin4);
            personalWalletCoinDepth = 0;

            Check(host.currencyState.worldCoins.Count == 4 && host.teamMints == 0,
                "4 host personal coins registered with 0 team mints");
            Check(client.currencyState.worldCoins.Count == 4,
                "client received replicas for all 4 host personal coins");

            // Advance 2.5s before hCoin2 and hCoin3 fall into a pit (hCoin1 and hCoin4 stay on floor).
            foreach (WorldCoin wc in host.currencyState.worldCoins.Values) wc.personalElapsed = 2.5f;
            uint id2 = host.currencyState.coinIdByObject[hCoin2.GetInstanceID()];
            uint id3 = host.currencyState.coinIdByObject[hCoin3.GetInstanceID()];
            ulong src2 = host.currencyState.worldCoins[id2].sourceEventId;
            uint ord2 = host.currencyState.worldCoins[id2].ordinal;
            uint rev2Before = host.currencyState.worldCoins[id2].revision;

            // Client's replica for id2 also falls into pit (blocked by ClientDebrisRespawnPrefix, destroyed by FallIntoPit).
            CurrencyPickup clientReplica2 = client.currencyState.worldCoins[id2].pickup;
            CurrencyPickup clientRogue = SimulatePitfallRespawn(client, clientReplica2, new Vector3(20f, 20f, 0f));
            Check(clientRogue == null && client.currencyState.announcedCoins.Count == 0,
                "negative control: client pitfall respawn is blocked and spawns no rogue coin");
            Check(client.currencyState.worldCoins[id2].pickup == null,
                "client replica destroyed after pitfall before host respawn arrives");

            // Now Host's hCoin2 and hCoin3 fall into pit and respawn at safe ground (20, 20) and (21, 20)!
            int worldCountBefore = host.currencyState.worldCoins.Count;
            int teamMintsBefore = host.teamMints;
            CurrencyPickup hCoin2Respawned = SimulatePitfallRespawn(host, hCoin2, new Vector3(20f, 20f, 0f));
            CurrencyPickup hCoin3Respawned = SimulatePitfallRespawn(host, hCoin3, new Vector3(21f, 20f, 0f));

            Check(hCoin2Respawned != null && hCoin2Respawned.GetInstanceID() != hCoin2.GetInstanceID(),
                "hCoin2 respawned as a brand-new Unity instance");
            Check(host.currencyState.worldCoins.Count == worldCountBefore && host.teamMints == teamMintsBefore,
                "pitfall respawn of personal coins creates NO extra WorldCoin and NO team mint");
            WorldCoin w2 = host.currencyState.worldCoins[id2];
            Check(w2.personalOwnerSlot == 0 && w2.sourceEventId == src2 && w2.ordinal == ord2 && w2.amount == 5,
                "respawned personal coin preserves ownerSlot, sourceEventId, ordinal, and amount");
            Check(ReferenceEquals(w2.pickup, hCoin2Respawned) && w2.instanceId == hCoin2Respawned.GetInstanceID(),
                "WorldCoin rebound in-place to respawned instance");
            Check(!w2.personalLocalNative && w2.personalMoverDisabled && !hCoin2Respawned.gameObject.mover.enabled,
                "respawned personal coin hands lifespan to TickCurrency and disables PickupMover");
            Check(Math.Abs(w2.personalElapsed - 2.5f) < 0.001f && w2.personalLifespan == 6f,
                "respawned personal coin preserves remaining lifespan");
            Check(w2.revision > rev2Before && w2.position.x == 20f && w2.position.y == 20f,
                "respawned personal coin bumps grounded pose revision and updates position");
            Check(!host.currencyState.coinIdByObject.ContainsKey(hCoin2.GetInstanceID())
                && host.currencyState.coinIdByObject[hCoin2Respawned.GetInstanceID()] == id2,
                "coinIdByObject migrated from old instance to respawned instance");
            // Client replica for id2 should have been cleanly recreated at (20, 20) via updated CoinSpawn!
            WorldCoin cw2 = client.currencyState.worldCoins[id2];
            Check(cw2.pickup != null && cw2.personalOwnerSlot == 0 && cw2.position.x == 20f && !cw2.cachedMover.enabled,
                "client recreated destroyed personal coin replica at respawned safe pose");
            Check(!client.currencyState.coinIdByObject.ContainsKey(clientReplica2.GetInstanceID())
                && client.currencyState.coinIdByObject[cw2.pickup.GetInstanceID()] == id2,
                "client replica replacement removes stale old instance mapping");
            int scanWorldCount = host.currencyState.worldCoins.Count;
            host.ObserveWorldCoin(hCoin2);
            host.ObserveWorldCoin(hCoin2Respawned);
            Check(host.currencyState.worldCoins.Count == scanWorldCount && host.teamMints == 0
                && host.currencyState.worldCoins[id2].personalOwnerSlot == 0,
                "ground scan skips retired fading instance and keeps live respawn personal");

            // Host picks back hCoin1 (floor) + hCoin2Respawned (pit-respawned); Client rescues hCoin3Respawned (pit-respawned); hCoin4 expires!
            CollectOnHost(host, hCoin1, 0, wallets, ref teamLedger);
            CollectOnHost(host, hCoin2Respawned, 0, wallets, ref teamLedger);
            CollectOnHost(host, hCoin3Respawned, 1, wallets, ref teamLedger);
            Check(wallets[0] == 95 && wallets[1] == 50 && teamLedger == 0L,
                "host self-pickup + client teammate-rescue of respawned personal coins credit ONLY host (+15 total, 0 client, 0 team)");

            // Negative control: duplicate pickup of already-collected hCoin2Respawned does nothing!
            CollectOnHost(host, hCoin2Respawned, 0, wallets, ref teamLedger);
            CollectOnHost(host, hCoin2Respawned, 1, wallets, ref teamLedger);
            Check(host.currencyState.personalCoinsReturned == 3
                && host.currencyState.coinTerminals.IsTerminal(id2) && teamLedger == 0L,
                "negative control: duplicate pickup of respawned personal coin mints 0");

            // Negative control: already-collected coin entering MaybeRespawnIfImportant is blocked
            // BOTH when still alive in the same frame (deferred Unity Destroy / mid-flight) AND after destroy!
            hCoin2Respawned.dead = false;
            hCoin2Respawned.gameObject.dead = false;
            PersonalCoinRespawnGuard lateGuard;
            Instance = host;
            bool allowSameFrame = ClientDebrisRespawnPrefix(hCoin2Respawned.debris, out lateGuard);
            ClientDebrisRespawnFinalizer(null, lateGuard);
            Check(!allowSameFrame && host.teamMints == 0,
                "negative control: same-frame retired coin is explicitly blocked by ClientDebrisRespawnPrefix");
            hCoin2Respawned.dead = true;
            hCoin2Respawned.gameObject.dead = true;
            CurrencyPickup duplicateAfterCollect = SimulatePitfallRespawn(host, hCoin2Respawned, new Vector3(25f, 25f, 0f));
            Check(duplicateAfterCollect == null && host.teamMints == 0,
                "negative control: already-collected coin cannot respawn on late pitfall");

            // Negative control: expired personal coin (hCoin4 past 6.0s lifespan) entering MaybeRespawnIfImportant is blocked & expired!
            uint id4 = host.currencyState.coinIdByObject[hCoin4.GetInstanceID()];
            host.currencyState.worldCoins[id4].personalElapsed = 6.1f;
            CurrencyPickup expiredRespawn = SimulatePitfallRespawn(host, hCoin4, new Vector3(26f, 26f, 0f));
            Check(expiredRespawn == null && host.currencyState.coinTerminals.IsTerminal(id4) && host.teamMints == 0,
                "negative control: expired personal coin is blocked from respawning and marked expired");
            Check(wallets[0] == 95 && wallets[1] == 50 && teamLedger == 0L,
                "expired personal coin mints 0");

            CurrencyPickup claimExpiredCoin = MakeCoin(70, 5, 28f, 26f);
            host.RegisterHostWorldCoin(claimExpiredCoin, new Vector2(28f, 26f), 0);
            uint claimExpiredId = host.currencyState.coinIdByObject[claimExpiredCoin.GetInstanceID()];
            host.currencyState.worldCoins[claimExpiredId].personalElapsed = 6.1f;
            int returnedBeforeExpiryClaim = (int)host.currencyState.personalCoinsReturned;
            CollectOnHost(host, claimExpiredCoin, 0, wallets, ref teamLedger);
            Check(host.currencyState.coinTerminals.IsTerminal(claimExpiredId)
                && !host.currencyState.worldCoins.ContainsKey(claimExpiredId)
                && host.currencyState.personalCoinsReturned == returnedBeforeExpiryClaim
                && wallets[0] == 95,
                "production personal claim expires an overdue coin before periodic cleanup");

            // --- POSITIVE 3: Client injured with Loot Bag -> host-adopted personal coin (ownerSlot=1) falls into pit & respawns ---
            wallets[1] -= 5;
            CurrencyPickup clientOwnedOnHost = MakeCoin(70, 5, 30f, 30f);
            host.RegisterHostWorldCoin(clientOwnedOnHost, new Vector2(30f, 30f), 1);
            uint clientCoinId = host.currencyState.coinIdByObject[clientOwnedOnHost.GetInstanceID()];
            host.currencyState.worldCoins[clientCoinId].announcedBy = clientParticipant;
            host.currencyState.worldCoins[clientCoinId].personalElapsed = 1.5f;
            CurrencyPickup clientCoinRespawned = SimulatePitfallRespawn(host, clientOwnedOnHost, new Vector3(32f, 30f, 0f));
            Check(clientCoinRespawned != null
                && host.currencyState.worldCoins[clientCoinId].personalOwnerSlot == 1
                && host.teamMints == 0,
                "client-owned personal coin preserves personalOwnerSlot=1 across host pitfall respawn");
            // Host (teammate) picks up client's respawned personal coin -> credits ONLY client (slot 1)!
            CollectOnHost(host, clientCoinRespawned, 0, wallets, ref teamLedger);
            Check(wallets[0] == 95 && wallets[1] == 45 && teamLedger == 0L
                && host.currencyState.pendingPersonalCoinCredits.ContainsKey(clientCoinId)
                && host.currencyState.personalCoinsReturned == 4,
                "teammate rescuing client's respawned personal coin enters production slot-1 credit delivery (0 host, 0 team)");

            // --- POSITIVE 4: Repeated pitfall respawn + exception safety in Finalizer ---
            CurrencyPickup twiceCoin = MakeCoin(70, 5, 40f, 40f);
            host.RegisterHostWorldCoin(twiceCoin, new Vector2(40f, 40f), 0);
            uint twiceId = host.currencyState.coinIdByObject[twiceCoin.GetInstanceID()];
            host.currencyState.worldCoins[twiceId].personalElapsed = 2.0f;
            CurrencyPickup twice1 = SimulatePitfallRespawn(host, twiceCoin, new Vector3(41f, 40f, 0f));
            host.currencyState.worldCoins[twiceId].personalElapsed = 4.5f;
            CurrencyPickup twice2 = SimulatePitfallRespawn(host, twice1, new Vector3(42f, 40f, 0f));
            Check(twice2 != null && Math.Abs(host.currencyState.worldCoins[twiceId].personalElapsed - 4.5f) < 0.001f
                && host.currencyState.worldCoins[twiceId].personalOwnerSlot == 0,
                "repeated pitfall respawn preserves owner and cumulative elapsed lifespan");
            bool threw = false;
            try { SimulatePitfallRespawn(host, twice2, new Vector3(43f, 40f, 0f), true); }
            catch (InvalidOperationException) { threw = true; }
            Check(threw && !PersonalCoinPitfallRespawnScope.HasPending,
                "finalizer cleanly leaves respawn scope when SpawnItem throws");

            // --- NEGATIVE CONTROL 1: Normal shared team coins & legal Loot Bag 2x drops unchanged! ---
            // Simulate normal combat drop doubled by Loot Bag (2 x 5g = 10g shared reward).
            CurrencyPickup normalA = MakeCoin(70, 5, 50f, 50f);
            CurrencyPickup normalB = MakeCoin(70, 5, 51f, 50f);
            host.ObserveWorldCoin(normalA);
            host.ObserveWorldCoin(normalB);
            Check(host.teamMints == 2, "normal coins register as team mints");
            // Even if one normal coin falls into a pit before pickup, it still respawns as a normal shared coin!
            CurrencyPickup normalBRespawned = SimulatePitfallRespawn(host, normalB, new Vector3(52f, 50f, 0f));
            Check(normalBRespawned != null, "live normal team coin still respawns on pitfall");
            uint normBNewId = host.currencyState.coinIdByObject[normalBRespawned.GetInstanceID()];
            Check(host.currencyState.worldCoins[normBNewId].personalOwnerSlot == -1,
                "respawned normal team coin stays shared team coin");
            Check(host.teamMints == 3 && host.currencyState.worldCoins.ContainsKey(host.currencyState.coinIdByObject[normalA.GetInstanceID()])
                && host.currencyState.worldCoins[normBNewId].personalOwnerSlot == -1
                && wallets[0] == 95 && wallets[1] == 45 && teamLedger == 0L,
                "negative control: normal shared coins and legal 2x reward remain shared without test-only settlement");

            Console.WriteLine("PASS test_personal_coin_pitfall_respawn checks=" + checks + "/" + checks);
            return checks;
        }
    }
}
'@

$trees.Add((Tree $fixture 'personal_coin_pitfall_fixture.cs'))
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($p in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($p) -match '^(System(\..+)?|netstandard|mscorlib)\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)
        }
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('PersonalCoinPitfall_' + [guid]::NewGuid().ToString('N')), $trees.ToArray(), $refs, $options)
$image = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($image)
    if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
    $assembly = [Reflection.Assembly]::Load($image.ToArray())
    $n = $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin', $true).GetMethod('RunAll').Invoke($null, $null)
    if ($n -lt 20) { throw "Unexpected check count: $n" }
} finally {
    $image.Dispose()
}
