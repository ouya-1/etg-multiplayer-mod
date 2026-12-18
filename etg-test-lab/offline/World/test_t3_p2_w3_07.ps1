# Offline projection only. PowerShell 7 Roslyn; no game or disk compiler output.
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$statePath = (Resolve-Path "$src/World/EtgMultiplayerEnvironmentState.cs").Path
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$names = 'environmentColumnRegressions','environmentReplaysThisFrame','environmentSendsPaced',
    'pendingHostEnvironmentCount','pendingHostEnvironmentCursor','playerTableFlipSource',
    'replayingChestFuse','replayingEnvironment','replayingTableFlip','replayingTrap','terminalAudience'
$pattern = '\b(' + ($names -join '|') + '|replayQueue)\b|\\[uU]'
$fields = @{}
$facade = @{}
$methods = @{}
function Audit($code,$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$options)
    if ($code -cnotmatch $pattern) { return }
    if (@($tree.GetDiagnostics() | Where-Object Severity -eq Error).Count) { throw "Syntax: $path $($tree.GetDiagnostics())" }
    foreach ($n in $tree.GetRoot().DescendantNodes()) {
        if ($n -is [FieldDeclarationSyntax]) {
            foreach ($v in $n.Declaration.Variables) {
                $name = $v.Identifier.ValueText
                if ($name -ceq 'EnvironmentReplaysPerFrame') { $methods[$name] = $n.ToString() }
                if ($name -ceq 'replayQueue' -and $path -eq $statePath) {
                    if ($n.Modifiers.ToString() -cne 'internal readonly') { throw 'Owner reference' }
                    $facade[$name] = $n.ToString()
                }
                if ($name -cnotin $names) { continue }
                if ($path -ne $statePath -or $n.Parent.Identifier.ValueText -cne 'EnvironmentReplayQueueCore' -or
                    $n.Modifiers.ToString() -cne 'private' -or $fields.ContainsKey($name)) { throw "Bad field $v" }
                $fields[$name] = 1
            }
        }
        if ($n -is [PropertyDeclarationSyntax] -and $n.Identifier.ValueText -cin $names) {
            if ($path -ne $statePath -or $n.Parent.Identifier.ValueText -cne 'EtgMultiplayerEnvironmentState' -or
                $n.AccessorList.Accessors.Count -ne 1 -or $n.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') {
                throw "Bad facade $n"
            }
            $facade[$n.Identifier.ValueText] = $n.ToString()
        }
        if ($n -is [MethodDeclarationSyntax] -and $n.Identifier.ValueText -cin
            'ResetEnvironmentScanBudget','EnvironmentReplayAllowed','TablePlayerFlipPrefix','TablePlayerFlipFinalizer') {
            $methods[$n.Identifier.ValueText] = $n.ToString()
        }
        if ($n -is [AssignmentExpressionSyntax]) { $lhs = $n.Left }
        elseif ($n -is [ArgumentSyntax] -and $n.RefKindKeyword.ValueText -in 'ref','out') { $lhs = $n.Expression }
        elseif (($n -is [PrefixUnaryExpressionSyntax] -or $n -is [PostfixUnaryExpressionSyntax]) -and
                $n.OperatorToken.ValueText -in '++','--') { $lhs = $n.Operand }
        else { continue }
        while ($lhs -is [ParenthesizedExpressionSyntax] -or $lhs -is [ElementAccessExpressionSyntax]) { $lhs = $lhs.Expression }
        if ($lhs -is [MemberAccessExpressionSyntax]) { $lhs = $lhs.Name }
        if ($lhs -isnot [IdentifierNameSyntax] -or $lhs.Identifier.ValueText -cnotin $names) { continue }
        $scope = $n.Parent
        while ($scope -and $scope -isnot [TypeDeclarationSyntax]) { $scope = $scope.Parent }
        if ($path -ne $statePath -or $scope.Identifier.ValueText -cne 'EnvironmentReplayQueueCore' -or $n -is [ArgumentSyntax]) {
            throw "Forbidden write: $n in $path"
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Force -Filter '*.cs')
foreach ($file in $files) { Audit ([IO.File]::ReadAllText($file.FullName)) $file.FullName }
if ($fields.Count -ne 11 -or $facade.Count -ne 12 -or $methods.Count -ne 5) { throw 'Missing owner, facade or projected members' }
$negative = 0
foreach ($bad in 's.replayingTrap = true;', '++s.terminalAudience;', 'pendingHostEnvironmentCursor--;',
                 's.pendingHostEnvironmentCount += 5;', 'F(ref s.environmentReplaysThisFrame);','F(out playerTableFlipSource);') {
    try { Audit "class Other { void M(){ $bad } }" 'negative' }
    catch { if ($_.Exception.Message -notlike 'Forbidden write*') { throw }; $negative++; continue }
    throw "Missed: $bad"
}
$ast = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($statePath),$options)
$core = $ast.GetRoot().Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EnvironmentReplayQueueCore' }
# The core exposes scalar/cover observations only. No collection, object or by-ref returns.
foreach ($m in $core.Members) {
    if ($m -is [FieldDeclarationSyntax] -and $m.Modifiers.ToString() -ceq 'private') { continue }
    if ($m -is [PropertyDeclarationSyntax] -and $m.Type.ToString() -cin 'bool','int','uint','long','FlippableCover' -and
        $m.AccessorList.Accessors.Count -eq 1 -and $m.AccessorList.Accessors[0].Keyword.ValueText -ceq 'get') { continue }
    if ($m -is [MethodDeclarationSyntax] -and $m.ReturnType.ToString() -ceq 'void' -and
        $m.ParameterList.ToString() -cnotmatch '\b(ref|out)\b') { continue }
    throw "Unexpected core member: $m"
}
$clear = $core.Members | Where-Object { $_.Identifier.ValueText -ceq 'ClearHostQueue' }
if (($clear.Body.ToString() -replace '\s','') -cne '{pendingHostEnvironmentCount=0;pendingHostEnvironmentCursor=0;}') { throw 'Host reset order' }
$envCode = [IO.File]::ReadAllText("$src/World/EtgMultiplayerEnvironment.cs")
if ($envCode -cnotmatch '(?s)pendingHostEnvironmentRequests\.Clear\(\);\s+environmentState\.replayQueue\.ClearHostQueue\(\);.*?ClearTerminalAudience\(\);.*?ClearFloorReplay\(\);') { throw 'Floor reset order' }

