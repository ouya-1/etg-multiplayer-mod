#requires -Version 7.0
# #2711: exercise production ownership and its real call sites with an in-memory transport only.
$ErrorActionPreference = 'Stop'
$root = Join-Path (([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))) 'src'
$libs = @('Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp') | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W711Audit
{
    const string Target = "udpTransport", Owner = "SessionUdpTransportOwnerCore";
    static readonly CSharpParseOptions Options = new CSharpParseOptions(LanguageVersion.CSharp5);
    public static int Storage, Facades, Adapters, Ports;
    static void ScanTree(SyntaxTree tree, bool coreFile, bool heartbeat, bool uiPort, bool count)
    {
        var error = tree.GetDiagnostics().FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error);
        if (error != null) throw new Exception(error.ToString());
        foreach (var n in tree.GetRoot().DescendantNodes())
        {
            var adapter = n as ClassDeclarationSyntax;
            if (adapter != null && adapter.Identifier.ValueText == "UdpTransport")
            {
                var ns = adapter.Parent as NamespaceDeclarationSyntax;
                if (ns == null || ns.Name.ToString() != "EtgMultiplayer" ||
                    adapter.Modifiers.ToString() != "internal sealed") throw new Exception("changed concrete UDP adapter identity");
                if (count) Adapters++;
            }
            var field = n as FieldDeclarationSyntax;
            if (field != null && field.Declaration.Variables.Any(v => v.Identifier.ValueText == Target))
            {
                var type = field.Parent as ClassDeclarationSyntax;
                if (!coreFile || type == null || type.Identifier.ValueText != Owner ||
                    field.Modifiers.ToString() != "private" || field.Declaration.Type.ToString() != "UdpTransport")
                    throw new Exception("outside storage: " + field);
                if (count) Storage++;
            }
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && prop.Identifier.ValueText == Target)
            {
                var owner = prop.Parent as ClassDeclarationSyntax;
                if (uiPort && prop.Parent is StructDeclarationSyntax &&
                    ((StructDeclarationSyntax)prop.Parent).Identifier.ValueText == "NetworkUiHost")
                {
                    if (string.Concat(prop.DescendantTokens().Select(t => t.Text)) !=
                        "internalglobal::EtgMultiplayer.UdpTransportudpTransport{get{returnowner.udpTransport;}}")
                        throw new Exception("invalid UI port: " + prop);
                    if (count) Ports++;
                    continue;
                }
                if (!heartbeat || owner == null || owner.Identifier.ValueText != "EtgMultiplayerPlugin" ||
                    string.Concat(prop.DescendantTokens().Select(t => t.Text)) !=
                        "privateUdpTransportudpTransport{get{returnsessionUdp.Current;}}" ||
                    prop.AccessorList == null || prop.AccessorList.Accessors.Count != 1 ||
                    !prop.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration))
                    throw new Exception("invalid facade: " + prop);
                if (count) Facades++;
            }
            var id = n as IdentifierNameSyntax;
            if (id == null || id.Identifier.ValueText != Target) continue;
            SyntaxNode access = id;
            var member = id.Parent as MemberAccessExpressionSyntax;
            if (member != null && member.Name == id) access = member;
            while (access.Parent is ParenthesizedExpressionSyntax) access = access.Parent;
            var parent = access.Parent;
            var arg = parent as ArgumentSyntax;
            if ((arg != null && arg.RefKindKeyword.RawKind != 0) || parent is RefExpressionSyntax ||
                parent.IsKind(SyntaxKind.AddressOfExpression)) throw new Exception("alias: " + parent);
            var nearest = id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault();
            if (coreFile && nearest != null && nearest.Identifier.ValueText == Owner) continue;
            var assign = parent as AssignmentExpressionSyntax;
            if ((assign != null && assign.Left == access) || parent.IsKind(SyntaxKind.PreIncrementExpression) ||
                parent.IsKind(SyntaxKind.PostIncrementExpression) || parent.IsKind(SyntaxKind.PreDecrementExpression) ||
                parent.IsKind(SyntaxKind.PostDecrementExpression)) throw new Exception("external write: " + parent);
        }
    }
    public static void Scan(string text, bool coreFile, bool heartbeat, bool uiPort)
    {
        ScanTree(CSharpSyntaxTree.ParseText(text,Options),coreFile,heartbeat,uiPort,true);
        if (text.Contains("#if"))
            ScanTree(CSharpSyntaxTree.ParseText(text,Options.WithPreprocessorSymbols("ETGM_DIFFICULTY_OFFLINE_TEST")),coreFile,heartbeat,uiPort,false);
    }
    static MethodDeclarationSyntax Method(string text,string name)
    {
        return CSharpSyntaxTree.ParseText(text,Options).GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>()
            .Single(m => m.Identifier.ValueText == name);
    }
    public static string StartProjection(string text)
    {
        var start=Method(text,"StartListen");
        var cls=(ClassDeclarationSyntax)start.Parent;
        var holder=cls.Members.OfType<FieldDeclarationSyntax>().Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText=="sessionUdp"));
        if (holder.Modifiers.ToString()!="private readonly") throw new Exception("holder must be private readonly per instance");
        var facade=cls.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText==Target);
        var statements=start.Body.Statements;
        var bind=statements.OfType<IfStatementSyntax>().Single(s => s.Condition.ToString().Contains("sessionUdp.TryStartListen("));
        var select=((BlockSyntax)bind.Statement).Statements.OfType<IfStatementSyntax>().Single(i => i.Statement.ToString().Contains("hostTransportSelection.SelectUdp(this)"));
        if (bind.Else!=null || start.DescendantNodes().OfType<InvocationExpressionSyntax>().Count(i=>i.Expression.ToString()=="hostTransportSelection.SelectUdp")!=1)
            throw new Exception("unexpected UDP selection site");
        // Project the actual setup and successful-path selection. Omit logging, files and unrelated game state.
        string prefix=string.Join("\n",statements.Take(statements.IndexOf(bind)).Select(s=>s.ToString()));
        return holder+"\n"+facade+"\nvoid ProbeStart() {\n"+prefix+"\nif ("+bind.Condition+") { "+select+
            " success=true; } else { success=false; } port=boundPortLocal; error=lastError; note=bindLog; }";
    }
    public static string StopProjection(string text)
    {
        var statements=Method(text,"OnDestroy").Body.Statements;
        var close=statements.Single(s=>s.ToString()=="sessionUdp.Close();");
        int at=statements.IndexOf(close);
        if (at<1 || at+1>=statements.Count || statements[at-1].ToString()!="DrawSmoothing.ClearAll();" ||
            statements[at+1].ToString()!="DumpFrameSeries();") throw new Exception("shutdown order changed");
        return "void ProbeStop() { "+close+" }";
    }
}
'@

