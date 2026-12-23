#requires -Version 7.0
# Offline only: Roslyn reads src; the compiled projection and test doubles live in memory.
$ErrorActionPreference = 'Stop'
$src = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) 'src'
$refs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location, [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location) +
    @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -Filter '*.dll' -File | ForEach-Object FullName)
$opts = '/langversion:5','/nowarn:1701,1702,0169,0414,0649'
Add-Type -ReferencedAssemblies $refs -CompilerOptions $opts -TypeDefinition @'
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W903Audit
{
    const string Core = "LobbyPanelInputSessionCore", Owner = "lobbyPanelInput";
    const string Ip = "ipField", Esc = "panelEscapeConsumedFrame";
    static readonly CSharpParseOptions C5 = new CSharpParseOptions(LanguageVersion.CSharp5);
    static void Need(bool ok, string why) { if (!ok) throw new InvalidOperationException(why); }
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static SyntaxNode Parse(string s, string path) { return CSharpSyntaxTree.ParseText(s, C5, path).GetRoot(); }
    static bool Raw(string s) { return s == Ip || s == Esc; }
    static bool StoredHere(SyntaxNode n)
    {
        var c = n.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
        return c != null && c.Identifier.ValueText == Core;
    }
    static SyntaxNode Target(IdentifierNameSyntax id)
    {
        SyntaxNode n = id;
        var m = n.Parent as MemberAccessExpressionSyntax;
        if (m != null && m.Name == n) n = m;
        while (n.Parent is ParenthesizedExpressionSyntax) n = n.Parent;
        return n;
    }
    static bool ByRef(SyntaxNode n)
    {
        var arg = n.Parent as ArgumentSyntax;
        return (arg != null && arg.RefKindKeyword.RawKind != 0) || n.Parent is RefExpressionSyntax || n.Parent.IsKind(SyntaxKind.AddressOfExpression);
    }
    static bool WriteOrEscape(SyntaxNode n)
    {
        var a = n.Parent as AssignmentExpressionSyntax;
        return (a != null && a.Left == n) || ByRef(n) || n.Parent is PostfixUnaryExpressionSyntax ||
            n.Parent.IsKind(SyntaxKind.PreIncrementExpression) || n.Parent.IsKind(SyntaxKind.PreDecrementExpression);
    }
    static void Scan(SyntaxNode root, List<string> uses)
    {
        foreach (var id in root.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            string name = id.Identifier.ValueText;
            if (!Raw(name) && name != Owner) continue;
            var n = Target(id);
            if (StoredHere(id))
            {
                Need(!ByRef(n), "core storage passed by reference: " + id.GetLocation().GetLineSpan());
                continue;
            }
            if (Raw(name))
            {
                Need(!WriteOrEscape(n), "external write/ref/out: " + id.GetLocation().GetLineSpan());
                Need(name != Esc, "raw frame escaped its owner: " + id.GetLocation().GetLineSpan());
                continue;
            }
            var propertyBridge = id.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
            if (n.Parent is ReturnStatementSyntax && Flat(n) == "owner.lobbyPanelInput" && propertyBridge != null)
            {
                var declaring = propertyBridge.Parent as StructDeclarationSyntax;
                string leaf = Path.GetFileName(root.SyntaxTree.FilePath);
                string type = declaring == null ? "" : declaring.Identifier.ValueText;
                Need((type == "LobbyBoardPort" && leaf == "EtgMultiplayerMenu.cs") ||
                    (type == "NetworkUiHost" && leaf == "EtgMultiplayerCorpsePresentation.cs"), "owner escape/rebind: " + n);
                Need((Flat(propertyBridge.Type) == "EtgMultiplayer.LobbyPanelInputSessionCore" ||
                    Flat(propertyBridge.Type) == "global::EtgMultiplayer.LobbyPanelInputSessionCore") &&
                    propertyBridge.Modifiers.ToString() == "internal" && propertyBridge.Identifier.ValueText == Owner &&
                    Flat(propertyBridge.AccessorList) == "{get{returnowner.lobbyPanelInput;}}", "owner escape/rebind: " + n);
                uses.Add(type + "/readonly bridge");
                continue;
            }
            var access = n.Parent as MemberAccessExpressionSyntax;
            Need(access != null && access.Expression == n, "owner escape/rebind: " + n);
            string member = access.Name.Identifier.ValueText;
            if (member == "Address")
            {
                var property = id.Ancestors().OfType<PropertyDeclarationSyntax>().Single();
                Need(property.Identifier.ValueText == Ip && !WriteOrEscape(access), "address getter");
                uses.Add("ipField/Address"); continue;
            }
            var call = access.Parent as InvocationExpressionSyntax;
            Need(call != null && call.Expression == access, "owner command escape: " + access);
            var method = id.Ancestors().OfType<MethodDeclarationSyntax>().First();
            if (n is MemberAccessExpressionSyntax && Flat(n) != "this.lobbyPanelInput")
            {
                var receiver = Flat(n);
                var declaring = method.Parent as ClassDeclarationSyntax;
                Need(declaring != null && method.ParameterList.Parameters.Count > 0 &&
                    ((receiver == "host.lobbyPanelInput" && declaring.Identifier.ValueText == "NetworkPresentationUi" &&
                      Flat(method.ParameterList.Parameters[0]) == "EtgMultiplayerPlugin.NetworkUiHosthost" &&
                      (method.Identifier.ValueText == "DrawPanel" || method.Identifier.ValueText == "TryConsumeNetworkPanelEscape")) ||
                     (receiver == "boardPort.lobbyPanelInput" && declaring.Identifier.ValueText == "LobbyBoardPresentation" &&
                      Flat(method.ParameterList.Parameters[0]) == "LobbyBoardPortboardPort" && method.Identifier.ValueText == "TickRuleCard")),
                    "owner escape/rebind: " + n);
            }
            uses.Add(method.Identifier.ValueText + "/" + member + Flat(call.ArgumentList));
        }
    }
    static MethodDeclarationSyntax Method(SyntaxNode root, string name)
    {
        return root.DescendantNodes().OfType<MethodDeclarationSyntax>().Single(m => m.Identifier.ValueText == name);
    }
    static ExpressionStatementSyntax Expr(SyntaxNode root, string prefix)
    {
        return root.DescendantNodes().OfType<ExpressionStatementSyntax>().Single(x => Flat(x).StartsWith(prefix, StringComparison.Ordinal));
    }
    static SyntaxNode PluginMember(SyntaxNode tree, string name)
    {
        return tree.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x => x.Identifier.ValueText == "EtgMultiplayerPlugin")
            .SelectMany(x => x.Members).Single(m =>
                (m is MethodDeclarationSyntax && ((MethodDeclarationSyntax)m).Identifier.ValueText == name) ||
                (m is StructDeclarationSyntax && ((StructDeclarationSyntax)m).Identifier.ValueText == name) ||
                (m is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)m).Identifier.ValueText == name) ||
                (m is EnumDeclarationSyntax && ((EnumDeclarationSyntax)m).Identifier.ValueText == name) ||
                (m is FieldDeclarationSyntax && ((FieldDeclarationSyntax)m).Declaration.Variables.Any(v => v.Identifier.ValueText == name)));
    }
    static string Port(SyntaxNode tree, string name, params string[] members)
    {
        var port = (StructDeclarationSyntax)PluginMember(tree, name);
        var selected = new List<MemberDeclarationSyntax>();
        selected.Add(port.Members.OfType<FieldDeclarationSyntax>().Single(x => x.Declaration.Variables.Any(v => v.Identifier.ValueText == "owner")));
        selected.Add(port.Members.OfType<ConstructorDeclarationSyntax>().Single());
        foreach (string member in members)
            selected.Add(port.Members.Single(x =>
                (x is PropertyDeclarationSyntax && ((PropertyDeclarationSyntax)x).Identifier.ValueText == member) ||
                (x is EnumDeclarationSyntax && ((EnumDeclarationSyntax)x).Identifier.ValueText == member) ||
                (x is MethodDeclarationSyntax && ((MethodDeclarationSyntax)x).Identifier.ValueText == member)));
        return port.WithMembers(SyntaxFactory.List(selected)).ToString();
    }
    static void VerifyCoreSymbols(CSharpCompilation compilation)
    {
        var core = compilation.GetTypeByMetadataName("EtgMultiplayer." + Core);
        Need(core != null, "core semantic symbol missing");
        int fields = 0, creates = 0;
        foreach (var tree in compilation.SyntaxTrees)
        {
            var root = tree.GetRoot();
            var names = new HashSet<string>(root.DescendantNodes().OfType<UsingDirectiveSyntax>()
                .Where(u => u.Alias != null).Select(u => u.Alias.Name.Identifier.ValueText));
            names.Add(Core);
            var model = compilation.GetSemanticModel(tree);
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
                if (names.Contains(f.Declaration.Type.GetLastToken().ValueText) &&
                    SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(f.Declaration.Type).Type, core))
                    fields += f.Declaration.Variables.Count;
            foreach (var x in root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>())
                if (names.Contains(x.Type.GetLastToken().ValueText) &&
                    SymbolEqualityComparer.Default.Equals(model.GetTypeInfo(x).Type, core))
                    creates++;
        }
        Need(fields == 1 && creates == 1, "semantic core ownership: fields=" + fields + ", creates=" + creates);
    }
    static MethodDeclarationSyntax Slice(MethodDeclarationSyntax method, string name, IEnumerable<StatementSyntax> statements)
    {
        return method.WithIdentifier(SyntaxFactory.Identifier(name))
            .WithBody(method.Body.WithStatements(SyntaxFactory.List(statements)));
    }
    static string ProductionBoardAliases(CSharpCompilation compilation, SyntaxNode lobby, MethodDeclarationSyntax page)
    {
        var ns = page.Ancestors().OfType<NamespaceDeclarationSyntax>().Single();
        var model = compilation.GetSemanticModel(lobby.SyntaxTree);
        var port = compilation.GetTypeByMetadataName("EtgMultiplayer.EtgMultiplayerPlugin+LobbyBoardPort");
        Need(port != null, "production LobbyBoardPort symbol missing");
        var aliases = new List<string>();
        foreach (var name in new[]{"LobbyBoardPort","NetworkMenuView"})
        {
            var directive = ns.Usings.Single(u => u.Alias != null && u.Alias.Name.Identifier.ValueText == name);
            var alias = model.GetDeclaredSymbol(directive) as IAliasSymbol;
            var expected = name == "LobbyBoardPort" ? port : port.GetTypeMembers("View").Single();
            Need(alias != null && SymbolEqualityComparer.Default.Equals(alias.Target, expected), "production alias target: " + name);
            aliases.Add(directive.ToString());
        }
        var parameter = (IdentifierNameSyntax)page.ParameterList.Parameters.Single().Type;
        var usedAlias = model.GetAliasInfo(parameter);
        Need(usedAlias != null && SymbolEqualityComparer.Default.Equals(usedAlias.Target, port), "production board parameter must use the alias");
        return string.Join("\n",aliases.ToArray());
    }
    public static string Project(string src, out string serviceMembers, out string serviceAliases, out string summary)
    {
        var paths = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        var roots = new Dictionary<string,SyntaxNode>();
        var uses = new List<string>();
        var coreFields = new List<string>();
        string owner = null, getter = null; int classes = 0;
        var trees = new List<SyntaxTree>();
        const string mod = "EtgMultiplayerMod.cs", key = "EtgMultiplayerKeyOptions.cs", menu = "EtgMultiplayerMenu.cs",
            ui = "EtgMultiplayerModPresentationUi.cs", lobby = "EtgMultiplayerLobbyPanel.cs", net = "EtgMultiplayerModNetworkHeartbeat.cs";
        const string corpse = "EtgMultiplayerCorpsePresentation.cs", recovery = "EtgMultiplayerRecoveryCompletion.cs",
            cultist = "EtgMultiplayerCultistSelection.cs";
        var named = new HashSet<string>(new[]{mod, key, menu, ui, lobby, net, corpse, recovery, cultist});
        foreach (string path in paths)
        {
            var root = Parse(File.ReadAllText(path), path);
            trees.Add(root.SyntaxTree);
            foreach (var tr in root.DescendantTrivia(descendIntoTrivia: true).Where(t => t.IsKind(SyntaxKind.DisabledTextTrivia)))
                Need(!Regex.IsMatch(tr.ToFullString(), @"\b(ipField|panelEscapeConsumedFrame|lobbyPanelInput|LobbyPanelInputSessionCore)\b"), "target in unaudited conditional arm: " + path);
            if (named.Contains(Path.GetFileName(path))) roots.Add(Path.GetFileName(path), root);
            foreach (var c in root.DescendantNodes().OfType<ClassDeclarationSyntax>().Where(x => x.Identifier.ValueText == Core))
            {
                classes++;
                Need(c.Modifiers.Any(SyntaxKind.SealedKeyword) && !c.Modifiers.Any(SyntaxKind.PartialKeyword), "single sealed core");
                Need(c.Members.OfType<PropertyDeclarationSyntax>().All(p => Flat(p) == "internalstringAddress{get{returnipField;}}"), "mutable property/surface");
                Need(c.Members.OfType<MethodDeclarationSyntax>().All(m => (Flat(m.ReturnType) == "void" || Flat(m.ReturnType) == "bool") && !m.ParameterList.Parameters.Any(p => p.Modifiers.Count != 0)), "mutable or by-ref command surface");
                Need(c.Members.All(m => m is FieldDeclarationSyntax || m is MethodDeclarationSyntax || m is PropertyDeclarationSyntax), "unexpected core member");
            }
            foreach (var f in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
                foreach (var v in f.Declaration.Variables)
                {
                    string name = v.Identifier.ValueText;
                    if (StoredHere(f))
                    {
                        if (f.Modifiers.Any(SyntaxKind.ConstKeyword)) { Need(Flat(f) == "internalconstintPanelAddressLimit=64;", "panel limit"); continue; }
                        Need(Raw(name) && f.Modifiers.Any(SyntaxKind.PrivateKeyword) && !f.Modifiers.Any(SyntaxKind.StaticKeyword), "private per-instance storage");
                        coreFields.Add(name);
                    }
                    else Need(!Raw(name), "external duplicate storage: " + name);
                    if (name == Owner)
                    {
                        Need(owner == null && ((TypeDeclarationSyntax)f.Parent).Identifier.ValueText == "EtgMultiplayerPlugin" &&
                            Flat(f) == "privatereadonly" + Core + Owner + "=new" + Core + "();", "one plugin instance owner");
                        owner = f.ToString();
                    }
                }
            foreach (var p in root.DescendantNodes().OfType<PropertyDeclarationSyntax>().Where(p => Raw(p.Identifier.ValueText)))
            {
                var declaringType = p.Parent as TypeDeclarationSyntax;
                if (declaringType != null && declaringType.Identifier.ValueText != "EtgMultiplayerPlugin") {
                    Need(p.Identifier.ValueText == Ip && Flat(p) == "internalstringipField{get{returnowner.ipField;}}","adapter must forward readonly");
                    continue;
                }
                Need(getter == null && Flat(p) == "privatestringipField{get{returnlobbyPanelInput.Address;}}", "plugin address getter only");
                getter = p.ToString();
            }
            Scan(root, uses);
        }
        Need(classes == 1 && owner != null && getter != null && coreFields.OrderBy(x => x).SequenceEqual(new[]{Ip, Esc}), "core declaration/ownership counts");
        var compilation = CSharpCompilation.Create("W903CoreSymbols", trees,
            new[]{MetadataReference.CreateFromFile(typeof(object).Assembly.Location)},
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        VerifyCoreSymbols(compilation);
        var alias = Parse("using Alias = EtgMultiplayer.LobbyPanelInputSessionCore; namespace EtgMultiplayer { class Second { Alias x = new Alias(); } }", "alias-negative").SyntaxTree;
        bool aliasRejected = false;
        try { VerifyCoreSymbols(compilation.AddSyntaxTrees(alias)); }
        catch (InvalidOperationException e) { aliasRejected = e.Message == "semantic core ownership: fields=2, creates=2"; }
        Need(aliasRejected, "alias-added core must fail with two real symbols");
        // This call inventory also rejects a new reset on frame tick, leave, or initialization.
        string[] expected = {"ipField/Address","ParseArgs/UseCommandLineTarget(target)","BeginClientConnection/RecordConnectionAddress(address)",
            "DrawPanel/AcceptPanelEdit(GUILayout.TextField(host.ipField,LobbyPanelInputSessionCore.PanelAddressLimit))","NetworkUiHost/readonly bridge","LobbyBoardPort/readonly bridge",
            "TryConsumeNetworkPanelEscape/WasEscapeConsumed(Time.frameCount)","TryConsumeNetworkPanelEscape/ConsumeEscape(Time.frameCount)",
            "TickNativeKeyRebind/ConsumeEscape(Time.frameCount)","TickRuleCard/ConsumeEscape(Time.frameCount)"};
        Need(uses.OrderBy(x => x).SequenceEqual(expected.OrderBy(x => x)), "unexpected owner use/reset site: " + string.Join(";", uses.ToArray()));
        string[] bad = {"this.ipField = null;", "this.ipField += x;", "this.panelEscapeConsumedFrame++;",
            "F(ref this.ipField);", "F(out this.panelEscapeConsumedFrame);", "F(lobbyPanelInput);", "F(ref ipField);", "F(out panelEscapeConsumedFrame);"};
        for (int i = 0; i < bad.Length; i++)
        {
            bool rejected = false;
            string type = i < 6 ? "Outside" : Core;
            try { Scan(Parse("class " + type + " { void M() { " + bad[i] + " } }", "negative"), new List<string>()); }
            catch (InvalidOperationException e) { rejected = e.Message.StartsWith(i < 5 ? "external write/ref/out:" : i == 5 ? "owner escape/rebind:" : "core storage passed by reference:"); }
            Need(rejected, "negative control missed: " + bad[i]);
        }

        var cli = Method(roots[mod], "ParseArgs").DescendantNodes().OfType<IfStatementSyntax>()
            .Single(x => Flat(x.Condition).StartsWith("ParseConnectTarget(args[i+1],"));
        var draw = Method(roots[ui], "DrawPanel"); var edit = Expr(draw, "host." + Owner + ".AcceptPanelEdit(");
        var drawBlock = (BlockSyntax)edit.Parent; var connect = drawBlock.Statements[drawBlock.Statements.IndexOf(edit) + 1];
        Need(Flat(connect).EndsWith("&&!host.listenFailed)host.BeginClientConnection(host.ipField);"), "connect consumes edited address");
        var native = Method(roots[menu], "CreateNativeNetworkMenu");
        var limit = Expr(native, "networkAddressInput.MaxLength="); var view = Expr(native, "networkAddressInput.Text=ipField;");
        var rules = Method(roots[lobby], "TickRuleCard").Body.Statements.SkipWhile(s => Flat(s) != "if(!boardPort.lobbyPanelState.ruleDialog.IsVisible)return;").ToArray();
        Need(rules.Length == 3 && rules.Any(r => Flat(r).Contains("lobbyPanelInput.ConsumeEscape(Time.frameCount);")), "rule Escape slice");
        var begin = Method(roots[menu], "BeginClientConnection");
        var revoke = Expr(begin, "sessionAdmission.RevokeTeamEntry(");
        Need(revoke.Parent == begin.Body, "direct connection must revoke old entry before switching peers");
        var setPeer = Expr(begin, "SetManualPeer(");
        int revokeAt = begin.Body.Statements.IndexOf(revoke), peerAt = begin.Body.Statements.IndexOf(setPeer);
        Need(revokeAt >= 0 && peerAt > revokeAt, "revocation must precede peer installation");
        var mutated = Slice(begin, "BeginClientConnectionWithoutRevocation", begin.Body.Statements.Remove(revoke));
        var swapped = Slice(begin, "BeginClientConnectionWithLateRevocation", begin.Body.Statements.Remove(revoke).Insert(peerAt, revoke));

        var panel = (PropertyDeclarationSyntax)PluginMember(roots[mod], "panelOpen");
        Need(panel.AccessorList.Accessors.Count == 1 && panel.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration),
            "production panelOpen must remain a getter");
        var menuTick = (MethodDeclarationSyntax)PluginMember(roots[menu], "TickNativeNetworkMenu");
        var menuBoard = Expr(menuTick, "TickSteamBoardPage(");
        var earlyExit = menuTick.Body.Statements.OfType<IfStatementSyntax>().Single(x => Flat(x.Condition) == "TryConsumeNetworkPanelEscape()");
        Need(earlyExit.Statement is ReturnStatementSyntax && earlyExit.Else == null, "Escape must return before native Back");
        var back = Expr(menuTick, "BackFromNetworkMenu(").Ancestors().OfType<IfStatementSyntax>().First();
        int first = menuTick.Body.Statements.IndexOf(menuBoard), last = menuTick.Body.Statements.IndexOf(back);
        Need(first >= 0 && menuTick.Body.Statements.IndexOf(earlyExit) == last - 1 && first < last - 1, "board tick -> Escape early return -> native Back");
        var menuSlice = menuTick.Body.Statements.Skip(first).Take(last - first + 1).ToArray();
        var boardForwarder = (MethodDeclarationSyntax)PluginMember(roots[menu], "TickSteamBoardPage");
        var forwardCall = (InvocationExpressionSyntax)boardForwarder.Body.Statements.OfType<ExpressionStatementSyntax>().Single().Expression;
        var receiver = (MemberAccessExpressionSyntax)forwardCall.Expression;
        Need(receiver.Name.Identifier.ValueText == "TickSteamBoardPage", "actual board forwarder target");
        var noRuleForward = boardForwarder.ReplaceNode(receiver.Name, SyntaxFactory.IdentifierName("TickSteamBoardPageWithoutRuleCall"))
            .WithIdentifier(SyntaxFactory.Identifier("TickSteamBoardPageWithoutRuleCall"));
        var noRuleMenuCall = menuBoard.ReplaceNode(((InvocationExpressionSyntax)menuBoard.Expression).Expression,
            SyntaxFactory.IdentifierName("TickSteamBoardPageWithoutRuleCall"));
        var board = Method(roots[lobby], "TickSteamBoardPage");
        var callRule = Expr(board, "TickRuleCard(boardPort");
        int ruleAt = board.Body.Statements.IndexOf(callRule);
        Need(ruleAt == 3, "board tick projection must include both entrance guards and rule call");
        var boardPrefix = board.Body.Statements.Take(ruleAt + 1).ToArray();
        serviceAliases = ProductionBoardAliases(compilation, roots[lobby], board);
        var rule = Method(roots[lobby], "TickRuleCard");
        serviceMembers = "internal sealed class NetworkPresentationUi {\n" + Method(roots[ui], "TryConsumeNetworkPanelEscape") +
            "\ninternal void DrawPanel(EtgMultiplayerPlugin.NetworkUiHost host, int id) {\n" + edit + "\n" + connect + "\n}}\n" +
            "internal sealed class LobbyBoardPresentation {\n" +
            Slice(rule, "TickRuleCard", rules) + "\n" +
            Slice(board, "TickSteamBoardPage", boardPrefix) + "\n" +
            Slice(board, "TickSteamBoardPageWithoutRuleCall", boardPrefix.Where(s => s != callRule)) +
            "\nvoid EnsureSteamBoardControls(LobbyBoardPort boardPort) {}" +
            "\nvoid CloseRuleDialog(LobbyBoardPort boardPort, bool selected) { boardPort.lobbyPanelState.closing(selected); }\n}\n";
        summary = "Roslyn src=" + paths.Length + "; semantic readonly core fields/allocations=1/1; private state=2; external writes/ref/out/mutable escapes=0/0/0; source negatives=" + (bad.Length + 1) + "/" + (bad.Length + 1);
        return owner + "\n" + getter + "\n" + panel + "\n" + PluginMember(roots[recovery], "coopRecoveryInteraction") +
            "\n" + PluginMember(roots[cultist], "clientTeamEntryGranted") + "\n" + Method(roots[net], "ParseConnectTarget") +
            "\n" + begin + "\n" + mutated + "\n" + swapped + "\n" + Method(roots[key], "TickNativeKeyRebind") +
            "\n" + Method(roots[key], "CommitRebindKey") + "\n" + Method(roots[key], "MultiplayerKey") +
            "\n" + Method(roots[key], "MultiplayerKeyLabel") +
            "\n" + PluginMember(roots[menu], "NetworkMenuView") +
            "\n" + boardForwarder + "\n" + noRuleForward +
            "\n" + Slice(menuTick, "TickNativeNetworkMenu", menuSlice) +
            "\n" + Slice(menuTick, "TickNativeNetworkMenuWithoutBoardCall", menuSlice.Where(s => s != menuBoard)) +
            "\n" + Slice(menuTick, "TickNativeNetworkMenuWithoutEarlyReturn", menuSlice.Where(s => s != earlyExit)) +
            "\n" + Slice(menuTick, "TickNativeNetworkMenuWithoutRuleCall",
                menuSlice.Select(s => s == menuBoard ? noRuleMenuCall : s)) +
            "\n" + PluginMember(roots[corpse], "networkPresentationUi") +
            "\n" + PluginMember(roots[corpse], "TryConsumeNetworkPanelEscape") +
            "\n" + PluginMember(roots[corpse], "DrawPanel") + "\n" + PluginMember(roots[menu], "TickRuleCard") +
            "\n" + Port(roots[corpse], "NetworkUiHost", "lobbyPanelInput", "ipField", "listenFailed", "BeginClientConnection",
                "MenuText", "panelOpen", "nativeRebindTarget", "coopRecoveryInteraction", "SyncNetworkPanelInputLock", "LogBoth") +
            "\n" + Port(roots[menu], "LobbyBoardPort", "lobbyPanelInput", "lobbyPanelState", "View", "networkMenuView", "TeamRoomOpen") +
            "\nvoid Cli(string[] args, int i) { IPEndPoint target;\n" + cli +
            "\n}\nvoid NativeAddress() {\n" + limit + "\n" + view + "\n}";
    }
}
'@

