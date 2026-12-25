#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline = '68f9f7f9')
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
. (Join-Path $PSScriptRoot '../../../support/steam-evidence/OfflineFixture.ps1')
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$sourceDir = Join-Path $repo 'src'
$sourceFiles = @(Get-ChildItem -LiteralPath $sourceDir -Recurse -File -Force)
function Resolve-CurrentSource([string]$leaf) {
    $found = $sourceFiles.Where({ $_.Name -ieq $leaf })
    if ($found.Count -ne 1) { throw "Expected one $leaf under $sourceDir, found $($found.Count)" }
    $found[0].FullName
}
$base=New-PacketDomainIndex -Baseline $Baseline
$now=New-PacketDomainIndex
# Project exact production types and protocol constants; no game or plugin in this unit.
$requestUnit = @(
    'using System; using System.Runtime.InteropServices; namespace EtgMultiplayer {'
    foreach ($type in 'PacketSlice','BigShotgunFrame','BigShotgunWire') { (Get-TestMember -Index $now -Id "T:EtgMultiplayer.$type").Source }
    'internal static class WireProtocol {'
    foreach ($name in 'Magic','Revision') { (Get-TestMember -Index $now -Id "F:EtgMultiplayer.WireProtocol.$name").Source }
    '}'
    @'
public static class BigShotgunRequestWireTests
{
    public static void Run()
    {
        int checks=0;
        int[] at = {0,4,5,5,5,6,7,8,8,8,12,16,16,20,20,24,25,26,27,36,36,28};
        int[] value = {0,0x6E,0,3,4,1,0,-1,65535,65536,0,0x7FC00000,0x7F800000,
            unchecked((int)0xFF800000),0x7FC00000,5,17,1,1,0x7F800000,0x7FC00000,123};
        bool[] valid = {false,false,false,true,false,false,false,false,true,false,false,false,false,
            false,false,false,false,false,false,false,false,true};
        foreach (int offset in new int[] {0,11}) {
            byte[] b=new byte[offset+88];
            Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,offset,4);
            b[offset+4]=0x7D; b[offset+5]=1; b[offset+7]=WireProtocol.Revision;
            b[offset+12]=1; b[offset+24]=6; b[offset+25]=18;
            foreach(int n in new int[] {39,40,41,88}) {
                if(BigShotgunWire.ValidRequestSlice(new PacketSlice(b,offset,n),WireProtocol.Revision)!=(n==40))
                    throw new Exception("request length "+n);
                checks++;
            }
            for(int i=0;i<at.Length;i++) {
                byte[] c=(byte[])b.Clone(); int p=at[i];
                if(p==0 || p==8 || p==12 || p==16 || p==20 || p==36)
                    Buffer.BlockCopy(BitConverter.GetBytes(value[i]),0,c,offset+p,4);
                else c[offset+p]=(byte)value[i];
                if(BigShotgunWire.ValidRequestSlice(new PacketSlice(c,offset,40),WireProtocol.Revision)!=valid[i])
                    throw new Exception("request vector "+i);
                checks++;
            }
            PacketSlice slice=new PacketSlice(b,offset,40);
            int hits=0; for(int i=0;i<8192;i++) if(BigShotgunWire.ValidRequestSlice(slice,WireProtocol.Revision)) hits++;
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<65536;i++) if(BigShotgunWire.ValidRequestSlice(slice,WireProtocol.Revision)) hits++;
            long delta=GC.GetAllocatedBytesForCurrentThread()-start;
            if(hits!=73728 || delta!=0) throw new Exception("request hits="+hits+" bytes="+delta);
        }
        Console.WriteLine("BigShotgun request C#5 no-plugin checks="+checks+" offsets=0/11 65536 calls/offset 0B");
    }
}
'@
    '}'
) -join [Environment]::NewLine
Add-Type -TypeDefinition $requestUnit -CompilerOptions '/langversion:5','/optimize+'
[EtgMultiplayer.BigShotgunRequestWireTests]::Run()
$legacy=Get-PacketLegacyCases $base
$validator=Get-PacketDomainValidator $now B05
$policyType='EtgMultiplayer.WorldPacketShapePolicy'
if ($validator.Node.ReturnType.ToString() -cne 'bool' -or 'internal' -cnotin $validator.Node.Modifiers.ValueText -or
    'static' -cnotin $validator.Node.Modifiers.ValueText) { throw "Expected internal static bool $policyType.TryValidate" }
