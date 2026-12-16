#requires -Version 7.0
param([ValidatePattern('^[0-9a-f]{8,40}$')][string]$Baseline='68f9f7f9')
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'PacketDomainProjection.ps1')
$repo=Split-Path -Parent $PSScriptRoot
$old=New-PacketDomainIndex -Baseline $Baseline
$cur=New-PacketDomainIndex
$legacy=Get-PacketLegacyCases $old
$v=Get-PacketDomainValidator $cur B04
$cases=@(Get-PacketOuterCases $cur $v)
$expected=@((Get-PacketDomainMap -Domain B04).Opcode)
if ($cases.Count -ne 56 -or (Compare-Object ($cases.Opcode | Sort-Object) ($expected | Sort-Object))) { throw 'B04 ownership differs' }
function Canon([string]$x) { $x -replace '\s','' }
$by=@{}
foreach ($c in $cases) {
    $op=$c.Opcode
    $by[$op]=$c
    $want=$legacy.Shape[$op].Section.Statements.ToString() -replace '\bcount\b','data[offset + 6]' -replace '\brevision\b','data[offset + 7]' -replace 'data\[header \+ 1\]','data[offset + 7]' -replace '\bpacket\b','PacketInput.Slice(data, offset, length)' -replace 'IsCompleteSimpleEnemyRemove','ValidEnemyRemove' -replace 'IsCompleteSimpleEnemyHealth','ValidEnemyHealth'
    $actual=$c.Section.Statements.ToString()
    if ($op -in 0xB6,0xB9,0xBC,0xBD) {
        $whole=$legacy.Whole[$op].Section.Statements[0].Expression.ToString().Replace('data,','PacketInput.Exact(data, offset, length),')
        $want="if (entry==PacketEntry.Whole) { valid=$whole; return true; }"+$want
    }
    if ((Canon $actual) -cne (Canon $want)) { throw ('B04 route drift 0x{0:X2}' -f $op) }
}
function Member($i,[string]$id) { (Get-TestMember -Index $i -Id $id).Source }
$owner='EtgMultiplayer.EtgMultiplayerPlugin'
$types='EtgMultiplayer.'
$focus=0x11,0x13,0x14,0x1A,0x70,0xA4,0xB6,0xB9,0xC2
$nested=Member $cur "T:$owner.PacketActors"
$switch=@($v.Node.Body.Statements)[0]
$focusCases=@(foreach($op in $focus){$by[$op].Section.ToString()})
$projected=$nested.Replace($switch.ToString(),"switch(opcode) { $($focusCases -join [char]10) default: valid=false; return false; }")
if ($nested -ceq $projected) { throw 'Did not project candidate case table' }
$wholeRows=foreach ($op in $focus) { $legacy.Whole[$op].Section.ToString() }
$sliceRows=foreach ($op in $focus) { ($legacy.Shape[$op].Section.ToString() -replace 'return true;','return valid;') }
$shared=foreach($name in 'PacketSlice','CompanionAdmission','DeathStreamWire','EnemyHealthWire','ProjectileWire','BeholsterChargeWire','StatueTrailWire','StatueEyeWire','BashelliskDeathWire','BossChildrenWire') {
    if ($name -eq 'CompanionAdmission') {
        $admission=Get-TestMember -Index $old -Id "T:$types$name"
        $only=@($admission.Node.Members | Where-Object {$_.ToString().Contains('DeathFlags') -and $_.ToString() -notmatch '\b(AIActor|PlayerController)\b'} | ForEach-Object {$_.ToString()})
        "internal static class CompanionAdmission { $($only -join [char]10) }"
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
$plugin=foreach($n in 'ProtocolRevision','MsgEnemyRemove','MsgEnemySpawn','MsgEnemyRequest','MsgEnemyDeath','MsgBossState','BossRecordSize') {
    Const $old $owner $(if($n -eq 'BossRecordSize'){'int'}else{'byte'}) $n
}
$methods=foreach($sig in 'IsCompleteBossState(System.Int32,System.Int32,System.Byte)','IsCompleteEnemySpawn(System.Byte[],System.Int32,System.Int32)','IsCompleteSimpleEnemyRemove(System.Byte[],System.Int32,System.Int32,System.Int32)','IsCompleteSimpleEnemyHealth(System.Byte[],System.Int32,System.Int32,System.Int32,System.Byte)','CopyPacket(System.Byte[],System.Int32,System.Int32)') {
    Member $old "M:$owner.$sig"
}
$program=@"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace EtgMultiplayer {
$($shared -join [char]10)
public static class WireProtocol { $($wire -join ' ') }
public partial class EtgMultiplayerPlugin {
$($plugin -join ' ')
$($methods -join [char]10)
$(Member $cur "T:$owner.PacketEntry")
$(Member $cur "T:$owner.PacketInput")
$(Member $cur "T:$owner.CompletePacketScratch")
$projected
static bool IsFinite(float n) { return !float.IsNaN(n) && !float.IsInfinity(n); }
static bool OldWhole(byte[] data) { switch(data[4]) { $($wholeRows -join [char]10) default:throw new Exception(); } }
static bool OldSlice(byte[] data,int offset,int length) {
    int header=offset+6, count=data[header]; byte revision=data[offset+7], opcode=data[offset+4];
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
    bool want=OldSlice(range,23,b.Length);
    accepted+=want ? 1 : 0;
    Check(PacketActors.TryValidate(range,23,b.Length,op,PacketEntry.Slice,out valid) && valid==want,"Slice "+op);
    Check(PacketActors.TryValidate(range,23,b.Length,op,PacketEntry.Shape,out valid) && valid==want,"Shape "+op);
}
public static void Main() {
    foreach(byte op in new byte[] {0x11,0x13,0x14,0x1A,0x70,0xA4,0xB6,0xB9,0xC2}) {
        for(int n=8;n<170;n++) { byte[] b=Make(n,op); for(int mode=0;mode<4;mode++){b[5]=(byte)mode;b[6]=(byte)mode; Compare(b);} }
    }
    byte[] boss=Make(12+12*BossRecordSize,0x70); boss[6]=12;
    Check(boss.Length>WireProtocol.MaxInnerPayload && OldWhole(boss),"12-record naked BossState");
    Compare(boss);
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
$scratch=Join-Path $repo ('.b04-'+[Guid]::NewGuid().ToString('N'))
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
    "B04 PASS 56 semantic owners and Slice/Shape routes; Framework C#5 runtime projection 9 opcodes ($Baseline)"
} finally {
    $env:TEMP,$env:TMP=$previous
    foreach($path in $ps,$exe){if([IO.File]::Exists($path)){[IO.File]::Delete($path)}}
    [IO.Directory]::Delete($scratch)
}
