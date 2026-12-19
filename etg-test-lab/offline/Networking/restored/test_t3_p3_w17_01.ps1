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
if($new -match 'partial class EtgMultiplayerPlugin' -or $new -notmatch 'internal static class WorldPacketShapePolicy' -or $hostSource -notmatch 'return WorldPacketShapePolicy.TryValidate\(data, offset, length, opcode, entry, out valid\);'){throw 'Policy boundary'}
if($dispatch -notmatch '(?s)PacketPlayer.TryValidate.*PacketActors.TryValidate.*CombatPacketRules.TryValidate.*PacketWorld.TryValidate.*PacketEconomy.TryValidate.*PacketSession.TryValidate'){throw 'Domain ownership order'}
# Keep the position of the 0xAE label and compare everything outside that one arm.
function OtherArms([string]$body,[string]$label){
 $pattern='(?ms)^ *case '+[regex]::Escape($label)+':.*?(?=^ *case |^ *default:)'
 if(([regex]::Matches($body,$pattern)).Count -ne 1){throw "Expected one arm for $label"}
 [regex]::Replace($body,$pattern,'case 0xAE: ')
}
foreach($name in 'IsCompleteEnvironmentStateSlice','IsCompleteTableFlipSlice','IsCompleteCustomChestSlice'){
 if((Canon (Method $new $name)) -cne (Canon (Method $old $name))){throw "Historical behavior differs: $name"}
}
$method=Method $new TryValidate
if((Canon (OtherArms $method 'GenerationAuthorityWire.MsgGenAuthority')) -cne
   (Canon (OtherArms (Method $old TryValidate) 'MsgGenAuthority'))){throw 'Historical behavior differs outside 0xAE'}
if(([regex]::Matches($method,'(?m)^\s*case ')).Count -ne 39){throw 'Expected 39 ownership labels'}
foreach($m in [regex]::Matches($new,'\bPort\.(\w+)')){
 $n=$m.Groups[1].Value
 if($hostSource -notmatch ('\bEtgMultiplayerPlugin\.'+$n+'\b')){throw "Bad host alias: $n"}
}
if(!$hostSource.Contains('internal enum PacketEntry { Whole, Slice, Shape }')){throw 'Missing packet entry'}
# Project only the exercised switch arms and the real custom-chest branch.
# Unrelated native adapters are outside this offline runtime check.
$method=[regex]::Replace($method,'(?ms)^ *case (?!(?:Port\.Msg(?:GoopOps|EnvironmentState|FloorDescriptor|WorldEnvelope)|GenerationAuthorityWire\.MsgGenAuthority):).*?(?=^ *case |^ *default:)','')
$genWire=ReadSource 'src/Networking/EtgMultiplayerGenerationAuthorityWire.cs'
$envMethod=Method $new IsCompleteEnvironmentStateSlice
$envMethod=$envMethod.Substring(0,$envMethod.IndexOf('if (data.Length >= RatTrapdoorWire'))+'throw new Exception("unexpected native route"); }'
$chest=Method $new IsCompleteCustomChestSlice
$goop=ReadSource 'src/Networking/EtgMultiplayerGoopWire.cs'
$slice=ReadSource 'src/Networking/EtgMultiplayerPacketSlice.cs'
. (Join-Path $root 'etg-test-lab/contracts/PacketDomainProjection.ps1')
$copy=(Get-TestMember -Index (New-PacketDomainIndex) -Id 'M:EtgMultiplayer.PacketValidationDispatcher.CopyPacket(System.Byte[],System.Int32,System.Int32)').Source
$inputReal=ReadSource 'src/Networking/EtgMultiplayerPacketInput.cs'
$protocol=ReadSource 'src/Networking/EtgMultiplayerProtocol.cs'
$rev=[regex]::Match($protocol,'public const byte Revision = [0-9]+;').Value
$magic=[regex]::Match($protocol,'public const uint Magic = 0x\w+;').Value
$fixture=@"
namespace EtgMultiplayer {
using System;
using Port = EtgMultiplayer.W17Port;
using PacketEntry = EtgMultiplayerPlugin.PacketEntry;
public class EtgMultiplayerPlugin {
 internal enum PacketEntry {Whole, Slice, Shape}
 }
internal static class PacketValidationDispatcher { $copy }
public static class WireProtocol { $rev $magic public const int DatagramBudget=1200;}
internal static class CompatChestReconnectWire {internal const byte EnvironmentKind=23; internal const int Header=48;}
internal static class CompatCustomChestWire {internal const int Header=40,MaxKeyBytes=128;}
internal static class W17Port {
 internal const byte MsgFloorDescriptor=11,MsgWorldEnvelope=15,MsgEnvironmentState=125,MsgGoopOps=GoopWire.MsgGoopOps;
 internal static int Logs;
 internal static bool IsFloorDescriptorPacket(byte[] b){return b[4]==11;}
 internal static bool IsCompleteWorldEnvelopeRange(byte[] b,int o,int n){return b[o+4]==15;}
 internal static void LogGoopOpsAreaOutOfRange(string s,byte k,ulong id,float x,float y,int n){if(s!="wire-range")throw new Exception("source");Logs++;}
}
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
public static int Run(){
 byte[] b=new byte[43];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=125;b[7]=WireProtocol.Revision;b[8]=1;b[12]=1;b[24]=1;b[25]=22;b[26]=3;b[40]=97;b[41]=58;b[42]=98;
 Check(b,true,true,false,false);b[28]=1;Check(b,true,false,false,false);b[28]=0;Array.Resize(ref b,42);Check(b,true,false,false,false);
 b=new byte[GoopWire.OpsHeaderSize+GoopWire.OpRecordSize];Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
 b[4]=GoopWire.MsgGoopOps;b[5]=WireProtocol.Revision;b[GoopWire.OpsCountOffset]=1;int p=GoopWire.OpsHeaderSize;
 b[p+12]=1;b[p+22]=GoopWire.OpForceClearCell;Check(b,true,true,false,false);
 Buffer.BlockCopy(BitConverter.GetBytes(4097f),0,b,p+23,4);Check(b,true,false,false,true);
 b=new byte[8];b[4]=11;Check(b,true,true,true,false);b[4]=15;Check(b,true,true,true,false);b[4]=0;Check(b,false,false,false,false);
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
$all=@($goop,$slice,$inputReal,$genWire,$fixture) -join [char]10
$headers=[regex]::Matches($all,'(?m)^using [\w.]+;\s*$') | ForEach-Object {$_.Value.Trim()} | Sort-Object -Unique
$all=($headers -join [char]10)+[char]10+[regex]::Replace($all,'(?m)^using [\w.]+;\s*$','')
Add-Type -TypeDefinition $all -CompilerOptions '/langversion:5','/warn:0'
$count=[EtgMultiplayer.W17Spec]::Run()
"PASS W17-01: 39 ownership labels, non-0xAE switch text and three helper bodies match the pinned control; $count runtime checks including real 0xAE Whole/Slice/Shape, offsets 0/9."
