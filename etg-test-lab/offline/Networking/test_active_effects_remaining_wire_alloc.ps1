$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
# Historical object only; the current input is the split ActiveEffects domain.
$before = (git --no-optional-locks --no-lazy-fetch -c protocol.allow=never -c core.fsmonitor=false --no-pager -C $root show 'a8f2adfe:src/EtgMultiplayerActiveEffects.cs') -join "`n"
if ($LASTEXITCODE) { throw 'Cannot read baseline' }
$extractor = Join-Path $root 'tools/extract_product_members.ps1'
$source = Join-Path $root 'src'
$after = (& $extractor -Source $source -Domain ActiveEffects).Replace("`r",'')
$protocol = (& $extractor -Source $source -Domain ActiveEffects -TypeName EtgMultiplayer.ActiveItemProtocolFlow -TypeFile EtgMultiplayerActiveEffectProtocol.cs).Replace("`r",'')
if ([regex]::Matches($before,'BitConverter\.GetBytes\(').Count -ne 14 -or
    $after.Contains('BitConverter.GetBytes(')) { throw 'Unexpected allocation sites' }

function Extract($src,$pattern) {
    $m = [regex]::Matches($src, "(?ms)$pattern")
    if ($m.Count -ne 1) { throw "Expected one match: $pattern" }
    $m[0].Value
}

