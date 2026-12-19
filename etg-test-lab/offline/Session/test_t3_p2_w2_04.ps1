#requires -Version 7.0
# #2645: no game assemblies, no on-disk compilation.
param([switch]$MutateNameRevision)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class LobbyAudit {
    static readonly string[] names = { "lobbyEpoch", "lobbyRevision", "lobbyMembers",
        "lastPublishedLobbyHoldMask", "lobbyHostLostAt", "lobbyNameAt" };

    public static SyntaxNode Parse(string text) {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }

    public static int Violations(SyntaxNode root, bool coreFile) {
        var core = coreFile ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "FoyerLobbyMembershipCore") : null;
        if (core != null) {
            var fields = core.Members.OfType<FieldDeclarationSyntax>().ToArray();
            if (fields.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword))
                || !fields.SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText)
                    .OrderBy(n => n).SequenceEqual(names.OrderBy(n => n))) throw new Exception("core ownership");
        }
        int errors = 0;
        SemanticModel model = null;
        foreach (var node in root.DescendantNodes()) {
            var field = node as FieldDeclarationSyntax;
            if (field != null && field.Parent != core) {
                var declaring = ((TypeDeclarationSyntax)field.Parent).Identifier.ValueText;
                foreach (var v in field.Declaration.Variables) {
                    string n = v.Identifier.ValueText;
                    if (n == "lobbyMembers" && (declaring == "FloorDescriptor" || declaring == "SteamLobbySession")) continue;
                    if (names.Contains(n)) errors++;
                }
            }
            var prop = node as PropertyDeclarationSyntax;
            if (prop != null && names.Contains(prop.Identifier.ValueText)
                && (prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1
                || !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) errors++;
            var id = node as IdentifierNameSyntax;
            if (id == null || !names.Contains(id.Identifier.ValueText)) continue;
            SyntaxNode expr = id;
            var access = id.Parent as MemberAccessExpressionSyntax;
            if (access != null && access.Name == id) expr = access;
            while (expr.Parent is ParenthesizedExpressionSyntax) expr = expr.Parent;
            var arg = expr.Parent as ArgumentSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || expr.Parent is RefExpressionSyntax) {
                errors++; continue;
            }
            if (core != null && id.Ancestors().OfType<TypeDeclarationSyntax>().First() == core) continue;
            var assignment = expr.Parent as AssignmentExpressionSyntax;
            if (!(assignment != null && assignment.Left == expr) && !(expr.Parent is PostfixUnaryExpressionSyntax)
                && !expr.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                && !expr.Parent.IsKind(SyntaxKind.PreDecrementExpression)) continue;
            // Disambiguate the unrelated FloorDescriptor field by symbol, not by skipping a file.
            if (access != null && id.Identifier.ValueText == "lobbyMembers") {
                if (model == null) model = CSharpCompilation.Create("FloorBinding",
                    new[] {root.SyntaxTree}).GetSemanticModel(root.SyntaxTree);
                var symbol = model.GetSymbolInfo(id).Symbol as IFieldSymbol;
                if (symbol != null && symbol.ContainingType.Name == "FloorDescriptor") continue;
            }
            errors++;
        }
        return errors;
    }
}
'@
$bad = [LobbyAudit]::Parse(@'
class Bad { void F() {
    p.lobbyEpoch = 9; ++this.lobbyRevision; lobbyMembers &= 3; lastPublishedLobbyHoldMask--;
    Call(ref this.lobbyHostLostAt, out p.lobbyNameAt);
    var read = p.lobbyMembers;
} }
'@)
if ($bad.ContainsDiagnostics -or [LobbyAudit]::Violations($bad,$false) -ne 6) { throw 'negative control' }
$dir = Join-Path $src 'Gameplay/ItemsAndOther'
$core = [IO.Path]::GetFullPath((Join-Path $dir 'Traversal/EtgMultiplayerFoyerLobbyMembershipCore.cs'))
$foyer = [IO.Path]::GetFullPath((Join-Path $dir 'Traversal/EtgMultiplayerFoyerLobby.cs'))
$team = [IO.Path]::GetFullPath((Join-Path $dir 'Coop/EtgMultiplayerTeamEntry.cs'))
$files = @(Get-ChildItem $src -Recurse -Force -File -Filter '*.cs')
foreach ($file in $files) {
    $root = [LobbyAudit]::Parse([IO.File]::ReadAllText($file.FullName))
    if ([LobbyAudit]::Violations($root,($file.FullName -eq $core))) { throw "write/ref/out or ownership: $file" }
    if ($file.FullName -notin $core,$foyer,$team) { continue }
    if ($root.ContainsDiagnostics) { throw "C#5 syntax: $file" }
    $members = $root.Members[0].Members[0].Members
    if ($file.FullName -eq $team) { $teamTick = $members.Where({ $_.Identifier.ValueText -ceq 'TickTeamRoom' })[0] }
    if ($file.FullName -ne $foyer) { continue }
    $facade = $members.Where({ ($_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'lobbyMembership') -or
        $_.Identifier.ValueText -cin 'lobbyEpoch','lobbyRevision','lobbyMembers','lastPublishedLobbyHoldMask','lobbyHostLostAt','lobbyNameAt' })
    if ($facade.Count -ne 7) { throw 'readonly facade' }
    $ready = $members.Where({ $_.Identifier.ValueText -ceq 'ResetLobbyReadiness' })[0]
    $readiness = $members.Where({ ($_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'lobbyReadiness') -or $_.Identifier.ValueText -ceq 'lobbyStage' }) -join [Environment]::NewLine
    $tick = $members.Where({ $_.Identifier.ValueText -ceq 'TickFoyerLobby' })[0].Body.Statements
    $reset = $members.Where({ $_.Identifier.ValueText -ceq 'ResetFoyerLobby' })[0].Body.Statements
    $rename = $members.Where({ $_.Identifier.ValueText -ceq 'AcceptLobbyName' })[0].ToString()
    $actions = $members.Where({ $_.Identifier.ValueText -cin 'SetOwnLobbyReady','CancelLobbyStart','AcceptLobbyReady','AcceptFoyerReady','RequestLobbyStart','FirstConflictSlot','LobbyMissingMembers' })
    $hostTick = $tick.Where({ $_.Condition -and $_.Condition.ToString() -ceq 'hosting && !IsClient' })[0].Statement
    $ruleState = $root.Members[0].Members.Where({ $_.Identifier.ValueText -ceq 'LobbyRuleSnapshotCore' })[0]
    $holdChange = $members.Where({ $_.Identifier.ValueText -ceq 'PublishLobbyHoldChange' })[0]
}
# Compile the current tick body and its production port forwards; only external room transport/presentation are fixtures.
$teamSyntax=[LobbyAudit]::Parse([IO.File]::ReadAllText($team))
$flow=$teamSyntax.DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'TeamRoomEntryFlow' })[0]
$prodTick=$flow.Members.Where({ $_.Identifier.Text -ceq 'Tick' })[0]
if(!$prodTick -or $prodTick.ParameterList.Parameters[0].Type.ToString() -cne 'Room'){throw 'team flow Tick(Room) missing'}
$portFile=Join-Path $dir 'Coop/EtgMultiplayerCultistSelection.cs'
$portRoot=[LobbyAudit]::Parse([IO.File]::ReadAllText($portFile))
$port=$portRoot.DescendantNodes().Where({ $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.Text -ceq 'TeamRoomPort' })[0]
$portOps='IsClient Slot Hosting HasSteamLobby ObserveSlot HostLostAt BeginHostLoss Now ClearHostLoss UpdateHolds Epoch BeginHostEpoch ConnectedMembers PublishedHolds Holds Members ReconcileMembers ResetReadiness PublishHolds SteamHostSide OpenSteamSeats NextBroadcast SendState NextName SendName MarkNameSent Text'.Split(' ')
$forward=foreach($op in $portOps) {
    $m=@($port.Members.Where({ $_.Identifier.Text -ceq $op }));if($m.Count -ne 1){throw "Missing room port $op"}
    $m[0].ToString()
}
$reconnect=$port.Members.Where({ $_.Declaration -and $_.Declaration.Variables.Identifier.Text -ccontains 'ReconnectHold' })[0]
$adapter=@"
    private struct Room {
        private readonly LobbyProbe owner;
        internal Room(LobbyProbe owner) { this.owner=owner; }
        $reconnect
        $($forward -join [Environment]::NewLine)
        internal bool TestOpen() { return owner.TeamRoomOpen(); }
        internal bool TestDisconnected() { return owner.TeamHostDisconnected(); }
        internal void TestClose(string why, bool send) { owner.CloseTeamRoom(why,send); }
        private LobbyProbe Time { get { return owner; } }
    }
    LobbyProbe teamEntry {get{return this;}}
    void ObserveClientSlot(int slot){if(slot>0)teamOwnSlot=slot;}
    static bool Open(Room r){return r.TestOpen();}
    static bool HostDisconnected(Room r){return r.TestDisconnected();}
    static void Close(Room r,string why,bool send){r.TestClose(why,send);}
    void TickTeamRoom(){Tick(new Room(this));}
