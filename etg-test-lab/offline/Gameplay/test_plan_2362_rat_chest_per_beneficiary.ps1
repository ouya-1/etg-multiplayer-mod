# PowerShell 7: compile in memory, no EtG assemblies, network, compiler outputs or launch.
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Run this offline test with pwsh 7 or later.' }
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
function Source([string]$name) {
    $item = @(Get-ChildItem -LiteralPath (Join-Path $root src) -Filter "EtgMultiplayer$name.cs" -File -Recurse)
    if ($item.Count -ne 1) { throw "Missing or ambiguous $name" }
    [IO.File]::ReadAllText($item[0].FullName)
}
function Extract([string]$text, [string]$pattern) {
    $found = [regex]::Matches($text, '(?ms)' + $pattern)
    if ($found.Count -ne 1) { throw "Expected one match for $pattern, got $($found.Count)" }
    $found[0].Value
}
function Member([string]$text, [string]$name) {
    Extract $text ("^        (?:private|public|partial) [^\r\n(]*\b$name\b[^;{]*\r?\n        \{.*?^        \}")
}
$environment = & (Join-Path $PSScriptRoot '../../../tools/extract_product_members.ps1') -Source (Join-Path $PSScriptRoot '../../../src') -Domain Environment
$world = Source 'WorldLoot'
$rainbow = Source 'RainbowLoot'
$pickups = Source 'Pickups'
$creation = Extract (Member $pickups 'CreateOwnedSharedPickup') 'DebrisObject debris;.*?finally \{ pickupsLocalState\.spawn\.Clear\(\); \}'
if ((Member $world 'BossPedestalContentsPostfix') -notmatch 'plugin\.TryRememberPersonalLootTemplate\(template\);' -or
    $pickups -notmatch 'if \(!IsClient && IsPendingPersonalLoot\(pickup\)\) return false;') {
    throw 'Pedestal eviction or host pending guard wiring changed'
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
    $world -notmatch 'pendingRatChests\.Clear\(\);\s*ratChestDrops\.Clear\(\);') {
    throw 'Rat chest authority or lifecycle wiring changed'
}
$members = @(
    foreach ($name in 'RatChestInteractTranspiler','ShouldReplaceWholeRatChest','FixedRatChestPiece',
        'PrepareRatChestBeforeClientOpen','SelectRatChestDuplicateTable') { Member $environment $name }
    (Member $npc 'NpcPersonalChestSpewLoot').Replace('public static', 'private static')
    Member $dedup 'CollectLocalPlayerOwnedIds'
    Member $dedup 'CollectPersonalSlotOwnedIds'
    Extract $world '        private const int PersonalLootTemplateCapacity = 256;'
    foreach ($name in 'PersonalLootTemplate','TrackRatChestDrop','RatChestRewardForOwner',
        'RegisterPersonalWorldLoot','HasPendingRatReward','TryRememberPersonalLootTemplate',
        'IsPendingPersonalLoot','MaterializePersonalLoot','BackfillPersonalLootForLateJoins',
        'RollPersonalRewardState') { Member $world $name }
    Extract $world '        private readonly Dictionary<Chest, int> pendingRatChests = [^\r\n]+\r?\n        private readonly Dictionary<PickupObject, PersonalLootTemplate> ratChestDrops = [^\r\n]+'
) -join [Environment]::NewLine