$coreRel = 'Session/EtgMultiplayerSessionUdpTransportOwnerCore.cs'
$hbRel = 'Session/EtgMultiplayerModNetworkHeartbeat.cs'
$files = @(Get-ChildItem -LiteralPath $root -File -Recurse -Force -Filter '*.cs')
foreach ($f in $files) {
    $rel = [IO.Path]::GetRelativePath($root,$f.FullName).Replace('\','/')
    $s = [IO.File]::ReadAllText($f.FullName)
    try { [W711Audit]::Scan($s,$rel -ceq $coreRel,$rel -ceq $hbRel,$rel -ceq 'Presentation/EtgMultiplayerCorpsePresentation.cs') } catch { throw "$rel : $_" }
    if ($rel -ceq $coreRel) { $core = $s }
    if ($rel -ceq $hbRel) { $start = [W711Audit]::StartProjection($s) }
    if ($rel -ceq 'Runtime/EtgMultiplayerMod.cs') { $stop = [W711Audit]::StopProjection($s) }
}
if ([W711Audit]::Storage -ne 1 -or [W711Audit]::Facades -ne 1 -or [W711Audit]::Adapters -ne 1 -or [W711Audit]::Ports -ne 1 -or !$core -or !$start -or !$stop) { throw 'missing or duplicate storage, facade, adapter or wiring' }
$neg = [ordered]@{
    'this.udpTransport = null;'='external write:'
    '(p.udpTransport) += 1;'='external write:'
    'p.\u0075dpTransport++;'='external write:'
    'M(ref p.udpTransport);'='alias:'
    'M(out udpTransport);'='alias:'
    "#if ETGM_DIFFICULTY_OFFLINE_TEST@n p.udpTransport = null;@n#endif"='external write:'
}
foreach ($k in $neg.Keys) {
    $body = $k.Replace('@n',[Environment]::NewLine)
    try { [W711Audit]::Scan("class Bad { void F(){@n$body@n} }".Replace('@n',[Environment]::NewLine),$false,$false,$false) }
    catch { if ($_.Exception.GetBaseException().Message.StartsWith($neg[$k])) { continue }; throw }
    throw "missed negative: $body"
}

$fixture = @"
using System;
using System.Reflection;
$core
namespace EtgMultiplayer {
    internal sealed class UdpTransport {
        internal static Action<UdpTransport> Binding, Disposing;
        internal static int Occupied;
        internal int attempts, basePort, tries, disposals;
        public bool TryBind(int basePort, int attempts, out int boundPort, out SocketError error, out string log) {
            this.basePort=basePort; this.attempts=attempts; Binding(this);
            boundPort=0; error=SocketError.AddressAlreadyInUse; log="busy";
            for (int i=0; i<attempts && basePort+i<=65535; i++) {
                tries++;
                if (i<Occupied) continue;
                boundPort=basePort+i; error=SocketError.Success; log="ready"; return true;
            }
            return false;
        }
        public void Dispose() { disposals++; Disposing(this); }
    }
public partial class EtgMultiplayerPlugin {
    $start
    $stop
    sealed class Config {
        public int Reads, Port = 41000;
        public int Value { get { Reads++; return Port; } }
    }
    sealed class Selection {
        public int Calls;
        public void SelectUdp(EtgMultiplayerPlugin p) { Calls++; p.selected = p.udpTransport; }
    }
    readonly Config cfgListenPort = new Config();
    readonly Selection hostTransportSelection = new Selection();
    object selected;
    int requestedListenPort, port;
    bool UsesSteamTransport, success;
    string note; SocketError error;
    static int checks;
    static void Check(bool ok,string name) { if (!ok) throw new Exception(name); checks++; }
    public static int RunW711() {
        var type=typeof(SessionUdpTransportOwnerCore);
        Check(type.IsNotPublic && type.IsSealed && type.FullName=="EtgMultiplayer.SessionUdpTransportOwnerCore","namespace-level internal sealed owner");
        const BindingFlags flags=BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.DeclaredOnly;
        var current=type.GetProperty("Current",flags);
        Check(current!=null && current.PropertyType==typeof(UdpTransport) && !current.CanWrite,"getter-only adapter view");
        bool clean=true;
        foreach (var method in type.GetMethods(flags)) {
            if (method.IsStatic || method.ReturnType.IsByRef || typeof(System.Collections.IEnumerable).IsAssignableFrom(method.ReturnType)) clean=false;
            foreach (var parameter in method.GetParameters()) {
                var t=parameter.ParameterType;
                if (t==typeof(UdpTransport) || (t.IsByRef && t.GetElementType()==typeof(UdpTransport))) clean=false;
            }
        }
        Check(clean,"no raw adapter setter, ref escape or mutable collection return");
        var a=new EtgMultiplayerPlugin(); var b=new EtgMultiplayerPlugin();
        Check(a.udpTransport==null && b.udpTransport==null && a.sessionUdp!=b.sessionUdp,"independent null defaults");
        a.ProbeStop();
        Check(a.udpTransport==null,"close before initialization");
        UdpTransport.Binding=delegate(UdpTransport t) { Check(a.udpTransport==t && b.udpTransport==null,"published before explicit bind"); };
        a.requestedListenPort=42123; UdpTransport.Occupied=1; a.ProbeStart();
        var failed=a.udpTransport;
        Check(failed!=null && !a.success && failed.basePort==42123 && failed.attempts==1 && failed.tries==1,"one explicit attempt, failed instance retained");
        Check(a.error==SocketError.AddressAlreadyInUse && a.note=="busy" && a.port==0 && a.cfgListenPort.Reads==0 && a.hostTransportSelection.Calls==0,"no config fallback or selection on failure");
        UdpTransport.Binding=delegate(UdpTransport t) { Check(a.udpTransport==t && t!=failed,"fresh transport published on retry"); };
        a.requestedListenPort=0; UdpTransport.Occupied=7; a.ProbeStart();
        var lan=a.udpTransport;
        Check(a.success && lan.attempts==8 && lan.tries==8 && a.port==41007 && a.cfgListenPort.Reads==1,"configured: eighth attempt succeeds");
        Check(a.error==SocketError.Success && a.note=="ready" && a.hostTransportSelection.Calls==1 && a.selected==lan && failed.disposals==0,"UDP selected only after success; no implicit disposal on restart");
        UdpTransport.Binding=delegate(UdpTransport t) { Check(b.udpTransport==t && a.udpTransport==lan,"other plugin stays unchanged during bind"); };
        var steam=new object(); b.selected=steam; b.UsesSteamTransport=true; b.requestedListenPort=-1;
        UdpTransport.Occupied=8; b.ProbeStart(); var allBusy=b.udpTransport;
        Check(!b.success && allBusy.attempts==8 && allBusy.tries==8 && b.port==0 && b.selected==steam,"configured fallback is bounded");
        UdpTransport.Occupied=0; b.requestedListenPort=43001; b.ProbeStart(); var other=b.udpTransport;
        Check(b.success && other!=allBusy && other.tries==1 && b.port==43001 && b.selected==steam && b.hostTransportSelection.Calls==0,"successful UDP startup preserves Steam selection");
        UdpTransport.Disposing=delegate(UdpTransport t) {
            Check(a.udpTransport==t && t==lan && b.udpTransport==other,"still published during throwing dispose");
            throw new InvalidOperationException("simulated dispose failure");
        };
        a.ProbeStop(); a.ProbeStop();
        Check(a.udpTransport==null && lan.disposals==1 && b.udpTransport==other && other.disposals==0,"failed dispose still clears, repeated close is a no-op");
        UdpTransport.Disposing=delegate(UdpTransport t) { Check(b.udpTransport==t && t==other,"still published during normal dispose"); };
        b.ProbeStop(); Check(b.udpTransport==null && other.disposals==1,"normal dispose clears after callback");

        int binds = 0;
        UdpTransport.Binding = delegate { binds++; };
        foreach (int configured in new[] { -1, 0, 65536 }) {
            var plugin = new EtgMultiplayerPlugin();
            plugin.cfgListenPort.Port = configured;
            plugin.ProbeStart();
            Check(!plugin.success && plugin.port == 0 && binds == 0 && plugin.hostTransportSelection.Calls == 0,
                "invalid ListenPort must not bind or select UDP: " + configured);
            Check(plugin.error == SocketError.InvalidArgument && plugin.note.Contains("ListenPort") && plugin.note.Contains("1-65535"),
                "missing ListenPort error and range: " + configured);
        }
        foreach (int configured in new[] { 1, 65535 }) {
            var plugin = new EtgMultiplayerPlugin();
            plugin.cfgListenPort.Port = configured;
            plugin.ProbeStart();
            Check(plugin.success && plugin.port == configured && plugin.selected == plugin.udpTransport,
                "valid ListenPort boundary: " + configured);
        }
        var overridden = new EtgMultiplayerPlugin();
        overridden.cfgListenPort.Port = -1;
        overridden.requestedListenPort = 42000;
        overridden.ProbeStart();
        Check(overridden.success && overridden.port == 42000 && overridden.cfgListenPort.Reads == 0,
            "explicit listener bypasses invalid configuration");
        return checks;
    }
}}
"@
Add-Type -TypeDefinition $fixture -CompilerOptions '/langversion:5'
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::RunW711()
"PASS #2711 src=$($files.Count) privateFields=1 getterOnly=1 externalWrites=0 refOut=0 mutableCollectionEscapes=0 negativeControls=$($neg.Count) CSharp5Checks=$count fakeTransport=true socketsOpened=0"
