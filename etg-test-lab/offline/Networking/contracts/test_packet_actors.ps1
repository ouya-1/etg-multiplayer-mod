#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline='68f9f7f9',[switch]$EnemyStatusWireOnly)
$ErrorActionPreference='Stop'
# Compile the wire independently, without building/loading a plugin index.
function Test-EnemyStatusWire {
    $net=Join-Path $PSScriptRoot '../../../../src/Networking'
    $inputs=@(Join-Path $PSScriptRoot 'EnemyStatusWireTests.cs')
    foreach ($unit in 'EnemyStatusWire','PacketSlice','Protocol','ReliableStream') {
        $inputs+=Join-Path $net "EtgMultiplayer$unit.cs"
    }
    $dir=Join-Path ([IO.Path]::GetTempPath()) ('status-wire-'+[guid]::NewGuid().ToString('N'))
    [void][IO.Directory]::CreateDirectory($dir)
    $oldTemp,$oldTmp=$env:TEMP,$env:TMP
    $exe=Join-Path $dir 'Status.exe'
    try {
        $env:TEMP=$env:TMP=$dir
        & (Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe') /nologo /langversion:5 /optimize+ /target:exe "/out:$exe" @inputs
        "EnemyStatusWire compile exit=$LASTEXITCODE"
        if ($LASTEXITCODE) { throw "Wire compile failed ($LASTEXITCODE)" }
        & $exe
        "EnemyStatusWire run exit=$LASTEXITCODE"
        if ($LASTEXITCODE) { throw "Wire checks failed ($LASTEXITCODE)" }
    } finally {
        $env:TEMP,$env:TMP=$oldTemp,$oldTmp
        if ([IO.File]::Exists($exe)) { [IO.File]::Delete($exe) }
        [IO.Directory]::Delete($dir)
    }
}
Test-EnemyStatusWire
if ($EnemyStatusWireOnly) {return}
. (Join-Path $PSScriptRoot '../../../contracts/PacketDomainProjection.ps1')
$old=New-PacketDomainIndex -Baseline $Baseline
$cur=New-PacketDomainIndex
$legacy=Get-PacketLegacyCases $old
$v=Get-PacketDomainValidator $cur B04
$cases=@(Get-PacketOuterCases $cur $v)
$expected=@((Get-PacketDomainMap -Domain B04).Opcode)
if ($cases.Count -ne 56 -or (Compare-Object ($cases.Opcode | Sort-Object) ($expected | Sort-Object))) { throw 'B04 ownership differs' }
function Canon([string]$x) { $x -replace '\s','' }
$actorFields=@{
    0x10='EnemySnapWire.Message'; 0x11='ActorPacketWire.MsgEnemyRemove'; 0x13='ActorPacketWire.MsgEnemySpawn'
    0x14='ActorPacketWire.MsgEnemyRequest'; 0x1A='DeathStreamWire.MsgEnemyDeath'
    0x70='ActorPacketWire.MsgBossState'; 0x75='ActorPacketWire.MsgBossAssembly'; 0x76='ActorPacketWire.MsgBossAssemblyAck'
    0x90='JammedRules.MsgAssign'; 0x91='JammedRules.MsgState'; 0x92='LordOfTheJammedRules.MsgPulse'; 0x93='LordOfTheJammedRules.MsgState'
}
$getModel=[Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel',[type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
$model=$getModel.Invoke($cur.Compilation,[object[]]@($v.Node.GetLocation().SourceTree,$false))
$by=@{}
foreach ($c in $cases) {
    $op=$c.Opcode
    $by[$op]=$c
    # Compare numeric ownership across the two independently bound indexes.
    if ($actorFields.ContainsKey($op)) {
        $label=@($c.Section.Labels | Where-Object { $_.Value.ToString() -ceq $c.Name })[0]
        $field=[Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model,$label.Value,[Threading.CancellationToken]::None).Symbol
        if (!$field -or [Microsoft.CodeAnalysis.DocumentationCommentId]::CreateDeclarationId($field) -cne ('F:EtgMultiplayer.'+$actorFields[$op]) -or
            $legacy.Shape[$op].Opcode -ne $op -or $legacy.Whole[$op].Opcode -ne $op) { throw ('B04 wire binding drift 0x{0:X2}' -f $op) }
    } elseif ($op -in 0x1B,0x8B) {
        if ($legacy.Shape[$op].Opcode -ne $op -or $legacy.Whole[$op].Opcode -ne $op) { throw ('wire opcode drift 0x{0:X2}' -f $op) }
    } elseif ($c.Name -cne $legacy.Shape[$op].Name) { throw ('B04 label drift 0x{0:X2}' -f $op) }
    $want=$legacy.Shape[$op].Section.Statements.ToString() -replace '\bcount\b','data[offset + 6]' -replace '\brevision\b','data[offset + 7]' -replace 'data\[header \+ 1\]','data[offset + 7]' -replace '\bpacket\b','PacketInput.Slice(data, offset, length)' -replace 'IsCompleteSimpleEnemyRemove','ValidEnemyRemove'
    $actual=$c.Section.Statements.ToString()
    if ($op -in 0xB6,0xB9,0xBC,0xBD) {
        $whole=$legacy.Whole[$op].Section.Statements[0].Expression.ToString().Replace('data,','PacketInput.Exact(data, offset, length),')
        $want="if (entry==PacketEntry.Whole) { valid=$whole; return true; }"+$want
    }
    # Compare the frozen route with the current wire owners.
    $want = $want.Replace('ProtocolRevision','WireProtocol.Revision')
    if ($op -eq 0x13) { continue }
    $want = $want.Replace('ValidEnemyStatusPacketSlice(','EnemyStatusWire.Validate(')
    if ($op -eq 0x1B) {
        $want=$want.Replace('ValidateEnemyShardBurst(data, WireProtocol.Revision, offset, length)','EnemyShardFxWire.ValidateRange(data, offset, length, WireProtocol.Revision)')
    }
    $want = $want -creplace '\bBossAssemblyPacketSize\b','ActorPacketWire.BossAssemblyPacketSize' -creplace '\bPacketSize\b','WireProtocol.BasePacketSize'
    if ($op -eq 0xC2) {
        # The frozen router had a private C2 helper; the current shared wire validator is its successor.
        $want=$want.Replace('IsCompleteSimpleEnemyHealth(data, offset, length, data[offset + 6], data[offset + 7])','EnemyHealthWire.ValidateRange(data, offset, length, WireProtocol.Revision)')
    }
    if ((Canon $actual) -cne (Canon $want)) { throw ('B04 route drift 0x{0:X2}' -f $op) }
}
function Member($i,[string]$id) { (Get-TestMember -Index $i -Id $id).Source }
$owner='EtgMultiplayer.EtgMultiplayerPlugin'
$types='EtgMultiplayer.'
$focus=0x10,0x11,0x13,0x14,0x1A,0x1B,0x70,0x75,0x76,0x8B,0x90,0x91,0x92,0x93,0xA4,0xB6,0xB9,0xC2
$actor=Get-TestMember -Index $cur -Id 'T:EtgMultiplayer.PacketActors'
if ($cur.Compilation.GetTypeByMetadataName("$owner+PacketActors")) { throw 'Nested actor validator remains' }
$aliases=$actor.Node.Parent.Usings.ToString()
$candidate=$actor.Source
$switch=@($v.Node.Body.Statements)[0]
$focusCases=@(foreach($op in $focus){$by[$op].Section.ToString()})
$projected=$candidate.Replace($switch.ToString(),"switch(opcode) { $($focusCases -join [char]10) default: valid=false; return false; }")
if ($candidate -ceq $projected) { throw 'Did not project candidate case table' }
$wholeRows=foreach ($op in $focus) { 'case '+$legacy.Whole[$op].Name+': '+$legacy.Whole[$op].Section.Statements.ToString().Replace('EnemyHealthWire.','LegacyEnemyHealthWire.') }
$sliceRows=foreach ($op in $focus) { 'case '+$legacy.Shape[$op].Name+': '+($legacy.Shape[$op].Section.Statements.ToString().Replace('EnemyHealthWire.','LegacyEnemyHealthWire.') -replace 'return true;','return valid;') }
$shared=foreach($name in 'PacketSlice','CompanionAdmission','EnemyHealthWire','ProjectileWire','BeholsterChargeWire','StatueTrailWire','StatueEyeWire','BashelliskDeathWire','BossChildrenWire') {
    if ($name -eq 'CompanionAdmission') {
        $admission=Get-TestMember -Index $old -Id "T:$types$name"
        $only=@($admission.Node.Members | Where-Object {$_.ToString().Contains('DeathFlags') -and $_.ToString() -notmatch '\b(AIActor|PlayerController)\b'} | ForEach-Object {$_.ToString()})
        "internal static class CompanionAdmission { $($only -join [char]10) }"
    } elseif ($name -eq 'EnemyHealthWire') {
        (Member $old "T:$types$name").Replace('class EnemyHealthWire','class LegacyEnemyHealthWire')
        Member $cur "T:$types$name"
    } else { Member $old "T:$types$name" }
}
function Const($index,[string]$type,[string]$kind,[string]$name,[string]$suffix='') {
    $ownerType=$index.Compilation.GetTypeByMetadataName($type)
    $members=[Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers',[type[]]@([string]))
    $symbol=($members.Invoke($ownerType,[object[]]@($name)))[0]
    $field=[Microsoft.CodeAnalysis.IFieldSymbol]
    if (!$field.GetProperty('HasConstantValue').GetValue($symbol)) {throw "Cannot bind $type.$name"}
    "const $kind $name = $($field.GetProperty('ConstantValue').GetValue($symbol))$suffix;"
}
$wire=foreach($n in 'DatagramBudget','MaxInnerPayload','Magic','Revision') {
    $kind = if($n -eq 'Magic'){'uint'}elseif($n -eq 'Revision'){'byte'}else{'int'}
    'public '+(Const $old "$($types)WireProtocol" $kind $n $(if($kind -eq 'uint'){'u'}else{''}))
}
$plugin=foreach($n in 'ProtocolRevision','MsgEnemySnap','MsgEnemyRemove','MsgEnemySpawn','MsgEnemyRequest','MsgEnemyDeath','MsgBossState','BossRecordSize','MsgBossAssembly','MsgBossAssemblyAck','BossAssemblyPacketSize','PacketSize','MsgJammedAssign','MsgJammedState','MsgLotJPulse','MsgLotJState') {
    Const $old $owner $(if($n -in 'BossRecordSize','BossAssemblyPacketSize','PacketSize'){'int'}else{'byte'}) $n
}
$methods=foreach($sig in 'IsCompleteBossState(System.Int32,System.Int32,System.Byte)','IsCompleteEnemySpawn(System.Byte[],System.Int32,System.Int32)','IsCompleteSimpleEnemyRemove(System.Byte[],System.Int32,System.Int32,System.Int32)','IsCompleteSimpleEnemyHealth(System.Byte[],System.Int32,System.Int32,System.Int32,System.Byte)','ValidateEnemyShardBurst(System.Byte[],System.Byte,System.Int32,System.Int32)','CopyPacket(System.Byte[],System.Int32,System.Int32)') {
    (Member $old "M:$owner.$sig").Replace('EnemyHealthWire.','LegacyEnemyHealthWire.')
}
# Ingress still consumes these aliases; none are injected into the candidate fixture.
$bridge=Get-TestMember -Index $cur -Id "T:$owner.ActorPacketAccess"
foreach($member in $bridge.Node.Members) {
    if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        throw "Unexpected nonconstant ingress bridge member: $member"
    }
    $field=$member.Declaration.Variables[0]
    if ('const' -notin $member.Modifiers.ValueText -or $member.Declaration.Variables.Count -ne 1 -or
        $field.Initializer.Value.ToString() -cne ('EtgMultiplayerPlugin.'+$field.Identifier.ValueText)) {
        throw "ActorPacketAccess must alias the original constant: $field"
    }
}
$packetInput=Get-PacketInputProjection $cur
$program=@"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace EtgMultiplayer {
$($packetInput.Usings)
$($packetInput.Source)
}
namespace EtgMultiplayer {
$aliases
$(Member $cur 'T:EtgMultiplayer.PacketEntry')
$projected
$($shared -join [char]10)
$(Member $cur 'T:EtgMultiplayer.ActorPacketWire')
$(Member $cur 'T:EtgMultiplayer.EnemySnapWire')
$(Member $cur 'T:EtgMultiplayer.EnemyGunPose')
$(Member $cur 'T:EtgMultiplayer.DeathStreamWire')
$(Member $cur 'T:EtgMultiplayer.EnemyShardFxWire')
$(Member $cur 'T:EtgMultiplayer.EnemyStatusWire')
$(Member $cur 'T:EtgMultiplayer.JammedRules')
$(Member $cur 'T:EtgMultiplayer.LordOfTheJammedRules')
public static class WireProtocol { $($wire -join ' ') $(Member $cur 'F:EtgMultiplayer.WireProtocol.BasePacketSize') }
public partial class EtgMultiplayerPlugin {
// Frozen methods below bind their original wire types; PacketActors binds the current namespace types.
$(Member $old 'T:EtgMultiplayer.EnemySnapWire')
$(Member $old 'T:EtgMultiplayer.EnemyGunPose')
$(Member $old 'T:EtgMultiplayer.DeathStreamWire')
$($plugin -join ' ')
$(Member $old "F:$owner.MsgEnemyStatus")
$(Member $old "F:$owner.EnemyStatusRecordSize")
$(Member $old "M:$owner.ValidEnemyStatusPacket(System.Byte[])")
$(Member $old "M:$owner.ValidEnemyStatusPacketSlice(EtgMultiplayer.PacketSlice)")
$(foreach ($n in 'MsgEnemyShardBurst','EnemyShardBurstHeaderSize','EnemyShardBurstRecordSize','EnemyShardBurstMaxRecords') { Member $old "F:$owner.$n" })
$($methods -join [char]10)
$(Member $old 'T:EtgMultiplayer.JammedRules')
$(Member $old 'T:EtgMultiplayer.LordOfTheJammedRules')
static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
static bool OldWhole(byte[] data) { switch(data[4]) { $($wholeRows -join [char]10) default:throw new Exception(); } }
static bool OldSlice(byte[] data,int offset,int length) {
    int header=offset+6, count=data[header]; byte revision=data[offset+7], opcode=data[offset+4];
    PacketSlice packet=new PacketSlice(data,offset,length);
    bool valid; switch(opcode) { $($sliceRows -join [char]10) default:throw new Exception(); }
}
static int checks, accepted;
static byte[] Make(int n,byte op) {
    byte[] b=new byte[n]; Buffer.BlockCopy(BitConverter.GetBytes(WireProtocol.Magic),0,b,0,4);
    b[4]=op; b[7]=ProtocolRevision; return b;
}
static void Check(bool ok,string what) { if(!ok) { Console.Error.WriteLine(what); Environment.Exit(2); } checks++; }
static void Compare(byte[] b) {
    byte[] range=new byte[b.Length+43]; Buffer.BlockCopy(b,0,range,23,b.Length);
    bool valid; byte op=b[4];
    Check(PacketActors.TryValidate(b,0,b.Length,op,PacketEntry.Whole,out valid) && valid==OldWhole(b),"Whole "+op);
    Check(PacketActors.TryValidate(b,0,b.Length,op,PacketEntry.Slice,out valid) && valid==OldSlice(b,0,b.Length),"exact Slice "+op);
    bool want=OldSlice(range,23,b.Length);
    accepted+=want ? 1 : 0;
    Check(PacketActors.TryValidate(range,23,b.Length,op,PacketEntry.Slice,out valid) && valid==want,"Slice "+op);
    Check(PacketActors.TryValidate(range,23,b.Length,op,PacketEntry.Shape,out valid) && valid==want,"Shape "+op);
}
public static void Main() {
    foreach(byte op in new byte[] {$($focus -join ', ')}) {
        for(int n=8;n<170;n++) { byte[] b=Make(n,op); for(int mode=0;mode<4;mode++){b[5]=(byte)mode;b[6]=(byte)mode; Compare(b);} }
    }
    foreach(byte count in new byte[]{0,1,2,41,42}) {
        byte[] shard=Make(8+28*count,0x1B); shard[6]=count;
        for(int i=0;i<count;i++) for(int j=20;j<26;j++) shard[8+28*i+j]=0x71;
        Check(OldWhole(shard)==(count>0 && count<=41),"frozen ShardBurst count "+count);
        Compare(shard);
        if(count==0 || count>41) continue;
        foreach(int k in new int[]{0,5,6,7,shard.Length-2,shard.Length-1}){
            shard[k]^=1; Compare(shard); shard[k]^=1;
        }
    }
    foreach(byte count in new byte[]{0,1,59,60,61,68}) {
        byte[] status=Make(8+17*count,0x8B);status[5]=239;status[6]=count;
        Check(OldWhole(status)==(count<=60),"frozen EnemyStatus count "+count);
        Compare(status);
        if(count==0 || count>60) continue;
        status[status.Length-1]=3;Compare(status);status[status.Length-1]=0;
        for(int k=status.Length-5;k<status.Length-1;k++)status[k]=255;
        status[status.Length-5]=254;Compare(status);
    }
    foreach(byte[] packet in new byte[][] {
        Make(128,0x75), Make(24,0x76),
        JammedRules.BuildAssignPacket(1,1,1,1,true,false,false,1,0.25f,20,30),
        JammedRules.BuildStatePacket(1,1,new int[]{7},new byte[]{1},0,1,0,1),
        LordOfTheJammedRules.BuildPulsePacket(1,1,10,1),
        LordOfTheJammedRules.BuildStatePacket(1,1,true,10,1,0) }) {
        Check(OldWhole(packet),"frozen valid "+packet[4]); Compare(packet);
        byte[] cut=new byte[packet.Length-1]; Array.Copy(packet,cut,cut.Length);
        Check(!OldWhole(cut),"frozen short "+packet[4]); Compare(cut);
        packet[7]--; Check(OldWhole(packet)==(packet[4]==0x76),"revision rule "+packet[4]); Compare(packet);
    }
    byte[] boss=Make(12+12*BossRecordSize,0x70); boss[6]=12;
    Check(boss.Length>WireProtocol.MaxInnerPayload && OldWhole(boss),"12-record naked BossState");
    Compare(boss);
    boss[7]--; Compare(boss);
    boss=Make(12+13*BossRecordSize,0x70); boss[6]=13; Compare(boss);
    foreach(byte size in new byte[]{0,1,7,255}) {
        for(int tail=-1;tail<=1;tail++) {
            byte[] spawn=Make(9+size+tail,0x13);
            if(spawn.Length>8) spawn[8]=size;
            Compare(spawn);
        }
    }
    byte[] snap=Make(26,0x10); snap[6]=1; snap[21]=0x10; Compare(snap); // 10-byte record + optional clip FPS.
    snap[21]=0x80; Compare(snap); snap[21]=0x10; snap[5]=1; Compare(snap); snap[5]=0; snap[7]--; Compare(snap);
    for(int f=0;f<=255;f++) {
        byte[] batch=Make(14,0x11);batch[6]=2;batch[10]=3;batch[13]=(byte)f;
        Check(OldWhole(batch)==(f<=4 || (f>=8 && f<=11)),"frozen final remove flags "+f); Compare(batch);
    }
    foreach(byte f in new byte[] {0,1,2,3,CompanionAdmission.DeathFlagsSilentRetire,CompanionAdmission.DeathFlagsDisplacerImage,255}) {
        byte[] r=Make(11,0x11);r[6]=1;r[10]=f;Compare(r); }
    byte[] hp=Make(EnemyHealthWire.HeaderSize+EnemyHealthWire.RecordSize,0xC2);hp[6]=1;Compare(hp);
    Buffer.BlockCopy(BitConverter.GetBytes(float.PositiveInfinity),0,hp,EnemyHealthWire.HeaderSize+EnemyHealthWire.CurrentOffset,4);Compare(hp);
    byte[] b9=Make(8,0xB9);bool valid;
    PacketActors.TryValidate(b9,0,8,0xB9,PacketEntry.Whole,out valid);
    Check(!valid && BashelliskDeathWire.LastRejection!=null,"Whole diagnostic");
    string diagnostic=BashelliskDeathWire.LastRejection;
    PacketActors.TryValidate(b9,0,8,0xB9,PacketEntry.Slice,out valid);
    Check(!valid && object.ReferenceEquals(diagnostic,BashelliskDeathWire.LastRejection),"Slice leaves diagnostic alone");
    Check(!PacketActors.TryValidate(null,0,0,0x0F,PacketEntry.Shape,out valid) && !valid,"special not owned");
    Console.WriteLine("B04 parity checks="+checks+" valid-slice-samples="+accepted);
}
}}
"@
$csc=(Get-TestInputPlainItem (Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe')).FullName
$scratch=Join-Path (Get-TestInputPlainItem ([IO.Path]::GetTempPath())).FullName ('etgm-b04-'+[Guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($scratch)
$ps=Join-Path $scratch 'Probe.cs';$exe=Join-Path $scratch 'Probe.exe'
$previous=$env:TEMP,$env:TMP
try {
    $env:TEMP=$env:TMP=$scratch
    [IO.File]::WriteAllText($ps,$program)
    & $csc /nologo /langversion:5 /target:exe "/out:$exe" $ps
    if($LASTEXITCODE){throw "Framework compile exit $LASTEXITCODE"}
    & $exe
    if($LASTEXITCODE){throw "Runtime differential exit $LASTEXITCODE"}
    "B04 PASS 56 semantic owners and Slice/Shape routes; Framework C#5 runtime projection $($focus.Count) opcodes ($Baseline)"
} finally {
    $env:TEMP,$env:TMP=$previous
    foreach($path in $ps,$exe){if([IO.File]::Exists($path)){[IO.File]::Delete($path)}}
    [IO.Directory]::Delete($scratch)
}