$members = $members.Replace('.environmentState.replayingEnvironment','.replayingEnvironment')
$remember = $remember.Replace('.environmentState.replayingEnvironment','.replayingEnvironment')
$code = @"
using System;
using System.Reflection;
using System.Reflection.Emit;
$rules
$($counters.Substring($counters.IndexOf('namespace EtgMultiplayer')))
$($pickupIdentity.Substring($pickupIdentity.IndexOf('namespace EtgMultiplayer')))
namespace UnityEngine {
    static class Random { public static float value = 0.25f; }
    static class Object { public static T Instantiate<T>(T source, object position, object rotation) { return source; } }
}
namespace EtgMultiplayer
{
    public partial class EtgMultiplayerPlugin
    {
$members
        partial void CollectPersonalSlotOwnedIds(int slot, HashSet<int> owned);
        static class AccessTools {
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
        class Vector3 {} class Vector2 { public static Vector2 zero = new Vector2(); }
        class Quaternion { public static object identity = new object(); }
        class Time { public static float unscaledTime=1; }
        class RewardPedestal {}
        class GenericLootTable { public int id; }
        class LootData {
            public GenericLootTable lootTable; public int rolls; public bool throwOnRoll;
            public GameObject GetItemForPlayer(PlayerController p, GenericLootTable table,
                List<GameObject> exclude, int shift, bool noGuns, int? quality, Random generator) {
                rolls++;
                if (throwOnRoll) throw new InvalidOperationException("injected roll exception");
                if (table.id==0) return null;
                return new GameObject { pickup = new PickupObject { PickupObjectId=table.id } };
            }
        }
        class RewardManager {
            public GenericLootTable GunsLootTable = new GenericLootTable { id=801 };
            public GenericLootTable ItemsLootTable = new GenericLootTable { id=802 };
        }
        class ChestData { public int BossMasteryTokenItemId; }
        class GameManager {
            public static GameManager Instance; public static bool HasInstance = true;
            public RewardManager RewardManager = new RewardManager(); public ChestData Dungeon;
            public PlayerController PrimaryPlayer = new PlayerController(); public PlayerController[] AllPlayers;
        }
        class Chest {
            public enum SpecialChestIdentifier { NORMAL, RAT }
            public enum GeneralChestType { ITEM, WEAPON }
            public SpecialChestIdentifier ChestIdentifier; public GeneralChestType ChestType;
            public List<int> forceContentIds = new List<int>(); public bool IsRainbowChest, IsGlitched;
            public LootData lootTable = new LootData();
        }
        class Transform { public Vector2 position = new Vector2(); }
        class PickupObject {
            public int PickupObjectId; public Transform transform = new Transform();
            public GameObject gameObject { get { return new GameObject { pickup=this }; } }
            public int GetInstanceID() { return GetHashCode(); }
        }
        class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
        class Gun : PickupObject {
            public DebrisObject DropGun(float force) { return Instance.NativeCreate(this,"DropGun"); }
        }
        class PassiveItem : PickupObject {} class PlayerItem : PickupObject {}
        class GunInventory { public List<Gun> AllGuns = new List<Gun>(); }
        class Health { public bool HasCrest; }
        class PlayerController {
            public GunInventory inventory = new GunInventory(); public Health healthHaver;
            public List<PassiveItem> passiveItems = new List<PassiveItem>();
            public List<PlayerItem> activeItems = new List<PlayerItem>();
            public bool HasPickupID(int id) {
                var ids = new HashSet<int>(); CollectLocalPlayerOwnedIds(this, ids); return ids.Contains(id);
            }
        }
        class PlayerVitals { public string equipText; }
        class GlobalItemIds { public const int CathedralCrest=901, Spice=902; }
        class GameObject {
            public PickupObject pickup;
            public T GetComponent<T>() where T:class { return pickup as T; }
            public void SetActive(bool active) {}
        }
        class DebrisObject {
            public PickupObject pickup;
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
        class NpcPersonalRewardSource { public PlayerController player; }
        static PlayerController npcPersonalSpawnPlayer;
        static NpcPersonalRewardSource NpcPersonalSource(Chest c) { return null; }
        static void TrackNpcWinchesterChestLoot(Chest c, int n, List<DebrisObject> d) {}
        class RainbowLootGroup {
            public RainbowLootGroup(Guid selected) { selectedOwners.Add(selected); }
            $(Extract $rainbow '^        private readonly HashSet<Guid> selectedOwners = [^;]+;')
            $(Extract $rainbow '^        internal bool HasSelected\(Guid owner\).*?^        \}')
        }
        class PickupState {
            public int pickupId, ammo; public byte kind; public float bonusCurse;
            public PickupState CopyForAcquisition() { return (PickupState)MemberwiseClone(); }
        }
        class PickupObjectDatabase {
            public static PickupObject GetById(int id) {
                if (id==801) return new Gun { PickupObjectId=id };
                return new PickupObject { PickupObjectId=id };
            }
        }
        static byte EquipmentKind(PickupObject p) { return (byte)(p.PickupObjectId==801 ? 1 : 2); }
        static PickupState CapturePickupState(PickupObject p) {
            return new PickupState { pickupId=p.PickupObjectId, kind=EquipmentKind(p) };
        }
        class NetPickup { public RainbowLootGroup rainbowGroup; }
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
        Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
        int RollRewardPickupId(PickupState s, int slot, string token, Dictionary<int,int> rolls) { return 803; }
        bool IsOwnedOrNonGroundPickup(PickupObject p) { return false; }
        Guid participantId { get { return ParticipantForSlot(0); } }
        $(& (Join-Path $PSScriptRoot '../World/test_v8_r1_shared_pickup_spawn_scope.ps1') -ProjectionOnly)
        void LogPickupStateBlockThrottled(PickupObject pickup) {}
        bool IsOrdinarySharedKey(PickupObject item) { return item.PickupObjectId == 67 || item.PickupObjectId == 147; }
        string throwOnCreate;
        void ApplyPickupState(Gun gun, PickupState state, bool remote) {}
        DebrisObject NativeCreate(PickupObject pickup, string method) {
            if (throwOnCreate==method) {
                throwOnCreate=null;
                var template=personalLootTemplates[0];
                Check(spawningSharedPickup && IsPendingPersonalLoot(template.original),method+" exposed original during creation");
                RegisterPersonalWorldLoot(template.original,template.state,false);
                MaterializePersonalLoot(template,0);
                Check(personalLootTemplates.Count==1 && drops.Count==0,method+" duplicated on re-entry");
                throw new InvalidOperationException("injected "+method);
            }
            return new DebrisObject { pickup=pickup };
        }
        bool HasHostPickupCapacity() { return true; }
        bool TryPersonalPedestalPosition(PersonalLootTemplate t, out Vector2 position) { position=null; return false; }
        NetPickup CreatePedestalPickup(int id, PickupState s, Vector2 v, Guid owner, byte k, RewardPedestal p) { throw new Exception(); }
        void LogBoth(string text) {} string ParticipantSlots() { return ""; }
        void PublishPickupDefinition(NetPickup p) {}
        void DestroyGroundPickup(PickupObject p, string why) { hostRetired=true; }
        int lastSlot=3;
        Guid ParticipantForSlot(int slot) { return slot>lastSlot ? Guid.Empty : new Guid(slot+1,0,0,new byte[8]); }
        Dictionary<Guid,int> drops = new Dictionary<Guid,int>();
        int Drop(int slot) { return drops[ParticipantForSlot(slot)]; }
        void RegisterOwnedHostPickup(int id, PickupObject p, Guid owner, RainbowLootGroup group) { drops.Add(owner,id); }
        NetPickup CreateOwnedSharedPickup(int id, PickupState state, Vector2 position, Guid owner) {
            if (owner==ParticipantForSlot(0) && failHostOnce) { failHostOnce=false; return null; }
            var source=PickupObjectDatabase.GetById(state.pickupId);
            $creation
            if (debris==null) return null;
            drops.Add(owner,debris.pickup.PickupObjectId);
            return new NetPickup();
        }

