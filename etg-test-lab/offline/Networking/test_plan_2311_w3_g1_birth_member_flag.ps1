#requires -Version 7.0
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$src = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
function Read-BirthSource([string]$name) {
    [IO.File]::ReadAllText((Resolve-GameplaySourceLeaf $src "EtgMultiplayer$name.cs"))
}
# The B10 helper only exposes the real packet-entry ownership projection.
. (Join-Path $PSScriptRoot '../../offline/Gameplay/test_wf6_enemy_hit_pool.ps1') -ProjectionOnly
function BirthDeclaration([string]$id) {
    # The shared Roslyn helper probes Parameters on all symbol kinds.
    Set-StrictMode -Off
    (Get-TestMember -Index $idx -Id $id).Source
}
$idx = New-PacketDomainIndex
$projection = Get-B10CombatProjection $idx 0x30
$protocol = Read-BirthSource Protocol
$layout = BirthDeclaration 'T:EtgMultiplayer.ShotRecordLayout'
$constants = @('Magic','Revision','EnvelopeSize' | ForEach-Object {
    BirthDeclaration "F:EtgMultiplayer.WireProtocol.$_"
}) -join [Environment]::NewLine
$hostFields = @('ProjectileSourceOffset','ProjectileHeaderSize','ProjectileRecordSize','MsgProjectileSnapshot' |
    ForEach-Object { BirthDeclaration "F:EtgMultiplayer.EtgMultiplayerPlugin.$_" }) -join [Environment]::NewLine
$portFields = @('Magic','SnapshotType','Revision','SourceOffset' |
    ForEach-Object { BirthDeclaration "F:EtgMultiplayer.EtgMultiplayerPlugin.ProjectileBirthHost.$_" }) -join [Environment]::NewLine
$portFields = $portFields.Replace('EtgMultiplayerPlugin.Magic','WireProtocol.Magic')
$wire = Read-BirthSource ProjectileWire
$policy = (Read-BirthSource BirthGroupPolicy) -replace '(?m)^using [^;]+;', ''
$router = 'EtgMultiplayer.ProjectileSnapshotRouter'
$birth = 'EtgMultiplayer.ProjectileBirthGroupFlow'
$ordinary = (Get-TestMember -Index $idx -TypeName $router -Kind Method -Name BuildChunk).Node
$member = (Get-TestMember -Index $idx -TypeName $birth -Kind Method -Name FlushBirthGroupBatch).Node
$handler = (Get-TestMember -Index $idx -TypeName $router -Kind Method -Name Receive).Node
function Header($statements, [bool]$isBirth) {
    $seq = @($statements)
    $start = @(for($i=0;$i -lt $seq.Count;$i++){
        if($seq[$i].ToString() -cmatch '^ProjectileWire\.WriteUInt32\(packet, 0, (?:WireProtocol|BirthHost)\.Magic\);$'){$i}
    })
    if($start.Count -ne 1 -or ($start[0]+6) -ge $seq.Count){throw 'Missing actual header write sequence'}
    $header = @($seq[$start[0]..($start[0]+6)] | ForEach-Object { $_.ToString() })
    $flagExpr = if($isBirth){ 'ShotRecordLayout.BirthMemberPacket' } else { '0x00' }
    $clock = if($isBirth){ 'BirthHost.SourceOffset, batchKey' } else { 'sourceOffset, sourceMillis' }
    if($header[4] -cne "packet[7] = $flagExpr;" -or
        $header[6] -cne "ProjectileWire.WriteUInt32(packet, $clock);"){throw 'Mismatched ordinary/member flag or source clock'}
    $header -join [Environment]::NewLine
}
$ordinaryHeader = Header @($ordinary.Body.Statements) $false
$memberLoops = @($member.Body.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Statement.ToString().Contains('BirthHost.Magic')
} | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'chunk' })
if($memberLoops.Count -ne 1){throw 'Missing unique birth-group chunk loop'}
$memberHeader = Header @($memberLoops[0].Statement.Statements) $true

