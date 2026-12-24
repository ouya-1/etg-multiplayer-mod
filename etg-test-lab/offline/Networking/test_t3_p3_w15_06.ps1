#requires -Version 7.0
# Offline: compare the pre-move switch with the actual new dispatcher. Both use the
# current production byte views and wire validators. Only unrelated domains and the
# external game enum are substituted. No sockets, output files or game assemblies.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$index = New-PacketDomainIndex
$hostType = 'EtgMultiplayer.EtgMultiplayerPlugin'
function TypeSource([string]$name) { (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source }
function HostMethod([string]$name) { Get-TestMember -Index $index -TypeName $hostType -Kind Method -Name $name }

$file = 'src/Networking/EtgMultiplayerPacketCombat.cs'
$old = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -c protocol.allow=never -C $root show --no-textconv --no-ext-diff --end-of-options "bab2465414daf27c99142ac1583d73d9fa8e1a92:$file"
if ($LASTEXITCODE) { throw 'Missing the W15 pre-move combat switch' }
$oldTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($old -join [char]10))
$oldCombat = $oldTree.GetRoot().Members[0].Members[0].Members[0]
if ($oldCombat.Identifier.ValueText -cne 'PacketCombat') { throw 'Unexpected W15 baseline' }
$oldRules = git --no-lazy-fetch -C $root show 'bab2465414daf27c99142ac1583d73d9fa8e1a92:src/Networking/EtgMultiplayerPacketValidation.cs'
if ($LASTEXITCODE) { throw 'Missing W15 projectile predicate' }
$oldHits = git --no-lazy-fetch -C $root show 'bab2465414daf27c99142ac1583d73d9fa8e1a92:src/Gameplay/Combat/EtgMultiplayerCombat.cs'
if ($LASTEXITCODE) { throw 'Missing W15 hit predicates' }
$oldFreeze = git --no-lazy-fetch -C $root show 'bab2465414daf27c99142ac1583d73d9fa8e1a92:src/Gameplay/ItemsAndOther/Items/EtgMultiplayerFreezeHits.cs'
if ($LASTEXITCODE) { throw 'Missing W15 frozen freeze predicate' }
$oldIndex = New-TestInputIndex -VirtualSource @(
    @{ Path='freeze.cs'; Text=($oldFreeze -join [Environment]::NewLine) }
    @{ Path='before.cs'; Text=($oldRules -join [Environment]::NewLine) }
    @{ Path='hits.cs'; Text=($oldHits -join [Environment]::NewLine) }
)

$domain = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.CombatPacketRules'
$method = Get-TestMember -Index $index -TypeName EtgMultiplayer.CombatPacketRules -Kind Method -Name TryValidate
$ns = $domain.Node.Parent
if ($ns.Name.ToString() -cne 'EtgMultiplayer' -or $ns.Members.Count -ne 1 -or
    $domain.Node.Modifiers.ToString() -cne 'internal static' -or
    @($domain.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }).Count) {
    throw 'Combat packet rules must be a standalone stateless class'
}
$cases = @(Get-PacketOuterCases $index $method)
$ops = @(Get-PacketDomainMap -Domain B03 | ForEach-Object Opcode)
if ($ops.Count -ne 42 -or $cases.Count -ne 42 -or (Compare-Object $ops $cases.Opcode)) {
    throw 'Combat opcode ownership changed'
}