$from=@(Get-PacketOuterCases $now $validator)
$want=@(Get-PacketDomainMap -Domain B05 | ForEach-Object Opcode)
if ($from.Count -ne 39 -or @(Compare-Object ($want | Sort-Object) ($from.Opcode | Sort-Object)).Count) {
    throw 'World ownership differs from the B05 opcode map'
}
# Compile the real pinned switch sections and candidate sections for these routes.
# Whole, offset-zero Shape, and nonzero slices are checked independently.
$exec=@(Expand-PacketOpcodes '0C 12 48-49 4C-4F 6C 74 7C 85-8A 8C-8D A0-A3 DD EC EE F9')
$index=@{}; foreach($case in $from) {$index[$case.Opcode]=$case}
function Cases($table) {
    foreach($op in $exec){
        $r=$table[$op]; if(!$r){throw "Missing 0x$('{0:X2}' -f $op)"}
        ("case 0x{0:X2}: {{ " -f $op)+(($r.Section.Statements | ForEach-Object ToString) -join [char]10)+' }'
    }
}
$owner='EtgMultiplayer.EtgMultiplayerPlugin'
$members=@()
foreach($field in 'Magic','ProtocolRevision','PacketSize','MaxPeers','EnvironmentAckBusy',
    'CorpseMaxRecordsPerPacket','CorpseRemovalMaxPerPacket','CorpseRecordSize','CorpseKickRecordSize',
    'CorpseBlastFxHeader','CorpseBlastFxMaxPoints','CorpseBlastFxPointSize','MineCartPacketSize','MineCartOpBoard',
    'MineCartOpPose','MineCartKindState','MineCartRiderCountOffset','MineCartCapacity','MineCartDriverOffset',
    'MineCartNoDriver','RoomRecordSize'){
    $members+=(Get-TestMember -Index $base -TypeName $owner -Kind Field -Name $field).Source
}
$members+=(Get-TestMember -Index $base -TypeName $owner -Kind Method -Name IsCompleteRoomStatePacket).Source
$members+=(Get-TestMember -Index $base -TypeName $owner -Kind Method -Name IsCompleteTableFlipSlice).Source
$switch = @($validator.Node.Body.Statements | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.SwitchStatementSyntax] })[0]
$keep = @(($exec + @(0x0B,0x0F)) | ForEach-Object { if (!$index[$_]) { throw "Missing live case $_" }; $index[$_].Name })
$projected = @(
    $validator.Source.Substring(0,$switch.OpenBraceToken.Span.End - $validator.Start)
    foreach ($section in $switch.Sections) {
        $labels = @($section.Labels | Where-Object { !$_.Value -or $_.Value.ToString() -cin $keep })
        if (!$labels.Count) { continue }
        foreach ($label in $labels) { $label.ToString() }
        $section.Statements.ToString()
    }
    $validator.Source.Substring($switch.CloseBraceToken.Span.Start - $validator.Start)
) -join [Environment]::NewLine
$flip = (Get-TestMember -Index $now -TypeName $policyType -Kind Method -Name IsCompleteTableFlipSlice).Source
$roomRule = (Get-TestMember -Index $now -TypeName $policyType -Kind Method -Name IsCompleteRoomStatePacket).Source
$portMethods = 'LogGoopOpsAreaOutOfRange'
$fields = @([regex]::Matches($projected + $flip + $roomRule,'\bPort\.(\w+)') | ForEach-Object { $_.Groups[1].Value } |
    Where-Object { $_ -cnotin $portMethods } | Sort-Object -Unique)