# Check the publication region, not the sender's scheduling/business logic.
function SyntaxKey($node) {
    ($node.DescendantTokens() | ForEach-Object { $_.Text }) -join ''
}
function AssertSenderPublication([string]$body, [string]$caller) {
    # A semantic model checks local reachability only; nothing is emitted or loaded.
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Sender { $body }", $null, '', $null, [Threading.CancellationToken]::None)
    $method = $tree.GetRoot().Members[0].Members[0]
    if (!$method.Body -or $method.ContainsDiagnostics -or $method.ContainsDirectives -or $method.Identifier.ValueText -cne $caller) {
        throw "Invalid production sender $caller"
    }
    $request = $caller -ceq 'SendActiveItemRequest'
    $pending = if ($caller -ceq 'SendActiveItemConsumerReceipt') { 'shared' } else { 'pending' }
    $buildKey = "byte[]packet=BuildActiveItemRequest(host,$pending);"
    $recordKey = 'state.activeUseLedger.RecordRequest(packet);'
    $sendKey = 'host.ProtocolSendToHost(packet);'
    $ackKey = if ($pending -ceq 'shared') {
        'if(!RememberActiveItemAck(host,ownerSlot,shared.ordinal,packet))return;'
    } else { 'if(!RememberActiveItemAck(host,host.ProtocolSlot,pending.ordinal,packet))return;' }
    $order = @{}; $calls = @{}
    $statements = @($method.Body.Statements)
    $keys = @($statements | ForEach-Object { SyntaxKey $_ })
    foreach ($key in $buildKey,$recordKey,$sendKey) {
        $positions = @(for ($i=0; $i -lt $keys.Count; $i++) { if ($keys[$i] -ceq $key) { $i } })
        if ($positions.Count -ne 1) { throw "Sender $($caller): expected one top-level build/record/send: $key" }
        $order[$key] = $positions[0]
    }
    $owner = 'EtgMultiplayerActiveEffectsStatestate=host.AuthorityState;'
    if (@($keys | Where-Object { $_ -ceq $owner }).Count -ne 1 -or [array]::IndexOf($keys,$owner) -ge $order[$buildKey]) {
        throw "Sender $($caller): wrong ledger owner"
    }
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('SenderReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]] @($tree))
    $model = $compilation.GetSemanticModel($tree)
    foreach ($key in $buildKey,$recordKey,$sendKey) {
        $flow = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$statements[$order[$key]])
        if (!$flow.Succeeded -or !$flow.StartPointIsReachable) { throw "Sender $($caller): unreachable publication: $key" }
    }
    foreach ($node in $method.Body.DescendantNodes()) {
        $kind = $node.GetType().Name
        if ($kind -in 'GotoStatementSyntax','LabeledStatementSyntax','LocalFunctionStatementSyntax','AnonymousMethodExpressionSyntax','SimpleLambdaExpressionSyntax','ParenthesizedLambdaExpressionSyntax','ObjectCreationExpressionSyntax','ImplicitObjectCreationExpressionSyntax','AwaitExpressionSyntax','RefExpressionSyntax') {
            throw "Sender $($caller): unreviewed control flow"
        }
        if ($kind -eq 'IdentifierNameSyntax' -and $node.Identifier.ValueText -ceq 'packet' -and
            $node.SpanStart -lt $statements[$order[$buildKey]].SpanStart) { throw "Sender $($caller): packet escapes before build" }
        if ($kind -eq 'AssignmentExpressionSyntax' -and (SyntaxKey $node.Left) -cin @('host','state','state.activeUseLedger','host.AuthorityState')) {
            throw "Sender $($caller): reassigned host/state"
        }
        if ($kind -eq 'ReturnStatementSyntax' -and $node.SpanStart -lt $statements[$order[$buildKey]].SpanStart) {
            $guard = if ($node.Parent.GetType().Name -eq 'BlockSyntax') { $node.Parent.Parent } else { $node.Parent }
            if ($guard.GetType().Name -ne 'IfStatementSyntax' -or $guard.Parent -ne $method.Body -or $node.Expression -or
                (SyntaxKey $guard.Condition) -cnotin @('blocked||waitingForWindow','!host.ProtocolHasHost','!host.AuthorityIsClient||!host.ProtocolHasHost')) {
                throw "Sender $($caller): unexpected return before publication"
            }
        }
        if ($kind -ne 'InvocationExpressionSyntax') { continue }
        $target = SyntaxKey $node.Expression
        $call = SyntaxKey $node
        if ($target -cin @('BuildActiveItemRequest','state.activeUseLedger.RecordRequest','host.ProtocolSendToHost','RememberActiveItemAck')) {
            $calls[$target] = 1 + [int]$calls[$target]
            continue
        }
        # Known non-publishing operations cannot receive the payload or an owner callback.
        if ($call -cin @('host.ProtocolWaitingForRecovery(firstSend,pending.ordinal)','ReferenceEquals(earlier,pending)',
            'state.activeUseLedger.RecordInvalidUse()','state.activeItemPending.Remove(pending)')) { continue }
        if ($target -ceq 'host.AuthorityLogBoth' -and $node.ArgumentList.Arguments.Count -eq 1 -and
            !($node.ArgumentList.Arguments[0].Expression.DescendantNodesAndSelf() | Where-Object {
                $_.GetType().Name -eq 'IdentifierNameSyntax' -and $_.Identifier.ValueText -cin @('packet','state','host')
            })) { continue }
        throw "Sender $($caller): unreviewed helper $target"
    }
    foreach ($target in 'BuildActiveItemRequest','state.activeUseLedger.RecordRequest','host.ProtocolSendToHost') {
        if ($calls[$target] -ne 1) { throw "Sender $($caller): repeated or nested call $target" }
    }
    if ([int]$calls['RememberActiveItemAck'] -ne [int](!$request)) { throw "Sender $($caller): unexpected ACK guard" }

    $build = $order[$buildKey]; $recordAt = $order[$recordKey]; $sendAt = $order[$sendKey]
    if ($build -ge $recordAt -or $recordAt -ge $sendAt) { throw "Sender $($caller): publication order" }
    $nullKey = if ($request) {
        'if(packet==null){state.activeUseLedger.RecordInvalidUse();state.activeItemPending.Remove(pending);host.AuthorityLogBoth("Active-item request dropped: no wire ID for local item "+pending.itemId);return;}'
    } else { 'if(packet==null)return;' }
    if ($keys[$build+1] -cne $nullKey) { throw "Sender $($caller): missing or bypassed null guard" }
    $edits = 0
    for ($i=$build+2; $i -lt $statements.Count; $i++) {
        $key = $keys[$i]
        if ($i -eq $recordAt -or $i -eq $sendAt) { continue }
        if ($i -gt $recordAt -and $i -lt $sendAt -and !$request -and $key -ceq $ackKey) { continue }
        if ($i -gt $sendAt -and $key -cin @('state.activeItemAnswerConfirmationsSent++;',
            'if(pending.attempts==1)host.AuthorityLogBoth("Active-item request sent profile="+pending.profile+" item="+pending.itemId+" ordinal="+pending.ordinal+" point="+pending.point);')) { continue }
        $writer = $statements[$i]
        if ($writer.GetType().Name -eq 'IfStatementSyntax' -and !$writer.Else -and
            (SyntaxKey $writer.Condition) -ceq 'pending.profile==V.ActiveProfileGoopLine') { $writer = $writer.Statement }
        if ($i -lt $recordAt -and $writer.GetType().Name -eq 'ExpressionStatementSyntax') {
            $expr = $writer.Expression
            if ($expr.GetType().Name -eq 'AssignmentExpressionSyntax' -and $expr.OperatorToken.Text -ceq '=' -and
                $expr.Left.GetType().Name -eq 'ElementAccessExpressionSyntax' -and (SyntaxKey $expr.Left.Expression) -ceq 'packet' -and
                @($expr.DescendantNodes() | Where-Object { $_.GetType().Name -eq 'AssignmentExpressionSyntax' }).Count -eq 0 -and
                @($expr.DescendantTokens() | Where-Object { $_.ValueText -ceq 'packet' }).Count -eq 1 -and
                (SyntaxKey $expr) -cnotmatch '(?:\+\+|--|\bref\b)') { $edits++; continue }
        }
        throw "Sender $($caller): unreviewed write/escape/control flow after build: $key"
    }
    if ($edits -eq 0 -or (!$request -and ($sendAt -ne $recordAt+2 -or $keys[$recordAt+1] -cne $ackKey))) {
        throw "Sender $($caller): missing final payload edit or ACK guard"
    }
}

