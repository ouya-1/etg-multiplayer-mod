#requires -Version 7.0
# #2781. Parse the entire product; emit only the real cursor and its scalar integration slices into RAM.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
foreach ($dll in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $dll)
}
$c5 = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion([Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$src = Join-Path $root 'src'
$files = @(Get-EtgmSourceFile $src)
$meshPath = [IO.Path]::GetFullPath((Join-Path $src 'Presentation/EtgMultiplayerPlayerMeshes.cs'))
$recoveryPath = [IO.Path]::GetFullPath((Join-Path $src 'Session/EtgMultiplayerRecoveryCompletion.cs'))
$sessionRelative = 'Session/EtgMultiplayerSession.cs'
$raw = 'nextPlayerMeshId'
$holder = 'playerMeshIdCursor'
$ownerName = 'PlayerMeshIdCursorCore'

function Need([bool]$ok, [string]$why) { if (!$ok) { throw $why } }
function One([array]$values, [string]$label) {
    Need ($values.Count -eq 1) "Expected exactly one $label, found $($values.Count)"
    $values[0]
}
function Compact($node) { -join $(foreach ($token in $node.DescendantTokens()) { $token.Text }) }
function Rejects([scriptblock]$check, [string]$reason) {
    try { & $check | Out-Null }
    catch {
        if (!$_.Exception.Message.StartsWith($reason,[StringComparison]::Ordinal)) { throw }
        return
    }
    throw "Missed negative: $reason"
}
function Find-Method($type, [string]$name) {
    One @($type.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name }) $name
}
function Find-Assignment($method, [string]$left) {
    One @($method.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and (Compact $_.Left) -ceq $left }) "$($method.Identifier).$left"
}
# Reject an outside storage declaration, write, increment/decrement or by-reference escape.
function RawWrite($token) {
    $node = $token.Parent
    if ($node -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { return $true }
    while ($node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
        ($node.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $node.Parent.Name.Span.Equals($node.Span))) { $node = $node.Parent }
    $p = $node.Parent
    if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left.Span.Equals($node.Span)) { return $true }
    if ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefKindKeyword.Text -cin @('ref','out','in')) { return $true }
    return ($p.Kind().ToString() -cin @('PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression','RefExpression','MakeRefExpression','AddressOfExpression'))
}
function Allocation-Projection($method) {
    $assign = Find-Assignment $method 'frame.shot.id'
    $reserve = One @($method.Body.Statements | Where-Object { (Compact $_) -ceq 'uintmeshId=playerMeshIdCursor.AllocateMeshId();' }) 'reserve from cursor'
    $zero = One @($method.Body.Statements | Where-Object { (Compact $_) -ceq 'if(meshId==0)return;' }) 'refuse exhausted ID'
    Need ((Compact $assign) -ceq 'frame.shot.id=meshId' -and
        $assign.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and
        $assign.Parent.Parent.Span.Equals($method.Body.Span) -and
        $reserve.Span.End -le $zero.SpanStart -and $zero.Span.End -le $assign.SpanStart) 'Capture must assign only a valid ID allocated by the cursor'
    foreach ($token in $method.Body.DescendantTokens()) {
        if ($token.SpanStart -ge $reserve.Span.End -and $token.SpanStart -lt $assign.SpanStart -and
            $token.ValueText -ceq 'meshId') {
            Need (!(RawWrite $token)) "Reserved meshId overwritten or escaped before publication: $($token.GetLocation().GetLineSpan())"
        }
    }
    @{ Assign=$assign; Reserve=$reserve; Zero=$zero }
}

