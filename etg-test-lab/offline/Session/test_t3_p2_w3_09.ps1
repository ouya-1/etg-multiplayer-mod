#requires -Version 7.0
# #2662. All projections run in memory; no game or network needed.
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '../../../src'
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies $refs -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ReadinessAudit
{
    public static readonly string[] Names = { "lobbyReady", "lobbyAcks", "lobbyStage", "lobbySeconds",
        "lobbyFoyerMask", "lobbyDifficulty", "lobbyDifficultyKnown", "lobbyReadyPending" };

    public static SyntaxNode Parse(string text)
    {
        return CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }

    public static string Tokens(SyntaxNode node)
    {
        return string.Concat(node.DescendantTokens().Select(t => t.Text));
    }

    public static int Violations(SyntaxNode root, bool coreFile, bool writerFile)
    {
        var owner = coreFile ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "LobbyReadinessCore") : null;
        if (owner != null)
        {
            var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
            string[] values = { "byte", "bool", "RunDifficultyRules" };
            if (fields.Any(f => f.Modifiers.ToString() != "private" || !values.Contains(f.Declaration.Type.ToString()))
                || !fields.SelectMany(f => f.Declaration.Variables).Select(v => v.Identifier.ValueText)
                    .OrderBy(n => n).SequenceEqual(Names.OrderBy(n => n))
                || owner.Members.OfType<PropertyDeclarationSyntax>().Any(p => !values.Contains(p.Type.ToString())
                    || p.AccessorList.Accessors.Count != 1 || !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))
                || owner.Members.OfType<MethodDeclarationSyntax>().Any(m => m.ReturnType.ToString() != "void"
                    && m.ReturnType.ToString() != "bool")
                || owner.DescendantTokens().Any(t => t.IsKind(SyntaxKind.RefKeyword) || t.IsKind(SyntaxKind.OutKeyword)))
                throw new Exception("Private storage or read surface");
        }
        int bad = 0;
        foreach (var node in root.DescendantNodes())
        {
            var field = node as FieldDeclarationSyntax;
            if (field != null && field.Parent != owner)
                bad += field.Declaration.Variables.Count(v => Names.Contains(v.Identifier.ValueText));
            var property = node as PropertyDeclarationSyntax;
            if (property != null && Names.Contains(property.Identifier.ValueText)
                && (property.AccessorList == null || property.AccessorList.Accessors.Count != 1
                    || !property.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))) bad++;
            var id = node as IdentifierNameSyntax;
            if (id == null) continue;
            if (id.Identifier.ValueText == "lobbyReadiness" && !writerFile) bad++;
            if (!Names.Contains(id.Identifier.ValueText)) continue;
            // Include writes through the difficulty value (p.lobbyDifficulty.ChallengeMode).
            SyntaxNode expr = id;
            while (expr.Parent is MemberAccessExpressionSyntax || expr.Parent is ParenthesizedExpressionSyntax)
                expr = expr.Parent;
            var arg = expr.Parent as ArgumentSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || expr.Parent is RefExpressionSyntax)
            {
                bad++;
                continue;
            }
            if (owner != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner) continue;
            var op = expr.Parent as AssignmentExpressionSyntax;
            if ((op != null && op.Left == expr) || expr.Parent is PostfixUnaryExpressionSyntax
                || expr.Parent.IsKind(SyntaxKind.PreIncrementExpression)
                || expr.Parent.IsKind(SyntaxKind.PreDecrementExpression)) bad++;
        }
        return bad;
    }
}
'@
$negative = [ReadinessAudit]::Parse(@'
class Bad {
    void F() {
        p.lobbyReady = 1; p.lobbyAcks |= 2; ++lobbyStage; lobbySeconds--;
        Touch(ref p.lobbyFoyerMask, out lobbyReadyPending);
        p.lobbyDifficulty.ChallengeMode = 1; lobbyDifficultyKnown = true;
        var ok = p.lobbyStage; lobbyReadiness.BeginCountdown();
    }
}
'@)
if ($negative.ContainsDiagnostics -or [ReadinessAudit]::Violations($negative,$false,$false) -ne 9) { throw 'Negative control failed' }

$traversal = 'Gameplay/ItemsAndOther/Traversal'
$units = @("$traversal/EtgMultiplayerFoyerLobby.cs",'Session/EtgMultiplayerDifficultyScaling.cs',
    'Session/EtgMultiplayerModSessionFloorBridge.cs','Session/EtgMultiplayerSession.cs',
    "$traversal/EtgMultiplayerLobbyReadinessCore.cs") | ForEach-Object { [IO.Path]::GetFullPath((Join-Path $src $_)) }
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
$ast = @{}
foreach ($f in $files) {
    $root = [ReadinessAudit]::Parse([IO.File]::ReadAllText($f.FullName))
    $writer = $f.FullName -in $units
    if ([ReadinessAudit]::Violations($root,($f.FullName -eq $units[4]),$writer)) { throw "External write/ref/out/owner: $f" }
    if ($writer) {
        if ($root.ContainsDiagnostics) { throw "C#5 syntax: $f" }
        $ast[$f.FullName] = $root
    }
}
if ($ast.Count -ne 5) { throw 'Missing projection input' }
function RequireTokens($unit, $sequence) {
    if (![ReadinessAudit]::Tokens($ast[$units[$unit]]).Contains($sequence)) { throw "Order: $sequence" }
}
RequireTokens 4 'EnterSession(){lobbyStage=0;lobbyAcks=0;lobbyReady=0;lobbySeconds=0;lobbyReadyPending=false;}'
RequireTokens 2 'sessionAuthority.PublishSessionStart();lobbyReadiness.EnterSession();sessionAuthority.ResetLocalFloor();'
RequireTokens 3 'sessionAuthority.AcceptClientEpoch(epoch);lobbyReadiness.EnterSession();sessionAuthority.ResetLocalFloor();'
RequireTokens 3 'ResetLobbyReadiness();if(slot>0)lobbyReadiness.LeaveFoyer(slot);'
RequireTokens 1 'checkpointCodecAndState.RestoreContinuation(rules,migratedFromLegacy);lobbyReadiness.ResumeRun(rules);'
$codec = [ReadinessAudit]::Parse([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerHostCheckpointState.cs')))
$run = [ReadinessAudit]::Parse([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerDifficultyRun.cs')))
if ($codec.ContainsDiagnostics -or $run.ContainsDiagnostics -or
    ![ReadinessAudit]::Tokens($codec).Contains('returnrunFloorDifficulty;') -or
    ![ReadinessAudit]::Tokens($codec).Contains('RestoreContinuation(RunDifficultyRulesrules,boolmigrated){runFloorDifficulty.RestoreContinuation(rules,migrated);}') -or
    ![ReadinessAudit]::Tokens($run).Contains('RestoreContinuation(RunDifficultyRulesrules,boolmigratedFromLegacy){ClearPendingFloor();RestoreRun(rules);LegacyContinuationMigrated=migratedFromLegacy;HasLockedFloor=false;}')) {
    throw 'continuation must clear pending and locked-floor state before readiness publication'
}
RequireTokens 0 'lobbyMembership.ReleaseExpiredSeat(slot);lobbyReadiness.LeaveFoyer(slot);'
RequireTokens 0 'ResetFoyerRushEntry();lobbyReadiness.InvalidateReadiness();lobbyMembership.AdvanceRevision();'
RequireTokens 0 'lobbyReadiness.AcceptHostSnapshot(packet[16],packet[17],packet[18],packet[19]);'
RequireTokens 0 'lobbyReadiness.ApplyHostEdit(savedDifficulty);lobbyConfigRevision=savedConfigRevision;lobbyReadiness.ConfirmRestoredRules();'
RequireTokens 0 ('lobbyReadiness.ClearFoyerSeats();lobbyMembership.ClearMembers();lobbyRuleSnapshot.ResetForLobby();' +
    'lobbyReadiness.ForgetDifficulty();lobbyConfigRevision=0;lobbyConflictMask=0;lobbyReturning=false;lobbyReadiness.RetireReadyRequest();')
RequireTokens 0 'ResetForLobby(){lobbyRules=FoyerLobbyRules.DefaultRules;}'
RequireTokens 0 'privatereadonlyLobbyReadinessCorelobbyReadiness=newLobbyReadinessCore();'
$facade = $ast[$units[0]].Members[0].Members[0].Members.Where({
    $_.Identifier.ValueText -cin [ReadinessAudit]::Names -or ($_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'lobbyReadiness')
})
if ($facade.Count -ne 9) { throw 'Missing getter' }
foreach ($name in [ReadinessAudit]::Names) {
    RequireTokens 0 ($name + '{get{returnlobbyReadiness.' + $name.Substring(5) + ';}}')
}

# Include the membership boundary too: the old W2 projection did not include the readiness owner.
$members = $ast[$units[0]].Members[0].Members[0].Members
$reset = $members.Where({ $_.Identifier.ValueText -ceq 'ResetLobbyReadiness' })
$membership = $members.Where({ $_.Declaration -and $_.Declaration.Variables[0].Identifier.ValueText -ceq 'lobbyMembership' })
if ($reset.Count -ne 1 -or $membership.Count -ne 1) { throw 'Missing reset boundary' }
$fixture = @"
using System;
$([IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerDifficultyRules.cs')))
$([IO.File]::ReadAllText($units[4]))
$([IO.File]::ReadAllText((Join-Path $src "$traversal/EtgMultiplayerFoyerLobbyMembershipCore.cs")))
namespace EtgMultiplayer {
public sealed class ReadinessProbe {
    $($facade -join [Environment]::NewLine)
    $($membership[0])
    $($reset[0])
"@ + @'
    bool SteamHasLobby = true;
    uint[] lobbyAcknowledgedRequests = { 11, 12, 13, 14 };
    float lobbyBroadcastAt = 5;
    int calls;
    void SetSteamRoomJoinable(bool open, string phase)
    {
        Check(open && phase == "lobby" && lobbyStage == 2 && calls == 0, "reopen before reset");
        calls++;
    }
    void ResetFoyerRushEntry()
    {
        Check(calls == 1 && lobbyStage == 2 && lobbyMembership.Revision == 0, "rush reset before invalidation");
        calls++;
    }

    static int checks;
    static void Check(bool pass, string step)
    {
        checks++;
        if (!pass) throw new Exception(step);
    }

    bool Fresh()
    {
        return lobbyStage == 0 && lobbyAcks == 0 && lobbyReady == 0 && lobbyFoyerMask == 0
            && lobbySeconds == 0 && !lobbyReadyPending && !lobbyDifficultyKnown
            && lobbyDifficulty.Equals(RunDifficultyRules.CreateNormal());
    }

    public static int Run()
    {
        var host = new ReadinessProbe();
        var client = new ReadinessProbe();
        var core = host.lobbyReadiness;
        Check(host.Fresh() && client.Fresh() && core != client.lobbyReadiness, "defaults and isolation");
        var hard = RunDifficultyRules.CreateHard();
        core.ApplyHostEdit(hard);
        Check(!host.lobbyDifficultyKnown && host.lobbyDifficulty.Equals(hard), "edit preserves unknown");
        core.ConfirmRestoredRules();
        Check(host.lobbyDifficultyKnown, "confirm after revision");
        core.OpenHostFoyer();
        Check(host.lobbyFoyerMask == 1, "host epoch");
        core.EnterFoyer(2);
        core.EnterFoyer(8);
        core.EnterFoyer(1);
        Check(host.lobbyFoyerMask == 11, "additive foyer");
        core.ApplyReadyVote(1, true);
        core.ApplyReadyVote(2, true);
        core.ApplyReadyVote(8, true);
        core.ApplyReadyVote(1, false);
        Check(host.lobbyReady == 10, "host unready");
        core.ApplyReadyVote(2, false);
        Check(host.lobbyReady == 8, "peer unready");
        Check(!core.RevokeConflicts(2) && core.RevokeConflicts(8) && host.lobbyReady == 0, "conflict changes");
        Check(core.ReconcileAssembly(11) && !core.ReconcileAssembly(11) && host.lobbyReady == 11, "assembly changes");
        core.BeginPreparation();
        Check(host.lobbyStage == 1 && host.lobbyAcks == 1, "host ready to depart");
        core.AcknowledgePreparation(1);
        core.AcknowledgePreparation(3);
        core.AcknowledgePreparation(3);
        Check(host.lobbyAcks == 11 && host.lobbyStage == 1, "idempotent ack");
        core.BeginCountdown();
        Check(host.lobbyStage == 2 && host.lobbyAcks == 11, "countdown");
        core.CancelDeparture();
        Check(host.lobbyStage == 0 && host.lobbyAcks == 0 && host.lobbyReady == 11, "cancel preserves votes");
        Check(client.Fresh(), "host operations isolated");
        core.LeaveFoyer(1);
        Check(host.lobbyFoyerMask == 9 && host.lobbyReady == 11, "seat only");
        core.RetainMembers(3);
        Check(host.lobbyFoyerMask == 1, "members only");
        core.RequestReadyChange();
        core.BeginPreparation();
        core.AcceptHostSnapshot(13, 2, 3, 15);
        Check(host.lobbyReady == 13 && host.lobbyStage == 2 && host.lobbySeconds == 3 && host.lobbyFoyerMask == 15
            && host.lobbyAcks == 1 && host.lobbyReadyPending, "snapshot independent of pending and acks");
        host.ResetLobbyReadiness();
        Check(host.calls == 2 && host.lobbyMembership.Revision == 1 && host.lobbyBroadcastAt == 0
            && Array.TrueForAll(host.lobbyAcknowledgedRequests, delegate(uint id) { return id == 0; }),
            "membership revision and request cleanup");
        Check(host.lobbyReady == 0 && host.lobbyAcks == 0 && host.lobbyStage == 0 && !host.lobbyReadyPending
            && host.lobbyFoyerMask == 15 && host.lobbySeconds == 3, "ordinary invalidation");
        core.BeginPreparation();
        core.RequestReadyChange();
        core.AcceptHostSnapshot(7, 2, 2, 7);
        core.EnterSession();
        Check(host.lobbyStage == 0 && host.lobbyAcks == 0 && host.lobbyReady == 0 && host.lobbySeconds == 0
            && !host.lobbyReadyPending && host.lobbyFoyerMask == 7 && host.lobbyDifficultyKnown
            && host.lobbyDifficulty.Equals(hard), "session reset preserves foyer and difficulty");
        core.AcceptHostSnapshot(7, 2, 3, 7);
        core.RequestReadyChange();
        core.LeaveForRuleEdit();
        Check(!host.lobbyReadyPending && host.lobbyFoyerMask == 0 && host.lobbyReady == 7, "rule menu");
        core.BeginPreparation();
        core.RequestReadyChange();
        core.EnterFoyer(8);
        core.ClearFoyerSeats();
        Check(host.lobbyReady == 0 && host.lobbyAcks == 0 && host.lobbyStage == 0 && host.lobbyFoyerMask == 0
            && host.lobbyReadyPending && host.lobbyDifficultyKnown && host.lobbySeconds == 3, "reset seats first");
        core.ForgetDifficulty();
        Check(!host.lobbyDifficultyKnown && host.lobbyDifficulty.Equals(RunDifficultyRules.CreateNormal())
            && host.lobbyReadyPending, "reset rules next");
        core.RetireReadyRequest();
        Check(!host.lobbyReadyPending && host.lobbySeconds == 3, "pending last; sample survives foyer reset");
        var clientCore = client.lobbyReadiness;
        clientCore.AcceptDifficulty(hard);
        Check(client.lobbyDifficultyKnown && client.lobbyDifficulty.Equals(hard), "authoritative rules");
        var run = RunDifficultyRules.CreateHell();
        run.ActiveFloorPlayerCount = 4;
        clientCore.ResumeRun(run);
        Check(client.lobbyDifficulty.Equals(RunDifficultyRules.CreateHell()) && client.lobbyDifficultyKnown
            && run.ActiveFloorPlayerCount == 4, "continuation zeroes only the lobby copy");
        var copy = client.lobbyDifficulty;
        copy.ChallengeMode = 2;
        Check(client.lobbyDifficulty.ChallengeMode == 0 && copy.ChallengeMode == 2 && !host.lobbyDifficultyKnown,
            "struct query does not escape");
        return checks;
    }
}
}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
$count = [EtgMultiplayer.ReadinessProbe]::Run()
Write-Output "PASS T3-P2-W3-09 src=$($files.Count) private=8 getters=8 externalWrites=0 ref/out=0 mutableEscapes=0 negative=9 C#5=$count"
