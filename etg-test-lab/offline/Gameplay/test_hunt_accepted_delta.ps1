$ErrorActionPreference = 'Stop'
$root=(Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path
$source=[IO.File]::ReadAllText((Join-Path $root 'src/Gameplay/ItemsAndOther/Quest/EtgMultiplayerHuntProgress.cs'))
function Section([string]$a,[string]$b) {
    $i=$source.IndexOf($a,[StringComparison]::Ordinal)
    $j=$source.IndexOf($b,$i,[StringComparison]::Ordinal)
    if($i -lt 0 -or $j -le $i){throw "Missing production section $a"}
    $source.Substring($i,$j-$i)
}
$product=(Section '[StructLayout(' 'private static bool HuntProgressPacketValid(')+(Section 'private void HandleHuntProgress(byte[]' 'private void TickHuntProgress(')
$code=@"
using System; using System.Collections.Generic; using System.Linq; using System.Reflection;
using System.Reflection.Emit; using System.Runtime.InteropServices; using System.Text;
using PeerHandle=System.Int32;
public class CodeInstruction { public OpCode opcode; public object operand; public List<Label> labels=new List<Label>();
 public CodeInstruction(OpCode o,object v=null){opcode=o;operand=v;} }
public class AccessTools { public static FieldInfo Field(Type t,string n){return t.GetField(n);}
 public static MethodInfo Method(Type t,string n){return t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static);} }
public class AIActor {public string EnemyGuid;}
public class MonsterHuntQuest {public int NumberKillsRequired=10;public Func<string,bool> filter;
 public bool ContainsEnemy(string g){return filter==null ? g==new string('a',32) : filter(g);}}
public class MonsterHuntProgress {public MonsterHuntQuest ActiveQuest=new MonsterHuntQuest(); public int CurrentActiveMonsterHuntID=1,CurrentActiveMonsterHuntProgress,statues;
 public Action onComplete;public void Complete(){if(onComplete!=null)onComplete();}public void ProcessStatuesKill(){statues++;}public void ForceIncrementKillCount(){CurrentActiveMonsterHuntProgress++;}}
