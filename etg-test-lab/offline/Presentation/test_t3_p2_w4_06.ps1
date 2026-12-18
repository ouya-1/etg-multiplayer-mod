#requires -Version 7.0
# #2671: single-writer audit and a memory-only C# 5 projection. No Unity or Steam process.
$ErrorActionPreference = 'Stop'
$root = (Join-Path $PSScriptRoot '../../..')
. (Join-Path $root 'tools/test_input_index.ps1')
$index = New-TestInputIndex -SourceDirectory (Join-Path $root src)
$plugin = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreType = 'EtgMultiplayer.FoyerTeamEntryStateCore'
function Member($id) { Get-TestMember -Index $index -Id $id }
function Check($ok, $why) { if (!$ok) { throw $why } }
$names = 'teamEntryCommitted','teamLeaveConfirmUntil','teamRoomJoined','teamOwnSlot'
$types = 'bool','float','bool','int'
$core = Member "T:$coreType"
$holder = Member "F:$plugin.teamEntry"
$reset = Member "M:$plugin.ResetFoyerLobby"
$edit = Member "M:$plugin.ReturnTeamToLobbyForRuleEdit"
Check ($core.Node.Modifiers.ToString() -ceq 'internal sealed') 'state core must be sealed, per-instance'
Check ($holder.Node.Modifiers.ToString() -ceq 'private readonly' -and
    $holder.Node.Declaration.Variables[0].Initializer.Value.ToString() -ceq 'new FoyerTeamEntryStateCore()') 'wrong core lifetime'
$views = for ($i=0; $i -lt $names.Length; $i++) {
    $field = Member ("F:{0}.{1}" -f $coreType,$names[$i])
    $view = Member ("P:{0}.{1}" -f $plugin,$names[$i])
    Check ($field.Node.Modifiers.ToString() -ceq 'private' -and $field.Node.Declaration.Type.ToString() -ceq $types[$i]) "wrong storage: $($names[$i])"
    Check ($view.Node.Modifiers.ToString() -ceq 'private' -and $view.Node.Type.ToString() -ceq $types[$i] -and
        $view.Node.AccessorList.Accessors.Count -eq 1 -and $view.Node.AccessorList.Accessors[0].Keyword.Text -ceq 'get' -and
        $view.Node.AccessorList.Accessors[0].Body.Statements[0].Expression.ToString().StartsWith('teamEntry.')) "writable or detached view: $($names[$i])"
    $view.Source
}
$storageCount = 0
foreach ($m in $core.Node.Members) {
    if ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
        Check ($m.Modifiers.ToString() -ceq 'private' -and $m.Declaration.Type.ToString() -cin $types) "mutable storage export: $m"
        $storageCount += $m.Declaration.Variables.Count
    } elseif ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.PropertyDeclarationSyntax]) {
        Check ($m.Type.ToString() -cin $types -and $m.AccessorList.Accessors.Count -eq 1 -and
            $m.AccessorList.Accessors[0].Keyword.Text -ceq 'get') "mutable property: $m"
    } else {
        Check ($m -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $m.ReturnType.ToString() -ceq 'void' -and
            @($m.ParameterList.Parameters | Where-Object { $_.Modifiers.Count -or $_.Type.ToString() -cnotin $types }).Count -eq 0) "mutable/ref API: $m"
    }
}

Check ($storageCount -eq $names.Length) "expected exactly four state fields, found $storageCount"