$summary = ''
$services = ''
$aliases = ''
$members = [W903Audit]::Project($src, [ref]$services, [ref]$aliases, [ref]$summary)
$core = [IO.File]::ReadAllText((Join-Path $src 'Runtime/EtgMultiplayerLobbyPanelInputSessionCore.cs'))
$fixture = @'
    readonly SessionAdmissionTransitionsCore sessionAdmission = new SessionAdmissionTransitionsCore();
    readonly RunIdentityHelloStateCore runIdentityHello = new RunIdentityHelloStateCore();
    internal enum KeyCode { None, Escape, Space, Tab, Return, Home, End, T, H, Mouse0=100, Mouse6=106 }
    internal static class Time { internal static int frameCount; internal static float unscaledTime; }
    internal static class Input {
        internal static KeyCode pressed; internal static int reads;
        internal static bool anyKeyDown { get { return pressed != KeyCode.None; } }
        internal static bool GetKeyDown(KeyCode k) { reads++; return pressed==k; }
    }
    internal class Button { internal bool WasPressed; }
    internal class Actions { internal Button CancelAction=new Button(); }
    internal class BraveInput { internal static BraveInput PlayerlessInstance=new BraveInput(); internal Actions ActiveActions=new Actions(); }
    internal class Widget { internal int MaxLength; internal string Text; internal bool IsVisible=true; }
    class Modal {
        internal Widget ModalKeyBindingDialog=new Widget(), ruleDialog=new Widget();
        internal Action clearing;
        internal void ClearModalKeyBindingDialog(object a,object b) { clearing(); }
    }
    class Rebind { internal float nativeRebindArmedAt; }
    internal static class dfGUIManager {
        internal static object top;
        internal static bool ModalStackContainsControl(object x) { return top==x; }
        internal static object GetModalControl() { return top; }
    }
    internal static class GUILayout {
        internal static int limit; internal static string next, previous; internal static bool click;
        internal static string TextField(string current,int max) { limit=max; previous=current; return next.Length>max ? next.Substring(0,max) : next; }
        internal static bool Button(string text) { return click; }
    }
    static class Log { internal static void LogWarning(string s) {} }
    enum LinkState { Connecting, Connected }
    class Cfg { internal int Value=30020; }
    struct PeerHandle { internal bool IsValid; }
    class Udp { internal bool valid=true; internal PeerHandle HandleFor(IPEndPoint ep) { return new PeerHandle{IsValid=valid}; } }
    class State {
        internal Action<string> mark;
        internal void SetLinkError(string s) { mark("reject"); } internal void SetLink(LinkState v) { mark("cli"); }
        internal void SetLinkWithError(LinkState v,string e) { mark("link"); } internal void SetSinceLastRx(float v) { mark("rx"); }
        internal void PrepareJoin() { mark("join"); }
    }
    internal sealed class LobbyPanelState {
        internal readonly EtgMultiplayer.LobbyBoardPresentation Presentation = new EtgMultiplayer.LobbyBoardPresentation();
        internal readonly Widget ruleDialog = new Widget();
        internal Action<bool> closing;
    }
    readonly LobbyPanelState lobbyPanelState=new LobbyPanelState();
    readonly Modal multiplayerOptionsMenu=new Modal(); readonly Rebind keyOptionsTailState=new Rebind();
    readonly Widget networkAddressInput=new Widget(); readonly Cfg cfgRemotePort=new Cfg(); readonly Udp udpTransport=new Udp();
    readonly State connectionState=new State(),sessionAuthority=new State(); IPEndPoint pendingConnectEndpoint; PeerHandle manualPeer;
    int nativeRebindTarget=-1, syncs, modals, rules; bool hosting,HasManualPeer,listenFailed,same,udpAllowed=true;
    readonly List<string> events=new List<string>(); static int checks;
    EtgMultiplayerPlugin() {
        lobbyPanelState.closing=CloseRuleDialog;
        connectionState.mark=sessionAuthority.mark=Mark;
        multiplayerOptionsMenu.clearing=delegate { Check(lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"rebind marks before closing"); modals++; };
    }
    void Mark(string what) { events.Add(what+"="+ipField); }
    void LogBoth(string s) { Mark("log"); }
    void CloseRuleDialog(bool selected) {
        if(selected){ Check(lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"rule marks before closing"); rules++; }
        lobbyPanelState.ruleDialog.IsVisible=false;
        if(dfGUIManager.top==lobbyPanelState.ruleDialog) dfGUIManager.top=null;
    }
    // Surrounding UI operations are outside the projection; Back and foyer transition are distinguishable.
    NetworkMenuView networkMenuView=NetworkMenuView.Steam;
    LinkState link=LinkState.Connecting;
    bool roomOpen=true, IsClient;
    int mySlot=1, backs;
    readonly object networkMenu=new object();
    readonly Navigation networkLobbyNavigation=new Navigation(), foyerLobbySelection=new Navigation();
    class Navigation {
        internal void Refresh(object menu) {}
        internal void Collapse() { throw new Exception("unexpected foyer collapse"); }
    }
    bool TeamRoomOpen() { return roomOpen; }
    void TickSteamBrowserPage() {} void TickSteamCreatePage() {}
    void LayoutNativeNetworkMenu() {} void TickAddressClipboardShortcuts() {}
    void EnterFoyerFromNetworkMenu() { throw new Exception("unexpected foyer enter"); }
    void BackFromNetworkMenu() { backs++; }
    void ArmBoardCancel(int frame) {
        Time.frameCount=frame; Input.pressed=KeyCode.None;
        BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=true;
        lobbyPanelState.ruleDialog.IsVisible=true;
        dfGUIManager.top=lobbyPanelState.ruleDialog;
        coopRecoveryInteraction.CloseNetworkPanel();
    }
    bool BlockedBoardBack(int rulesBefore, int backsBefore) {
        return rules==rulesBefore+1 && backs==backsBefore && lobbyPanelInput.WasEscapeConsumed(Time.frameCount);
    }
    void SyncNetworkPanelInputLock() { Check(!panelOpen && lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"close then mark before syncing"); syncs++; }
    sealed class Binding { internal KeyCode Value; }
    sealed class Preferences { internal Action Save; }
    readonly Binding cfgToggleKey=new Binding(), cfgShareKey=new Binding(), cfgInviteKey=new Binding(),
        cfgPickupCycleKey=new Binding(), cfgDropInfoToggleKey=new Binding(), cfgSignalWheelKey=new Binding(), cfgPingKey=new Binding();
    readonly Preferences Config=new Preferences();
    KeyCode DropInfoToggleKey { get { return cfgDropInfoToggleKey.Value; } }
    void RefreshKeyConflicts() { Mark("refresh"); }
    void ShowKeyConflict(int target) { Mark("show"+target); }
    void RefreshMultiplayerKeyRows() { Mark("rows"); }
    void RebindKeys() {
        var bindings=new[]{ cfgToggleKey,cfgShareKey,cfgInviteKey,cfgPickupCycleKey,cfgDropInfoToggleKey,cfgSignalWheelKey,cfgPingKey };
        var keys=new[]{ KeyCode.Space,KeyCode.Tab,KeyCode.Return,KeyCode.Home,KeyCode.End,KeyCode.T,KeyCode.H };
        lobbyPanelInput.AcceptPanelEdit("");
        CommitRebindKey(0,KeyCode.None); CommitRebindKey(1,KeyCode.Escape);
        CommitRebindKey(-1,KeyCode.Home); CommitRebindKey(7,KeyCode.End);
        Check(events.Count==0 && Array.TrueForAll(bindings,entry=>entry.Value==KeyCode.None),"ignored keys and invalid targets");
        multiplayerOptionsMenu.clearing=delegate { Mark("close"); };
        for(int target=0;target<keys.Length;target++) {
            events.Clear(); nativeRebindTarget=target;
            Config.Save=delegate {
                Check(bindings[target].Value==keys[target],"write before saving");
                Mark("save");
                if(target==3)throw new InvalidOperationException("offline save failure");
            };
            Time.unscaledTime=0.1f; Input.pressed=keys[target]; TickNativeKeyRebind();
            Time.unscaledTime=0.25f; Input.pressed=KeyCode.Mouse0; TickNativeKeyRebind();
            Check(nativeRebindTarget==target && events.Count==0,"arming interval and mouse ignored");
            Input.pressed=keys[target]; TickNativeKeyRebind();
            string expected="save=,"+(target==3?"log=,":"")+"log=,refresh=,show"+target+"=,rows=,close=";
            Check(nativeRebindTarget==-1 && string.Join(",",events)==expected,"save, report, refresh, show, update rows and close");
            for(int index=0;index<keys.Length;index++) {
                KeyCode value=index<=target?keys[index]:KeyCode.None;
                Check(bindings[index].Value==value && MultiplayerKey(index)==value,"only selected binding changes");
            }
        }
    }
    static string MenuText(string english,string chinese) { return english; }
    bool UseUdpTransport() { return udpAllowed; } bool ReconnectCurrentClient(PeerHandle h) { return same; }
    void LeaveNetworkSession(string reason,bool notify) { Mark("leave"); } void ClearPeersAndEnemiesForEntry() { Mark("clear"); }
    readonly List<bool> grantAtPeerInstall=new List<bool>();
    void PrepareClientRecovery(PeerHandle h) { Mark("prepare"); }
    void SetManualPeer(PeerHandle h) { grantAtPeerInstall.Add(sessionAdmission.ClientTeamEntryGranted); Mark("peer"); }
    bool RevokedBeforePeerInstall() { return grantAtPeerInstall.Count==1 && !grantAtPeerInstall[0]; }
    static string ConnectionText(PeerHandle h) { return "stub"; }
    static void Check(bool yes,string label) { if(!yes)throw new Exception(label); checks++; }
    static bool PortOwns(EtgMultiplayerPlugin expected, NetworkUiHost network, LobbyBoardPort board)
    { return ReferenceEquals(network.lobbyPanelInput, expected.lobbyPanelInput) && ReferenceEquals(board.lobbyPanelInput, expected.lobbyPanelInput); }
    static void RequiresRevocation(EtgMultiplayerPlugin plugin)
    { if(plugin.sessionAdmission.ClientTeamEntryGranted) throw new InvalidOperationException("old room still granted"); }
    public static int Exercise()
    {
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        var netA=new NetworkUiHost(a); var netB=new NetworkUiHost(b);
        var boardA=new LobbyBoardPort(a); var boardB=new LobbyBoardPort(b);
        Check(PortOwns(a,netA,boardA) && PortOwns(b,netB,boardB),"real ports retain their owners");
        Check(!PortOwns(a,netB,boardA) && !PortOwns(a,netA,boardB),"wrong owner must fail identity on either port");
        bool nullNetwork=false, nullBoard=false;
        try { PortOwns(a,new NetworkUiHost(null),boardA); } catch(NullReferenceException){nullNetwork=true;}
        try { PortOwns(a,netA,new LobbyBoardPort(null)); } catch(NullReferenceException){nullBoard=true;}
        Check(nullNetwork && nullBoard,"null owner must not resolve via either port");
        a.sessionAdmission.ObserveTeamEntryGrant(0);
        a.sessionAdmission.ObserveTeamEntryGrant(2);
        Check(!a.sessionAdmission.ClientTeamEntryGranted,"denied and non-grant values cannot grant entry");
        a.sessionAdmission.ObserveTeamEntryGrant(1);
        Check(a.sessionAdmission.ClientTeamEntryGranted && !b.sessionAdmission.ClientTeamEntryGranted,"actual entry grant is per session");
        Check(a.lobbyPanelInput!=b.lobbyPanelInput && a.ipField=="127.0.0.1" && b.ipField=="127.0.0.1","per-instance default address");
        Check(a.lobbyPanelInput.WasEscapeConsumed(-1) && !a.lobbyPanelInput.WasEscapeConsumed(0) && b.lobbyPanelInput.WasEscapeConsumed(-1),"frame default -1, not zero");
        a.Cli(new[]{"-etgm-connect","invalid"},0);
        Check(a.pendingConnectEndpoint==null && a.events.Count==0 && a.ipField=="127.0.0.1","invalid CLI preserves address");
        a.Cli(new[]{"-etgm-connect"," 192.0.2.3:3210 "},0);
        Check(a.pendingConnectEndpoint.Port==3210 && a.ipField=="192.0.2.3" && a.events.Single()=="cli=192.0.2.3","parsed CLI host only, installed before link");
        a.NativeAddress(); Check(a.networkAddressInput.MaxLength==64 && a.networkAddressInput.Text==a.ipField,"native input limit and display");
        foreach(int len in new[]{63,64,65}){
            string before=a.ipField; GUILayout.next=new string('x',len); a.DrawPanel(0);
            Check(GUILayout.previous==before && GUILayout.limit==64 && a.ipField.Length==Math.Min(len,64),"panel boundary "+len);
        }
        GUILayout.next="  editing  "; a.DrawPanel(0); Check(a.ipField==GUILayout.next,"no trim during edit");
        string old=a.ipField, raw="  198.51.100.15:4231  ", dest=raw.Trim();
        a.listenFailed=true; Check(!a.BeginClientConnection(raw) && a.ipField==old,"listen failure preserves draft"); a.listenFailed=false;
        Check(!a.BeginClientConnection("invalid") && a.ipField==old,"parse failure preserves draft");
        a.udpAllowed=false; Check(!a.BeginClientConnection(raw) && a.ipField==old,"transport refusal preserves draft"); a.udpAllowed=true;
        a.udpTransport.valid=false; Check(!a.BeginClientConnection(raw) && a.ipField==old,"invalid handle preserves draft"); a.udpTransport.valid=true;
        Check(a.sessionAdmission.ClientTeamEntryGranted,"wrong or denied targets retain old grant");
        a.same=true;
        Check(a.BeginClientConnection(raw) && a.ipField==old && a.sessionAdmission.ClientTeamEntryGranted,"reconnecting existing target preserves draft and entry grant");
        a.same=false;
        a.events.Clear(); a.hosting=true; a.runIdentityHello.DeferForMissingFingerprint(); Check(!a.runIdentityHello.TryBeginHello(true,0f),"hello was delayed before connection");
        Check(a.BeginClientConnection(raw) && a.ipField==dest && a.runIdentityHello.TryBeginHello(true,0f),"successful direct connect trims and retains submitted port");
        RequiresRevocation(a);
        Check(!a.sessionAdmission.ClientTeamEntryGranted && a.RevokedBeforePeerInstall(),"replacement revokes old entry at SetManualPeer boundary");
        var mutant=new EtgMultiplayerPlugin(); mutant.hosting=true;
        mutant.sessionAdmission.ObserveTeamEntryGrant(1);
        Check(mutant.BeginClientConnectionWithoutRevocation(raw),"mutant reaches new room without compile or setup failure");
        bool missingRevocation=false;
        try { RequiresRevocation(mutant); } catch(InvalidOperationException e){missingRevocation=e.Message=="old room still granted";}
        Check(missingRevocation && !mutant.RevokedBeforePeerInstall(),"removing real Menu RevokeTeamEntry fails old-room predicate at boundary and afterward");
        var late=new EtgMultiplayerPlugin(); late.hosting=true;
        late.sessionAdmission.ObserveTeamEntryGrant(1);
        Check(late.BeginClientConnectionWithLateRevocation(raw) && !late.sessionAdmission.ClientTeamEntryGranted,
            "swapped production statements still revoke eventually");
        Check(late.grantAtPeerInstall.Count==1 && !late.RevokedBeforePeerInstall() && late.grantAtPeerInstall[0],
            "late revocation fails same peer-boundary predicate");
        string[] order={"leave","prepare","join","peer","link","rx","log"};
        Check(a.events.SequenceEqual(order.Select(x=>x+"="+(x=="log"?dest:old))),"old draft during teardown and setup, new address before log");
        a.hosting=false; a.events.Clear(); GUILayout.next="  203.0.113.42:2345  "; GUILayout.click=true; a.DrawPanel(0); GUILayout.click=false;
        Check(a.ipField=="203.0.113.42:2345" && a.events[0]=="clear="+GUILayout.next,"connect uses this edit, fresh entry does not lose it");
        Check(b.ipField=="127.0.0.1" && !b.lobbyPanelInput.WasEscapeConsumed(0),"editing/connecting does not affect other owner");

        Time.frameCount=41; Time.unscaledTime=1f; Input.pressed=KeyCode.Escape; a.nativeRebindTarget=1; a.coopRecoveryInteraction.OpenNetworkPanel();
        a.TickNativeKeyRebind(); int reads=Input.reads;
        Check(a.nativeRebindTarget==-1 && a.modals==1 && a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==0 && Input.reads==reads,"rebind prevents another close/poll that frame");
        Check(!b.lobbyPanelInput.WasEscapeConsumed(41),"frame isolation");
        Time.frameCount=42; Input.pressed=KeyCode.None; a.TickRuleCard();
        Check(!a.lobbyPanelInput.WasEscapeConsumed(42) && a.lobbyPanelInput.WasEscapeConsumed(41),"no per-frame reset on unrelated dialog");
        a.lobbyPanelState.ruleDialog.IsVisible=true; dfGUIManager.top=a.lobbyPanelState.ruleDialog;
        BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=true; a.TickRuleCard(); reads=Input.reads;
        Check(a.rules==1 && a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==0 && reads==Input.reads,"rule-card controller cancel consumes shared frame");
        Time.frameCount=43; BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=false;
        Check(!a.TryConsumeNetworkPanelEscape() && a.panelOpen,"fresh frame/no input leaves panel open");
        Input.pressed=KeyCode.Escape; a.nativeRebindTarget=2; Check(!a.TryConsumeNetworkPanelEscape() && a.panelOpen,"active rebind owns Escape");
        a.nativeRebindTarget=-1; a.coopRecoveryInteraction.CloseNetworkPanel(); Check(!a.TryConsumeNetworkPanelEscape(),"closed panel does not consume");
        a.coopRecoveryInteraction.OpenNetworkPanel(); Check(a.TryConsumeNetworkPanelEscape() && !a.panelOpen && a.syncs==1,"fresh Escape closes panel once");
        a.coopRecoveryInteraction.OpenNetworkPanel(); reads=Input.reads; Check(a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==1 && reads==Input.reads,"same-frame reopen never closes twice");
        a.events.Clear(); a.hosting=true; Check(a.BeginClientConnection(raw) && a.lobbyPanelInput.WasEscapeConsumed(43),"replacement/leave preserves frame");
        Time.frameCount=44; Check(a.lobbyPanelInput.WasEscapeConsumed(43) && !a.lobbyPanelInput.WasEscapeConsumed(44) && b.lobbyPanelInput.WasEscapeConsumed(-1),"new frame eligible, old stamp retained, owners isolated");
        var tick=new EtgMultiplayerPlugin();
        tick.ArmBoardCancel(100); reads=Input.reads;
        tick.TickNativeNetworkMenu();
        Check(tick.BlockedBoardBack(0,0) && Input.reads==reads+1, "real menu tick consumes before Back without repoll in same frame");
        Time.frameCount=101; tick.TickNativeNetworkMenu();
        Check(tick.rules==1 && tick.backs==1 && !tick.lobbyPanelInput.WasEscapeConsumed(101), "next-frame controller cancel can reach Back");
        var closedRoom=new EtgMultiplayerPlugin(); closedRoom.roomOpen=false; closedRoom.ArmBoardCancel(102);
        closedRoom.TickNativeNetworkMenu();
        Check(closedRoom.rules==0 && closedRoom.backs==1, "closed room cannot run the rule dialog cancel path");
        var noBoard=new EtgMultiplayerPlugin(); noBoard.ArmBoardCancel(103);
        noBoard.TickNativeNetworkMenuWithoutBoardCall();
        Check(!noBoard.BlockedBoardBack(0,0) && noBoard.rules==0 && noBoard.backs==1, "delete actual Menu board call breaks same-frame suppression");
        var noRule=new EtgMultiplayerPlugin(); noRule.ArmBoardCancel(104);
        noRule.TickNativeNetworkMenuWithoutRuleCall();
        Check(!noRule.BlockedBoardBack(0,0) && noRule.rules==0 && noRule.backs==1, "delete actual board rule call breaks same-frame suppression");
        var noReturn=new EtgMultiplayerPlugin(); noReturn.ArmBoardCancel(105);
        noReturn.TickNativeNetworkMenuWithoutEarlyReturn();
        Check(!noReturn.BlockedBoardBack(0,0) && noReturn.rules==1 && noReturn.backs==1 &&
            noReturn.lobbyPanelInput.WasEscapeConsumed(105), "delete actual Menu early return lets the same cancel Back");
        var keyboard=new EtgMultiplayerPlugin(); keyboard.ArmBoardCancel(106);
        BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=false;
        Input.pressed=KeyCode.Escape;
        keyboard.TickNativeNetworkMenu();
        Check(keyboard.BlockedBoardBack(0,0), "keyboard Escape also blocks same-frame Back on the real menu route");
        new EtgMultiplayerPlugin().RebindKeys();
        return checks;
    }
