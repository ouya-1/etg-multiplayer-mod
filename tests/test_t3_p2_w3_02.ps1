#requires -Version 7.0
# #2655. No assemblies on disk, no game dependencies.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
$refs = $libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class ActiveLedgerAudit
{
    static readonly HashSet<string> targets = new HashSet<string>(
        "activeItemDamageCreditAmount,activeItemDamageCreditAppliedTotal,activeItemDamageCreditEvents,activeItemFairyGrants,activeItemReservedHeal,activeItemRetryCursor,activeItemRoomObjectRefused,activeItemRopeRule,activeItemStrikeSuppressed,activeItemSummonLive,activeItemUseInFlightBatch,activeItemUseInvalid,activeItemUseLast,activeItemUseLastAccepted,activeItemUseOrdinal,damageCreditAppliedGeneration,damageCreditAppliedSequence,damageCreditAppliedTotal,damageCreditDirtySlots,hostCheeseLastEatAudioAt,lastActiveItemRequestPacket,pendingEscapeFrom,pendingEscapeTo,pendingRoomObjectCell,pendingRopeFrom,pendingRopeTo,pendingSummonPrefab,pendingSummonRoom".Split(','));
    public static readonly HashSet<string> Fields = new HashSet<string>();
    public static readonly List<string> Facade = new List<string>();
    public static string Reset;
    public static string Bind;
    public static string Recover;
    public static string ReserveMethod, CaptureMethod;
    static string Tokens(SyntaxNode n) { return String.Concat(n.DescendantTokens().Select(t => t.Text)); }

    static bool Mutable(TypeSyntax type)
    {
        return type is ArrayTypeSyntax || type.ToString().Contains("List<") || type.ToString().Contains("Dictionary<");
    }

    static string Projection(MethodDeclarationSyntax m, string order)
    {
        string prefix = "activeEffectsState.activeUseLedger.";
        string[] steps = m.Body.Statements.Select(s => s.ToString()).Where(s => s.StartsWith(prefix)).ToArray();
        if (String.Join(",", steps.Select(s => s.Substring(prefix.Length).Split('(')[0])) != order)
            throw new Exception(m.Identifier.ValueText + " ledger order");
        return String.Join("\n",steps);
    }

    public static int Check(string text, string file, bool checkSyntax)
    {
        var root = CSharpSyntaxTree.ParseText(text, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
        if (checkSyntax && root.ContainsDiagnostics) throw new Exception(file + " C#5: " + root.GetDiagnostics().First());
        var owner = file == "EtgMultiplayerActiveUseLedgerCore.cs"
            ? root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "ActiveUseLedgerCore") : null;
        bool state = file == "EtgMultiplayerActiveEffectsState.cs";
        // The serialized ordinal is not the live ledger. Identify the actual DTO and its
        // explicit wire view; never exempt a whole file or an arbitrary variable named journal.
        var dto = file == "EtgMultiplayerRecoveryCompletion.cs" ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "ClientRecoveryJournal" && c.Parent is ClassDeclarationSyntax
                && ((ClassDeclarationSyntax)c.Parent).Identifier.ValueText == "EtgMultiplayerPlugin") : null;
        var codec = file == "EtgMultiplayerRecoveryJournal.cs" ? root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Single(c => c.Identifier.ValueText == "ClientJournalCodecPolicy" && c.Parent is NamespaceDeclarationSyntax
                && ((NamespaceDeclarationSyntax)c.Parent).Name.ToString() == "EtgMultiplayer") : null;
        var dtoOrdinal = dto == null ? null : dto.Members.OfType<PropertyDeclarationSyntax>()
            .Single(p => p.Identifier.ValueText == "activeItemUseOrdinal");
        var wireOrdinal = codec == null ? null : codec.Members.OfType<InterfaceDeclarationSyntax>()
            .Single(i => i.Identifier.ValueText == "IWire").Members.OfType<PropertyDeclarationSyntax>()
            .Single(p => p.Identifier.ValueText == "activeItemUseOrdinal");
        int errors = 0;
        if (dto != null)
        {
            var stored = dto.Members.OfType<FieldDeclarationSyntax>()
                .Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == "activeItemUseOrdinal"));
            if (stored.Declaration.Type.ToString() != "uint" || stored.Modifiers.Any(SyntaxKind.StaticKeyword)
                || Tokens(dtoOrdinal) != "uintClientJournalCodecPolicy.IWire.activeItemUseOrdinal{get{returnactiveItemUseOrdinal;}set{activeItemUseOrdinal=value;}}")
                errors++;
            CaptureMethod = ((ClassDeclarationSyntax)dto.Parent).Members.OfType<MethodDeclarationSyntax>()
                .Single(m => m.Identifier.ValueText == "CaptureActiveItemOrdinalReservation").ToString();
        }
        if (codec != null)
        {
            if (Tokens(wireOrdinal) != "uintactiveItemUseOrdinal{get;set;}") errors++;
            ReserveMethod = codec.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "Reserve").ToString();
        }
        foreach (var node in root.DescendantNodes())
        {
            var f = node as FieldDeclarationSyntax;
            if (f != null)
            {
                foreach (var v in f.Declaration.Variables)
                {
                    string key = v.Identifier.ValueText;
                    if (state && key == "activeUseLedger") Facade.Add(f.ToString());
                    if (!targets.Contains(key)) continue;
                    // The serialized DTO has a distinct ordinal with the same spelling.
                    if (f.Parent == dto && key == "activeItemUseOrdinal" && f.Declaration.Type.ToString() == "uint") continue;
                    if (f.Parent != owner || !f.Modifiers.Any(SyntaxKind.PrivateKeyword)
                        || f.Modifiers.Any(SyntaxKind.StaticKeyword) || !Fields.Add(key)) errors++;
                }
            }
            var p = node as PropertyDeclarationSyntax;
            if (p != null && p != dtoOrdinal && p != wireOrdinal && targets.Contains(p.Identifier.ValueText))
            {
                if (!state || Mutable(p.Type) || p.AccessorList == null || p.AccessorList.Accessors.Count != 1
                    || !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)
                    || !p.ToString().Contains("return activeUseLedger.")) errors++;
                else Facade.Add(p.ToString());
            }
            var m = node as MethodDeclarationSyntax;
            if (owner != null && node.Parent == owner &&
                ((m != null && Mutable(m.ReturnType)) || (p != null && Mutable(p.Type)))) errors++;
            if (m != null && file == "EtgMultiplayerActiveEffects.cs")
            {
                switch(m.Identifier.ValueText)
                {
                    case "ClearActiveItemState":
                        Reset = Projection(m, "EndBatch,ReleaseHeal,ResetRetries,ClearFairies,ClearUse,ClearAcceptance,ClearEscape,ClearSummon,ClearRoomObject,ResetRope,ClearCreditQueue,ResetCredit,BeginSummonCount");
                        string first = String.Join("|",m.Body.Statements.Take(6).Select(x => x.ToString()));
                        if (first != "activeEffectsState.activeUseLedger.EndBatch();|PendingActiveUseBatch.armed.Clear();|activeEffectsState.activeUseLedger.ReleaseHeal();|activeEffectsState.activeItemResendTrace.ResetCursor();|activeEffectsState.activeUseLedger.ResetRetries();|activeEffectsState.activeUseLedger.ClearFairies();") errors++;
                        break;
                    case "ClearLocalActiveItemBinding":
                        Bind = Projection(m, "EndBatch,ResetRetries,ClearFairies,ForgetRequest,RebindOrdinal"); break;
                    case "RestoreActiveItemOrdinal":
                        Recover = Projection(m, "EndBatch,ClearFairies,RestoreOrdinal"); break;
                }
            }
            var id = node as IdentifierNameSyntax;
            if (id == null || !targets.Contains(id.Identifier.ValueText)) continue;
            // The getter/setter above must match exactly, including their receiver and value.
            if (dtoOrdinal != null && id.Ancestors().Contains(dtoOrdinal)) continue;
            SyntaxNode expr = id;
            var access = id.Parent as MemberAccessExpressionSyntax;
            if (access != null && access.Name == id)
                expr = access;
            while (expr.Parent is ParenthesizedExpressionSyntax ||
                (expr.Parent is ElementAccessExpressionSyntax && ((ElementAccessExpressionSyntax)expr.Parent).Expression == expr))
                expr = expr.Parent;
            var arg = expr.Parent as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { errors++; continue; }
            if (owner != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner) continue;
            var assign = expr.Parent as AssignmentExpressionSyntax;
            if (assign != null && assign.Left == expr && id.Identifier.ValueText == "activeItemUseOrdinal")
            {
                var method = id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                if (dto != null && method != null && method.Parent == dto.Parent && method.Identifier.ValueText == "CaptureClientJournal"
                    && Tokens(assign) == "journal.activeItemUseOrdinal=CaptureActiveItemOrdinalReservation()") continue;
                if (codec != null && method != null && method.Parent == codec && method.Identifier.ValueText == "Decode"
                    && Tokens(assign) == "journal.activeItemUseOrdinal=reader.ReadUInt32()") continue;
            }
            if ((assign != null && assign.Left == expr) || expr.Parent is PostfixUnaryExpressionSyntax ||
                expr.Parent.IsKind(SyntaxKind.PreIncrementExpression) || expr.Parent.IsKind(SyntaxKind.PreDecrementExpression)) errors++;
        }
        return errors;
    }
}
'@
$bad = @'
class Invalid { void M() {
    obj.activeItemUseOrdinal = 4u; obj.damageCreditDirtySlots |= 1;
    ++obj.activeItemRetryCursor; obj.activeItemFairyGrants--;
    F(ref obj.pendingEscapeTo, out obj.pendingSummonPrefab);
    obj.lastActiveItemRequestPacket[0] = 7;
    var read = obj.damageCreditAppliedSequence;
} }
'@
if ([ActiveLedgerAudit]::Check($bad,'invalid.cs',$true) -ne 7) { throw 'External write / ref / out negative controls' }
$owned = @('EtgMultiplayerActiveEffectsState.cs',
    'EtgMultiplayerTrailsGoopCollisionFx.cs',
    'EtgMultiplayerActiveEffectAuthority.cs',
    'EtgMultiplayerActiveEffectFeedback.cs',
    'EtgMultiplayerActiveEffectNativeHooks.cs',
    'EtgMultiplayerActiveEffects.cs',
    'EtgMultiplayerActiveEffectWorld.cs',
    'EtgMultiplayerActiveShield.cs',
    'EtgMultiplayerActiveEffectProtocol.cs',
    'EtgMultiplayerMidRunJoin.cs',
    'EtgMultiplayerRecoveryCommit.cs',
    'EtgMultiplayerRecoveryCompletion.cs',
    'EtgMultiplayerRecoveryJournal.cs',
    'EtgMultiplayerRoomDamageControlSummons.cs',
    'EtgMultiplayerActiveUseLedgerCore.cs')
