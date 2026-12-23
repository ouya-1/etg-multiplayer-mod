#requires -Version 7.0
# W17-01: pinned 39-arm equivalence plus executable, offline range tests.
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$file = 'src/Networking/EtgMultiplayerPacketWorld.cs'
function ReadSource($name) { [IO.File]::ReadAllText((Join-Path $root $name)).Replace([string][char]13,"") }
function Method($source,$name) {
    $m=[regex]::Match($source,"(?m)^ *\w+ static bool $name\(")
    if(!$m.Success){throw "Missing $name"}
    $b=$source.IndexOf('{',$m.Index); $depth=1
    for($i=$b+1;$depth -and $i -lt $source.Length;$i++){
        if($source[$i] -ceq '{'){$depth++}; if($source[$i] -ceq '}'){$depth--}
    }
    if($depth){throw "Unclosed $name"}
    $source.Substring($m.Index,$i-$m.Index)
}
function Canon($s){[regex]::Replace(($s.Replace('Port.','').Replace('WireProtocol.Revision','ProtocolRevision').Replace('WireProtocol.Magic','Magic')),'\s+','')}
$old=(& git -C $root show ('214feb739b29827f3142f7563c1ae54fa8b07e12:'+$file)) -join [char]10
if($LASTEXITCODE -ne 0){throw 'Fixed historical control missing'}
$new=ReadSource $file
$hostSource=ReadSource 'src/World/EtgMultiplayerEnvironmentRequests.cs'
$dispatch=ReadSource 'src/Networking/EtgMultiplayerPacketValidation.cs'
# Keep the position of the 0xAE label and compare everything outside that one arm.
function OtherArms([string]$body,[string]$label){
 $pattern='(?ms)^ *case '+[regex]::Escape($label)+':.*?(?=^ *case |^ *default:)'
 if(([regex]::Matches($body,$pattern)).Count -ne 1){throw "Expected one arm for $label"}
 [regex]::Replace($body,$pattern,'case 0xAE: ')
}
# The executable projection below invokes the real wire implementations.
function CurrentCanon($s) {
 foreach ($name in 'MsgGoopOps','MsgGoopRequest','MsgGoopDefinitions','MsgGoopBaselineBegin','MsgGoopChunk','MsgGoopBaselineEnd','MsgGoopBaselineApplied') {
     $s=$s.Replace("case GoopWire.${name}:","case ${name}:")
 }
 Canon ($s.Replace('BigShotgunWire.ValidRequestSlice(', 'ValidBigShotgunRequestSlice(').
     Replace('WireProtocol.MsgWorldEnvelope:', 'MsgWorldEnvelope:').
     Replace('WorldEnvelopeReceiver.IsComplete(', 'IsCompleteWorldEnvelopeRange(').
     Replace('CompatCustomFloorWire.IsCompletePacket(', 'IsFloorDescriptorPacket(').
     Replace('NpcPersonalVariantWire.Recognizes(', 'IsNpcPersonalVariantPacketSlice(').
     Replace('NpcPersonalVariantWire.IsValid(', 'ValidNpcPersonalVariantPacketSlice('))
}
foreach($name in 'IsCompleteEnvironmentStateSlice','IsCompleteTableFlipSlice','IsCompleteCustomChestSlice'){
 if((CurrentCanon (Method $new $name)) -cne (Canon (Method $old $name))){throw "Historical behavior differs: $name"}
}
$method=Method $new TryValidate
if((CurrentCanon (OtherArms $method 'GenerationAuthorityWire.MsgGenAuthority')) -cne
   (Canon (OtherArms (Method $old TryValidate) 'MsgGenAuthority'))){throw 'Historical behavior differs outside 0xAE'}