'@
$interaction = [IO.File]::ReadAllText((Join-Path $src 'Gameplay/ItemsAndOther/Coop/EtgMultiplayerCoopRecoveryInteractionCore.cs'))
$admission = [IO.File]::ReadAllText((Join-Path $src 'Session/EtgMultiplayerSessionAdmissionTransitionsCore.cs'))
$helloPath = Join-Path $src 'Session/EtgMultiplayerRunIdentityHelloStateCore.cs'
$helloType = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($helloPath)).GetRoot().Members[0].Members[0]
$helloNames = 'remainingHelloSeconds','RequestImmediateHello','TryBeginHello','DeferForMissingFingerprint'
$helloMembers = @($helloType.Members | Where-Object {$_.Identifier.ValueText -cin $helloNames -or $_.Declaration.Variables.Identifier.ValueText -cin $helloNames})
if ($helloType.Identifier.ValueText -cne 'RunIdentityHelloStateCore' -or $helloMembers.Count -ne $helloNames.Count) { throw 'Expected the actual hello timer slice' }
$hello = 'namespace EtgMultiplayer { internal sealed class RunIdentityHelloStateCore {' + ($helloMembers -join [Environment]::NewLine) + '} }'
$unit = "using System; using System.Net.Sockets; using System.Collections.Generic; using System.Linq;" + [Environment]::NewLine + ($core,$interaction,$admission.Replace('using System;',''),$hello -join [Environment]::NewLine) +
    [Environment]::NewLine + 'namespace EtgMultiplayer {' + $aliases + [Environment]::NewLine + '
