#requires -Version 7
# Offline: audit all source and execute the actual core, rules and state getters in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$economy = Join-Path $src 'Gameplay/ItemsAndOther/Economy'
$owner = Join-Path $economy 'EtgMultiplayerCoinIncomeProgressCore.cs'
$state = Join-Path $economy 'EtgMultiplayerCurrencyState.cs'
$refs = @('System.Linq','System.Collections.Immutable','System.Runtime',
    [Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class CoinProgressAudit
{
    static readonly string[] fields = "coinBaselineRequestAt,coinClaimStarved,coinSpawnResendAfter,coinTerminalCapacityHolds,hostDeferredPersonalCurrency,incomeAppliedDelta,incomeDeliveriesRetired,incomePendingNotReady,incomePersistAttempts,incomePersistInFlight,incomePersistPending,incomeProtocolErrors,incomeRecoverRequired,incomeStaleBranchRejects,metaGhostTouches,minUnadoptedCoinToken,nextCoinAnnounceToken,persistCommitSeq,persistCumulative".Split(',');

    static SyntaxNode Parse(string code)
    {
        return CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }

    public static string Leak(string code, bool owner, bool state)
    {
        foreach (var t in Parse(code).DescendantTokens())
        {
            if (!t.IsKind(SyntaxKind.IdentifierToken) || !fields.Contains(t.ValueText)) continue;
            var type = t.Parent.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (owner && type != null && type.Identifier.ValueText == "CoinIncomeProgressCore") continue;
            // Reconnect and journal code may read these two getter-only projections.
            if (t.ValueText != "incomePersistPending" && t.ValueText != "incomePersistAttempts") return t.ValueText;
            var prop = t.Parent as PropertyDeclarationSyntax;
            if (state && prop != null && prop.AccessorList != null && prop.AccessorList.Accessors.Count == 1 &&
                prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) continue;
            if (!(t.Parent is IdentifierNameSyntax)) return t.ValueText;
            SyntaxNode n = t.Parent;
            while (n.Parent is ParenthesizedExpressionSyntax || n.Parent is MemberAccessExpressionSyntax) n = n.Parent;
            var arg = n.Parent as ArgumentSyntax;
            var assign = n.Parent as AssignmentExpressionSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || (assign != null && assign.Left == n) ||
                n.Parent is PostfixUnaryExpressionSyntax || n.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                n.Parent.IsKind(SyntaxKind.PreDecrementExpression)) return t.ValueText;
        }
        return null;
    }

    static string Method(string source, string name)
    {
        var method = Parse(source).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
        return string.Concat(method.Body.DescendantTokens().Select(t => t.Text));
    }

    public static string Projection(string core, string state, string currency, string baseline, string port, string persistence)
    {
        var type = Parse(core).DescendantNodes().OfType<ClassDeclarationSyntax>().Single();
        var storage = type.Members.OfType<FieldDeclarationSyntax>().ToArray();
        if (storage.Length != fields.Length || storage.Any(f => !f.Modifiers.Any(SyntaxKind.PrivateKeyword)
            || f.Modifiers.Any(SyntaxKind.StaticKeyword)) ||
            !fields.All(n => storage.Count(f => f.Declaration.Variables.Single().Identifier.ValueText == n) == 1))
            throw new Exception("expected 19 private instance fields");
        var reset = "currencyState.coinIncomeProgress.ResetPersistWork();currencyState.incomeBaselinePersistence.MakePersistDue();";
        if (Method(core, "ResetPersistWork") != "{incomePersistPending=false;incomePersistInFlight=false;incomePersistAttempts=0;}" ||
            Method(core, "ClearContinuationWatermark") != "{persistCommitSeq=0;persistCumulative=0;}" ||
            !Method(currency,"ResetIncomeState").Contains(reset + "currencyState.coinIncomeProgress.ResetBaselineRequest();") ||
            Method(currency,"ResetIncomeState").Contains("ClearContinuationWatermark") ||
            !Method(baseline,"AdoptIncomeContinuation").Contains("port.WaitRecoveryWrite();port.Progress.ResetPersistWork();port.Persistence.MakePersistDue();port.Progress.ClearContinuationWatermark();port.ResetLedger(branch,commitSeq,cumulative);") ||
            !Method(port,"WaitRecoveryWrite").Contains("p.WaitForIncomeRecoveryWrite();") ||
            !Method(port,"ResetLedger").Contains("p.currencyState.incomeLedger.Reset(branch);p.currencyState.incomeLedger.CommitSeq=seq;p.currencyState.incomeLedger.TotalCommitted=total;") ||
            Method(persistence,"MakePersistDue") != "{incomePersistAt=0f;}")
            throw new Exception("persistence order or reset scope changed");
        var members = Parse(state).DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "EtgMultiplayerCurrencyState").Members;
        return string.Join("\n", members.Where(m => m.ToString().Contains("coinIncomeProgress")).Select(m => m.ToString()));
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' -Force)
foreach ($f in $files) {
    $leak = [CoinProgressAudit]::Leak([IO.File]::ReadAllText($f.FullName), $f.FullName -eq $owner, $f.FullName -eq $state)
    if ($leak) { throw "External access $leak in $f" }
}
$bad = @('s.nextCoinAnnounceToken++;','s.incomePersistPending = false;', '++s.incomePersistAttempts;',
    's.incomeAppliedDelta += 2;', 'F(ref s.incomePersistPending);','F(out s.incomePersistAttempts);')
foreach ($statement in $bad) {
    if (![CoinProgressAudit]::Leak("class X { void M(){ $statement } }", $false, $false)) { throw "Missed $statement" }
}
function ReadEconomy($suffix) { [IO.File]::ReadAllText((Join-Path $economy "EtgMultiplayer$suffix.cs")) }
$core = [IO.File]::ReadAllText($owner)
$members = [CoinProgressAudit]::Projection($core, [IO.File]::ReadAllText($state), (ReadEconomy Currency), (ReadEconomy CurrencyBaseline), ([IO.File]::ReadAllText((Join-Path $src 'World/EtgMultiplayerShopStealable.cs'))), (ReadEconomy IncomeBaselinePersistenceCore))
$fixture = @'
namespace EtgMultiplayer
{
    internal sealed partial class EtgMultiplayerCurrencyState
    {
        // PROJECT
    }

    public static class CoinProgressTest
    {
        static int passed;
        static void Check(bool ok, string message)
        {
            if (!ok) throw new Exception(message);
            passed++;
        }

        static void Defaults(CoinIncomeProgressCore p)
        {
            Check(p.NextCoinAnnounceToken == 1 && p.MinUnadoptedCoinToken == 0, "tokens");
            Check(!p.IncomePersistPending && !p.IncomePersistInFlight && p.IncomePersistAttempts == 0, "work");
            Check(p.PersistCommitSeq == 0 && p.PersistCumulative == 0, "watermark");
            Check(p.CoinBaselineRequestAt == 0 && p.CoinSpawnResendAfter == 0 && p.HostDeferredPersonalCurrency == 0, "cursors");
            Counters(p, 0);
        }

        static void Counters(CoinIncomeProgressCore p, int n)
        {
            Check(p.CoinClaimStarved == n && p.CoinTerminalCapacityHolds == n && p.IncomeAppliedDelta == n * 5000000000L &&
                p.IncomeDeliveriesRetired == n && p.IncomePendingNotReady == n && p.IncomeProtocolErrors == n &&
                p.IncomeRecoverRequired == n && p.IncomeStaleBranchRejects == n && p.MetaGhostTouches == n, "counters");
        }

        public static int Run()
        {
            var a = new EtgMultiplayerCurrencyState();
            var b = new EtgMultiplayerCurrencyState();
            var p = a.coinIncomeProgress;
            Defaults(p);
            Check(p.TakeAnnounceToken() == 1 && p.TakeAnnounceToken() == 2, "first two tokens");
            uint last = PersonalCoinRules.SequenceMask - 1u;
            for (uint i = 3; i <= last; i++)
                if (p.TakeAnnounceToken() != i) throw new Exception("ring");
            Check(p.NextCoinAnnounceToken == 1 && p.TakeAnnounceToken() == 1, "skip mask and zero");
            p.TrackUnadopted(1);
            p.TrackUnadopted(last);
            p.TrackUnadopted(2);
            Check(p.MinUnadoptedCoinToken == last, "ring minimum");
            p.FinishUnadoptedScan(2);
            Check(p.MinUnadoptedCoinToken == 2, "recompute");
            p.ClearUnadopted();
            Check(p.NextCoinAnnounceToken == 2 && p.MinUnadoptedCoinToken == 0, "clear minimum only");
            p.TrackUnadopted(1);
            p.ResetFloorAnnounces();
            Check(p.NextCoinAnnounceToken == 1 && p.MinUnadoptedCoinToken == 0, "floor");
            Check(p.TryRequestBaseline(0f, 2f) && !p.TryRequestBaseline(1f, 2f) && p.TryRequestBaseline(2f, 2f), "timer");
            p.DeferBaselineRequest(6f);
            p.DeferBaselineRequest(5f);
            p.AdvanceSpawnResend(31);
            p.DeferPersonalCurrency(4);
            p.DeferPersonalCurrency(9);
            Check(p.CoinBaselineRequestAt == 6f && p.CoinSpawnResendAfter == 31 && p.HostDeferredPersonalCurrency == 13, "cursors");
            for (int i = 0; i < 2; i++)
            {
                p.RecordClaimStarved(); p.RecordCapacityHold(); p.RecordAppliedDelta(5000000000L);
                p.RecordDeliveryRetired(); p.RecordPendingNotReady(); p.RecordProtocolError();
                p.RecordRecoveryRequired(); p.RecordStaleBranch(); p.RecordMetaGhostTouch();
            }
            p.CaptureWatermark(17, 32);
            p.QueuePersist();
            Check(a.incomePersistPending && !p.IncomePersistInFlight, "queue");
            p.BeginPersist();
            Check(!a.incomePersistPending && p.IncomePersistInFlight, "begin");
            p.EndPersist();
            p.RecordPersistFailure();
            p.RecordPersistFailure();
            p.QueuePersist();
            Check(a.incomePersistAttempts == 2 && a.incomePersistPending && !p.IncomePersistInFlight, "retry");
            p.RecordPersistSuccess();
            p.ReconcilePersist(17,17,32,32);
            Check(!a.incomePersistPending && a.incomePersistAttempts == 0, "clean");
            p.ReconcilePersist(18,17,32,32);
            Check(a.incomePersistPending, "new commit");
            p.ReconcilePersist(17,17,34,32);
            Check(a.incomePersistPending, "new earnings");
            p.RecordPersistFailure();
            p.BeginPersist();
            p.QueuePersist();
            Check(a.incomePersistPending && p.IncomePersistInFlight && a.incomePersistAttempts == 1, "coalescing");
            Defaults(b.coinIncomeProgress);
            p.ResetPersistWork();
            Check(!a.incomePersistPending && !p.IncomePersistInFlight && a.incomePersistAttempts == 0, "reset");
            Check(p.PersistCommitSeq == 17 && p.PersistCumulative == 32, "retain watermark");
            p.ClearContinuationWatermark();
            Check(p.PersistCommitSeq == 0 && p.PersistCumulative == 0, "continuation");
            p.ResetBaselineRequest();
            p.ResetSpawnResend();
            p.ClearDeferredCurrency();
            Check(p.CoinBaselineRequestAt == 0 && p.CoinSpawnResendAfter == 0 && p.HostDeferredPersonalCurrency == 0, "cleared");
            Counters(p, 2);
            return passed;
        }
    }
}
'@
$code = (ReadEconomy PersonalCoinRules) + "`n" + (ReadEconomy CoinAnnounceRingRules) + "`n" + $core + "`n" + $fixture.Replace('// PROJECT',$members)
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.CoinProgressTest]::Run()
"PASS T3-P2-W3-03 sources=$($files.Count) private=19 externalWrites=0 refOut=0 negative=$($bad.Count) C#5=$count resetOrder=PASS"