        static void Check(bool ok, string name) { if (!ok) throw new Exception(name); }
        static EtgMultiplayerPlugin Start(int hostId, int p2, int p4) {
            var p = Instance = new EtgMultiplayerPlugin();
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
            Check(!p.drops.ContainsKey(owner) && !template.materializedOwners.Contains(owner) &&
                !template.ratRewards.ContainsKey(owner),label+" finalized a failed roll");
            Check(!p.hostRetired && p.Drop(3)==piece && loot.rolls==draws,label+" affected another copy");
            p.BackfillPersonalLootForLateJoins();
            Check(loot.rolls==draws && !p.drops.ContainsKey(owner),label+" retried every frame");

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
            Check(!p.spawningSharedPickup && !p.hostRetired && p.drops.Count==0 &&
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
            Check(p.ratChestDrops.Count==1 && p.personalLootTemplates[0]==oldest &&
                p.personalLootTemplates.Count==PersonalLootTemplateCapacity && p.drops.Count==0,
                "overflow displaced a pending retry or exceeded cap");
            PickupObject original=new List<PickupObject>(p.ratChestDrops.Keys)[0];
            Check(p.IsPendingPersonalLoot(original),"overflow original exposed");
            oldest.ratRollRetryAt.Clear();
            p.BackfillPersonalLootForLateJoins();
            Check(p.personalLootTemplates.Count==PersonalLootTemplateCapacity && !p.personalLootTemplates.Contains(oldest)
                && p.ratChestDrops.Count==0 && !p.IsPendingPersonalLoot(original) && p.hostRetired &&
                p.Drop(0)==801 && chest.lootTable.rolls==1,"overflow did not recover");
        }
        public static string Run() {
            // Backfill must consult this exact chest's owner set rather than suppressing everyone.
            foreach (int chosen in new int[] { 0, 1 }) {
                var h=Start(0,0,0);
                var group=new RainbowLootGroup(h.ParticipantForSlot(chosen));
                var ground=PickupObjectDatabase.GetById(700);
                h.RegisterPersonalWorldLoot(ground,CapturePickupState(ground),false,group);
                Check(h.drops.Count==3 && !h.drops.ContainsKey(h.ParticipantForSlot(chosen))
                    && h.hostRetired==(chosen==0),"rainbow suppressed the wrong owner or original");
                h.BackfillPersonalLootForLateJoins();
                Check(h.drops.Count==3 && h.Drop(2)==700 && h.Drop(3)==700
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
            var a=Start(667,0,662); a.lastSlot=2; a.failHostOnce=true;
            Chest c=a.Open(667,true,true);
            Check(!a.hostRetired && c.lootTable.rolls==1,"failed replacement lost host pickup");
            a.lastSlot=3; a.BackfillPersonalLootForLateJoins(); a.BackfillPersonalLootForLateJoins();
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
            return "PASS #2362 C# 5: 24 Rat owner cases; 2 unforced Rat drops; 9 roll retries; 4 Rainbow owner/backfill checks; DropGun and SpawnItem throws, re-entry and pending guard; FIFO pressure, all-pinned cap and release; non-Rat, multi-ID, offline, null creation and late join.";
        }
    }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
