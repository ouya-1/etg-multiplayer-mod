#requires -Version 7.0
# T3-P2-W5-12 (#2689). Offline only: Roslyn scans src; both C# 5 assemblies stay in memory.
$ErrorActionPreference = 'Stop'
$src = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../src'))
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location)
$refs += @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' | ForEach-Object FullName)
Add-Type -ReferencedAssemblies $refs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class VitalsLayoutAudit2689
{
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Require(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Target(SyntaxToken t)
    {
        return t.IsKind(SyntaxKind.IdentifierToken) && (t.ValueText == "teamVitalsBottom" || t.ValueText == "pingVisibleMask");
    }

    // Outside the real core no raw identifier use is needed, not even a read. The one
    // exception is the declaration (not uses) of the read-only, reflection-compatible getter.
    static string Violation(SyntaxNode root, ClassDeclarationSyntax core, PropertyDeclarationSyntax legacy)
    {
        foreach (var t in root.DescendantTokens().Where(Target))
        {
            if (legacy != null && t == legacy.Identifier) continue;
            var chain = t.Parent.AncestorsAndSelf();
            if (core == null || chain.OfType<TypeDeclarationSyntax>().FirstOrDefault() != core ||
                chain.OfType<ArgumentSyntax>().Any(a => a.RefKindKeyword.RawKind != 0) ||
                chain.Any(n => n is RefExpressionSyntax || n.IsKind(SyntaxKind.AddressOfExpression)))
                return t.GetLocation().GetLineSpan() + ": " + t.Text;
        }
        foreach (var d in root.DescendantTrivia().Where(d => d.IsKind(SyntaxKind.DisabledTextTrivia)))
            if (SyntaxFactory.ParseTokens(d.ToString()).Any(Target)) return "unchecked conditional identifier: " + d.GetLocation().GetLineSpan();
        return null;
    }
    static bool OrderedReset(BlockSyntax body)
    {
        return body.Statements.Select(Flat).SequenceEqual(new[] { "teamVitalsBottom=0f;", "pingVisibleMask=0;" });
    }
    static MethodDeclarationSyntax Method(TypeDeclarationSyntax type, string name)
    {
        return type.Members.OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    static InvocationExpressionSyntax Call(SyntaxNode parent, string name)
    {
        return parent.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(c => Flat(c.Expression) == name);
    }
    static void CheckDraw(MethodDeclarationSyntax draw, MethodDeclarationSyntax gui)
    {
        Require(draw.Body.Statements.Take(2).Select(Flat).SequenceEqual(new[] {
            "TeamVitalsLayoutCoreteamVitalsLayout=view.Layout;", "teamVitalsLayout.ClearPanel();" }),
            "clear the port's layout before every draw/early return");
        var gate = gui.DescendantNodes().OfType<IfStatementSyntax>().Single(i => Flat(i.Condition) == "!IsBlockingOverlayUiOpen()");
        var shown = ((BlockSyntax)gate.Statement).Statements.Select(Flat).ToList();
        Require(shown.Contains("DrawTeamVitals();") && shown.IndexOf("DrawTeamVitals();") < shown.IndexOf("DrawDropInfoPanel();") &&
            ((BlockSyntax)gate.Else.Statement).Statements.Select(Flat).SequenceEqual(new[] { "teamVitalsLayout.ClearPanel();", "DrawDropInfoPanel();" }),
            "blocking overlay clears before the drop-info consumer; visible path draws first");

        var mark = Call(draw, "teamVitalsLayout.MarkPingRowVisible");
        var loop = mark.Ancestors().OfType<ForStatementSyntax>().First();
        var row = (BlockSyntax)loop.Statement;
        var before = row.Statements.TakeWhile(s => !s.Span.Contains(mark.Span)).Select(Flat).ToArray();
        var label = row.DescendantNodes().OfType<InvocationExpressionSyntax>().Single(c => Flat(c.Expression) == "view.Label" &&
            Flat(c.ArgumentList.Arguments[1].Expression) == "hudState.pingRowText[slot]");
        Require(mark.Parent.Parent == row && Flat(mark.ArgumentList) == "(slot)" && Flat(loop.Declaration) == "intslot=0" &&
            Flat(loop.Condition) == "slot<=EtgMultiplayerPlugin.MaxPeers" && Flat(loop.Incrementors.Single()) == "slot++" &&
            before.Contains("if(!RowLive(view,slot))continue;") &&
            before.Contains("if(!view.TryGetVitals(slot,outhealth,outmaximum,outarmor))continue;") &&
            mark.SpanStart < label.SpanStart, "mark only the admitted slot at the original latency-label position");
        var occupied = draw.DescendantNodes().OfType<VariableDeclaratorSyntax>().Single(v => v.Identifier.ValueText == "occupiesLeftTopColumn");
        var publish = Call(draw, "teamVitalsLayout.PublishPanelBottom");
        Require(Flat(occupied.Initializer.Value) == "!string.Equals(dock,\"BottomLeft\",System.StringComparison.OrdinalIgnoreCase)&&" +
            "startX<viewport.x+260f*scale&&startY<viewport.y+viewport.height*0.55f" &&
            publish.Parent.Parent == draw.Body && loop.Span.End < occupied.SpanStart && occupied.Span.End < publish.SpanStart &&
            Flat(publish.ArgumentList) == "(occupiesLeftTopColumn,y-viewport.y)" && publish.Span.End < Call(draw, "view.LogPingRows").SpanStart,
            "viewport-relative height only after rows, then log");
    }
    public static string[] Project(string src, out string report)
    {
        var files = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        ClassDeclarationSyntax core = null, service = null, hud = null, mod = null;
        PropertyDeclarationSyntax legacy = null;
        foreach (string file in files)
        {
            var root = CSharpSyntaxTree.ParseText(File.ReadAllText(file), Options, file).GetRoot();
            var error = root.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
            Require(error == null, error == null ? "" : error.ToString());
            var local = root.DescendantNodes().OfType<ClassDeclarationSyntax>().SingleOrDefault(c => c.Identifier.ValueText == "TeamVitalsLayoutCore");
            PropertyDeclarationSyntax localGetter = null;
            if (local != null)
            {
                Require(core == null && file == Path.Combine(src, "Presentation", "EtgMultiplayerHud.cs"), "one HUD core only");
                core = local; service = local.Parent as ClassDeclarationSyntax;
                Require(core.Modifiers.ToString() == "internal sealed" && service != null &&
                    service.Identifier.ValueText == "TeamHudPresentation" && service.Modifiers.ToString() == "internal static" &&
                    service.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)service.Parent).Name.ToString() == "EtgMultiplayer",
                    "one sealed layout nested in the standalone HUD service");
            }
            if (file == Path.Combine(src, "Gameplay", "ItemsAndOther", "UI", "EtgMultiplayerMinimapDockDrop.cs"))
            {
                hud = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin" &&
                    c.Parent is NamespaceDeclarationSyntax && ((NamespaceDeclarationSyntax)c.Parent).Name.ToString() == "EtgMultiplayer");
                legacy = localGetter = hud.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "teamVitalsBottom");
                Require(Flat(legacy) == "privatefloatteamVitalsBottom{get{returnTeamVitalsBottom();}}", "read-only legacy reflection getter");
            }
            string bad = Violation(root, local, localGetter);
            Require(bad == null, "storage escaped: " + bad);
            if (file == Path.Combine(src, "Runtime", "EtgMultiplayerMod.cs"))
                mod = root.DescendantNodes().OfType<ClassDeclarationSyntax>().Single(c => c.Identifier.ValueText == "EtgMultiplayerPlugin" &&
                    c.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Identifier.ValueText == "OnGUI"));
        }
        Require(service != null && hud != null && mod != null, "real HUD service, host and OnGUI sources present");
        var holder = hud.Members.OfType<FieldDeclarationSyntax>().Single(f => Flat(f.Declaration.Type) == "TeamHudPresentation.TeamVitalsLayoutCore");
        Require(Flat(holder) == "privatereadonlyTeamHudPresentation.TeamVitalsLayoutCoreteamVitalsLayout=newTeamHudPresentation.TeamVitalsLayoutCore();",
            "readonly per-plugin owner");
        var height = Method(hud, "TeamVitalsBottom");
        Require(Flat(height) == "internalfloatTeamVitalsBottom(){returnteamVitalsLayout.Bottom;}", "existing height method retained");
        var log = Method(hud, "LogPingRows");
        Require(log.DescendantNodes().OfType<VariableDeclaratorSyntax>().Any(v => Flat(v) == "visibleMask=teamVitalsLayout.VisiblePingMask"),
            "ping logger uses the published mask");
        var port = hud.Members.OfType<StructDeclarationSyntax>().Single(s => s.Identifier.ValueText == "TeamHudPort");
        var layout = port.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == "Layout");
        var portOwner = port.Members.OfType<FieldDeclarationSyntax>().Single(f => Flat(f.Declaration) == "EtgMultiplayerPluginowner");
        var ctor = port.Members.OfType<ConstructorDeclarationSyntax>().Single();
        Require(Flat(Method(hud, "DrawTeamVitals").Body) == "{TeamHudPresentation.DrawTeamVitals(newTeamHudPort(this));}" &&
            Flat(layout) == "internalTeamHudPresentation.TeamVitalsLayoutCoreLayout{get{returnowner.teamVitalsLayout;}}",
            "draw forwards this plugin and the port returns its layout");
        Require(Flat(Method(service, "RowLive").Body) == "{returnview.IsClient?(view.LocalSlot>0&&(slot==view.LocalSlot||view.HasRemote(slot))):(slot==0||view.HasRemote(slot));}" &&
            Flat(Method(port, "HasRemote").Body) == "{returnowner.remotePlayers.ContainsKey(slot);}" &&
            Flat(Method(port, "TryGetVitals").Body) == "{PlayerVitalsvitals;if(!owner.playerVitals.TryGetValue(slot,outvitals)){health=maximum=armor=0f;returnfalse;}" +
                "health=vitals.health;maximum=vitals.maximum;armor=vitals.armor;returntrue;}",
            "row admission still requires a live slot and its actual vitals");
        Require(Flat(Method(port, "Label").Body) == "{GUI.Label(rect,text,style);}" &&
            Flat(Method(port, "LogPingRows").Body) == "{owner.LogPingRows();}", "latency label and log reach their original consumers");
        CheckDraw(Method(service, "DrawTeamVitals"), Method(mod, "OnGUI"));
        var reset = Method(core, "ClearPanel").Body;
        Require(OrderedReset(reset) && !OrderedReset(reset.WithStatements(SyntaxFactory.List(reset.Statements.Reverse()))),
            "real reset order; swapped production statements must fail");

        string[] probes = { "p.teamVitalsBottom = 2f;", "p.pingVisibleMask |= 4;", "++p.pingVisibleMask;",
            "Use(ref p.teamVitalsBottom);", "Use(out p.pingVisibleMask);", "var bad = p.@pingVisibleMask;",
            "\n#if INACTIVE_PROBE\np.teamVitalsBottom = 3f;\n#endif\n" };
        foreach (string probe in probes)
        {
            var bad = CSharpSyntaxTree.ParseText("class Other { void Try() { " + probe + " } }", Options).GetRoot();
            Require(!bad.ContainsDiagnostics && Violation(bad, null, null) != null, "negative missed: " + probe);
        }
        report = "src=" + files.Length + " fields=2 externalDirectWrites=0 refOut=0 mutableEscapes=0 negatives=" + (probes.Length + 1);
        var serviceSlice = service.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(core));
        var ns = (NamespaceDeclarationSyntax)service.Parent;
        var portSlice = port.WithMembers(SyntaxFactory.List<MemberDeclarationSyntax>(new MemberDeclarationSyntax[] { portOwner, ctor, layout }));
        return new[] { ns.WithMembers(SyntaxFactory.SingletonList<MemberDeclarationSyntax>(serviceSlice)).ToString(),
            string.Join("\n", new SyntaxNode[] { holder, height, legacy, portSlice }.Select(n => n.ToString())) };
    }
}
'@