$fixture = @'
using System;
public class FlippableCover {}
public class SpeculativeRigidbody { public object gameActor; }
public class PlayerController {}
// CORE
internal sealed class EtgMultiplayerEnvironmentState {
    public int environmentScansThisFrame;
    // FACADE
}
public class EtgMultiplayerPlugin {
    readonly EtgMultiplayerEnvironmentState environmentState = new EtgMultiplayerEnvironmentState();
    static EtgMultiplayerPlugin Instance;
    bool sessionStarted, ready, held;
    bool EnvironmentSceneReady() { return ready; }
    bool ClientRecoveryEnvironmentHeld() { return held; }
    // METHODS
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); checks++; }
    static void Defaults(EtgMultiplayerEnvironmentState s) {
        Check(s.pendingHostEnvironmentCount == 0 && s.pendingHostEnvironmentCursor == 0, "queue");
        Check(s.environmentReplaysThisFrame == 0 && s.terminalAudience == 0, "budget and audience");
        Check(!s.replayingTableFlip && !s.replayingEnvironment && !s.replayingChestFuse && !s.replayingTrap, "flags");
        Check(s.playerTableFlipSource == null && s.environmentSendsPaced == 0 && s.environmentColumnRegressions == 0, "source and counters");
    }
    public static int Run() {
        var p = Instance = new EtgMultiplayerPlugin();
        var s = p.environmentState;
        var b = new EtgMultiplayerPlugin().environmentState;
        var q = s.replayQueue;
        Defaults(s);
        Check(q != b.replayQueue, "two owners");
        q.HostRequestQueued(); q.HostRequestQueued(); q.HostRequestQueued();
        q.HostRequestDequeued(2);
        Check(s.pendingHostEnvironmentCount == 2 && s.pendingHostEnvironmentCursor == 1, "dequeue");
        q.HostRequestDequeued(2);
        Check(s.pendingHostEnvironmentCount == 1 && s.pendingHostEnvironmentCursor == 0, "wrap");
        q.SkipHostQueue();
        Check(s.pendingHostEnvironmentCursor == 1 && s.pendingHostEnvironmentCount == 1, "crest skip");
        q.HostRequestQueued(); q.DiscardHostRequests(1);
        Check(s.pendingHostEnvironmentCount == 1 && s.pendingHostEnvironmentCursor == 1, "partial discard");
        q.DiscardHostRequests(3);
        Check(s.pendingHostEnvironmentCount == 0 && s.pendingHostEnvironmentCursor == 1, "clamp before removal");
        q.WrapHostCursor(0);
        Check(s.pendingHostEnvironmentCursor == 0, "empty queue");
        q.HostRequestQueued(); q.SkipHostQueue();
        q.BeginEnvironmentTick(); p.ResetEnvironmentScanBudget();
        Check(s.environmentReplaysThisFrame == 0 && !p.EnvironmentReplayAllowed(), "receive frame");
        q.BeginEnvironmentTick();
        Check(!p.EnvironmentReplayAllowed() && s.environmentReplaysThisFrame == 1, "scene not ready");
        p.ready = p.held = true;
        Check(!p.EnvironmentReplayAllowed() && s.environmentReplaysThisFrame == 1, "held");
        p.held = false;
        Check(p.EnvironmentReplayAllowed() && !p.EnvironmentReplayAllowed() && s.environmentReplaysThisFrame == 0, "one replay");
        q.BeginEnvironmentTick();
        var table = new FlippableCover();
        var body = new SpeculativeRigidbody { gameActor = new PlayerController() };
        FlippableCover outer, inner;
        TablePlayerFlipPrefix(table,body,out outer);
        Check(outer == null && s.playerTableFlipSource == null, "inactive");
        p.sessionStarted = true;
        TablePlayerFlipPrefix(table,body,out outer);
        TablePlayerFlipPrefix(table,new SpeculativeRigidbody(),out inner);
        Check(inner == table && s.playerTableFlipSource == null, "nested non-player");
        TablePlayerFlipFinalizer(inner);
        Check(s.playerTableFlipSource == table, "source restore");
        TablePlayerFlipFinalizer(outer);
        Check(s.playerTableFlipSource == null, "source clear");
        TablePlayerFlipPrefix(table,body,out outer);
        q.BeginTrapReplay(); q.BeginTableReplay(); q.BeginEnvironmentReplay(); q.BeginChestFuseReplay();
        bool trap = s.replayingTrap, flip = s.replayingTableFlip, env = s.replayingEnvironment;
        Check(trap && flip && env && s.replayingChestFuse, "enter");
        try { q.EndTrapReplay(); q.EndTableReplay(); q.EndEnvironmentReplay(); q.EndChestFuseReplay(); }
        finally {
            Check(!s.replayingTrap && !s.replayingTableFlip && !s.replayingEnvironment && !s.replayingChestFuse, "direct clear");
            q.EndTrapReplay(trap); q.EndTableReplay(flip); q.EndEnvironmentReplay(env);
        }
        Check(s.replayingTrap && s.replayingTableFlip && s.replayingEnvironment, "restore previous");
        q.BeginChestFuseReplay(); q.TerminalPeerChanged(); q.RecordPacedSend(); q.RecordColumnRegression();
        Check(s.terminalAudience == 1 && s.environmentSendsPaced == 1 && s.environmentColumnRegressions == 1, "counters");
        Defaults(b);
        q.ClearHostQueue();
        Check(s.pendingHostEnvironmentCount == 0 && s.pendingHostEnvironmentCursor == 0 && s.environmentReplaysThisFrame == 1, "clear retains budget");
        q.ClearColumnRegressions(); q.ClearTerminalAudience(); q.ClearFloorReplay();
        Check(!s.replayingTableFlip && !s.replayingEnvironment && !s.replayingChestFuse && s.playerTableFlipSource == null, "floor clear");
        Check(s.replayingTrap && s.environmentReplaysThisFrame == 1 && s.environmentSendsPaced == 1, "floor does not clear trap, budget, pacing");
        Check(s.environmentColumnRegressions == 0 && s.terminalAudience == 0, "counter reset");
        return checks;
    }
}
'@
$code = $fixture.Replace('// CORE',$core.ToString()).Replace('// FACADE',($facade.Values -join [Environment]::NewLine)).Replace('// METHODS',($methods.Values -join [Environment]::NewLine))
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count = [EtgMultiplayerPlugin]::Run()
Write-Output "PASS T3-P2-W3-07 src=$($files.Count) fields=11 getters=11 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$negative/6 CSharp5 checks=$count"