public class GameStatsManager {public static GameStatsManager Instance=new GameStatsManager();public MonsterHuntProgress huntProgress=new MonsterHuntProgress();}
public struct WireSessionKey {public int id,epoch;public WireSessionKey(int i,int e){id=i;epoch=e;}}
public class Peer {public int assignedSlot=1,handle=1,lastRx=0;public uint originBinding=0x11223344;}
public static class Time {public static float unscaledTime=0;}
public class EtgMultiplayerPlugin {
 public static EtgMultiplayerPlugin Instance; bool sessionStarted=true,IsClient; int wireSessionId=1,sessionEpoch=2;
 const int PeerTimeout=30;const uint Magic=0x12345678; const byte ProtocolRevision=255;
 uint localOriginBinding=0x11223344,currentEnvelopeBinding=0x11223344; int manualPeer=1;
 Dictionary<int,Peer> peers=new Dictionary<int,Peer>();List<byte[]> sent=new List<byte[]>();
 bool PeerSendable(int p){return true;} void SendWorldPacket(byte[] b,int p){sent.Add(b);}
$product
 static FieldInfo Field(Type t,string n){return t.GetField(n);}
 static CodeInstruction I(OpCode o,object v=null){return new CodeInstruction(o,v);}
 static Action<MonsterHuntProgress,AIActor> Compile(int mutation){
 var dm=new DynamicMethod("ProcessKill",typeof(void),new Type[]{typeof(MonsterHuntProgress),typeof(AIActor)},typeof(EtgMultiplayerPlugin),true);
 var il=dm.GetILGenerator();var accept=il.DefineLabel();var end=il.DefineLabel();var p=typeof(MonsterHuntProgress);var q=typeof(MonsterHuntQuest);
 var active=Field(p,"ActiveQuest");var count=Field(p,"CurrentActiveMonsterHuntProgress");var required=Field(q,"NumberKillsRequired");
 // Original token 0600653E: both returns and original branch destinations; no original locals/EH.
 var c=new List<CodeInstruction>{
 I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,active),I(OpCodes.Brfalse,end),I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,count),
 I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,active),I(OpCodes.Ldfld,required),I(OpCodes.Blt,accept),I(OpCodes.Ret),
 I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,active),I(OpCodes.Ldarg_1),I(OpCodes.Ldfld,Field(typeof(AIActor),"EnemyGuid")),I(OpCodes.Callvirt,q.GetMethod("ContainsEnemy")),I(OpCodes.Brfalse,end),
 I(OpCodes.Ldarg_0),I(OpCodes.Dup),I(OpCodes.Ldfld,count),I(OpCodes.Ldc_I4_1),I(OpCodes.Add),I(OpCodes.Stfld,count),
 I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,count),I(OpCodes.Ldarg_0),I(OpCodes.Ldfld,active),I(OpCodes.Ldfld,required),I(OpCodes.Blt,end),
 I(OpCodes.Ldarg_0),I(OpCodes.Call,p.GetMethod("Complete")),I(OpCodes.Ret)};
 c[10].labels.Add(accept);c[30].labels.Add(end);
 if(mutation==1)c.Insert(20,I(OpCodes.Nop));
 if(mutation==2)c.InsertRange(22,new CodeInstruction[]{I(OpCodes.Ldarg_0),I(OpCodes.Ldc_I4_0),I(OpCodes.Stfld,count)});
 if(mutation==3)c[17]=I(OpCodes.Ldarg_0);
 foreach(var x in HuntKillTranspiler(c,il)){
 foreach(var lab in x.labels)il.MarkLabel(lab);var v=x.operand;
 if(v==null)il.Emit(x.opcode);else if(v is Label)il.Emit(x.opcode,(Label)v);else if(v is LocalBuilder)il.Emit(x.opcode,(LocalBuilder)v);
 else if(v is FieldInfo)il.Emit(x.opcode,(FieldInfo)v);else if(v is MethodInfo)il.Emit(x.opcode,(MethodInfo)v);else throw new Exception("unhandled operand");}
 return (Action<MonsterHuntProgress,AIActor>)dm.CreateDelegate(typeof(Action<MonsterHuntProgress,AIActor>));}
 static int checks;static void Check(bool ok,string n){if(!ok)throw new Exception(n);checks++;Console.WriteLine("PASS "+n);}
 static bool Reject(int m){try{Compile(m);return false;}catch(InvalidOperationException e){return e.Message=="Unexpected ProcessKill counter write";}}
 static byte[] Expect(byte opcode,byte kind,byte id,bool ack){
 var b=new List<byte>{0x78,0x56,0x34,0x12,opcode,0,kind,255,id,0,0,0};
 if(!ack){b.AddRange(new byte[]{0x44,0x33,0x22,0x11});if(kind==0)b.AddRange(Encoding.ASCII.GetBytes(new string('a',32)));}return b.ToArray();}
 public static int Run(){
 var run=Compile(0);Check(run!=null,"stock full IL emitted");
 Check(Reject(1),"nop inside anchor rejected");Check(Reject(2),"second target write rejected");Check(Reject(3),"non-stock second ldarg.0 rejected");
 var h=Instance=new EtgMultiplayerPlugin();var peer=new Peer();h.peers[1]=peer;var p=new MonsterHuntProgress();var a=new AIActor{EnemyGuid=new string('a',32)};
 p.CurrentActiveMonsterHuntProgress=8;p.ActiveQuest.filter=delegate{p.CurrentActiveMonsterHuntProgress=0;return true;};run(p,a);
 Check(p.CurrentActiveMonsterHuntProgress==1&&h.sent.Count==1,"entry 8 reset 0 then actual increment 1 publishes once");
 var ordinary=h.sent[0];Check(ordinary.SequenceEqual(Expect(0xE5,0,1,false)),"ordinary E5 all 48 bytes");
 p.CurrentActiveMonsterHuntProgress=8;p.ActiveQuest.filter=delegate{p.CurrentActiveMonsterHuntProgress=0;return false;};run(p,a);Check(p.CurrentActiveMonsterHuntProgress==0&&h.sent.Count==1,"reset without increment");
 p.ActiveQuest.filter=null;p.CurrentActiveMonsterHuntProgress=9;p.onComplete=delegate{p.ActiveQuest=new MonsterHuntQuest();p.CurrentActiveMonsterHuntID++;p.CurrentActiveMonsterHuntProgress=0;};run(p,a);Check(h.sent.Count==2&&p.CurrentActiveMonsterHuntProgress==0,"final kill belongs to completed quest");
 p.ActiveQuest.filter=delegate{p.ActiveQuest=new MonsterHuntQuest();p.CurrentActiveMonsterHuntID++;return true;};run(p,a);Check(h.sent.Count==2&&p.CurrentActiveMonsterHuntProgress==1,"replacement quest increment not attributed");
 p.ActiveQuest.filter=delegate{p.ActiveQuest.filter=null;run(p,a);return false;};run(p,a);Check(h.sent.Count==3,"nested inner only");
 p.ActiveQuest.filter=delegate{p.ActiveQuest.filter=null;run(p,a);return true;};run(p,a);Check(h.sent.Count==5,"distinct nested increments recorded twice");
 p.CurrentActiveMonsterHuntProgress=9;p.onComplete=delegate{throw new ApplicationException("injected");};bool thrown=false;
 p.ActiveQuest.filter=delegate{p.ActiveQuest.filter=null;try{run(p,a);}catch(ApplicationException ex){thrown=ex.Message=="injected";}return false;};run(p,a);
 Check(thrown&&p.CurrentActiveMonsterHuntProgress==10&&h.sent.Count==5,"nested throw after write does not publish");run(p,a);Check(h.sent.Count==5,"early ret after exception no stale state");
 p.CurrentActiveMonsterHuntProgress=0;p.onComplete=null;h.IsClient=true;run(p,a);StatueHuntProgressPostfix();Check(h.sent.Count==5,"client suppresses ordinary and statue");
 h.IsClient=false;StatueHuntProgressPostfix();var statue=h.sent.Last();Check(statue.SequenceEqual(Expect(0xE5,1,6,false)),"statue E5 all 16 bytes");
 var receiver=GameStatsManager.Instance.huntProgress;h.localOriginBinding=0;h.HandleHuntProgress(ordinary);Check(h.sent.Count==6&&receiver.CurrentActiveMonsterHuntProgress==0,"wrong binding ignored no ACK");
 h.localOriginBinding=peer.originBinding;h.HandleHuntProgress(ordinary);h.HandleHuntProgress(ordinary);
 Check(receiver.CurrentActiveMonsterHuntProgress==1&&h.sent.Count==8&&h.sent[6].SequenceEqual(Expect(0xE6,0,1,true))&&h.sent[7].SequenceEqual(h.sent[6]),"ordinary duplicates apply once and both exact 12-byte ACKs");
 h.HandleHuntProgress(statue);h.HandleHuntProgress(statue);Check(receiver.statues==1&&h.sent.Count==10&&h.sent[8].SequenceEqual(Expect(0xE6,0,6,true))&&h.sent[9].SequenceEqual(h.sent[8]),"statue duplicates apply once and both exact ACKs");
 h.currentEnvelopeBinding=0;h.HandleHuntProgressAck(h.sent[6],peer);Check(h.huntProgressTailState.pendingHuntProgress.ContainsKey(1),"wrong ACK binding retains event");
 h.currentEnvelopeBinding=peer.originBinding;h.HandleHuntProgressAck(h.sent[6],peer);Check(!h.huntProgressTailState.pendingHuntProgress.ContainsKey(1),"matching ACK clears event");
 return checks;}}
"@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count=[EtgMultiplayerPlugin]::Run()
if ($count -ne 20){throw "Unexpected check count $count"}
Write-Output "PASS $count/20 production transpiler + DynamicMethod + protocol fixture; no game runtime."
