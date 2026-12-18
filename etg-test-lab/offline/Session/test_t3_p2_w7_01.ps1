#requires -Version 7
# T3-P2-W7-01 / #2702. Source audit and an in-memory C#5 projection, not a game build.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../src'))
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class RosterW7Audit
{
    const string Core = "RosterAnnouncementLedgerCore";
    static readonly string[] Names = { "hasRosterRevision", "peerAnnounceTimer", "rosterRevision", "sessionFullRejections" };
    static readonly string[] Types = { "bool", "float", "uint", "long" };
    public static int Fields, Cores, Owners, Facades, IdentityBridges;
    public static SyntaxNode Parse(string source) {
        return CSharpSyntaxTree.ParseText(source,new CSharpParseOptions(LanguageVersion.CSharp5)).GetRoot();
    }
    static bool InCore(SyntaxNode n, bool coreFile) {
        var t = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return coreFile && t != null && t.Identifier.ValueText == Core;
    }
    static bool Primitive(string name) { return name=="void" || Types.Contains(name); }
    static bool IsRevisionGetter(PropertyDeclarationSyntax prop, string access, string returned) {
        if (prop.Identifier.ValueText!="rosterRevision" || prop.Type.ToString()!="uint" ||
            prop.Modifiers.ToString()!=access || prop.AccessorList==null || prop.AccessorList.Accessors.Count!=1) return false;
        var get=prop.AccessorList.Accessors[0];
        return get.IsKind(SyntaxKind.GetAccessorDeclaration) && get.Body!=null && get.Body.Statements.Count==1 &&
            get.Body.Statements[0].ToString()=="return "+returned+";";
    }
    static bool IsIdentityBridge(PropertyDeclarationSyntax prop) {
        var port=prop.Parent as StructDeclarationSyntax;
        var host=port==null ? null : port.Parent as ClassDeclarationSyntax;
        var ns=host==null ? null : host.Parent as NamespaceDeclarationSyntax;
        return ns!=null && ns.Name.ToString()=="EtgMultiplayer" && host.Identifier.ValueText=="EtgMultiplayerPlugin" &&
            host.Modifiers.Any(SyntaxKind.PartialKeyword) && port.Identifier.ValueText=="ParticipantIdentityPort" &&
            port.Modifiers.ToString()=="internal" && port.Members.OfType<FieldDeclarationSyntax>()
                .Count(f=>f.ToString()=="private readonly EtgMultiplayerPlugin owner;")==1 &&
            IsRevisionGetter(prop,"internal","owner.rosterRevision");
    }
    public static int Scan(SyntaxNode root, bool coreFile, bool ownerFile, bool identityBridgeFile) {
        int errors = 0;
        foreach (var n in root.DescendantNodes()) {
            var cls = n as ClassDeclarationSyntax;
            if (cls != null && cls.Identifier.ValueText == Core) {
                Cores++;
                if (!coreFile || !cls.Modifiers.Any(SyntaxKind.SealedKeyword)) errors++;
                foreach (var m in cls.Members.OfType<MethodDeclarationSyntax>())
                    if (!Primitive(m.ReturnType.ToString()) || m.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                        m.ParameterList.Parameters.Any(p => p.Modifiers.Any() || !Primitive(p.Type.ToString()))) errors++;
                foreach (var p in cls.Members.OfType<PropertyDeclarationSyntax>())
                    if (!Primitive(p.Type.ToString()) || p.AccessorList == null || p.AccessorList.Accessors.Count != 1 ||
                        !p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration)) errors++;
            }
            var f = n as FieldDeclarationSyntax;
            if (f != null) foreach (var v in f.Declaration.Variables) {
                string name=v.Identifier.ValueText;
                int i=Array.IndexOf(Names,name);
                if (InCore(f,coreFile)) {
                    if (i < 0 || Types[i] != f.Declaration.Type.ToString() ||
                        !f.Modifiers.Any(SyntaxKind.PrivateKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword)) errors++;
                    else Fields++;
                } else if (i >= 0) errors++;
                if (f.Declaration.Type.ToString() == Core) {
                    var owner=f.Parent as ClassDeclarationSyntax;
                    if (!ownerFile || owner==null || owner.Identifier.ValueText!="EtgMultiplayerPlugin" ||
                        name!="rosterAnnouncements" || !f.Modifiers.Any(SyntaxKind.PrivateKeyword) ||
                        !f.Modifiers.Any(SyntaxKind.ReadOnlyKeyword) || f.Modifiers.Any(SyntaxKind.StaticKeyword) ||
                        v.Initializer==null || v.Initializer.Value.ToString()!="new "+Core+"()") errors++;
                    else Owners++;
                }
            }
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && Names.Contains(prop.Identifier.ValueText)) {
                var owner=prop.Parent as ClassDeclarationSyntax;
                if (ownerFile && owner!=null && owner.Identifier.ValueText=="EtgMultiplayerPlugin" &&
                    IsRevisionGetter(prop,"private","rosterAnnouncements.Revision")) Facades++;
                else if (identityBridgeFile && IsIdentityBridge(prop)) IdentityBridges++;
                else errors++;
            }
            var id=n as IdentifierNameSyntax;
            if (id==null || !Names.Contains(id.Identifier.ValueText)) continue;
            SyntaxNode target=id;
            var member=id.Parent as MemberAccessExpressionSyntax;
            if (member!=null && member.Name==id) target=member;
            while (target.Parent is ParenthesizedExpressionSyntax) target=target.Parent;
            var arg=target.Parent as ArgumentSyntax;
            var assign=target.Parent as AssignmentExpressionSyntax;
            bool alias=(arg!=null && arg.RefKindKeyword.RawKind!=0) || target.Parent is RefExpressionSyntax;
            bool write=(assign!=null && assign.Left==target) || target.Parent.IsKind(SyntaxKind.PostIncrementExpression) ||
                target.Parent.IsKind(SyntaxKind.PostDecrementExpression) || target.Parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                target.Parent.IsKind(SyntaxKind.PreDecrementExpression);
            if (alias || (write && !InCore(id,coreFile))) errors++;
        }
        return errors;
    }
    public static string Owner(SyntaxNode root) {
        var owner=root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c=>c.Identifier.ValueText=="EtgMultiplayerPlugin");
        return String.Join("\n",owner.Members.Where(m => (m is PropertyDeclarationSyntax &&
            ((PropertyDeclarationSyntax)m).Identifier.ValueText=="rosterRevision") || (m is FieldDeclarationSyntax &&
            ((FieldDeclarationSyntax)m).Declaration.Type.ToString()==Core)).Select(m=>m.ToString()));
    }
    static MethodDeclarationSyntax Method(SyntaxNode root,string name) {
        return root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m=>m.Identifier.ValueText==name);
    }
    public static string ClearTail(SyntaxNode root) {
        var body=Method(root,"ClearPeerState").Body.Statements;
        var tail=body.Skip(body.Count-4).Select(s=>s.ToString()).ToArray();
        if (!tail.SequenceEqual(new[]{"rosterAnnouncements.InvalidateReceivedRoster();",
            "rosterAnnouncements.AdvanceMembershipRevision();","ClearPingSnapshot();","rosterAnnouncements.AnnounceOnNextTick();"}))
            throw new Exception("ClearPeerState must invalidate, advance, clear ping, then reset broadcast clock.");
        return String.Join("\n",tail);
    }
    public static string Tick(SyntaxNode root) {
        var statements=Method(root,"TickPeerMaintenance").Body.Statements.OfType<IfStatementSyntax>();
        var clamp=statements.Single(s=>s.Condition.ToString()=="dt > 1f");
        var gate=statements.Single(s=>s.Condition.ToString().Contains("TryBeginAnnouncement"));
        if (gate.SpanStart < clamp.SpanStart) throw new Exception("broadcast before the source frame clamp");
        return clamp.ToString()+"\n"+gate.ToString();
    }
    public static string Settlement(SyntaxNode root) {
        return root.DescendantNodes().OfType<ExpressionStatementSyntax>().Single(s=>s.ToString()=="settlementMembershipRevision = rosterRevision;").ToString();
    }
}
'@
$core = 'Session/EtgMultiplayerRosterAnnouncementLedgerCore.cs'
$owner = 'Session/EtgMultiplayerSession.cs'
$identityBridge = 'Session/EtgMultiplayerSessionAuthorityAccess.cs'
$score = 'Gameplay/Combat/EtgMultiplayerDeathSummaryRegistry.cs'
$files = @(Get-ChildItem -LiteralPath $src -Recurse -Force -File -Filter '*.cs')
foreach ($f in $files) {
    $path = [IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $source = [IO.File]::ReadAllText($f.FullName)
    $root = [RosterW7Audit]::Parse($source)
    if ($path -ceq $core) { $coreSource = $source }
    if ($path -ceq $owner) { $ownerRoot = $root }
    if ($path -ceq $score) { $scoreRoot = $root }
    $errors = [RosterW7Audit]::Scan($root,$path -ceq $core,$path -ceq $owner,$path -ceq $identityBridge)
    if ($errors) { throw "$path : $errors direct-write/ref/out/ownership errors" }
}
if ([RosterW7Audit]::Fields -ne 4 -or [RosterW7Audit]::Cores -ne 1 -or [RosterW7Audit]::Owners -ne 1 -or [RosterW7Audit]::Facades -ne 1 -or [RosterW7Audit]::IdentityBridges -ne 1) { throw 'Missing an owned field, owner, read-only revision facade or its read-only identity bridge.' }
$bad = @('p.rosterRevision++;','--this.peerAnnounceTimer;','p.hasRosterRevision = false;',
    'p.sessionFullRejections += 3;','F(ref p.rosterRevision);','F(out p.hasRosterRevision);')
foreach ($b in $bad) {
    if ([RosterW7Audit]::Scan([RosterW7Audit]::Parse("class Outside { void M() { $b } }"),$false,$false,$false) -ne 1) { throw "Mutation escaped audit: $b" }
}
$badIdentityBridge = @'
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin { internal struct ParticipantIdentityPort {
    private readonly EtgMultiplayerPlugin owner;
    internal uint rosterRevision { get { return owner.rosterRevision; } set {} }
} } }
'@
if ([RosterW7Audit]::Scan([RosterW7Audit]::Parse($badIdentityBridge),$false,$false,$true) -ne 1) {
    throw 'Writable identity facade escaped audit.'
}
$fixture = @'
namespace EtgMultiplayer {
    public sealed class RosterProjection {
        __OWNER__
        uint settlementMembershipRevision, expectedAtPing;
        int sends, pings;
        bool failPing;
        static int checks;
        static void Check(bool ok, string msg) { if (!ok) throw new System.Exception(msg); checks++; }
        float Clock { get { return (float)typeof(RosterAnnouncementLedgerCore).GetField("peerAnnounceTimer",
            System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic).GetValue(rosterAnnouncements); } }
        void ClearPingSnapshot() {
            Check(!rosterAnnouncements.HasReceivedRoster && rosterRevision==expectedAtPing && Clock==0.5f,
                "ping must see revoked validity, advanced revision and the unreset clock");
            pings++;
            if (failPing) throw new System.InvalidOperationException("ping");
        }
        void ClearPeerTail() { __CLEAR__ }
        void Tick(float dt, bool hosting, bool IsClient) { __TICK__ sends++; }
        void FreezeSettlement() { __SETTLEMENT__ }
        void Defaults() {
            Check(!rosterAnnouncements.HasReceivedRoster && rosterRevision==1u && Clock==0f &&
                rosterAnnouncements.FullRejections==0L, "per-instance defaults");
        }
        public static int Run() {
            var a=new RosterProjection(); var b=new RosterProjection(); a.Defaults(); b.Defaults();
            a.Tick(0f,true,false); Check(a.sends==1 && a.Clock==0.5f,"initial broadcast");
            a.Tick(0.25f,true,false); Check(a.sends==1 && a.Clock==0.25f,"no early broadcast");
            a.Tick(0.25f,true,false); Check(a.sends==2 && a.Clock==0.5f,"exact half-second");
            a.Tick(0.5f,false,false); Check(a.sends==2 && a.Clock==0f,"inactive host countdown");
            a.Tick(0.25f,true,true); Check(a.sends==2 && a.Clock==-0.25f,"no client broadcast or clock freeze");
            a.Tick(0f,true,false); Check(a.sends==3 && a.Clock==0.5f,"overdue broadcast on becoming eligible");
            a.Tick(4f,true,false); Check(a.sends==4 && a.Clock==0.5f,"one announcement on stall, no catch-up loop");
            a.rosterAnnouncements.AcceptRoster(); a.rosterAnnouncements.AdvanceMembershipRevision();
            a.rosterAnnouncements.RecordFullRejection(); a.rosterAnnouncements.RecordFullRejection();
            a.FreezeSettlement(); Check(a.settlementMembershipRevision==2u && a.rosterAnnouncements.HasReceivedRoster,
                "accept does not advance host revision; settlement snapshots current revision");
            a.expectedAtPing=3; a.ClearPeerTail();
            Check(a.pings==1 && a.rosterRevision==3u && a.Clock==0f && !a.rosterAnnouncements.HasReceivedRoster &&
                a.rosterAnnouncements.FullRejections==2 && a.settlementMembershipRevision==2u,"reset retains rejections and settlement");
            a.Tick(0f,true,false); Check(a.sends==5,"next-tick announcement after clear");
            a.rosterAnnouncements.AcceptRoster(); a.expectedAtPing=4; a.failPing=true;
            bool threw=false; try { a.ClearPeerTail(); } catch(System.InvalidOperationException) { threw=true; }
            Check(threw && a.pings==2 && a.Clock==0.5f && a.rosterAnnouncements.FullRejections==2,
                "failing ping must not reset the clock or cumulative rejections");
            b.Defaults(); b.rosterAnnouncements.AcceptRoster(); b.rosterAnnouncements.InvalidateReceivedRoster();
            b.Defaults(); Check(a.rosterRevision==4u && a.rosterAnnouncements.FullRejections==2,"two-way isolation");
            return checks;
        }
    }
}
'@
$fixture = $fixture.Replace('__OWNER__',[RosterW7Audit]::Owner($ownerRoot)).Replace('__CLEAR__',[RosterW7Audit]::ClearTail($ownerRoot)).Replace('__TICK__',[RosterW7Audit]::Tick($ownerRoot)).Replace('__SETTLEMENT__',[RosterW7Audit]::Settlement($scoreRoot))
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition ($coreSource + [Environment]::NewLine + $fixture)
$checks = [EtgMultiplayer.RosterProjection]::Run()
Write-Output "PASS #2702 src=$($files.Count) coreFields=4 pluginFields=0 revisionFacade=1 readOnlyIdentityBridge=1 externalWrites=0 refOut=0 mutableEscapes=0 negatives=$($bad.Count + 1) CSharp5Checks=$checks (in-memory; no Unity/network)"
