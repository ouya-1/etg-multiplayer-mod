#requires -Version 7.0
# Offline, in memory. Compare the frozen classifier and its C5 reader with the current production codec.
param([switch]$TicketOnly)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
. (Join-Path $PSScriptRoot '../../contracts/PacketDomainProjection.ps1')
$base = 'af12e68697c68fd1a7972e2fa01c7e9df9ecf9db'
$layout = 'worktree'
if ($TicketOnly) {
    # No checkout or scratch files: overlay the ticket files and their C5 codec on the pre-wave sources.
    $layout = 'ticket-only'
    $index = New-PacketDomainIndex -Baseline $base
    $ticket = 'bab2465414daf27c99142ac1583d73d9fa8e1a92'
    $hostSource = 'src/Session/EtgMultiplayerMidRunJoin.cs'
    foreach ($relative in 'src/Networking/EtgMultiplayerPacketSession.cs',$hostSource) {
        if ($relative -ceq $hostSource) {
            # W14 added only SessionPacketAccess here. Its unqualified Exact binds to the pre-wave nested PacketInput.
            $blob = $ticket + ':' + $relative
            $lines = git --no-pager --no-optional-locks --no-replace-objects --no-lazy-fetch -C $repo show --no-textconv --no-ext-diff $blob
            if ($LASTEXITCODE) { throw "Missing local W14 host port: $blob" }
            $patch = New-TestInputIndex -VirtualSource @(@{Path=$blob; Text=($lines -join [Environment]::NewLine)})
        } else {
            $patch = New-TestInputIndex -SourceFiles @(Join-Path $repo $relative)
        }
        $old = @($index.Compilation.SyntaxTrees | Where-Object FilePath -CEQ ($base + ':' + $relative))
        if ($old.Count -ne 1) { throw "Missing pre-wave source: $relative" }
        $new = $patch.Compilation.SyntaxTrees[0]
        $index.Compilation = $index.Compilation.ReplaceSyntaxTree($old[0], $new)
        $index.Sources.Add($new.FilePath, $patch.Sources[$new.FilePath])
    }
    $wirePatch = New-TestInputIndex -SourceFiles @(Join-Path $repo 'src/Networking/FoyerShortcutWire.cs')
    $wireTree = $wirePatch.Compilation.SyntaxTrees[0]
    $index.Compilation = $index.Compilation.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($wireTree))
    $index.Sources.Add($wireTree.FilePath, $wirePatch.Sources[$wireTree.FilePath])
} else {
    $index = New-PacketDomainIndex
}
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$validator = Get-TestMember -Index $index -TypeName 'EtgMultiplayer.PacketSession' -Kind Method -Name TryValidate -ParameterTypes @(
    'System.Byte[]','System.Int32','System.Int32','System.Byte',"$plugin.PacketEntry",'System.Boolean'
) -RefKinds None,None,None,None,None,Out
$domain = $validator.Node.Parent
if ($domain.Modifiers.ToString() -cne 'internal static' -or $domain.Parent.Name.ToString() -cne 'EtgMultiplayer' -or
    $domain.Parent.Members.Count -ne 1 -or $validator.Node.ReturnType.ToString() -cne 'bool' -or
    $validator.Node.Modifiers.ToString() -cne 'internal static') { throw 'Expected standalone internal static PacketSession.TryValidate' }
$map = @(Get-PacketDomainMap -Domain B01)
$cases = @(Get-PacketOuterCases $index $validator)
if ($cases.Count -ne 25 -or (Compare-Object $map.Opcode $cases.Opcode)) { throw 'B01 opcode ownership changed' }

