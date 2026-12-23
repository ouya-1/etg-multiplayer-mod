#requires -Version 7
# C# 5, in memory. Only real presentation/ledger source and deterministic native/transport doubles.
$ErrorActionPreference = 'Stop'
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$root = Join-Path ((Join-Path $PSScriptRoot '../../..')) 'src'
$economy = 'Gameplay/ItemsAndOther/Economy'
$loot = 'Gameplay/ItemsAndOther/Loot'
$parse = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Read-Source($path) { [IO.File]::ReadAllText((Join-Path $root $path)) }
function Tree([string]$body,[string]$name) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($body,$parse,$name) }
$cache = @{}
function Top($file,$name='EtgMultiplayerPlugin') {
    if (!$cache.ContainsKey($file)) { $cache[$file] = (Tree (Read-Source $file) $file).GetRoot() }
    $nodes = @($cache[$file].Members.Members | Where-Object { $_.Identifier.ValueText -ceq $name -and $_.Parent.Name.ToString() -ceq 'EtgMultiplayer' })
    if ($nodes.Count -ne 1) { throw "Expected one EtgMultiplayer.$name in $file" }
    $nodes[0]
}
function Find-Member($type,[string]$name) {
    $members = @($type.Members | Where-Object { $null -eq $_.ExplicitInterfaceSpecifier -and
        ($_.Identifier.ValueText -ceq $name -or $_.Declaration.Variables.Identifier.ValueText -ccontains $name) })
    if ($members.Count -ne 1) { throw "Expected one $($type.Identifier).$name" }
    $members[0]
}
function Select-Members($type,[string]$names) {
    foreach ($name in $names.Split(' ',[StringSplitOptions]::RemoveEmptyEntries)) { (Find-Member $type $name).ToString() }
}
# Native substitutes keep the actual method signature from its owning partial; the body has no I/O.
function Edge($path,$name,$body) {
    $m = Find-Member (Top $path) $name
    return "$($m.Modifiers) $($m.ReturnType) $($m.Identifier)$($m.ParameterList) { $body }"
}
$leafPath = "$economy/EtgMultiplayerCurrencyWorldView.cs"
$adapterPath = "$loot/EtgMultiplayerPickupState.cs"
$leafText = Read-Source $leafPath
$worldType = Top $leafPath WorldCoinPresentation
if ($worldType.Modifiers.ToString() -cne 'internal static' -or $leafText -match 'partial\s+class\s+EtgMultiplayerPlugin') { throw 'world view must be standalone' }
$adapter = Top $adapterPath
$entries = 'ObserveWorldCoin CoinWirePickupId CoinPickupFromWire ContainsAnnouncedCoin RegisterHostWorldCoin HandleCoinSpawn FollowCoinWirePose HandleCoinRemove CreateCoinReplica DestroyCoinReplica CoinPickupEventName PersonalCoinPickupEventName TryPlayCoinAudio StartCoinFlight CoinCollectorPosition RetireCoinView TryExpireWorldCoin ResendGroundedCoinSpawns'
$adapterMembers = (Select-Members $adapter ("WorldCoinViewPort " + $entries)) -join [Environment]::NewLine
$adapterImports = $cache[$adapterPath].Usings.ToFullString()
$adapterUnit = "$adapterImports namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $adapterMembers } }"
$currencyPath = "$economy/EtgMultiplayerCurrency.cs"
$currency = Top $currencyPath
$statePath = "$economy/EtgMultiplayerCurrencyState.cs"
$state = Top $statePath EtgMultiplayerCurrencyState
$stateFields = 'worldCoins coinIdByObject announcedCoins rejectedCoinObjects pendingAnnounceSendQueue personalSpawnedCoinIds localCollectedMetaCoins pendingCoinExpirations coinFlights coinRegistration incomeLedger coinTerminals coinIncomeProgress nextCoinId nextPersonalCoinSeq localCoinSourceEventId lastCoinSoundAt coinSpawnResendIds coinSpawnResendAt coinSpawnsObserved coinObserveEntryLog metaReplicasMade coinTerminalStaleRejects coinSpawnResends'
$selectedState = (Select-Members $state $stateFields) -join [Environment]::NewLine
$stateUnit = $cache[$statePath].Usings.ToFullString() + "namespace EtgMultiplayer { internal sealed partial class EtgMultiplayerCurrencyState { $selectedState } }"
$worldLoot = 'World/EtgMultiplayerWorldLoot.cs'
$pickups = Top "$loot/EtgMultiplayerPickups.cs"
$peer = Find-Member (Top 'Session/EtgMultiplayerModNetworkHeartbeat.cs') Peer
$realOwner = @(
    Select-Members $currency 'WorldCoin CoinFlight AnnouncedCoin currencyState CoinSpawnPacketSize CoinRemovePacketSize CoinPhaseGrounded CoinPhaseExpired CoinAnnounceRetrySeconds CoinWirePoseDeadZone CoinWirePoseDeadZoneSq CoinAudioThrottleSeconds CoinSpawnResendSeconds CoinSpawnResendWindowSeconds CoinSpawnResendBudget'
    Select-Members (Top 'Session/EtgMultiplayerSessionAuthorityAccess.cs') 'sessionAuthority sessionStarted hosting hostFloorCounter mySlot myFloor'
    Select-Members $pickups 'pickupsLocalState spawningSharedPickup pendingLocalDrops netPickupsByObject'
    'private sealed class PickupsLocalState { ' + (Select-Members (Find-Member $pickups PickupsLocalState) 'spawn') + ' }'
    'internal sealed class Peer { ' + ((Select-Members $peer 'hasPos netPos') -join ' ') + ' }'
    Select-Members (Top 'Session/EtgMultiplayerSession.cs') 'remotePlayers'
    Select-Members (Top 'Session/EtgMultiplayerSessionAuthorityAccess.cs') 'pickupWireMap recoveryReadiness'
    Select-Members (Top 'World/EtgMultiplayerNpcCoopFixes.cs') 'coinBaselineDeliveries'
    Select-Members (Top $worldLoot) 'personalWalletCoinDepth groundLootTracePath groundLootTraceLines IsLoadingLevelForCoins'
    Select-Members (Top 'Gameplay/Combat/EtgMultiplayerCombat.cs') 'IsFinite'
    Edge $worldLoot 'SweepTrace' 'traces++;'
    Edge 'Diagnostics/EtgMultiplayerPerfSwitches.cs' 'LogBoth' 'logs++;'
    Edge "$loot/EtgMultiplayerPersonalLootDedup.cs" 'AcceptCoinPacket' 'return packet != null && accept;'
    Edge 'World/EtgMultiplayerNpcCoopFixes.cs' 'TryAdvanceHostCoinCut' 'cuts++; return false;'
    Edge 'World/EtgMultiplayerNpcPersonalRewards.cs' 'RecordHostRecentTeamMint' 'teamMints++;'
    Edge $currencyPath 'BuildCoinSpawn' 'lastSent = coin; return BitConverter.GetBytes(coin.coinId);'
    Edge 'World/EtgMultiplayerWorld.cs' 'BroadcastWorldPacket' 'published++; return true;'
    Edge 'World/EtgMultiplayerNpcPersonalRewards.cs' 'TryCompleteAdoptedCoinsForId' 'adopts++;'
    Edge 'World/EtgMultiplayerShopStealable.cs' 'RequestIncomeBaseline' 'requested = reason;'
    Edge $currencyPath 'HostAnnounceCoinRemoval' 'announcedRemoval = coinId;'
    Edge "$economy/EtgMultiplayerCoinAttract.cs" 'CoinAttractRoomAt' 'return position.x < 8f ? roomA : roomB;'
) -join [Environment]::NewLine
$key = (Top 'Networking/EtgMultiplayerProtocol.cs' WireSessionKey).ToString()
$realTrees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
foreach ($file in @('Networking/CoinWire.cs',"$economy/EtgMultiplayerIncome.cs","$economy/EtgMultiplayerCoinIncomeProgressCore.cs",
    "$economy/EtgMultiplayerMetaCoinRules.cs","$economy/EtgMultiplayerPersonalCoinRules.cs","$economy/EtgMultiplayerCoinRegistrationCore.cs",
    "$economy/EtgMultiplayerCoinAnnounceRingRules.cs","$economy/EtgMultiplayerIncomeBaselineGateCore.cs",
    "$loot/EtgMultiplayerSharedPickupSpawnScopeCore.cs",'Session/EtgMultiplayerSessionAuthorityCore.cs')) {
    $realTrees.Add((Tree (Read-Source $file) $file))
}
$realTrees.Add((Tree $stateUnit 'state.selected.cs'))
$realTrees.Add((Tree $adapterUnit 'adapters.selected.cs'))
$realTrees.Add((Tree ("using System; namespace EtgMultiplayer { $key }") 'WireSessionKey.selected.cs'))
$realTrees.Add((Tree ("using System; using UnityEngine; using Dungeonator; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { $realOwner } }") 'edges.selected.cs'))
$native = @'
using System;
using System.Collections.Generic;
using UnityEngine;