$candidate = @(
    'namespace EtgMultiplayer {'
    $validator.Node.Parent.Parent.Usings.ToString()
    (Get-TestMember -Index $now -Id 'T:EtgMultiplayer.PacketEntry').Source
    'internal static class WorldPacketShapePolicy {'
    $projected
    $flip
    $roomRule
    '}'
    (Get-PacketInputProjection $now).Source
    'internal static class CompatCustomFloorWire { internal static bool IsCompletePacket(byte[] data) { throw new Exception("Shape reached floor validator"); } }'
    'internal static class WorldEnvelopeReceiver { internal static bool IsComplete(byte[] data,int offset,int length) { throw new Exception("Shape reached envelope validator"); } }'
    'public partial class EtgMultiplayerPlugin {'
    (New-TestProjection -Index $now -MemberIds @($fields | ForEach-Object { "F:$owner.$_" })).Code
    'internal static class WorldPacketAccess {'
    (New-TestProjection -Index $now -MemberIds @($fields | ForEach-Object { "F:$owner.WorldPacketAccess.$_" })).Code
    foreach ($name in $portMethods) {
        (Get-TestMember -Index $now -TypeName "$owner+WorldPacketAccess" -Kind Method -Name $name).Source
    }
    '}'
    # Only the side-effecting host log sink is shared with the baseline probe.
    'private static void LogGoopOpsAreaOutOfRange(string source, byte kind, ulong id, float x, float y, int n) { WorldDifferential.LogGoopOpsAreaOutOfRange(source,kind,id,x,y,n); }'
    '} }'
) -join [Environment]::NewLine
$prefix=@'
using System;
namespace EtgMultiplayer {
using Current = EtgMultiplayer.WorldPacketShapePolicy;
public sealed class WorldDifferential {
 private static int diagnostics;
 internal static void LogGoopOpsAreaOutOfRange(string source, byte kind, ulong opId, float x, float y, int n) {
  if (source != "wire-range") throw new Exception("diagnostic route"); diagnostics++;
 }
'@
$run=@'
 private static void SetMagic(byte[] b) { Buffer.BlockCopy(BitConverter.GetBytes(Magic),0,b,0,4); }
 private static int checks, accepted;
 private const int RoomRecordWithClearStamp=RoomRecordSize+1;
 private static void Expect(bool ok,string why) { if(!ok)throw new Exception(why); checks++; }
 private static bool Expected(byte[] packet,bool legacy) {
  if(packet[4]!=0x74) return legacy;
  int count=packet[6];
  bool header=packet[7]==ProtocolRevision && count<=128;
  Expect(legacy==(header && packet.Length==12+count*RoomRecordSize),"legacy room shape");
  return header && packet.Length==12+count*RoomRecordWithClearStamp;
 }
 private static void Compare(byte[] exact) {
  byte op=exact[4]; int n=exact.Length;
  bool v, old, claimed;
  diagnostics=0; old=LegacyWhole(exact); int logs=diagnostics;
  diagnostics=0; claimed=Current.TryValidate(exact,0,n,op,PacketEntry.Whole,out v);
  Expect(claimed && v==Expected(exact,old) && diagnostics==logs,"Whole 0x"+op.ToString("X2")+" len="+n);
  if(v)accepted++;
  byte[] guarded=new byte[n+29]; for(int i=0;i<guarded.Length;i++)guarded[i]=0xD3;
  Buffer.BlockCopy(exact,0,guarded,11,n);
  diagnostics=0; bool handled=LegacyShape(guarded,11,n,op,out old);logs=diagnostics;
  diagnostics=0; claimed=Current.TryValidate(guarded,11,n,op,PacketEntry.Slice,out v);
  Expect(handled && claimed && v==Expected(exact,old) && diagnostics==logs,"Slice 0x"+op.ToString("X2")+" len="+n);
  diagnostics=0; bool expected=LegacyShape(exact,0,n,op,out old); logs=diagnostics;
  diagnostics=0; claimed=Current.TryValidate(exact,0,n,op,PacketEntry.Shape,out v);
  Expect(expected && claimed && v==Expected(exact,old) && diagnostics==logs,"Shape 0x"+op.ToString("X2")+" len="+n);
 }
 public static int Main() {
  try { Run(); return 0; } catch(Exception ex) { Console.Error.WriteLine(ex.Message); return 1; }
 }
 private static void Run() {
  foreach(byte special in new byte[]{0x0B,0x0F}) {
   byte[] header=new byte[8]; SetMagic(header); header[4]=special; header[7]=ProtocolRevision;
   bool valid;
   Expect(!Current.TryValidate(header,0,header.Length,special,PacketEntry.Shape,out valid) && !valid,"special Shape handled");
  }
  Console.WriteLine("B05_OWNERSHIP PASS opcodes=39 specialShapeUnhandled=2");
  byte[] ops={__OPS__};
  Random rng=new Random(2489);
  foreach(byte op in ops) {
   for(int n=8;n<=280;n++){
    for(int j=0;j<5;j++){
     byte[] b=new byte[n];
     if(j==4)rng.NextBytes(b);
     SetMagic(b); b[4]=op;
     b[5]=ProtocolRevision; b[6]=(byte)(j==1?1:j==2?255:j==3?7:0); b[7]=ProtocolRevision;
     Compare(b);
    }
   }
  }
  foreach(byte count in new byte[]{2,128,129}) {
   int size=12+count*RoomRecordWithClearStamp;
   foreach(int length in new int[]{12+count*RoomRecordSize,size-1,size,size+1}) {
    byte[] room=new byte[length]; SetMagic(room); room[4]=0x74; room[6]=count; room[7]=ProtocolRevision;
    Compare(room); room[7]^=1; Compare(room);
   }
  }
  byte[] table=new byte[32];SetMagic(table);table[4]=0x7C;table[7]=ProtocolRevision;table[27]=255;
  Compare(table);bool v;
  Expect(Current.TryValidate(table,0,table.Length,0x7C,PacketEntry.Whole,out v)&&v,"positive table flip");
  table[28]=1;Compare(table);
  Expect(Current.TryValidate(table,0,table.Length,0x7C,PacketEntry.Whole,out v)&&!v,"ownerless flip cannot carry binding");
  Expect(accepted>0,"non-vacuous positives");
  Console.WriteLine("B05_DIFF PASS opcodes="+ops.Length+" checks="+checks+" wholeAccepted="+accepted+" offsets=0/11");
 }
}
}
'@
$run=$run.Replace('__OPS__',($exec -join ','))
$src = (@($prefix) + $members + @('private static bool LegacyWhole(byte[] data) { switch(data[4]) {') +
    @(Cases $legacy.Whole) + @('default: return false; } }',
    'private static bool LegacyShape(byte[] data,int offset,int length,byte opcode,out bool valid) { valid=false; int header=offset+6; byte count=data[header]; byte revision=data[offset+7]; PacketSlice packet=new PacketSlice(data,offset,length); switch(opcode){') +
    @(Cases $legacy.Shape) + @('default: return false; } }',$run,$candidate)) -join [char]10