$report = ''
$members = [VitalsLayoutAudit2689]::Project($src, [ref]$report)
$runtime = @'
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using UnityEngine;
namespace UnityEngine
{
    // Only the Unity scalar maximum is substituted; layout decisions are production code.
    static class Mathf { internal static float Max(float a, float b) { return a > b ? a : b; } }
}
/* actual HUD service and nested core */
namespace EtgMultiplayer
{
public partial class EtgMultiplayerPlugin
{
    /* actual owner, height readers and layout port */
    const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
    static int checks;
    static void Check(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); checks++; }
    static void State(EtgMultiplayerPlugin p, float height, int mask, string why)
    {
        Check(p.TeamVitalsBottom() == height && p.teamVitalsBottom == height && p.teamVitalsLayout.VisiblePingMask == mask, why);
    }

    // Final zeroes alone cannot tell whether the two writes were reversed. Decode the
    // straight-line zero assignments in the actual compiled method, not in a copied reset.
    static string[] ResetStores(MethodInfo reset)
    {
        var names = new System.Collections.Generic.List<string>();
        using (var r = new BinaryReader(new MemoryStream(reset.GetMethodBody().GetILAsByteArray())))
        {
            while (r.BaseStream.Position < r.BaseStream.Length)
            {
                int op = r.ReadByte();
                if (op == OpCodes.Stfld.Value) names.Add(reset.Module.ResolveField(r.ReadInt32()).Name);
                else if (op == OpCodes.Ldc_R4.Value) r.ReadSingle();
                else if (op != OpCodes.Nop.Value && op != OpCodes.Ldarg_0.Value && op != OpCodes.Ldc_I4_0.Value &&
                    op != OpCodes.Conv_R4.Value && op != OpCodes.Ret.Value) throw new InvalidOperationException("unexpected reset IL: " + op);
            }
        }
        return names.ToArray();
    }

