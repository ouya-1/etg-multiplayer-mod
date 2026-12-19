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
$raw = 'nextPlayerMeshId'
$holder = 'playerMeshIdCursor'
$ownerName = 'PlayerMeshIdCursorCore'

function Need([bool]$ok, [string]$why) { if (!$ok) { throw $why } }
function One([array]$values, [string]$label) {
    Need ($values.Count -eq 1) "Expected exactly one $label, found $($values.Count)"
    $values[0]
}
function Compact($node) { -join $(foreach ($token in $node.DescendantTokens()) { $token.Text }) }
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
$holderTokens = $typeTokens = $recoveryReads = $otherReads = 0
foreach ($file in $files) {
    $source = [IO.File]::ReadAllText($file.FullName)
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source, $c5, $file.FullName)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    Need (!$errors.Count) ($errors -join [Environment]::NewLine)
    if ($source -cnotmatch 'nextPlayerMeshId|playerMeshIdCursor|PlayerMeshIdCursorCore|\\[uU]') { continue }
    $unit = $tree.GetRoot()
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
        if ($token.ValueText -ceq $holder) { $holderTokens++; continue }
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
Need ($core.Modifiers.ToString() -ceq 'private sealed' -and $core.Members.Count -eq 4) 'Unexpected cursor API'
$field = One @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] }) 'cursor storage'
Need ((Compact $field) -ceq 'privateuintnextPlayerMeshId;') 'Cursor must contain exactly one private, nonstatic uint'
$getter = One @($core.Members | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax] }) 'cursor view'
Need ((Compact $getter) -ceq 'internaluintCurrentId{get{returnnextPlayerMeshId;}}') 'Cursor view is not read-only'
$allocMethod = Find-Method $core 'AllocateMeshId'
$resumeMethod = Find-Method $core 'PublishRecoveredId'
Need ($allocMethod.ReturnType.ToString() -ceq 'uint' -and !$allocMethod.ParameterList.Parameters.Count -and
    $resumeMethod.ReturnType.ToString() -ceq 'void' -and (Compact $resumeMethod.ParameterList) -ceq '(uintrecoveredId)') 'Mutable/aliasing cursor API'
Need ((Compact $refField) -ceq 'privatereadonlyPlayerMeshIdCursorCoreplayerMeshIdCursor=newPlayerMeshIdCursorCore();') 'Non-instance or replaceable cursor'
Need ((Compact $view) -ceq 'privateuintnextPlayerMeshId{get{returnplayerMeshIdCursor.CurrentId;}}') 'Recovery probe getter changed'
# One type declaration plus field type/construction. One holder declaration, one view, two command calls.
Need ($typeTokens -eq 3 -and $holderTokens -eq 4) "Unexpected cursor caller/alias: type=$typeTokens holder=$holderTokens"
Need ((Compact $clear) -cnotmatch 'playerMeshIdCursor|nextPlayerMeshId|CaptureLocalPlayerMesh') 'Clearing mesh visuals must not reset or allocate IDs'
$bad = 'o.@nextPlayerMeshId = 3;', 'o.nextPlayerMeshId += 1;', '++(o.nextPlayerMeshId);', 'o.nextPlayerMeshId--;', 'F(ref o.nextPlayerMeshId);', 'F(out o.nextPlayerMeshId);'
foreach ($sample in $bad) {
    $node = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Other { void M() { $sample } }", $c5).GetRoot()
    $tok = One @($node.DescendantTokens() | Where-Object ValueText -CEQ $raw) $sample
    Need (RawWrite $tok) "Missed negative control: $sample"
}

$alloc = Find-Assignment $capture 'frame.shot.id'
Need ((Compact $alloc) -ceq 'frame.shot.id=playerMeshIdCursor.AllocateMeshId()') 'Capture no longer allocates via the cursor'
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
    uint Allocate() { Frame frame = new Frame(); /*ALLOC*/; return frame.shot.id; }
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
        return checks;
    }
}
'@
$replacements = [ordered]@{
    '/*CORE*/'=$core.ToString(); '/*FIELD*/'=$refField.ToString(); '/*VIEW*/'=$view.ToString()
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
"PASS T3-P2-W13-09 src=$($files.Count) pluginCursorFields=1->0 coreFields=1 externalWrites=0 refOut=0 mutableEscapes=0 getter=1 recoveryReads=$recoveryReads otherReads=$otherReads negatives=$($bad.Count) CSharp5=$n instances=2 clearKeepsId=PASS order=guard>shot>mesh>vitals"