$dtoMutations = @(
    @('EtgMultiplayerRecoveryCompletion.cs','set { activeItemUseOrdinal = value; }','set { activeItemUseOrdinal++; }'),
    @('EtgMultiplayerRecoveryCompletion.cs','journal.activeItemUseOrdinal = CaptureActiveItemOrdinalReservation();','activeEffectsState.activeItemUseOrdinal = CaptureActiveItemOrdinalReservation();'),
    @('EtgMultiplayerRecoveryJournal.cs','journal.activeItemUseOrdinal = reader.ReadUInt32();','journal.activeItemUseOrdinal++;')
)
foreach ($case in $dtoMutations) {
    $source = [IO.File]::ReadAllText((Join-Path $src "Session/$($case[0])"))
    if (!$source.Contains($case[1]) -or ![ActiveLedgerAudit]::Check($source.Replace($case[1], $case[2]), $case[0], $true)) {
        throw "Missed journal boundary mutation: $($case[2])"
    }
}
# Collect the runtime projection from unmodified product source after the negative controls.
$files = @(Get-ChildItem -LiteralPath $src -Filter '*.cs' -File -Recurse -Force)
foreach ($file in $files) {
    $text = [IO.File]::ReadAllText($file.FullName)
    if ([ActiveLedgerAudit]::Check($text,$file.Name,($file.Name -in $owned))) { throw "Ledger violation: $file" }
    if ($file.Name -eq 'EtgMultiplayerActiveUseLedgerCore.cs') { $core = $text }
}
if ([ActiveLedgerAudit]::Fields.Count -ne 28 -or [ActiveLedgerAudit]::Facade.Count -ne 28) { throw 'Private fields/getter projection' }
$projection = @"
$core
namespace Dungeonator { internal class RoomHandler {} }
namespace UnityEngine { internal class GameObject {} internal struct Vector2 {} }
namespace EtgMultiplayer {
    internal class HealPlayerItem {}
    internal static class ClientJournalCodecPolicy { $([ActiveLedgerAudit]::ReserveMethod) }
    internal class EtgMultiplayerPlugin {
        internal class PendingActiveUseBatch {}
        readonly EtgMultiplayerActiveEffectsState activeEffectsState;
        readonly uint durable;
        internal EtgMultiplayerPlugin(EtgMultiplayerActiveEffectsState state, uint saved) { activeEffectsState = state; durable = saved; }
        uint DurableActiveItemOrdinal() { return durable; }
        $([ActiveLedgerAudit]::CaptureMethod)
        internal uint Capture() { return CaptureActiveItemOrdinalReservation(); }
    }
    internal class EtgMultiplayerActiveEffectsState {
        $([ActiveLedgerAudit]::Facade -join [Environment]::NewLine)
    }
    public static class ActiveLedgerProbe {
        static void Reset(EtgMultiplayerActiveEffectsState activeEffectsState) {
            $([ActiveLedgerAudit]::Reset)
        }
        static void Bind(EtgMultiplayerActiveEffectsState activeEffectsState, bool wireChanged, bool resetOrdinal, bool clientRecoveryRequired) {
            $([ActiveLedgerAudit]::Bind)
        }
        static void Recover(EtgMultiplayerActiveEffectsState activeEffectsState, uint reservedThrough) {
            $([ActiveLedgerAudit]::Recover)
        }
        static int checks;
        static void Check(bool ok, string name) {
            if (!ok) throw new Exception(name);
            checks++;
        }
        static byte[] Packet(ActiveUseLedgerCore c) {
            return (byte[])typeof(ActiveUseLedgerCore).GetField("lastActiveItemRequestPacket",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(c);
        }
        static void Empty(EtgMultiplayerActiveEffectsState s) {
            Check(s.activeItemUseInFlightBatch == null && s.activeItemReservedHeal == null &&
                s.activeItemRetryCursor == 0 && s.activeItemFairyGrants == 0, "pending use");
            Check(s.pendingEscapeFrom == null && s.pendingEscapeTo == null && s.pendingSummonRoom == null &&
                s.pendingSummonPrefab == null && !s.pendingRoomObjectCell.HasValue &&
                s.pendingRopeFrom == null && s.pendingRopeTo == null, "pending world");
            Check(s.activeItemUseLast == "none" && s.activeItemUseLastAccepted == "none" &&
                s.activeItemRopeRule == "none" && s.activeItemSummonLive == 0, "diagnostics");
            Check(s.damageCreditAppliedGeneration == 0 && s.damageCreditAppliedSequence == 0 &&
                s.damageCreditAppliedTotal == 0 && s.activeItemDamageCreditAppliedTotal == 0 &&
                s.activeItemDamageCreditEvents == 0 && s.activeItemDamageCreditAmount == 0 &&
                s.damageCreditDirtySlots == 0, "empty credit");
        }
        public static int Run() {
            var saved = new EtgMultiplayerActiveEffectsState();
            saved.activeUseLedger.RestoreOrdinal(100);
            Check(new EtgMultiplayerPlugin(saved,132).Capture() == 228, "reserve at 32");
            Check(new EtgMultiplayerPlugin(saved,133).Capture() == 133, "retain beyond 32");
            saved.activeUseLedger.RestoreOrdinal(uint.MaxValue - 4);
            Check(new EtgMultiplayerPlugin(saved,0).Capture() == uint.MaxValue, "reserve saturates");
            var a = new EtgMultiplayerActiveEffectsState();
            var b = new EtgMultiplayerActiveEffectsState();
            var c = a.activeUseLedger;
            Empty(a);
            Check(a.activeItemUseOrdinal == 0 && a.activeItemUseInvalid == 0 && a.activeItemRoomObjectRefused == 0 &&
                a.activeItemStrikeSuppressed == 0 && a.hostCheeseLastEatAudioAt == 0 && Packet(c) == null, "fresh");
            var batch = new EtgMultiplayerPlugin.PendingActiveUseBatch();
            var heal = new HealPlayerItem();
            var from = new RoomHandler();
            var to = new RoomHandler();
            var prefab = new GameObject();
            c.BeginBatch(batch); c.ReserveHeal(heal); c.GrantFairy(); c.GrantFairy(); c.ConsumeFairy();
            Check(c.NextRetryIndex(4) == 3 && c.NextRetryIndex(4) == 2, "reverse retries");
            c.DeferRetry();
            Check(c.NextRetryIndex(4) == 2 && c.NextRetryIndex(1) == 0 && c.NextRetryIndex(4) == 3, "displaced and resized");
            c.BeginEscape(from); c.ResolveEscape(to); c.PrepareSummon(prefab,to);
            c.ReserveRoomObject(new Vector2()); c.ChooseRopeRule("previous"); c.PrepareRope(from,to);
            Check(a.activeItemReservedHeal == heal && a.activeItemUseInFlightBatch == batch && a.activeItemFairyGrants == 1 &&
                a.pendingEscapeFrom == from && a.pendingEscapeTo == to && a.pendingSummonPrefab == prefab &&
                a.pendingSummonRoom == to && a.pendingRoomObjectCell.HasValue &&
                a.pendingRopeFrom == from && a.pendingRopeTo == to, "staging");
            c.ClearRopeRoute();
            Check(a.pendingRopeFrom == null && a.pendingRopeTo == null && a.activeItemRopeRule == "previous", "retain rule on consume");
            c.PrepareRope(from,to); c.CountLiveSummon();
            c.RecordInvalidUse(); c.RecordSuppressedStrike(); c.RecordRoomObjectRefusal(); c.RecordCheeseAudio(3.5f);
            c.RecordUse("use"); c.RecordAcceptance("accepted");
            Check(a.activeItemUseLast == "use" && a.activeItemUseLastAccepted == "accepted" && a.activeItemSummonLive == 1, "logs");
            byte[] data = new byte[] { 2, 3, 4 };
            c.RecordRequest(data); data[0] = 9;
            Check(Packet(c)[0] == 2 && Packet(b.activeUseLedger) == null, "private packet snapshot");
            c.QueueCredit(2); c.QueueCredit(8); c.RetireCredit(2);
            c.RecordDamageEvents(9); c.RecordDamageFlush(10,2.75f);
            Check(a.damageCreditDirtySlots == 8 && a.activeItemDamageCreditEvents == 10 &&
                a.activeItemDamageCreditAmount == 2.75f, "slot retirement");
            c.RestoreCredit(7, 13.5f, 123u);
            Check(a.damageCreditAppliedGeneration == 7 && a.damageCreditAppliedTotal == 13.5f &&
                a.activeItemDamageCreditAppliedTotal == 13.5f && a.damageCreditAppliedSequence == 123, "journal restore");
            c.AdvanceWatermark(15,124);
            Check(a.damageCreditAppliedTotal == 15 && a.activeItemDamageCreditAppliedTotal == 13.5f &&
                a.damageCreditAppliedSequence == 124, "ghost watermark");
            c.BeginGeneration(8);
            Check(a.damageCreditAppliedGeneration == 8 && a.damageCreditAppliedTotal == 0 &&
                a.damageCreditAppliedSequence == 0 && a.activeItemDamageCreditAppliedTotal == 13.5f, "new generation");
            c.RecordAppliedCredit(6,1);
            Check(a.damageCreditAppliedTotal == 6 && a.activeItemDamageCreditAppliedTotal == 6 && a.damageCreditAppliedSequence == 1, "applied");
            Check(c.NextOrdinal() == 1, "ordinal");
            Empty(b);
            Check(b.activeItemUseOrdinal == 0 && b.activeItemUseInvalid == 0 && b.hostCheeseLastEatAudioAt == 0 &&
                b.activeItemStrikeSuppressed == 0 && b.activeItemRoomObjectRefused == 0, "two owners");
            Reset(a); Empty(a);
            Check(a.activeItemUseOrdinal == 1 && a.activeItemUseInvalid == 1 && a.activeItemStrikeSuppressed == 1 &&
                a.activeItemRoomObjectRefused == 1 && a.hostCheeseLastEatAudioAt == 3.5f, "floor keeps counters");
            c.ResetCheeseAudio(); c.BeginBatch(batch); c.GrantFairy(); c.NextRetryIndex(4);
            Bind(a,false,false,false);
            Check(a.activeItemUseInFlightBatch == null && a.activeItemRetryCursor == 0 && a.activeItemFairyGrants == 0 &&
                a.activeItemUseOrdinal == 1 && Packet(c) == null && a.hostCheeseLastEatAudioAt == 0, "same binding");
            c.BeginBatch(batch); c.GrantFairy(); Recover(a,128); Recover(a,32);
            Check(a.activeItemUseOrdinal == 128 && a.activeItemUseInFlightBatch == null && a.activeItemFairyGrants == 0, "reservation max");
            Bind(a,true,true,true); Check(a.activeItemUseOrdinal == 128, "recovering");
            Bind(a,true,false,false); Check(a.activeItemUseOrdinal == 0, "wire reset");
            c.NextOrdinal(); Bind(a,false,true,false); Check(a.activeItemUseOrdinal == 0, "full reset");
            return checks;
        }
    }
}
"@
Add-Type -TypeDefinition $projection -CompilerOptions '/langversion:5'
$checks = [EtgMultiplayer.ActiveLedgerProbe]::Run()
Write-Output "PASS #2655 src=$($files.Count) private=28 externalWrites=0 ref/out=0 mutableEscapes=0 negatives=7 journalNegatives=$($dtoMutations.Count) C#5 checks=$checks"