    public static int Run()
    {
        var a = new EtgMultiplayerPlugin();
        var b = new EtgMultiplayerPlugin();
        var c = a.teamVitalsLayout;
        var t = c.GetType();
        var fields = t.GetFields(All);
        Check(t.DeclaringType == typeof(TeamHudPresentation) && t.IsNestedAssembly && t.IsSealed &&
            fields.Length == 2 && fields.All(f => f.IsPrivate && !f.IsStatic) &&
            t.GetField("teamVitalsBottom", All).FieldType == typeof(float) && t.GetField("pingVisibleMask", All).FieldType == typeof(int),
            "two private per-instance scalar fields");
        Type[] scalars = { typeof(void), typeof(bool), typeof(int), typeof(float) };
        Check(t.GetProperties(All).All(p => !p.CanWrite) &&
            t.GetMethods(All).All(m => !m.IsStatic && scalars.Contains(m.ReturnType) && m.GetParameters().All(p => scalars.Contains(p.ParameterType))),
            "no setters, ref/out or mutable collection results");
        Check(ResetStores(t.GetMethod("ClearPanel", All)).SequenceEqual(new[] { "teamVitalsBottom", "pingVisibleMask" }), "compiled reset stores height before mask");
        var legacy = a.GetType().GetProperty("teamVitalsBottom", All);
        Check(legacy != null && legacy.CanRead && !legacy.CanWrite && a.GetType().GetField("teamVitalsBottom", All) == null,
            "four-player reflection gets a property rather than a second field");
        Check(!ReferenceEquals(c, b.teamVitalsLayout), "distinct owners");
        Check(ReferenceEquals(new TeamHudPort(a).Layout, c) && ReferenceEquals(new TeamHudPort(b).Layout, b.teamVitalsLayout),
            "each draw port returns the original owner's layout");
        State(a, 0f, 0, "first initial layout"); State(b, 0f, 0, "second initial layout");
        b.teamVitalsLayout.MarkPingRowVisible(3); b.teamVitalsLayout.PublishPanelBottom(true, 37.5f);
        for (int subset = 0; subset < 16; subset++)
        {
            c.ClearPanel();
            State(a, 0f, 0, "begin fresh draw");
            int mask = 0;
            for (int slot = 3; slot >= 0; slot--)
            {
                if ((subset & (1 << slot)) == 0) continue;
                c.MarkPingRowVisible(slot); mask |= 1 << slot;
                State(a, 0f, mask, "sparse row, slot " + slot);
                c.MarkPingRowVisible(slot); State(a, 0f, mask, "repeat row is idempotent");
            }
            State(a, 0f, subset, "four-seat subset " + subset);
            c.PublishPanelBottom(true, 12.75f); State(a, 12.75f, subset, "occupying positive height");
            c.PublishPanelBottom(false, 120f); State(a, 0f, subset, "outside column clears a published height");
            c.PublishPanelBottom(true, -2f); State(a, 0f, subset, "negative height clamped");
            c.PublishPanelBottom(true, 0f); State(a, 0f, subset, "viewport top");
            State(b, 37.5f, 8, "other instance unaffected");
        }
        c.PublishPanelBottom(true, 51f);
        b.teamVitalsLayout.ClearPanel(); State(b, 0f, 0, "skipped panel discards height and rows");
        State(a, 51f, 15, "reverse isolation");
        c.ClearPanel(); State(a, 0f, 0, "draw followed by hidden frame");
        return checks;
    }
}
}
'@
$runtime = $runtime.Replace('/* actual HUD service and nested core */', $members[0]).Replace('/* actual owner, height readers and layout port */', $members[1])
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $runtime
$checks = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()
"PASS #2689 TeamVitalsLayoutCore $report C#5_runtime_checks=$checks masks=16/16 reset=height-then-mask"