# Require each production reference at its own call site, not just a global count.
$holderWhitelist = @{
    'Presentation/EtgMultiplayerPlayerMeshes.cs:<field>' = 'privatereadonlyPlayerMeshIdCursorCoreplayerMeshIdCursor=newPlayerMeshIdCursorCore();'
    'Presentation/EtgMultiplayerPlayerMeshes.cs:nextPlayerMeshId' = 'privateuintnextPlayerMeshId{get{returnplayerMeshIdCursor.CurrentId;}}'
    'Presentation/EtgMultiplayerPlayerMeshes.cs:CaptureLocalPlayerMeshInternal' = 'uintmeshId=playerMeshIdCursor.AllocateMeshId();'
    'Session/EtgMultiplayerRecoveryCompletion.cs:PublishClientRecoveryCompletion' = 'playerMeshIdCursor.PublishRecoveredId(completion.nextMesh);'
    'Session/EtgMultiplayerSession.cs:StampSessionOffer' = 'playerMeshIdCursor.NonWrapping=true;'
    'Session/EtgMultiplayerSession.cs:ApplyAdmittedSlot' = 'playerMeshIdCursor.NonWrapping=true;'
}
$holderSessionSites = @{
    'Session/EtgMultiplayerSession.cs:StampSessionOffer' = @{
        Parameters=@(@{ Type='byte[]'; Name='packet' })
        Guard='packet[4]==MsgSlotAssign&&TeamEntryWire.CatalogOffset(packet)==TeamEntryWire.AssignmentSize+1'
    }
    'Session/EtgMultiplayerSession.cs:ApplyAdmittedSlot' = @{
        Parameters=@(@{ Type='byte[]'; Name='data' }, @{ Type='Peer'; Name='connection' })
        Guard='connection.associatedMeshes'
    }
}
function Confirm-HolderSites($refs) {
    $seen = @{}
    foreach ($ref in $refs) {
        $ancestors = @($ref.Token.Parent.Ancestors())
        $member = $ancestors | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] } | Select-Object -First 1
        $name = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { '<field>' } else { $member.Identifier.ValueText }
        $site = "$($ref.Path):$name"
        Need (($holderWhitelist.Keys -ccontains $site) -and
            $member.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $member.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $member.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -and
            (Compact $member.Parent.Parent.Name) -ceq 'EtgMultiplayer') "Unexpected cursor holder use: $site"
        $shape = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]) {
            $ancestors | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StatementSyntax] } | Select-Object -First 1
        } else { $member }
        Need ((Compact $shape) -ceq $holderWhitelist[$site] -and !$seen.ContainsKey($site)) "Unexpected or duplicate cursor holder expression: $site"
        if ($holderSessionSites.Keys -ccontains $site) {
            $entry = $holderSessionSites[$site]
            $signatureError = "Unexpected cursor holder signature: $site"
            Need ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
                $null -eq $member.TypeParameterList -and $member.ParameterList.Parameters.Count -eq $entry.Parameters.Count) $signatureError
            for ($p = 0; $p -lt $entry.Parameters.Count; $p++) {
                $actual = $member.ParameterList.Parameters[$p]
                $expected = $entry.Parameters[$p]
                Need ($actual.Type.ToString() -ceq $expected.Type -and $actual.Identifier.Text -ceq $expected.Name -and
                    !$actual.Modifiers.Count -and !$actual.AttributeLists.Count -and $null -eq $actual.Default) $signatureError
            }
            $guard = $shape.Parent
            Need ($guard -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
                $guard.Statement.Span.Equals($shape.Span) -and (Compact $guard.Condition) -ceq $entry.Guard) "Wrong non-wrapping mode guard: $site"
        }
        $seen.Add($site,$shape)
    }
    Need ($seen.Count -eq $holderWhitelist.Count) 'Missing cursor holder call site'
    $seen
}