namespace UnityEngine {
    public class Object {
        internal bool dead;
        public static Action<GameObject> OnDestroy;
        static bool Missing(Object o) { return ReferenceEquals(o,null) || o.dead; }
        public static bool operator ==(Object a,Object b) { return ReferenceEquals(a,b) || (Missing(a) && Missing(b)); }
        public static bool operator !=(Object a,Object b) { return !(a==b); }
        public override bool Equals(object o) { return ReferenceEquals(this,o); }
        public override int GetHashCode() { return base.GetHashCode(); }
        public static void Destroy(Object o) {
            GameObject g=(GameObject)o; if(OnDestroy!=null) OnDestroy(g);
            g.destroys++; g.dead=true; if(!ReferenceEquals(g.pickup,null)) g.pickup.dead=true;
        }
    }
    public struct Vector2 {
        public float x,y; public Vector2(float x,float y){this.x=x;this.y=y;}
        public float sqrMagnitude {get{return x*x+y*y;}}
        public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);}
    }
    public struct Vector3 {
        public float x,y,z; public Vector3(float x,float y,float z){this.x=x;this.y=y;this.z=z;}
        public static Vector3 zero {get{return new Vector3();}}
        public static implicit operator Vector2(Vector3 v){return new Vector2(v.x,v.y);}
    }
    public struct Quaternion {public static Quaternion identity {get{return new Quaternion();}}}
    public struct Color {public int value;public static Color white {get{return new Color{value=1};}}}
    public class Transform {public Vector3 position;}
    public class Renderer {public bool enabled;}
    public class GameObject : Object {
        public CurrencyPickup pickup; public DebrisObject debris; public PickupMover mover;
        public int destroys;
        public T GetComponent<T>() where T:class {
            if(typeof(T)==typeof(CurrencyPickup))return pickup as T;
            if(typeof(T)==typeof(DebrisObject))return debris as T;
            return mover as T;
        }
    }
    public static class Mathf {public static int Clamp(int value,int min,int max){return Math.Min(max,Math.Max(value,min));}}
    public static class Time {public static float unscaledTime;}
}
namespace BepInEx {
    public static class FixtureComponentExtensions {
        public static DebrisT GetOrAddComponent<DebrisT>(this GameObject go) where DebrisT:class {
            if(go.debris==null)go.debris=new DebrisObject{go=go};
            return go.debris as DebrisT;
        }
    }
}
namespace Dungeonator { public class RoomHandler {} }
public class PickupMover {public bool enabled=true;}
public class tk2dBaseSprite {public Color color;}
public class SpeculativeRigidbody {public int resets;public void Reinitialize(){resets++;}}
public class EphemeralObject {public enum EphemeralPriority {Critical=7}}
public class DebrisObject {
    public static Action<GameObject> OnTrigger;
    public GameObject go; public bool Static,shouldUseSRBMotion,canRotate=true;
    public float angularVelocity=3f,height; public EphemeralObject.EphemeralPriority Priority;public Vector3 speed;
    public void Trigger(Vector3 velocity,float drop){speed=velocity;height=drop;if(OnTrigger!=null)OnTrigger(go);}
}
public class CurrencyPickup : UnityEngine.Object {
    static int nextId; public int id=++nextId,PickupObjectId,currencyValue; public bool IsMetaCurrency,PreventPickup;
    public GameObject gameObject; public Transform transform=new Transform();public Renderer renderer=new Renderer();
    public tk2dBaseSprite sprite=new tk2dBaseSprite(); public SpeculativeRigidbody specRigidbody=new SpeculativeRigidbody();
    public DebrisObject debris {get{return gameObject.debris;}}
    public CurrencyPickup(){gameObject=new GameObject{pickup=this,mover=new PickupMover()};}
    public int GetInstanceID(){return id;} public T GetComponent<T>() where T:class {return gameObject.GetComponent<T>();}
}
public class PlayerController {public Transform transform=new Transform();}
public class GameManager {public static GameManager Instance=new GameManager();public bool IsFoyer,IsLoadingLevel;public PlayerController PrimaryPlayer;}
public static class BankBagItem {public static float cachedCoinLifespan=8f;}
public static class PickupObjectDatabase {
    public static bool HasInstance=true; public static Dictionary<int,object> items=new Dictionary<int,object>();
    public static object GetById(int id){object o;return items.TryGetValue(id,out o)?o:null;}
}
public static class SpawnManager {
    public static Action<CurrencyPickup> OnSpawn; public static bool empty,fail;
    public static int count; public static GameObject last;
    public static GameObject SpawnDebris(GameObject template,Vector3 pos,Quaternion rotation) {
        count++;if(fail)throw new InvalidOperationException("native spawn");
        if(empty){last=new GameObject();return last;}
        CurrencyPickup t=template.pickup, p=new CurrencyPickup{PickupObjectId=t.PickupObjectId,currencyValue=t.currencyValue,IsMetaCurrency=t.IsMetaCurrency};
        p.transform.position=pos; last=p.gameObject; if(OnSpawn!=null)OnSpawn(p); return last;
    }
}
public static class AkSoundEngine {
    public static int count; public static string last; public static bool fail;
    public static uint PostEvent(string name,GameObject target){count++;last=name;if(fail)throw new InvalidOperationException("native audio");return 1;}
}
namespace EtgMultiplayer {
    internal class CompatPickupWireMap {
        internal int ToWirePickupId(int localId,bool gunOnly=false){return localId+1000;}
        internal int FromWirePickupId(int wireId,bool gunOnly=false){return wireId-1000;}
    }
    public sealed class RecoveryReadiness {
        public bool GameplayAllowed=true; public string cancellation;
        public void CancelInstall(string reason){cancellation=reason;GameplayAllowed=false;}
    }
}
'@
$realTrees.Add((Tree $native 'native.fixture.cs'))
$cases = @'
using System;
using System.Collections.Generic;
using Dungeonator;
using UnityEngine;
namespace EtgMultiplayer {
    public partial class EtgMultiplayerPlugin {
        private sealed class NetPickup {} private sealed class LocalDrop {} private sealed class CoinBaselineDelivery {}
        bool IsClient,accept=true,pendingStartSeen; float followLoadTimer=-1; object clientLoadingFloor;
        int cuts,teamMints,published,adopts,logs; static int traces; WorldCoin lastSent;
        string requested; uint announcedRemoval; static RoomHandler roomA=new RoomHandler(),roomB=new RoomHandler();
        static int checks;
        static void Check(bool value,string name){ if(!value)throw new InvalidOperationException(name); checks++; }
        static CurrencyPickup Coin(int id,int value,bool meta=false) {return new CurrencyPickup{PickupObjectId=id,currencyValue=value,IsMetaCurrency=meta};}
        static EtgMultiplayerPlugin Actor(bool client) {
            EtgMultiplayerPlugin p=new EtgMultiplayerPlugin(); p.IsClient=client;
            if(client){p.sessionAuthority.PrepareJoin();p.sessionAuthority.AssignSlot(2);p.sessionAuthority.PublishSessionStart();}
            else p.sessionAuthority.RestoreHost();
            p.sessionAuthority.PublishClientFloor(5);p.sessionAuthority.PublishHostFloor(5);p.pickupWireMap=new CompatPickupWireMap();
            return p;
        }
        static byte[] Spawn(uint id,uint rev,ushort local,int amount,float x,uint ordinal=0) {
            byte[] b=new byte[38]; b[4]=0x40;
            BitConverter.GetBytes(id).CopyTo(b,6);BitConverter.GetBytes((ushort)(local+1000)).CopyTo(b,10);
            BitConverter.GetBytes((ushort)amount).CopyTo(b,12);BitConverter.GetBytes(x).CopyTo(b,14);
            BitConverter.GetBytes(3f).CopyTo(b,18);BitConverter.GetBytes(rev).CopyTo(b,22);
            BitConverter.GetBytes(41UL).CopyTo(b,26);BitConverter.GetBytes(ordinal).CopyTo(b,34);return b;
        }
        static byte[] Remove(uint id,uint rev,byte phase) {
            byte[] b=new byte[15]; b[4]=0x43;BitConverter.GetBytes(id).CopyTo(b,6);b[10]=phase;BitConverter.GetBytes(rev).CopyTo(b,11);return b;
        }

