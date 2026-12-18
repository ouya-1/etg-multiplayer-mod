#requires -Version 7.0
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
function Source($path){[IO.File]::ReadAllText((Join-Path $root $path))}
function Member($s,$start) {
  $i=$s.IndexOf($start,[StringComparison]::Ordinal)
  if ($i -lt 0 -or $s.IndexOf($start,$i+1,[StringComparison]::Ordinal) -ge 0){throw "missing or ambiguous $start"}
  $j=$s.IndexOf('{',$i); $level=0
  for($k=$j;$k -lt $s.Length;$k++){if($s[$k] -eq '{'){$level++};if($s[$k] -eq '}'){$level--;if($level -eq 0){return $s.Substring($i,$k-$i+1)}}}
  throw "unterminated $start"
}
$leaf=Source 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerCoinNamespace.cs'
$hostSrc=Source 'src/Gameplay/ItemsAndOther/Loot/EtgMultiplayerPersonalLootDedup.cs'
if($leaf -match 'partial\s+class\s+EtgMultiplayerPlugin' -or $leaf -notmatch 'internal sealed class CoinNamespaceInstallCore') {throw 'core not extracted'}
$start=$hostSrc.IndexOf('private readonly CoinNamespaceInstallCore coinNamespaceInstall');$end=$hostSrc.IndexOf('private bool personalLootDedupHooksInstalled;')
if($start -lt 0 -or $end -le $start){throw 'missing adapters'}
$ad=$hostSrc.Substring($start,$end-$start)
$income=Source 'src/Gameplay/ItemsAndOther/Economy/EtgMultiplayerIncome.cs'
$wire=Source ((Get-ChildItem (Join-Path $root src) -Recurse -Filter EtgMultiplayerCoinBaselineWire.cs).FullName.Substring($root.Length+1))
$proto=Source 'src/Networking/EtgMultiplayerProtocol.cs'
$types=(('public struct CoinOrigin','public struct IncomeCommit','public static class PersistState','public sealed class WalletApplication','public static class CoinTerminalState','public sealed class CoinTerminalLedger')|%{Member $income $_}) -join "`n"
$begin=$wire.IndexOf('internal static class CoinBaselineWire');$end=$wire.IndexOf('internal static bool Validate(byte[]')
$wireParts=$wire.Substring($begin,$end-$begin)+'}'
$fixture=@'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
namespace EtgMultiplayer {
class WireSessionKey { public static string ShortId(Guid x){return x.ToString();} }
static class EnvelopeCodec { __READ__ }
static class WireProtocol { __REV__ __MAGIC__ }
__INCOME__
__WIRE__
public partial class EtgMultiplayerPlugin {
__ADAPTER__
    const byte MsgCoinGrant=0x42, CoinPhaseGrounded=1, CoinPhaseExpired=2;
    const int CoinGrantPacketSize=65;
    class Handle {public bool IsValid=true;}
    class Peer {public int assignedSlot; public Handle handle=new Handle();public int incarnationId=3;}
    struct Pos {public float x,y;}
    class WorldCoin {public uint coinId,revision;public int floor=1,phase=1;public Pos position;}
    class CoinFlight {public WorldCoin coin=null;}
    struct AnnounceReceipt {public uint CoinId, Revision;}
    class AnnounceWindow {public Dictionary<uint,AnnounceReceipt> Active=new Dictionary<uint,AnnounceReceipt>();}
    class State {
        public CoinTerminalLedger coinTerminals=new CoinTerminalLedger();
        public Dictionary<uint,WorldCoin> worldCoins=new Dictionary<uint,WorldCoin>();
        public HashSet<uint> pendingCoinExpirations=new HashSet<uint>();
        public List<CoinFlight> coinFlights=new List<CoinFlight>();
        public List<int> coinRemoveResends=new List<int>(),coinClaims=new List<int>();
        public Dictionary<int,AnnounceWindow> announceWindows=new Dictionary<int,AnnounceWindow>();
        public List<uint> announcePruneScratch=new List<uint>();
    }
    class Snap {public bool AtSequenceLimit=false;public ulong PreparedSequence=1;public ulong CommitNextSequence(){return PreparedSequence++;}}
    class CoinBaselineDelivery {public Peer peer;public int incarnation,wire,epoch;public CoinBaselineWire.Snapshot snapshot;}
    State currencyState=new State(); Snap coinBaselineSnapshots=new Snap();Dictionary<int,CoinBaselineDelivery> coinBaselineDeliveries=new Dictionary<int,CoinBaselineDelivery>();
    bool hosting,sessionStarted=true,broken; int hostFloorCounter=1,wireSessionId=7,sessionEpoch=4;
    WalletApplication wallet=new WalletApplication();int ack,hold,queued; Peer[] peers=new Peer[4];
    Peer FindPeerBySlot(int slot){return peers[slot];} void RetireCoinView(WorldCoin c){} WalletApplication LocalWallet(){return wallet;}
    void QueueCoinBaseline(Peer p){queued++;} void HoldCoinGrant(){hold++;} byte WalletAckState(){return 7;}
    void SendIncomeAck(ulong seq,byte state){if(seq!=12 || state!=7)throw new Exception("wrong ACK");ack++;}
    byte[] BuildCoinBaseline(CoinTerminalLedger l,ulong g){
        if(g!=coinNamespaceInstall.Active+1 || !currencyState.coinTerminals.RevisionExhausted || l.CutRevision!=1) throw new Exception("early mutation");
        byte[] b=new byte[54];BitConverter.GetBytes(WireProtocol.Magic).CopyTo(b,0);b[4]=CoinBaselineWire.Message;b[5]=WireProtocol.Revision;
        BitConverter.GetBytes(g).CopyTo(b,46);return broken?new byte[3]:b;
    }
    static int n;static void C(bool ok,string msg){if(!ok)throw new Exception(msg);n++;}
    public static int Run(){n=0;new EtgMultiplayerPlugin().Exercise();return n;}
    void Exercise(){
        byte[] body=new byte[65];body[4]=MsgCoinGrant;body[5]=WireProtocol.Revision;Guid.NewGuid().ToByteArray().CopyTo(body,6);
        wallet.BranchId=EnvelopeCodec.ReadGuid(body,6);wallet.InMemoryAppliedCommit=12;wallet.InMemoryAppliedEarned=20;
        BitConverter.GetBytes(12UL).CopyTo(body,22);BitConverter.GetBytes(20L).CopyTo(body,30);body[42]=1;
        byte[] raw=StampCoinPacket(body,0x0807060504030201UL);
        C(raw.Length==73 && IsCompleteCoinPacket(raw,65),"size");
        for(int i=0;i<8;i++)C(raw[65+i]==i+1,"trailer");
        ulong g;C(UnpackCoinPacket(ref raw,out g)&&g==0x0807060504030201UL&&raw.Length==65,"unpack");
        raw=StampCoinPacket(body);byte[] bad=raw;Array.Clear(raw,65,8);C(!IsCompleteCoinPacket(raw,65)&&!UnpackCoinPacket(ref raw,out g)&&Object.ReferenceEquals(bad,raw),"zero");
        raw=StampCoinPacket(body);raw[5]--;C(!AcceptCoinPacket(ref raw,null,true),"revision");
        coinNamespaceInstall.BeginClientInstall(2);coinNamespaceInstall.ApplyPreparedClientNamespace(false);coinNamespaceInstall.EndCoinStateInstall();coinNamespaceInstall.EndClientInstall();
        raw=StampCoinPacket(body,1);C(!AcceptCoinPacket(ref raw)&&ack==1&&hold==0,"old covered grant ack only");
        raw=StampCoinPacket(body,3);C(AcceptCoinPacket(ref raw,null,true)&&ack==1,"ack exception");
        raw=StampCoinPacket(body,3);C(!AcceptCoinPacket(ref raw)&&hold==1,"future hold");
        hosting=true;raw=StampCoinPacket(body,1);C(!AcceptCoinPacket(ref raw,new Peer())&&queued==1,"host repair");
        currencyState.coinTerminals.MarkGrounded(7,uint.MaxValue);
        C(currencyState.coinTerminals.RevisionExhausted,"exhaustion");
        C(!TryRolloverHostCoins()&&coinNamespaceInstall.Active==2&&currencyState.coinTerminals.RevisionOf(7)==uint.MaxValue,"invalid world leaves ledger");
        WorldCoin c=new WorldCoin{coinId=7,revision=uint.MaxValue};c.position.x=1;c.position.y=2;currencyState.worldCoins.Add(7,c);
        broken=true;C(!TryRolloverHostCoins()&&coinNamespaceInstall.Active==2&&coinBaselineSnapshots.PreparedSequence==1&&currencyState.coinTerminals.RevisionOf(7)==uint.MaxValue&&coinBaselineDeliveries.Count==0,"bad payload immutable");
        broken=false;peers[1]=new Peer{assignedSlot=1};peers[2]=new Peer{assignedSlot=3};peers[3]=new Peer{assignedSlot=3};peers[3].handle.IsValid=false;
        coinNamespaceInstall.BeginClientInstall(ulong.MaxValue);coinNamespaceInstall.ApplyPreparedClientNamespace(true);coinNamespaceInstall.EndClientInstall();coinNamespaceInstall.EndCoinStateInstall();
        C(!TryRolloverHostCoins()&&coinNamespaceInstall.Active==ulong.MaxValue&&c.revision==uint.MaxValue&&coinBaselineDeliveries.Count==0,"max leaves ledger");
        coinNamespaceInstall.ResetIncome();C(TryRolloverHostCoins(),"valid replacement");
        C(c.revision==2&&coinNamespaceInstall.Active==2&&coinBaselineSnapshots.PreparedSequence==2,"commit");
        C(coinBaselineDeliveries.Count==1&&coinBaselineDeliveries[1].snapshot.sequence==1&&coinBaselineDeliveries[1].snapshot.frontier==2,"per-seat delivery");
    }
}
}
'@
$source=$fixture.Replace('__ADAPTER__',$ad).Replace('__INCOME__',$types).Replace('__WIRE__',$wireParts).Replace('__READ__',(Member $proto 'public static Guid ReadGuid(')).Replace('__REV__',[regex]::Match($proto,'public const byte Revision = [^;]+;').Value).Replace('__MAGIC__',[regex]::Match($proto,'public const uint Magic = [^;]+;').Value)
$combined="using System.Collections.Generic;using System.Runtime.InteropServices;using System.Security.Cryptography;`n"+$leaf+"`n"+($source -replace '(?m)^using [^;]+;','')
function InvokeFixture($code,$label){
    $ns="EtgMultiplayerProbe$label"
    $classes=Add-Type -TypeDefinition ($code.Replace('namespace EtgMultiplayer {',"namespace $ns {").Replace("namespace EtgMultiplayer`n","namespace $ns`n")) -CompilerOptions '/langversion:5','/nowarn:0649,0414' -WarningAction SilentlyContinue -PassThru
    $probe=@($classes|Where-Object FullName -eq "$ns.EtgMultiplayerPlugin")
    if($probe.Count -ne 1){throw "test projection type count $($probe.Count)"}
    $probe[0]::Run()
}
$count=InvokeFixture $combined 'Live'
$mutants=@(
    @('NoAckException','if (acknowledgement || generation == Active)','if (generation == Active)','ack exception'),
    @('DoubleApply','port.Ack(commit.CommitSeq);','if (commit.CommitSeq != 0) return true;','old covered grant ack only'),
    @('EarlyCommit','if (!CoinBaselineWire.ValidPayload(payload)) return false;','if (!CoinBaselineWire.ValidPayload(payload)) { CommitPreparedHostRollover(); return false; }','bad payload immutable'),
    @('BadTrailer','packet[offset + 7] = bytes.b7;','packet[offset + 7] = bytes.b0;','trailer')
)
foreach($m in $mutants){
    $bad=$combined.Replace($m[1],$m[2]);if($bad -ceq $combined){throw "missing mutant $($m[0])"}
    $caught=$false
    try { $null=InvokeFixture $bad $m[0] }catch{
        if($_.Exception.GetBaseException().Message -cne $m[3]){throw}
        $caught=$true
    }
    if(!$caught){throw "negative control survived: $($m[0])"}
}
"PASS W15-08: $count checks; $($mutants.Count) negative controls"