# Introduce observation at the bounds of real product methods, never in their decisions.
function Observe($member, [string]$statement) {
    $member.Source.Insert($member.Node.Body.OpenBraceToken.Span.End - $member.Start, $statement)
}
$types = @'
WireProtocol PacketSlice ShotRecordLayout EnvelopeCodec WireEnvelope ProjectileWire RocketPacketWire PlayerShotShapeWire FreezeHitWire
StateFrameCoalesceWire ChannelId DeliveryKind TransportLane TransportPolicySource TransportOpcodePolicy EtgMultiplayerTransportPolicy
ProjectileResourceKey ProjectileDescriptorWire ProjectileDescriptorWire2 ProjectileDescriptorCatalog
InstantSlowWire InstantSlowFrame ICompatAttachedVfxResolver CompatAttachedVfxWire
CompatProjectileImpactVfxKind CompatProjectileImpactVfxEvent CompatProjectileImpactVfxRules CompatProjectileImpactVfxWire
CompatExploderVfxWire ICompatVisualAssetResolver CompatPersistentVisualAssetRegistry CompatPersistentVisualRecord
CompatPersistentVisualWire CompatWorldPointVfxWire ProjectileDestroyAudioWire BigShotgunWire BigShotgunFrame
CompatBeamMeshWire EnemyLaserWire DaggerReticleWire MimicBeamVertex AuthoredAudioDeliveryWire
ProjectileReflectionParticipant ProjectileReflectionLease ProjectileReflectionDeliveryRoute
ProjectileReflectionDeliveryWire ProjectileReflectionTransportWire GhostShotIntent GhostShotFrame GhostShotTerminal
GhostShotWire ChallengeFriendlyFireWire
'@
$fields = @'
ProtocolRevision MaxPeers Magic PacketSize PlayerShotHeaderSize PlayerShotRecordSize PlayerMeshHeaderSize
PlayerMeshChunkVertices MaxPlayerMeshVertices PlayerMeshVertexSize RocketHeaderSize hit32 MaxHitAckRecords
BlankDatagramSize BlankCapabilityCountOffset BlankCapabilityIdsOffset
MsgEnemyHit MsgEnemyHitAck MsgProjectileContact MsgProjectileContactAck MsgBlackHoleState MsgBlackHoleEnd
MsgProjectileSnapshot MsgProjectileRemove MsgInstantSingleVisual MsgCompatProjectileImpactVfx MsgCompatPersistentVisual
MsgRocketState MsgRocketEnd MsgRocketAck MsgPlayerShots MsgPlayerShotEnds MsgPlayerMesh MsgPlayerMeshEnds MsgBlankUsed MsgBlankAck MsgBlankBossCap
EnemyHitInstantSingle EnemyHitBlackHoleNova EnemyHitNativeBlueGuon EnemyHitWolf EnemyHitNativePlayerExplosion
EnemyHitFreeze EnemyHitDevolver EnemyHitNativePlayerSword
'@
$inputView = Get-PacketInputProjection $index
$entry = Get-PacketEntryMembers $index
$dispatcher = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketValidationDispatcher'
$beam = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.MimicBeamWire'
$beamSource = $beam.Source
$visits = @{
    TryRead = 'W15Visits.Decodes++; W15Visits.Beam = data;'
    ValidRange = 'W15Visits.Ranges++; W15Visits.Beam = data; W15Visits.Offset = offset; W15Visits.Length = length;'
}
$insertions = foreach ($name in $visits.Keys) {
    $m = Get-TestMember -Index $index -TypeName EtgMultiplayer.MimicBeamWire -Kind Method -Name $name
    @{ At=$m.Node.Body.OpenBraceToken.Span.End-$beam.Start; Probe=$visits[$name] }
}
foreach ($i in ($insertions | Sort-Object { $_.At } -Descending)) { $beamSource = $beamSource.Insert($i.At,$i.Probe) }