using Time = EtgMultiplayer.EtgMultiplayerPlugin.Time;
using Input = EtgMultiplayer.EtgMultiplayerPlugin.Input;
using KeyCode = EtgMultiplayer.EtgMultiplayerPlugin.KeyCode;
using BraveInput = EtgMultiplayer.EtgMultiplayerPlugin.BraveInput;
using GUILayout = EtgMultiplayer.EtgMultiplayerPlugin.GUILayout;
using dfGUIManager = EtgMultiplayer.EtgMultiplayerPlugin.dfGUIManager;
public sealed class EtgMultiplayerPlugin {' + [Environment]::NewLine +
    $members + [Environment]::NewLine + $fixture + [Environment]::NewLine + '}' + $services + '}'
$types = @(Add-Type -TypeDefinition $unit -CompilerOptions $opts -ErrorAction Stop -PassThru |
    Where-Object FullName -CEQ 'EtgMultiplayer.EtgMultiplayerPlugin')
if ($types.Count -ne 1) { throw 'Expected one compiled EtgMultiplayerPlugin fixture' }
$n = $types[0].GetMethod('Exercise').Invoke($null, $null)
"PASS T3-P2-W9-03; $summary; strict C#5 in-memory behavioral checks=$n; negatives=16/16 (8 original + alias + wrong owner + null owner + missing revoke + late revoke + missing Menu board call + missing board rule call + missing Escape early return); offline only"