        static void Observations() {
            EtgMultiplayerPlugin h=Actor(false);var s=h.currencyState;var plain=Coin(68,20000);
            h.sessionAuthority.RetireRunFlags(); h.ObserveWorldCoin(plain);Check(s.coinSpawnsObserved==0,"not started");
            h.sessionAuthority.RestoreHost(); GameManager.Instance.IsFoyer=true;h.ObserveWorldCoin(plain);
            GameManager.Instance.IsFoyer=false;GameManager.Instance.IsLoadingLevel=true;h.ObserveWorldCoin(plain);GameManager.Instance.IsLoadingLevel=false;
            h.pickupsLocalState.spawn.Enter();h.ObserveWorldCoin(plain);h.pickupsLocalState.spawn.Restore(false);
            Check(s.coinSpawnsObserved==0 && s.worldCoins.Count==0,"world transition and nested spawn");
            h.pendingLocalDrops.Add(plain.id,new LocalDrop());h.ObserveWorldCoin(plain);h.pendingLocalDrops.Clear();
            h.netPickupsByObject.Add(plain.id,new NetPickup());h.ObserveWorldCoin(plain);h.netPickupsByObject.Clear();
            s.rejectedCoinObjects.Add(plain.id);h.ObserveWorldCoin(plain);s.rejectedCoinObjects.Clear();
            Check(s.coinSpawnsObserved==0,"foreign or rejected pickup");
            h.ObserveWorldCoin(plain);var w=s.worldCoins[1];
            Check(w.amount==10000 && w.personalOwnerSlot==-1 && w.ordinal==0 && !w.isMeta && h.teamMints==1,"team mint classification");
            Check(w.floor==5 && w.phase==CoinPhaseGrounded && w.revision==s.coinTerminals.RevisionOf(1) && w.sourceEventId==1,"host identity");
            Check(h.lastSent==w && s.coinIdByObject[plain.id]==1 && s.nextCoinId==2 && s.incomeLedger.CommitSeq==0,"publish without granting");
            h.ObserveWorldCoin(plain);Check(s.coinSpawnsObserved==1 && s.worldCoins.Count==1 && h.published==1,"duplicate observation");

            personalWalletCoinDepth=1;var personal=Coin(70,5);h.ObserveWorldCoin(personal);WorldCoin wp=s.worldCoins[2];
            Check(wp.personalOwnerSlot==0 && wp.personalLocalNative && wp.personalMoverDisabled && !wp.cachedMover.enabled,"personal native mover");
            Check(wp.ordinal==PersonalCoinRules.EncodePersonalOrdinal(0,1) && wp.personalLifespan==8 && s.personalSpawnedCoinIds.Contains(personal.id),"personal ordinal and expiry");
            var meta=Coin(500,1,true);h.ObserveWorldCoin(meta);var wm=s.worldCoins[3];
            Check(wm.isMeta && wm.personalOwnerSlot==-1 && wm.ordinal==0 && !s.personalSpawnedCoinIds.Contains(meta.id),"meta never personal");
            personalWalletCoinDepth=0;
            Check(h.teamMints==1 && s.coinRegistration.MetaRegistered==1 && s.coinRegistration.PersonalRegistered==1,"three ledger paths separate");
            h.ObserveWorldCoin(Coin(999,2));Check(s.worldCoins.Count==3 && h.published==3 && s.incomeLedger.NextSourceEventId==4,"unmapped host coin");
            var isolated=Actor(false);Check(isolated.currencyState.worldCoins.Count==0 && isolated.currencyState.nextCoinId==1,"per instance state");

            EtgMultiplayerPlugin c=Actor(true);var cs=c.currencyState;var spill=Coin(70,-8);
            c.pendingStartSeen=true;c.ObserveWorldCoin(spill);c.pendingStartSeen=false;c.followLoadTimer=0f;c.ObserveWorldCoin(spill);c.followLoadTimer=-1f;
            c.clientLoadingFloor=new object();c.ObserveWorldCoin(spill);c.clientLoadingFloor=null;
            Check(cs.coinSpawnsObserved==0,"client floor pending");
            cs.personalSpawnedCoinIds.Add(spill.id);c.ObserveWorldCoin(spill);c.ObserveWorldCoin(spill);
            var a=cs.announcedCoins[1];Check(cs.announcedCoins.Count==1 && cs.pendingAnnounceSendQueue.Count==1 && spill.PreventPickup,"client duplicate held");
            Check(a.personalOwnerSlot==2 && a.ordinal==PersonalCoinRules.EncodePersonalOrdinal(2,1) && a.amount==0 && a.pickupObjectId==1070,"client spill wire value");
            Check(a.token==1 && a.sourceEventId==1 && a.initialSendPending && a.nextAttemptAt==Time.unscaledTime+1 && cs.worldCoins.Count==0 && c.published==0,"announce not grant");
            personalWalletCoinDepth=1;var clientMeta=Coin(500,1,true);c.ObserveWorldCoin(clientMeta);personalWalletCoinDepth=0;
            Check(cs.announcedCoins[2].personalOwnerSlot==-1 && cs.announcedCoins[2].ordinal==0 && !cs.personalSpawnedCoinIds.Contains(clientMeta.id),"client meta owner excluded");
            c.ObserveWorldCoin(Coin(999,1));Check(cs.announcedCoins.Count==2 && cs.incomeLedger.CommitSeq==0,"unmapped client not queued");

            var full=Actor(false);for(int i=0;i<4096;i++) full.RegisterHostWorldCoin(Coin(68,1),new Vector2());
            Check(full.currencyState.worldCoins.Count==4096 && full.currencyState.coinTerminals.Count==4096 && full.cuts==4096,"4096 admitted");
            full.RegisterHostWorldCoin(Coin(68,1),new Vector2());
            Check(full.cuts==4096 && full.published==4096 && full.currencyState.nextCoinId==4097 &&
                full.currencyState.coinRegistration.SourceMisses==1 && full.currencyState.coinIncomeProgress.CoinTerminalCapacityHolds==0,"4097 rejected at world bound");
        }

