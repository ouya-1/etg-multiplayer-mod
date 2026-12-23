param([switch]$Mutations, [string]$Root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))), [string]$Out = '')
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'

function Assert-RunParent {
    if (-not [IO.Path]::IsPathFullyQualified($run) -or $run.StartsWith('\\') -or
        [IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'Expected a direct local TEMP child.' }
    for ($a = Get-Item -LiteralPath $temp -Force; $null -ne $a; $a = $a.Parent) {
        if ($a.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
    }
}
function Get-RunSid([string]$path) {
    (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
}
function Get-OwnedEntries([string[]]$allowedNames) {
    Assert-RunParent
    $root = Get-Item -LiteralPath $run -Force
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $root.FullName -ine $run -or $root.CreationTimeUtc -ne $created -or (Get-RunSid $run) -cne $owner) {
        throw 'Scratch root identity changed.'
    }
    $items = @(Get-ChildItem -LiteralPath $run -Force)
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -cnotin $allowedNames -or (Get-RunSid $item.FullName) -cne $owner) {
            throw "Unexpected scratch entry: $($item.Name)"
        }
    }
    $items
}

if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
# #361/#362: ping production + display contract. Slices the product's real heartbeat batch, table,
# snapshot methods by brace matching, plus static wiring checks of the HUD/session call
# sites. No Unity start; output under TEMP.
if (-not [IO.Path]::IsPathFullyQualified($Root)) { throw 'ROOT_MUST_BE_ABSOLUTE' }
$project = (Resolve-Path -LiteralPath $Root).Path
# Resolve every unique source before taking ownership of any scratch directory.
$fixtures = [ordered]@{}
foreach ($name in 'EtgMultiplayerMod.cs','EtgMultiplayerProtocol.cs','EtgMultiplayerProjectileWire.cs','EtgMultiplayerHud.cs',
    'EtgMultiplayerModNetworkHeartbeat.cs','EtgMultiplayerMinimapDockDrop.cs','EtgMultiplayerSession.cs','EtgMultiplayerLifecycle.cs') {
    $fixtures[$name] = Resolve-EtgmSrc $project $name
}
$fixture = Join-Path $project 'etg-test-lab/offline/Diagnostics/PingDisplayTests.cs'
if (-not (Test-Path -LiteralPath $fixture -PathType Leaf)) { throw "Missing fixture: $fixture" }
$inputPaths = @($fixtures.Values) + @($fixture,$PSCommandPath)
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
$run = if ($Out) {
    if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
    [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
} else { Join-Path $temp ('ping-display-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'OUT_MUST_BE_A_UNIQUE_TEMP_SUBDIRECTORY' }
if (Test-Path -LiteralPath $run) { throw 'OUT_ALREADY_EXISTS' }
Assert-RunParent
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$created = $null
$owner = $null
$allowed = @('PingDisplayProduct.cs','PingDisplayFixture.cs','PingDisplayTests.exe','static.log','compile.log','result.log','summary.json')
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$rejected = [Collections.Generic.List[string]]::new()
$mutationRuns = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    passed = $false; status = 'blocked'; error = $null; candidateCommit = $null
    sourceRoot = $project; output = $run; inputPaths = $inputPaths
    compileExitCode = $null; testExitCode = $null; summary = @(); failed = @(); staticChecks = 0
    mutationsRejected = $rejected; mutationRuns = $mutationRuns; nativeUnityExecution = $false
    experience = 'Offline ping table/display contract only; native same-snapshot evidence is collected separately.'
    suiteStatus = $null; retiredGeneratedFiles = $retired; cleanup = [ordered]@{ status = 'pending'; error = $null }
}
try {
$createdItem = New-Item -ItemType Directory -Path $run
if (-not $createdItem.PSIsContainer -or $createdItem.FullName -ine $run -or
    ($createdItem.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Scratch creation identity could not be verified.' }
$created = $createdItem.CreationTimeUtc
$owner = Get-RunSid $createdItem.FullName
if (-not $owner) { throw 'Scratch owner could not be verified.' }
$result.candidateCommit = (& git --no-optional-locks --no-lazy-fetch -C $project rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Candidate commit unavailable' }
$mod = [IO.File]::ReadAllText($fixtures['EtgMultiplayerMod.cs'])
$hud = [IO.File]::ReadAllText($fixtures['EtgMultiplayerHud.cs'])
$session = [IO.File]::ReadAllText($fixtures['EtgMultiplayerSession.cs'])
$lifecycle = [IO.File]::ReadAllText($fixtures['EtgMultiplayerLifecycle.cs'])

$heartbeat = [IO.File]::ReadAllText($fixtures['EtgMultiplayerModNetworkHeartbeat.cs'])
$hudPortHost = [IO.File]::ReadAllText($fixtures['EtgMultiplayerMinimapDockDrop.cs'])
$fieldSources = $mod + [Environment]::NewLine + $heartbeat
function Get-Block([string]$Text, [string]$Header) {
    $at = $Text.IndexOf($Header)
    if ($at -lt 0) { throw ('Missing block header: ' + $Header) }
    if ($Text.IndexOf($Header, $at + 1) -ge 0) { throw ('Duplicate block header: ' + $Header) }
    $open = $Text.IndexOf([char]123, $at)
    $depth = 0
    for ($i = $open; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq [char]123) { $depth++ }
        elseif ($Text[$i] -eq [char]125) { $depth--; if ($depth -eq 0) { return $Text.Substring($at, $i - $at + 1) } }
    }
    throw ('Unbalanced block: ' + $Header)
}
function Get-Line([string]$Text, [string]$Marker) {
    $at = $Text.IndexOf($Marker)
    if ($at -lt 0) { throw ('Missing declaration: ' + $Marker) }
    if ($Text.IndexOf($Marker, $at + 1) -ge 0) { throw ('Duplicate declaration: ' + $Marker) }
    $start = $Text.LastIndexOf([char]10, $at) + 1
    $end = $Text.IndexOf([char]10, $at)
    if ($end -lt 0) { $end = $Text.Length }
    return $Text.Substring($start, $end - $start).Trim()
}

$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; namespace EtgMultiplayer { internal static class WireProtocol {')
$pieces.Add((Get-Line ([IO.File]::ReadAllText($fixtures['EtgMultiplayerProtocol.cs'])) 'internal const int BasePacketSize ='))
$pieces.Add('} public partial class EtgMultiplayerPlugin {')
foreach ($header in @('private void SendHeartbeatBatch(Vector3 pos, byte flags, byte clipIdx, byte frameIdx, byte sprX)',
        'private void SendHeartbeatTo(PeerHandle to, byte slot, Vector3 pos, byte flags, byte anim,',
        'private void NoteHeartbeatPing(Peer peer, uint stamp, uint echo, uint now)', 'private void BuildPingTable()',
        'internal float LocalPingMs(int slot)', 'internal float DisplayedPingMs(int slot)',
        'private void PublishPingSnapshot(ushort[] table, float now)', 'private void StorePingSnapshotSlot(int index, ushort value, float now)',
        'private void ClearPingSnapshot()', 'private void InvalidatePingSlot(int slot)', 'private void NotePingReport(byte[] data, int offset)',
        'private static void FillHeartbeatPacket(byte[] pkt, byte slot, Vector3 pos, byte flags, byte anim,',
        'private static uint NowStampMs()', 'private static string PingTableText(ushort[] table)')) {
    $pieces.Add((Get-Block $heartbeat $header))
}
foreach ($marker in @('private const float PingReportInterval =', 'private const float PingReportStaleSeconds =',
        'private const ushort PingUnknown =', 'private const byte PingTableFlag =', 'private const int PacketSize =',
        'private const int HeartbeatDatagramCountSize =', 'private const int HeartbeatPingSize =', 'private const int HeartbeatPingTableSize =',
        'private const byte MsgHeartbeat =', 'private const float GameplayHeartbeatInterval =', 'private float gameplayHeartbeatTimer;',
        'private long heartbeatAttempts;', 'private readonly List<PeerHandle> sendTargets', 'private byte[] heartbeatFallbackPacket;',
        'private readonly ushort[] heartbeatPingTable', 'private float nextPingReportAt;', 'private bool pingTableBroadcastDue;',
        'private readonly float[] reportedPingMs', 'private readonly float[] reportedPingAt', 'private const float RttStaleMs',
        'private const float RttSmoothing', 'private readonly ushort[] pingRecvScratch')) {
    $pieces.Add((Get-Line $fieldSources $marker))
}


# Static wiring: the HUD and the session call sites are IMGUI/network glue that the slice cannot run.
$static = [Collections.Generic.List[string]]::new()
function Static([bool]$Ok, [string]$Name) { $static.Add(($(if ($Ok) { 'PASS ' } else { 'FAIL ' }) + $Name)) }

foreach ($assembly in 'Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll') {
    Add-Type -Path (Join-Path $PSHOME $assembly)
}
function Parse-CSharp([string]$source) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    return $tree.GetRoot()
}
function Get-CSharpTokens($node) {
    return [string]::Concat([string[]]@($node.DescendantTokens() | ForEach-Object Text))
}
function Select-CSharpMethod($unit,[string]$owner,[string]$name,[string]$parameterTypes) {
    $hits = @($unit.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and
        $_.Identifier.ValueText -ceq $name -and $_.Parent.Identifier.ValueText -ceq $owner -and
        (($_.ParameterList.Parameters | ForEach-Object { Get-CSharpTokens $_.Type }) -join ',') -ceq $parameterTypes -and $null -ne $_.Body
    })
    if ($hits.Count -ne 1) { throw "Expected one executable method: $owner.$name($parameterTypes), found $($hits.Count)" }
    return $hits[0]
}

$draw = Select-CSharpMethod (Parse-CSharp $hud) TeamHudPresentation DrawTeamVitals EtgMultiplayerPlugin.TeamHudPort
$portUnit = Parse-CSharp $hudPortHost
$drawBridge = Select-CSharpMethod $portUnit EtgMultiplayerPlugin DrawTeamVitals ''
$readBridge = Select-CSharpMethod $portUnit TeamHudPort DisplayedPingMs int
$constructors = @($readBridge.Parent.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ConstructorDeclarationSyntax] -and
    (Get-CSharpTokens $_.ParameterList) -ceq '(EtgMultiplayerPluginowner)'
})
$ownerFields = @($readBridge.Parent.Members | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
    (Get-CSharpTokens $_) -ceq 'privatereadonlyEtgMultiplayerPluginowner;'
})
$logBridge = Select-CSharpMethod $portUnit TeamHudPort LogPingRows ''
$sessionUnit = Parse-CSharp $session
function Get-PingCalls($syntax,[string]$call) {
    $syntax.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and (Get-CSharpTokens $_) -ceq $call
    }
}
$pingLabelCall = 'view.Label(newRect(startX+100f*scale,y,56f*scale,19f*scale),hudState.pingRowText[slot],hudState.teamLatencyStyle)'
$roslynRefs = @([Microsoft.CodeAnalysis.SyntaxTree].Assembly.Location,
    [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree].Assembly.Location) +
    @(Get-ChildItem -LiteralPath (Join-Path $PSHOME 'ref') -File -Filter '*.dll' | ForEach-Object FullName)
Add-Type -TypeDefinition @"
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class PingHudCacheAudit
{
    static string Flat(SyntaxNode n) { return string.Concat(n.DescendantTokens().Select(t => t.Text)); }
    static bool Same(ISymbol a, ISymbol b) { return a != null && b != null && SymbolEqualityComparer.Default.Equals(a, b); }
    static bool Reachable(SemanticModel model, StatementSyntax statement)
    {
        var flow = model.AnalyzeControlFlow(statement);
        return flow.Succeeded && flow.StartPointIsReachable;
    }

    static string Body(ISymbol member)
    {
        var node = member.DeclaringSyntaxReferences.Single().GetSyntax();
        var method = node as MethodDeclarationSyntax;
        return Flat(method != null ? (SyntaxNode)method.Body : ((PropertyDeclarationSyntax)node).AccessorList);
    }

    static bool ReadPort(IPropertySymbol property)
    {
        return property.GetMethod != null && property.SetMethod == null && !property.ReturnsByRef && !property.ReturnsByRefReadonly;
    }

    static bool IsRowLive(IMethodSymbol rowLive, INamedTypeSymbol port, SemanticModel model)
    {
        if (rowLive == null || !rowLive.IsStatic || rowLive.ReturnType.SpecialType != SpecialType.System_Boolean ||
            rowLive.Parameters.Length != 2 || !Same(rowLive.Parameters[0].Type, port) ||
            rowLive.Parameters[1].Type.SpecialType != SpecialType.System_Int32 ||
            Body(rowLive) != "{returnview.IsClient?(view.LocalSlot>0&&(slot==view.LocalSlot||view.HasRemote(slot))):(slot==0||view.HasRemote(slot));}") return false;
        var client = port.GetMembers("IsClient").OfType<IPropertySymbol>().Single();
        var slot = port.GetMembers("LocalSlot").OfType<IPropertySymbol>().Single();
        var remote = port.GetMembers("HasRemote").OfType<IMethodSymbol>().Single();
        if (!ReadPort(client) || !ReadPort(slot) || Body(client) != "{get{returnowner.IsClient;}}" ||
            Body(slot) != "{get{returnowner.mySlot;}}" || Body(remote) != "{returnowner.remotePlayers.ContainsKey(slot);}") return false;
        var method = (MethodDeclarationSyntax)rowLive.DeclaringSyntaxReferences.Single().GetSyntax();
        var members = method.Body.DescendantNodes().OfType<MemberAccessExpressionSyntax>().ToArray();
        return members.Length == 5 && members.All(m => Same(model.GetSymbolInfo(m.Expression).Symbol,rowLive.Parameters[0]) &&
            new ISymbol[] {client,slot,remote}.Any(s => Same(model.GetSymbolInfo(m).Symbol,s)));
    }

    static bool LabelForwardsText(INamedTypeSymbol port, SemanticModel model)
    {
        var label = port.GetMembers("Label").OfType<IMethodSymbol>().SingleOrDefault();
        if (label == null || label.IsStatic || label.Arity != 0 || !label.ReturnsVoid ||
            label.Parameters.Length != 3 || label.Parameters[1].Type.SpecialType != SpecialType.System_String ||
            label.Parameters.Any(p => p.RefKind != RefKind.None)) return false;
        var decl = label.DeclaringSyntaxReferences.Single().GetSyntax() as MethodDeclarationSyntax;
        if (decl == null || decl.Body == null || decl.Body.Statements.Count != 1 ||
            Flat(decl.ParameterList) != "(Rectrect,stringtext,GUIStylestyle)") return false;
        var statement = decl.Body.Statements[0] as ExpressionStatementSyntax;
        var call = statement == null ? null : statement.Expression as InvocationExpressionSyntax;
        var target = call == null ? null : call.Expression as MemberAccessExpressionSyntax;
        var gui = target == null ? null : target.Expression as IdentifierNameSyntax;
        if (gui == null || gui.Identifier.ValueText != "GUI" || !(target.Name is IdentifierNameSyntax) ||
            target.Name.Identifier.ValueText != "Label" || !Reachable(model,statement) ||
            model.GetAliasInfo(gui) != null || call.ArgumentList.Arguments.Count != 3) return false;
        // Unity is not loaded. Bind every forwarded argument to the real port
        // parameters; a source-local GUI shadow isn't an acceptable sink.
        var guiInfo = model.GetSymbolInfo(gui);
        if (guiInfo.Symbol != null && guiInfo.Symbol.ToDisplayString() != "UnityEngine.GUI") return false;
        if (guiInfo.CandidateSymbols.Any(s => s.ToDisplayString() != "UnityEngine.GUI")) return false;
        var unit = (CompilationUnitSyntax)decl.SyntaxTree.GetRoot();
        if (!unit.Usings.Any(u => u.Alias == null && Flat(u.Name) == "UnityEngine")) return false;
        return call.ArgumentList.Arguments.Select((arg,i) => arg.NameColon == null && arg.RefKindKeyword.RawKind == 0 &&
            arg.Expression is IdentifierNameSyntax && Same(model.GetSymbolInfo(arg.Expression).Symbol,label.Parameters[i])).All(ok => ok);
    }

    public static string Issue(string hud, string portHost, string heartbeat, string mod, string labelCall)
    {
        var hudTree = CSharpSyntaxTree.ParseText(hud, path:"EtgMultiplayerHud.cs");
        var portTree = CSharpSyntaxTree.ParseText(portHost, path:"EtgMultiplayerMinimapDockDrop.cs");
        var heartbeatTree = CSharpSyntaxTree.ParseText(heartbeat, path:"EtgMultiplayerModNetworkHeartbeat.cs");
        var modTree = CSharpSyntaxTree.ParseText(mod, path:"EtgMultiplayerMod.cs");
        var compilation = CSharpCompilation.Create("PingHudOwnerSymbols", new[] { hudTree, portTree, heartbeatTree, modTree },
            new[] { MetadataReference.CreateFromFile(typeof(object).Assembly.Location) });
        var presentation = compilation.GetTypeByMetadataName("EtgMultiplayer.TeamHudPresentation");
        var plugin = compilation.GetTypeByMetadataName("EtgMultiplayer.EtgMultiplayerPlugin");
        if (presentation == null || plugin == null) return "missing-owner";
        var stateType = presentation.GetTypeMembers("HudState").Single();
        var port = plugin.GetTypeMembers("TeamHudPort").Single();
        var state = port.GetMembers("State").OfType<IPropertySymbol>().Single();
        var owner = port.GetMembers("owner").OfType<IFieldSymbol>().Single();
        var stateField = plugin.GetMembers("hudState").OfType<IFieldSymbol>().Single();
        var cache = stateType.GetMembers("pingRowText").OfType<IFieldSymbol>().Single();
        var probe = stateType.GetMembers("pingRowProbe").OfType<IFieldSymbol>().Single();
        var prop = (PropertyDeclarationSyntax)state.DeclaringSyntaxReferences.Single().GetSyntax();
        var ret = prop.AccessorList.Accessors.Single().Body.Statements.Single() as ReturnStatementSyntax;
        var fromOwner = ret == null ? null : ret.Expression as MemberAccessExpressionSyntax;
        var portModel = compilation.GetSemanticModel(portTree);
        if (!LabelForwardsText(port,portModel)) return "label-does-not-forward-ping-text";
        if (!owner.IsReadOnly || !stateField.IsReadOnly || !cache.IsReadOnly || !probe.IsReadOnly ||
            !Same(owner.Type, plugin) || !Same(state.Type, stateType) || !Same(stateField.Type, stateType) ||
            fromOwner == null || !Same(portModel.GetSymbolInfo(fromOwner).Symbol, stateField) ||
            !Same(portModel.GetSymbolInfo(fromOwner.Expression).Symbol, owner)) return "wrong-state-owner";

        var drawSymbol = presentation.GetMembers("DrawTeamVitals").OfType<IMethodSymbol>().Single();
        if (!Same(drawSymbol.Parameters.Single().Type, port)) return "wrong-draw-port";
        var view = drawSymbol.Parameters.Single();
        var draw = (MethodDeclarationSyntax)drawSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
        var model = compilation.GetSemanticModel(hudTree);
        var body = draw.Body;
        var calls = body.DescendantNodes().OfType<InvocationExpressionSyntax>().ToArray();
        var formatter = calls.SingleOrDefault(c => Flat(c) == "PingText(latencyMs)");
        var label = calls.SingleOrDefault(c => Flat(c) == labelCall);
        var assignment = formatter == null ? null : formatter.Parent as AssignmentExpressionSyntax;
        var textWrite = assignment == null ? null : assignment.Parent as ExpressionStatementSyntax;
        if (label == null || textWrite == null || !assignment.IsKind(SyntaxKind.SimpleAssignmentExpression) ||
            assignment.Right != formatter || Flat(assignment.Left) != "hudState.pingRowText[slot]") return "formatter-not-written";

        var refresh = textWrite.Parent.Parent as IfStatementSyntax;
        var labelStatement = label.Parent as ExpressionStatementSyntax;
        var row = labelStatement == null ? null : labelStatement.Parent as BlockSyntax;
        var loop = row == null ? null : row.Parent as ForStatementSyntax;
        if (refresh == null || loop == null || loop.Parent != body || refresh.Parent != row ||
            refresh.Statement != textWrite.Parent || refresh.Span.End > label.SpanStart) return "wrong-refresh-path";
        if (!Reachable(model, refresh) || !Reachable(model, textWrite) || !Reachable(model, labelStatement))
            return "unreachable-refresh";
        if (refresh.Else != null || Flat(refresh.Condition) != "hudState.pingRowText[slot]==null||hudState.pingRowProbe[slot]!=latencyMs")
            return "wrong-refresh-predicate";

        var init = body.Statements.OfType<LocalDeclarationStatementSyntax>().SelectMany(n => n.Declaration.Variables)
            .Single(n => n.Identifier.ValueText == "hudState");
        var stateAccess = init.Initializer.Value as MemberAccessExpressionSyntax;
        var local = model.GetDeclaredSymbol(init) as ILocalSymbol;
        if (stateAccess == null || local == null || !Same(local.Type, stateType) ||
            !Same(model.GetSymbolInfo(stateAccess).Symbol, state) ||
            !Same(model.GetSymbolInfo(stateAccess.Expression).Symbol, view) ||
            !Reachable(model, (StatementSyntax)init.Parent.Parent)) return "wrong-state-local";

        var readPort = port.GetMembers("DisplayedPingMs").OfType<IMethodSymbol>().Single();
        var publishedRead = plugin.GetMembers("DisplayedPingMs").OfType<IMethodSymbol>().Single();
        var readDecl = (MethodDeclarationSyntax)readPort.DeclaringSyntaxReferences.Single().GetSyntax();
        var readRet = readDecl.Body.Statements.Single() as ReturnStatementSyntax;
        var forwarding = readRet == null ? null : readRet.Expression as InvocationExpressionSyntax;
        var published = row.Statements.OfType<LocalDeclarationStatementSyntax>().SelectMany(n => n.Declaration.Variables)
            .SingleOrDefault(n => n.Identifier.ValueText == "latencyMs");
        var load = published == null || published.Initializer == null ? null : published.Initializer.Value as InvocationExpressionSyntax;
        var loadTarget = load == null ? null : load.Expression as MemberAccessExpressionSyntax;
        var latency = published == null ? null : model.GetDeclaredSymbol(published) as ILocalSymbol;
        var slotVariable = loop.Declaration == null ? null : loop.Declaration.Variables.SingleOrDefault();
        var slotSymbol = slotVariable == null ? null : model.GetDeclaredSymbol(slotVariable) as ILocalSymbol;
        var max = plugin.GetMembers("MaxPeers").OfType<IFieldSymbol>().SingleOrDefault();
        var limit = loop.Condition as BinaryExpressionSyntax;
        var increment = loop.Incrementors.Count == 1 ? loop.Incrementors[0] as PostfixUnaryExpressionSyntax : null;
        if (slotSymbol == null || slotSymbol.Type.SpecialType != SpecialType.System_Int32 ||
            slotVariable.Identifier.ValueText != "slot" || slotVariable.Initializer == null ||
            Flat(slotVariable.Initializer.Value) != "0" || loop.Initializers.Count != 0 ||
            max == null || !max.IsConst || max.Type.SpecialType != SpecialType.System_Int32 ||
            limit == null || !limit.IsKind(SyntaxKind.LessThanOrEqualExpression) ||
            !Same(model.GetSymbolInfo(limit.Left).Symbol,slotSymbol) || !Same(model.GetSymbolInfo(limit.Right).Symbol,max) ||
            increment == null || !increment.IsKind(SyntaxKind.PostIncrementExpression) ||
            !Same(model.GetSymbolInfo(increment.Operand).Symbol,slotSymbol)) return "wrong-slot-iterator";
        var rowFlow = model.AnalyzeDataFlow(row);
        if (!rowFlow.Succeeded || rowFlow.WrittenInside.Any(s => Same(s,slotSymbol)) ||
            rowFlow.CapturedInside.Any(s => Same(s,slotSymbol))) return "slot-rewritten-or-escaped";
        foreach (var id in row.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Where(n => Same(model.GetSymbolInfo(n).Symbol,slotSymbol)))
        {
            for (SyntaxNode use = id.Parent; use != null && use != row; use = use.Parent)
            {
                if (use is RefExpressionSyntax || use.IsKind(SyntaxKind.AddressOfExpression) || use.IsKind(SyntaxKind.MakeRefExpression))
                    return "slot-rewritten-or-escaped";
                var arg = use as ArgumentSyntax;
                if (arg == null) continue;
                var operation = model.GetOperation(arg) as Microsoft.CodeAnalysis.Operations.IArgumentOperation;
                if (arg.RefKindKeyword.RawKind != 0 ||
                    (operation != null && operation.Parameter != null && operation.Parameter.RefKind != RefKind.None))
                    return "slot-rewritten-or-escaped";
            }
        }
        var formatterMethod = presentation.GetMembers("PingText").OfType<IMethodSymbol>().Single();
        if (forwarding == null || Flat(forwarding) != "owner.DisplayedPingMs(slot)" ||
            !Same(portModel.GetSymbolInfo(forwarding).Symbol,publishedRead) || loadTarget == null || latency == null ||
            latency.Type.SpecialType != SpecialType.System_Single ||
            !Same(model.GetSymbolInfo(loadTarget.Expression).Symbol,view) || !Same(model.GetSymbolInfo(load).Symbol,readPort) ||
            !Same(model.GetSymbolInfo(load.ArgumentList.Arguments.Single().Expression).Symbol,slotSymbol) ||
            !Same(model.GetSymbolInfo(formatter).Symbol,formatterMethod) ||
            !Same(model.GetSymbolInfo(formatter.ArgumentList.Arguments.Single().Expression).Symbol,latency) ||
            !Reachable(model,(StatementSyntax)published.Parent.Parent) || published.Span.End >= refresh.SpanStart)
            return "wrong-published-ping-source";

        var rowLive = presentation.GetMembers("RowLive").OfType<IMethodSymbol>().SingleOrDefault();
        if (!IsRowLive(rowLive,port,model)) return "unreviewed-row-live";
        string[] stateFields = {"pingRowProbe","pingRowText","teamBadgeChinese","teamBadgeCount","teamBadgePreset",
            "teamBadgeText","teamLatencyStyle","teamNameStyle","teamRowText","teamValueStyle"};
        string[] portReads = {"ActivePlayerCount","BadgeWidth","BlankCapText","Chinese","CornerShift","Dock","Layout",
            "LocalSlot","LockedDifficulty","OffsetX","OffsetY","PresetId","Scale","ScreenWidth","State","TopRightBadge","Viewport"};
        string[] portCalls = {"CanDraw","DisplayedPingMs","DisplayName","EnsureStyles","Fill","HasRemote","HasVitals",
            "IsCoopDown","Label","LogPingRows","NativeHealthBottom","SlotLabel","TryGetVitals"};
        foreach (var id in body.DescendantNodes().OfType<IdentifierNameSyntax>())
        {
            if (id.Identifier.ValueText == "latencyMs" && Same(model.GetSymbolInfo(id).Symbol,latency))
            {
                var arg = id.Parent as ArgumentSyntax;
                var binary = id.Parent as BinaryExpressionSyntax;
                var assign = id.Parent as AssignmentExpressionSyntax;
                if ((arg != null && arg.RefKindKeyword.RawKind == 0 && formatter.ArgumentList.Arguments.Contains(arg)) ||
                    (binary != null && (binary.IsKind(SyntaxKind.NotEqualsExpression) ||
                        binary.IsKind(SyntaxKind.LessThanExpression) || binary.IsKind(SyntaxKind.GreaterThanExpression))) ||
                    (assign != null && assign.Right == id && Flat(assign.Left) == "hudState.pingRowProbe[slot]"))
                    continue;
                return "published-ping-rewritten-or-escaped";
            }
            if (id.Identifier.ValueText != "hudState" && id.Identifier.ValueText != "view") continue;
            bool isState = Same(model.GetSymbolInfo(id).Symbol,local);
            bool isView = Same(model.GetSymbolInfo(id).Symbol,view);
            if (!isState && !isView) continue;
            var receiver = id.Parent as MemberAccessExpressionSyntax;
            if (receiver != null && receiver.Expression == id)
            {
                string name = receiver.Name.Identifier.ValueText;
                var use = model.GetSymbolInfo(receiver);
                if (isState && stateFields.Contains(name) && use.Symbol is IFieldSymbol &&
                    Same(use.Symbol.ContainingType,stateType)) continue;
                if (isView && portReads.Contains(name) && use.Symbol is IPropertySymbol &&
                    Same(use.Symbol.ContainingType,port) && ReadPort((IPropertySymbol)use.Symbol)) continue;
                if (isView && name == "Ink" && use.Symbol is IPropertySymbol && Same(use.Symbol.ContainingType,port) &&
                    Body(use.Symbol) == "{get{returnGUI.color;}set{GUI.color=value;}}") continue;
                var invoke = receiver.Parent as InvocationExpressionSyntax;
                // Unity cosmetic types are intentionally not referenced; resolve the
                // one real port member, not an extension, name-only helper or method group.
                var target = isView && invoke != null && invoke.Expression == receiver && portCalls.Contains(name)
                    ? port.GetMembers(name).OfType<IMethodSymbol>().SingleOrDefault() : null;
                if (target != null && !target.ReturnsByRef && !target.ReturnsByRefReadonly &&
                    (Same(use.Symbol,target) || (use.Symbol == null && use.CandidateSymbols.Length == 1 &&
                        Same(use.CandidateSymbols[0],target))))
                    continue;
                return "unreviewed-hud-member";
            }
            var rowArg = id.Parent as ArgumentSyntax;
            var call = rowArg == null ? null : rowArg.Parent.Parent as InvocationExpressionSyntax;
            if (isView && rowArg != null && rowArg.RefKindKeyword.RawKind == 0 && call != null &&
                Flat(call) == "RowLive(view,slot)" && Same(model.GetSymbolInfo(call).Symbol,rowLive)) continue;
            return "owner-alias-or-escape";
        }

        var members = body.DescendantNodes().OfType<MemberAccessExpressionSyntax>().ToArray();
        if (members.Count(m => m.Name.Identifier.ValueText == "State" && Same(model.GetSymbolInfo(m).Symbol, state)) != 1)
            return "owner-alias-or-escape";
        var probeWrite = ((BlockSyntax)refresh.Statement).Statements.OfType<ExpressionStatementSyntax>()
            .SingleOrDefault(n => Flat(n) == "hudState.pingRowProbe[slot]=latencyMs;");
        if (probeWrite == null || probeWrite.SpanStart >= textWrite.SpanStart || !Reachable(model, probeWrite))
            return "missing-probe-update";

        foreach (var field in new[] { cache, probe })
        {
            var roles = Same(field, cache)
                ? new SyntaxNode[] { refresh.Condition, assignment.Left, label.ArgumentList.Arguments[1].Expression }
                : new SyntaxNode[] { refresh.Condition, ((AssignmentExpressionSyntax)probeWrite.Expression).Left };
            var uses = members.Where(m => m.Name.Identifier.ValueText == field.Name &&
                Same(model.GetSymbolInfo(m).Symbol, field)).ToArray();
            if (uses.Length != roles.Length || roles.Any(role => uses.Count(m => role.Span.Contains(m.Span) &&
                Same(model.GetSymbolInfo(m.Expression).Symbol, local) &&
                m.Parent is ElementAccessExpressionSyntax &&
                Same(model.GetSymbolInfo(((ElementAccessExpressionSyntax)m.Parent).ArgumentList.Arguments.Single().Expression).Symbol,slotSymbol)) != 1))
                return "cache-alias-or-extra-write";
        }
        return null;
    }
}
"@ -ReferencedAssemblies $roslynRefs -CompilerOptions '/langversion:5','/nowarn:1701,1702' -ErrorAction Stop
$reads = @(Get-PingCalls $draw.Body 'view.DisplayedPingMs(slot)')
$bottom = @(Get-PingCalls $draw.Body 'teamVitalsLayout.PublishPanelBottom(occupiesLeftTopColumn,y-viewport.y)')
$logs = @(Get-PingCalls $draw.Body 'view.LogPingRows()')
$pingText = @(Get-PingCalls $draw.Body 'PingText(latencyMs)')
$pingLabel = @(Get-PingCalls $draw.Body $pingLabelCall)
$cacheIssue = [PingHudCacheAudit]::Issue($hud, $hudPortHost, $heartbeat, $mod, $pingLabelCall)
if ($null -ne $cacheIssue) { Write-Host "HUD cache proof: $cacheIssue" }
Static ($reads.Count -eq 1 -and $pingText.Count -eq 1 -and $pingLabel.Count -eq 1 -and
    $reads[0].Parent.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.VariableDeclaratorSyntax] -and
    $reads[0].Parent.Parent.Identifier.ValueText -ceq 'latencyMs' -and
    ($null -eq $cacheIssue) -and
    $reads[0].SpanStart -lt $pingText[0].SpanStart -and $pingText[0].SpanStart -lt $pingLabel[0].SpanStart -and
    $constructors.Count -eq 1 -and $ownerFields.Count -eq 1 -and
    (Get-CSharpTokens $constructors[0].Body) -ceq '{this.owner=owner;}' -and
    (Get-CSharpTokens $drawBridge.Body) -ceq '{TeamHudPresentation.DrawTeamVitals(newTeamHudPort(this));}' -and
    (Get-CSharpTokens $readBridge.Body) -ceq '{returnowner.DisplayedPingMs(slot);}') 'hud-reads-the-published-snapshot'
