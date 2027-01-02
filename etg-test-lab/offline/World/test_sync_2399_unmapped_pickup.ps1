# Offline only: compile the production arbitration and world-loot methods against small game stubs.
param([switch]$InMemory)
$ErrorActionPreference = 'Stop'
$src = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$pickups = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs'))
$world = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerWorldLoot.cs'))
$rainbow = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Loot/EtgMultiplayerRainbowLoot.cs'))
$counters = [IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerPersonalLootTemplateCountersCore.cs'))

function Read-Block($source, $start) {
    $m = [regex]::Match($source, '(?ms)^        ' + [regex]::Escape($start) + '.*?^        \}')
    if (!$m.Success) { throw "Missing source block: $start" }
    return $m.Value
}

$code = @"
$rainbow
$counters
namespace UnityEngine {}
public class Chest {
    internal readonly Transform transform = new Transform();
    internal readonly Breakable majorBreakable = new Breakable();
    internal bool npc;
}
class Breakable { public int breaks; public void Break(Vector2 v) { breaks++; } }
public class DebrisObject {
    internal PickupObject pickup;
    internal T GetComponentInChildren<T>() where T : class { return pickup as T; }
}
class RewardManager { public readonly object BowlerNotePostRainbow = new object(); }
static class LootEngine {
    internal static int notes;
    internal static void SpawnBowlerNote(object note, Vector2 where, RoomHandler room, bool doPoof) {
        if (note!=GameManager.Instance.RewardManager.BowlerNotePostRainbow || where.x!=1 || where.y!=1.5f ||
            room==null || !doPoof) throw new Exception("Wrong Bowler note");
        notes++;
    }
}

class Time { public static float unscaledTime; }
class RoomHandler {}
class Vector2 {
    public float x,y;
    public Vector2(float x=0, float y=0) { this.x=x; this.y=y; }
    public static Vector2 zero { get { return new Vector2(); } }
    public Vector2 XY() { return this; }
    public static Vector2 operator +(Vector2 a, Vector2 b) { return new Vector2(a.x+b.x,a.y+b.y); }
    public RoomHandler room = new RoomHandler();
    public RoomHandler GetAbsoluteRoom() { return room; }
}
class Transform { public Vector2 position = new Vector2(); }
class PickupObject {
    public int PickupObjectId, lookups;
    public bool IsBeingSold;
    public Transform transform = new Transform();
    public int GetInstanceID() { lookups++; return PickupObjectId + 1000; }
}
class PassiveItem : PickupObject {}
class CurrencyPickup : PickupObject {}
class KeyBulletPickup : PickupObject { public bool IsRatKey, latched = true; }
class NPCCellKeyItem : PickupObject { public bool IsBeingDestroyed; }
class PlayerController { public bool IsDead, IsGhost; public PlayerController healthHaver { get { return this; } } }
class Dungeon { public object data = new object(); }
class GameManager {
    public RewardManager RewardManager = new RewardManager();
    public static bool HasInstance = true;
    public static GameManager Instance = new GameManager();
    public Dungeon Dungeon = new Dungeon();
    public PlayerController PrimaryPlayer = new PlayerController();
}

namespace EtgMultiplayer {
public partial class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted = true;
    static bool IsNpcPersonalReward(Chest c) { return c.npc; }
    class PickupState { public int kind, pickupId, ammo; }
    class PersonalLootTemplate {
        public int rewardQualityOverride = -1;
        public PickupState state;
        public PickupObject original;
        public string token;
        public Vector2 position;
        public bool bossReward;
        public RainbowLootGroup rainbowGroup;
        public Dictionary<Guid, PickupState> ratRewards;
        public Dictionary<Guid, float> ratRollRetryAt;
    }
    class NetPickup { public int netId; public RainbowLootGroup rainbowGroup; public Guid owner; public PickupState state; public bool claimed, pendingClaim; }
    bool SharedKeysActive = true;
    void ClaimNpcPersonalKey(KeyBulletPickup key,NpcPersonalRewardSource source) { throw new Exception("unexpected personal key"); }
    class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
    class LocalDrop { public PickupObject pickup; }
    class PendingDrop { public LocalDrop escrow; }
    static readonly System.Reflection.FieldInfo KeyPickedUpField = typeof(KeyBulletPickup).GetField("latched");
    const int MaxPeers = 3, hostFloorCounter = 7;
    int directPrefabGrantDepth, mySlot;
    readonly PersonalLootTemplateCountersCore personalLootCounters = new PersonalLootTemplateCountersCore();
    int personalLootSequence { get { return (int)typeof(PersonalLootTemplateCountersCore)
        .GetField("personalLootSequence",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)
        .GetValue(personalLootCounters); } }
    readonly Dictionary<int,NetPickup> netPickupsById = new Dictionary<int,NetPickup>();
    void RememberSharedKeyChimeClaim(NetPickup n, PlayerController player) { throw new Exception("Unexpected client chime claim"); }
    bool ClientRecoveryBlocked, CheckpointLocalBlocked, IsClient, localDowned, settlementPending, settlementFinalized;
    Guid participantId = Guid.NewGuid();
    Dictionary<int, LocalDrop> pendingLocalDrops = new Dictionary<int, LocalDrop>();
    Dictionary<int, PendingDrop> pendingDrops = new Dictionary<int, PendingDrop>();
    HashSet<int> retiredPickupObjects = new HashSet<int>();
    Dictionary<int, NetPickup> netPickupsByObject = new Dictionary<int, NetPickup>();
    Dictionary<PickupObject, PersonalLootTemplate> chestDrops = new Dictionary<PickupObject, PersonalLootTemplate>();
    void ResetCoinPickupLatch(CurrencyPickup coin) {}
    NpcPersonalRewardSource NpcPersonalSource(PickupObject p) { return null; }
    bool CanUseLocalNpc(PlayerController p) { return true; }
    void NpcRewardPickupGate(PickupObject p, ref bool blocked) {}
    void FilterAuthorizedNpcPickup(PickupObject p, PlayerController player, ref bool handled) {}
    bool IsPendingPersonalLoot(PickupObject p) { return false; }
    bool IsOwnedOrNonGroundPickup(PickupObject p) { return false; }
    bool IsOpenedSecretRoom(RoomHandler room) { return room != null; }
    bool IsOrdinarySharedKey(PickupObject p) { return p is KeyBulletPickup; }
    bool CanCollectWorldConsumable(PickupObject p, PlayerController player) { return true; }
    void SendPickupClaim(NetPickup entry) { throw new Exception("Unexpected claim"); }
    void ReclaimUnsentDrop(int operation, PendingDrop drop, PlayerController player) { throw new Exception("Unexpected escrow reclaim"); }
    string ParticipantSlots() { return "0"; }

    PickupState captured, acquired;
    PersonalLootTemplate remembered;
    bool capacity = true;
    int captures, commits, copies;
    List<string> logs = new List<string>();
    void LogBoth(string message) { logs.Add(message); }
    PickupState CapturePickupState(PickupObject p) { captures++; return p==null ? null : captured; }
    bool HasHostPickupCapacity() { return capacity; }
    bool TryRememberPersonalLootTemplate(PersonalLootTemplate t) { remembered = t; return true; }
    void MaterializePersonalLoot(PersonalLootTemplate t, int slot) {
        copies++;
        if (slot == 0) netPickupsByObject.Add(t.original.GetInstanceID(), new NetPickup { owner = participantId, state = t.state });
    }
    void RegisterOwnedHostPickup(int id, PickupObject p, Guid owner, RainbowLootGroup group) {
        Check(id == p.PickupObjectId && owner == Guid.Empty, "ordinary key ownership");
        netPickupsByObject.Add(p.GetInstanceID(), new NetPickup { state = captured, owner = owner });
    }
    bool TryAcquireSharedPickup(PickupState state, PickupObject p, PlayerController player) { acquired = state; return true; }
    void CommitHostPickup(NetPickup entry, int slot) { entry.claimed = true; commits++;
        if (slot==255) {
            if (!entry.rainbowGroup.HasSelected(entry.owner)) throw new Exception("Retired before selecting");
            netPickupsById.Remove(entry.netId);
        } }

$(Read-Block $world 'internal void RegisterRainbowOption')
$(Read-Block $pickups 'private void CommitRainbowChoice')
$(Read-Block $pickups 'internal void RetireRainbowAlternatives')

    NetPickup Track(int id, Guid owner, RainbowLootGroup g) {
        return netPickupsById[id]=new NetPickup { netId=id, owner=owner, rainbowGroup=g };
    }
    static RainbowLootGroup RainbowCases() {
        EtgMultiplayerPlugin h=new EtgMultiplayerPlugin();
        Chest chest=new Chest();
        PickupObject obj=new PassiveItem { PickupObjectId=401 };
        var debris=new List<DebrisObject> { null, new DebrisObject(), new DebrisObject { pickup=obj } };
        IEnumerator it=null;
        Instance=null;
        Check(RainbowLootProcessingPrefix(chest,debris,ref it) && it==null,"no plugin leaves coroutine alone");
        Instance=h; h.sessionStarted=false;
        Check(RainbowLootProcessingPrefix(chest,debris,ref it) && it==null,"offline native coroutine");
        h.sessionStarted=true; h.IsClient=true;
        Check(RainbowLootProcessingPrefix(chest,debris,ref it) && it==null,"client native coroutine");
        h.IsClient=false; chest.npc=true;
        Check(RainbowLootProcessingPrefix(chest,debris,ref it) && it==null,"NPC reward native coroutine");
        chest.npc=false; int key=obj.GetInstanceID(); h.pendingLocalDrops[key]=new LocalDrop {pickup=obj};
        Check(!RainbowLootProcessingPrefix(chest,debris,ref it) && it!=null && chest.majorBreakable.breaks==0 &&
            h.captures==0 && h.pendingLocalDrops.ContainsKey(key),"host registration lazy until MoveNext");
        Check(!it.MoveNext() && h.captures==2 && h.remembered==null && h.pendingLocalDrops.ContainsKey(key),
            "uncapturable option leaves pending host drop");
        h.captured=new PickupState {kind=2,pickupId=401};
        RainbowLootProcessingPrefix(chest,debris,ref it);
        Check(!it.MoveNext() && chest.majorBreakable.breaks==2 && h.captures==4 && !h.pendingLocalDrops.ContainsKey(key)
            && h.remembered!=null && !h.remembered.bossReward,"captured option registered and pending removed");
        var g=h.remembered.rainbowGroup;
        var obj2=new PassiveItem { PickupObjectId=402 };
        RainbowLootProcessingPrefix(new Chest(),new List<DebrisObject>{new DebrisObject{pickup=obj2}},ref it);
        it.MoveNext(); var other=h.remembered.rainbowGroup;
        Guid peer=Guid.NewGuid();
        var mine=h.Track(1,h.participantId,g); var theirs=h.Track(2,peer,g);
        var alt=h.Track(3,h.participantId,g); var alt2=h.Track(4,h.participantId,g);
        var outsider=h.Track(5,h.participantId,other); var peerAlt=h.Track(6,peer,g);
        h.CommitRainbowChoice(mine);
        Check(mine.rainbowGroup==null && !mine.claimed && alt.claimed && alt2.claimed && !theirs.claimed &&
            !outsider.claimed && !peerAlt.claimed && h.netPickupsById.Count==4 && g.HasSelected(h.participantId) &&
            !g.HasSelected(peer) && !other.HasSelected(h.participantId) && LootEngine.notes==1,"one owner and one chest only");
        h.CommitRainbowChoice(mine); h.CommitRainbowChoice(theirs);
        Check(peerAlt.claimed && !theirs.claimed && g.HasSelected(peer) && !other.HasSelected(peer) &&
            LootEngine.notes==1 && h.commits==3,"independent peer choice; no remote or duplicate note");
        return g;
    }
$(Read-Block $pickups 'private float pickupStateBlockLogAt;')
$(Read-Block $pickups 'private bool FilterEquipmentPickup')
$(Read-Block $world 'private void RegisterPersonalWorldLoot')

    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }
    void Run() {
        PlayerController player = GameManager.Instance.PrimaryPlayer;
        PassiveItem item = new PassiveItem { PickupObjectId = 8101 };
        KeyBulletPickup key = new KeyBulletPickup { PickupObjectId = 22 };
        for (int i = 0; i < 64; i++)
            if (FilterEquipmentPickup(item, player)) throw new Exception("Null capture admitted");
        Check(captures == 64 && item.lookups == 64, "one capture per contact, no registration lookup");
        Time.unscaledTime = 0.99f;
        RegisterPersonalWorldLoot(item, null, true);
        RegisterPersonalWorldLoot(key, null, false);
        Check(logs.Count == 1 && logs[0].Contains("unmapped") && logs[0].Contains("8101"), "shared throttle at t=0 through t<1");
        Time.unscaledTime = 1f;
        RegisterPersonalWorldLoot(item, null, false);
        Check(logs.Count == 2 && logs[1] == logs[0], "direct rejection logs at throttle expiry");
        Check(!FilterEquipmentPickup(item, player) && logs.Count == 2, "direct rejection also throttles the pickup gate");
        Check(personalLootSequence == 0 && remembered == null && copies == 0 && netPickupsByObject.Count == 0
            && acquired == null && commits == 0, "no registration, template, acquisition or commit on null");

        int before = captures;
        item.transform.position.room = null;
        Check(FilterEquipmentPickup(item, player) && captures == before, "ordinary native pickup bypass");
        item.transform.position.room = new RoomHandler();
        IsClient = true;
        Check(!FilterEquipmentPickup(item, player) && captures == before, "untracked client waits for host");
        IsClient = false;
        Time.unscaledTime = 2f;
        captured = new PickupState { kind = 2, pickupId = item.PickupObjectId };
        Check(!FilterEquipmentPickup(item, player) && captures == before + 1 && acquired == captured && commits == 1,
            "mapped host acquisition uses the captured state");
        Check(remembered.original == item && remembered.state == captured && remembered.token == "world:7:1"
            && copies == MaxPeers + 1 && logs.Count == 2, "mapped personal template and slots");
        RegisterPersonalWorldLoot(item, captured, false);
        Check(!FilterEquipmentPickup(item, player) && commits == 1 && personalLootSequence == 1 && copies == MaxPeers + 1,
            "repeat registration and contact are idempotent");

        captured = new PickupState { kind = 4, pickupId = key.PickupObjectId };
        capacity = false;
        RegisterPersonalWorldLoot(key, captured, false);
        Check(netPickupsByObject.Count == 1, "ordinary key honors host capacity");
        capacity = true;
        Check(!FilterEquipmentPickup(key, player) && !key.latched && commits == 2 && netPickupsByObject.Count == 2
            && personalLootSequence == 1 && logs.Count == 2, "ordinary key resets latch and skips personal template");

        NPCCellKeyItem jailKey = new NPCCellKeyItem { PickupObjectId = 31 };
        PickupState consumable = new PickupState { kind = 4, pickupId = 31, ammo = 1 };
        RainbowLootGroup group = RainbowCases();
        RegisterPersonalWorldLoot(jailKey, consumable, true, group);
        Check(remembered.original == jailKey && remembered.state == consumable && remembered.token == "boss:7:2"
            && remembered.bossReward && remembered.rainbowGroup == group && copies == 2 * (MaxPeers + 1)
            && logs.Count == 3 && logs[2].Contains("Personal world loot id=31 value=1"), "mapped consumable registration");
    }
    static int Main() {
        try { new EtgMultiplayerPlugin().Run(); return 0; }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }
}
}
"@

if ($InMemory) {
    . (Join-Path $PSScriptRoot '../Gameplay/helpers/GameplayOfflineCompilation.ps1')
    Invoke-H2Fixture 'UnmappedAndRainbowPickup' $code @()
    return
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$base = Get-Item -LiteralPath 'C:\workbase'
if ($base.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected scratch root' }
$temp = Join-Path $base.FullName ('sync-2399-' + [Guid]::NewGuid().ToString('N'))
$cs = Join-Path $temp 'Probe.cs'
$exe = Join-Path $temp 'Probe.exe'
$oldTemp, $oldTmp = $env:TEMP, $env:TMP
$null = New-Item -ItemType Directory -Path $temp
try {
    $env:TEMP = $env:TMP = $temp
    [IO.File]::WriteAllText($cs, $code)
    & $csc /nologo /langversion:5 /nowarn:0649 /target:exe "/out:$exe" $cs
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Regression failed: $LASTEXITCODE" }
} finally {
    $env:TEMP, $env:TMP = $oldTemp, $oldTmp
    if ((Get-Item -LiteralPath $temp).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Unexpected scratch link' }
    foreach ($path in $cs, $exe) {
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path }
    }
    [IO.Directory]::Delete($temp)
}
