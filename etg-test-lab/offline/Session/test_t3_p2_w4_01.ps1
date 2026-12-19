#requires -Version 7
# #2666. All parsing, compilation and execution stay in memory; no game references.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$owner = Join-Path $src 'Session/EtgMultiplayerClientRecoveryProgressCore.cs'
$viewOwner = Join-Path $src 'Session/EtgMultiplayerRecoveryState.cs'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using System.Collections.Generic;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
public static class RecoveryProgressAudit
{
    static readonly HashSet<string> Names = new HashSet<string>(("clientRecoveryApplied recoverySelectingCharacter clientRecoveryArkFactoryReset clientRecoveryCompletedEpoch "+
        "clientRecoveryTimer recoveryHandshakeTimer recoveryProtectedPlayer recoverySavedPreventDamage pendingRecoveryHandshakePacket").Split(' '));
    static readonly HashSet<string> Views = new HashSet<string>("clientRecoveryApplied clientRecoveryCompletedEpoch recoveryProtectedPlayer recoverySavedPreventDamage".Split(' '));
    public static int Fields, Facades, Publications, Retirements;
    static SyntaxNode Root(string s) { return CSharpSyntaxTree.ParseText(s, new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot(); }
    static ClassDeclarationSyntax NamespaceType(SyntaxNode root, string name)
    {
        return root.ChildNodes().OfType<NamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "EtgMultiplayer")
            .Members.OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == name);
    }
    public static string HostBindings(string source)
    {
        var members = NamespaceType(Root(source), "EtgMultiplayerPlugin").Members;
        var fields = new[] { "ClientRecoveryPersistInterval", "clientRecoveryProgress" }.Select(name =>
            members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == name)).ToString());
        var views = Views.Select(name => members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == name).ToString());
        var forward = members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == "ForwardPendingRecoveryHandshake");
        return string.Join(Environment.NewLine, fields.Concat(views).Concat(new[] { forward.ToString() }));
    }
    public static string Body(string source,string name)
    {
        return Root(source).DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name).Body.ToString();
    }
    public static int Errors(string text,bool owner,bool viewOwner)
    {
        var root = Root(text);
        if (!Names.Any(x => text.IndexOf(x,StringComparison.Ordinal) >= 0) && !text.Contains("clientRecoveryProgress")) return 0;
        var core = owner ? NamespaceType(root, "ClientRecoveryProgressCore") : null;
        var host = viewOwner ? NamespaceType(root, "EtgMultiplayerPlugin") : null;
        int bad = root.ContainsDiagnostics ? 1 : 0;
        if (owner)
        {
            var fs = core.Members.OfType<FieldDeclarationSyntax>().SelectMany(f => f.Declaration.Variables).ToArray();
            if (!Names.SetEquals(fs.Select(f => f.Identifier.ValueText)) || fs.Length != 9) bad++;
            foreach (var m in core.Members)
            {
                var p = m as PropertyDeclarationSyntax; var f = m as MethodDeclarationSyntax;
                var type = p != null ? p.Type : f != null ? f.ReturnType : null;
                if (type != null && (type is ArrayTypeSyntax || type is GenericNameSyntax || type.ToString() == "object")) bad++;
                if (p != null && p.AccessorList.Accessors.Any(a => !a.IsKind(SyntaxKind.GetAccessorDeclaration))) bad++;
                if (f != null && f.ParameterList.Parameters.Any(a => a.Modifiers.Any(SyntaxKind.OutKeyword) || a.Modifiers.Any(SyntaxKind.RefKeyword))) bad++;
            }
        }
        foreach (var n in root.DescendantNodes())
        {
            var field = n as FieldDeclarationSyntax;
            if (field != null) foreach (var v in field.Declaration.Variables.Where(v => Names.Contains(v.Identifier.ValueText))) {
                if (core == null || field.Parent != core || !field.Modifiers.Any(SyntaxKind.PrivateKeyword) || field.Modifiers.Any(SyntaxKind.StaticKeyword)) bad++;
                else Fields++;
            }
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Names.Contains(prop.Identifier.ValueText)) {
                if (prop.Parent != host || !Views.Contains(prop.Identifier.ValueText) || prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1 ||
                    !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) bad++;
                else Facades++;
            }
            var call = n as InvocationExpressionSyntax;
            var mem = call == null ? null : call.Expression as MemberAccessExpressionSyntax;
            if (mem != null && mem.Expression.ToString() == "clientRecoveryProgress") {
                if (mem.Name.Identifier.ValueText == "Retire") Retirements++;
                if (mem.Name.Identifier.ValueText == "PublishCompletion") {
                    Publications++;
                    if (call.Ancestors().OfType<MethodDeclarationSyntax>().First().Identifier.ValueText != "PublishClientRecoveryCompletion" ||
                        call.ArgumentList.ToString() != "(sessionEpoch)") bad++;
                }
            }
            var id = n as IdentifierNameSyntax;
            if (id == null || !Names.Contains(id.Identifier.ValueText)) continue;
            bool inside = core != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == core;
            SyntaxNode x = id;
            for (;;) {
                var member = x.Parent as MemberAccessExpressionSyntax;
                var index = x.Parent as ElementAccessExpressionSyntax;
                if ((member != null && member.Name == x) || x.Parent is ParenthesizedExpressionSyntax || (index != null && index.Expression == x)) x=x.Parent;
                else break;
            }
            var arg = x.Parent as ArgumentSyntax;
            if (arg != null && arg.RefKindKeyword.RawKind != 0) { bad++; continue; }
            if (inside) continue;
            var assign = x.Parent as AssignmentExpressionSyntax;
            if (!Views.Contains(id.Identifier.ValueText) || (assign != null && assign.Left == x) ||
                x.Parent is PostfixUnaryExpressionSyntax || x.Parent.IsKind(SyntaxKind.PreIncrementExpression) || x.Parent.IsKind(SyntaxKind.PreDecrementExpression)) bad++;
        }
        return bad;
    }
}
'@
$files = @(Get-ChildItem -LiteralPath $src -Recurse -File -Filter '*.cs' -Force)
foreach ($f in $files) {
    $text = [IO.File]::ReadAllText($f.FullName)
    $violations = [RecoveryProgressAudit]::Errors($text, $f.FullName -eq $owner, $f.FullName -eq $viewOwner)
    if ($violations) { throw "$($f.FullName): $violations ownership/syntax violations" }
}
if ([RecoveryProgressAudit]::Fields -ne 9 -or [RecoveryProgressAudit]::Facades -ne 4 -or [RecoveryProgressAudit]::Publications -ne 1 -or [RecoveryProgressAudit]::Retirements -ne 4) { throw 'Missing owner fields, views or lifecycle sites' }
$badCases = @('s.clientRecoveryApplied = true;', 's.clientRecoveryCompletedEpoch++;', 'F(ref s.recoverySavedPreventDamage);', 'F(out s.recoveryProtectedPlayer);', 's.pendingRecoveryHandshakePacket[0] = 1;', 'var leaked = s.pendingRecoveryHandshakePacket;')
foreach ($bad in $badCases) {
    if ([RecoveryProgressAudit]::Errors("class Bad { void M(){ $bad } }", $false, $false) -ne 1) { throw "Negative control escaped: $bad" }
}
$orderCount = 0
function Order($file, $method, [string[]]$steps) {
    try { $body = [RecoveryProgressAudit]::Body([IO.File]::ReadAllText((Join-Path $src $file)), $method) }
    catch { throw "Could not find $method in ${file}: $_" }
    $offset = 0
    foreach ($s in $steps) {
        $i = $body.IndexOf($s, $offset, [StringComparison]::Ordinal)
        if ($i -lt 0) { throw "Missing/out of order: $method -> $s" }
        $offset = $i + $s.Length
    }
    $script:orderCount++
}
$r='Session/EtgMultiplayerReconnect.cs'
Order $r 'RefreshRecoverySaveSlot' @('DiscardJournal();','clientRecoveryProgress.Retire(clientRecoveryGate.ClearRequirement);','ClearClientInventoryPreparation();')
Order $r 'PrepareClientRecovery' @('ReleaseRecoveryProtection();','DiscardJournal();','clientRecoveryProgress.Retire(delegate','ClearRequirement();','ClearClientInventoryPreparation();','});')
Order $r 'ResetClientRecoveryForEpoch' @('clientRecoveryProgress.Retire(delegate','ClearRequirement();','ClearClientInventoryPreparation();','DiscardJournal();','});','ResetClientHostContinuation();','ReleaseRecoveryProtection();')
# Follow the existing-foyer branch through the coordinator's port back to the same plugin.
$foyer = 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerGate.cs'
Order $foyer 'HandleRestartFoyerPacket' @('FoyerRestartCoordinator.Receive(foyerRestartState, this, packet, from);')
Order 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerRestart.cs' 'Receive' @('if (p.ExistingFoyer)','p.RetireRecovery();','return;')
Order $foyer 'RetireRecovery' @('RetireFoyerRecovery();')
Order $foyer 'RetireFoyerRecovery' @('RetireSessionRecovery();')
Order $foyer 'RetireSessionRecovery' @('DiscardJournal();','clientRecoveryProgress.Retire(clientRecoveryGate.ClearRequirement);','ClearClientInventoryPreparation();')
Order $r 'ProtectForRecovery' @('ReleaseRecoveryProtection();','clientRecoveryProgress.Protect(','SetInputOverride(RecoveryInput);','PreventAllDamage = true;')
Order $r 'ReleaseRecoveryProtection' @('clientRecoveryProgress.ReleaseProtection();','if (player == null) return;','ClearInputOverride(RecoveryInput);','bool protect = recoverySavedPreventDamage','PreventAllDamage = protect;')
Order 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerHostContinuation.cs' 'ReleaseCheckpointRecoveryProtection' @('ReferenceEquals(recoveryProtectedPlayer, player)','bool protect = recoverySavedPreventDamage','ClearInputOverride(RecoveryInput);','PreventAllDamage = protect;','RequireCheckpointNativeRestore(restore, false);','clientRecoveryProgress.ReleaseProtection();')
Order 'Session/EtgMultiplayerRecoveryCompletion.cs' 'PublishClientRecoveryCompletion' @('clientRecoveryProgress.ReleaseProtection();','ClearClientInventoryPreparation();','ClearRequirement();','clientRecoveryProgress.PublishCompletion(sessionEpoch);','TryConsumePublishedHandshake(')
$commitHost='Session/EtgMultiplayerModSessionFloorBridge.cs'
Order $commitHost 'TryRebindClientJournal' @('clientJournalRestores.TryRebind(new RecoveryCommitPort(this), journal);')
Order 'Session/EtgMultiplayerRecoveryCommit.cs' 'TryRebind' @('host.RestartHandshake();')
Order $commitHost 'RestartHandshake' @('plugin.clientRecoveryProgress.DiscardHandshake();','plugin.clientRecoveryGate.InvalidateHandshake();','plugin.clientRecoveryProgress.RequestHandshake();')
Order $r 'TickClientRecoveryPersistence' @('clientRecoveryProgress.IsPersistenceDue(dt)','clientRecoveryDirty = true;','clientRecoveryProgress.DeferPersistence();','SaveClientRecovery(false);')
Order $r 'HandleRecoveryHandshake' @('!ClientRecoveryHandshakeMatches(packet, source)','clientRecoveryProgress.StageHandshake(packet);','pendingRecoveryHandshakePeer = source;')
Order $r 'ProcessPendingRecoveryHandshake' @('!ClientRecoveryHandshakeMatches(packet, pendingRecoveryHandshakePeer)','CompleteClientRecoveryHandshake(packet, pendingRecoveryHandshakePeer);','RepublishLocalDoctorPresentation();')
$core = [IO.File]::ReadAllText($owner)
$state = [IO.File]::ReadAllText($viewOwner)
$persistConst = [regex]::Match($state, 'private const float RecoveryPersistSeconds = [^;]+;').Value
if (!$persistConst) { throw 'Real persistence interval not found' }
$bindings = $persistConst + [Environment]::NewLine + [RecoveryProgressAudit]::HostBindings($state)
$harness = @'
namespace EtgMultiplayer
{
    public class PlayerController { public readonly Health healthHaver = new Health(); }
    public class Health {
        public System.Action read;
        public bool Value;
        public bool PreventAllDamage { get { if (read != null) read(); return Value; } }
    }
    public partial class EtgMultiplayerPlugin {
        HOST_BINDINGS
        private int packets, last;
        private System.Action consuming;
        private int checks;
        private void Check(bool ok,string label) { checks++; if(!ok) throw new System.Exception(label); }
        private void ProcessPendingRecoveryHandshake(byte[] packet) {
            packets++; last=packet[0]; packet[0]=88;
            var callback=consuming; consuming=null; if (callback != null) callback();
        }
        public static int Verify() { return new EtgMultiplayerPlugin().Cases(); }
        private int Cases() {
            var a = clientRecoveryProgress;
            var host2 = new EtgMultiplayerPlugin(); var b = host2.clientRecoveryProgress;
            var fs = typeof(ClientRecoveryProgressCore).GetFields(System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance);
            Check(fs.Length==9,"exact fields");
            foreach(var f in fs) Check(object.Equals(f.GetValue(a), f.FieldType.IsValueType ? System.Activator.CreateInstance(f.FieldType) : null),f.Name+" default");
            a.BeginCharacterSelection(); a.AcceptJournalRestore(); a.RecordArkFactoryReset();
            Check(a.SelectingCharacter && clientRecoveryApplied && a.ArkFactoryReset && clientRecoveryCompletedEpoch==0,"journal applied but not published");
            Check(!b.SelectingCharacter && !host2.clientRecoveryApplied && !b.ArkFactoryReset,"instance flags");
            a.RejectJournalReceipt();
            Check(!a.Applied && a.SelectingCharacter && a.ArkFactoryReset,"receipt rejection");
            a.AcceptJournalRestore(); a.PublishCompletion(19);
            Check(clientRecoveryCompletedEpoch==19 && b.CompletedEpoch==0,"published epoch isolation");
            a.Retire(delegate {
                Check(!a.Applied && !a.SelectingCharacter && a.CompletedEpoch==19 && a.ArkFactoryReset,"gate cleanup position");
                a.ClearInventoryPreparation();
            });
            Check(a.CompletedEpoch==0 && !a.ArkFactoryReset,"retired epoch");
            a.PublishCompletion(22); bool failed=false;
            try { a.Retire(delegate {throw new System.InvalidOperationException();}); } catch(System.InvalidOperationException){failed=true;}
            Check(failed && a.CompletedEpoch==22,"interrupted retirement not prematurely published");
            var p = new PlayerController(); var q = new PlayerController(); p.healthHaver.Value=true;
            int reads=0; p.healthHaver.read=delegate {reads++;Check(object.ReferenceEquals(a.ProtectedPlayer,p),"owner before native snapshot");};
            a.Protect(p,q,false);
            Check(recoverySavedPreventDamage && reads==1 && host2.recoveryProtectedPlayer==null,"native damage snapshot");
            Check(!a.ReleaseGodMode(q) && a.SavedPreventDamage,"unrelated god mode");
            Check(a.ReleaseGodMode(p) && !a.SavedPreventDamage,"release god mode");
            a.InheritCoopProtection(true);
            Check(object.ReferenceEquals(a.ReleaseProtection(),p) && recoveryProtectedPlayer==null && a.SavedPreventDamage,"release before restore");
            a.Protect(p,p,false); Check(reads==1 && !a.SavedPreventDamage,"use coop snapshot instead of native");
            Check(a.TakeHandshakeRetry(0f) && !a.TakeHandshakeRetry(0f),"immediate handshake then delay");
            Check(!a.TakeHandshakeRetry(0.125f) && a.TakeHandshakeRetry(0.3f-0.125f),"exact retry boundary");
            Check(!a.TakeHandshakeRetry(0f) && b.TakeHandshakeRetry(0f),"independent clocks");
            a.RequestHandshake(); Check(a.TakeHandshakeRetry(0f),"early retry on rebind");
            Check(a.IsPersistenceDue(0f),"initial persistence");
            a.DeferPersistence(); Check(!a.IsPersistenceDue(RecoveryPersistSeconds-0.25f) && a.IsPersistenceDue(0.25f),"persistence interval boundary");
            a.DeferPersistence(); Check(b.IsPersistenceDue(0f) && !a.IsPersistenceDue(0f),"independent persistence");
            a.RequestPersistence(); Check(a.IsPersistenceDue(0f),"forced persistence");
            a.DispatchPendingHandshake(this); Check(packets==0,"no receipt");
            byte[] input=new byte[]{1}; a.StageHandshake(input); input[0]=4; b.DispatchPendingHandshake(host2);
            consuming=delegate {
                a.DispatchPendingHandshake(this); Check(packets==1 && last==1,"detached before callback; staged bytes frozen");
                a.StageHandshake(new byte[]{7});
            };
            a.DispatchPendingHandshake(this); Check(packets==1 && host2.packets==0 && input[0]==4,"single delivery, input isolation");
            a.DispatchPendingHandshake(this); Check(packets==2 && last==7,"restaged callback survives");
            a.StageHandshake(new byte[]{2}); a.StageHandshake(new byte[]{3}); a.DispatchPendingHandshake(this);
            Check(packets==3 && last==3,"latest staged packet replaces old packet");
            a.StageHandshake(new byte[]{5}); a.DiscardHandshake(); a.DispatchPendingHandshake(this);
            Check(packets==3,"rebind clears staged packet");
            return checks;
        }
    }
}
'@
Add-Type -TypeDefinition ($core + [Environment]::NewLine + $harness.Replace('HOST_BINDINGS',$bindings)) -CompilerOptions '/langversion:5'
$n = [EtgMultiplayer.EtgMultiplayerPlugin]::Verify()
"PASS #2666: src=$($files.Count), privateFields=9, getterFacades=4, externalWrites=0, refOut=0, mutableEscapes=0; retireSites=4, publishSites=1, order=$orderCount, negatives=$($badCases.Count), C#5 runtime=$n"