$drawNames = @($draw.Body.DescendantTokens() | ForEach-Object ValueText)
Static ('WorstLatencyMs' -cnotin $drawNames -and 'LocalPingMs' -cnotin $drawNames) 'hud-has-no-local-rtt-fallback'
Static ($reads.Count -eq 1 -and $logs.Count -eq 1 -and $bottom.Count -eq 1 -and
    $pingLabel.Count -eq 1 -and $pingLabel[0].SpanStart -lt $bottom[0].SpanStart -and $bottom[0].SpanStart -lt $logs[0].SpanStart -and
    $bottom[0].Parent.Parent -eq $draw.Body -and $logs[0].Parent.Parent -eq $draw.Body -and
    (Get-CSharpTokens $logBridge.Body) -ceq '{owner.LogPingRows();}') 'hud-logs-once-after-all-rows'
$allNames = @(@($fieldSources,$hud,$hudPortHost,$session) | ForEach-Object { (Parse-CSharp $_).DescendantTokens() | ForEach-Object ValueText })
Static ('ReportedPingMs' -cnotin $allNames) 'no-second-display-reader-left'
function Test-DirectPingStatement($block,[string]$statement) {
    return @($block.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and (Get-CSharpTokens $_) -ceq $statement
    }).Count -eq 1
}
function Select-PingBranch($block,[string]$condition) {
    $hits = @($block.Statements | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax] -and
        (Get-CSharpTokens $_.Condition) -ceq $condition -and
        $_.Statement -is [Microsoft.CodeAnalysis.CSharp.Syntax.BlockSyntax]
    })
    if ($hits.Count -ne 1) { throw "Expected one executable ping lifecycle branch: $condition" }
    return $hits[0].Statement
}
$drop = (Select-CSharpMethod $sessionUnit EtgMultiplayerPlugin DropConnection 'PeerHandle,Peer,string').Body
$clear = (Select-CSharpMethod $sessionUnit EtgMultiplayerPlugin ClearPeerState '').Body
$release = (Select-CSharpMethod $sessionUnit EtgMultiplayerPlugin ReleaseDepartedSeat 'Peer,string').Body
$remove = (Select-CSharpMethod $sessionUnit EtgMultiplayerPlugin RemoveRemotePlayer int).Body
$dropBranch = Select-PingBranch $drop 'IsClient'
$dropCleanup = 'RunCleanupStepIsolated(cleanupPhase,"ClearPingSnapshot",delegate{ClearPingSnapshot();});'
Static ((Test-DirectPingStatement $dropBranch $dropCleanup) -and
    @(Get-PingCalls $drop 'ClearPingSnapshot()').Count -eq 1) 'client-disconnect-clears-the-snapshot'