"@
$teamTick = $adapter + [Environment]::NewLine + $prodTick.ToString().Replace('internal static void Tick','private static void Tick')
$steps = @($reset | ForEach-Object { $_.ToString() } | Where-Object { $_ -like 'lobbyMembership.*' })
if (($steps -join '') -cne ('lobbyMembership.ClearVersion();lobbyMembership.ClearMembers();' +
    'lobbyMembership.ClearPublishedHolds();lobbyMembership.ClearHostLoss();')) { throw 'reset order' }
$client = @($tick | ForEach-Object { $_.ToString() } | Where-Object {
    $_.StartsWith('if (IsClient && !sessionStarted && lobbyEpoch') -or $_.StartsWith('if (IsClient && Time.unscaledTime >= lobbyNameAt') })
if ($client.Count -ne 2) { throw 'client branches' }
# Negative control affects only the in-memory projection of the name handler.
if ($MutateNameRevision) {
    $mutant = $rename.Replace('lobbyMembership.AdvanceRevision();','')
    if ($mutant -ceq $rename) { throw 'missing rename mutation target' }
    $rename = $mutant
}
$textRoot = [LobbyAudit]::Parse([IO.File]::ReadAllText((Join-Path $src 'Networking/EtgMultiplayerSteamDirectory.cs')))
$clean = $textRoot.Members[0].Members.Where({ $_.Identifier.ValueText -ceq 'SteamRoomText' })[0]
$rulesRoot = [LobbyAudit]::Parse([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerLobbyRules.cs')))
$rules = $rulesRoot.Members[0].Members[0]
$fixture = @"
using System;
using System.Globalization;
using System.Text;
using System.Collections.Generic;
$([IO.File]::ReadAllText($core))
$([IO.File]::ReadAllText((Join-Path $dir 'Traversal/EtgMultiplayerLobbyReadinessCore.cs')))
$([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerDifficultyRules.cs')) -replace '(?m)^using System.Globalization;\r?\n','')
namespace EtgMultiplayer {
$clean
$rules
$ruleState
public sealed class LobbyProbe {
    $($facade -join [Environment]::NewLine)
    $teamTick
    $readiness
    $ready
    $holdChange
    $rename
    $($actions -join [Environment]::NewLine)
    void HostTickArm() { if (hosting && !IsClient) $hostTick }
    void FoyerClient() { $($client -join [Environment]::NewLine) }
    void Reset() { $($steps -join [Environment]::NewLine) }
"@ + @'
    // Only the surrounding engine, peers and presentation are stand-ins.
    public float unscaledTime;
    LobbyProbe Time { get { return this; } }
    LobbyProbe connectionState { get { return this; } }
    enum LinkState { Connected, Connecting }
    LinkState link;
    bool hosting, IsClient, SteamHasLobby = true, sessionStarted = false;
    const float LobbyReconnectHoldSeconds = 30f;
    float lobbyBroadcastAt;
    uint lobbyRetiredEpoch = 0;
    uint[] lobbyAcknowledgedRequests = new uint[4];
    int teamOwnSlot, names, closed, joined; byte mySlot = 1;
    byte mask, lobbyHoldMask;
    bool TeamRoomOpen() { return true; }
    bool TeamHostDisconnected() { return link == LinkState.Connecting; }
    bool SteamIsHostSide() { return true; }
    bool SetSteamRoomJoinable(bool open, string where) { joined++; return true; }
    byte ConnectedLobbyMembers() { return mask; }
    static string MenuText(string a, string b) { return a; }
    void CloseTeamRoom(string why, bool leave) { closed++; }
    void LeaveMultiplayerToMainMenu() { closed++; }
    void SetLinkError(string why) {}
    void SendOwnLobbyName() { names++; }
    string holdTrace;
    void ObserveHold(string step) {
        if (holdTrace != null) holdTrace += step + ":" + lobbyRevision + ":" + lobbyReadiness.Ready + ":" + lobbyAcknowledgedRequests[1] + ";";
    }
    void NoteLobbyEvent(string message) { ObserveHold(message); }
    void SendLobbyState() {
        broadcasts++; sentRevision = lobbyRevision; lobbyNames.TryGetValue(1, out sentName);
        sentReady = lobbyReadiness.Ready; sentStage = lobbyStage;
        ObserveHold("send");
    }
    int broadcasts, directed, shortcuts;
    uint sentRevision, lobbyRequestId, lobbyConfigRevision = 1, lobbyStartId, rejectedConfigRevision = 0;
    string sentName, lobbyStartRefusal = "";
    byte sentReady, sentStage, assembled, lobbyConflictMask;
    bool HasManualPeer = true, lobbyReadyDesired, lobbyReturning, lobbyStartSuppressed = false, foyerRushFrozen = false;
    float foyerReadyEpochDiagnosticAt, lobbyReadyEpochDiagnosticAt, lobbyStartDiagnosticAt, lobbyRequestAt, lobbyPrepareAt, lobbyCountdownAt;
    int rejectedBalance = 0;
    const int MaxPeers = 3; const float PeerTimeout = 8;
    struct PeerHandle {}
    sealed class Peer { public int assignedSlot; public bool contentVerified; public float lastRx = 0; }
    sealed class Tail { internal readonly float[] lobbyNameRequestTimes = new float[4]; }
    readonly Tail foyerLobbyTailState = new Tail();
    readonly float[] lobbyReadyRequestTimes = new float[4];
    readonly Dictionary<int,string> lobbyNames = new Dictionary<int,string>();
    readonly Dictionary<PeerHandle,Peer> peers = new Dictionary<PeerHandle,Peer>();
    readonly byte[] lobbyCharacterMask = new byte[4];
    readonly LobbyRuleSnapshotCore lobbyRuleSnapshot = new LobbyRuleSnapshotCore();
    byte lobbyRules { get { return lobbyRuleSnapshot.Rules; } }
    byte lobbyReady { get { return lobbyReadiness.Ready; } }
    byte lobbyAcks { get { return lobbyReadiness.Acks; } }
    byte lobbyFoyerMask { get { return lobbyReadiness.FoyerMask; } }
    bool LocalFoyerReady() { return true; }
    bool LobbyAdmissionsClear() { return true; }
    bool LobbyCharactersKnown() { return true; }
    bool LobbyBindingsValid() { return true; }
    bool LobbyExclusiveWorkClear() { return !lobbyReturning; }
    byte FoyerAssemblyMask() { return assembled; }
    void CollectLobbyCharacterMask() {}
    void NoteMemberMaskChange(byte a, byte b) {}
    void FreezeFoyerRushEntry() {}
    void SendLobbyReadyRequest() {}
    void LogBoth(string text) {}
    void SendLobbyStateTo(PeerHandle from) { directed++; }
    void SendFoyerShortcutStateToPeer(Peer peer) { shortcuts++; }
    // Unused UI, stats and game-start ports are outside this offline observation.
    enum TrackedStats { META_CURRENCY }
    static class GameStatsManager { public static readonly StatPort Instance = new StatPort(); }
    sealed class StatPort { public float GetPlayerStatValue(TrackedStats stat) { throw new NotSupportedException(); } }
    void ShowLayoutNotice(string notice, float seconds) { throw new NotSupportedException(); }
    bool CommitLobbyChallengeStart() { throw new NotSupportedException(); }
    void BroadcastSessionState() { throw new NotSupportedException(); }
    LobbyProbe foyerRushSelection { get { return this; } }
    LobbyProbe Value { get { return this; } }
    bool IsBossRush { get { return false; } }
    bool IsSuperBossRush { get { return false; } }
    LobbyProbe foyerRushElevator { get { return this; } }
    object TriggerShortcut() { throw new NotSupportedException(); }
    void StartCoroutine(object flow) { throw new NotSupportedException(); }
    void UpdateLobbyHolds() {}
    void ResetFoyerRushEntry() { ObserveHold("reset"); }

    static int checks;
    static void Check(bool ok, string why) {
        checks++;
        if (!ok) throw new Exception(why);
    }
    static bool Fresh(LobbyProbe p) {
        return p.lobbyEpoch == 0 && p.lobbyRevision == 0 && p.lobbyMembers == 0
            && p.lastPublishedLobbyHoldMask == 0 && p.lobbyHostLostAt == -1 && p.lobbyNameAt == 0;
    }
    static void CheckHostPublication() {
        var p = new LobbyProbe(); p.hosting = true; p.unscaledTime = 1;
        var from = new PeerHandle();
        p.peers.Add(from, new Peer { assignedSlot=1, contentVerified=true });
        p.lobbyMembership.BeginHostEpoch(7, 0); p.lobbyMembership.ReconcileMembers(3); p.mask=3;
        p.lobbyNames[1]="Old"; byte[] name = { 0,0,0,0,0xa8,1,3,255,78,101,119 };
        p.AcceptLobbyName(name, from);
        Check(p.lobbyNames[1]=="New" && p.lobbyRevision==2 && p.broadcasts==1
            && p.sentRevision==2 && p.sentName=="New", "rename must publish new name at revision +1 exactly once");
        p.unscaledTime=2; p.AcceptLobbyName(name,from);
        Check(p.lobbyRevision==2 && p.broadcasts==1 && p.lobbyNames[1]=="New", "identical name after throttle interval must stay silent");
        p.lobbyReadiness.OpenHostFoyer();
        var packet=new byte[24]; Array.Copy(BitConverter.GetBytes(p.lobbyEpoch),0,packet,8,4);
        p.AcceptFoyerReady(packet,from); p.AcceptFoyerReady(packet,from);
        Check(p.lobbyFoyerMask==3 && p.lobbyRevision==3 && p.broadcasts==2 && p.shortcuts==1, "arrived seat published only once");
        p.SetOwnLobbyReady(true);
        Check(p.lobbyRevision==4 && p.broadcasts==3 && p.sentReady==1 && p.sentRevision==4, "host vote published");
        packet[6]=1; packet[12]=1; packet[16]=1; p.AcceptLobbyReady(packet,from);
        Check(p.lobbyRevision==5 && p.broadcasts==4 && p.sentRevision==5 && p.sentReady==3 && p.lobbyAcknowledgedRequests[1]==1, "peer vote published");
        p.unscaledTime=3; p.AcceptLobbyReady(packet,from);
        Check(p.lobbyRevision==5 && p.broadcasts==4 && p.directed==1, "repeat vote ACK without revision or broadcast");
        p.assembled=3; p.RequestLobbyStart();
        Check(p.lobbyRevision==6 && p.broadcasts==5 && p.sentRevision==6 && p.sentStage==1, "prepare published");
        p.lobbyReadiness.AcknowledgePreparation(1);
        p.lobbyBroadcastAt=99; p.HostTickArm();
        Check(p.lobbyRevision==7 && p.broadcasts==6 && p.sentRevision==7 && p.sentStage==2, "countdown published");
        p.CancelLobbyStart(); p.CancelLobbyStart();
        Check(p.lobbyRevision==8 && p.broadcasts==7 && p.sentRevision==8 && p.sentStage==0, "cancel once, idle cancel silent");
        p.lobbyRuleSnapshot.ToggleSameCharacter(); p.lobbyCharacterMask[0]=p.lobbyCharacterMask[1]=1;
        p.assembled=1; p.HostTickArm();
        Check(p.lobbyRevision==9 && p.sentRevision==9 && p.sentReady==1 && p.broadcasts==8, "conflict revocation published");
        p.lobbyBroadcastAt=99; p.assembled=3; p.HostTickArm();
        Check(p.lobbyRevision==10 && p.sentRevision==10 && p.sentReady==3 && p.broadcasts==9, "assembly change published");
        p.lobbyBroadcastAt=99; p.lobbyReturning=true; p.HostTickArm(); p.HostTickArm();
        Check(!p.lobbyReturning && p.lobbyRevision==11 && p.broadcasts==9, "return eligibility advances once without forced publication");
    }
    public static int Run() {
        CheckHostPublication();
        var h = new LobbyProbe();
        var c = new LobbyProbe();
        var owner = h.lobbyMembership;
        Check(Fresh(h) && Fresh(c), "defaults");
        owner.BeginHostEpoch(0, 0);
        Check(h.lobbyEpoch == 1 && h.lobbyRevision == 1, "zero seed");
        owner.BeginHostEpoch(uint.MaxValue, uint.MaxValue);
        Check(h.lobbyEpoch == 1 && h.lobbyRevision == 1, "wrap");
        owner.BeginHostEpoch(8, 8);
        Check(h.lobbyEpoch == 9 && h.lobbyRevision == 1, "retired");
        h.hosting = true;
        h.mask = 15;
        h.lobbyHoldMask = 4;
        h.TickTeamRoom();
        Check(h.lobbyEpoch == 9 && h.lobbyRevision == 2 && h.lobbyMembers == 15
            && h.lastPublishedLobbyHoldMask == 4 && h.joined == 1, "members with hold");
        h.TickTeamRoom();
        Check(h.lobbyRevision == 2 && h.joined == 1, "stable");
        h.lobbyHoldMask = 2;
        h.TickTeamRoom();
        Check(h.lobbyRevision == 2 && h.lastPublishedLobbyHoldMask == 2 && h.joined == 2, "only holds");
        owner.ReleaseExpiredSeat(1);
        Check(h.lobbyMembers == 13 && h.lobbyRevision == 2, "expired seat only");
        h.lobbyReadiness.ApplyReadyVote(2, true);
        h.lobbyAcknowledgedRequests[1] = 8;
        h.holdTrace = "";
        h.PublishLobbyHoldChange("expired");
        Check(h.lobbyRevision == 4 && h.holdTrace == "expired:2:2:8;reset:2:2:8;send:4:0:0;",
            "event before readiness reset; immediate broadcast after readiness and both revisions");
        h.holdTrace = null;
        owner.BeginHostLoss(5);
        owner.FoyerNameSent(7);
        Check(Fresh(c), "independent instance");
        h.Reset();
        Check(h.lobbyEpoch == 0 && h.lobbyRevision == 0 && h.lobbyMembers == 0
            && h.lastPublishedLobbyHoldMask == 0 && h.lobbyHostLostAt == -1 && h.lobbyNameAt == 9, "reset");
        h.TickTeamRoom();
        Check(h.lobbyEpoch != 0 && h.lobbyRevision == 2 && h.lobbyMembers == 15, "host restart");
        c.IsClient = true;
        c.lobbyMembership.AcceptHostEpoch(55);
        c.lobbyMembership.ReconcileMembers(7);
        Check(c.lobbyEpoch == 55 && c.lobbyMembers == 7 && c.lobbyRevision == 0, "client snapshot");
        c.TickTeamRoom();
        c.unscaledTime = 0.99f;
        c.TickTeamRoom();
        Check(c.names == 1 && c.lobbyNameAt == 1, "team name");
        c.unscaledTime = 1;
        c.FoyerClient();
        c.unscaledTime = 2.99f;
        c.FoyerClient();
        Check(c.names == 2 && c.lobbyNameAt == 3, "foyer name");
        c.unscaledTime = 3;
        c.link = LinkState.Connecting;
        c.TickTeamRoom();
        c.unscaledTime = 33;
        c.FoyerClient();
        Check(c.closed == 0 && c.lobbyHostLostAt == 3, "foyer strict boundary");
        c.TickTeamRoom();
        Check(c.closed == 1 && c.lobbyHostLostAt == 3, "team inclusive boundary");
        c.unscaledTime = 33.1f;
        c.FoyerClient();
        Check(c.closed == 2 && c.lobbyHostLostAt == -1, "foyer timeout");
        c.TickTeamRoom();
        c.link = LinkState.Connected;
        c.TickTeamRoom();
        Check(c.lobbyHostLostAt == -1 && h.lobbyRevision == 2, "reconnected");
        return checks;
    }
}
}
'@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5','/nowarn:0414'
$count = [EtgMultiplayer.LobbyProbe]::Run()
Write-Output "PASS T3-P2-W2-04 src=$($files.Count) private=6 externalWrites=0 ref/out=0 negative=6 holdRevisionDelta=2 C#5=$count"