# Parse all source via the index above. Only skip token walking on text with no candidate (including escaped identifiers).
$pattern = '\b(teamEntry|teamEntryCommitted|teamLeaveConfirmUntil|teamRoomJoined|teamOwnSlot)\b|\\[uU]'
$readers = [Collections.Generic.List[string]]::new()
function Violations($tree, [bool]$recordReaders) {
    if ($tree.ToString() -cnotmatch $pattern) { return }
    $outside = $tree.FilePath -notin $holder.Path,$reset.Path
    $syntax = $tree.GetRoot()
    # Never claim zero writes for a reference hidden by an inactive build flag.
    if ($syntax.ContainsDirectives) {
        foreach ($trivia in $syntax.DescendantTrivia()) {
            if ($trivia.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::DisabledTextTrivia) { continue }
            $disabled = $trivia.ToString()
            if ($disabled -cnotmatch $pattern) { continue }
            foreach ($token in [Microsoft.CodeAnalysis.CSharp.SyntaxFactory]::ParseTokens($disabled)) {
                if ($token.ValueText -cin $names -or $token.ValueText -ceq 'teamEntry') {
                    "unchecked conditional reference: $($tree.FilePath): $($token.Text)"; break
                }
            }
        }
    }
    foreach ($t in $syntax.DescendantTokens()) {
        $name = $t.ValueText
        if ($name -cnotin $names -and $name -cne 'teamEntry') { continue }
        if ($tree.FilePath -eq $core.Path -and $core.Node.Span.Contains($t.Span)) { continue }
        $n = $t.Parent
        if ($name -ceq 'teamEntry') {
            if ($outside -and $n -is [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { "outside core access: $n" }
            continue
        }
        if ($n -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
            $n.Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) { "duplicate storage: $n"; continue }
        if ($n -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
        while ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax] -or
               ($n.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $n.Parent.Name.Span.Equals($n.Span))) {
            $n = $n.Parent
        }
        $p = $n.Parent
        if (($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $p.Left.Span.Equals($n.Span)) -or
            ($p.Kind().ToString() -cin 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression','MakeRefExpression','RefExpression') -or
            ($p -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $p.RefKindKeyword.Text -cin 'ref','out','in')) {
            "$($tree.FilePath): $p"
        } elseif ($outside -and $recordReaders) {
            $readers.Add([IO.Path]::GetFileName($tree.FilePath))
        }
    }
}
$bad = @(foreach ($tree in $index.Compilation.SyntaxTrees) { Violations $tree $true })
Check (!$bad.Count) ("external writer/escape: " + ($bad -join '; '))
foreach ($reader in 'EtgMultiplayerSessionAuthorityAccess.cs','EtgMultiplayerIdentity.cs','EtgMultiplayerLobbyPanel.cs') {
    Check ($readers.Contains($reader)) "missing read-only consumer: $reader"
}
$negative = 'p.teamEntryCommitted = true;', '(p.teamLeaveConfirmUntil) += 1f;', '++p.teamOwnSlot;',
    'this.@teamOwnSlot--;', 'F(ref teamRoomJoined);', 'F(out p.teamOwnSlot);', 'p.teamEntry.RevokeEntry();',
    ([Environment]::NewLine + '#if NOT_ENABLED' + [Environment]::NewLine + 'p.teamOwnSlot = 0;' + [Environment]::NewLine + '#endif' + [Environment]::NewLine)
foreach ($probe in $negative) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText("class Probe { void Run() { $probe } }",$core.Node.SyntaxTree.Options)
    Check (!@($tree.GetDiagnostics()).Count -and @(Violations $tree $false).Count -eq 1) "missed negative control: $probe"
}
$read = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText('class Probe { void Run() { array[p.teamOwnSlot] = p.teamRoomJoined; } }',$core.Node.SyntaxTree.Options)
Check (!@(Violations $read $false).Count) 'ordinary scalar reads are not writes'

# Extract actual call-site statements rather than recreating the host/client slot policy in the fixture.
$flow = 'EtgMultiplayer.TeamRoomEntryFlow'
$portType = "$plugin.TeamRoomPort"
$flowNode=(Member "T:$flow").Node
function FlowMember($name) {
    $m=@($flowNode.Members.Where({$_.Identifier.ValueText -ceq $name}))
    Check ($m.Count -eq 1) "team flow $name"
    $m[0]
}
$port=(Member "T:$portType").Node
$portMethods=foreach($name in 'Joined','LeaveConfirmUntil','InMainMenu','Started','HasSteamLobby','Hosting','IsClient','ObserveSlot','Join','Commit','BeginLeave') {
    $m=@($port.Members.Where({$_.Identifier.ValueText -ceq $name})); Check ($m.Count -eq 1) "room port $name"; $m[0].ToString()
}
$client = @((FlowMember Tick).Body.Statements|Where-Object { $_.Condition -and $_.Condition.ToString() -ceq 'room.IsClient' })
Check ($client.Count -eq 1 -and $client[0].Statement.Statements[0].ToString() -ceq 'room.ObserveSlot(room.Slot);') 'client room tick'
$observe=$client[0].Statement.Statements[0].ToString()
function GuardedFlowCall($method,$command) {
    $body=(FlowMember $method).Body.Statements
    $pos=[Array]::IndexOf(@($body|ForEach-Object ToString),$command)
    Check ($pos -gt 0 -and $body[$pos-1].Condition.ToString().Contains('!room.EnsureMainMenu()')) "$method missing menu guard"
    $body[$pos].ToString()
}
$join=GuardedFlowCall Show 'room.Join(room.IsClient ? room.Slot : 0);'
$commit=GuardedFlowCall Start 'room.Commit();'
$full = @($reset.Node.Body.Statements | ForEach-Object ToString)
$cut = [Array]::IndexOf($full,'sessionAdmission.RevokeTeamEntry();')
Check ($cut -gt 0 -and $cut+2 -lt $full.Count -and $full[$cut-1] -ceq 'pendingRuleEditMenu = false;' -and
    $full[$cut+1] -ceq 'teamEntry.ResetForLobbyReturn();' -and $full[$cut+2].StartsWith('Array.Clear(lobbyAcknowledgedRequests,')) 'full reset boundary'
$fullSlice = ($full[$cut],$full[$cut+1]) -join [Environment]::NewLine

# Keep every product method intact. Append one test-only replay of the real reset statements,
# with observations between them; the ordinary full-reset slice below calls the untouched original.
$inner = (Member "M:$coreType.ResetForLobbyReturn").Node.Body.Statements
$traced = ($inner | ForEach-Object { $_.ToString() + ' observe();' }) -join [Environment]::NewLine
$withTrace = $core.Source.Insert($core.Node.CloseBraceToken.SpanStart - $core.Start,
    "internal void TraceReset(System.Action observe) { $traced }" + [Environment]::NewLine)
$fixture = @"
namespace EtgMultiplayer {
$withTrace
public sealed class TeamEntryW406Probe {
    $($holder.Source)
    $($views -join [Environment]::NewLine)
    private struct Room {
        readonly TeamEntryW406Probe owner;
        internal Room(TeamEntryW406Probe o){owner=o;}
        $($portMethods -join [Environment]::NewLine)
        // Exercise zero and negative slot boundaries even though the wire field itself is unsigned.
        internal int Slot {get{return owner.mySlot;}}
        internal float Now {get{return Time.unscaledTime;}}
        internal void Close(string why,bool notify){owner.CloseTeamRoom(why,notify);}
    }
    private static class Flow {
        $((FlowMember Open).ToString().Replace('internal static','public static'))
        $((FlowMember Leave).ToString().Replace('internal static','public static'))
        static void Close(Room room,string why,bool notify){room.Close(why,notify);}
    }
    bool TeamRoomOpen(){return Flow.Open(new Room(this));}
    void LeaveTeamRoom(){Flow.Leave(new Room(this));}
    TeamEntryW406Probe sessionAdmission {get{return this;}}
    void RevokeTeamEntry(){clientTeamEntryGranted=false;}
    $($edit.Source)
    void ShowRoomSlice() { var room=new Room(this); $join }
    void ObserveClientSlice() { var room=new Room(this); $observe }
    void CommitSlice() { var room=new Room(this); $commit }
    void ResetSlice() { $fullSlice }
"@ + @'
    // Only non-target engine/menu endpoints and the independently owned grant are stand-ins.
    static class Foyer { public static bool DoMainMenu = true; }
    static class Time { public static float unscaledTime; public static float time = 0.5f; }
    bool IsClient, hosting, sessionStarted, SteamHasLobby = false;
    int mySlot, closes, menuLoads;
    bool granted, intactAtGrantClear;
    bool clientTeamEntryGranted {
        get { return granted; }
        set {
            if (granted && !value) intactAtGrantClear = teamEntryCommitted && teamRoomJoined && teamOwnSlot > 0 && teamLeaveConfirmUntil > 0f;
            granted = value;
        }
    }
    bool lobbyReturning = false, hostContinuationPending = false, pendingRuleEditMenu, lobbyReadyDesired = true;
    TeamEntryW406Probe lobbyReadiness { get { return this; } }
    TeamEntryW406Probe GameManager { get { return this; } }
    TeamEntryW406Probe Instance { get { return this; } }
    void LeaveForRuleEdit() { Expect(!teamEntryCommitted && !granted && !lobbyReadyDesired, "both flags revoked before readiness"); }
    void ResetLobbyReadiness() {} void SendLobbyState() {} void SetSteamRoomJoinable(bool open,string reason) {}
    void HideFoyerLobby() {} void LoadMainMenu() { menuLoads++; }
    void CloseTeamRoom(string text,bool notify) { Expect(text == "" && notify, "confirmed leave notifies"); closes++; }
    bool Empty() { return !teamEntryCommitted && !teamRoomJoined && teamLeaveConfirmUntil == 0f && teamOwnSlot == 0; }
    static int checks;
    static void Expect(bool ok,string label) { if (!ok) throw new System.Exception(label); checks++; }
    public static int Run() {
        var a = new TeamEntryW406Probe();
        var b = new TeamEntryW406Probe();
        Expect(a.Empty() && b.Empty() && !object.ReferenceEquals(a.teamEntry,b.teamEntry),"independent defaults");

        a.IsClient = true; a.mySlot = 2; a.ShowRoomSlice();
        Expect(a.teamRoomJoined && a.teamOwnSlot == 2 && !a.teamEntryCommitted,"client joins");
        a.mySlot = 3; a.ObserveClientSlice();
        Expect(a.teamOwnSlot == 3,"positive slot update");
        a.mySlot = 0; a.ObserveClientSlice();
        Expect(a.teamOwnSlot == 3 && a.TeamRoomOpen(),"remember assigned seat through zero");
        a.mySlot = -1; a.ObserveClientSlice();
        Expect(a.teamOwnSlot == 3,"unassigned seat does not erase last assigned slot");
        a.CommitSlice(); a.clientTeamEntryGranted = true;
        Expect(a.teamEntryCommitted && a.clientTeamEntryGranted && b.Empty(),"commit is local");

        Time.unscaledTime = 10.25f; a.sessionStarted = true; a.LeaveTeamRoom();
        Expect(a.closes == 0 && a.teamLeaveConfirmUntil == 0f,"closed menu does not arm confirm");
        a.ReturnTeamToLobbyForRuleEdit();
        Expect(a.teamEntryCommitted && a.clientTeamEntryGranted && a.menuLoads == 0,"rule-edit guard");
        a.sessionStarted = false; a.LeaveTeamRoom();
        Expect(a.closes == 0 && a.teamLeaveConfirmUntil == 13.25f,"first press: unscaled + 3");
        Time.unscaledTime = 13.25f; a.LeaveTeamRoom();
        Expect(a.closes == 1 && a.teamLeaveConfirmUntil == 13.25f,"deadline equality confirms");
        Time.unscaledTime = 13.5f; a.LeaveTeamRoom();
        Expect(a.closes == 1 && a.teamLeaveConfirmUntil == 16.5f,"expired window re-arms");
        Time.unscaledTime = 14f; a.LeaveTeamRoom();
        Expect(a.closes == 2 && a.teamLeaveConfirmUntil == 16.5f,"second press inside window confirms");

        a.ReturnTeamToLobbyForRuleEdit();
        Expect(a.intactAtGrantClear && !a.clientTeamEntryGranted && !a.teamEntryCommitted && a.menuLoads == 1,"rule edit revokes grant then entry");
        Expect(a.teamRoomJoined && a.teamOwnSlot == 3 && a.teamLeaveConfirmUntil == 16.5f,"rule edit retains actual room");
        a.CommitSlice(); a.clientTeamEntryGranted = true; a.ReturnTeamToLobbyForRuleEdit();
        Expect(a.teamEntryCommitted && a.clientTeamEntryGranted && a.menuLoads == 1,"pending edit does not revoke twice");

        b.hosting = true; b.mySlot = 3; b.ShowRoomSlice();
        Expect(b.teamRoomJoined && b.teamOwnSlot == 0 && !b.teamEntryCommitted,"host joins with seat zero");
        Time.unscaledTime = 0f; b.LeaveTeamRoom();
        Expect(b.closes == 1 && b.teamLeaveConfirmUntil == 0f,"initial zero is also the inclusive deadline");
        b.teamEntry.ObserveClientSlot(1); b.CommitSlice(); b.teamEntry.BeginLeaveConfirmation(5f);
        int phase = 0;
        b.teamEntry.TraceReset(delegate {
            Expect(!b.teamEntryCommitted && b.teamLeaveConfirmUntil == (phase == 0 ? 8f : 0f)
                && b.teamRoomJoined == (phase < 2) && b.teamOwnSlot == (phase < 3 ? 1 : 0),"reset phase " + phase);
            phase++;
        });
        Expect(phase == 4 && b.Empty() && a.teamOwnSlot == 3 && a.teamEntryCommitted,"ordered reset stays local");

        b.teamEntry.JoinRoom(2); a.intactAtGrantClear = false; a.ResetSlice();
        Expect(a.intactAtGrantClear && !a.clientTeamEntryGranted && a.Empty(),"full return: grant first, then reset");
        a.ResetSlice();
        Expect(a.Empty() && !a.clientTeamEntryGranted && b.teamRoomJoined && b.teamOwnSlot == 2,"idempotent full return, other instance unchanged");
        return checks;
    }
}
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/optimize+'
$count = [EtgMultiplayer.TeamEntryW406Probe]::Run()
"PASS T3-P2-W4-06 C#5 src=$($index.Sources.Count) private=$storageCount getters=$($views.Count) externalWrites=0 refOut=0 mutableEscapes=0 externalReads=$($readers.Count) readerFiles=$(@($readers | Sort-Object -Unique).Count) negatives=$($negative.Count) instances=2 resetPhases=4 checks=$count"
