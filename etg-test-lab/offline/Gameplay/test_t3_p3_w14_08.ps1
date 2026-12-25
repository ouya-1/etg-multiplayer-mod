# Game-free, disk-free production adapter + fake journal sink.
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$options=[Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Tree($file) {
 $p=@(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Filter $file)
 if($p.Count -ne 1){throw "source: $file"}
 $t=[Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($p[0].FullName),$options)
 if(@($t.GetDiagnostics()|Where-Object Severity -eq Error).Count){throw "C# 5: $file"}
 $t.GetRoot()
}
function Decl($r,$n) {
 $m=@($r.DescendantNodes()|Where-Object {$_.GetType().Name -in 'StructDeclarationSyntax','InterfaceDeclarationSyntax','ClassDeclarationSyntax' -and $_.Identifier.ValueText -ceq $n})
 if($m.Count -ne 1){throw "type: $n"}; $m[0]
}
function Member($r,$n) {
 $m=@($r.Members|Where-Object {$_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n})
 if($m.Count -ne 1){throw "member: $n"}; $m[0].ToString()
}
$unit=Tree 'EtgMultiplayerCurrencyDurability.cs'
if($unit.ToString() -match 'partial class EtgMultiplayerPlugin'){throw 'still nested'}
$leaf=(Decl $unit IncomeJournalDurability).ToString()
# The journal codec now stands alone; the wallet adapter stayed on the plugin.
$hostType=Decl (Tree 'EtgMultiplayerRecoveryCompletion.cs') EtgMultiplayerPlugin
$adapter=@('LocalWallet','IncomeBranch','WalletFor','IncomeJournalPath','IncomeApplicationReady','IncomeJournalPort','PutIncomeWord32','PutIncomeWord64','CommitContentHash','SyntheticCommit','RequestIncomePersist','TickIncomePersist','WaitForIncomeRecoveryWrite','CompleteIncomeRecoveryWrite','WriteIncomeJournal','ReconcileIncomeJournal')|ForEach-Object {Member $hostType $_}
$stats=Member (Decl (Tree 'EtgMultiplayerCombat.cs') EtgMultiplayerPlugin) StatsBytes
$income=Tree 'EtgMultiplayerIncome.cs'
$types=@('PersistState','CoinOrigin','IncomeCommit','WalletApplication')|ForEach-Object {(Decl $income $_).ToString()}
$progress=(Decl (Tree 'EtgMultiplayerCoinIncomeProgressCore.cs') CoinIncomeProgressCore).ToString()
$persist=(Decl (Tree 'EtgMultiplayerIncomeBaselinePersistenceCore.cs') IncomeBaselinePersistenceCore).ToString()
$state=Decl (Tree 'EtgMultiplayerCurrencyState.cs') EtgMultiplayerCurrencyState
$fields=@([regex]::Matches(($leaf+" "+($adapter -join ' ')),'currencyState\.(\w+)') | ForEach-Object {$_.Groups[1].Value} | Sort-Object -Unique | Where-Object {$_ -cne 'incomeBaselineInstalled'} | ForEach-Object {Member $state $_}|Sort-Object -Unique)
$wire=Tree 'EtgMultiplayerProtocol.cs'
$readGuid=Member (Decl $wire EnvelopeCodec) ReadGuid
$shortId=Member (Decl $wire WireSessionKey) ShortId
$code=@"
using System; using System.Collections.Generic; using System.IO; using System.Linq;
namespace EtgMultiplayer {
static class Time { public static float unscaledTime; }
namespace BepInEx { static class Paths { public static string ConfigPath="mem"; } }
class GameManager { public static GameManager Instance; public bool IsFoyer, IsLoadingLevel; public PlayerController PrimaryPlayer; }
class PlayerController { public object carriedConsumables; }
static class PersonalCoinRules {public const uint SequenceMask=0x00ffffffu;}
static class CoinAnnounceRingRules {public static bool IsCoinTokenBefore(uint a,uint b){return a<b;}}
class EnvelopeCodec { $readGuid }
class WireSessionKey { $shortId }
$($types -join [Environment]::NewLine)
$progress
$persist
class EtgMultiplayerCurrencyState {internal bool incomeBaselineInstalled; $($fields -join [Environment]::NewLine)}
class RecoveryFileWriter {
 public class Write { public bool Completed; public byte[] Payload; public string Path; public Exception Error; }
 public int Count;
 public Write Enqueue(string path,byte kind,byte[] payload){if(kind!=3)throw new Exception("kind"); Count++;return new Write {Path=path,Payload=payload};}
 public void Wait(Write w){w.Completed=true;}
 public bool IsCompleted(Write w){return w.Completed;}
}
$leaf
public class EtgMultiplayerPlugin {
 $stats
 $($adapter -join [Environment]::NewLine)
 bool IsClient=true, sessionStarted, pendingStartSeen; int mySlot; float followLoadTimer; object clientLoadingFloor;
 Guid participantId=Guid.NewGuid(), branch=Guid.NewGuid(); string recoveryDirectory="mem"; Guid CurrentBranchId(){return branch;}
 const float RecoveryPersistSeconds=3f, IncomePersistRetrySeconds=1.5f; const int IncomePersistMaxAttempts=40; const byte RecoveryKindIncome=3, AckDurable=1;
 static readonly RecoveryFileWriter recoveryFileWriter=new RecoveryFileWriter(); readonly EtgMultiplayerCurrencyState currencyState=new EtgMultiplayerCurrencyState();
 static byte[] disk; static byte[] ReadRecoveryFile(string path,byte kind){if(kind!=3)throw new Exception("read kind");return disk;}
 int acks; ulong last; void LogBoth(string x){} void SendIncomeAck(ulong seq,byte state){if(state!=1)throw new Exception("ack");acks++;last=seq;}
 static int checks;
 static void Check(bool ok,string why){if(!ok)throw new Exception(why);checks++;}
 static byte[] Payload(Guid b,ulong q,long e,uint r,uint p){
 return b.ToByteArray().Concat(BitConverter.GetBytes(q)).Concat(BitConverter.GetBytes(e)).Concat(BitConverter.GetBytes(r)).Concat(BitConverter.GetBytes(p)).ToArray();}
 static uint ReferenceHash(Guid b,ulong q,long e,uint c,ulong s,uint o){
 uint h=2166136261u;foreach(byte x in b.ToByteArray().Concat(BitConverter.GetBytes(q)).Concat(BitConverter.GetBytes(e)).Concat(BitConverter.GetBytes(c)).Concat(BitConverter.GetBytes(s)).Concat(BitConverter.GetBytes(o))) unchecked{h=(h^x)*16777619u;}return h==0?1:h;}
 static byte[] escape; static uint sink;
 public static string Run(){
 var p=new EtgMultiplayerPlugin(); var state=p.currencyState; var w=p.LocalWallet(); var b=w.BranchId;
 w.AdoptPendingBaseline(3,50,Guid.NewGuid()); p.RequestIncomePersist(); p.RequestIncomePersist();p.TickIncomePersist(2.99f);
 Check(state.incomeRecoveryWrite==null,"not due");p.TickIncomePersist(3);var first=state.incomeRecoveryWrite;
 Check(first!=null&&first.Payload.SequenceEqual(Payload(b,3,50,w.WalletRevision,(uint)p.participantId.GetHashCode())),"40 byte layout");
 w.AdoptPendingBaseline(4,70,Guid.NewGuid());p.RequestIncomePersist();p.TickIncomePersist(10);
 Check(state.incomeRecoveryWrite==first&&recoveryFileWriter.Count==1,"single outstanding");
 first.Completed=true;p.CompleteIncomeRecoveryWrite(10);
 Check(w.DurableAppliedCommit==3&&w.DurableAppliedEarned==50&&p.last==3&&p.acks==1&&state.incomePersistPending,"success coalesced");
 p.TickIncomePersist(11);var second=state.incomeRecoveryWrite;Check(second!=first&&BitConverter.ToUInt64(second.Payload,16)==4,"latest write");
 second.Completed=true;second.Error=new IOException("synthetic");p.CompleteIncomeRecoveryWrite(11);
 Check(w.DurableAppliedCommit==3&&p.acks==1&&state.incomePersistPending&&w.Persist==PersistState.Failed,"failure not durable");
 p.TickIncomePersist(12);Check(state.incomeRecoveryWrite==null,"backoff");p.TickIncomePersist(13);
 state.incomeRecoveryWrite.Completed=true;w.BranchId=Guid.NewGuid();p.CompleteIncomeRecoveryWrite(13);Check(w.DurableAppliedCommit==3&&p.acks==1,"stale branch");
 w.BranchId=b;p.RequestIncomePersist();p.TickIncomePersist(20);state.incomeRecoveryWrite.Completed=true;state.incomeWallets.Remove(p.participantId);
 var fresh=p.LocalWallet();p.CompleteIncomeRecoveryWrite(20);Check(fresh.DurableAppliedCommit==0&&w.DurableAppliedCommit==3&&p.acks==1,"retired wallet");
 fresh.AdoptPendingBaseline(8,140,Guid.NewGuid());p.IsClient=false;p.RequestIncomePersist();p.TickIncomePersist(25);p.WaitForIncomeRecoveryWrite();
 Check(fresh.DurableAppliedCommit==8&&fresh.DurableAppliedEarned==140&&p.acks==1,"host no ack");
 disk=Payload(Guid.NewGuid(),1,5,0,0);p.ReconcileIncomeJournal();Check(fresh.DurableAppliedCommit==8,"foreign journal");
 disk=Payload(b,9,141,0,0);p.ReconcileIncomeJournal();Check(fresh.DurableAppliedEarned==140,"ahead ignored");
 disk=Payload(b,7,125,0,0);p.ReconcileIncomeJournal();Check(fresh.DurableAppliedCommit==7&&fresh.DurableAppliedEarned==125&&fresh.InMemoryAppliedEarned==140,"lag corrected only durable");
 disk=Payload(b,0,-1,0,0);p.ReconcileIncomeJournal();Check(fresh.DurableAppliedCommit==7&&fresh.DurableAppliedEarned==125,"negative earned ignored");
 disk=new byte[35];p.ReconcileIncomeJournal();Check(fresh.DurableAppliedEarned==125,"short journal ignored");
 disk=Payload(b,6,130,0,0);p.ReconcileIncomeJournal();Check(fresh.DurableAppliedCommit==6&&fresh.DurableAppliedEarned==130,"original componentwise guard");
 Check(SyntheticCommit(b,1,2,3,0).ContentHash==1,"zero hash escape");
 // This native little-endian 44-byte vector hashes to raw zero before the reserved-zero escape.
 if(BitConverter.IsLittleEndian)Check(CommitContentHash(Guid.Empty,3,0,0,0,0x6522104bu)==1,"FNV zero becomes one");
 var fixedGuid=new Guid("00112233-4455-6677-8899-aabbccddeeff");
 for(uint i=0;i<1024;i++)Check(CommitContentHash(fixedGuid,i,-1L-i,~i,ulong.MaxValue-i,i*3)==ReferenceHash(fixedGuid,i,-1L-i,~i,ulong.MaxValue-i,i*3),"FNV order");
 for(uint i=0;i<2048;i++){escape=fixedGuid.ToByteArray();sink^=CommitContentHash(fixedGuid,i,-1,2,3,4);}
 long a=GC.GetAllocatedBytesForCurrentThread();for(uint i=0;i<8192;i++)escape=fixedGuid.ToByteArray();long bytes=GC.GetAllocatedBytesForCurrentThread()-a;
 a=GC.GetAllocatedBytesForCurrentThread();for(uint i=0;i<8192;i++)sink^=CommitContentHash(fixedGuid,i,-1,2,3,4);
 long measured=GC.GetAllocatedBytesForCurrentThread()-a;
 Check(measured<=bytes&&escape.Length==16&&bytes>0,"hash exceeded one Guid byte array per call");
 return String.Format("W14-08 PASS: {0} checks; hash allocations {1} B/8192 (limit {2})",checks,measured,bytes);
 }
}}
"@
Add-Type -CompilerOptions '/langversion:5','/optimize+','/warn:0' -TypeDefinition $code
[EtgMultiplayer.EtgMultiplayerPlugin]::Run()

# Compile independent, in-memory mutants; each must reach its specific behavioral failure.
$mutants=@(
 @('if (io.Client) io.Ack','if (true) io.Ack','host no ack'),
 @('wallet.BranchId != currencyState.writingIncomeBranch','false','stale branch'),
 @('return hash == 0u ? 1u : hash;','return hash;','FNV zero becomes one'),
 @('now < currencyState.incomePersistAt','false','not due')
)
$i=0
foreach($m in $mutants){
 if(!$code.Contains($m[0])){throw "Missing mutation anchor: $($m[0])"}
 if($m[2] -eq 'FNV zero becomes one' -and ![BitConverter]::IsLittleEndian){continue}
 $i++;$ns="W14IncomeMutant$i";$variant=$code.Replace('namespace EtgMultiplayer {',"namespace $ns {").Replace($m[0],$m[1])
 Add-Type -CompilerOptions '/langversion:5','/optimize+','/warn:0' -TypeDefinition $variant
 $class=("$ns.EtgMultiplayerPlugin" -as [type]);$msg=''
 try { $null=$class::Run() } catch { $msg=$_.Exception.GetBaseException().Message }
 if ($msg -cne $m[2]){throw "Mutant $i expected '$($m[2])', got '$msg'"}
}
"PASS $i behavioral negative controls"
