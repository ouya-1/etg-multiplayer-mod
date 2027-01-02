# PowerShell 7: compile in memory, no EtG assemblies, network, compiler outputs or launch.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Run this offline test with pwsh 7 or later.' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot '../../support/t3/Session/HighLockSources.ps1') (Join-Path $root 'src')
function Extract([string]$text, [string]$pattern) {
    $found = [regex]::Matches($text, '(?ms)' + $pattern)
    if ($found.Count -ne 1) { throw "Expected one match for $pattern, got $($found.Count)" }
    $found[0].Value
}
function Member([string]$text, [string]$name) {
    Extract $text ("^        (?:private|public|partial) [^\r\n(]*\b$name\b[^;{]*\r?\n        \{.*?^        \}")
}
$environment = Source Environment
$world = Source 'WorldLoot'
$rainbow = Source 'RainbowLoot'
if ((Member $world 'BossPedestalContentsPostfix') -notmatch 'plugin\.TryRememberPersonalLootTemplate\(template\);') {
    throw 'Pedestal eviction wiring changed'
}
$npc = Source 'NpcPersonalRewards'
$dedup = Source 'PersonalLootDedup'
$rules = Source 'PersonalLootDedupRules'
$counters = Source 'PersonalLootTemplateCountersCore'
$pickupIdentity = Source 'PickupGrantAndIdentityCore'
$open = Member $environment 'ChestOpenPrefix'
$remember = Extract $open 'int pieceId = FixedRatChestPiece\(__instance\);.*?plugin\.pendingRatChests\[__instance\] = pieceId;'
if ($open -match '__instance\.contents\s*=' -or
    $environment -notmatch 'PrepareRatChestBeforeClientOpen\(chest\);\s*action = new RemoteChestAcquisition\s*\{[^}]+\};\s*remoteChestAcquisitions\.Add\(chest, action\);\s*chest\.Open\(opener\);' -or
    $environment -notmatch 'transpiler: new HarmonyMethod\(hooks, "RatChestInteractTranspiler"\)' -or
    (Member $npc 'InstallNpcPersonalRewardHooks') -cnotmatch 'harmony\.Patch\(AccessTools\.Method\(typeof\(Chest\), "SpewContentsOntoGround", new Type\[\] \{ typeof\(List<Transform>\) \}\),\s*ilmanipulator: new HarmonyMethod\(hooks, "NpcPersonalChestSpewILManipulator"\)\);' -or
    (Member $npc 'NpcPersonalChestSpewILManipulator') -cnotmatch 'wrapper = il\.Import\(typeof\(EtgMultiplayerPlugin\)\.GetMethod\("NpcPersonalChestSpewLoot",\s*new Type\[\] \{ typeof\(List<GameObject>\), typeof\(Vector3\), typeof\(Chest\) \}\)\);\s*il\.IL\.InsertBefore\(site, il\.IL\.Create\(Mono\.Cecil\.Cil\.OpCodes\.Ldarg_0\)\);\s*site\.Operand = wrapper;' -or
    $world -notmatch 'pendingRatChests\.Clear\(\);' -or $world -notmatch 'chestDrops\.Clear\(\);') {
    throw 'Rat chest authority or lifecycle wiring changed'
}
$members = @(
    Get-T3Members Pickups 'NetPickup SharedKeyChimeClaim PickupOutcome LocalDrop PendingDrop PickupsLocalState pickupsLocalState
        spawningSharedPickup netPickupsByObject netPickupsById pendingLocalDrops pendingDrops retiredPickupObjects
        RegisterOwnedHostPickup CreateOwnedSharedPickup TrackPickup FilterEquipmentPickup CommitHostPickup UnregisterPickup
        pickupOutcomes pickupOutcomeCapacityGate RecordHostPickupOutcome BroadcastPickupOutcome
        MsgPickupSpawn MsgPickupRemove PickupHeaderSize PickupSpawnLength PickupWireBytes BuildPickupMessage IsCompletePickupStatePacket
        TickSharedPickups pickupSnapshotTimer scratchPickupSnapshot pickupOutcomeCursor PickupRetryInterval PickupOutcomeSweepPerTick
        DeferredPickupOutcomesPerFrame pendingPickupSpawns'
    Get-T3Members PickupState 'PickupState MaxPickupStateBytes PickupStateMinimum PickupStateEncodedSize TryMetronomeGun TryMetronomeLayout EncodePickupStateCore'
    Get-T3Members CoinAttract PublishPickupDefinition
    foreach ($name in 'RatChestInteractTranspiler','ShouldReplaceWholeRatChest','FixedRatChestPiece',
        'PrepareRatChestBeforeClientOpen','SelectRatChestDuplicateTable') { Member $environment $name }
    (Member $npc 'NpcPersonalChestSpewLoot').Replace('public static', 'private static')
    Member $dedup 'CollectLocalPlayerOwnedIds'
    Member $dedup 'CollectPersonalSlotOwnedIds'
    Extract $world '        private const int PersonalLootTemplateCapacity = 256;'
    foreach ($name in 'PersonalLootTemplate','ChestFinishedGunQualityOverride','TrackPersonalChestDrop','RatChestRewardForOwner',
        'RegisterPersonalWorldLoot','HasPendingRatReward','TryRememberPersonalLootTemplate',
        'IsPendingPersonalLoot','MaterializePersonalLoot','BackfillPersonalLootForLateJoins',
        'RollPersonalRewardState','ResolvePersonalRewardState') { Member $world $name }
    Get-T3Members WorldLoot 'pendingRatChests previewedChests chestDrops'
    Get-T3Members WorldLoot 'RollRewardPickupId RolledForAnySlot'
    Get-T3Members PersonalLootDedup 'ReleasePersonalLootSlot'
    Get-T3Members ChestPreview 'EnvironmentChestPreview OrbitalPreviewTarget CompanionPreviewTarget ClientChestPreview clientChestPreview
        UsesPersonalChestLoot ChestPreviewPrefix HandleChestPreviewRequest PreviewChestItem HandleChestPreviewAck'
    Get-T3Members Environment 'EnvironmentChest EnvironmentPacketSize MsgEnvironmentState MsgEnvironmentAck
        EnvironmentAckApplied EnvironmentAckUnknown ClientEnvironmentRequest EnvironmentRequestRetryInterval EnvironmentDamaged EnvironmentMajor'
    Get-T3Members EnvironmentRequests 'BuildEnvironmentRequestPacket RegisterEnvironmentRequest'
    'static class ProjectileWire {'
    Get-T3Members ProjectileWire 'FloatBits WriteUInt16 WriteUInt32 WriteSingle' ProjectileWire
    '} void ReceivePreview(byte[] packet,Peer connection) {'
    Get-T3Statements (Get-T3Member EnvironmentRequests HandleEnvironmentRequest) 'if:packet[25] == EnvironmentChestPreview'
    'throw new Exception("preview request not routed"); } void ReceivePreviewAck(byte[] packet) { uint txn=BitConverter.ToUInt32(packet,8);'
    Get-T3Statements (Get-T3Member EnvironmentRequests HandleEnvironmentAck) 'if:packet[25] == EnvironmentChestPreview'
    'throw new Exception("preview response not routed"); }'
) -join [Environment]::NewLine
$sharing = Get-T3Member CoinAttract SharingPort
$adapter = foreach ($name in 'Host','Owner','Pedestal','Definition') { (Get-T3Node $sharing $name SharingPort).ToString() }