function AssertReceiptAck([string]$body) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class ReceiptAck { $body }", $null, '', $null, [Threading.CancellationToken]::None)
    $method = $tree.GetRoot().Members[0].Members[0]
    if (!$method.Body -or $method.ContainsDiagnostics -or $method.ContainsDirectives -or
        $method.Identifier.ValueText -cne 'RememberActiveItemAck') { throw 'Invalid production receipt ACK' }

    $nodes = @($method.Body.DescendantNodes())
    $payload = @($nodes | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and $_.Identifier.ValueText -ceq 'packet'
    })
    if ($payload.Count -ne 1 -or (SyntaxKey $payload[0].Parent) -cne 'table[ordinal]=packet' -or
        $payload[0].Parent.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax]) {
        throw 'Receipt ACK must retain the same packet exactly once without writing or forwarding it'
    }
    $store = $payload[0].Parent.Parent
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('ReceiptAckReachability').AddSyntaxTrees([Microsoft.CodeAnalysis.SyntaxTree[]] @($tree))
    $model = $compilation.GetSemanticModel($tree)
    $flow = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::AnalyzeControlFlow($model,$store)
    if (!$flow.Succeeded -or !$flow.StartPointIsReachable) { throw 'Receipt ACK cache store is unreachable' }
    if ($store.Parent -ne $method.Body) { throw 'Receipt ACK cache store is conditional or nested' }

    # Only an existing ordinal may return without caching. A new one must store before success.
    $returns = @($nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ReturnStatementSyntax] })
    if ($returns.Count -ne 2 -or (SyntaxKey $returns[0].Parent) -cne 'if(table.ContainsKey(ordinal))returnfalse;' -or
        $returns[0].Parent.Parent -ne $method.Body -or $returns[0].SpanStart -ge $store.SpanStart -or
        (SyntaxKey $returns[1]) -cne 'returntrue;' -or $returns[1].Parent -ne $method.Body -or
        $returns[1].SpanStart -le $store.SpanStart -or
        @($nodes | Where-Object { $_.GetType().Name -in 'GotoStatementSyntax','LabeledStatementSyntax' }).Count) {
        throw 'Receipt ACK must check duplicate before store and return success after store'
    }

    # Resolve the stored table from the host's bucket for this owner, not a writable copy.
    $owner = 'EtgMultiplayerActiveEffectsStatestate=host.AuthorityState;'
    $lookup = 'state.activeItemAckPackets.TryGetValue(ownerSlot,outtable)'
    $createTable = 'table=newDictionary<uint,byte[]>();'
    $bindTable = 'state.activeItemAckPackets[ownerSlot]=table;'
    $bucket = 'if(!' + $lookup + '){' + $createTable + $bindTable + '}'
    $previous = -1
    foreach ($required in $owner,'Dictionary<uint,byte[]>table;',$bucket) {
        $sites = @($method.Body.Statements | Where-Object { (SyntaxKey $_) -ceq $required })
        if ($sites.Count -ne 1 -or $sites[0].SpanStart -le $previous -or $sites[0].SpanStart -ge $returns[0].SpanStart) {
            throw 'Receipt ACK must cache in the real host owner bucket before the duplicate guard'
        }
        $previous = $sites[0].SpanStart
    }

    # Restrict references to that owner and cache to the reviewed operations. An array
    # write through table[ordinal] (or a local alias of it) would not mention packet.
    $approved = @(foreach ($node in $nodes) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) {
            $key = SyntaxKey $node
            if (($key -ceq $lookup -and $node.SpanStart -lt $store.SpanStart) -or
                $key -cin @('table.ContainsKey(ordinal)','state.activeItemAckOrder.TryGetValue(ownerSlot,outorder)',
                    'order.Enqueue(ordinal)','order.Dequeue()','table.Remove(oldest)')) { $node.Span; continue }
            throw 'Receipt ACK uses an unreviewed helper'
        }
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -or
            $node -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax]) {
            $key = SyntaxKey $node
            if ($node -eq $store -or ($node.SpanStart -lt $store.SpanStart -and
                $key -cin @($owner,$createTable,$bindTable)) -or
                $key -cin @('state.activeItemAckOrder[ownerSlot]=order;','state.activeItemAckReclaims++;')) { $node.Span }
        }
    })
    foreach ($ref in $nodes | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax] -and
        $_.Identifier.ValueText -cin @('packet','table','host','state','AuthorityState','activeItemAckPackets','ownerSlot','ordinal') }) {
        if (!($approved | Where-Object { $_.Contains($ref.Span) })) {
            throw 'Receipt ACK uses an unreviewed owner/cache reference or alias write'
        }
    }
}