$holderRefs = [Collections.Generic.List[object]]::new()
$typeTokens = $recoveryReads = $otherReads = 0
foreach ($file in $files) {
    $source = [IO.File]::ReadAllText($file.FullName)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $c5, $file.FullName)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    Need (!$errors.Count) ($errors -join [Environment]::NewLine)
    if ($source -cnotmatch 'nextPlayerMeshId|playerMeshIdCursor|PlayerMeshIdCursorCore|\\[uU]') { continue }
    $unit = $tree.GetRoot()
    $relative = [IO.Path]::GetRelativePath($src,$file.FullName).Replace('\','/')
    if ($relative -ceq $sessionRelative) { $sessionSource = $source }
    $isMesh = $file.FullName -eq $meshPath
    $isRecovery = $file.FullName -eq $recoveryPath
    if ($isMesh -or $isRecovery) {
        $plugin = One @($unit.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }) $file.Name
        if ($isMesh) {
            $core = One @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $ownerName }) $ownerName
            $refField = One @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains $holder }) $holder
            $view = One @($plugin.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] -and $_.Identifier.ValueText -ceq $raw }) 'read-only compatibility view'
            $capture = Find-Method $plugin 'CaptureLocalPlayerMeshInternal'
            $clear = Find-Method $plugin 'ClearPlayerMeshState'
        } else {
            $stage = Find-Method $plugin 'CaptureClientRecoveryCompletion'
            $require = Find-Method $plugin 'RequireClientRecoveryCompletion'
            $publish = Find-Method $plugin 'PublishClientRecoveryCompletion'
        }
    }
    foreach ($token in $unit.DescendantTokens()) {
        if ($token.ValueText -ceq $holder) {
            $holderRefs.Add(@{ Path=$relative; Token=$token })
            continue
        }
        if ($token.ValueText -ceq $ownerName) { $typeTokens++; continue }
        if ($token.ValueText -cne $raw) { continue }
        if ($isMesh -and ($core.Span.Contains($token.Span) -or $view.Identifier.Span.Equals($token.Span))) { continue }
        Need (!(RawWrite $token)) "External cursor write/ref/out/declaration in $($file.FullName): $($token.GetLocation().GetLineSpan())"
        if ($isRecovery) { $recoveryReads++ } else { $otherReads++ }
    }
    foreach ($trivia in $unit.DescendantTrivia()) {
        if ($trivia.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
        foreach ($token in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($trivia.ToString())) {
            Need ($token.ValueText -cnotin @($raw,$holder,$ownerName)) "Unreviewed conditional cursor use: $($file.FullName)"
        }
    }
}
Need ($null -ne $core -and $null -ne $publish) 'Product source not found'
Need ($core.Modifiers.ToString() -ceq 'private sealed' -and $core.Members.Count -eq 5) 'Unexpected cursor API'
$fields = @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] })
$field = One @($fields | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains $raw }) 'cursor storage'
$mode = One @($fields | Where-Object { $_.Declaration.Variables.Identifier.ValueText -ccontains 'NonWrapping' }) 'session mode'
Need ((Compact $mode) -ceq 'internalboolNonWrapping;') 'Unexpected non-wrapping mode contract'
Need ((Compact $field) -ceq 'privateuintnextPlayerMeshId;') 'Cursor must contain exactly one private, nonstatic uint'
$getter = One @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] }) 'cursor view'
Need ((Compact $getter) -ceq 'internaluintCurrentId{get{returnnextPlayerMeshId;}}') 'Cursor view is not read-only'
$allocMethod = Find-Method $core 'AllocateMeshId'
$resumeMethod = Find-Method $core 'PublishRecoveredId'
Need ($allocMethod.ReturnType.ToString() -ceq 'uint' -and !$allocMethod.ParameterList.Parameters.Count -and
    $resumeMethod.ReturnType.ToString() -ceq 'void' -and (Compact $resumeMethod.ParameterList) -ceq '(uintrecoveredId)') 'Mutable/aliasing cursor API'
Need ((Compact $refField) -ceq 'privatereadonlyPlayerMeshIdCursorCoreplayerMeshIdCursor=newPlayerMeshIdCursorCore();') 'Non-instance or replaceable cursor'
Need ((Compact $view) -ceq 'privateuintnextPlayerMeshId{get{returnplayerMeshIdCursor.CurrentId;}}') 'Recovery probe getter changed'
# One type declaration plus field type/construction, and precisely the six holder sites.
Need ($typeTokens -eq 3 -and $holderRefs.Count -eq 6) "Unexpected cursor caller/alias: type=$typeTokens holder=$($holderRefs.Count)"
$holderSites = Confirm-HolderSites $holderRefs
$removed = $holderSites["$($sessionRelative):ApplyAdmittedSlot"]
$alteredSession = $sessionSource.Remove($removed.SpanStart,$removed.Span.Length).Insert($removed.SpanStart,'{}')
$foreignRelative = 'Presentation/CursorNegative.cs'
$foreignSource = 'namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { void InjectedCursorUse() { playerMeshIdCursor.AllocateMeshId(); } } }'
function Check-HolderMutation([array]$sources, [string]$reason) {
    $alteredRefs = @($holderRefs | Where-Object { $_.Path -cnotin $sources.Path })
    foreach ($case in $sources) {
        $alteredTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($case.Source,$c5,$case.Path)
        Need (!@($alteredTree.GetDiagnostics() | Where-Object Severity -eq Error).Count) "Invalid holder negative source: $($case.Path)"
        foreach ($token in $alteredTree.GetRoot().DescendantTokens()) {
            if ($token.ValueText -ceq $holder) { $alteredRefs += @{ Path=$case.Path; Token=$token } }
        }
    }
    Need ($alteredRefs.Count -eq $holderRefs.Count) 'Holder negative must preserve the exact reference count'
    Rejects { Confirm-HolderSites $alteredRefs } $reason
}
Check-HolderMutation @(@{ Path=$sessionRelative; Source=$alteredSession }, @{ Path=$foreignRelative; Source=$foreignSource }) "Unexpected cursor holder use: $($foreignRelative):InjectedCursorUse"

