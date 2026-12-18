#requires -Version 7.3
# L2 supplies the pinned ac2ac214 input, source index and executable C#5 projection.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'test_track_l2_sites.ps1')
$ownerName = 'EtgMultiplayer.RatMazeInputCore'
$qcore = Get-TestMember -Index $index -Id "T:$ownerName"
$owner = Get-TestMember -Index $index -Id "F:$pluginName.ratMazeInputCore"
$legacy = 'ratMazeInputs','hostRatMazeInput','ratMazeDecision','ratMazeDriver','ratMazeNativeWarped'
if ($qcore.Path -ne (Join-Path $root "$($path)InputCore.cs") -or
    $qcore.Node.Parent -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax] -or
    ($qcore.Node.Modifiers.Text -join ' ') -cne 'internal sealed' -or
    @($qcore.Node.Parent.Parent.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
    }).Count -ne 0 -or
    ($owner.Node.Modifiers.Text -join ' ') -cne 'private readonly' -or
    $owner.Node.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new RatMazeInputCore()' -or
    @($fields | Where-Object { $_.Type.ToString() -ceq $ownerName }).Count -ne 1) { throw 'Q1 ownership' }
foreach ($n in $legacy) {
    $f = Get-TestMember -Index $index -Id "F:$ownerName.$n"
    if (($f.Node.Modifiers.Text -join ' ') -cnotmatch '^private( readonly)?$') { throw "Exposed $n" }
    if ($n -cnotin $l2Fields.Name) { throw "Baseline missing $n" }
}
foreach ($n in 'Driver','HasDecision','Decision','NativeWarped') {
    $g = Get-TestMember -Index $index -Id "P:$ownerName.$n"
    if (($g.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get' -or
        $g.Node.Type.ToString() -cnotin 'int','bool','RatMazeInput?') { throw "Writable/alias $n" }
}
foreach ($n in $qcore.Node.Members) {
    if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $n.ReturnType.ToString() -cnotin 'bool','void','RatMazeInput') { throw "Possible mutable return $n" }
}
foreach ($i in 0,1) {
    $oldCount = @($l2Fields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $q1Old[$i].Path }).Count
    $newCount = @($newFields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $q1Old[$i].Path }).Count
    if ($oldCount -ne @(2,5)[$i] -or $newCount -ne @(2,1)[$i]) { throw "Wrong delta $i" }
}
if (@($fields | Where-Object { $_.DeclaringSyntaxReferences[0].SyntaxTree.FilePath -eq $qcore.Path }).Count) { throw 'New direct field in Core file' }

