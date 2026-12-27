#requires -Version 7.0
# C# 5 product-slice tests for the four extracted domains; no Unity or game.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
function Source($name) {
    $leaf = "EtgMultiplayer$name.cs"
    $found = @($sourceFiles | Where-Object Name -eq $leaf)
    if ($found.Count -ne 1) { throw "Expected one $leaf in src, found $($found.Count)" }
    [IO.File]::ReadAllText($found[0].FullName)
}
function Member($text,$name) {
    $pattern = '(?ms)^        (?:private|public) [^;{}\r\n]* ' + [regex]::Escape($name) + '(?:<T>)?\([^;{}]*\)\s*(?:where T : Component\s*)?\{.*?^        \}'
    $m = [regex]::Matches($text,$pattern)
    if ($m.Count -ne 1) { throw "Expected one member: $name" }
    $m[0].Value
}
$root = Source MasteryHiddenFloor
$sleep = Source SleepingEnvFinders
$envSource = Source EnvMechanisms
$chests = Source ChestMimicPassives
$remote = Source RemoteOccupancyPassives
$rules = Source MasteryHiddenFloorRules
$status = Source StatusMorphKillSynergies
$entry = Member $root InstallMasteryAndHiddenFloorHooks
if ([regex]::Matches($entry,'(?m)^            InstallMasterySceneHooks\(harmony, hooks\);').Count -ne 1) {
    throw 'Expected one direct Scene installer call'
}
$scene = Member (Source MasterySceneHooks) InstallMasterySceneHooks
$null = Member $root PatchSleepingEnvFinder
$finderCalls = [regex]::Matches($scene,'(?m)^            PatchSleepingEnvFinder\(harmony, hooks, "Find(?<target>\w+)", "(?<hook>\w+)"\);')
$targets = 'Hanging','Trap','CrushDoor','AlarmMushroom','InvisibleBridge','GungeonEgg','FlamePipe','Brazier','MineCartSwitch','Column'
if ($finderCalls.Count -ne $targets.Count) { throw 'Expected ten registered sleeping finders in Scene' }
for ($i = 0; $i -lt $targets.Count; $i++) {
    $hook = "FindSleeping$($targets[$i])Postfix"
    if ($finderCalls[$i].Groups['target'].Value -cne $targets[$i] -or $finderCalls[$i].Groups['hook'].Value -cne $hook) {
        throw "Wrong finder order or binding: $hook"
    }
    $null = Member $sleep $hook
}
foreach($name in 'ApplySupplyDropTrapPrefix','ApplyFireplaceExtinguishTrapPrefix','ApplyGungeonEggTrapPrefix','TablePitFallPrefix') {
    $null = Member $envSource $name
}
foreach($name in 'ChestBreakLockSyncPostfix','ChestRevealRainbowSyncPostfix','HandleClientMimicDeathCleanup') {
    $null = Member $chests $name
}
foreach($name in 'KeepBelloActiveForRemotePlayerPrefix','PotFairyPreventLonelySuicidePrefix') {
    $null = Member $remote $name
}
$requests = Source EnvironmentRequests
$environment = Source Environment
$rooms = Source Rooms
$admission = Member $requests HandleEnvironmentRequest
$admission = $admission.Substring($admission.IndexOf('EnvironmentTransactionLedger ledger = connection.environmentLedger;'))
$drain = Member $requests TickHostEnvironmentRequests
$otherKinds = $drain.IndexOf('else if (request.packet[25] == EnvironmentChest')
$trap = $drain.IndexOf('else if (request.packet[24] == EnvironmentTrapRequest)')
$drain = $drain.Remove($otherKinds, $trap - $otherKinds)
$receiveAck = Member $requests HandleEnvironmentAck
$receiveAck = $receiveAck.Substring(0, $receiveAck.IndexOf('environmentState.pendingUnlockedChestOpens.Remove')) + '}'
$members = @(
    foreach ($name in 'MatchesHostTrapAction','SendEnvironmentAck','TryApplyQueuedEnvironmentTrapRequest','HostEnvironmentQueueFor','BuildEnvironmentTrapRequestPacket') {
        Member $requests $name
    }
    foreach ($name in 'HostYellowChamberWave','LiveRoomClearEnemies','YellowChamberReinforcementPostfix') { Member $rooms $name }
    foreach ($name in 'EnvironmentPacketSize','EnvironmentFlipDirectionOffset','EnvironmentTrapRequest','EnvironmentTrap','EnvironmentRequestTotalTimeout',
        'EnvironmentAckApplied','EnvironmentAckUnknown','EnvironmentAckBusy','EnvironmentLedgerRetryable','MsgEnvironmentAck','MsgEnvironmentState','EnvironmentChest','EnvironmentDamaged',
        'TrapIndexRefreshSeconds','HostEnvironmentRequestsPerFrame','PendingHostRequestCapacity','PendingHostRequestPerConnection','EnvironmentReplaysPerFrame') {
        [regex]::Match($environment, "(?:private|internal) const \w+ $name = [^;]+;").Value
    }
    [regex]::Match((Source EnvironmentState), '(?ms)^    internal sealed class EnvironmentReplayQueueCore\s*\{.*?^    \}').Value
    $drain
    $receiveAck
    [regex]::Match((Source ChestPreview), 'private const byte EnvironmentChestPreview = [^;]+;').Value
    'void HandleChestPreviewAck(byte[] packet, uint txn) { throw new InvalidOperationException("trap sent chest preview"); }'
    'void ApplyChestAcquisition(byte[] packet, uint txn) { throw new InvalidOperationException("trap sent chest action"); }'
    @"
    void AdmitTrap(byte[] packet, Peer connection)
    {
        int id = BitConverter.ToInt32(packet, 8);
        uint txn = BitConverter.ToUInt32(packet, 12);
        byte status = packet[24], kind = packet[25];
        bool fireplace = false, kickable = false, torch = false, demonFace = false, truthChest = false,
            blockner = false, bigShotgun = false, crest = false, ratTrapdoor = false, hanging = false;
        object torchValue = null, water = null;
        uint bigShotgunBinding = 0;
        $admission
"@
    Member (Source RoomDamageControlSummons) ApplyYellowChamberTrapPrefix
    Member (Source RoomDamageControlSummons) ClientYellowChamberEnteredCombatPrefix
    Member $status SendSniperWolfOnEngagement
    Member $status ApplyClientCharmStatusTrapPrefix
    foreach($name in 'FindSleepingEnvTarget','FindSleepingHangingPostfix','FindSleepingGungeonEggPostfix') { Member $sleep $name }
    foreach($name in 'MirrorProjectileCollisionPrefix','ClientChestFuseTimeoutPrefix','ApplyChestFuseExtinguishTrapPrefix') { Member $envSource $name }
    foreach($name in 'HostChestMimicPrefirePrefix','HostChestMimicPrefirePostfix','FindChestByTrapIdOrPosition',
        'ApplyChestStateTrapPrefix','TryReplayChestStateTrapPrefix') { Member $chests $name }
    foreach($name in 'CountRemotePeersHoldingAnyPickupId','ResetRemoteGlobalStatPassivesOnHost','ReconcileRemoteGlobalStatPassivesOnHost') { Member $remote $name }
) -join [Environment]::NewLine
$trapHosts = @($envSource; $chests; Source RoomDamageControlSummons; Source HitCallbacksRoomItems; Source EnvActionSendSynergies; $status) -join "`n"
$actions = [ordered]@{
    FireplaceExtinguish=0xFE; ChestFuseExtinguish=0xFD; MagazineRack=0xF7; BombCompanionApp=0xF6
    IronCoin=0xF5; YellowChamber=0xF4; TableTechStun=0xF3; ChaffGrenade=0xF0; BracketKey=0xEF
    RadialCharm=0xEE; ShrinkEnemies=0xED; CatThroneCharm=0xEC; BlastBoots=0xE9
}
$actionConstants = [regex]::Matches($trapHosts,'private const byte \w+TrapAction\s*=\s*[^;]+;').Value -join "`n"
$guards = foreach ($key in $actions.Keys) {
    $prefix = Member $trapHosts "Apply${key}TrapPrefix"
    $guard = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($prefix).Body.Statements[0]
    "static bool PassThrough$key(EtgMultiplayerPlugin __instance, byte direction) { $guard return false; }"
}
$guardChecks = foreach ($key in $actions.Keys) {
    "CheckTrap(PassThrough$key, $($actions[$key]), `"$key`");"
}
$code = @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using EtgMultiplayer;
$(foreach ($name in 'TransactionLedger','ProjectileWire','EnvironmentAttributionCore') { (Source $name) -replace '(?m)^using [^;]+;', '' })
$rules
$(Source RoomItemFloorSentinelsCore)
$(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'RoomCharmTests.cs'))
$(Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'RoomCharmQueueTests.cs'))
public sealed partial class EtgMultiplayerPlugin {
$actionConstants
$($guards -join "`n")
    static void CheckTrap(Func<EtgMultiplayerPlugin,byte,bool> passThrough, byte expected, string name) {
        var host = new EtgMultiplayerPlugin();
        for (int role=0; role<8; role++) {
            host.IsClient=(role & 1)!=0;
            host.hosting=(role & 2)!=0;
            host.sessionStarted=(role & 4)!=0;
            for (int action=0; action<=byte.MaxValue; action++) {
                if (passThrough(host,(byte)action) != (role!=6 || action!=expected))
                    throw new Exception(name+" role="+role+" action="+action);
                checks++;
            }
        }
        Check(passThrough(null,expected),name+" null instance");
    }
    struct Vector2 {public float x,y;public RoomHandler room;public RoomHandler GetAbsoluteRoom(){return room;}public float sqrMagnitude{get{return x*x;}}
        public Vector2(float horizontal,float vertical){x=horizontal;y=vertical;room=roomsByCell[(int)horizontal];}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2{x=a.x-b.x};}}
    sealed class Scene {public bool IsValid(){return true;}}
    sealed class Obj {public Scene scene=new Scene();}
    sealed class Transform {public Vector2 position;}
    class Component {public Obj gameObject=new Obj();public Transform transform=new Transform();public int id;}
    sealed class HangingObjectController : Component {}
    sealed class GungeonEggItem : Component {}
    sealed class Dungeon {public object data=new object(); public Settings sharedSettingsPrefab=new Settings();}
    sealed class GameManager {public static bool HasInstance=true;public static GameManager Instance=new GameManager();public Dungeon Dungeon=new Dungeon();public PlayerController PrimaryPlayer=new PlayerController();}
    sealed class Projectile {public static float BaseEnemyBulletSpeedMultiplier=1.2f;}
    sealed class Body {public Projectile projectile;}
    sealed class CollisionData { public Body OtherRigidbody; }
    static class StaticReferenceManager { public static readonly List<Chest> AllChests = new List<Chest>(); }
    static readonly System.Reflection.FieldInfo ChestExtantFuseField = typeof(Chest).GetField("extantFuse");
    static bool IsFinite(float value){return !float.IsNaN(value) && !float.IsInfinity(value);}
    sealed class Chest : Component {
        public enum SpecialChestIdentifier { NORMAL, SECRET_RAINBOW }
        public SpecialChestIdentifier ChestIdentifier;
        public bool IsLocked, IsLockBroken, IsSealed, revealed;
        public void ForceUnlock(){IsLocked=false;}
        public void BreakLock(){IsLocked=false;IsLockBroken=true;IsSealed=true;}
        public void RevealSecretRainbow(){revealed=true;}
        public bool IsOpen, IsBroken;
        public object extantFuse = new object();
        public void ForceKillFuse(){extantFuse=null;}
        public bool IsMimic, IsMirrorChest, pickedUp, personal;
        public int GetInstanceID(){return id;}
    }
    sealed class GundromedaStrain { public float percentageHealthReduction=.1f; }
    sealed class EnemyBulletSpeedItem { public float percentageSpeedReduction=.25f; }
    sealed class PlayerVitals {public string equipText;}
    enum Achievement { PREFIRE_ON_MIMIC }
    static EtgMultiplayerPlugin Instance;
    const int MaxPeers=3;
    bool hosting=true,sessionStarted=true,IsClient;
    sealed partial class EnvironmentState {
        public bool replayingChestFuse;
        public readonly Dictionary<int, int> chestIdAliases = new Dictionary<int, int>();
    }
    sealed class ProjectilesState { public readonly Dictionary<Projectile,int> remoteProjectileIds=new Dictionary<Projectile,int>(); }
    readonly EnvironmentState environmentState=new EnvironmentState();
    readonly ProjectilesState projectilesState=new ProjectilesState();
    static int scans;
    static Component[] candidates;
    int wakes,achievements;
    readonly HashSet<int> clientChestFuseTimedOut=new HashSet<int>();
    readonly Dictionary<int,PlayerVitals> playerVitals=new Dictionary<int,PlayerVitals>();
    readonly int[] cachedGundromedaPickupIds={12,13}, cachedEnemyBulletSpeedPickupIds={34};
    readonly GundromedaStrain cachedGundromedaPrefab=new GundromedaStrain();
    readonly EnemyBulletSpeedItem cachedEnemyBulletSpeedPrefab=new EnemyBulletSpeedItem();
    float appliedRemoteGundromedaFactor=1f,appliedRemoteEnemyBulletSpeedFactor=1f;
    static T[] HiddenFloorCandidates<T>() where T:Component{scans++;return (T[])candidates;}
    static int EnvironmentId(byte kind,Component c){return c is Chest && ((Chest)c).personal ? 0 : c.id;}
    static object ResolveHiddenFloorRoom(Component c,Dungeon d){return d.data;}
    void WakeHiddenFloorRoom(object room,Transform t){wakes++;}
    static bool IsNpcPersonalReward(Chest chest){return chest.personal;}
    void PublishBossFlagProgress(int a,int kind){achievements++;}
    static void EnsureGlobalStatPassiveCaches(){}
    bool CoopSlotConnected(int slot){return playerVitals.ContainsKey(slot);}
$members
    static int checks;
    static void Check(bool ok,string label){if(!ok)throw new Exception(label);checks++;}
    static bool Near(float a,float b){return Math.Abs(a-b)<.0001f;}
    public static void ValidateStage4710(){
        CheckRoomCharms();
        CheckRoomCharmQueue();
        CheckChestFuseRequests();
        CheckChestStateTraps();
        scans = 0;
$($guardChecks -join "`n")
        var plugin=Instance=new EtgMultiplayerPlugin();
        var first=new HangingObjectController{id=7};
        first.transform.position=new Vector2{x=2f};candidates=new[]{first};
        var resolved=new HangingObjectController{id=99};var native=resolved;
        FindSleepingHangingPostfix(7,new Vector2(),ref resolved);
        Check(resolved==native&&scans==0&&plugin.wakes==0,"native result wins without fallback");
        resolved=null;FindSleepingHangingPostfix(7,new Vector2(),ref resolved);
        Check(resolved==first&&scans==1&&plugin.wakes==1,"missing result resolves and wakes on host");
        GameManager.Instance.Dungeon=new Dungeon();
        var replacement=new HangingObjectController{id=7};candidates=new[]{replacement};
        resolved=null;FindSleepingHangingPostfix(7,new Vector2(),ref resolved);
        Check(resolved==replacement&&scans==2,"new floor does not reuse old target");
        resolved=null;plugin.IsClient=true;FindSleepingHangingPostfix(7,new Vector2(),ref resolved);
        Check(resolved==null&&scans==2,"guest does not wake scene targets");
        var neighbor = new GungeonEggItem { id = 99 };
        neighbor.transform.position = new Vector2 { x = 0.5f };
        candidates = new[] { neighbor };
        GungeonEggItem egg = null;
        int priorWakes = plugin.wakes;
        plugin.IsClient = false;
        FindSleepingGungeonEggPostfix(17, new Vector2(), ref egg);
        Check(egg == null && plugin.wakes == priorWakes, "missing egg must not select or wake a different-ID neighbor");

        var target = new GungeonEggItem { id = 17 };
        target.transform.position = new Vector2 { x = 10f };
        candidates = new[] { neighbor, target };
        FindSleepingGungeonEggPostfix(17, new Vector2(), ref egg);
        Check(egg == target && plugin.wakes == priorWakes + 1, "wake the exact sleeping egg even beyond the old fallback radius");
        int priorScans = scans;
        FindSleepingGungeonEggPostfix(17, new Vector2(), ref egg);
        Check(egg == target && scans == priorScans && plugin.wakes == priorWakes + 1, "resolved egg bypasses sleeping lookup");
        plugin.IsClient = true;
        egg = null;
        FindSleepingGungeonEggPostfix(17, new Vector2(), ref egg);
        Check(egg == null && scans == priorScans && plugin.wakes == priorWakes + 1, "client cannot wake a sleeping egg");

        var hit=new CollisionData{OtherRigidbody=new Body{projectile=new Projectile()}};
        Check(!MirrorProjectileCollisionPrefix(hit),"guest mirror collision is not authoritative");
        plugin.IsClient=false;
        Check(MirrorProjectileCollisionPrefix(hit),"host local collision is native");
        plugin.projectilesState.remoteProjectileIds.Add(hit.OtherRigidbody.projectile,1);
        Check(!MirrorProjectileCollisionPrefix(hit),"host does not replay mirror collision from remote proxy");
        plugin.sessionStarted=false;Check(MirrorProjectileCollisionPrefix(hit),"solo mirror remains native");plugin.sessionStarted=true;
        var chest=new Chest{id=3,IsMimic=true};bool before;
        HostChestMimicPrefirePrefix(chest,out before);HostChestMimicPrefirePostfix(chest,before);
        Check(before&&plugin.achievements==0,"mimic did not transform");
        chest.pickedUp=true;HostChestMimicPrefirePostfix(chest,before);
        Check(plugin.achievements==1,"eligible before and transformed after awards once");
        chest.pickedUp=false;chest.IsMirrorChest=true;HostChestMimicPrefirePrefix(chest,out before);
        chest.pickedUp=true;HostChestMimicPrefirePostfix(chest,before);
        Check(!before&&plugin.achievements==1,"mirror chest does not award mimic prefire");
        HostChestMimicPrefirePrefix(new Chest{IsMimic=true,personal=true},out before);
        Check(!before,"NPC personal rewards are not prefire targets");
        plugin.IsClient=true;
        Check(ClientChestFuseTimeoutPrefix(chest)&&plugin.clientChestFuseTimedOut.Contains(3),"client remembers native fuse timeout but allows original");
        plugin.environmentState.replayingChestFuse=true;
        Check(ClientChestFuseTimeoutPrefix(new Chest{id=4})&&!plugin.clientChestFuseTimedOut.Contains(4),"inbound replay does not create outgoing fuse evidence");
        plugin.IsClient=false;
        plugin.playerVitals[1]=new PlayerVitals{equipText="12,13,34"};
        plugin.ReconcileRemoteGlobalStatPassivesOnHost();
        Check(Near(AIActor.HealthModifier,1.8f)&&Near(Projectile.BaseEnemyBulletSpeedMultiplier,.9f),"one contribution per holder");
        for(int i=0;i<100;i++)plugin.ReconcileRemoteGlobalStatPassivesOnHost();
        Check(Near(AIActor.HealthModifier,1.8f)&&Near(Projectile.BaseEnemyBulletSpeedMultiplier,.9f),"steady rescan does not compound factors");
        plugin.playerVitals[2]=new PlayerVitals{equipText="12"};
        plugin.ReconcileRemoteGlobalStatPassivesOnHost();
        Check(Near(AIActor.HealthModifier,1.62f)&&Near(Projectile.BaseEnemyBulletSpeedMultiplier,.9f),"new holder changes only its factor");
        plugin.hosting=false;plugin.ReconcileRemoteGlobalStatPassivesOnHost();plugin.ReconcileRemoteGlobalStatPassivesOnHost();
        Check(Near(AIActor.HealthModifier,2f)&&Near(Projectile.BaseEnemyBulletSpeedMultiplier,1.2f),"authority loss restores original factors exactly once");
        Console.WriteLine("PASS Stage 4.7–4.10: {0} C#5 checks",checks);
    }
}
"@
$type = Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+' -PassThru |
    Where-Object Name -eq 'EtgMultiplayerPlugin'
$type::ValidateStage4710()