if(([regex]::Matches($method,'(?m)^\s*case ')).Count -ne 39){throw 'Expected 39 ownership labels'}
foreach($m in [regex]::Matches($new,'\bPort\.(\w+)')){
 $n=$m.Groups[1].Value
 if($hostSource -notmatch ('\bEtgMultiplayerPlugin\.'+$n+'\b')){throw "Bad host alias: $n"}
}
$entry=[regex]::Match((ReadSource 'src/Networking/PacketEntry.cs'),'internal enum PacketEntry\s*\{[^}]+\}').Value
# Project the exercised switch arms and the full environment decision tree.
# The unused native request adapter is a throwing sentinel, never a validity oracle.
$method=[regex]::Replace($method,'(?ms)^ *case (?!(?:GoopWire\.MsgGoopOps|Port\.Msg(?:EnvironmentState|FloorDescriptor)|WireProtocol\.MsgWorldEnvelope|GenerationAuthorityWire\.MsgGenAuthority):).*?(?=^ *case |^ *default:)','')
$genWire=ReadSource 'src/Networking/EtgMultiplayerGenerationAuthorityWire.cs'
$envMethod=Method $new IsCompleteEnvironmentStateSlice
$chest=Method $new IsCompleteCustomChestSlice
$goop=ReadSource 'src/Networking/EtgMultiplayerGoopWire.cs'
$slice=ReadSource 'src/Networking/EtgMultiplayerPacketSlice.cs'
$inputReal=ReadSource 'src/Networking/EtgMultiplayerPacketInput.cs'
$protocol=ReadSource 'src/Networking/EtgMultiplayerProtocol.cs'
$reliable=ReadSource 'src/Networking/EtgMultiplayerReliableStream.cs'
$floor=ReadSource 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerCompatCustomFloor.cs'
$variant=ReadSource 'src/Networking/NpcPersonalVariantWire.cs'
$environmentWires = @('RatTrapdoor','RatBossRooms','Torch','DemonFaceWater','NpcBlockner','Crest','BigShotgun') | ForEach-Object {
 ReadSource "src/Networking/EtgMultiplayer$($_)Wire.cs"
}
$fixture=@"
namespace EtgMultiplayer {
using System;
using Port = EtgMultiplayer.W17Port;
$entry
internal static class CompatChestReconnectWire {internal const byte EnvironmentKind=23; internal const int Header=48;}
internal static class CompatCustomChestWire {internal const int Header=40,MaxKeyBytes=128;}
internal static class W17Port {
 internal const byte MsgFloorDescriptor=11,MsgEnvironmentState=125,MsgGoopOps=GoopWire.MsgGoopOps;
 internal static int Logs;
 internal const int BossRewardChestPacketSize=50;
 internal const byte EnvironmentChest=5,BigShotgunEnvironmentKind=18;
// BigShotgun requests use the real pure wire rule.
 internal static void LogGoopOpsAreaOutOfRange(string s,byte k,ulong id,float x,float y,int n){if(s!="wire-range")throw new Exception("source");Logs++;}
}
internal static class WorldEnvelopeReceiver { internal static bool IsComplete(byte[] b,int o,int n){return b[o+4]==15;} }
public static class W17Spec {
$method
$envMethod
$chest
static int checks;
static void Check(byte[] b,bool owned,bool expected,bool special,bool log){
 for(int mode=0;mode<3;mode++) {
  int offset=mode==0?0:9;
  byte[] carrier=mode==0?b:new byte[b.Length+19];
  if(offset!=0){for(int i=0;i<carrier.Length;i++)carrier[i]=207;Buffer.BlockCopy(b,0,carrier,offset,b.Length);}
  bool v;W17Port.Logs=0;
  bool got=TryValidate(carrier,offset,b.Length,b[4],(PacketEntry)mode,out v);
  if(got!=(owned && !(mode==2&&special)) || v!=(expected && !(mode==2&&special)) || W17Port.Logs!=(log&&mode!=0?1:0))throw new Exception("entry "+mode+" opcode "+b[4]+" length "+b.Length);
  checks++;
 }
}
static void CheckWarm(byte[] b,bool shapeOwns){
 byte[] carrier=new byte[b.Length+19];Buffer.BlockCopy(b,0,carrier,9,b.Length);
 const int rounds=8192;
 for(int pass=0;pass<2;pass++){
  int correct=0;long start=GC.GetAllocatedBytesForCurrentThread();
  for(int i=0;i<rounds;i++){
   bool v;
   if(TryValidate(b,0,b.Length,b[4],PacketEntry.Whole,out v)&&v)correct++;
   if(TryValidate(carrier,9,b.Length,b[4],PacketEntry.Slice,out v)&&v)correct++;
   if(TryValidate(carrier,9,b.Length,b[4],PacketEntry.Shape,out v)==shapeOwns && v==shapeOwns)correct++;
  }
  long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
  if(correct!=3*rounds || (pass==1 && bytes!=0))throw new Exception("hot route "+b[4]+" correct="+correct+" bytes="+bytes);
  if(pass==1)Console.WriteLine("PASS opcode 0x"+b[4].ToString("X2")+" Whole/Slice/Shape warmed entries="+correct+" allocated="+bytes+" B");
 }
}
public static int Run(){
 byte[] b=new byte[43];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=125;b[7]=WireProtocol.Revision;b[8]=1;b[12]=1;b[24]=1;b[25]=22;b[26]=3;b[40]=97;b[41]=58;b[42]=98;
 Check(b,true,true,false,false);b[28]=1;Check(b,true,false,false,false);b[28]=0;Array.Resize(ref b,42);Check(b,true,false,false,false);
 b=new byte[GoopWire.OpsHeaderSize+GoopWire.OpRecordSize];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=GoopWire.MsgGoopOps;b[5]=WireProtocol.Revision;b[GoopWire.OpsCountOffset]=1;int p=GoopWire.OpsHeaderSize;
 b[p+12]=1;b[p+22]=GoopWire.OpForceClearCell;Check(b,true,true,false,false);
 Buffer.BlockCopy(BitConverter.GetBytes(4097f),0,b,p+23,4);Check(b,true,false,false,true);
 b=new byte[61];b[4]=11;b[6]=1;b[60]=(byte)'a';Check(b,true,true,true,false);CheckWarm(b,false);
 Array.Resize(ref b,60);Check(b,true,false,true,false);
 b=new byte[63];b[4]=11;b[6]=3;b[24]=4;b[60]=97;b[61]=58;b[62]=98;Check(b,true,true,true,false);
 b[62]=255;Check(b,true,false,true,false);b[62]=98;b[24]=128;Check(b,true,false,true,false);
 byte[] scene=System.Text.Encoding.ASCII.GetBytes("ss_resourcefulrat");
 b=new byte[60+scene.Length+6];b[4]=11;b[6]=(byte)scene.Length;Buffer.BlockCopy(scene,0,b,60,scene.Length);
 Check(b,true,true,true,false);Array.Resize(ref b,b.Length-1);Check(b,true,false,true,false);
 b=new byte[8];b[4]=11;Check(b,true,false,true,false);b[4]=15;Check(b,true,true,true,false);b[4]=0;Check(b,false,false,false,false);
 b=new byte[40];b[4]=125;b[7]=WireProtocol.Revision;
 Check(b,true,true,false,false);b[25]=16;Check(b,true,false,false,false);
 Array.Resize(ref b,54);b[8]=1;b[12]=1;b[24]=4;Check(b,true,true,false,false);
 b[52]=1;Check(b,true,false,false,false);Array.Resize(ref b,56);Check(b,true,true,false,false);CheckWarm(b,true);
 b=new byte[40];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=125;b[5]=1;b[7]=WireProtocol.Revision;b[12]=1;b[24]=6;b[25]=18;
 Check(b,true,true,false,false);b[26]=1;Check(b,true,false,false,false);
 b=new byte[57];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=0xAE;b[7]=WireProtocol.Revision;b[8]=1;b[12]=1;b[16]=1;
 Check(b,true,true,false,false);b[12]=0;Check(b,true,false,false,false);b[12]=1;
 Array.Resize(ref b,56);Check(b,true,false,false,false);
 return checks;
}
}
}
"@
# Put all using directives ahead of the namespace declarations.
$all=(@($goop,$slice,$inputReal,$genWire,$protocol,$reliable,$floor,$variant,$fixture)+$environmentWires) -join [char]10
$headers=[regex]::Matches($all,'(?m)^using [\w.]+;\s*$') | ForEach-Object {$_.Value.Trim()} | Sort-Object -Unique
$all=($headers -join [char]10)+[char]10+[regex]::Replace($all,'(?m)^using [\w.]+;\s*$','')
Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/warn:0'
$count=[EtgMultiplayer.W17Spec]::Run()
"PASS W17-01: 39 ownership labels; non-0xAE switch and three helper bodies match the pinned control after callee rebinding; $count runtime checks, including 0xAE, floor and NPC Whole/Slice/Shape, offsets 0/9."
