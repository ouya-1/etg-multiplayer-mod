#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
$ErrorActionPreference = 'Stop'
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.dll"
Add-Type -Path "$PSHOME/Microsoft.CodeAnalysis.CSharp.dll"
$opt = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$src = (Resolve-Path "$PSScriptRoot/../../../src").Path
$run = 'Session/EtgMultiplayerDifficultyRun.cs'
$bridge = 'Session/EtgMultiplayerModSessionFloorBridge.cs'
$ownerPath = 'Session/EtgMultiplayerDifficultyScaling.cs'
$checkpointPath = 'Session/EtgMultiplayerHostCheckpointState.cs'
$names = 'activeFloorDifficultyRules','lockedRunDifficultyRules'
$readers = @{}
$readerRole = @{}
function Scan([string]$code,[string]$path) {
    $tree = [CSharpSyntaxTree]::ParseText($code,$opt,$path)
    if ($code -cnotmatch 'activeFloorDifficultyRules|lockedRunDifficultyRules|RunFloorDifficultySelectionCore|\\[uU]') { return }
    $root = $tree.GetRoot()
    $core = $null
    if ($path -ceq $run) {
        $core = @($root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'RunFloorDifficultySelectionCore' })
        if ($core.Count -ne 1) { throw 'expected one core' }
        $core = $core[0]
        $script:coreNode = $core
        $script:selection = @($root.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'RunFloorDifficultySelection' })
        if ($selection.Count -ne 1) { throw 'expected one selection service' }
    }
    if ($path -ceq $ownerPath) {
        $matches = @($root.DescendantNodes() | Where-Object { $_ -is [ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Members.Identifier.ValueText -ccontains 'activeFloorDifficultyRules' })
        if ($matches.Count -ne 1) { throw 'expected one difficulty adapter' }
        $script:plugin = $matches[0]
    }
    if ($path -ceq $bridge) { $script:start = $root.Members[0].Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'StartSession' } }
    foreach ($tr in $root.DescendantTrivia()) {
        if ($tr.RawKind -eq [int][SyntaxKind]::DisabledTextTrivia -and $tr.ToString() -cmatch 'activeFloorDifficultyRules|lockedRunDifficultyRules|\\[uU]') { throw "unexamined disabled reference: $path" }
    }
    foreach ($t in $root.DescendantTokens()) {
        if ($t.ValueText -cnotin $names) { continue }
        $n = $t.Parent
        $inside = $core -and $core.Span.Contains($t.Span)
        if ($inside -and $n -isnot [IdentifierNameSyntax]) { continue }
        if ($n -is [PropertyDeclarationSyntax] -and $path -ceq $ownerPath -and $n.Parent -is [ClassDeclarationSyntax] -and $n.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin') {
            $want = if ($t.ValueText -ceq $names[0]) { 'runFloorDifficulty.ActiveFloor' } else { 'runFloorDifficulty.LockedRun' }
            $acc = $n.AccessorList.Accessors
            if ($n.Type.ToString() -cne 'RunDifficultyRules' -or $acc.Count -ne 1 -or $acc[0].Keyword.ValueText -cne 'get' -or $acc[0].Body.Statements.Count -ne 1 -or $acc[0].Body.Statements[0] -isnot [ReturnStatementSyntax] -or $acc[0].Body.Statements[0].Expression.ToString() -cne $want) { throw "non-snapshot facade $n" }
            continue
        }
        if ($n -isnot [IdentifierNameSyntax]) { throw "external field/declaration: $path $n" }
        foreach ($p in $n.Ancestors()) {
            if ((!$inside -and $p -is [AssignmentExpressionSyntax] -and $p.Left.Span.Contains($t.Span)) -or
                ($p -is [ArgumentSyntax] -and $p.RefKindKeyword.ValueText -cin 'ref','out','in') -or
                ($p -is [PrefixUnaryExpressionSyntax] -and ($p.OperatorToken.Text -ceq '&' -or (!$inside -and $p.OperatorToken.Text -cin '++','--'))) -or
                (!$inside -and $p -is [PostfixUnaryExpressionSyntax] -and $p.OperatorToken.Text -cin '++','--') -or $p -is [RefExpressionSyntax]) { throw "external write/ref: $path $p" }
            if ($p -is [StatementSyntax] -or $p -is [MemberDeclarationSyntax]) { break }
        }
        if ($path -cnotin @($run,$bridge)) {
            $readers[$path] = 1 + $readers[$path]
            $method = $n.Ancestors() | Where-Object { $_ -is [MethodDeclarationSyntax] } | Select-Object -First 1
            $readerRole["$($method.Identifier):$($t.ValueText)"] = $true
        }
    }
}
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File -Recurse)
foreach ($f in $files) { Scan ([IO.File]::ReadAllText($f.FullName)) ([IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')) }
foreach ($role in 'TickNetworkChallengeRooms:activeFloorDifficultyRules','RoomChallengeManagerStartPrefix:lockedRunDifficultyRules','HandleRoomChallengePacket:activeFloorDifficultyRules','ChallengeClientTurboPostfix:activeFloorDifficultyRules','TickGunslingerRelay:lockedRunDifficultyRules','ApplyCheckpointNativeContext:lockedRunDifficultyRules') {
    if (!$readerRole.ContainsKey($role)) { throw "snapshot reader no longer reads expected selection: $role" }
}
$bad = 'activeFloorDifficultyRules = r;', 'this.lockedRunDifficultyRules.Flags++;', 'Sink(ref x.activeFloorDifficultyRules);', 'Sink(out lockedRunDifficultyRules);', 'x.\u0061ctiveFloorDifficultyRules.Flags |= 1;'
foreach ($sample in $bad) {
    try { Scan "class Negative { void Check() { $sample } }" 'negative.cs' }
    catch { if ($_.Exception.Message -like 'external write/ref:*') { continue }; throw }
    throw "negative control missed: $sample"
}
function Member($type,$name) {
    $found = @($type.Members | Where-Object { $_.Identifier.ValueText -ceq $name })
    if ($found.Count -ne 1) { throw "expected one $name" }
    $found[0]
}
# The order of two pure struct assignments has no observable intermediate callback.
# Pin statement order structurally; the C# execution below checks actual complete values and caller effects.
function BodyIs($method,[string]$statements) {
    $expected = [SyntaxFactory]::ParseStatement("{ $statements }")
    $actual = ($method.Body.DescendantTokens() | ForEach-Object Text) -join ' '
    $want = ($expected.DescendantTokens() | ForEach-Object Text) -join ' '
    if ($actual -cne $want) { throw "write or read order changed: $($method.Identifier): $actual != $want" }
}
# W13 moved the old pending/key/flag members onto this same core. Pin their exact
# declarations; below, apply the original two-snapshot contract to its original members.
$expectedExtra = @(
 'private uint lockedFloorDiffEpoch, lockedFloorDiffGen;',
 'internal RunDifficultyRules PendingFloor { get { return pendingFloorDifficultyRules; } }',
 'internal bool HasLockedFloor { get; private set; }','internal bool HasPendingFloor { get; private set; }',
 'internal uint PendingEpoch { get; private set; }','internal uint PendingGeneration { get; private set; }',
 'internal bool LegacyContinuationMigrated { get; private set; }'
)
$extraMethods = @{'IsLockedFloor'='bool IsLockedFloor(uint epoch, uint generation)'; 'BeginCandidate'='RunDifficultyRules BeginCandidate()'; 'FreezeCandidate'='RunDifficultyRules FreezeCandidate(uint epoch, uint generation, int playerCount)'}
foreach ($sig in $expectedExtra) { if (@($coreNode.Members | Where-Object { $_.ToString() -ceq $sig }).Count -ne 1) { throw "moved storage changed: $sig" } }
$fields = @(foreach ($m in $coreNode.Members) {
    if ($m.ToString() -cin $expectedExtra) { continue }
    if ($m -is [MethodDeclarationSyntax] -and $extraMethods.ContainsKey($m.Identifier.ValueText)) {
        if ($m.Modifiers.ToString() -cne 'internal' -or ("$($m.ReturnType) $($m.Identifier)$($m.ParameterList)" -cne $extraMethods[$m.Identifier.ValueText])) { throw "state escape: $m" }
        continue
    }
    if ($m -is [FieldDeclarationSyntax]) {
        if ($m.Modifiers.ToString() -cne 'private' -or $m.Declaration.Type.ToString() -cne 'RunDifficultyRules') { throw "not private instance storage: $m" }
        if ($m.Declaration.Variables.ToString() -cne 'lockedRunDifficultyRules, activeFloorDifficultyRules, pendingFloorDifficultyRules') { throw 'wrong snapshot/pending storage' }
        $m.Declaration.Variables | Where-Object { $_.Identifier.ValueText -cne 'pendingFloorDifficultyRules' } | ForEach-Object { $_.Identifier.ValueText }
    } elseif ($m -is [PropertyDeclarationSyntax]) {
        if ($m.Type.ToString() -cne 'RunDifficultyRules' -or $m.AccessorList.Accessors.Count -ne 1 -or $m.AccessorList.Accessors[0].Keyword.ValueText -cne 'get') { throw "mutable snapshot: $m" }
    } elseif ($m -is [MethodDeclarationSyntax]) {
        if ($m.ReturnType.ToString() -cne 'void' -or $m.ParameterList.ToString() -match '\b(ref|out)\b') { throw "state escape: $m" }
    } else { throw "unexpected core member: $m" }
})
if ($fields.Count -ne 2 -or (Compare-Object $names $fields -CaseSensitive)) { throw 'wrong fields' }
foreach ($n in $names) { [void](Member $plugin $n) }
BodyIs (Member $coreNode 'LockOnRunStart') 'ClearPendingFloor(); lockedRunDifficultyRules = rules; lockedRunDifficultyRules.ActiveFloorPlayerCount = (byte)System.Math.Max(1, System.Math.Min(4, startingMemberCount)); activeFloorDifficultyRules = lockedRunDifficultyRules; HasLockedFloor = false; LegacyContinuationMigrated = false;'
BodyIs (Member $coreNode 'ApplyAuthoritativeFloor') 'if (firstFloor) lockedRunDifficultyRules = rules; activeFloorDifficultyRules = rules;'
BodyIs (Member $coreNode 'RestoreRun') 'lockedRunDifficultyRules = activeFloorDifficultyRules = rules;'
BodyIs (Member $coreNode 'Reset') 'ClearPendingFloor(); RestoreRun(default(RunDifficultyRules)); lockedFloorDiffEpoch = lockedFloorDiffGen = 0; HasLockedFloor = LegacyContinuationMigrated = false;'
BodyIs (Member $plugin 'GetLockedRunDifficultyRules') 'return lockedRunDifficultyRules;'
BodyIs (Member $plugin 'GetActiveFloorDifficultyRules') 'return activeFloorDifficultyRules;'
BodyIs (Member $plugin 'ResetRunDifficultyState') 'checkpointCodecAndState.ResetRun();'
$checkpointTree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$src/$checkpointPath"),$opt)
$checkpoint = Member $checkpointTree.GetRoot().Members[0] 'HostCheckpointCodecAndState'
BodyIs (Member $checkpoint 'ResetRun') 'runFloorDifficulty.Reset();'
$checkpointMembers = @('RunFloorDifficulty','LockRun','ClearPendingFloor','RestoreContinuation','ResetRun','TrySelectFloor','FreezeFloor','ApplyAuthoritativeFloor')
$checkpointCell = @($checkpoint.Members | Where-Object { $_ -is [FieldDeclarationSyntax] -and $_.Declaration.Variables.Identifier.ValueText -ccontains 'runFloorDifficulty' })
if ($checkpointCell.Count -ne 1 -or $checkpointCell[0].ToString() -cne 'private readonly RunFloorDifficultySelectionCore runFloorDifficulty = new RunFloorDifficultySelectionCore();') { throw 'checkpoint difficulty owner lifetime' }

# Project the real StartSession slice including both branches, without running the game.
$statements = @($start.Body.Statements | ForEach-Object { $_.ToString() })
$lo = [Array]::IndexOf($statements,'RunDifficultyRules startingRules = lockedRunDifficultyRules;')
$hi = [Array]::IndexOf($statements,'LockOrGetFloorDifficulty(sessionEpoch, 1u);')
if ($lo -lt 0 -or $hi -le $lo) { throw 'StartSession projection anchors missing' }
$fragment = $statements[$lo..$hi] -join [Environment]::NewLine
$countTree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText("$src/Session/EtgMultiplayerLobbyRules.cs"),$opt)
$count = Member $countTree.GetRoot().Members[0].Members[0] 'Count'
$rulesCode = [IO.File]::ReadAllText("$src/Session/EtgMultiplayerDifficultyRules.cs")
$fixture = @(
$rulesCode
'namespace EtgMultiplayer {'
$coreNode.ToString()
$selection[0].ToString()
'internal sealed class HostCheckpointCodecAndState {'
$checkpointCell[0].ToString()
foreach ($n in $checkpointMembers) { (Member $checkpoint $n).ToString().Replace('FloorDescriptor floor','EtgMultiplayerPlugin.Floor floor') }
'}'
'public partial class EtgMultiplayerPlugin {'
foreach ($n in @('checkpointCodecAndState','runFloorDifficulty','lockedRunDifficultyRules','activeFloorDifficultyRules','hasLockedFloorDifficulty','hasPendingFloorDifficulty','pendingFloorDiffEpoch','pendingFloorDiffGen','GetLockedRunDifficultyRules','GetActiveFloorDifficultyRules','GetActiveFloorPlayerCount','CountAuthoritativeFloorParticipants','LockRunDifficultyOnSessionStart','LockOrGetFloorDifficulty','ClearPendingFloorDifficulty','ApplyAuthoritativeFloorDifficulty','ApplyContinuationRunDifficulty','ResetRunDifficultyState')) {
    $match=@($plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $n -or $_.Declaration.Variables.Identifier.ValueText -ccontains $n })
    if ($match.Count -ne (1+[int]($n -ceq 'LockRunDifficultyOnSessionStart'))) { throw "unexpected adapter count: $n" }
    $match | ForEach-Object ToString
}
'}'
'public static class FoyerLobbyRules {'
$count.ToString()
'} public partial class EtgMultiplayerPlugin {'
'void StartSlice(bool nativeRestart) { byte startingMembers = 0;'
$fragment
'}'
@'
// Test-only observations of the real relocated fields; no production behavior is replaced.
bool legacyContinuationDifficultyMigrated { get { return runFloorDifficulty.LegacyContinuationMigrated; } }
RunDifficultyRules pendingFloorDifficultyRules { get { return runFloorDifficulty.PendingFloor; } }
uint ReadCoreKey(string name) { return (uint)typeof(RunFloorDifficultySelectionCore).GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(runFloorDifficulty); }
uint lockedFloorDiffEpoch { get { return ReadCoreKey("lockedFloorDiffEpoch"); } }
uint lockedFloorDiffGen { get { return ReadCoreKey("lockedFloorDiffGen"); } }
const uint sessionEpoch = 7;
internal class Floor { public uint epoch = sessionEpoch; public int generation = 1; }
Floor currentFloorDescriptor = new Floor();
byte seats = 1; int probes;
byte LobbySeatReservationMask() { ++probes; return seats; }
bool gunslingerRelayStarting;
RunDifficultyRules gunslingerRelayRules, lobbyDifficulty;
class Lobby {
    public RunDifficultyRules resumed;
    public int calls;
    public void ResumeRun(RunDifficultyRules r) { ++calls; resumed = r; }
}
Lobby lobbyReadiness = new Lobby();
void ResetFloorDescriptors() { ResetRunDifficultyState(); }
static int checks;
static void Check(bool ok, string label) { if (!ok) throw new System.Exception(label); ++checks; }
void Pair(RunDifficultyRules l, RunDifficultyRules f, string label) {
    Check(GetLockedRunDifficultyRules().Equals(l) && GetActiveFloorDifficultyRules().Equals(f), label);
}
public static int Probe() {
    EtgMultiplayerPlugin a = new EtgMultiplayerPlugin(), b = new EtgMultiplayerPlugin();
    RunDifficultyRules zero = default(RunDifficultyRules), hard = RunDifficultyRules.CreateHard(), hell = RunDifficultyRules.CreateHell();
    foreach (System.Reflection.FieldInfo f in typeof(RunDifficultyRules).GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
        Check(f.FieldType.IsPrimitive,"snapshot has only scalar storage: "+f.Name);
    a.Pair(zero,zero,"fresh a"); b.Pair(zero,zero,"fresh b");
    Check(!a.hasLockedFloorDifficulty && !a.hasPendingFloorDifficulty && a.GetActiveFloorPlayerCount()==1 && a.probes==0,"reads do not lock");
    foreach (int size in new int[] { -8,1,2,3,4,9 }) {
        RunDifficultyRules clamped=hard; clamped.ActiveFloorPlayerCount=(byte)System.Math.Max(1,System.Math.Min(4,size));
        a.LockRunDifficultyOnSessionStart(size,hard); a.Pair(clamped,clamped,"lock clamp");
        Check(!a.hasLockedFloorDifficulty && !a.hasPendingFloorDifficulty && !a.legacyContinuationDifficultyMigrated,"run lock flags");
    }
    Check(hard.ActiveFloorPlayerCount==0,"caller input unchanged"); b.Pair(zero,zero,"independent after lock");
    RunDifficultyRules first=hard; first.ActiveFloorPlayerCount=4;
    Check(a.LockOrGetFloorDifficulty(7,1).Equals(first) && a.probes==0,"first destination inherits count");
    first.ChallengeMode=1; first.ActiveFloorPlayerCount=2; a.ApplyAuthoritativeFloorDifficulty(first);
    a.Pair(first,first,"first authority also sets run");
    Check(!a.hasPendingFloorDifficulty && a.hasLockedFloorDifficulty && a.LockOrGetFloorDifficulty(7,1).Equals(first),"current floor read");
    a.seats=7; RunDifficultyRules candidate=first; candidate.ActiveFloorPlayerCount=3;
    Check(a.LockOrGetFloorDifficulty(7,2).Equals(candidate) && a.probes==1,"new candidate from seats");
    a.seats=1; Check(a.LockOrGetFloorDifficulty(7,2).Equals(candidate) && a.probes==1,"repeated request frozen");
    a.Pair(first,first,"staging not commitment");
    hell.ChallengeMode=2; hell.ActiveFloorPlayerCount=1; a.currentFloorDescriptor.generation=2;
    a.ApplyAuthoritativeFloorDifficulty(hell); a.Pair(first,hell,"later authority floor only");
    RunDifficultyRules relay=a.lockedRunDifficultyRules; relay.ChallengeMode=0;
    RunDifficultyRules challenge=a.activeFloorDifficultyRules; challenge.Flags=0;
    Check(relay.ChallengeMode!=first.ChallengeMode && challenge.Flags!=hell.Flags,"copies distinct from source"); a.Pair(first,hell,"challenge/continuation/relay reads by value");
    a.StartSlice(false); a.Pair(first,first,"normal start restores saved run after reset");
    Check(!a.hasLockedFloorDifficulty && a.hasPendingFloorDifficulty && a.pendingFloorDifficultyRules.Equals(first),"normal start stages restored run");
    b.lobbyDifficulty=hell; b.gunslingerRelayRules=hard; b.seats=5; b.StartSlice(true);
    RunDifficultyRules fromLobby=hell; fromLobby.ActiveFloorPlayerCount=2; b.Pair(fromLobby,fromLobby,"native restart uses lobby");
    b.gunslingerRelayStarting=true; b.seats=15; b.StartSlice(true);
    RunDifficultyRules fromRelay=hard; fromRelay.ActiveFloorPlayerCount=4; b.Pair(fromRelay,fromRelay,"relay restart takes relay copy");
    foreach (bool legacy in new bool[] { true,false }) {
        a.ApplyContinuationRunDifficulty(hell,legacy); a.Pair(hell,hell,"continuation restores both");
        Check(!a.hasPendingFloorDifficulty && !a.hasLockedFloorDifficulty && a.legacyContinuationDifficultyMigrated==legacy && a.lobbyReadiness.resumed.Equals(hell),"resume flags and callback");
        Check(a.LockOrGetFloorDifficulty(100,9).Equals(hell),"first restored destination count");
    }
    Check(a.lobbyReadiness.calls==2,"one callback per resume");
    a.ResetRunDifficultyState(); a.Pair(zero,zero,"reset defaults");
    Check(a.pendingFloorDifficultyRules.Equals(zero) && !a.hasPendingFloorDifficulty && !a.hasLockedFloorDifficulty && !a.legacyContinuationDifficultyMigrated && a.lockedFloorDiffGen==0 && a.lockedFloorDiffEpoch==0 && a.pendingFloorDiffGen==0 && a.pendingFloorDiffEpoch==0,"reset flags and keys");
    b.Pair(fromRelay,fromRelay,"independent after reset"); return checks;
} } }
'@
) -join [Environment]::NewLine
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Probe()
"PASS T3-P2-W7-08: srcFiles=$($files.Count); privateCoreFields=$($fields.Count); externalWrites=0 refOut=0 mutableReturns=0; externalReaders=$($readers.Count) files/$(($readers.Values | Measure-Object -Sum).Sum) sites; negatives=$($bad.Count); C#5 in-memory checks=$checks"