$members = $members.Replace('.environmentState.replayingEnvironment','.replayingEnvironment')
$remember = $remember.Replace('.environmentState.replayingEnvironment','.replayingEnvironment')
$code = @"
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using Port = EtgMultiplayer.EtgMultiplayerPlugin.CurrencyClaimPort;
$rules
$([IO.File]::ReadAllText((Source-File 'PickupWire.cs')))
$(Source SharedPickupSpawnScopeCore)
$(Source PickupOutcomeCapacityGateCore)
$($counters.Substring($counters.IndexOf('namespace EtgMultiplayer')))
$($pickupIdentity.Substring($pickupIdentity.IndexOf('namespace EtgMultiplayer')))
namespace UnityEngine {
    static class Random { public static float value = 0.25f; public struct State { public int draws; } public static State state; }
    static class Object { public static T Instantiate<T>(T source, object position, object rotation) { return source; } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$members
        partial void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned);
        static class AccessTools {
            public static FieldInfo Field(Type type, string name) { return type.GetField(name); }
            public static MethodInfo Method(Type t, string name, Type[] args = null) {
                return t.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                    BindingFlags.Instance, null, args ?? new Type[]{typeof(PlayerController),typeof(int),typeof(Chest)}, null);
            }
        }
        class CodeInstruction {
            public OpCode opcode; public object operand;
            public CodeInstruction(OpCode op) { opcode = op; }
            public bool Calls(MethodInfo m) { return object.Equals(m, operand); }
            public CodeInstruction MoveLabelsFrom(CodeInstruction i) { return this; }
            public CodeInstruction MoveBlocksFrom(CodeInstruction i) { return this; }
        }
        class Vector3 {} internal class Vector2 {
            public Vector2() {}
            public Vector2(float x, float y) { this.x=x; this.y=y; }
            public static Vector2 operator -(Vector2 a, Vector2 b) { return new Vector2(a.x-b.x,a.y-b.y); }
            public float sqrMagnitude { get { return x*x+y*y; } }
            public static Vector2 zero = new Vector2(); public float x,y;
            public RoomHandler GetAbsoluteRoom() { return null; }
        }
        internal class RoomHandler {} class Renderer {}
        class Quaternion { public static object identity = new object(); }
        class Time { public static float unscaledTime=1; }
        class RewardPedestal {}
        partial class GenericLootTable { public int id; }
        class LootData {
            public GenericLootTable lootTable; public int rolls; public bool throwOnRoll;
            public float D_Chance, C_Chance, B_Chance, A_Chance, S_Chance;
            public GameObject GetItemForPlayer(PlayerController p, GenericLootTable table,
                List<GameObject> exclude, int shift, bool noGuns, int? quality, Random generator) {
                rolls++;
                if (throwOnRoll) throw new InvalidOperationException("injected roll exception");
                if (table.id==0) return null;
                return new GameObject { pickup = PickupObjectDatabase.GetById(table.id) };
            }
        }
        class RewardManager {
            public GenericLootTable GunsLootTable = new GenericLootTable { id=801 };
            public GenericLootTable ItemsLootTable = new GenericLootTable { id=802 };
        }
        class ChestData { public int BossMasteryTokenItemId; public object data; }
        class GameManager {
            public static GameManager Instance; public static bool HasInstance = true;
            public RewardManager RewardManager = new RewardManager(); public ChestData Dungeon;
            public PlayerController PrimaryPlayer = new PlayerController(); public PlayerController[] AllPlayers;
        }
        partial class Chest {
            public enum SpecialChestIdentifier { NORMAL, RAT }
            public enum GeneralChestType { ITEM, WEAPON }
            public SpecialChestIdentifier ChestIdentifier; public GeneralChestType ChestType;
            public List<int> forceContentIds = new List<int>(); public bool IsRainbowChest, IsGlitched, IsBroken;
            public LootData lootTable = new LootData();
        }
        class Transform { public Vector2 position = new Vector2(); }
        partial class PickupObject {
            public int PickupObjectId; public Transform transform = new Transform();
            public bool IsBeingSold, IgnoredByRat, ClearIgnoredByRatFlagOnPickup;
            public T GetComponentInParent<T>() where T:class { return null; }
            public GameObject gameObject { get { return new GameObject { pickup=this }; } }
            public int GetInstanceID() { return GetHashCode(); }
        }
        class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
        class Gun : PickupObject {
            public DebrisObject DropGun(float force) { return Instance.NativeCreate(this,"DropGun"); }
        }
        class PassiveItem : PickupObject {} class PlayerItem : PickupObject {}
        class GunInventory { public List<Gun> AllGuns = new List<Gun>(); }
        class Health { public bool HasCrest, IsDead; }
        partial class PlayerController {
            public GunInventory inventory = new GunInventory(); public Health healthHaver = new Health(); public bool IsGhost;
            public List<PassiveItem> passiveItems = new List<PassiveItem>();
            public List<PlayerItem> activeItems = new List<PlayerItem>();
            public bool HasPickupID(int id) {
                var ids = new HashSet<int>(); CollectLocalPlayerOwnedIds(this, ids); return ids.Contains(id);
            }
        }
        class PlayerVitals { public string equipText; }
        class GlobalItemIds { public const int CathedralCrest=901, Spice=902, UnfinishedGun=903, FinishedGun=904; }
        class GameObject {
            public PickupObject pickup;
            public T GetComponent<T>() where T:class { return pickup as T; }
            public void SetActive(bool active) {}
        }
        class DebrisObject {
            public bool PreventAbsorption, PreventFallingInPits, ForceUpdateIfDisabled, enabled;
            public PickupObject pickup;
            public bool Static=true; public Action OnGrounded; public GameObject gameObject = new GameObject();
            public T GetComponentInChildren<T>() where T:class { return pickup as T; }
        }
        static class LootEngine {
            public static DebrisObject SpawnItem(GameObject item, Vector2 position, Vector2 direction,
                float force, bool invalidUntilGrounded, bool doDefaultItemPoof, bool disableHeightBoost) {
                return Instance.NativeCreate(item.pickup,"SpawnItem");
            }
            public static List<DebrisObject> SpewLoot(List<GameObject> items, Vector3 position) {
                return items.ConvertAll(i => new DebrisObject { pickup=i.pickup });
            }
        }
        bool SharedKeysActive = true;
        void ClaimNpcPersonalKey(KeyBulletPickup key,NpcPersonalRewardSource source) { throw new Exception("unexpected personal key"); }
        class NpcPersonalRewardSource { public PlayerController player; public Guid owner; }
        static PlayerController npcPersonalSpawnPlayer;
        static NpcPersonalRewardSource NpcPersonalSource(Chest c) { return null; }
        static void TrackNpcWinchesterChestLoot(Chest c, int n, List<DebrisObject> d) {}
        class RainbowLootGroup {
            public RainbowLootGroup(Guid selected) { selectedOwners.Add(selected); }
            $(Extract $rainbow '^        private readonly HashSet<Guid> selectedOwners = [^;]+;')
            $(Extract $rainbow '^        internal bool HasSelected\(Guid owner\).*?^        \}')
        }
        class PickupObjectDatabase {
            public static bool HasInstance=true;
            public static PickupObject GetById(int id) {
                if (id==801 || id==804) return new Gun { PickupObjectId=id };
                if (id==805 || id==806) return new PlayerItem { PickupObjectId=id };
                return new PickupObject { PickupObjectId=id };
            }
        }
        static byte EquipmentKind(PickupObject p) { return (byte)(p is Gun ? 1 : p is PlayerItem ? 3 : 2); }
        static PickupState CapturePickupState(PickupObject p) {
            return new PickupState { pickupId=p.PickupObjectId, kind=EquipmentKind(p) };
        }
        const int MaxPeers=3;
        static EtgMultiplayerPlugin Instance;
        bool sessionStarted=true, IsClient, replayingEnvironment, failHostOnce, hostRetired;
        readonly PersonalLootTemplateCountersCore personalLootCounters = new PersonalLootTemplateCountersCore();
        readonly PickupGrantAndIdentityCore pickupGrantAndIdentity = new PickupGrantAndIdentityCore();
        long personalLootTemplateDrops { get { return personalLootCounters.TemplateDrops; } }
        int hostFloorCounter;
        int personalBossLootCreated, personalWorldLootCreated, personalLootBackfilled;
        Dictionary<int, PlayerVitals> playerVitals = new Dictionary<int, PlayerVitals>();
        Dictionary<int, HashSet<int>> personalSlotSeenPickups = new Dictionary<int, HashSet<int>>();
        Dictionary<string, Dictionary<int,int>> personalRewardRolls = new Dictionary<string, Dictionary<int,int>>();
        List<PersonalLootTemplate> personalLootTemplates = new List<PersonalLootTemplate>();
        bool IsOwnedOrNonGroundPickup(PickupObject p) { return false; }
        Guid participantId { get { return ParticipantForSlot(0); } }
        void LogPickupStateBlockThrottled(PickupObject pickup) {}
        bool IsOrdinarySharedKey(PickupObject item) { return item.PickupObjectId == 67 || item.PickupObjectId == 147; }
        string throwOnCreate;
        void ApplyPickupState(PickupObject item, PickupState state, bool remote) {}
        DebrisObject NativeCreate(PickupObject pickup, string method) {
            if (failHostOnce) { failHostOnce=false; return null; }
            if (throwOnCreate==method) {
                throwOnCreate=null;
                var template=personalLootTemplates[0];
                Check(spawningSharedPickup && IsPendingPersonalLoot(template.original),method+" exposed original during creation");
                RegisterPersonalWorldLoot(template.original,template.state,false);
                MaterializePersonalLoot(template,0);
                Check(personalLootTemplates.Count==1 && netPickupsById.Count==0,method+" duplicated on re-entry");
                throw new InvalidOperationException("injected "+method);
            }
            return new DebrisObject { pickup=pickup };
        }
        bool capacity=true;
        bool HasHostPickupCapacity(bool replacing=false) { return capacity; }
        bool TryPersonalPedestalPosition(PersonalLootTemplate t, out Vector2 position) { position=null; return false; }
        NetPickup CreatePedestalPickup(int id, PickupState s, Vector2 v, Guid owner, byte k, RewardPedestal p) { throw new Exception(); }
        void LogBoth(string text) {} string ParticipantSlots() { return ""; }
        void DestroyGroundPickup(PickupObject item, string why, DebrisObject debris=null) { hostRetired=true; }
        int lastSlot;
        Guid ParticipantForSlot(int slot) { return slot>lastSlot ? Guid.Empty : new Guid(slot+1,0,0,new byte[8]); }
        NetPickup Entry(int slot) { return netPickupsById.Values.Single(entry=>entry.owner==ParticipantForSlot(slot)); }
        int Drop(int slot) { return Entry(slot).pickup.PickupObjectId; }

        class MetronomeItem : PickupObject {
            public void MidGameSerialize(List<object> values) {}
            public void MidGameDeserialize(List<object> values) {}
        }
        class CompatPickupWireMap {
            $(Get-T3Members CompatWireMap 'FirstExternal GroundExternalIdFlag GroundExternalGunLinkFlag CatalogStamp toWire fromWire localGuns ToWirePickupId FromWirePickupId' CompatPickupWireMap)
            public CompatPickupWireMap() {
                foreach (int id in new[]{626,662,663,667,700,801,802,803,804,805,806,807}) {
                    int wire = id == 807 ? 912 : id;
                    toWire.Add(id,wire); fromWire.Add(wire,id);
                }
            }
        }
        CompatPickupWireMap pickupWireMap = new CompatPickupWireMap();
        static bool IsFinite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        const byte ProtocolRevision=255;
        const uint Magic=0x4D475445;
        const float PeerTimeout=10;
        internal class Peer { public Guid participantId; public int assignedSlot,handle; public float lastRx;
            public uint originBinding=42; public bool hasPos; public Vector2 netPos=Vector2.zero; }
        Dictionary<int,Peer> peers = new Dictionary<int,Peer>(), remotePlayers = new Dictionary<int,Peer>(), participants = new Dictionary<int,Peer>();
        void JoinThrough(int slot) {
            while (lastSlot<slot) {
                int seat=++lastSlot;
                peers.Add(seat, new Peer { assignedSlot=seat, participantId=ParticipantForSlot(seat), handle=100+seat });
                remotePlayers.Add(seat, new Peer { assignedSlot=seat, participantId=ParticipantForSlot(seat), handle=100+seat, hasPos=true });
            }
        }
        internal struct CurrencyClaimPort {
            readonly EtgMultiplayerPlugin owner;
            internal CurrencyClaimPort(EtgMultiplayerPlugin plugin) { owner=plugin; }
            internal const float PeerTimeout=EtgMultiplayerPlugin.PeerTimeout;
            internal Dictionary<int,Peer> Peers { get { return owner.peers; } }
            internal void SendWorldPacket(byte[] packet, int target) { owner.outbound.Add(Tuple.Create(target,packet)); }
        }
        interface PickupPort<T> {
            CurrencyClaimPort Host { get; }
            Guid Owner(T entry);
            byte Pedestal(T entry);
            byte[] Definition(T entry);
        }
        struct SharingPort : PickupPort<NetPickup> {
            readonly EtgMultiplayerPlugin p;
            internal SharingPort(EtgMultiplayerPlugin plugin) { p=plugin; }
            $($adapter -join [Environment]::NewLine)
        }
        class CurrencyClaimCoordinator {
            $(Get-T3Members CurrencyClaims PublishPickupDefinition CurrencyClaimCoordinator)
        }
        readonly CurrencyClaimCoordinator CurrencyClaims = new CurrencyClaimCoordinator();
        readonly List<Tuple<int,byte[]>> outbound = new List<Tuple<int,byte[]>>();
        void CheckSpawn(int slot, int expectedId) {
            var entry=Entry(slot);
            Check(entry.netId>0 && netPickupsById[entry.netId]==entry && netPickupsByObject[entry.pickup.GetInstanceID()]==entry
                && entry.state.pickupId==expectedId && entry.pickupObjectId==expectedId && Drop(slot)==expectedId,"tracked pickup slot "+slot);
            byte[] packet=outbound.Single(send=>send.Item1==100+slot).Item2;
            var owner=new byte[16]; Array.Copy(packet,24,owner,0,16);
            Check(IsCompletePickupStatePacket(packet) && packet[4]==PickupWire.Spawn && packet[22]==0 && packet[23]==0
                && BitConverter.ToInt32(packet,8)==entry.netId && new Guid(owner)==entry.owner
                && BitConverter.ToUInt16(packet,PickupWire.HeaderSize)==pickupWireMap.ToWirePickupId(expectedId)
                && packet[PickupWire.HeaderSize+2]==EquipmentKind(entry.pickup),"wrong outbound pickup slot "+slot);
        }

        bool hosting=true, verboseLogs, ClientRecoveryBlocked, CheckpointLocalBlocked, localDowned, settlementPending, settlementFinalized;
        byte mySlot;
        int myFloor, directPrefabGrantDepth;
        class EmptyBottleItem : PickupObject {}
        class CurrencyPickup : PickupObject {}
        class KeyBulletPickup : PickupObject { public bool IsRatKey; }
        static FieldInfo KeyPickedUpField;
        static class sharedKeyTransactionIds { public static long Allocate() { throw new Exception(); } }
        static class sharedKeysLocalState {
            public static class sharedKeyBottleBook {
                public static bool Drop(long source,long tx,Guid owner,long next) { throw new Exception(); }
                public static void Award(long source,Guid owner) { throw new Exception(); }
            }
            public static HashSet<EmptyBottleItem> sharedKeyBottles=new HashSet<EmptyBottleItem>();
        }
        void MarkFloorLootSummaryDirty() {}
        bool ShouldAllowHostRatTheft(NetPickup entry) { return false; }
        void AlignSharedPickup(NetPickup entry) {}
        void DetachPickupInteraction(PickupObject pickup) {}
        bool IsOpenedSecretRoom(RoomHandler room) { return false; }
        bool IsSecretRoom(RoomHandler room) { throw new Exception(); }
        void RecordClientSecretRoomSpawn(Vector2 position,int id) { throw new Exception(); }
        void CleanupClientSecretRoomPrePlacedDuplicates(Vector2 position,int id,PickupObject pickup) { throw new Exception(); }
        void TickNpcRewardDelivery() {}
        void TickPedestalViews() {}
        bool CanCreateEnemyDummies() { return true; }
        void FinishReplacedDrop(int instance, LocalDrop drop) { throw new Exception(); }
        void DrainDeferredPickupOutcomes(int limit) { throw new Exception(); }
        void TickPendingDropRetracts() { throw new Exception(); }
        void TickPendingDrops() { throw new Exception(); }
        void RetryOwnerRoomClearDrops() { throw new Exception(); }
        void DrainPendingPickupSpawns() { throw new Exception(); }
        void SendPickupShare(NetPickup entry) { throw new Exception(); }
        void SendPickupClaim(NetPickup entry) { throw new Exception(); }
        void RememberSharedKeyChimeClaim(NetPickup entry,PlayerController player) { throw new Exception(); }
        void ResetCoinPickupLatch(CurrencyPickup pickup) { throw new Exception(); }
        NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
        bool CanUseLocalNpc(PlayerController player) { throw new Exception(); }
        void NpcRewardPickupGate(PickupObject pickup,ref bool blocked) {}
        void FilterAuthorizedNpcPickup(PickupObject pickup,PlayerController player,ref bool handled) {}
        void ReclaimUnsentDrop(int operation, PendingDrop drop,PlayerController player) { throw new Exception(); }
        bool CanCollectWorldConsumable(PickupObject pickup,PlayerController player) { throw new Exception(); }
        KeyBulletPickup OrdinarySharedKey(PickupState state,PickupObject pickup) { return null; }
        bool CreditSharedKeyPickup(int id,KeyBulletPickup pickup) { throw new Exception(); }
        void NoteSharedKeyCollected() { throw new Exception(); }
        void NotifyHostPickupClaimedForRatTheft(NetPickup entry,byte slot) {}
        void ApplySpreadAmmoTeammateShare() { throw new Exception(); }
        void CommitNpcRewardPickup(PickupObject pickup) {}
        void PlaySharedGroundKeyPickupChime() { throw new Exception(); }
        void CommitRainbowChoice(NetPickup entry) {}
        void RetirePedestalView(NetPickup entry) { throw new Exception(); }
        void SendPickupOutcomePacket(byte[] packet,Peer peer) {}
        HashSet<PickupState> pickupAcquisitions=new HashSet<PickupState>();
        List<PickupObject> acquired=new List<PickupObject>();
        bool TryAcquireSharedPickup(PickupState state,PickupObject pickup,PlayerController player) {
            acquired.Add(pickup); return true;
        }

        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        static EtgMultiplayerPlugin Start(int hostId, int p2, int p4, int through=3) {
            var p = Instance = new EtgMultiplayerPlugin();
            p.JoinThrough(through);
            var gm = GameManager.Instance = new GameManager();
            if (hostId==626) gm.PrimaryPlayer.inventory.AllGuns.Add(new Gun { PickupObjectId=hostId });
            else if (hostId==662) gm.PrimaryPlayer.activeItems.Add(new PlayerItem { PickupObjectId=hostId });
            else if (hostId>0) gm.PrimaryPlayer.passiveItems.Add(new PassiveItem { PickupObjectId=hostId });
            gm.AllPlayers = new PlayerController[] { gm.PrimaryPlayer, new PlayerController() };
            p.playerVitals[1]=new PlayerVitals { equipText=p2.ToString() };
            p.playerVitals[3]=new PlayerVitals { equipText="16, "+p4+", 1667" };
            p.personalSlotSeenPickups[3]=new HashSet<int>{667}; // Seen is NOT owned.
            return p;
        }
        Chest Open(int piece, bool remote, bool rat) {
            return Open(piece,remote,rat,new LootData());
        }
        Chest Open(int piece, bool remote, bool rat, LootData loot) {
            var __instance = new Chest { lootTable=loot,
                ChestIdentifier=rat ? Chest.SpecialChestIdentifier.RAT : Chest.SpecialChestIdentifier.NORMAL };
            __instance.forceContentIds.Add(piece);
            if (remote) PrepareRatChestBeforeClientOpen(__instance);
            else foreach (var player in GameManager.Instance.AllPlayers)
                Check(!ShouldReplaceWholeRatChest(player,piece,__instance), "host replaced whole chest");
            Check(__instance.forceContentIds.Count==1, "forced piece lost");
            var plugin = this;
            $remember
            __instance.forceContentIds.Clear(); // Presentation can follow native content consumption.
            var drops = NpcPersonalChestSpewLoot(new List<GameObject>{
                new GameObject { pickup=PickupObjectDatabase.GetById(piece) } }, new Vector3(), __instance);
            var pickup = drops[0].pickup;
            RegisterPersonalWorldLoot(pickup, CapturePickupState(pickup), false);
            return __instance;
        }
        enum RollFailure { MissingManager, MissingPrimary, MissingChestLoot, UnusableDraws, RollException }
        static void CheckRollRetry(int slot, RollFailure failure) {
            const int piece=667;
            var p=Start(slot==0 ? piece : 0,slot==1 ? piece : 0,0);
            var gm=GameManager.Instance;
            var primary=gm.PrimaryPlayer;
            var loot=new LootData { throwOnRoll=failure==RollFailure.RollException };
            if (failure==RollFailure.MissingManager) gm.RewardManager=null;
            if (failure==RollFailure.MissingPrimary) gm.PrimaryPlayer=null;
            if (failure==RollFailure.UnusableDraws) {
                gm.RewardManager.GunsLootTable.id=piece; // Same piece, then no candidate.
                gm.RewardManager.ItemsLootTable.id=0;
            }
            var chest=p.Open(piece,true,true,failure==RollFailure.MissingChestLoot ? null : loot);
            var template=p.personalLootTemplates[0];
            var owner=p.ParticipantForSlot(slot);
            string label=failure+" slot "+slot;
            int draws=failure==RollFailure.UnusableDraws ? 2 : failure==RollFailure.RollException ? 1 : 0;
            Check(!p.netPickupsById.Values.Any(entry=>entry.owner==owner) && !template.materializedOwners.Contains(owner) &&
                !template.ratRewards.ContainsKey(owner),label+" finalized a failed roll");
            Check(!p.hostRetired && p.Drop(3)==piece && loot.rolls==draws,label+" affected another copy");
            p.BackfillPersonalLootForLateJoins();
            Check(loot.rolls==draws && !p.netPickupsById.Values.Any(entry=>entry.owner==owner),label+" retried every frame");

            // Once confirmed, losing an equipment report must not turn a retry into an exact copy.
            gm.PrimaryPlayer=primary;
            primary.passiveItems.Clear();
            p.playerVitals[1].equipText="";
            gm.RewardManager=new RewardManager();
            chest.lootTable=loot;
            loot.throwOnRoll=false;
            Time.unscaledTime+=1f;
            p.BackfillPersonalLootForLateJoins();
            p.BackfillPersonalLootForLateJoins();
            Check(template.materializedOwners.Contains(owner) && template.ratRewards[owner].pickupId==801 &&
                p.Drop(slot)==801 && loot.rolls==draws+1,label+" did not recover exactly once");
            Check(p.hostRetired==(slot==0) && p.Drop(3)==piece && p.Drop(1-slot)==piece,
                label+" changed a nonowner or retired the wrong pickup");
        }
        static void Pressure(EtgMultiplayerPlugin p, PersonalLootTemplate pending) {
            for (int i=0; i<PersonalLootTemplateCapacity+3; i++) {
                var t=new PersonalLootTemplate { pedestalVariant=1 };
                for (int slot=0; slot<=p.lastSlot; slot++) t.materializedOwners.Add(p.ParticipantForSlot(slot));
                Check(p.TryRememberPersonalLootTemplate(t),"no evictable history");
            }
            Check(p.personalLootTemplates.Count==PersonalLootTemplateCapacity &&
                p.personalLootTemplates[0]==pending && p.personalLootTemplateDrops==4,"evicted pending Rat template");
        }
        static void CheckCreationThrow(bool gun) {
            var p=Start(667,0,0);
            string method=gun ? "DropGun" : "SpawnItem";
            int replacement=gun ? 801 : 802;
            var loot=new LootData();
            p.throwOnCreate=method;
            UnityEngine.Random.value=gun ? 0.25f : 0.75f;
            try {
                p.Open(667,true,true,loot);
                throw new Exception(method+" did not throw");
            } catch (InvalidOperationException error) {
                Check(error.Message=="injected "+method,"unexpected creation error");
            } finally { UnityEngine.Random.value=0.25f; }
            var t=p.personalLootTemplates[0];
            Check(!p.spawningSharedPickup && !p.hostRetired && p.netPickupsById.Count==0 &&
                !t.materializedOwners.Contains(p.participantId) && p.IsPendingPersonalLoot(t.original) &&
                t.ratRewards[p.participantId].pickupId==replacement,method+" did not remain pending");
            Pressure(p,t);
            Check(p.IsPendingPersonalLoot(t.original),method+" original exposed under pressure");
            GameManager.Instance.PrimaryPlayer.passiveItems.Clear();
            p.BackfillPersonalLootForLateJoins();
            p.BackfillPersonalLootForLateJoins();
            Check(p.hostRetired && !p.IsPendingPersonalLoot(t.original) && t.materializedOwners.Contains(p.participantId) &&
                p.Drop(0)==replacement && p.Drop(1)==667 && loot.rolls==1,method+" did not retry cached copy once");
            Check(p.TryRememberPersonalLootTemplate(new PersonalLootTemplate()) &&
                !p.personalLootTemplates.Contains(t),"resolved template still pinned");
        }
        static void CheckRollEviction(int slot) {
            var p=Start(slot==0 ? 667 : 0,slot==1 ? 667 : 0,0);
            var loot=new LootData { throwOnRoll=true };
            p.Open(667,true,true,loot);
            var t=p.personalLootTemplates[0];
            Pressure(p,t);
            Check(p.IsPendingPersonalLoot(t.original)==(slot==0),"roll eviction guard");
            loot.throwOnRoll=false;
            Time.unscaledTime+=1f;
            p.BackfillPersonalLootForLateJoins();
            Check(p.Drop(slot)==801 && p.hostRetired==(slot==0) && loot.rolls==2,"evicted roll retry");
        }
        static void CheckAllPinned() {
            var p=Start(667,0,0);
            var disconnected=p.ParticipantForSlot(1);
            p.lastSlot=0;
            for (int i=0; i<PersonalLootTemplateCapacity; i++) {
                var t=new PersonalLootTemplate {
                    ratRewards=new Dictionary<Guid,PickupState>(),
                    ratRollRetryAt=new Dictionary<Guid,float>() };
                t.materializedOwners.Add(p.participantId);
                t.ratRollRetryAt.Add(disconnected,Time.unscaledTime);
                Check(p.TryRememberPersonalLootTemplate(t),"could not fill pending history");
            }
            var oldest=p.personalLootTemplates[0];
            Check(!p.TryRememberPersonalLootTemplate(new PersonalLootTemplate { pedestalVariant=1 }),
                "pedestal displaced pinned Rat history");
            var chest=p.Open(667,true,true);
            p.BackfillPersonalLootForLateJoins();
            Check(p.chestDrops.Count==1 && p.personalLootTemplates[0]==oldest &&
                p.personalLootTemplates.Count==PersonalLootTemplateCapacity && p.netPickupsById.Count==0,
                "overflow displaced a pending retry or exceeded cap");
            PickupObject original=new List<PickupObject>(p.chestDrops.Keys)[0];
            Check(p.IsPendingPersonalLoot(original),"overflow original exposed");
            oldest.ratRollRetryAt.Clear();
            p.BackfillPersonalLootForLateJoins();
            Check(p.personalLootTemplates.Count==PersonalLootTemplateCapacity && !p.personalLootTemplates.Contains(oldest)
                && p.chestDrops.Count==0 && !p.IsPendingPersonalLoot(original) && p.hostRetired &&
                p.Drop(0)==801 && chest.lootTable.rolls==1,"overflow did not recover");
        }
        static void CheckPublication() {
            var host=Start(0,667,0,1);
            host.pickupWireMap=null;
            var chest=host.Open(667,true,true);
            var first=host.Entry(1);
            Check(host.outbound.Count==0 && first.pickupObjectId==801 && host.netPickupsById.Count==2,
                "missing wire map must leave a tracked, unpublished pickup");
            host.pickupWireMap=new CompatPickupWireMap();
            host.BackfillPersonalLootForLateJoins();
            Check(host.outbound.Count==0,"backfill duplicated a tracked pickup");
            host.TickSharedPickups(1f);
            host.TickSharedPickups(0f);
            Check(host.Entry(1)==first && host.outbound.Count==1,"snapshot did not retry original definition once");
            host.CheckSpawn(1,801);
            host.JoinThrough(3);
            host.BackfillPersonalLootForLateJoins();
            host.BackfillPersonalLootForLateJoins();
            Check(host.netPickupsById.Count==4 && host.outbound.Count==3 && chest.lootTable.rolls==1,"late join publication");
            host.CheckSpawn(1,801); host.CheckSpawn(2,667); host.CheckSpawn(3,667);
        }
        static void CheckPickupGate() {
            var host=Start(0,0,0,1);
            var player=GameManager.Instance.PrimaryPlayer;
            host.capacity=false;
            host.Open(667,true,true);
            var original=host.personalLootTemplates.Single().original;
            Check(!host.FilterEquipmentPickup(original,player),"pending original reached native pickup");
            host.directPrefabGrantDepth=1;
            Check(!host.FilterEquipmentPickup(original,player),"direct grant bypassed pending original");
            host.directPrefabGrantDepth=0;
            Check(host.acquired.Count==0 && host.retiredPickupObjects.Count==0 && !host.hostRetired
                && host.pickupOutcomes.Count==0 && host.netPickupsById.Count==0,"pending pickup changed ownership");
            Check(host.FilterEquipmentPickup(PickupObjectDatabase.GetById(700),player),"unrelated pickup blocked");
            host.capacity=true;
            host.BackfillPersonalLootForLateJoins();
            var own=host.Entry(0); var other=host.Entry(1);
            Check(own.pickup==original && !host.FilterEquipmentPickup(other.pickup,player) && !other.claimed
                && host.acquired.Count==0 && !host.hostRetired && host.retiredPickupObjects.Count==0
                && host.pickupOutcomes.Count==0 && host.netPickupsByObject.Count==2,"pending or foreign pickup consumed");
            Check(!host.FilterEquipmentPickup(original,player) && host.acquired.Single()==original && own.claimed
                && host.pickupOutcomes[own.netId].winner==host.participantId && host.retiredPickupObjects.Contains(original.GetInstanceID())
                && host.netPickupsById.Values.Single()==other,"owner pickup not committed exclusively");
            Check(!host.FilterEquipmentPickup(original,player) && host.acquired.Count==1,"retired original acquired twice");
        }
        public static string Run() {
            CheckChestPreviews();
            CheckPublication();
            CheckPickupGate();
            // Backfill must consult this exact chest's owner set rather than suppressing everyone.
            foreach (int chosen in new int[] { 0, 1 }) {
                var h=Start(0,0,0);
                var group=new RainbowLootGroup(h.ParticipantForSlot(chosen));
                var ground=PickupObjectDatabase.GetById(700);
                h.RegisterPersonalWorldLoot(ground,CapturePickupState(ground),false,group);
                Check(h.netPickupsById.Count==3 && !h.netPickupsById.Values.Any(entry=>entry.owner==h.ParticipantForSlot(chosen))
                    && h.hostRetired==(chosen==0),"rainbow suppressed the wrong owner or original");
                h.BackfillPersonalLootForLateJoins();
                Check(h.netPickupsById.Count==3 && h.Drop(2)==700 && h.Drop(3)==700
                    && h.personalLootTemplates[0].materializedOwners.Count==4,"rainbow backfill rerolled or repeated");
            }
            var awards=Start(0,0,0);
            var original=new PickupState {pickupId=702,kind=2,bonusCurse=1.5f};
            var rolled=awards.RollPersonalRewardState(original,1,"equipment");
            Check(rolled.pickupId==803 && rolled.bonusCurse==1.5f && original.pickupId==702 && original.bonusCurse==1.5f,
                "personal roll transfers only the instance bonus; public original remains intact");
            CheckAllPinned();
            CheckCreationThrow(true);
            CheckCreationThrow(false);
            CheckRollEviction(0);
            CheckRollEviction(1);
            var call = new CodeInstruction(OpCodes.Callvirt) { operand=typeof(PlayerController).GetMethod("HasPickupID") };
            var il = new List<CodeInstruction>(RatChestInteractTranspiler(new CodeInstruction[]{call}));
            Check(il.Count==2 && il[0].opcode==OpCodes.Ldarg_0 && il[1].opcode==OpCodes.Call &&
                ((MethodInfo)il[1].operand).Name=="ShouldReplaceWholeRatChest", "Interact IL");
            foreach (bool remote in new bool[]{false,true}) {
                var plugin=Start(667,667,0);
                var pool=new GenericLootTable { id=667 };
                var __instance=new Chest { ChestIdentifier=Chest.SpecialChestIdentifier.RAT };
                __instance.lootTable.lootTable=pool;
                if (remote) PrepareRatChestBeforeClientOpen(__instance);
                $remember
                var randomPiece=NpcPersonalChestSpewLoot(new List<GameObject>{
                    new GameObject { pickup=PickupObjectDatabase.GetById(pool.id) } }, new Vector3(), __instance)[0].pickup;
                plugin.RegisterPersonalWorldLoot(randomPiece,CapturePickupState(randomPiece),false);
                plugin.BackfillPersonalLootForLateJoins();
                Check(__instance.lootTable.lootTable==pool && __instance.lootTable.rolls==0 && !plugin.hostRetired &&
                    plugin.Drop(0)==667 && plugin.Drop(1)==667 && plugin.Drop(3)==667,"random rat piece treated as forced");
            }
            foreach (bool remote in new bool[]{false,true})
            foreach (int id in new int[]{626,662,663,667}) {
                var p=Start(id,0,0); p.Open(id,remote,true);
                Check(p.Drop(3)==id && p.Drop(0)==801 && p.hostRetired,"host owns "+id);
                p=Start(0,id,0); p.Open(id,remote,true);
                Check(p.Drop(1)==801 && p.Drop(3)==id && p.Drop(0)==id && !p.hostRetired,"2P owns "+id);
                Check(p.outbound.Count==3,"initial publication count");
                p.CheckSpawn(1,801); p.CheckSpawn(2,id); p.CheckSpawn(3,id);
                p=Start(0,0,id); p.Open(id,remote,true);
                Check(p.Drop(3)==801 && p.Drop(1)==id && p.Drop(0)==id,"4P owns "+id);
            }
            foreach (int slot in new int[]{0,1}) {
                CheckRollRetry(slot,RollFailure.MissingManager);
                CheckRollRetry(slot,RollFailure.UnusableDraws);
                CheckRollRetry(slot,RollFailure.RollException);
                CheckRollRetry(slot,RollFailure.MissingChestLoot);
            }
            // With no primary roll context the remote inventory still confirms ownership.
            CheckRollRetry(1,RollFailure.MissingPrimary);
            var a=Start(667,0,662,2); a.failHostOnce=true;
            Chest c=a.Open(667,true,true);
            Check(!a.hostRetired && c.lootTable.rolls==1,"failed replacement lost host pickup");
            a.JoinThrough(3); a.BackfillPersonalLootForLateJoins(); a.BackfillPersonalLootForLateJoins();
            Check(a.Drop(0)==801 && a.Drop(3)==667 && a.hostRetired && c.lootTable.rolls==1,"retry/late join");
            a=Start(667,0,667);
            Chest normal=new Chest(); normal.forceContentIds.Add(667);
            Check(ShouldReplaceWholeRatChest(GameManager.Instance.PrimaryPlayer,667,normal),"normal forced ID bypassed");
            a.Open(667,true,false);
            Check(a.Drop(0)==667 && a.Drop(3)==667,"ordinary exact copy changed");
            a=Start(0,0,0); a.Open(700,true,false);
            Check(a.Drop(0)==700 && a.Drop(3)==803,"ordinary per-slot reroll changed");
            a=Start(667,0,0); normal.ChestIdentifier=Chest.SpecialChestIdentifier.RAT;
            normal.forceContentIds.Add(626);
            Check(ShouldReplaceWholeRatChest(GameManager.Instance.PrimaryPlayer,667,normal),"multi-ID bypassed");
            normal.forceContentIds.RemoveAt(1); a.sessionStarted=false;
            Check(ShouldReplaceWholeRatChest(GameManager.Instance.PrimaryPlayer,667,normal),"offline bypassed");
            return "PASS C# 5 personal chest previews through owner publication, slot reuse and retries, Rat, Rainbow, pickup gate, eviction, non-Rat and offline.";
        }
    }
}
"@
$code += [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PersonalChestPreviewTests.cs'))
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