        static void Replicas() {
            var c=Actor(true);var s=c.currencyState;int duringSpawn=0,duringDrop=0;
            SpawnManager.OnSpawn=delegate(CurrencyPickup incoming) {
                if(!c.spawningSharedPickup)throw new InvalidOperationException("native spawn outside guard");
                duringSpawn++;c.ObserveWorldCoin(incoming);
            };
            DebrisObject.OnTrigger=delegate(GameObject g) {
                if(c.spawningSharedPickup || !s.coinIdByObject.ContainsKey(g.pickup.id))throw new InvalidOperationException("register before trigger");
                duringDrop++;c.ObserveWorldCoin(g.pickup);
            };
            c.HandleCoinSpawn(Spawn(0,10,68,1,1));c.HandleCoinSpawn(Spawn(8,0,68,1,1));c.HandleCoinSpawn(Spawn(8,10,68,1,float.NaN));
            c.accept=false;c.HandleCoinSpawn(Spawn(8,10,68,1,1));c.accept=true;c.HandleCoinSpawn(new byte[37]);
            s.coinTerminals.CutRevision=10;c.HandleCoinSpawn(Spawn(8,10,68,1,1));s.coinTerminals.CutRevision=0;
            c.HandleCoinSpawn(Spawn(8,10,999,1,1));Check(s.worldCoins.Count==0 && s.coinTerminalStaleRejects==4 && SpawnManager.count==0,"rejected input before native spawn");
            s.localCollectedMetaCoins.Add(7);c.HandleCoinSpawn(Spawn(7,10,500,1,1));Check(!s.worldCoins.ContainsKey(7),"collected meta remains suppressed");
            uint tag=PersonalCoinRules.EncodePersonalOrdinal(2,12);c.HandleCoinSpawn(Spawn(8,10,70,5,1,tag));
            var w=s.worldCoins[8];var q=w.pickup;
            Check(duringSpawn==1 && duringDrop==1 && s.coinSpawnsObserved==0 && s.announcedCoins.Count==0 && c.adopts==1,"both native reentries deduplicate");
            Check(w.personalOwnerSlot==2 && w.ordinal==tag && w.personalLifespan==8 && w.personalExpiresAt==Time.unscaledTime+8 && w.sourceEventId==41,"network personal identity");
            Check(q.currencyValue==5 && q.renderer.enabled && q.sprite.color.value==1 && !q.PreventPickup && !w.cachedMover.enabled,"replica appearance retained");
            Check(w.cachedDebris.shouldUseSRBMotion && !w.cachedDebris.canRotate && w.cachedDebris.height==.05f && w.cachedDebris.Priority==EphemeralObject.EphemeralPriority.Critical,"native motion settings");
            c.HandleCoinSpawn(Spawn(8,10,70,5,6,tag));c.HandleCoinSpawn(Spawn(8,12,70,6,6,tag));c.HandleCoinSpawn(Spawn(8,12,70,5,6,tag+1));
            Check(w.revision==10 && SpawnManager.count==1 && w.position.x==1,"duplicate and mismatched spawn unchanged");
            c.HandleCoinSpawn(Spawn(8,12,70,5,6,tag));Check(w.revision==12 && w.position.x==6 && q.transform.position.x==1,"airborne pose deferred");
            w.cachedDebris.Static=true;c.HandleCoinSpawn(Spawn(8,13,70,5,6,tag));Check(q.transform.position.x==6 && q.specRigidbody.resets==1,"settled replica corrects shown pose");
            c.FollowCoinWirePose(w,new Vector2(6.2f,3));Check(q.transform.position.x==6 && q.specRigidbody.resets==1,"pose dead zone");
            c.StartCoinFlight(8,1);Check(s.coinFlights.Count==1 && s.coinFlights[0].collectorSlot==2,"near personal owner gets flight");
            c.FollowCoinWirePose(w,new Vector2(20,3));Check(q.transform.position.x==6 && w.position.x==20,"flight not dragged");
            GameManager.Instance.PrimaryPlayer=new PlayerController();GameManager.Instance.PrimaryPlayer.transform.position=new Vector3(9,3,0);
            c.StartCoinFlight(8,1);Check(s.coinFlights[1].collectorSlot==1,"different room stays with collector");
            GameManager.Instance.PrimaryPlayer.transform.position=new Vector3(6,15,0);c.StartCoinFlight(8,1);
            Check(s.coinFlights[2].collectorSlot==1,"twelve unit boundary");
            c.HandleCoinRemove(Remove(8,14,0));c.HandleCoinRemove(Remove(8,13,CoinTerminalState.Collected));Check(s.worldCoins.ContainsKey(8) && q.gameObject.destroys==0,"stale or invalid remove");
            IncomeCommit paid;Check(s.incomeLedger.TryCommit(5,8,2,new CoinOrigin(41,tag),13,out paid),"credit seed");
            UnityEngine.Object.OnDestroy=delegate(GameObject go){
                if(s.worldCoins.ContainsKey(8) || s.coinIdByObject.ContainsKey(q.id) || !s.coinTerminals.IsTerminal(8))throw new InvalidOperationException("terminal and maps before destroy");
            };
            c.HandleCoinRemove(Remove(8,14,CoinTerminalState.Collected));c.HandleCoinRemove(Remove(8,14,CoinTerminalState.Collected));
            UnityEngine.Object.OnDestroy=null;c.HandleCoinSpawn(Spawn(8,15,70,5,6,tag));
            Check(!s.worldCoins.ContainsKey(8) && q.gameObject.destroys==1 && s.coinTerminals.CollectedCount==1 && SpawnManager.count==1,"terminal wins duplicate and late spawn");
            Check(s.incomeLedger.CurrentCommit==1 && s.incomeLedger.TotalCommitted==5,"retirement does not pay again");
            c.HandleCoinRemove(Remove(9,22,CoinTerminalState.Expired));c.HandleCoinSpawn(Spawn(9,21,68,1,1));
            Check(s.coinTerminals.IsTerminal(9) && !s.worldCoins.ContainsKey(9) && SpawnManager.count==1,"remove before spawn");
            c.HandleCoinSpawn(Spawn(7,11,500,1,1));s.localCollectedMetaCoins.Clear();c.HandleCoinSpawn(Spawn(7,12,500,1,1));
            Check(s.worldCoins[7].isMeta && s.metaReplicasMade==1 && c.adopts==2,"uncollected meta has own view");
            SpawnManager.OnSpawn=null;DebrisObject.OnTrigger=null;
            SpawnManager.empty=true;c.HandleCoinSpawn(Spawn(12,30,68,1,1));SpawnManager.empty=false;
            Check(SpawnManager.last.destroys==1 && s.worldCoins[12].pickup==null && s.coinRegistration.SourceMisses==1 && !c.spawningSharedPickup,"empty native object cleaned");
            SpawnManager.fail=true;c.pickupsLocalState.spawn.Enter();bool raised=false;
            try{c.CreateCoinReplica(w,Coin(70,5));}catch(InvalidOperationException e){raised=e.Message=="native spawn";}
            Check(raised && c.spawningSharedPickup,"nested failing spawn restores prior true");c.pickupsLocalState.spawn.Restore(false);
            try{c.CreateCoinReplica(w,Coin(70,5));}catch(InvalidOperationException){}
            Check(!c.spawningSharedPickup,"failing spawn restores prior false");SpawnManager.fail=false;
            c.HandleCoinSpawn(Spawn(31,40,68,1,1));while(s.coinTerminals.Count<CoinTerminalLedger.Capacity) {
                uint id=(uint)(10000+s.coinTerminals.Count);s.coinTerminals.MarkGrounded(id,40);
            }
            c.HandleCoinSpawn(Spawn(32,41,68,1,1));Check(!s.worldCoins.ContainsKey(32) && c.requested=="terminal-capacity","spawn waits for terminal capacity");
            s.PublishPair();c.HandleCoinRemove(Remove(33,41,CoinTerminalState.Collected));
            Check(!s.incomeBaselineInstalled && !s.liveCoinsInstalled && c.recoveryReadiness.cancellation=="coin-remove-incomplete" &&
                c.requested=="coin-remove-ledger" && s.coinIncomeProgress.CoinTerminalCapacityHolds==2,"unretained removal requests repair");
        }