$overloadBad = @(
    @{ Name='StampSessionOffer' }
    @{ Name='ApplyAdmittedSlot' }
    @{ Name='ApplyAdmittedSlot'; Boundary='Peercon nection' }
)
$boundaryCount = @($overloadBad | Where-Object { $_.Boundary }).Count
foreach ($case in $overloadBad) {
    # Keep path, method name, expression, original guard and holder count; change only which overload writes.
    $name = $case.Name
    $site = "$($sessionRelative):$name"
    $write = $holderSites[$site]
    $method = One @($write.Ancestors() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }) $name
    $parameters = $method.ParameterList.ToString()
    $setup = $declaration = ''
    if ($case.Boundary) {
        $peer = $method.ParameterList.Parameters[1]
        $position = $peer.SpanStart - $method.ParameterList.SpanStart
        $changedParameters = $parameters.Remove($position,$peer.Span.Length).Insert($position,$case.Boundary)
        $probe = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration("void Probe$changedParameters {}",0,$c5,$true)
        Need (!$probe.ContainsDiagnostics -and (Compact $probe.ParameterList) -ceq (Compact $method.ParameterList)) 'Parameter-boundary negative must fool the old concatenation'
        $setup = 'Peer connection = default(Peer); '
        $declaration = ' private sealed class Peercon {}'
    } else {
        $changedParameters = $parameters.Insert($parameters.Length - 1,', bool unused')
    }
    $overload = "$([char]10)private void $name$changedParameters { $setup" + $write.Parent.ToString() + " }$declaration"
    $moved = $sessionSource.Insert($method.Span.End,$overload).Remove($write.SpanStart,$write.Span.Length).Insert($write.SpanStart,'{}')
    Check-HolderMutation @(@{ Path=$sessionRelative; Source=$moved }) "Unexpected cursor holder signature: $site"
}
Need ((Compact $clear) -cnotmatch 'playerMeshIdCursor|nextPlayerMeshId|CaptureLocalPlayerMesh') 'Clearing mesh visuals must not reset or allocate IDs'
$bad = 'o.@nextPlayerMeshId = 3;', 'o.nextPlayerMeshId += 1;', '++(o.nextPlayerMeshId);', 'o.nextPlayerMeshId--;', 'F(ref o.nextPlayerMeshId);', 'F(out o.nextPlayerMeshId);'
foreach ($sample in $bad) {
    $node = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other { void M() { $sample } }", $c5).GetRoot()
    $tok = One @($node.DescendantTokens() | Where-Object ValueText -CEQ $raw) $sample
    Need (RawWrite $tok) "Missed negative control: $sample"
}

$projection = Allocation-Projection $capture
$alloc = $projection.Assign
$reserve = $projection.Reserve
$zero = $projection.Zero
$meshBad = 'meshId = 0;', '++(meshId);', 'Probe(ref (meshId));', 'Probe(out meshId);'
foreach ($sample in $meshBad) {
    # One insertion into the real method, after its successful zero check.
    $changed = $capture.ToFullString().Insert($zero.Span.End - $capture.FullSpan.Start,"$([char]10)$sample$([char]10)")
    $method = [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseMemberDeclaration($changed,0,$c5,$true)
    Need (!$method.ContainsDiagnostics) "Invalid meshId negative source: $sample"
    Rejects { Allocation-Projection $method } 'Reserved meshId overwritten or escaped before publication:'
}
$snapshot = Find-Assignment $stage 'mesh'
$plan = Find-Assignment $stage 'nextMesh'
Need ($snapshot.SpanStart -lt $plan.SpanStart -and (Compact $snapshot.Right) -ceq $raw) 'Wrong recovery snapshot'
$match = One @($require.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and $_.Kind().ToString() -ceq 'EqualsExpression' -and (Compact $_.Left) -ceq $raw }) 'mesh snapshot comparison'
# The mesh comparison must be a required conjunct of the actual top-level RequireRecovery gate.
$gate = $match
while ($gate.Parent.Kind().ToString() -cin @('LogicalAndExpression','ParenthesizedExpression')) { $gate = $gate.Parent }
$arg = $gate.Parent
Need ($arg -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $arg.Parent.Arguments[0].Span.Equals($arg.Span) -and
    (Compact $arg.Parent.Parent.Expression) -ceq 'RequireRecovery' -and $arg.Parent.Parent.Parent.Parent.Span.Equals($require.Body.Span)) 'Snapshot guard is detached or bypassable'
