#requires -Version 7
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$src = Join-Path $root src
function ReadSrc($name) {
    $files = @(Get-ChildItem -LiteralPath $src -Filter ($name + '.cs') -File -Recurse)
    if ($files.Count -ne 1) { throw "Ambiguous $name" }
    [IO.File]::ReadAllText($files[0].FullName)
}
function Member($s,$prefix) {
    $i=$s.IndexOf($prefix,[StringComparison]::Ordinal)
    if ($i -lt 0) { throw "missing $prefix" }
    $j=$s.IndexOf('{',$i); $d=1
    for ($k=$j+1;$k -lt $s.Length;$k++) {
        if ($s[$k] -eq '{') {$d++} elseif ($s[$k] -eq '}') {$d--;if (!$d) {return $s.Substring($i,$k-$i+1)}}
    }
    throw "unclosed $prefix"
}
$leaf=ReadSrc EtgMultiplayerCurrencyAnnounceRuntime
if ($leaf -match 'partial\s+class\s+EtgMultiplayerPlugin') {throw 'plugin must exit'}
$hostSrc=ReadSrc EtgMultiplayerNpcPersonalRewards
$port=Member $hostSrc 'internal struct CurrencyAnnouncePort'
$forward=$hostSrc.Substring($hostSrc.IndexOf('private void RetireCoinAnnounceWindow('))
$forward=$forward.Substring(0,$forward.IndexOf('[StructLayout('))
$currency=ReadSrc EtgMultiplayerCurrency
$records=@('internal sealed class AnnounceWindow','internal sealed class AnnouncedCoin','internal sealed class WorldCoin','internal struct AnnounceReceipt','internal struct HostRecentTeamMint','internal struct RejectedCoinRef')|ForEach-Object {Member $currency $_}
$ring=Member (ReadSrc EtgMultiplayerCoinAnnounceRingRules) 'internal static class CoinAnnounceRingRules'
$consts=[regex]::Matches($port,'internal const (\w+) (\w+) = EtgMultiplayerPlugin\.\w+;')|ForEach-Object {
    $n=$_.Groups[2].Value
    if ($n -eq 'Magic'){return 'const uint Magic=123;'}; if ($n -eq 'ProtocolRevision'){return 'const byte ProtocolRevision=1;'}
    if ($n -eq 'MaxPeers'){return 'const int MaxPeers=3;'}
    $m=[regex]::Match($currency,"const (?:int|byte|float|uint) $n\s*=\s*[^;]+;")
    if (!$m.Success) {throw "missing constant $n"};$m.Value
}
$code=$leaf+[Environment]::NewLine+(ReadSrc CoinWire)+[Environment]::NewLine+@"
namespace UnityEngine {
 public class Object { public static void Destroy(object o) {} }
 public class Renderer{} public class GameObject {public bool activeInHierarchy=true;}
 public class Transform {public Vector2 position;}
 public struct Vector2 {public float x,y;public Vector2(float a,float b){x=a;y=b;}
 public static Vector2 operator -(Vector2 a,Vector2 b){return new Vector2(a.x-b.x,a.y-b.y);} public float sqrMagnitude {get{return x*x+y*y;}}}
 public static class Mathf {public static int Clamp(int n,int a,int b){return Math.Max(a,Math.Min(n,b));}}
 public static class Time {public static float unscaledTime;}
}
namespace EtgMultiplayer {
 $ring
 public class PeerHandle{} public class PickupMover {public bool enabled;}
 public class tk2dBaseSprite{} public class DebrisObject {public bool Static;}
 public class CurrencyPickup {public int currencyValue;public bool IsMetaCurrency,PreventPickup;public GameObject gameObject=new GameObject(); public Transform transform=new Transform();public DebrisObject debris;
 public int GetInstanceID(){return GetHashCode();}public T GetComponent<T>() where T:class {return null;}}
 public static class BankBagItem {public static float cachedCoinLifespan;}
 public static class PersonalCoinRules {public static bool IsPersonalOrdinal(uint n){return false;}public static uint EncodePersonalOrdinal(int s,uint n){return n;}public static float ResolveLifespanSeconds(float n){return n;}}
 public static class CoinTerminalState {public const byte Grounded=1;}
 internal class Counter {public uint MinUnadoptedCoinToken,NextCoinAnnounceToken=1,CutRevision;public int TeamMintIndex;public ulong Seq;
 public void FinishUnadoptedScan(uint n){MinUnadoptedCoinToken=n;} public void ClearUnadopted(){MinUnadoptedCoinToken=0;}
 public void AdvanceTeamMint(){TeamMintIndex=(TeamMintIndex+1)%64;} public bool IsWakeThrottled(float a,float b){return false;}
 public void RecordHeadWake(float n){}public int RetryStart(int n){return 0;}public void CompleteRetryPass(int a,int b){}
 public void RecordSourceMiss(){}public void RecordMetaRegistration(){}public void RecordPersonalRegistration(){}public void RecordCapacityHold(){}
 public bool TryRegisterGrounded(Counter c,uint n){return true;}public ulong NextSourceEvent(){return ++Seq;}public uint RevisionOf(uint n){return 1;}
 public bool IsTerminal(uint n){return false;}public bool TryGet(uint n,out byte s,out uint r){s=1;r=1;return true;}}
 internal class EtgMultiplayerCurrencyState {
 public Counter coinTerminals=new Counter(),coinAnnounceCursor=new Counter(),coinIncomeProgress=new Counter(),coinRegistration=new Counter(),incomeLedger=new Counter();
 public HashSet<int> rejectedCoinObjects=new HashSet<int>();public List<RejectedCoinRef> rejectedCoinRefs=new List<RejectedCoinRef>();
 public HashSet<uint> localCollectedMetaCoins=new HashSet<uint>();public Dictionary<int,uint> coinIdByObject=new Dictionary<int,uint>();
 public List<Guid> announceBucketPruneScratch=new List<Guid>();public List<uint> announcePruneScratch=new List<uint>(),coinAnnounceDeadKeys=new List<uint>(),coinAnnounceScratchKeys=new List<uint>();public Queue<uint> pendingAnnounceSendQueue=new Queue<uint>();
 public Dictionary<Guid,AnnounceWindow> announceWindows=new Dictionary<Guid,AnnounceWindow>();public Dictionary<uint,WorldCoin> worldCoins=new Dictionary<uint,WorldCoin>();
 public Dictionary<uint,AnnouncedCoin> announcedCoins=new Dictionary<uint,AnnouncedCoin>();public HostRecentTeamMint[] hostRecentTeamMints=new HostRecentTeamMint[64];
 public bool liveCoinsInstalled,incomeBaselineInstalled;public float rejectedCoinPruneAt,coinAnnounceBelowCutLogAt;
 public uint nextCoinId=1;public int coinAnnounceBelowCut,coinAnnounceInvalid,coinAnnouncePressureWarnings,coinAnnounceDuplicates,coinAnnounceConflicts,coinAnnounceCapacityRejects,coinAnnounceAssetMisses,coinAnnounceValueMismatches,coinAnnounceTeamFolds,coinAnnounceRejects,coinAnnounceVanished,coinAnnouncePersonalExpired,coinAnnounceStarved,coinAnnounceRetries;
 }
 public class EtgMultiplayerPlugin {
 $($records -join [Environment]::NewLine)
 $($consts -join [Environment]::NewLine)
 internal class Peer {public int assignedSlot=1;public Guid participantId=Guid.NewGuid(),incarnationId=Guid.NewGuid();public PeerHandle handle=new PeerHandle();}
 EtgMultiplayerCurrencyState currencyState=new EtgMultiplayerCurrencyState();bool hosting=true,IsClient;int myFloor=1,hostFloorCounter=1;PeerHandle manualPeer;Dictionary<PeerHandle,Peer> peers=new Dictionary<PeerHandle,Peer>();
 struct StatsBytes { public uint U32;public ushort U16;public float Single;public ulong U64;public void Put16(byte[] p,int i){} public void Put32(byte[] p,int i){}public void Put64(byte[] p,int i){}}
 bool AcceptCoinPacket(ref byte[] b,Peer p){return true;} CurrencyPickup CoinPickupFromWire(ushort id){return new CurrencyPickup{currencyValue=7};}
 void CreateCoinReplica(WorldCoin w,CurrencyPickup t){w.pickup=t;}void ResetCoinPickupLatch(CurrencyPickup p){}
 void LogBoth(string s){}void SendWorldPacket(byte[] b,PeerHandle h){}void BroadcastWorldPacket(byte[] b){}
 byte[] BuildCoinSpawn(WorldCoin w){return null;}byte[] BuildCoinAdopt(uint t,uint i,uint r){return null;}byte[] StampCoinPacket(byte[] b){return b;}
 void TryAdvanceHostCoinCut(){}int requests;void RequestIncomeBaseline(string s){requests++;}
 $port
 $forward
 static int count;static void Check(bool ok,string label){if(!ok)throw new Exception(label);count++;}
 public static int Run(){
 var p=new EtgMultiplayerPlugin();var seat=new Peer();var state=p.currencyState;byte[] b=new byte[CoinAnnouncePacketSize];
 BitConverter.GetBytes(2u).CopyTo(b,6);BitConverter.GetBytes((ushort)3).CopyTo(b,10);BitConverter.GetBytes((ushort)999).CopyTo(b,12);BitConverter.GetBytes(1u).CopyTo(b,34);
 p.HandleCoinAnnounce(b,seat);Check(state.worldCoins.Count==1 && state.worldCoins[1].amount==7 && state.incomeLedger.Seq==1,"host valuation");
 p.HandleCoinAnnounce(b,seat);Check(state.coinAnnounceDuplicates==1 && state.incomeLedger.Seq==1,"duplicate minted");
 b[12]--;p.HandleCoinAnnounce(b,seat);Check(state.coinAnnounceConflicts==1 && state.incomeLedger.Seq==1,"conflict minted");
 p.RetireCoinAnnounceWindow(seat.participantId,Guid.NewGuid());Check(state.announceWindows.Count==1,"foreign incarnation");
 p.RetireCoinAnnounceWindow(seat.participantId,seat.incarnationId);Check(state.announceWindows.Count==0,"retire");
 var w=state.worldCoins[1];Time.unscaledTime=0;p.RecordHostRecentTeamMint(w);uint id,rev;
 Time.unscaledTime=HostTeamFoldWindowSeconds;Check(p.TryFoldClientTeamAnnounce(1,1,3,7,new Vector2(2.5f,0),out id,out rev) && id==1 && rev==1,"inclusive bounds");
 Check(!p.TryFoldClientTeamAnnounce(1,1,3,7,new Vector2(),out id,out rev),"same seat fold");
 Check(!p.TryFoldClientTeamAnnounce(2,1,3,7,new Vector2(2.51f,0),out id,out rev),"far");Check(p.TryFoldClientTeamAnnounce(2,1,3,7,new Vector2(),out id,out rev),"second seat");
 Time.unscaledTime+=.001f;Check(!p.TryFoldClientTeamAnnounce(3,1,3,7,new Vector2(),out id,out rev),"expired");
 p.IsClient=true;p.hosting=false;var ann=new AnnouncedCoin{token=2,pickupObjectId=3,pickup=w.pickup,initialSendPending=true};state.announcedCoins[2]=ann;
 var ack=new byte[CoinAdoptPacketSize];BitConverter.GetBytes(2u).CopyTo(ack,6);BitConverter.GetBytes(1u).CopyTo(ack,10);BitConverter.GetBytes(1u).CopyTo(ack,14);
 p.HandleCoinAdopt(ack);Check(p.requests==1 && !ann.initialSendPending && ann.adoptedCoinId==1 && state.announcedCoins.Count==1,"adopt before installation");
 state.coinIdByObject[w.pickup.GetInstanceID()]=1;p.TryCompleteAdoptedCoinsForId(1);Check(state.announcedCoins.Count==0,"finish after install");
 return count;
 }
 }
}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/warn:0'
$n=[EtgMultiplayer.EtgMultiplayerPlugin]::Run()
if ($n -ne 12) {throw "unexpected count $n"}
$mutants=@(
    @('if (window.Active.TryGetValue(token, out existing))','if (window.Active.TryGetValue(token, out existing) && false)','duplicate minted'),
    @(': Mathf.Clamp(template.currencyValue, 0, 10000);',': clientAmount;','host valuation'),
    @('if ((entry.foldedSlotMask & slotBit) != 0u) continue;','if (false) continue;','same seat fold'),
    @('if (!terminal && !installed) return false;','if (false) return false;','adopt before installation')
)
$index=0
foreach ($m in $mutants) {
    if ($code.Split([string[]]@($m[0]),[StringSplitOptions]::None).Length -ne 2) {throw "ambiguous mutant anchor: $($m[0])"}
    $scope="W16AnnounceMutant$index";$index++
    $variant=$code.Replace($m[0],$m[1]).Replace('EtgMultiplayer.',$scope+'.').Replace('namespace EtgMultiplayer','namespace '+$scope).Replace('UnityEngine',('UnityStub'+$index))
    $types=Add-Type -PassThru -TypeDefinition $variant -CompilerOptions '/langversion:5','/warn:0'
    $runner=@($types|Where-Object FullName -eq "$scope.EtgMultiplayerPlugin")
    if ($runner.Count -ne 1) {throw "mutant runner missing"}
    $failed=$false
    try {$null=$runner[0]::Run()} catch {
        if ($_.Exception.GetBaseException().Message -cne $m[2]) {throw}
        $failed=$true
    }
    if (!$failed) {throw "mutant escaped: $($m[2])"}
}
"PASS W16-11: $n production coordinator and adapter checks; $index negative controls"