        static void RetirementAndAudio() {
            var p=Actor(false);var s=p.currencyState;
            var old=Coin(68,1);p.RegisterHostWorldCoin(old,new Vector2());var first=s.worldCoins[1];
            var replacement=Coin(70,5);replacement.id=old.id;p.RegisterHostWorldCoin(replacement,new Vector2());var second=s.worldCoins[2];
            s.personalSpawnedCoinIds.Add(old.id);s.rejectedCoinObjects.Add(old.id);
            p.RetireCoinView(first);p.RetireCoinView(first);
            uint current;
            Check(s.coinIdByObject.TryGetValue(replacement.id,out current) && current==2 && replacement.gameObject.destroys==0 && old.gameObject.destroys==0,"replacement instance id survives old retirement");
            Check(first.instanceId==0 && ReferenceEquals(first.pickup,null) && first.cachedMover==null && first.cachedDebris==null &&
                first.cachedRenderer==null && first.cachedSprite==null && !s.rejectedCoinObjects.Contains(old.id) && !s.personalSpawnedCoinIds.Contains(old.id),"retired caches cleared");
            second.instanceId=0;Check(p.TryExpireWorldCoin(second,true) && p.announcedRemoval==2 && s.coinTerminals.IsTerminal(2),"expiry terminal announced");
            p.RetireCoinView(second);Check(!s.coinIdByObject.ContainsKey(replacement.id) && replacement.gameObject.destroys==1 && !s.worldCoins.ContainsKey(2) && s.incomeLedger.CommitSeq==0,"owner fallback cleaned once");

            var dead=Coin(68,1);p.RegisterHostWorldCoin(dead,new Vector2());var deadWorld=s.worldCoins[3];dead.dead=true;
            p.RetireCoinView(deadWorld);Check(!s.coinIdByObject.ContainsKey(dead.id) && dead.gameObject.destroys==0,"Unity null still relinquishes mapping");
            var personal=Coin(70,5);p.RegisterHostWorldCoin(personal,new Vector2(),1);var w=s.worldCoins[4];
            Check(p.PersonalCoinPickupEventName(4,w.revision+1,1,5)==CoinPickupEventName(70),"personal pickup sound");
            Check(p.PersonalCoinPickupEventName(99,1,0,1)=="Play_OBJ_coin_small_01" && p.PersonalCoinPickupEventName(99,1,0,50)=="Play_OBJ_coin_large_01" &&
                p.PersonalCoinPickupEventName(99,1,0,2)==null,"remove-first stock denomination fallback");
            ((CurrencyPickup)PickupObjectDatabase.items[74]).currencyValue=5;Check(p.PersonalCoinPickupEventName(99,1,0,5)==null,"ambiguous catalog not guessed");
            Time.unscaledTime=20;p.TryPlayCoinAudio(null,personal.gameObject);p.TryPlayCoinAudio("a",null);p.TryPlayCoinAudio("a",personal.gameObject);
            Time.unscaledTime=20.04f;p.TryPlayCoinAudio("b",personal.gameObject);Check(AkSoundEngine.count==1 && AkSoundEngine.last=="a","audio throttle");
            Time.unscaledTime=21;AkSoundEngine.fail=true;p.TryPlayCoinAudio("b",personal.gameObject);Check(AkSoundEngine.count==2 && s.lastCoinSoundAt==21,"audio failure still throttles");
            p.remotePlayers[3]=new Peer{hasPos=true,netPos=new Vector3(7,8,9)};
            Check(p.CoinCollectorPosition(3,new Vector2()).x==7 && p.CoinCollectorPosition(8,new Vector2(3,2)).x==3,"remote and fallback positions");

            var r=Actor(false);var rs=r.currencyState;Time.unscaledTime=0;for(int i=0;i<35;i++) r.RegisterHostWorldCoin(Coin(68,1),new Vector2());
            r.ResendGroundedCoinSpawns(.6f);Check(rs.coinSpawnResends==0,"resend interval exclusive");
            r.ResendGroundedCoinSpawns(.61f);Check(rs.coinSpawnResends==32 && rs.coinIncomeProgress.CoinSpawnResendAfter==32,"sorted resend budget");
            r.ResendGroundedCoinSpawns(1.3f);Check(rs.coinSpawnResends==64 && rs.coinIncomeProgress.CoinSpawnResendAfter==29 && rs.worldCoins.Count==35,"bounded rotating cursor");
            r.ResendGroundedCoinSpawns(21f);Check(rs.coinSpawnResends==64,"old poses outside repair window");
            rs.worldCoins[32].poseRepairUntil=23f;r.ResendGroundedCoinSpawns(22f);Check(rs.coinSpawnResends==65 && r.lastSent.coinId==32,"pose repair eligibility");

            var pending=Actor(false);var ps=pending.currencyState;for(uint i=100;i<100+CoinTerminalLedger.Capacity;i++) ps.coinTerminals.MarkGrounded(i,1);
            var orphan=new WorldCoin{coinId=7,floor=5};ps.worldCoins[7]=orphan;pending.coinBaselineDeliveries[2]=null;
            Check(!pending.TryExpireWorldCoin(orphan,true) && ps.worldCoins.ContainsKey(7) && ps.pendingCoinExpirations.Contains(7) &&
                pending.coinBaselineDeliveries.Count==0 && pending.announcedRemoval==0,"pending expiry holds metadata and baseline");
        }