# Compile actual builders and the ledger serialization block, without Unity or transport.
function Fixture($src,$name) {
    # Map the current state fields to the fixture's existing cache and ledger slots.
    if ($name -eq 'Current') { $src = $src.Replace('activeEffectsState.', '') }
    $layout = if ($name -eq 'Current') {
        Extract $src '^        \[StructLayout\(LayoutKind.Explicit\)\]\n        private struct ActiveEffectWord.*?^        \}'
    }
    if ($name -eq 'Current') {
        $builders = foreach ($method in 'BuildActiveItemRequest','BuildActiveItemUsedPacket') {
            (Extract $protocol ("^        internal static byte\[\] $method" + '\(.*?^        \}')).
                Replace('EtgMultiplayerPlugin host', 'Current host').
                Replace('EtgMultiplayerActiveEffectsState', 'Current').
                Replace('EtgMultiplayerPlugin.PutActiveItemFields', 'PutActiveItemFields').
                Replace('EtgMultiplayerPlugin.EconomyPacketAccess.MsgActiveItemUsed', 'MsgActiveItemUsed').
                Replace('V.', '').Replace('new byte[ActiveItemUseDatagramSize]', 'new byte[host.size]')
        }
        $request, $answer = $builders
        $wordWriter = (Extract $src '^        internal static void PutActiveItemFields\(.*?^        \}').Replace('UnityEngine.Vector2','Vector2')
        $wireId = (Extract $protocol '^        internal static int ActiveItemWireId\(.*?^        \}').Replace('EtgMultiplayerPlugin host','Current host')
        $buildHost = 'this, '
        $fixturePort = @'
    Current AuthorityState { get { return this; } }
    byte ProtocolSlot { get { return mySlot; } }
    readonly PickupIdMap ProtocolItems = new PickupIdMap();
    sealed class PickupIdMap { public int ToWirePickupId(int id) { return id; } }
'@
    } else {
        $request = Extract $src '^        private byte\[\] BuildActiveItemRequest\(.*?^        \}'
        $answer = Extract $src '^        private byte\[\] BuildActiveItemUsedPacket\(.*?^        \}'
        $wireId = 'int ActiveItemWireId(int id) { return id; }'
    }
    $credit = if ($name -eq 'Current') {
        Extract $src 'byte\[\] packet = damageCreditSend;\n.*?(?=activeItemDamageCreditSent\+\+;)'
    } else {
        (Extract $src 'damageCreditSequence\+\+;\n.*?(?=activeItemDamageCreditSent\+\+;)') -replace '^damageCreditSequence\+\+;', ''
    }
    # The former builder write now occurs at all three callers, after the final payload edit.
    # Use the real writer (including its ownership behavior), not a fixture assignment.
    if ($name -eq 'Current') {
        $senders = @{}
        foreach ($caller in 'SendActiveItemRequest','SendActiveItemReceipt','SendActiveItemConsumerReceipt') {
            $body = Extract $protocol ("^        internal static void " + $caller + '\(.*?^        \}')
            AssertSenderPublication $body $caller
            $senders[$caller] = $body
        }
        $ack = Extract $protocol '^        internal static bool RememberActiveItemAck\(.*?^        \}'
        AssertReceiptAck $ack
        $store = 'table[ordinal] = packet;'
        $record = 'state.activeUseLedger.RecordRequest(packet);'
        $send = 'host.ProtocolSendToHost(packet);'
        $receiptName = 'SendActiveItemReceipt'
        $receipt = $senders[$receiptName]
        $mutations = @(
            @('early-send', $receipt.Replace($record, "$send $record"), 'expected one top-level'),
            @('move-send-before-record', $receipt.Replace($send, '').Replace($record, "$send $record"), 'publication order'),
            @('unreachable-publication', $receipt.Replace('byte[] packet =', 'throw null; byte[] packet ='), 'unreachable publication'),
            @('fabricated-ledger-owner', $receipt.Replace('state = host.AuthorityState;', 'state = null;'), 'wrong ledger owner'),
            @('nested-early-send', $receipt.Replace($record, "if (kind == 2) { $send } $record"), 'repeated or nested'),
            @('duplicate-record', $receipt.Replace($record, "$record $record"), 'expected one top-level'),
            @('late-nested-write', $receipt.Replace($record, "$record if (kind == 2) { packet[25] = 0; }"), 'unreviewed write/escape'),
            @('wrong-payload', $receipt.Replace($send, 'host.ProtocolSendToHost(other);'), 'expected one top-level'),
            @('helper-bypass', $receipt.Replace($record, "Bypass(host, packet); $record"), 'unreviewed helper'),
            @('ack-cache-alias-write', $ack.Replace($store, "$store table[ordinal][25] ^= 1;"), 'unreviewed owner/cache reference or alias write', 'ACK'),
            @('ack-unreachable-store', $ack.Replace($store, "if (false) { $store }"), 'cache store is unreachable', 'ACK')
        )
        foreach ($mutation in $mutations) {
            $isAck = $mutation.Count -eq 4 -and $mutation[3] -ceq 'ACK'
            $original = if ($isAck) { $ack } else { $receipt }
            if ($mutation[1] -ceq $original) { throw "Ineffective publication mutation: $($mutation[0])" }
            try {
                if ($isAck) { AssertReceiptAck $mutation[1] }
                else { AssertSenderPublication $mutation[1] $receiptName }
            }
            catch {
                if (!$_.Exception.Message.Contains($mutation[2])) { throw }
                continue
            }
            throw "Publication mutation escaped: $($mutation[0])"
        }
        Write-Host "ACTIVE_EFFECTS_SENDER_MUTATIONS rejected=$($mutations.Count)"
        $ledgerPath = @(Get-ChildItem (Join-Path $root 'src') -Recurse -File -Filter 'EtgMultiplayerActiveUseLedgerCore.cs')
        if ($ledgerPath.Count -ne 1) { throw 'Missing or ambiguous ActiveUseLedgerCore' }
        $recorder = Extract ([IO.File]::ReadAllText($ledgerPath[0].FullName)) '^        internal void RecordRequest\(byte\[\] packet\).*?^        \}'
        $record = 'if (result != null) RecordRequest(result);'
        $checkLatest = @'
            if (result != null) {
                byte[] snapshot = lastActiveItemRequestPacket;
                if (snapshot == null || snapshot.Length != result.Length)
                    throw new Exception("Current latest request snapshot length/null mismatch");
                if (Object.ReferenceEquals(snapshot, result))
                    throw new Exception("Current latest request snapshot aliases the built packet");
                for (int i = 0; i < result.Length; i++) {
                    byte original = result[i];
                    if (snapshot[i] != original) throw new Exception("Current latest request snapshot mismatch at byte " + i);
                    result[i] ^= 0xff;
                    byte retained = snapshot[i];
                    result[i] = original; // Preserve the wire bytes for the differential checks.
                    if (retained != original) throw new Exception("Wire mutation changed snapshot byte " + i);
                }
            }
'@
    } else {
        $checkLatest = @'
            if(result!=null && lastActiveItemRequestPacket!=result)
                throw new Exception("Baseline latest request cache does not reference the built packet");
'@
    }
    # The current ledger borrows its owner's output. Supply a fresh destination for each
    # ownership/bounds probe; the allocation figure includes this fixture buffer.
    $creditBuffer = if ($name -eq 'Current') { 'byte[] damageCreditSend = new byte[size];' }
    $constants = foreach ($id in 'ActiveItemUseDatagramSize','ActiveItemProfileOffset','ActiveItemRequestFlagsOffset') {
        if ($name -ceq 'Current' -and $id -ceq 'ActiveItemUseDatagramSize') {
            Extract $src '(?:private|internal) const int ActiveItemUseDatagramSize = ActiveItemWire\.DatagramSize;'
        } else {
            Extract $src "(?:private|internal) const int $id = \d+;"
        }
    }
    $opcodes = foreach ($id in 'MsgActiveItemUse','MsgActiveItemUsed','MsgDamageCredit') {
        if ($name -ceq 'Current') {
            $ownerField = @{ MsgActiveItemUse='Use'; MsgActiveItemUsed='Used'; MsgDamageCredit='DamageCredit' }[$id]
            Extract $src "(?:private|internal) const byte $id = ActiveItemWire\.$ownerField;"
        } else {
            Extract $src "(?:private|internal) const byte $id = 0x[0-9A-Fa-f]+;"
        }
    }
    # Vary the fixed array size only for synthetic boundary probes.
    $request,$answer,$credit = @($request,$answer,$credit) -replace 'new byte\[ActiveItemUseDatagramSize\]', 'new byte[size]'
@"
public class $name {
    $constants
    $layout
    const uint Magic = 0xFEDCBA98;
    $opcodes
    const byte ProtocolRevision=255, mySlot=4, damageCreditGeneration=5;
    internal struct Vector2 { public float x,y; }
    internal class PendingActiveItemRequest {
        public int itemId;
        public uint ordinal;
        public Vector2 point;
        public byte profile,flags;
    }
    int size = ActiveItemUseDatagramSize;
    byte[] lastActiveItemRequestPacket;
    byte[][] lastActiveItemRequestByProfile = new byte[16][];
    PendingActiveItemRequest p = new PendingActiveItemRequest();
    $fixturePort
    $wireId
    $wordWriter
    $request
    $answer
    $recorder
    public byte[] Run(int kind,int length,int id,uint bits,float x,float y,byte profile) {
        size = length == -1 ? ActiveItemUseDatagramSize : length;
        p.itemId=id; p.ordinal=bits; p.profile=profile; p.flags=255;
        p.point.x=x; p.point.y=y;
        if(kind==0) {
            byte[] result=BuildActiveItemRequest($( $buildHost )p);
            $record
            if(result!=null && profile<16 && lastActiveItemRequestByProfile[profile]!=result)
                throw new Exception("$name per-profile cache does not reference the built packet");
$checkLatest
            return result;
        }
        if(kind==1) return BuildActiveItemUsedPacket($( $buildHost )255,id,bits,profile,p.point,254,253);
        uint damageCreditSequence=bits;
        long damageCreditLedgerEvents=id;
        float damageCreditLedgerTotal=x;
        $creditBuffer
        $credit
        return packet;
    }
}
"@
}

