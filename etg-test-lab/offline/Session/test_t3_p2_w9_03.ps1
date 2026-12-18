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
    public static string Project(string src, out string summary)
    {
        var paths = Directory.GetFiles(src, "*.cs", SearchOption.AllDirectories);
        var roots = new Dictionary<string,SyntaxNode>();
        var uses = new List<string>();
        var coreFields = new List<string>();
        string owner = null, getter = null; int creates = 0, classes = 0;
        const string mod = "EtgMultiplayerMod.cs", key = "EtgMultiplayerKeyOptions.cs", menu = "EtgMultiplayerMenu.cs",
            ui = "EtgMultiplayerModPresentationUi.cs", lobby = "EtgMultiplayerLobbyPanel.cs", net = "EtgMultiplayerModNetworkHeartbeat.cs";
        var named = new HashSet<string>(new[]{mod, key, menu, ui, lobby, net});
        foreach (string path in paths)
        {
            var root = Parse(File.ReadAllText(path), path);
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
            creates += root.DescendantNodes().OfType<ObjectCreationExpressionSyntax>().Count(x => x.Type.GetLastToken().ValueText == Core);
            Scan(root, uses);
        }
        Need(classes == 1 && creates == 1 && owner != null && getter != null && coreFields.OrderBy(x => x).SequenceEqual(new[]{Ip, Esc}), "core declaration/ownership counts");
        // This call inventory also rejects a new reset on frame tick, leave, or initialization.
        string[] expected = {"ipField/Address","ParseArgs/UseCommandLineTarget(target)","BeginClientConnection/RecordConnectionAddress(address)",
            "DrawPanel/AcceptPanelEdit(GUILayout.TextField(ipField,LobbyPanelInputSessionCore.PanelAddressLimit))",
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
        var draw = Method(roots[ui], "DrawPanel"); var edit = Expr(draw, Owner + ".AcceptPanelEdit(");
        var drawBlock = (BlockSyntax)edit.Parent; var connect = drawBlock.Statements[drawBlock.Statements.IndexOf(edit) + 1];
        Need(Flat(connect).EndsWith("&&!listenFailed)BeginClientConnection(ipField);"), "connect consumes edited address");
        var native = Method(roots[menu], "CreateNativeNetworkMenu");
        var limit = Expr(native, "networkAddressInput.MaxLength="); var view = Expr(native, "networkAddressInput.Text=ipField;");
        var rules = Method(roots[lobby], "TickRuleCard").Body.Statements.SkipWhile(s => Flat(s) != "if(!lobbyPanelState.ruleDialog.IsVisible)return;").ToArray();
        Need(rules.Length == 3 && rules.Any(r => Flat(r).Contains("lobbyPanelInput.ConsumeEscape(Time.frameCount);")), "rule Escape slice");
        summary = "Roslyn src=" + paths.Length + "; original-owner fields=0; readonly owner=1; private state=2; external writes/ref/out/mutable escapes=0/0/0; negatives=" + bad.Length + "/" + bad.Length;
        return owner + "\n" + getter + "\n" + Method(roots[net], "ParseConnectTarget") + "\n" + Method(roots[ui], "TryConsumeNetworkPanelEscape") +
            "\n" + Method(roots[menu], "BeginClientConnection") + "\n" + Method(roots[key], "TickNativeKeyRebind") +
            "\nvoid Cli(string[] args, int i) { IPEndPoint target;\n" + cli + "\n}\nvoid DrawAddress() {\n" + edit + "\n" + connect +
            "\n}\nvoid NativeAddress() {\n" + limit + "\n" + view + "\n}\nvoid RuleInput() {\n" + string.Join("\n",rules.Select(r => r.ToString()).ToArray()) + "\n}";
    }
}
'@