$code = @(
    'using System; using System.Collections.Generic; using System.IO; using System.Text; using System.Runtime.InteropServices;'
    $batchRule = Get-TestMember -Index $index -TypeName EtgMultiplayer.CombatPacketRules -Kind Method -Name ValidateEnemyHitBatchPacket
    $ns.ToString().Replace($batchRule.Source,(Observe $batchRule 'W15Visits.Batch=data;'))
    ('namespace EtgMultiplayer { ' + (Get-PacketRevisionOwner $index) + ' }')
    # Reuse the production dispatcher methods, including routing order and packet guards.
    # Only untested domains are replaced; never infer behavior for their owned opcodes.
    $dispatcher.Node.Parent.ToString()
    "namespace EtgMultiplayer { $((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketEntry').Source) }"
    "namespace EtgMultiplayer { $($inputView.Usings) $($inputView.Source) }"
    "namespace EtgMultiplayer { using Port = $hostType.PlayerShotLeasePort; internal static class PlayerShotLeasePolicy {"
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.PlayerShotLeasePolicy.PlayerShotHeaderSize').Source
    (Get-TestMember -Index $index -TypeName EtgMultiplayer.PlayerShotLeasePolicy -Kind Method -Name IsCompletePlayerShotPacket).Source
    '} }'
    'namespace EtgMultiplayer {'
    'using W15Entry = EtgMultiplayer.PacketEntry;'
    foreach ($other in 'PacketPlayer','PacketActors','WorldPacketShapePolicy','PacketEconomy','PacketSession') {
        $boundary = if ($other -in 'PacketPlayer','PacketActors') { 'W15Early' } else { 'W15Late' }
        "static class $other { internal static bool TryValidate(byte[] d,int o,int n,byte op,W15Entry e,out bool v) { return $boundary.TryValidate(d,o,n,op,e,out v); } }"
    }
    'enum DamageCategory { Unstoppable = 5 }'
    & (Join-Path $PSScriptRoot 'contracts/test_packet_combat.ps1') -MeshProjection Codec
    foreach ($type in ($types.Trim() -split '\s+')) { TypeSource $type }
    # These three files also contain scene types; retain their real constants and wire computations.
    foreach ($type in 'BlackHolePresentationWire','InstantSingleVisualWire','ProjectileReflectionObservationCodec') {
        $node = (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$type").Node
        "internal static class $type {"
        $wanted = if ($type -ceq 'ProjectileReflectionObservationCodec') { 'Hash' } else { 'Valid','ValidRange' }
        foreach ($m in $node.Members) {
            if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $type -cne 'ProjectileReflectionObservationCodec') { $m.ToString() }
            if ($m.Identifier.ValueText -cin $wanted) { $m.ToString() }
        }
        '}'
    }
    $ack = Get-TestMember -Index $index -Id 'T:EtgMultiplayer.EnemyHitBatchAckWire'
    $range = Get-TestMember -Index $index -TypeName EtgMultiplayer.EnemyHitBatchAckWire -Kind Method -Name ValidRange
    $ack.Source.Replace($range.Source,(Observe $range 'W15Visits.Ack=data; W15Visits.Offset=offset; W15Visits.Length=length;'))
    $beamSource
    @'
    static class W15Visits {
        internal static int Decodes, Ranges, Offset, Length, Late;
        internal static byte[] Beam, Batch, Ack;
        internal static void Clear() { Decodes=Ranges=Late=0; Offset=Length=-1; Beam=Batch=Ack=null; }
    }
    static class W15Early {
        internal static bool TryValidate(byte[] d,int o,int n,byte op,W15Entry e,out bool v) { v=false; return false; }
    }
    static class W15Late {
        internal static bool TryValidate(byte[] d,int o,int n,byte op,W15Entry e,out bool v) { W15Visits.Late++; v=false; return false; }
    }
    public partial class EtgMultiplayerPlugin {
'@
    'internal struct PlayerShotLeasePort {'
    $shotValues = foreach ($name in 'WireMagic','Ends','Shots','Peers','Revision','Records') {
        Get-TestMember -Index $index -Id "F:$hostType.PlayerShotLeasePort.$name"
    }
    $shotValues | Sort-Object Start -Unique | ForEach-Object Source
    '}'
    foreach ($name in 'IsCompleteProjectileRemoveRange','ValidateEnemyHitBatchPacket','ReadBatchHit','ValidHitHeader') {
        (Get-TestMember -Index $oldIndex -TypeName $hostType -Kind Method -Name $name).Source
    }
    (Get-TestMember -Index $index -Id "T:$hostType.CombatPacketAccess").Source
    # Never let the pre-move comparison type satisfy a broken production call to PacketCombat.
    $oldCombat.WithIdentifier([Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::Identifier('W15PriorCombat')).ToString()
    foreach ($f in ($fields.Trim() -split '\s+')) { (Get-TestMember -Index $index -Id "F:$hostType.$f").Source }
    (Get-TestMember -Index $oldIndex -Id "F:$hostType.DirectGunStatus").Source
    (Get-TestMember -Index $oldIndex -TypeName $hostType -Kind Method -Name FreezeHitPacketValid).Source
    foreach ($m in 'IsFinite','IsCompletePlayerShotPacket',
        'IsCompleteRocketPacketSlice','IsCompletePlayerMeshSlice',
        'IsCompletePacketCore','TryValidatePacketShape') {
        (HostMethod $m).Source
    }
    (Get-TestMember -Index $oldIndex -TypeName $hostType -Kind Method -Name ValidateEnemyHitBatchAckRange).Source
    $entry.Whole.Source
    $entry.Slice.Source
    ('static readonly byte[] Owners = new byte[] {' + ($ops -join ',') + '};')
@'
    static int checks, samples;
    static bool[] positive = new bool[256], rejected = new bool[256];
    static void Check(bool ok,string why,int op) {
        if(!ok) throw new Exception("0x"+op.ToString("X2")+" "+why); checks++;
    }
    static byte[] P(int op,int n,params int[] edits) {
        byte[] p=new byte[n]; BitConverter.GetBytes(WireProtocol.Magic).CopyTo(p,0); p[4]=(byte)op; p[7]=WireProtocol.Revision;
        for(int i=0;i<edits.Length;i+=2) p[edits[i]]=(byte)edits[i+1]; return p;
    }
    static byte[] Pad(byte[] p,int o) {
        byte[] d=new byte[o+p.Length+11]; for(int i=0;i<d.Length;i++) d[i]=0xA5; p.CopyTo(d,o); return d;
    }
    static bool Same(byte[] a,byte[] b) {
        if(a==null || a.Length!=b.Length) return false;
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) return false; return true;
    }
    static void Probe(byte[] p,bool expect) {
        samples++; byte op=p[4]; bool owned=Array.IndexOf(Owners,op)>=0;
        bool batch=op==0x39, ack=op==0x3A; byte[] borrowedBatch=null;
        if(owned && expect) positive[op]=true; if(owned && !expect) rejected[op]=true;
        Check(IsCompletePacket(p)==expect,"public whole",op);
        foreach(int layout in new int[]{0,1,2}) {
            int o=layout==2?7:0, n=p.Length; byte[] d=layout==0?p:Pad(p,o);
            Check(IsCompletePacket(d,o,n)==expect,"exact/padded complete slice",op);
            bool valid,handled=PacketValidationDispatcher.TryValidatePacketRange(d,o,n,out valid);
            Check(handled==(owned && !batch) && valid==(!batch && expect),"range ownership/validity",op);
            handled=TryValidatePacketShape(d,o,n,op,out valid);
            Check(handled==(owned && !batch && !ack) && valid==(!batch && !ack && expect),"shape ownership/validity",op);
            foreach(PacketEntry e in new PacketEntry[]{PacketEntry.Whole,PacketEntry.Slice,PacketEntry.Shape}) {
                bool oldValid,domainValid; bool oldHandled=W15PriorCombat.TryValidate(d,o,n,op,e,out oldValid);
                bool expectedValidity=(op==0x21 || ack) ? oldHandled && expect : oldValid;
                bool domainHandled=CombatPacketRules.TryValidate(d,o,n,op,e==PacketEntry.Whole,e==PacketEntry.Shape,out domainValid);
                Check(domainHandled==oldHandled && domainValid==expectedValidity,"direct domain result "+e,op);
                W15Visits.Clear();
                handled=PacketValidationDispatcher.TryValidatePacketCore(d,o,n,op,e,out valid);
                bool takes=owned && (e!=PacketEntry.Shape || (!batch && !ack));
                Check(handled==oldHandled && valid==expectedValidity,"different from reviewed wire contract "+e,op);
                Check(handled==takes && valid==(expect && takes),"admission "+e,op);
                Check(W15Visits.Late==(takes?0:3),"short-circuit on ownership, not validity",op);
                if(batch) Check(takes ? Same(W15Visits.Batch,p) && (layout==0)==Object.ReferenceEquals(W15Visits.Batch,d)
                                      : W15Visits.Batch==null,"exact batch / declined Shape",op);
                if(batch && takes && layout!=0) {
                    if(borrowedBatch==null) borrowedBatch=W15Visits.Batch;
                    Check(Object.ReferenceEquals(W15Visits.Batch,borrowedBatch),"reuses same-length scratch",op);
                }
                if(ack) Check(takes ? Object.ReferenceEquals(W15Visits.Ack,d) && W15Visits.Offset==o && W15Visits.Length==n
                                    : W15Visits.Ack==null,"borrowed ACK / declined Shape",op);
                if(op==MimicBeamWire.Message) {
                    if(e==PacketEntry.Whole)
                        Check(W15Visits.Decodes==1 && W15Visits.Ranges==0 && Same(W15Visits.Beam,p) &&
                            (layout==0)==Object.ReferenceEquals(W15Visits.Beam,d),"Whole decodes an exact frame",op);
                    else
                        Check(W15Visits.Decodes==0 && W15Visits.Ranges==1 && Object.ReferenceEquals(W15Visits.Beam,d) &&
                            W15Visits.Offset==o && W15Visits.Length==n,"Slice/Shape only validate the borrowed range",op);
                }
            }
        }
    }
    static void Seed(byte[] p) {
        Probe(p,true); byte[] shortOne=new byte[p.Length-1]; Array.Copy(p,shortOne,shortOne.Length); Probe(shortOne,false);
    }
    static void CheckBorrowedHotPath(byte[] batch) {
        byte[] b=Pad(batch,7), a=Pad(P(0x3A,26,6,1,8,1),7), m=Pad(P(0xBA,104,6,255,7,1,8,1),7);
        bool valid; long start=0;
        for(int i=-8192;i<32768;i++) {
            if(i==0) start=GC.GetAllocatedBytesForCurrentThread();
            if(!PacketValidationDispatcher.TryValidatePacketCore(b,7,batch.Length,0x39,PacketEntry.Slice,out valid) || !valid ||
               !PacketValidationDispatcher.TryValidatePacketRange(a,7,26,out valid) || !valid ||
               !TryValidatePacketShape(m,7,104,0xBA,out valid) || !valid)
                throw new Exception("borrowed hot path changed outcome");
        }
        long bytes=GC.GetAllocatedBytesForCurrentThread()-start;
        if(bytes!=0) throw new Exception("borrowed hot path allocated "+bytes+" bytes");
        checks++;
    }
    public static string VerifyCombatRules() {
        checks=samples=0; Array.Clear(positive,0,256); Array.Clear(rejected,0,256);
        Seed(P(0x15,16,5,255,8,1)); Seed(P(0x16,14,5,255)); Seed(P(0x17,16,5,255,9,1));
        Seed(P(0x20,32)); Seed(P(0x21,26,7,0,8,1)); Seed(P(0x23,32,8,1));
        Probe(P(0x21,24),false); Probe(P(0x21,26,7,0),false);
        Seed(P(0x21,32,6,1,28,1)); Seed(P(0x21,34,15,63,16,1));
        Seed(P(0x2E,68,6,255,7,0,8,1)); Seed(P(0x2F,16,6,255,7,0,8,1));
        Seed(P(0x30,68,5,255,6,1,7,0)); Seed(P(0x31,12,6,1,7,0)); Seed(P(0x32,24)); Seed(P(0x33,24));
        Seed(P(0x36,48,6,1,8,1,16,1,20,1));
        byte[] hit=P(0x20,32,5,1,7,0,12,1); BitConverter.GetBytes(1f).CopyTo(hit,16);
        byte[] batch=P(0x39,41,5,1,6,1,8,32); hit.CopyTo(batch,9);
        Seed(batch); Seed(P(0x3A,26,6,1,8,1)); Probe(P(0x3A,22,6,1,8,1),false);
        Seed(P(0x3B,104,5,1,8,56,9,3,11,3,12,1,40,97,41,58,42,98)); Seed(P(0x3C,48,6,1,8,1,12,1));
        Seed(P(0x3D,44,5,255,8,1)); Seed(P(0x3E,16,6,255,7,2,12,1)); Seed(P(0x3F,35,5,1,8,1,28,3,32,97,33,58,34,98));
        Seed(P(0x67,24,6,1,8,1)); Seed(P(0x6E,88,8,1,12,1,20,1));
        Seed(P(0x71,81,68,1)); Seed(P(0x72,208,68,96,70,32)); Seed(P(0x73,24));
        Seed(P(0x77,76,5,3,6,1,8,1,16,1)); Seed(P(0x78,28,6,1,8,1,16,1)); Seed(P(0x79,80,6,1,20,4)); Seed(P(0x7A,12,6,1));
        Seed(P(0x80,52)); Seed(P(0x84,16,6,2));
        byte[] laser=P(0xB0,60,8,1); BitConverter.GetBytes(1f).CopyTo(laser,40); Seed(laser);
        Seed(P(0xB1,16,8,1)); Seed(P(0xBA,104,6,255,7,1,8,1));
        Seed(P(0xBF,32,16,1)); Seed(P(0xC0,32,8,2,16,1)); Seed(P(0xC1,40,5,1,6,1,8,1,16,1,32,1,36,1));
        Seed(P(0xE2,20,5,255,7,0,8,1,12,1));
        byte[] ghost=P(0xE3,44,5,255,6,1,7,0,12,1,20,1,24,1); BitConverter.GetBytes(1.5f).CopyTo(ghost,40); Seed(ghost);
        Seed(P(0xE4,28,5,255,7,0,12,1,16,1)); Seed(P(0xEF,108,6,1)); Seed(P(0xFF,60));
        foreach(byte op in Owners) Check(positive[op] && rejected[op],"no accept/reject coverage",op);

        for(int low=0;low<4;low++) {
            byte[] wolf=P(0x20,52,6,0x30|low,32,8); Probe(wolf,true); Probe(P(0x20,32,6,0x30|low),true);
            for(int i=32;i<=35;i++) { wolf[i]^=1; Probe(wolf,false); wolf[i]^=1; }
        }
        Probe(P(0x7A,8),false); Probe(P(0x7A,968,6,240),true); Probe(P(0x7A,972,6,241),false); Probe(P(0x7A,12,6,1,7,0),false);
        Probe(P(0x20,52,6,0x2C),true); Probe(P(0x20,52,6,0x2C,32,8),false);
        Probe(P(0x20,48,6,0x28),true); Probe(P(0x20,47,6,0x28),false);
        Probe(P(0x20,36,6,0x3C),true); byte[] instant=P(0x20,36,6,0x3C); BitConverter.GetBytes(float.NaN).CopyTo(instant,32); Probe(instant,false);
        Probe(P(0x00,8),false);
        for(int i=0;i<256;i++) if(Array.IndexOf(Owners,(byte)i)<0) {
            byte[] p=P(i,8);
            foreach(PacketEntry e in new PacketEntry[]{PacketEntry.Whole,PacketEntry.Slice,PacketEntry.Shape}) {
                bool v=true;
                Check(!CombatPacketRules.TryValidate(p,0,8,(byte)i,e==PacketEntry.Whole,e==PacketEntry.Shape,out v) && !v,
                    "non-owner must return false/false",i);
            }
        }
        CheckBorrowedHotPath(batch);
        return String.Format("owners={0}/42 nonowners=214x3 samples={1} checks={2} layouts=exact/0+tail/7+tail hot=32768x3/0B",Owners.Length,samples,checks);
    }
} }
'@
) -join [Environment]::NewLine

# Replay/presentation fields are set by the Unity layer, not this wire-only fixture.
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+','/nowarn:0649'
"T3-P3-W15-06 PASS $([EtgMultiplayer.EtgMultiplayerPlugin]::VerifyCombatRules()); C# 5 in-memory, no game or network."