$body = @($publish.Body.Statements)
$steps = [string[]]@(foreach ($s in $body) { Compact $s })
$g = [array]::IndexOf($steps,'RequireClientRecoveryCompletion(completion);')
$h = [array]::IndexOf($steps,'playerShotLifecycleCounters.ResumeRecoveredId(completion.nextShot);')
$m = [array]::IndexOf($steps,'playerMeshIdCursor.PublishRecoveredId(completion.nextMesh);')
$v = [array]::IndexOf($steps,'localVitals.sequence=completion.after.sequence;')
Need ($g -eq 0 -and $h -gt $g -and $m -eq $h+1 -and $v -eq $m+1) 'Publication must validate, restore shot ID, publish mesh ID, then vitals'
for ($i=0; $i -lt $v; $i++) { Need (!$steps[$i].StartsWith('localVitals.',[StringComparison]::Ordinal)) 'Early vitals publication' }

$fixture = @'
using System;
using System.Collections.Generic;
public class MeshCursorW1309 {
    /*CORE*/
    /*FIELD*/
    /*VIEW*/
    sealed class Shot { public uint id; }
    sealed class Frame { public Shot shot = new Shot(); }
    sealed class Values { public uint sequence; }
    sealed class Completion { public uint mesh, nextMesh, nextShot; public Values after = new Values(); }
    sealed class Shots {
        public Action<uint> record;
        public void ResumeRecoveredId(uint value) { record(value); }
    }
    sealed class Vitals {
        public Action<uint> record;
        public uint sequence { set { record(value); } }
    }
    sealed class Rejected : Exception {}
    readonly Shots playerShotLifecycleCounters = new Shots();
    readonly Vitals localVitals = new Vitals();
    readonly List<string> order = new List<string>();
    uint shotSeen, meshAtShot, vitalsSeen, meshAtVitals;
    bool gateOpen = true;
    static int checks;
    MeshCursorW1309() {
        playerShotLifecycleCounters.record = delegate(uint v) { order.Add("shot"); shotSeen=v; meshAtShot=nextPlayerMeshId; };
        localVitals.record = delegate(uint v) { order.Add("vitals"); vitalsSeen=v; meshAtVitals=nextPlayerMeshId; };
    }
    uint Allocate() { Frame frame = new Frame(); /*RESERVE*/ if (/*ZERO*/) return 0; /*ALLOC*/; return frame.shot.id; }
    Completion Stage(byte[] packet) { return new Completion { /*SNAP*/, /*PLAN*/, nextShot=37, after = new Values { sequence=71 } }; }
    void RequireClientRecoveryCompletion(Completion completion) {
        order.Add("guard");
        if (!gateOpen || !(/*GUARD*/)) throw new Rejected();
    }
    void Publish(Completion completion) { /*PUBLISH*/ }
    static byte[] Bytes(uint mesh) {
        // Only the counter window is used by this projection; this is not a wire packet length assertion.
        byte[] p = new byte[112];
        Array.Copy(BitConverter.GetBytes(0x23456789u),0,p,100,4);
        Array.Copy(BitConverter.GetBytes(mesh),0,p,104,4);
        Array.Copy(BitConverter.GetBytes(0x3456789au),0,p,108,4);
        return p;
    }
    static void Test(bool ok,string label) { if (!ok) throw new Exception(label); checks++; }
    void Accept(uint remote,uint expected) {
        order.Clear(); shotSeen=vitalsSeen=0;
        uint old=nextPlayerMeshId;
        Completion c=Stage(Bytes(remote));
        Test(c.mesh==old && c.nextMesh==expected && nextPlayerMeshId==old,"staged unsigned maximum without publication");
        Publish(c);
        Test(String.Join(",",order.ToArray())=="guard,shot,vitals","validation and publication sequence");
        Test(shotSeen==37 && meshAtShot==old,"shot precedes cursor write");
        Test(vitalsSeen==71 && meshAtVitals==expected && nextPlayerMeshId==expected,"mesh is published before vitals");
    }
    void Reject(Completion c) {
        order.Clear(); shotSeen=vitalsSeen=0;
        uint old=nextPlayerMeshId;
        bool rejected=false; try { Publish(c); } catch (Rejected) { rejected=true; }
        Test(rejected && order.Count==1 && order[0]=="guard","failed original gate");
        Test(shotSeen==0 && vitalsSeen==0 && nextPlayerMeshId==old,"rejected completion wrote state");
    }
    public static int Run() {
        MeshCursorW1309 a=new MeshCursorW1309(), b=new MeshCursorW1309();
        Test(a.nextPlayerMeshId==0 && b.nextPlayerMeshId==0,"instance defaults");
        Test(a.Allocate()==1 && a.Allocate()==2 && b.nextPlayerMeshId==0,"preincrement and isolation");
        a.Accept(0x80000031u,0x80000031u);
        a.Accept(6u,0x80000031u);
        a.Accept(0x80000031u,0x80000031u);
        a.Accept(uint.MaxValue-1,uint.MaxValue-1);
        Test(a.Allocate()==uint.MaxValue && a.Allocate()==1 && a.Allocate()==2,"wrap skips zero exactly once");
        Completion stale=a.Stage(Bytes(99)); Test(a.Allocate()==3,"stage does not reserve an ID"); a.Reject(stale);
        a.gateOpen=false; a.Reject(a.Stage(Bytes(122)));
        Test(b.nextPlayerMeshId==0,"independent owner unaffected by recovery and wrap");
        b.Accept(0,0); Test(b.Allocate()==1 && a.nextPlayerMeshId==3,"zero is allowed at recovery, not allocation");
        b.playerMeshIdCursor.NonWrapping=true; b.Accept(uint.MaxValue,uint.MaxValue);
        Test(b.Allocate()==0 && b.nextPlayerMeshId==uint.MaxValue,"associated mode refuses exhaustion");
        b.playerMeshIdCursor.PublishRecoveredId(1);
        Test(b.nextPlayerMeshId==uint.MaxValue,"associated recovery cursor cannot regress");
        return checks;
    }
}
'@
$replacements = [ordered]@{
    '/*CORE*/'=$core.ToString(); '/*FIELD*/'=$refField.ToString(); '/*VIEW*/'=$view.ToString()
    '/*RESERVE*/'=$reserve.ToString(); '/*ZERO*/'=$zero.Condition.ToString()
    '/*ALLOC*/'=$alloc.ToString(); '/*SNAP*/'=$snapshot.ToString(); '/*PLAN*/'=$plan.ToString()
    '/*GUARD*/'=$match.ToString()
    '/*PUBLISH*/'=(($g,$h,$m,$v | ForEach-Object { $body[$_].ToString() }) -join [Environment]::NewLine)
}
foreach ($key in $replacements.Keys) { $fixture = $fixture.Replace($key, $replacements[$key]) }
$refs = [Microsoft.CodeAnalysis.MetadataReference[]]@([AppContext]::GetData('TRUSTED_PLATFORM_ASSEMBLIES').Split([IO.Path]::PathSeparator) | Sort-Object -Unique | ForEach-Object { [Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($_) })
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::DynamicallyLinkedLibrary).WithOverflowChecks($true)
$projected = [Microsoft.CodeAnalysis.SyntaxTree[]]@([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($fixture, $c5))
$comp = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('MeshW1309_' + [guid]::NewGuid().ToString('N'), $projected, $refs, $opts)
$stream = [IO.MemoryStream]::new()
try {
    $emit = $comp.Emit($stream)
    Need $emit.Success (($emit.Diagnostics | Where-Object Severity -EQ Error) -join [Environment]::NewLine)
    $type = [Reflection.Assembly]::Load($stream.ToArray()).GetType('MeshCursorW1309',$true)
    $n = $type::Run()
} finally { $stream.Dispose() }
"PASS T3-P2-W13-09 src=$($files.Count) pluginCursorFields=1->0 coreFields=2 sessionModeWrites=2 externalWrites=0 refOut=0 mutableEscapes=0 getter=1 recoveryReads=$recoveryReads otherReads=$otherReads negatives=$($bad.Count + $meshBad.Count + 1 + $overloadBad.Count) rawNegatives=$($bad.Count) meshIdNegatives=$($meshBad.Count) holderSwapNegative=1 holderOverloadNegatives=$($overloadBad.Count - $boundaryCount) holderParamBoundaryNegatives=$boundaryCount CSharp5=$n instances=2 clearKeepsId=PASS order=guard>shot>mesh>vitals"
