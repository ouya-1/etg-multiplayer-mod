#requires -Version 7.0
# #2645: no game assemblies, no on-disk compilation.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../src'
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
    $tick = $members.Where({ $_.Identifier.ValueText -ceq 'TickFoyerLobby' })[0].Body.Statements
    $reset = $members.Where({ $_.Identifier.ValueText -ceq 'ResetFoyerLobby' })[0].Body.Statements
    $calls = $members.Where({ $_.Body }).ForEach({
        $method = $_
        foreach ($match in [regex]::Matches($method.Body.ToString(),'lobbyMembership\.AdvanceRevision\(\);')) {
            $method.Identifier.ValueText
        }
    })
    if (($calls -join ',') -cne ('TryHoldLobbySeat,ClearLobbyHold,ReleaseLobbyHold,ResetLobbyReadiness,' +
        'SetOwnLobbyReady,AcceptLobbyReady,AcceptLobbyName,AcceptFoyerReady,CancelLobbyStart,RequestLobbyStart,' +
        'TickFoyerLobby,TickFoyerLobby,TickFoyerLobby,TickFoyerLobby')) { throw 'revision sites' }
}
$steps = @($reset | ForEach-Object { $_.ToString() } | Where-Object { $_ -like 'lobbyMembership.*' })
if (($steps -join '') -cne ('lobbyMembership.ClearVersion();lobbyMembership.ClearMembers();' +
    'lobbyMembership.ClearPublishedHolds();lobbyMembership.ClearHostLoss();')) { throw 'reset order' }
$client = @($tick | ForEach-Object { $_.ToString() } | Where-Object {
    $_.StartsWith('if (IsClient && !sessionStarted && lobbyEpoch') -or $_.StartsWith('if (IsClient && Time.unscaledTime >= lobbyNameAt') })
if ($client.Count -ne 2) { throw 'client branches' }
$fixture = @"
using System;
$([IO.File]::ReadAllText($core))
namespace EtgMultiplayer {
public sealed class LobbyProbe {
    $($facade -join [Environment]::NewLine)
    $teamTick
    $ready
    void FoyerClient() { $($client -join [Environment]::NewLine) }
    void Reset() { $($steps -join [Environment]::NewLine) }
"@ + @'
    // Only the surrounding engine, peers and presentation are stand-ins.
    public float unscaledTime;
    LobbyProbe Time { get { return this; } }
    LobbyProbe connectionState { get { return this; } }
    enum LinkState { Connected, Connecting }
    LinkState link;
    bool hosting, IsClient, SteamHasLobby = true, sessionStarted = false, lobbyReadyPending;
    const float LobbyReconnectHoldSeconds = 30f;
    float lobbyBroadcastAt;
    uint lobbyRetiredEpoch = 0;
    uint[] lobbyAcknowledgedRequests = new uint[4];
    int teamOwnSlot, mySlot = 1, names, closed, joined;
    byte mask, lobbyHoldMask, lobbyReady, lobbyAcks, lobbyStage;
    bool TeamRoomOpen() { return true; }
    bool TeamHostDisconnected() { return link == LinkState.Connecting; }
    bool SteamIsHostSide() { return true; }
    void SetSteamRoomJoinable(bool open, string where) { joined++; }
    byte ConnectedLobbyMembers() { return mask; }
    string MenuText(string a, string b) { return a; }
    void CloseTeamRoom(string why, bool leave) { closed++; }
    void LeaveMultiplayerToMainMenu() { closed++; }
    void SetLinkError(string why) {}
    void SendOwnLobbyName() { names++; }
    void SendLobbyState() {}
    void UpdateLobbyHolds() {}
    void ResetFoyerRushEntry() {}

    static int checks;
    static void Check(bool ok, string why) {
        checks++;
        if (!ok) throw new Exception(why);
    }
    static bool Fresh(LobbyProbe p) {
        return p.lobbyEpoch == 0 && p.lobbyRevision == 0 && p.lobbyMembers == 0
            && p.lastPublishedLobbyHoldMask == 0 && p.lobbyHostLostAt == -1 && p.lobbyNameAt == 0;
    }
    public static int Run() {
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
        h.ResetLobbyReadiness();
        owner.AdvanceRevision();
        Check(h.lobbyRevision == 4, "release and readiness increments");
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
Write-Output "PASS T3-P2-W2-04 src=$($files.Count) private=6 externalWrites=0 ref/out=0 negative=6 revisionSites=14 C#5=$count"
