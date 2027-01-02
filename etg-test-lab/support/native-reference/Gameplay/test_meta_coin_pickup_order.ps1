using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
#requires -Version 7.0
param([Parameter(Mandatory)][string]$CoreDir)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../../src'
$economy = Join-Path $src 'Gameplay/ItemsAndOther/Economy'
$CoreDir = (Resolve-Path -LiteralPath $CoreDir).Path
$harmony = Join-Path $CoreDir '0Harmony.dll'
if ([Reflection.AssemblyName]::GetAssemblyName($harmony).Version -ne [version]'2.9.0.0') { throw 'Expected HarmonyX 2.9' }

function Members([string]$path, [string]$names) {
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
    $members = $tree.DescendantNodes() | Where-Object { $_.Parent -is [ClassDeclarationSyntax] -or $_ -is [ClassDeclarationSyntax] }
    foreach ($name in $names.Split()) {
        $selected = @($members | Where-Object {
            if ($_ -is [FieldDeclarationSyntax]) { $_.Declaration.Variables[0].Identifier.ValueText -ceq $name }
            else { $_.Identifier.ValueText -ceq $name }
        })
        if ($selected.Count -ne 1) { throw "Ambiguous or missing $name in $path" }
        $selected[0].ToString()
    }
}
$coin = Members "$economy/EtgMultiplayerCurrency.cs" 'currencyState WorldCoin CoinFlight CoinPhaseGrounded CurrencyPickupPrefix CurrencyPickupPostfix OnNativeMetaPickup ResetCoinPickupLatch CoinPickupLatch'
$state = Members "$economy/EtgMultiplayerCurrencyState.cs" 'worldCoins coinFlights coinIdByObject localCollectedMetaCoins metaCoinsCollectedNative coinIncomeProgress coinTerminals coinTerminalStaleRejects rejectedCoinObjects metaCoinErrors'
$spawn = Members "$economy/EtgMultiplayerCurrencyWorldView.cs" 'HandleCoinSpawn'
$terminal = Members "$economy/EtgMultiplayerIncome.cs" 'CoinTerminalState CoinTerminalLedger'
$starter,$equipment,$filter = Members "$src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPickups.cs" 'paradoxStartingPassive EquipmentPickupPrefix FilterEquipmentPickup'
$decision = Members "$src/World/EtgMultiplayerNpcInteraction.cs" 'RecordNpcPickupDecision'
$collision = Members "$src/World/EtgMultiplayerWorldLoot.cs" 'WorldConsumableCollisionPrefix'
$filter = $filter.Substring(0,$filter.IndexOf('NPCCellKeyItem jailKey')) + 'throw new NotSupportedException(); }'
$collision = $collision.Substring(0,$collision.IndexOf('if (metaCoin != null)')) + 'throw new NotSupportedException(); }'
$fixture = @"
using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections.Generic;
using HarmonyLib;
namespace EtgMultiplayer {
$($terminal -join "`n")
public struct Vector2 { public float x,y; public Vector2(float left,float top) { x=left; y=top; } }
public class SpeculativeRigidbody {
    public PlayerController player;
    public T GetComponent<T>() where T:class { return player as T; }
}
public class PlayerController { public bool IsGhost; }
class GameManager {
    public static GameManager Instance=new GameManager(); public bool IsFoyer, IsLoadingLevel;
    public PlayerController PrimaryPlayer=new PlayerController();
}
class ArkController { public static bool IsResettingPlayers; }
class PickupMover {} class DebrisObject {} class Renderer {} class tk2dBaseSprite {} struct PeerHandle {}
public class PickupObject { public bool IsBeingSold; public int GetInstanceID() { return 91; } }
class KeyBulletPickup:PickupObject { public bool IsRatKey; }
public class CurrencyPickup:PickupObject {
    public bool IsMetaCurrency=true; public Vector2 position; public CurrencyPickup transform { get { return this; } }
    bool m_hasBeenPickedUp;
    public bool Latched { get { return m_hasBeenPickedUp; } }
    public int native;
    public void Touch(PlayerController player) {
        if (Latched) return;
        m_hasBeenPickedUp=true; Pickup(player);
    }
    [MethodImpl(MethodImplOptions.NoInlining)] public void Pickup(PlayerController player) { native++; }
}
class EtgMultiplayerCurrencyState { $($state -join "`n") }
class NpcGiverReceipt { public PickupObject item; public bool filterSeen, rejectedBeforeNative; }
class NpcPersonalRewardSource { public Guid owner; public PlayerController player; }
public class EtgMultiplayerPlugin {
    static EtgMultiplayerPlugin Instance; static FieldInfo KeyPickedUpField;
    bool IsClient, applyingPickupGrant, sessionStarted=true, pendingStartSeen, ClientRecoveryBlocked, CheckpointLocalBlocked;
    int mySlot=1, myFloor=2, hostFloorCounter=2; float followLoadTimer=-1; object clientLoadingFloor;
    NpcGiverReceipt npcGiving; EtgMultiplayerPlugin npcInteractionTail { get { return this; } }
    bool IsCoopDown(int slot) { return false; }
    bool ContainsAnnouncedCoin(int id) { return false; }
    bool CanUseLocalNpc(PlayerController player) { return false; }
    NpcPersonalRewardSource NpcPersonalSource(PickupObject pickup) { return null; }
    bool SharedKeysActive;
    readonly HashSet<int> retiredPickupObjects = new HashSet<int>();
    bool IsOrdinarySharedKey(PickupObject pickup) { return false; }
    void ClaimNpcPersonalKey(KeyBulletPickup key,NpcPersonalRewardSource source) { throw new Exception("coin claimed as key"); }
    void AuthorizeNpcNestedPickup(PickupObject pickup,PlayerController player,ref bool admitted) { throw new Exception(); }
    void FilterAuthorizedNpcPickup(PickupObject pickup,PlayerController player,ref bool handled) {}
    void NpcRewardPickupGate(PickupObject pickup,ref bool blocked) {}
    int CoinWirePickupId(CurrencyPickup pickup) { return 1; }
    void ObserveWorldCoin(CurrencyPickup pickup) { throw new Exception("unexpected unmapped pickup"); }
    int claims, grants;
    void BeginLocalCoinClaim(WorldCoin coin,PlayerController player) { claims++; }
    void GrantPersonalCoinReturn(WorldCoin coin,int slot,uint token,PeerHandle source) { throw new Exception(); }
    void GrantTeamIncome(WorldCoin coin,int slot,uint token,PeerHandle source) { grants++; }
    static bool IsFinite(float value) { return !float.IsInfinity(value) && !float.IsNaN(value); }
    void LogBoth(string text) { if (text.Contains("failed")) throw new Exception(text); }
    $($coin -join "`n")
    $starter
    $equipment
    $filter
    $decision
    $collision
    internal class Port {
        public const int CoinSpawnPacketSize=38; public int LocalFloor=2, HostFloor=2;
        public const byte CoinPhaseGrounded=1; public const float Now=1, PersonalLifespan=1;
        public bool IsClient=true;
        public EtgMultiplayerCurrencyState State=Instance.currencyState;
        public bool AcceptPacket(ref byte[] packet) { return true; }
        public static bool Finite(float value) { return IsFinite(value); }
        public CurrencyPickup PickupFromWire(ushort id) { return new CurrencyPickup(); }
        public void CompleteAdopted(uint id) {}
        public void RequestBaseline(string reason) { throw new Exception(reason); }
    }
    static void CreateCoinReplica(Port port,WorldCoin coin,CurrencyPickup template) {
        coin.pickup=template; coin.isMeta=true; port.State.coinIdByObject.Add(template.GetInstanceID(),coin.coinId);
    }
    static void FollowCoinWirePose(EtgMultiplayerCurrencyState state,WorldCoin coin,Vector2 position) { coin.position=position; }
    $spawn
    void Replay(uint revision) {
        byte[] packet=new byte[Port.CoinSpawnPacketSize]; packet[6]=19; packet[10]=5; packet[12]=1;
        BitConverter.GetBytes(revision).CopyTo(packet,22); HandleCoinSpawn(new Port(),packet);
    }
    static readonly PlayerController player=GameManager.Instance.PrimaryPlayer;
    static int failures;
    string label;
    void Check(bool ok,string reason) { if (!ok) { failures++; Console.Error.WriteLine(label+": "+reason); } }
    WorldCoin Map(bool client,string scenario) {
        Instance=this; IsClient=client; label=(client?"client ":"host ")+scenario;
        if (client) Replay(1);
        else {
            currencyState.worldCoins.Add(19,new WorldCoin { coinId=19,phase=CoinPhaseGrounded,floor=2,isMeta=true,pickup=new CurrencyPickup() });
            currencyState.coinIdByObject.Add(91,19); currencyState.coinTerminals.MarkGrounded(19,1);
        }
        return currencyState.worldCoins[19];
    }
    bool Uncollected(WorldCoin world,CurrencyPickup pickup) {
        return currencyState.worldCoins.Count==1 && currencyState.worldCoins[19]==world && world.pickup==pickup && !world.localCollectedMeta
            && currencyState.coinIdByObject.Count==1 && currencyState.coinIdByObject[91]==19
            && currencyState.localCollectedMetaCoins.Count==0 && currencyState.metaCoinsCollectedNative==0 && currencyState.metaCoinErrors==0;
    }
    void Reject(bool client,bool recovery) {
        var world=Map(client,recovery?"recovery predicate":"checkpoint predicate"); var pickup=world.pickup;
        ClientRecoveryBlocked=recovery; CheckpointLocalBlocked=!recovery;
        for (int attempt=1;attempt<=2;attempt++) {
            Check(WorldConsumableCollisionPrefix(pickup,new SpeculativeRigidbody { player=player }),"collision unexpectedly blocked");
            npcGiving=new NpcGiverReceipt { item=pickup }; pickup.Touch(player);
            Check(npcGiving.filterSeen && npcGiving.rejectedBeforeNative && !pickup.Latched && pickup.native==0,"veto/latch "+attempt);
            Check(Uncollected(world,pickup) && !currencyState.coinTerminals.IsTerminal(19),"veto "+attempt+" receipts="+currencyState.metaCoinsCollectedNative+" mappings="+currencyState.coinIdByObject.Count);
        }
        if (client) { Replay(2); Check(world.revision==2 && Uncollected(world,pickup),"denied replica lost during resend"); }
        ClientRecoveryBlocked=CheckpointLocalBlocked=false; pickup.Touch(player); pickup.Touch(player);
        Check(pickup.native==1 && pickup.Latched && world.localCollectedMeta && world.pickup==null && currencyState.coinIdByObject.Count==0
            && currencyState.metaCoinsCollectedNative==1 && currencyState.localCollectedMetaCoins.SetEquals(new uint[]{19})
            && !currencyState.coinTerminals.IsTerminal(19) && claims+grants==0,"release once");
        if (client) {
            Replay(3); Check(currencyState.worldCoins.Count==0 && currencyState.coinIdByObject.Count==0,"late replica recreated");
        } else Check(currencyState.worldCoins[19]==world && MetaCoinRules.ShouldAllowHostSpawnResend(world.isMeta,world.pickup!=null),"host survivor");
    }
    void Controls(bool client) {
        var world=Map(client,"ghost/ordinary"); var pickup=world.pickup;
        var ghost=new PlayerController { IsGhost=true };
        Check(!WorldConsumableCollisionPrefix(pickup,new SpeculativeRigidbody { player=ghost }) && !pickup.Latched,"ghost collision");
        pickup.Touch(ghost);
        Check(!pickup.Latched && Uncollected(world,pickup) && currencyState.coinIncomeProgress.MetaGhostTouches==1,"remote native touch");
        world.isMeta=pickup.IsMetaCurrency=false; pickup.Touch(player);
        Check(pickup.native==1 && Uncollected(world,pickup) && (client?claims==1 && grants==0:grants==1 && claims==0),"ordinary claim/grant");
    }
    void Terminal(bool client) {
        var world=Map(client,"terminal"); var pickup=world.pickup;
        currencyState.coinTerminals.MarkTerminal(19,CoinTerminalState.Collected,1); pickup.Touch(player);
        Check(pickup.native==1 && currencyState.coinTerminals.IsTerminal(19) && Uncollected(world,pickup),"terminal receipt");
        if (client) {
            currencyState.worldCoins.Clear(); currencyState.coinIdByObject.Clear(); Replay(3);
            Check(currencyState.coinTerminalStaleRejects==1 && currencyState.worldCoins.Count==0,"terminal replay");
        }
    }
    public static int Run(string order) {
        var harmony=new Harmony("fixture.coin.order"); var target=typeof(CurrencyPickup).GetMethod("Pickup");
        var hooks=typeof(EtgMultiplayerPlugin);
        Action equipment=()=>harmony.Patch(target,prefix:new HarmonyMethod(hooks,"EquipmentPickupPrefix"));
        if (order=="equipment-first") equipment();
        harmony.Patch(target,prefix:new HarmonyMethod(hooks,"CurrencyPickupPrefix"),postfix:new HarmonyMethod(hooks,"CurrencyPickupPostfix"));
        if (order=="currency-first") equipment();
        var patches=Harmony.GetPatchInfo(target);
        if (patches.Prefixes.Count!=2 || patches.Postfixes.Count!=1 || patches.Prefixes[0].PatchMethod.Name!=(order=="equipment-first"?"EquipmentPickupPrefix":"CurrencyPickupPrefix")) throw new Exception("patch order");
        foreach (bool client in new[]{false,true}) {
            foreach (bool recovery in new[]{true,false}) new EtgMultiplayerPlugin().Reject(client,recovery);
            new EtgMultiplayerPlugin().Controls(client); new EtgMultiplayerPlugin().Terminal(client);
        }
        Console.WriteLine(order+" failures="+failures); return failures;
    }
}
class Entry {
    public static int Main(string[] args) {
        AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs request) {
            string file=Path.Combine(args[0],new AssemblyName(request.Name).Name+".dll");
            return File.Exists(file)?Assembly.LoadFrom(file):null;
        };
        try { return EtgMultiplayerPlugin.Run(args[1]); } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
    }
}
}
"@
$scratch = [IO.Directory]::CreateTempSubdirectory('meta-pickup-').FullName
$source = Join-Path $scratch 'Pickup.cs'
$exe = Join-Path $scratch 'Pickup.exe'
try {
    [IO.File]::WriteAllText($source,$fixture)
    $files = 'PersonalCoinRules','CoinAnnounceRingRules','CoinIncomeProgressCore','MetaCoinRules' | ForEach-Object { Join-Path $economy "EtgMultiplayer$_.cs" }
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /langversion:5 /nowarn:0649 "/out:$exe" "/reference:$harmony" $source @files
    if ($LASTEXITCODE) { throw 'Pickup compilation failed' }
    $failed = foreach ($order in 'equipment-first','currency-first') {
        & $exe $CoreDir $order | Out-Host
        if ($LASTEXITCODE) { $order }
    }
    if ($failed) { throw "Pickup failures: $failed" }
} finally {
    [IO.File]::Delete($source)
    [IO.File]::Delete($exe)
    [IO.Directory]::Delete($scratch,$false)
}