$fixtureRun=New-OfflineFixture '' 'etgm-world-diff-'
try {
    $cs=Join-Path $fixtureRun.Scratch 'WorldDifferential.cs'
    $exe=Join-Path $fixtureRun.Scratch 'WorldDifferential.exe'
    [IO.File]::WriteAllText($cs,$src,[Text.UTF8Encoding]::new($true))
    $wire=@('PacketSlice','Protocol','GoopWire','ForgeHammerWire','CrestOfferingWire','DoorLockWire','SharedKeysCore','DifficultyRules','MapTeleportWire','ChallengeRoomWire','ChallengePlaceableWire','ChallengeCircleWire','MinigameAuthorityWire','ReliableStream') |
        ForEach-Object { Resolve-CurrentSource "EtgMultiplayer$_.cs" }
    $csc=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $compile=Invoke-OfflineFixtureProcess $fixtureRun $csc (@('/nologo','/langversion:5','/optimize+','/warn:0','/codepage:65001','/utf8output',"/out:$exe",$cs) + $wire) 'compile'
    if($compile.ExitCode){throw "C#5 compile failed: $($compile.Text)"}
    $test=Invoke-OfflineFixtureProcess $fixtureRun $exe @() 'test'
    $test.Text
    if($test.ExitCode){throw "B05 differential failed: $($test.ExitCode)"}
} finally {
    Remove-OfflineFixtureScratch $fixtureRun
}