        public static int RunWorldCoinCases() {
            PickupObjectDatabase.items[68]=Coin(68,1);PickupObjectDatabase.items[70]=Coin(70,5);
            PickupObjectDatabase.items[74]=Coin(74,50);PickupObjectDatabase.items[500]=Coin(500,1,true);
            Observations();Replicas();RetirementAndAudio();return checks;
        }
    }
}
'@
$realTrees.Add((Tree $cases 'cases.fixture.cs'))
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@(
    foreach ($p in [AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator)) {
        if ([IO.Path]::GetFileName($p) -match '^(System(\..+)?|netstandard|mscorlib)\.dll$') {
            [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($p)
        }
    }
)
$options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary)
function Run-Fixture([string]$world) {
    $units = [Microsoft.CodeAnalysis.SyntaxTree[]]@($realTrees.ToArray(); Tree $world $leafPath)
    $comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create(('WorldCoinView_'+[guid]::NewGuid().ToString('N')),$units,$refs,$options)
    $image = [IO.MemoryStream]::new()
    try {
        $emit = $comp.Emit($image)
        if (!$emit.Success) { throw (($emit.Diagnostics | Where-Object Severity -eq Error) -join [Environment]::NewLine) }
        $assembly = [Reflection.Assembly]::Load($image.ToArray())
        $assembly.GetType('EtgMultiplayer.EtgMultiplayerPlugin',$true).GetMethod('RunWorldCoinCases').Invoke($null,$null)
    } finally { $image.Dispose() }
}
$checked = Run-Fixture $leafText
$mutants = @(
    @('currencyState.coinIdByObject.ContainsKey(coin.GetInstanceID())','false','duplicate observation'),
    @('&& !coin.IsMetaCurrency;',';','meta never personal'),
    @('worldCoins.Count >= 4096','worldCoins.Count > 4096','4097 rejected at world bound'),
    @('currencyState.coinIdByObject[coin.instanceId] = coin.coinId;',';','register before trigger'),
    @(' && owner == coin.coinId) ',') ','replacement instance id survives old retirement')
)
foreach ($m in $mutants) {
    $old=$m[0].TrimEnd(); $new=$m[1].TrimEnd()
    if ([regex]::Matches($leafText,[regex]::Escape($old)).Count -ne 1) { throw "Expected one mutation site: $old" }
    $caught=$null
    try { $null=Run-Fixture ($leafText.Replace($old,$new)) } catch { $caught=$_.Exception.GetBaseException().Message }
    if ($caught -cne $m[2]) { throw "Negative control expected '$($m[2])', got '$caught'" }
}
Write-Output "T3-P3-W17-11 PASS: C#5 scoped runtime checks=$checked; negative controls=$($mutants.Count); native adapters stubbed, no Unity/network."