# Reject even reads of private storage outside Core. Require all owner uses to be direct
# commands or read-only observations; no captured aliases, assignment, ref or out.
function Find-Q1Violations($idx) {
    foreach ($tree in $idx.Compilation.SyntaxTrees) {
        if ($tree.ToString() -cnotmatch 'ratMaze(Input|Decision|Driver|NativeWarped)|hostRatMazeInput|\\[uU]') { continue }
        foreach ($t in $tree.GetRoot().DescendantTokens()) {
            if ($t.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            if ($tree.FilePath -eq $qcore.Path -and $qcore.Node.Span.Contains($t.Span)) { continue }
            if ($t.ValueText -cin $legacy) { "stale:$($t.ValueText)"; continue }
            if ($t.ValueText -cne 'ratMazeInputCore') { continue }
            if ($tree.FilePath -eq $owner.Path -and $owner.Node.Span.Contains($t.Span)) { continue }
            $expr = $t.Parent
            if ($expr.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $expr.Parent.Name -eq $expr) { $expr = $expr.Parent }
            $call = $expr.Parent
            if ($call -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { 'owner-alias'; continue }
            if ($call.Name.ToString() -cin 'StoreHost','StoreRemote','TryReadRemote','BeginSelection','ReleaseDriver','SelectDriver',
                'SetDecisionFromSlot','ClearDecision','MarkNativeWarped','ClearNativeWarped','ClearInputs' -and
                $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax]) { continue }
            if ($call.Name.ToString() -cnotin 'Driver','NativeWarped','Decision','HasDecision') { 'unknown'; continue }
            while ($call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
                $call.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax]) { $call = $call.Parent }
            $op = $call.Parent
            if (($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $call) -or
                $op.Kind().ToString() -match '(In|De)crementExpression' -or
                ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out')) { 'write' }
        }
    }
}
$neg = New-TestInputIndex -VirtualSource @(@{Path='BadQ1.cs';Text=@'
class Bad {
    int ratMazeDriver { get { return 1; } }
    void Test() {
        this.ratMaze\u0049nputs.Clear(); hostRatMazeInput = null;
        ratMazeDecision = null; ratMazeNativeWarped = true;
        var alias = ratMazeInputCore; ratMazeInputCore = alias;
        (++ratMazeInputCore.Driver).ToString(); ratMazeInputCore.NativeWarped = false;
        F(ref ratMazeInputCore.Driver, out ratMazeInputCore.Decision);
        ratMazeInputCore.Decision.Value.Frame.X += 1;
    }
}
'@})
$badQ = @(Find-Q1Violations $neg)
if ($badQ.Count -ne 12) { throw "Negative controls: $badQ" }
$violations = @(Find-Q1Violations $index)
if ($violations.Count) { throw "External accesses: $violations" }

$exercise = @'
        public static int RunQ1() {
            var p = Instance = new EtgMultiplayerPlugin();
            p.IsClient = false;
            var c = p.ratMazeInputCore;
            var ctrl = new ResourcefulRatMazeSystemController();
            var player = GameManager.Instance.PrimaryPlayer;
            var room = player.CurrentRoom;
            RatMazeRooms.value = new List<RoomHandler> { room };
            Check(c.Driver == -1 && !c.HasDecision && !c.NativeWarped, "defaults");
            var f = new RatMazeInputFrame { Slot=2, Sequence=7, X=6, FootOffsetX=3 };
            var b = new RatMazeFrame { Sequence=7, Step=1, Active=true, Entered=true };
            c.StoreRemote(f, room, new Vector2(7,8), 10f);
            c.SelectDriver(2);
            Time.unscaledTime = 11.5f;
            Check(!p.SelectRatMazeInput(ctrl) && c.HasDecision && c.Driver==2, "missing baseline keeps out");
            b.Sequence=6; p.ratMazeBaseline.StoreFrame(b);
            Check(!p.SelectRatMazeInput(ctrl) && c.Decision.Value.Frame.X==6 && c.Driver==2,"sequence mismatch");
            b.Sequence=7; p.ratMazeBaseline.StoreFrame(b);
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==2,"inclusive");
            Time.unscaledTime = 11.501f;
            Check(!p.SelectRatMazeInput(ctrl) && c.HasDecision && c.Driver==2,"expired keeps entry");
            RatMazeOcclusionPostfix();
            Check(p.ratMazeTailState.ratMazeNativeOcclusion,"stale occlusion");
            var old=c.Decision.Value;
            f.X=9; c.StoreRemote(f,room,new Vector2(12,13),11f);
            Check(old.Frame.X==6 && RatMazeDecisionOrigin(new Vector2()).x==9 &&
                RatMazeDecisionCenter(player).x==12 && RatMazeDecisionRoom(player)==room,"live, snapshot");
            player.warpFails=true;
            try { RatMazeNativeWarp(player,new Vector2(),false,true); throw new Exception("warp"); }
            catch (InvalidOperationException) {}
            Check(!c.NativeWarped,"failed warp");
            player.warpFails=false;
            RatMazeNativeWarp(player,new Vector2(1,4),false,true);
            Check(c.NativeWarped && player.landing.x==4,"native warp");
            RatMazeUpdatePostfix(ctrl,true,1,0,0,true,true);
            Check(c.NativeWarped && !c.HasDecision && c.Driver==2 && p.broadcasts==0,"same progress");
            p.scene=false;
            Check(!p.SelectRatMazeInput(ctrl) && !c.NativeWarped && !c.HasDecision && c.Driver==2,"scene");
            p.scene=true;
            Check(p.SelectRatMazeInput(ctrl),"reselect");
            c.MarkNativeWarped();
            RatMazeUpdatePostfix(ctrl,true,2,0,0,true,true);
            Check(p.moves==0 && p.publishedWithDecision && !c.HasDecision && c.Driver==2,"warp suppresses move");
            f.Sequence=8; c.StoreRemote(f,room,new Vector2(),11f);
            Check(p.SelectRatMazeInput(ctrl) && !c.NativeWarped,"reset warped");
            RatMazeUpdatePostfix(ctrl,true,3,0,0,false,true);
            Check(p.moves==1 && p.broadcasts==2 && p.publishedWithDecision && !c.HasDecision && c.Driver==-1,"release after publish");
            f.Sequence=9; c.StoreRemote(f,room,new Vector2(),11f);
            f.Slot=1; c.StoreRemote(f,room,new Vector2(),11f);
            player.CurrentRoom=new RoomHandler();
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==1,"ordered first-room scan");
            p.disconnected=1;
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==2,"disconnect");
            p.downSlot=2;
            Check(!p.SelectRatMazeInput(ctrl) && c.Driver==-1 && !c.HasDecision,"down");
            RatMazeEntered.value=true;
            Check(p.SelectRatMazeInput(ctrl) && c.Driver==0,"entered host");
            c.StoreHost(room,new Vector2(7,9),f);
            Check(c.Decision.Value.Center.x==7 && !RemoteRatMazeDecision.HasValue,"host live");
            player.IsGhost=true;
            Check(!p.SelectRatMazeInput(ctrl) && c.Driver==0 && !c.HasDecision,"ghost incumbent");
            c.SelectDriver(2); c.MarkNativeWarped();
            p.ResetRatMazeRecoveryBaseline();
            Check(c.Driver==2 && c.NativeWarped && c.HasDecision && !p.ratMazeBaseline.StoredFrame.HasValue,"recovery");
            RatMazeInput? read;
            Check(c.TryReadRemote(2,b,11f,out read)==false && read.HasValue,"retained table");
            p.ClearRatMaze(); p.ClearRatMaze();
            Check(!c.TryReadRemote(2,b,11f,out read) && !read.HasValue && c.Driver==-1 &&
                !c.HasDecision && !c.NativeWarped && !p.ratMazeTailState.ratMazeNativeOcclusion,"full clear");
            c.SelectDriver(0);
            Check(c.Decision.Value.Center.x==7,"scratch survives");
            return checks;
        }
'@
$code = $code.Replace('public static int Run() {', $exercise + [char]10 + 'public static int Run() {')
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0649'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunQ1()
"PASS Q1: sources=$($index.Sources.Count) fields=7->3 net=-4 externalWrites=0 controls=$($badQ.Count) runtimeChecks=$count C#5"