# Follow the actual production route. The W14 ticket-only overlay predates the W16 host forwarder.
function Assert-DispatchTarget($caller, [string]$expression, $expected) {
    $call = @($caller.Node.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -ceq $expression
    })
    if ($call.Count -ne 1) { throw "Expected one $expression call in $($caller.Id)" }
    $sm = [Microsoft.CodeAnalysis.Compilation].GetMethod('GetSemanticModel', [type[]]@([Microsoft.CodeAnalysis.SyntaxTree],[bool]))
    $model = $sm.Invoke($index.Compilation, [object[]]@($caller.Node.GetLocation().SourceTree,$false))
    $target = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $call[0], [Threading.CancellationToken]::None).Symbol
    $definition = [Microsoft.CodeAnalysis.DocumentationCommentId]::GetSymbolsForDeclarationId($expected.Id, $index.Compilation)
    if ($definition.Length -ne 1 -or ![Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($target,$definition[0])) {
        throw "$($caller.Id) resolved the wrong $expression target"
    }
}
$core = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name TryValidatePacketCore
if (!$TicketOnly) {
    $dispatcher = 'EtgMultiplayer.PacketValidationDispatcher'
    $leaf = Get-TestMember -Index $index -TypeName $dispatcher -Kind Method -Name TryValidatePacketCore
    if ($core.Node.Body.Statements.Count -ne 1 -or $core.Node.Body.Statements[0].ToString() -cne
        'return global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore(data, offset, length, opcode, entry, out valid);') { throw 'Not a transparent host forwarder' }
    Assert-DispatchTarget $core 'global::EtgMultiplayer.PacketValidationDispatcher.TryValidatePacketCore' $leaf
    $core = $leaf
}
Assert-DispatchTarget $core 'PacketSession.TryValidate' $validator
$handler = Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name HandlePacketRange
$statements = @($handler.Node.Body.Statements)
$branch = @($statements | Where-Object { $_.Condition -and $_.Condition.ToString() -ceq 'type == MsgWorldEnvelope' })
if ($branch.Count -ne 1 -or $branch[0].Else.Statement.Condition.ToString() -cne 'type == StateFrameCoalesceWire.Message' -or
    $branch[0].Else.Statement.Statement.ToString() -cne 'complete = false;') { throw 'Bare 0x2C must not take the structural path' }
$reject = $statements[[Array]::IndexOf($statements, $branch[0]) + 1]
if ($reject.Condition.ToString() -cne '!complete || !from.IsValid' -or
    $reject.Statement.Statements.Last().ToString() -cne 'return;') { throw 'Bare 0x2C rejection no longer drops the datagram' }

$lines = git --no-pager --no-optional-locks --no-lazy-fetch -C $repo show --no-textconv --no-ext-diff ($base + ':src/Networking/EtgMultiplayerPacketSession.cs')
if ($LASTEXITCODE) { throw 'Missing local pre-extraction classifier' }
$prior = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(($lines -join [Environment]::NewLine)).GetRoot().Members[0]
if ($prior.Members[0].Identifier.ValueText -cne 'EtgMultiplayerPlugin' -or
    $prior.Members[0].Members[0].Identifier.ValueText -cne 'PacketSession') { throw 'Unexpected baseline ownership' }

# The untouched nested Before calls the original host member. Only its fixture gets the
# reader and constants from the same frozen tree; never route the oracle through the candidate.
$oldFoyerPath = 'src/Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs'
$oldFoyer = git --no-pager --no-optional-locks --no-lazy-fetch -C $repo show --no-textconv --no-ext-diff ($base + ':' + $oldFoyerPath)
if ($LASTEXITCODE) { throw 'Missing local pre-extraction C5 reader' }
$beforeIndex = New-TestInputIndex -VirtualSource @(@{Path=$oldFoyerPath; Text=($oldFoyer -join [Environment]::NewLine)})
$beforeFoyer = New-TestProjection -Index $beforeIndex -MemberIds @(
    "F:$plugin.FoyerShortcutKindRequest","F:$plugin.FoyerShortcutKindState","F:$plugin.FoyerShortcutMaxTargetBytes",
    "M:$plugin.IsCompleteFoyerShortcutPacket(System.Byte[],System.Int32,System.Int32)"
)