function Receiver($node) {
    $body = @($node.Body.Statements)
    $flag = @($body | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'explicitBirth'
    })
    $profile = @($body | Where-Object {$_.ToString() -ceq 'runtime.ProfileRecords(packet[6]);'})
    if($flag.Count -ne 1 -or $flag[0].ToString() -cne 'bool explicitBirth = packet[7] == ShotRecordLayout.BirthMemberPacket;' -or
        $profile.Count -ne 1 -or $body[0].Condition.ToString() -cne 'packet == null || !ShotRecordLayout.IsCompleteProjectileAt(packet, 0, packet.Length)' -or
        $body[1].Condition.ToString() -cne 'packet[6] == 0' -or
        $body[1].Statement.Statements[0].ToString() -cne 'runtime.Seal(packet);' -or
        $body[1].Statement.Statements[1].ToString() -cne 'return;' -or
        $body[1].Span.End -ge $flag[0].SpanStart -or $flag[0].Span.End -ge $profile[0].SpanStart) {throw 'BIRTH-ROUTE: shape/seal/flag order'}
    $loop = @($body | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ForStatementSyntax] -and $_.Condition.ToString() -ceq 'i < packet[6]'
    })
    if($loop.Count -ne 1){throw 'BIRTH-ROUTE: record loop'}
    $direct = @($loop[0].Statement.Statements)
    $removed = @($direct | Where-Object {$_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq 'tombstoned'})
    if($removed.Count -ne 2 -or $removed[0].Statement.Statements[1].ToString() -cne 'if (!explicitBirth) continue;' -or
        $removed[1].Statement.Statements[0].ToString() -cne 'projectilesState.birthGroupLedger.NoteTombstonedMember(sourceMillis, id, Time.unscaledTime, explicitBirth);' -or
        $removed[1].Statement.Statements[1].ToString() -cne 'continue;'){throw 'BIRTH-ROUTE: deleted ordinary/member split'}
    $new = @($direct | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and $_.Condition.ToString() -ceq '!existed' -and
        $_.Statement.ToString().Contains('MemberAction groupAction')
    })
    if($new.Count -ne 1){throw 'BIRTH-ROUTE: fresh-ID classification'}
    $route = $new[0].Statement.Statements[0]
    $expr = $route.Declaration.Variables[0].Initializer.Value
    if(($expr.DescendantTokens().Text -join '') -cne 'explicitBirth?projectilesState.birthGroupLedger.NoteMember(sourceMillis,id,Time.unscaledTime,explicitBirth):BirthGroupLedger.MemberAction.Passthrough'){
        throw 'BIRTH-ROUTE: ordinary samples cannot fill a member slot'
    }
    [pscustomobject]@{ Flag=$flag[0].ToString(); Skip=$removed[0].Statement.Statements[1].ToString()
        Tomb=$removed[1].Statement.Statements[0].ToString(); Route=$route.ToString() }
}
$receive = Receiver $handler
$guard = 'ShotRecordLayout.IsCompleteProjectileAt(data, offset, length)'
$wholeGuard = if($projection.Domain){$guard}else{$guard.Replace('offset, length','0, data.Length')}
if(!$projection.Shape.ToString().Contains($guard) -or !$projection.Whole.ToString().Contains($wholeGuard)){
    throw '0x30 Whole/Shape admission disconnected'
}
$negative = 0
$routes = @(
    @('packet[7] == ShotRecordLayout.BirthMemberPacket','packet[7] != ShotRecordLayout.BirthMemberPacket'),
    @('if (!explicitBirth) continue;','if (explicitBirth) continue;'),
    @($receive.Tomb,'continue;'),
    @('BirthGroupLedger.MemberAction.Passthrough','BirthGroupLedger.MemberAction.Claim')
)
foreach($change in $routes){
    $live = $handler.ToString()
    if([regex]::Matches($live,[regex]::Escape($change[0])).Count -ne 1){throw "Ambiguous birth mutation: $($change[0])"}
    $bad = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($live.Replace($change[0],$change[1]))
    if($bad.ContainsDiagnostics){throw 'Invalid birth mutation'}
    try { $null=Receiver $bad; throw 'Birth routing mutation was accepted' }
    catch { if($_.Exception.Message -notlike 'BIRTH-ROUTE:*'){throw}; $negative++ }
}
$flag = $receive.Flag
$skip = $receive.Skip
$route = $receive.Route.Replace('projectilesState.birthGroupLedger','birthGroupLedger')
$tomb = $receive.Tomb.Replace('projectilesState.birthGroupLedger','birthGroupLedger')
$fixture = @"
using System.Collections.Generic;
$wire
$policy
namespace EtgMultiplayer {
using M = BirthGroupLedger.MemberAction;
using D = BirthGroupLedger.GroupDecision;
using S = BirthGroupLedger.SealAction;
static class WireProtocol { $constants }
$layout
public static class BirthFlag2311 {
    const uint Magic = WireProtocol.Magic;
    const byte ProtocolRevision = WireProtocol.Revision;
    $hostFields
    static class BirthHost {
        $portFields
    }
    sealed class CaptureLedger { uint sequence; public uint NextSequence(){return ++sequence;} }
    sealed class SenderScratch { public readonly CaptureLedger captureLedger=new CaptureLedger(); }
    static readonly SenderScratch projectilesState=new SenderScratch();
    static class Time { internal static float unscaledTime; }
    static int checks;
    static void Check(bool ok, string label) {
        if (!ok) throw new Exception(label);
        checks++;
    }
    static byte[] Data(int count, uint first, uint sourceMillis, bool birth) {
        byte[] packet = new byte[ProjectileHeaderSize + ProjectileRecordSize * count];
        int sourceOffset=ProjectileSourceOffset;
        packet[7] = 0xff; // dirty reused scratch
        if (birth) {
            uint batchKey = sourceMillis;
$memberHeader
        } else {
$ordinaryHeader
        }
        for (int i=0; i<count; i++) ProjectileWire.WriteUInt32(packet, ProjectileHeaderSize+i*ProjectileRecordSize, first+(uint)i);
        Check(packet[7] == (birth ? 1 : 0) && BitConverter.ToUInt32(packet,ProjectileSourceOffset)==sourceMillis, "sender");
        return packet;
    }
    static bool Valid(byte[] p) { return ShotRecordLayout.IsCompleteProjectileAt(p,0,p.Length); }
    static void Receive(BirthGroupLedger birthGroupLedger, byte[] packet, float now, bool removed) {
        Check(Valid(packet), "raw shape");
        Time.unscaledTime = now;
        uint sourceMillis = BitConverter.ToUInt32(packet,ProjectileSourceOffset);
        $flag
        for (int i=0; i<packet[6]; i++) {
            uint id = BitConverter.ToUInt32(packet,ProjectileHeaderSize+i*ProjectileRecordSize);
            if (removed) {
                $skip
                $tomb
                continue;
            }
            $route
            if (groupAction==M.Claim || groupAction==M.Candidate)
                birthGroupLedger.NotePrepared(sourceMillis,id,now);
        }
    }
    static void Seal(BirthGroupLedger g, uint key, int count, float now) {
        byte[] seal = new byte[16];
        Check(BirthGroupPolicy.WriteSealPacket(seal,ProtocolRevision,key,count)==16 && Valid(seal), "seal shape");
        uint k; int n;
        Check(BirthGroupPolicy.TryDecodeSeal(seal,ProtocolRevision,out k,out n)
            && g.NoteSeal(k,n,now)==S.Accepted,"seal accepted");
        seal[7]=1; Check(!Valid(seal),"flagged seal");
    }
    static void Collision(bool delayed) {
        BirthGroupLedger g = new BirthGroupLedger();
        Receive(g,Data(1,100,50,false),0f,false);
        Receive(g,Data(22,1,50,true),0f,false);
        Check(!g.SealSupported && g.GroupReceivedCount(50)==22, "cold 22");
        if (!delayed) Receive(g,Data(1,23,50,true),0f,false);
        Seal(g,50,23,0.01f);
        if (delayed) {
            Check(g.DecideGroup(50,0.01f)==D.WaitMissing,"ordinary must not fill last slot");
            Receive(g,Data(1,23,50,true),0.02f,false);
        }
        Check(g.GroupReceivedCount(50)==23 && g.DecideGroup(50,0.02f)==D.CommitSameFrame,"22+1");
    }
    static void Packed(bool birth) {
        byte[] raw=Data(22,1,123,birth);
        int mask;
        byte[] p=new byte[ProjectileWire.GetPackedRecordsLength(raw,ProjectileHeaderSize,out mask)];
        ProjectileWire.PackRecordsInto(raw,ProjectileHeaderSize,mask,p);
        Check(!Valid(p) && p[6]==(0x80|22) && ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"packed");
        byte[] full=new byte[ShotRecordLayout.ExpandedLengthAt(p,0,0x30)];
        ShotRecordLayout.ExpandIntoAt(p,0,p.Length,0x30,full);
        Check(Valid(full) && Convert.ToBase64String(full)==Convert.ToBase64String(raw),"roundtrip");
        raw[7]=p[7]=3;
        Check(!Valid(raw) && !ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"unknown flag");
        raw[7]=p[7]=1;
        ProjectileWire.WriteUInt32(raw,12,0); ProjectileWire.WriteUInt32(p,12,0);
        Check(!Valid(raw) && !ShotRecordLayout.IsCompleteAt(p,0,p.Length,0x30),"zero key");
    }
    public static int Run() {
        BirthGroupLedger g=new BirthGroupLedger();
        Seal(g,1,1,0f); Receive(g,Data(1,99,1,true),0f,false);
        g.NoteCommitted(1,99,0f); g.NoteGroupFinished(1);
        Receive(g,Data(1,100,100,false),0f,false);
        Receive(g,Data(1,101,102,false),0f,true);
        Check(g.OpenGroupCount==0 && g.PassthroughMembers==0,"ordinary bypass");
        Receive(g,Data(2,1,116,true),0.016f,false); Seal(g,116,2,0.016f);
        Check(g.DecideGroup(116,0.016f)==D.CommitSameFrame,"scan before group");
        Collision(false); Collision(true);
        g=new BirthGroupLedger();
        Receive(g,Data(1,1,40,true),0f,true); Receive(g,Data(1,1,40,true),0f,true);
        Check(g.GroupReceivedCount(40)==1 && g.HeldInPendingCount==0,"cold tombstone once");
        Seal(g,40,1,0f); Check(g.DecideGroup(40,0f)==D.CommitSameFrame,"failed settled");
        g=new BirthGroupLedger();
        Seal(g,100,2,0f); Receive(g,Data(1,1,100,true),0f,false);
        Seal(g,200,1,0.01f); Receive(g,Data(1,2,200,true),0.01f,false);
        Check(g.DecideGroup(100,0.249f)==D.WaitMissing && g.DecideGroup(100,0.25f)==D.CommitPartial,"250ms");
        Check(g.DecideGroup(200,0.249f)==D.WaitOlder && g.DecideGroup(200,0.3f)==D.CommitSameFrame,"B20");
        g.NoteCommitted(200,2,0.3f); g.NoteGroupFinished(200);
        Check(g.ReorderedGroups==1,"B20 reordered");
        g=new BirthGroupLedger(!BirthGroupPolicy.IsOff("1"));
        Receive(g,Data(1,10,10,false),0f,false); Receive(g,Data(1,11,10,true),0f,false);
        Receive(g,Data(1,12,10,true),0f,true);
        Check(g.OpenGroupCount==0 && g.HeldInPendingCount==0 && g.OffModeMembers==1,"OFF");
        BirthBatchPlan b=new BirthBatchPlan();
        Check(b.TryAdd(1,uint.MaxValue,true) && b.BatchKey==uint.MaxValue,"max");
        b.ResetBatch(); Check(b.TryAdd(2,uint.MaxValue,true) && b.BatchKey==1,"wrap");
        b.Reset(); Check(b.TryAdd(3,0,true) && b.BatchKey==1,"zero start");
        Packed(false); Packed(true);
        Check(Valid(Data(1,1,0,false)) && !Valid(Data(23,1,1,true)),"count/time");
        for (int n=0;n<16;n++) Check(!Valid(new byte[n]),"short");
        return checks;
    }
}
}
"@
Add-Type -TypeDefinition $fixture -Language CSharp -CompilerOptions '/langversion:5','/nowarn:0649,0414'
$checks = [EtgMultiplayer.BirthFlag2311]::Run()
Write-Output "PASS #2311 W3 G1 #23: ordinary, cold, collision 22+1, seal-first, partial, B20, tombstone, OFF, wrap, packed; checks=$checks; receiver mutations=$negative; B10 mutations=$($projection.RouteNegatives)"