Static ((Test-DirectPingStatement $clear 'ClearPingSnapshot();') -and @(Get-PingCalls $clear 'ClearPingSnapshot()').Count -eq 1) 'session-reset-clears-the-snapshot'
Static ((Test-DirectPingStatement (Select-PingBranch $release 'slot>0') 'InvalidatePingSlot(slot);') -and
    @(Get-PingCalls $release 'InvalidatePingSlot(slot)').Count -eq 1) 'seat-release-invalidates-its-slot'
Static ((Test-DirectPingStatement $remove 'InvalidatePingSlot(slot);') -and @(Get-PingCalls $remove 'InvalidatePingSlot(slot)').Count -eq 1) 'roster-removal-invalidates-its-slot'
$static | Set-Content -LiteralPath (Join-Path $run 'static.log') -Encoding utf8
$static | ForEach-Object { Write-Host $_ }
$result.staticChecks = $static.Count
$result.failed = @($static | Where-Object { $_ -like 'FAIL *' })

# Pair the actual disconnect call site with the actual lifecycle wrapper. No other
# disconnect I/O is projected, and the unchanged fixture's 27 checks still run.
$cleanupPhase = @($dropBranch.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.LocalDeclarationStatementSyntax] -and
    (Get-CSharpTokens $_) -ceq 'conststringcleanupPhase="disconnect";'
})
$cleanupCall = @($dropBranch.Statements | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ExpressionStatementSyntax] -and (Get-CSharpTokens $_) -ceq $dropCleanup
})
if ($cleanupPhase.Count -ne 1 -or $cleanupCall.Count -ne 1 -or $cleanupPhase[0].SpanStart -ge $cleanupCall[0].SpanStart) {
    throw 'Missing executable disconnect ping callback.'
}
$cleanupWrapper = Select-CSharpMethod (Parse-CSharp $lifecycle) EtgMultiplayerPlugin RunCleanupStepIsolated 'string,string,Action'
$pieces.Add($cleanupWrapper.ToString())
$pieces.Add('private void RunProjectedPingDisconnectCleanup() { ' + $cleanupPhase[0].ToString() + ' ' + $cleanupCall[0].ToString() + ' }')
$pieces.Add('} }')
$text = $pieces -join ([string][char]13 + [string][char]10)
$extracted = Join-Path $run 'PingDisplayProduct.cs'
$generated.Add($extracted)
[IO.File]::WriteAllText($extracted, $text)
$fixtureBody = [IO.File]::ReadAllText($fixture)
$fixturePoint = '// ---- the broadcast flag never leaks out of its batch ----'
if ([regex]::Matches($fixtureBody,[regex]::Escape($fixturePoint)).Count -ne 1) { throw 'Missing unique fixture callback observation point.' }
$callbackCheck = @"
if (failures == 0)
            {
                bool hadSnapshot = life.DisplayedPingMs(1) >= 0f;
                if (hadSnapshot) life.RunProjectedPingDisconnectCleanup();
                bool cleared = hadSnapshot && life.DisplayedPingMs(1) < 0f;
                Console.WriteLine((cleared ? "PASS " : "FAIL ") + "isolated-disconnect-executes-real-ping-callback");
                if (!cleared) failures++;
            }

            $fixturePoint