$port = Get-TestMember -Index $index -Id "T:$plugin.SessionPacketAccess"
$constants = foreach ($field in $port.Node.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) {
    foreach ($v in $field.Declaration.Variables) {
        $name = $v.Identifier.ValueText
        if ('const' -notin $field.Modifiers.Text -or $v.Initializer.Value.ToString() -cne "EtgMultiplayerPlugin.$name") {
            throw "SessionPacketAccess must reference the original $name constant"
        }
        $name
    }
}
$fields = @($constants) + @(
    'Magic','MaxPeers','ProtocolRevision','IdentityAnnouncementSize','MaxLobbyCharacterIdentity','RecoveryHandshakeNonceOffset',
    'CheckpointHeaderSize','CheckpointPrepare','MaxCheckpointPlayerBytes','MaxRecoveryBytes',
    'StatsRecordSize','StatsSharesSize','StatsMaxShares','StatsShareSize','StatsCardSize','StatsCardItemsSize','StatsMaxCardItems',
    'StatsCardItemsTextBytes','StatsCardResourceBytes',
    'FoyerShortcutRequestKind','FoyerShortcutAnimateFlag','FoyerShortcutDirRightFlag','FoyerShortcutBossRushPaidFlag','FoyerShortcutHasTargetFlag'
)
$ids = @($fields | ForEach-Object { "F:$plugin.$_" }) + @(
    "T:$plugin.PacketEntry",$port.Id,
    "M:$plugin.CopyPacket(System.Byte[],System.Int32,System.Int32)","M:$plugin.ReadParticipantId(System.Byte[],System.Int32)",
    "M:$plugin.IsCompleteIdentityPacket(System.Byte[])","M:$plugin.IsCompleteCheckpointPacket(System.Byte[])",
    "T:$plugin.FoyerShortcutWire"
)
# W14 also moves PacketInput. Compile the real adapter at its actual location, never a stub.
$inputNamespace = ''
if ($index.Compilation.GetTypeByMetadataName('EtgMultiplayer.PacketInput')) {
    # The standalone adapter owns its full bounded-borrow path.
    if (!$TicketOnly) { $ids += "F:$plugin.ScoreboardRowSize" }
    $inputNamespace = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.PacketInput').Node.Parent.ToString()
} else {
    $ids += "T:$plugin.PacketInput","T:$plugin.CompletePacketScratch"
}
$wire = 'Revision','CompatibilityRevision','Magic','EnvelopeSize','DatagramBudget','MaxInnerPayload','MsgWorldEnvelope',
    'ScopeControl','ScopeRun','ScopeFloor','ScopeUnknown','RunScopedTypes','ControlScopedTypes'
# Resolve the real private header writer with only Unity's value type substituted.
$vector3 = 'namespace UnityEngine { public struct Vector3 { public float x,y,z; public static Vector3 zero { get { return default(Vector3); } } } }'
$vectorTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($vector3,
    $index.Compilation.SyntaxTrees[0].Options, 'w1403-vector.cs', $null, [Threading.CancellationToken]::None)