$activeWire = [IO.File]::ReadAllText((Join-Path $source 'Networking/ActiveItemWire.cs'))
$code = "using System; using System.Runtime.InteropServices; using ActiveItemWire=EtgMultiplayer.ActiveItemWire;`n" + $activeWire + "`n" + (Fixture $before Baseline) + (Fixture $after Current) + @'
public static class CompareActive {
    delegate byte[] Build(int k,int n,int id,uint bits,float x,float y,byte profile);
    static void Equal(byte[] a,byte[] b) {
        if(a==null && b==null) return;
        if(a==null || b==null || a.Length!=b.Length) throw new Exception("Length/null mismatch");
        for(int i=0;i<a.Length;i++) if(a[i]!=b[i]) throw new Exception("Byte "+i);
    }
    static Type Probe(Build build,int k,int n,out byte[] data) {
        data=null;
        try { data=build(k,n,1,2,3,4,5); return null; }
        catch(ArgumentException e) { return e.GetType(); }
        catch(IndexOutOfRangeException e) { return e.GetType(); }
    }
    static long Measure(Build build,int k) {
        for(int i=0;i<5000;i++) build(k,-1,i,2,3,4,5);
        long start=GC.GetAllocatedBytesForCurrentThread();
        for(int i=0;i<50000;i++) build(k,-1,i,2,3,4,5);
        return GC.GetAllocatedBytesForCurrentThread()-start;
    }
    public static void Check() {
        Build old=new Baseline().Run, now=new Current().Run;
        uint[] patterns={0,0x80000000,1,0x80000001,0x7fc12345,0xffc54321,0x7f800000,
            0xff800000,0x7f7fffff,0xff7fffff,0xffffffff};
        for(int k=0;k<3;k++) {
            foreach(uint bits in patterns)
            foreach(int id in new int[]{int.MinValue,-1,0,int.MaxValue})
            foreach(byte profile in new byte[]{0,15,16,255}) {
                float x=BitConverter.Int32BitsToSingle(unchecked((int)bits));
                float y=BitConverter.Int32BitsToSingle(unchecked((int)(bits^0x80000000)));
                byte[] a=old(k,-1,id,bits,x,y,profile), b=now(k,-1,id,bits,x,y,profile);
                Equal(a,b);
                if(b==null) continue;
                byte[] c=now(k,-1,id,bits,x,y,profile);
                if(b.Length!=28 || b==c) throw new Exception("Ownership");
                c[0]^=255;
                Equal(a,b);
            }
            for(int n=0;n<=29;n++) {
                byte[] a,b;
                Type legacy=Probe(old,k,n,out a), current=Probe(now,k,n,out b);
                // These are artificial destinations, never a production packet size.
                // Current writers validate all four words before the descriptor bytes.
                bool reordered=(k==0 && n>=4 && n<8) || (k==1 && n>=4 && n<24);
                if(reordered) {
                    if(legacy!=typeof(IndexOutOfRangeException) || current!=typeof(ArgumentException) || a!=null || b!=null)
                        throw new Exception("Reordered bounds "+k+"/"+n);
                } else if(legacy!=current) throw new Exception("Bounds "+k+"/"+n);
                Equal(a,b);
            }
            long prev=Measure(old,k), next=Measure(now,k);
            Console.WriteLine("{0}: {1} -> {2} B/packet",new[]{"request","answer","credit"}[k],prev/50000.0,next/50000.0);
            if(next>=prev) throw new Exception("No savings");
        }
        Console.WriteLine("ACTIVE_EFFECTS_WIRE packets=3 senders=3 byteCases=528 boundsCases=90");
    }
}
'@
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
[CompareActive]::Check()