$summary = ''
$members = [W903Audit]::Project($src, [ref]$summary)
$core = [IO.File]::ReadAllText((Join-Path $src 'Runtime/EtgMultiplayerLobbyPanelInputSessionCore.cs'))
$fixture = @'
    enum KeyCode { None, Escape, Space, Mouse0=100, Mouse6=106 }
    static class Time { internal static int frameCount; internal static float unscaledTime; }
    static class Input {
        internal static KeyCode pressed; internal static int reads;
        internal static bool anyKeyDown { get { return pressed != KeyCode.None; } }
        internal static bool GetKeyDown(KeyCode k) { reads++; return pressed==k; }
    }
    class Button { internal bool WasPressed; }
    class Actions { internal Button CancelAction=new Button(); }
    class BraveInput { internal static BraveInput PlayerlessInstance=new BraveInput(); internal Actions ActiveActions=new Actions(); }
    class Widget { internal int MaxLength; internal string Text; internal bool IsVisible=true; }
    class Modal {
        internal Widget ModalKeyBindingDialog=new Widget(), ruleDialog=new Widget();
        internal Action clearing;
        internal void ClearModalKeyBindingDialog(object a,object b) { clearing(); }
    }
    class Rebind { internal float nativeRebindArmedAt; }
    static class dfGUIManager {
        internal static object top;
        internal static bool ModalStackContainsControl(object x) { return top==x; }
        internal static object GetModalControl() { return top; }
    }
    static class GUILayout {
        internal static int limit; internal static string next, previous; internal static bool click;
        internal static string TextField(string current,int max) { limit=max; previous=current; return next.Length>max ? next.Substring(0,max) : next; }
        internal static bool Button(string text) { return click; }
    }
    static class Log { internal static void LogWarning(string s) {} }
    enum LinkState { Connecting }
    class Cfg { internal int Value=30020; }
    struct PeerHandle { internal bool IsValid; }
    class Udp { internal bool valid=true; internal PeerHandle HandleFor(IPEndPoint ep) { return new PeerHandle{IsValid=valid}; } }
    class State {
        internal Action<string> mark;
        internal void SetLinkError(string s) { mark("reject"); } internal void SetLink(LinkState v) { mark("cli"); }
        internal void SetLinkWithError(LinkState v,string e) { mark("link"); } internal void SetSinceLastRx(float v) { mark("rx"); }
        internal void PrepareJoin() { mark("join"); }
    }
    readonly Modal lobbyPanelState=new Modal(), multiplayerOptionsMenu=new Modal(); readonly Rebind keyOptionsTailState=new Rebind();
    readonly Widget networkAddressInput=new Widget(); readonly Cfg cfgRemotePort=new Cfg(); readonly Udp udpTransport=new Udp();
    readonly State connectionState=new State(),sessionAuthority=new State(); IPEndPoint pendingConnectEndpoint; PeerHandle manualPeer;
    int nativeRebindTarget=-1, syncs, modals, rules; bool panelOpen,hosting,HasManualPeer,clientTeamEntryGranted,listenFailed,same,udpAllowed=true;
    float helloTimer; readonly List<string> events=new List<string>(); static int checks;
    W903Fixture() {
        connectionState.mark=sessionAuthority.mark=Mark;
        multiplayerOptionsMenu.clearing=delegate { Check(lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"rebind marks before closing"); modals++; };
    }
    void Mark(string what) { events.Add(what+"="+ipField); }
    void LogBoth(string s) { Mark("log"); }
    void CloseRuleDialog(bool selected) { if(selected){ Check(lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"rule marks before closing"); rules++; } }
    void SyncNetworkPanelInputLock() { Check(!panelOpen && lobbyPanelInput.WasEscapeConsumed(Time.frameCount),"close then mark before syncing"); syncs++; }
    void CommitRebindKey(int t,KeyCode k) {} void RefreshMultiplayerKeyRows() {}
    static string MenuText(string english,string chinese) { return english; }
    bool UseUdpTransport() { return udpAllowed; } bool ReconnectCurrentClient(PeerHandle h) { return same; }
    void LeaveNetworkSession(string reason,bool notify) { Mark("leave"); } void ClearPeersAndEnemiesForEntry() { Mark("clear"); }
    void PrepareClientRecovery(PeerHandle h) { Mark("prepare"); } void SetManualPeer(PeerHandle h) { Mark("peer"); }
    static string ConnectionText(PeerHandle h) { return "stub"; }
    static void Check(bool yes,string label) { if(!yes)throw new Exception(label); checks++; }
    public static int Exercise()
    {
        var a=new W903Fixture(); var b=new W903Fixture();
        Check(a.lobbyPanelInput!=b.lobbyPanelInput && a.ipField=="127.0.0.1" && b.ipField=="127.0.0.1","per-instance default address");
        Check(a.lobbyPanelInput.WasEscapeConsumed(-1) && !a.lobbyPanelInput.WasEscapeConsumed(0) && b.lobbyPanelInput.WasEscapeConsumed(-1),"frame default -1, not zero");
        a.Cli(new[]{"-etgm-connect","invalid"},0);
        Check(a.pendingConnectEndpoint==null && a.events.Count==0 && a.ipField=="127.0.0.1","invalid CLI preserves address");
        a.Cli(new[]{"-etgm-connect"," 192.0.2.3:3210 "},0);
        Check(a.pendingConnectEndpoint.Port==3210 && a.ipField=="192.0.2.3" && a.events.Single()=="cli=192.0.2.3","parsed CLI host only, installed before link");
        a.NativeAddress(); Check(a.networkAddressInput.MaxLength==64 && a.networkAddressInput.Text==a.ipField,"native input limit and display");
        foreach(int len in new[]{63,64,65}){
            string before=a.ipField; GUILayout.next=new string('x',len); a.DrawAddress();
            Check(GUILayout.previous==before && GUILayout.limit==64 && a.ipField.Length==Math.Min(len,64),"panel boundary "+len);
        }
        GUILayout.next="  editing  "; a.DrawAddress(); Check(a.ipField==GUILayout.next,"no trim during edit");
        string old=a.ipField, raw="  198.51.100.15:4231  ", dest=raw.Trim();
        a.listenFailed=true; Check(!a.BeginClientConnection(raw) && a.ipField==old,"listen failure preserves draft"); a.listenFailed=false;
        Check(!a.BeginClientConnection("invalid") && a.ipField==old,"parse failure preserves draft");
        a.udpAllowed=false; Check(!a.BeginClientConnection(raw) && a.ipField==old,"transport refusal preserves draft"); a.udpAllowed=true;
        a.udpTransport.valid=false; Check(!a.BeginClientConnection(raw) && a.ipField==old,"invalid handle preserves draft"); a.udpTransport.valid=true;
        a.same=true; Check(a.BeginClientConnection(raw) && a.ipField==old,"reconnecting existing target preserves draft"); a.same=false;
        a.events.Clear(); a.hosting=true; a.helloTimer=9;
        Check(a.BeginClientConnection(raw) && a.ipField==dest && a.helloTimer==0,"successful direct connect trims and retains submitted port");
        string[] order={"leave","prepare","join","peer","link","rx","log"};
        Check(a.events.SequenceEqual(order.Select(x=>x+"="+(x=="log"?dest:old))),"old draft during teardown and setup, new address before log");
        a.hosting=false; a.events.Clear(); GUILayout.next="  203.0.113.42:2345  "; GUILayout.click=true; a.DrawAddress(); GUILayout.click=false;
        Check(a.ipField=="203.0.113.42:2345" && a.events[0]=="clear="+GUILayout.next,"connect uses this edit, fresh entry does not lose it");
        Check(b.ipField=="127.0.0.1" && !b.lobbyPanelInput.WasEscapeConsumed(0),"editing/connecting does not affect other owner");

        Time.frameCount=41; Time.unscaledTime=1f; Input.pressed=KeyCode.Escape; a.nativeRebindTarget=1; a.panelOpen=true;
        a.TickNativeKeyRebind(); int reads=Input.reads;
        Check(a.nativeRebindTarget==-1 && a.modals==1 && a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==0 && Input.reads==reads,"rebind prevents another close/poll that frame");
        Check(!b.lobbyPanelInput.WasEscapeConsumed(41),"frame isolation");
        Time.frameCount=42; Input.pressed=KeyCode.None; a.RuleInput();
        Check(!a.lobbyPanelInput.WasEscapeConsumed(42) && a.lobbyPanelInput.WasEscapeConsumed(41),"no per-frame reset on unrelated dialog");
        dfGUIManager.top=a.lobbyPanelState.ruleDialog; BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=true; a.RuleInput(); reads=Input.reads;
        Check(a.rules==1 && a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==0 && reads==Input.reads,"rule-card controller cancel consumes shared frame");
        Time.frameCount=43; BraveInput.PlayerlessInstance.ActiveActions.CancelAction.WasPressed=false;
        Check(!a.TryConsumeNetworkPanelEscape() && a.panelOpen,"fresh frame/no input leaves panel open");
        Input.pressed=KeyCode.Escape; a.nativeRebindTarget=2; Check(!a.TryConsumeNetworkPanelEscape() && a.panelOpen,"active rebind owns Escape");
        a.nativeRebindTarget=-1; a.panelOpen=false; Check(!a.TryConsumeNetworkPanelEscape(),"closed panel does not consume");
        a.panelOpen=true; Check(a.TryConsumeNetworkPanelEscape() && !a.panelOpen && a.syncs==1,"fresh Escape closes panel once");
        a.panelOpen=true; reads=Input.reads; Check(a.TryConsumeNetworkPanelEscape() && a.panelOpen && a.syncs==1 && reads==Input.reads,"same-frame reopen never closes twice");
        a.events.Clear(); a.hosting=true; Check(a.BeginClientConnection(raw) && a.lobbyPanelInput.WasEscapeConsumed(43),"replacement/leave preserves frame");
        Time.frameCount=44; Check(a.lobbyPanelInput.WasEscapeConsumed(43) && !a.lobbyPanelInput.WasEscapeConsumed(44) && b.lobbyPanelInput.WasEscapeConsumed(-1),"new frame eligible, old stamp retained, owners isolated");
        return checks;
    }
'@
$unit = "using System; using System.Net.Sockets; using System.Collections.Generic; using System.Linq;" + [Environment]::NewLine + $core +
    [Environment]::NewLine + 'namespace EtgMultiplayer { public sealed class W903Fixture {' + [Environment]::NewLine +
    $members + [Environment]::NewLine + $fixture + [Environment]::NewLine + '} }'
Add-Type -TypeDefinition $unit -CompilerOptions $opts
$n = [EtgMultiplayer.W903Fixture]::Exercise()
"PASS T3-P2-W9-03; $summary; strict C#5 in-memory behavioral checks=$n; offline only"