$index.Compilation = $index.Compilation.AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]]@($vectorTree))
$code = @(
    'using System; using System.IO; using System.IO.Compression; using System.Runtime.InteropServices; using System.Text; using UnityEngine;'
    foreach ($u in $domain.GetLocation().SourceTree.GetRoot().Usings) { if ($u.Alias) { $u.ToString() } }
    $domain.Parent.ToString()   # preserve the production scopes of both namespace and file aliases
    $prior.ToString()           # unchanged, nested in the fixture plugin only
    $inputNamespace
    $vector3
    'namespace EtgMultiplayer {'
    if (!$TicketOnly) {
        # The host now delegates identity validation and owned copies. Project the exact readers it calls.
        $admission = 'EtgMultiplayer.IdentityAnnouncementAdmission'
        $reader = Get-TestMember -Index $index -Id "M:$admission.IsCompletePacket(System.Byte[])"
        $checkpoint = 'EtgMultiplayer.CheckpointTransferFlow'
        $checkpointReader = Get-TestMember -Index $index -Id "M:$checkpoint.IsCompleteCheckpointPacket(System.Byte[])"
        $checkpointHost = Get-TestMember -Index $index -Id "M:$plugin.IsCompleteCheckpointPacket(System.Byte[])"
        Assert-DispatchTarget $checkpointHost 'CheckpointTransferFlow.IsCompleteCheckpointPacket' $checkpointReader

        ($reader.Node.GetLocation().SourceTree.GetRoot().Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Access' }).ToString()
        ($checkpointReader.Node.Parent.Parent.Usings | Where-Object { $_.Alias.Name.Identifier.ValueText -ceq 'Port' }).ToString()
        'internal static class CheckpointTransferFlow {'
        # Roslyn returns each whole grouped declaration (all opcodes and both sizes).
        (New-TestProjection -Index $index -MemberIds @("F:$checkpoint.MsgCheckpoint","F:$checkpoint.CheckpointPrepare",
            "F:$checkpoint.CheckpointHeaderSize",$checkpointReader.Id)).Code
        '} internal static class FoyerRestartCoordinator {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.FoyerRestartCoordinator.MsgRestartFoyer').Source
        '}'
        $identityFlow = 'EtgMultiplayer.ParticipantIdentityFlow'
        'internal static class ParticipantIdentityFlow {'
        (New-TestProjection -Index $index -MemberIds @("F:$identityFlow.MsgHello","F:$identityFlow.ProtocolRevision",
            "M:$identityFlow.ReadParticipantId(System.Byte[],System.Int32)")).Code
        '}'
        'internal sealed class SettlementScoreboard {'
        $scoreboardFields = foreach ($fieldId in $ids | Where-Object { $_ -clike 'F:*' }) {
            $fieldSource = (Get-TestMember -Index $index -Id $fieldId).Source
            foreach ($m in [regex]::Matches($fieldSource, 'EtgMultiplayer\.SettlementScoreboard\.(\w+)')) { $m.Groups[1].Value }
        }
        (New-TestProjection -Index $index -MemberIds @($scoreboardFields | Sort-Object -Unique | ForEach-Object {
            "F:EtgMultiplayer.SettlementScoreboard.$_"
        })).Code
        '}'
        'internal sealed class SteamDirectoryCoordinator {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.SteamDirectoryCoordinator.RejectReasonRemoved').Source
        '}'
        'internal sealed class HostCheckpointCodecAndState {'
        (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.HostCheckpointCodecAndState.MaxCheckpointPlayerBytes').Source
        '}'
        'internal static class IdentityAnnouncementAdmission {'
        (Get-TestMember -Index $index -Id "F:$admission.Size").Source
        $reader.Source
        '} internal static class PacketValidationDispatcher {'
        (Get-TestMember -Index $index -Id "M:$dispatcher.CopyPacket(System.Byte[],System.Int32,System.Int32)").Source
        '}'
    }
    'public static class WireProtocol {'
    (New-TestProjection -Index $index -MemberIds (@($wire | ForEach-Object { "F:EtgMultiplayer.WireProtocol.$_" }) +
        'M:EtgMultiplayer.WireProtocol.ScopeOf(System.Byte)')).Code
    '} public static class ContentManifest {'
    (Get-TestMember -Index $index -Id 'F:EtgMultiplayer.ContentManifest.HelloSize').Source
    '} public static class EnvelopeCodec {'
    (Get-TestMember -Index $index -Id 'M:EtgMultiplayer.EnvelopeCodec.ReadGuid(System.Byte[],System.Int32)').Source
    '}'
    foreach ($name in 'ProjectileWire','PacketSlice','TeamEntryWire','FoyerLobbyRules','CheckpointDeflate','CoopSignal','CoopSignalKind','CoopSignalWire',
        'ChannelId','DeliveryKind','TransportLane','TransportPolicySource','TransportOpcodePolicy','EtgMultiplayerTransportPolicy','StateFrameCoalesceWire') {
        (Get-TestMember -Index $index -Id "T:EtgMultiplayer.$name").Source
    }
    'public partial class EtgMultiplayerPlugin {'
    if (!$TicketOnly) {
        'internal struct CheckpointTransferAccess {'
        (New-TestProjection -Index $index -MemberIds @("F:$plugin.CheckpointTransferAccess.PlayerLimit",
            "F:$plugin.CheckpointTransferAccess.RestoreLimit")).Code
        '}'
        $access = "$plugin.IdentityAnnouncementAccess"
        'internal struct IdentityAnnouncementAccess {'
        (New-TestProjection -Index $index -MemberIds @("F:$access.PacketMagic","F:$access.IdentityMessage",
            "F:$access.MaxCharacter","F:$access.Revision","M:$access.ReadId(System.Byte[],System.Int32)")).Code
        '}'
    }
    $beforeFoyer.Code
    (Get-TestMember -Index $index -TypeName $plugin -Kind Method -Name WritePacketHeader).Source
    (New-TestProjection -Index $index -MemberIds $ids).Code
    'internal static bool Before(byte[] b,int o,int n,PacketEntry e,out bool v) { return PacketSession.TryValidate(b,o,n,b[o+4],e,out v); }'
    '} }'
@'
namespace EtgMultiplayer {
    using Entry = EtgMultiplayerPlugin.PacketEntry;
    using Foyer = EtgMultiplayerPlugin.FoyerShortcutWire;
    public static class W1403SessionChecks {
        static int vectors, unknown, wireChecks;
        static readonly int[] counts = new int[3];
        static readonly bool[] seen = new bool[256];

        static byte[] Packet(int op, int length, params int[] fields) {
            byte[] b = new byte[length];
            BitConverter.GetBytes(WireProtocol.Magic).CopyTo(b,0);
            b[4] = (byte)op; b[7] = WireProtocol.Revision;
            for (int i=0; i<fields.Length; i+=2) b[fields[i]]=(byte)fields[i+1];
            return b;
        }
        static void Compare(byte[] b,int o,int n,Entry entry,bool own,bool valid) {
            bool oldValid, newValid;
            bool oldOwn = EtgMultiplayerPlugin.Before(b,o,n,entry,out oldValid);
            bool newOwn = PacketSession.TryValidate(b,o,n,b[o+4],entry,out newValid);
            if (oldOwn!=own || newOwn!=oldOwn || oldValid!=valid || newValid!=oldValid)
                throw new Exception(string.Format("op={0:X2} n={1} off={2} {3}: expected {4}/{5}, baseline {6}/{7}, candidate {8}/{9}",
                    b[o+4],n,o,entry,own,valid,oldOwn,oldValid,newOwn,newValid));
            counts[(int)entry]++;
        }
        static void Row(byte[] b,bool valid,bool shape=false,bool owned=true) {
            const int offset=11;
            byte[] frame=new byte[offset+b.Length+7];
            for(int i=0;i<frame.Length;i++) frame[i]=0xCD;
            Buffer.BlockCopy(b,0,frame,offset,b.Length);
            Compare(b,0,b.Length,Entry.Whole,owned,valid);
            Compare(frame,offset,b.Length,Entry.Slice,owned,valid);
            Compare(frame,offset,b.Length,Entry.Shape,shape,shape && valid);
            if(owned) seen[b[4]]=true;
            vectors++;
        }
        // Literal ETGM/C5 bytes, independent of both the production writer and the classifier oracle.
        static byte[] C5(int length, params byte[] fields) {
            byte[] b = new byte[length];
            b[0]=0x45; b[1]=0x54; b[2]=0x47; b[3]=0x4D; b[4]=0xC5;
            fields.CopyTo(b,5);
            return b;
        }
        static void CheckWire(bool ok,string label) {
            if(!ok) throw new Exception("C5 "+label);
            wireChecks++;
        }
        static void Golden(string label,byte[] actual,byte[] expected) {
            CheckWire(BitConverter.ToString(actual)==BitConverter.ToString(expected),label+" bytes");
            Row(actual,true,true);
        }
        static void ReadState(byte[] b,bool ok,int seq,int flags,int index,string name) {
            ushort s; byte f; int i; string t;
            bool parsed=Foyer.TryParseState(b,out s,out f,out i,out t);
            CheckWire(parsed==ok && s==seq && f==flags && i==index && t==name,
                string.Format("parse expected {0}/{1:X4}/{2:X2}/{3}/{4}, got {5}/{6:X4}/{7:X2}/{8}/{9}",
                    ok,seq,flags,index,name,parsed,s,f,i,t));
        }
        static void TestFoyerWire() {
            byte[] right=Foyer.BuildRequest(3,true), left=Foyer.BuildRequest(2,false);
            Golden("right",right,C5(24,3,1,1)); Golden("left",left,C5(24,2,1,2));
            ReadState(right,false,0,0,-1,"");
            foreach(int n in new int[]{23,25}) Row(C5(n,2,1,2),false,true);
            Row(C5(24,2,1,0),false,true); Row(C5(24,0,3,1),false,true);

            for(byte mask=0;mask<16;mask++) {
                int index=(mask&8)!=0 ? 0 : -1;
                byte[] b=Foyer.BuildState(0xABCD,(mask&1)!=0,(mask&2)!=0,(mask&4)!=0,index,"");
                Golden("flags "+mask,b,C5(24,0,2,mask,0xCD,0xAB,unchecked((byte)index),0));
                ReadState(b,true,0xABCD,mask,index,"");
            }
            byte[] empty=Foyer.BuildState(0,false,false,false,-99,null);
            Golden("lower index clamp",empty,C5(24,0,2,0,0,0,0xFF,0));
            ReadState(empty,true,0,0,-1,"");
            byte[] named=Foyer.BuildState(0x1234,true,true,true,999,"\u732B");
            Golden("upper index clamp/UTF-8",named,C5(24,0,2,15,0x34,0x12,127,3,0xE7,0x8C,0xAB));
            ReadState(named,true,0x1234,15,127,"\u732B");

            string x64=new string('x',64);
            byte[] max=C5(76,0,2,8,2,1,0xFF,64);
            for(int i=12;i<max.Length;i++) max[i]=0x78;
            foreach(string name in new string[]{x64,x64+"!"}) {
                byte[] b=Foyer.BuildState(0x0102,false,false,false,-1,name);
                Golden("64-byte cap/"+name.Length,b,max); ReadState(b,true,0x0102,8,-1,x64);
            }
            string x63=new string('x',63);
            byte[] split=Foyer.BuildState(0x0102,false,false,false,-1,x63+"\u00E9");
            max[75]=0xC3; // First byte of U+00E9 survives; the default UTF-8 decoder replaces it.
            Golden("split UTF-8",split,max); ReadState(split,true,0x0102,8,-1,x63+"\uFFFD");

            // The reader starts at zero and accepts enough declared bytes. The classifier enforces exact length.
            foreach(int n in new int[]{13,24,25}) {
                byte[] b=C5(n,0xFA,2,0xE1,0xFE,0xCA,0x80,1,0x41);
                b[0]=0; b[n-1]=(byte)(n==13 ? 0x41 : 0xCE); // ignored magic, seat, flag bits and trailing bytes
                ReadState(b,true,0xCAFE,0xE1,-128,"A"); Row(b,n==24,true);
            }
            byte[] shortEmpty=C5(12,0,2,0,1,0,0xFF,0);
            ReadState(shortEmpty,true,1,0,-1,""); Row(shortEmpty,false,true);
            foreach(byte[] b in new byte[][]{C5(24,0,2,0xF1,1,2,0xFE,13),C5(77,0,2,0xF1,1,2,0xFE,65)}) {
                ReadState(b,false,0x0201,0xF1,-2,""); Row(b,false,true);
            }
            ReadState(null,false,0,0,-1,""); ReadState(C5(11,0,2),false,0,0,-1,"");
            byte[] wrong=(byte[])empty.Clone(); wrong[4]=0;
            ReadState(wrong,false,0,0,-1,"");
            CheckWire(Foyer.IsComplete(wrong,0,24),"shape must not duplicate the outer opcode check");
            byte[] framed=new byte[11+split.Length+7]; split.CopyTo(framed,11);
            ReadState(framed,false,0,0,-1,"");
            CheckWire(Foyer.IsComplete(framed,11,76) && !Foyer.IsComplete(framed,11,75)
                && !Foyer.IsComplete(framed,11,77),"exact offset/length despite backing tail");
            CheckWire(!Foyer.IsComplete(null,0,24) && !Foyer.IsComplete(empty,-1,24)
                && !Foyer.IsComplete(empty,1,24) && !Foyer.IsComplete(empty,0,7),"invalid ranges");

            bool valid; int accepted=0;
            for(int i=0;i<256;i++) PacketSession.TryValidate(framed,11,76,0xC5,Entry.Slice,out valid);
            long start=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<8192;i++) if(PacketSession.TryValidate(framed,11,76,0xC5,Entry.Slice,out valid) && valid) accepted++;
            long delta=GC.GetAllocatedBytesForCurrentThread()-start;
            CheckWire(accepted==8192 && delta==0,"warm slice: accepted="+accepted+", allocated="+delta);
        }
        public static string Run() {
            foreach(int op in new int[]{2,0x7E,0x83}) {
                Row(Packet(op,24),true); Row(Packet(op,28),true); Row(Packet(op,23),false);
            }
            byte[] slot=Packet(3,68,5,3,6,2,8,1,24,1,40,1);
            BitConverter.GetBytes(WireProtocol.CompatibilityRevision).CopyTo(slot,48);
            Row(slot,true); slot[48]^=1; Row(slot,false);
            foreach(int op in new int[]{4,5}) { Row(Packet(op,24),false); Row(Packet(op,8),false); }
            byte[] id=Packet(6,56,5,3,6,254,8,1,24,1,28,1,48,1);
            Row(id,true); id[28]=0; Row(id,false);
            Row(Packet(7,40,6,15,16,3,39,1),true);
            Row(Packet(7,40,6,15,16,3),false);              // empty GUID with nonempty slice padding
            Row(Packet(7,40,6,0x11,24,1),false);           // reserved bit
            Row(Packet(7,40,6,2,24,1),false);              // missing host
            Row(Packet(7,40,6,1,16,4,24,1),false);         // seat count
            Row(Packet(8,24,7,0),true); Row(Packet(8,40,6,5,24,1),true); Row(Packet(8,40,6,5),false);
            foreach(int n in new int[]{40,44,60,64,80}) Row(Packet(9,n),true);
            foreach(int n in new int[]{39,41,43,45,59,61,63,65,79,81}) Row(Packet(9,n),false);
            Row(Packet(0x0D,124,6,1),true); Row(Packet(0x0D,124,6,2),true); Row(Packet(0x0D,124,6,3),false);
            Row(Packet(0x0E,104,5,1,8,1,12,1,16,1,32,1,48,1,72,4),true);
            Row(Packet(0x0E,104,5,1,8,1,12,1,16,1,32,1,48,1,72,5),false);
            Row(Packet(0x0E,106,5,4,8,1,12,1,16,1,32,1,48,1,64,2),true);
            Row(Packet(0xA5,24,5,1,6,1,8,1,12,1),true);
            Row(Packet(0xA6,184,6,1,8,1,144,3,148,1,149,32),true);
            Row(Packet(0xA7,24,5,1,8,1,12,1),true);
            Row(Packet(0xA8,9,5,1,6,1),true); Row(Packet(0xA8,10,5,1,6,1),false);
            Row(Packet(0xA9,24,5,1,8,1),true); Row(Packet(0xAA,24,8,1,12,1),true);
            Row(Packet(0xAB,40,6,1,24,1),true);
            byte[] batch=Packet(0x2C,28,5,1,6,2,7,0,8,8,18,8);
            Packet(0x10,8).CopyTo(batch,10); Packet(0x10,8).CopyTo(batch,20);
            Row(batch,true,true); batch[7]=1; Row(batch,false,true);
            Row(Packet(0x37,13,6,1,8,1,12,5),true,true); Row(Packet(0x37,13,6,1,8,1,12,6),false,true);
            Row(Packet(0x54,1164,6,4,7,2,13,255),true,true);
            Row(Packet(0x54,1164,6,4,7,255,13,2),false,true); // end reason is not the version
            Row(Packet(0x54,1163,6,4,7,2,13,255),false,true);
            Row(Packet(0x54,1164,6,3,7,2,13,255),false,true);
            Row(Packet(0x62,60),true,true); Row(Packet(0x62,60,7,0),false,true);
            Row(Packet(0x63,24,7,0),true,true); Row(Packet(0x63,25),false,true);
            Row(Packet(0xC5,24,6,1,7,2),true,true); Row(Packet(0xC5,24,6,1,7,3),false,true);
            Row(Packet(0xC5,76,6,2,11,64),true,true);
            TestFoyerWire();
            for(int op=0;op<seen.Length;op++) if(!seen[op]) {
                Row(Packet(op,24),false,false,false); unknown++;
            }
            if(unknown!=231) throw new Exception("Missing owned vector");
            foreach(Type t in new Type[]{typeof(PacketSession),typeof(EtgMultiplayerPlugin.SessionPacketAccess)}) {
                if(!t.IsAbstract || !t.IsSealed) throw new Exception("Not static: "+t);
                foreach(var f in t.GetFields(System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Public |
                    System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance))
                    if(!f.IsLiteral) throw new Exception("Runtime state in "+t+"."+f.Name);
            }
            return string.Format("vectors={0} (outside={1}), Whole={2} Slice(+11)={3} Shape(+11)={4}; pairs={5}; C5 wire={6}, warm slices=8192/0B",
                vectors,unknown,counts[0],counts[1],counts[2],counts[0]+counts[1]+counts[2],wireChecks);
        }
    }
}
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/optimize+'
$report = [EtgMultiplayer.W1403SessionChecks]::Run()
"PASS W14-03 ($layout): B01 25/25; $report; bare-0x2C rejected at ingress (source); offline in-memory C# 5."