"@
$fixtureProjection = Join-Path $run 'PingDisplayFixture.cs'
$generated.Add($fixtureProjection)
[IO.File]::WriteAllText($fixtureProjection,$fixtureBody.Replace($fixturePoint,$callbackCheck))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'PingDisplayTests.exe'
$generated.Add($exe)
$result.status = 'failed'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixtureProjection $fixtures['EtgMultiplayerProjectileWire.cs'] 2>&1 | Tee-Object -FilePath (Join-Path $run 'compile.log')
$result.compileExitCode = $LASTEXITCODE
if ($result.compileExitCode -ne 0) { throw ('Ping display test compilation failed: ' + $run) }
$log = @(& $exe 2>&1)
$exit = $LASTEXITCODE
$result.testExitCode = $exit
$log | Tee-Object -FilePath (Join-Path $run 'result.log')
$staticFailed = @($static | Where-Object { $_ -like 'FAIL *' }).Count
$result.summary = @($log | Where-Object { $_ -like 'PING-DISPLAY*' })
$result.failed = @(@($log | Where-Object { $_ -like 'FAIL *' }) + @($static | Where-Object { $_ -like 'FAIL *' }))
$result.staticChecks = $static.Count
if ($Mutations) {
    $cacheAnchor = 'hudState.pingRowText[slot] = PingText(latencyMs);'
    if ([regex]::Matches($hud,[regex]::Escape($cacheAnchor)).Count -ne 1) { throw 'Expected one real ping cache write.' }
    $refreshAnchor = 'if (hudState.pingRowText[slot] == null || hudState.pingRowProbe[slot] != latencyMs)'
    $labelAnchor = 'view.Label(new Rect(startX + 100f * scale, y, 56f * scale, 19f * scale), hudState.pingRowText[slot], hudState.teamLatencyStyle);'
    $methodAnchor = 'internal static void DrawTeamVitals(EtgMultiplayerPlugin.TeamHudPort view)'
    $renderAnchor = 'GUI.Label(rect, text, style);'
    if ([regex]::Matches($hudPortHost,[regex]::Escape($renderAnchor)).Count -ne 1) { throw 'Expected one HUD port rendering sink.' }
    foreach ($anchor in $refreshAnchor,$labelAnchor,$methodAnchor) {
        if ([regex]::Matches($hud,[regex]::Escape($anchor)).Count -ne 1) { throw "Expected one HUD mutation anchor: $anchor" }
    }
    $aliasHelper = 'private static void OverwritePingCacheControl(HudState alias, int slot) { alias.pingRowText[slot] = "--"; }'
    $alias = $hud.Replace($methodAnchor, $aliasHelper + ' ' + $methodAnchor).
        Replace($labelAnchor, 'var pingOwnerAlias = hudState; OverwritePingCacheControl(pingOwnerAlias, slot); ' + $labelAnchor)
    $hudControls = @(
        @{name='discard-ping-text-result'; cause='formatter-not-written'; source=$hud.Replace($cacheAnchor, 'PingText(latencyMs); hudState.pingRowText[slot] = "--";')},
        @{name='unreachable-refresh-guard'; cause='unreachable-refresh'; source=$hud.Replace($refreshAnchor, 'continue; ' + $refreshAnchor)},
        @{name='alias-overwrites-ping-cache'; cause='owner-alias-or-escape'; source=$alias},
        @{name='slot-rewritten-before-cache'; cause='slot-rewritten-or-escaped'; source=$hud.Replace($refreshAnchor, 'slot = (slot + 1) % 4; ' + $refreshAnchor)},
        @{name='label-discards-ping-text'; cause='label-does-not-forward-ping-text'; source=$hud; port=$hudPortHost.Replace($renderAnchor,'GUI.Label(rect, string.Empty, style);')}
    )
    foreach ($control in $hudControls) {
        $candidatePort = if ($control.ContainsKey('port')) { $control.port } else { $hudPortHost }
        $reason = [PingHudCacheAudit]::Issue($control.source, $candidatePort, $heartbeat, $mod, $pingLabelCall)
        if ($reason -cne $control.cause) { throw "HUD mutation $($control.name) did not fail for $($control.cause): $reason" }
        $rejected.Add($control.name)
        $mutationRuns.Add([ordered]@{name=$control.name; kind='hud-semantic'; rejected=$true; compileExitCode=$null; testExitCode=$null})
        Write-Host "MUTATION-REJECTED $($control.name) ($reason)"
    }
    $mutants = @(
        @('host-reads-unpublished', 'PublishPingSnapshot(heartbeatPingTable, Time.unscaledTime);', ''),
        @('no-staleness', 'if (Time.unscaledTime - reportedPingAt[slot] > PingReportStaleSeconds) return -1f;', ''),
        @('host-accepts-peer-table', 'if (!IsClient) return;', ''),
        @('no-seat-invalidation', 'reportedPingMs[slot] = -1f;', 'return;'),
        @('reset-keeps-snapshot', 'for (int index = 0; index < 4; index++) { reportedPingMs[index] = -1f; reportedPingAt[index] = 0f; }', ''),
        @('flag-leaks-out-of-batch', 'finally { pingTableBroadcastDue = false; }', 'finally { }'),
        @('unknown-decoded-as-value', 'reportedPingMs[index] = value == PingUnknown ? -1f : value;', 'reportedPingMs[index] = value;'),
        @('publish-logs-in-quiet-mode', 'if (verboseLogs) LogBoth("PING-PUBLISH', 'LogBoth("PING-PUBLISH'),
        @('receive-logs-in-quiet-mode', 'if (verboseLogs) LogBoth("PING-RECV', 'LogBoth("PING-RECV')
    )
    foreach ($m in $mutants) {
        $allowed += @(($m[0] + '.cs'),($m[0] + '.exe'),($m[0] + '.compile.log'),($m[0] + '.test.log'))
        $count = ([regex]::Matches($text, [regex]::Escape($m[1]))).Count
        if ($count -ne 1) { throw ('Mutation anchor ' + $m[0] + ' matched ' + $count + ' times') }
        $mutant = Join-Path $run ($m[0] + '.cs')
        $generated.Add($mutant)
        [IO.File]::WriteAllText($mutant, $text.Replace($m[1], $m[2]))
        $mutantExe = Join-Path $run ($m[0] + '.exe')
        $generated.Add($mutantExe)
        $mutationReceipt = [ordered]@{ name = $m[0]; compileExitCode = $null; testExitCode = $null }
        $mutationRuns.Add($mutationReceipt)
        & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $fixtureProjection $fixtures['EtgMultiplayerProjectileWire.cs'] 2>&1 |
            Tee-Object -FilePath (Join-Path $run ($m[0] + '.compile.log'))
        $mutationReceipt.compileExitCode = $LASTEXITCODE
        if ($mutationReceipt.compileExitCode -ne 0) { throw ('Mutation did not compile: ' + $m[0]) }
        $mutantLog = @(& $mutantExe 2>&1)
        $mutationReceipt.testExitCode = $LASTEXITCODE
        $mutantLog | Set-Content -LiteralPath (Join-Path $run ($m[0] + '.test.log')) -Encoding utf8
        if ($mutationReceipt.testExitCode -eq 0) { throw ('Mutation survived: ' + $m[0]) }
        $killedBy = @($mutantLog | Where-Object { $_ -like 'FAIL *' } | ForEach-Object { $_.Substring(5) })
        Write-Host ('MUTATION-REJECTED ' + $m[0] + ' by ' + ($killedBy -join ','))
        $rejected.Add($m[0])
    }
}
$result.status = if ($exit -eq 0 -and $staticFailed -eq 0) { 'passed' } else { 'failed' }
Write-Host ('PING-DISPLAY-STATIC ' + $(if ($staticFailed -eq 0) { 'PASS' } else { 'FAIL' }) + ' checks=' + $static.Count + ' failures=' + $staticFailed)
} catch {
    $result.error = $_.Exception.Message
    if ($null -eq $result.compileExitCode) { $result.status = 'blocked' }
} finally {
    $result.suiteStatus = $result.status

    try {
        if ($null -eq $created -or -not $owner) {
            throw 'Scratch identity/owner was not established; no path-based cleanup attempted.'
        }
        $items = @(Get-OwnedEntries $allowed)
        if ($Out) {
            foreach ($item in $items) {
                if ($item.FullName -cin $generated) {
                    [IO.File]::Delete($item.FullName)
                    $retired.Add($item.Name)
                }
            }
        } else {
            foreach ($item in $items) { [IO.File]::Delete($item.FullName) }
            [IO.Directory]::Delete($run,$false)
        }
        $result.cleanup.status = 'completed'
        $result.passed = $result.status -eq 'passed'
        if ($Out) {
            $stream = [IO.File]::Open((Join-Path $run 'summary.json'),[IO.FileMode]::CreateNew)
            try {
                $bytes = [Text.Encoding]::UTF8.GetBytes(($result | ConvertTo-Json -Depth 6))
                $stream.Write($bytes,0,$bytes.Length)
            } finally { $stream.Dispose() }
        }
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        $result.passed = $false
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    if (-not $Out -or $result.cleanup.status -eq 'blocked') { Write-Output ($result | ConvertTo-Json -Depth 6 -Compress) }
}
if ($Out -and $result.cleanup.status -eq 'completed') { Write-Host ('PING-DISPLAY-EVIDENCE ' + $run) }
if ($null -ne $result.testExitCode -and $result.testExitCode -ne 0) { exit $result.testExitCode }
if ($result.status -ne 'passed') { exit 1 }
exit 0
