#requires -Version 7.0
# #2674. Only Roslyn parsing, in-memory C# 5 projection and deterministic local stand-ins.
$ErrorActionPreference = 'Stop'
$root = ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..')))
$src = Join-Path $root src
. (Join-Path $root 'tools/test_input_index.ps1')
$files = @(Get-EtgmSourceFile $src)
$libs = 'Microsoft.CodeAnalysis','Microsoft.CodeAnalysis.CSharp' | ForEach-Object { Join-Path $PSHOME "$_.dll" }
foreach ($lib in $libs) { Add-Type -Path $lib }
Add-Type -ReferencedAssemblies ($libs + @('System.Runtime','System.Linq','System.Collections','System.Collections.Immutable')) -CompilerOptions '/langversion:5','/nowarn:1701,1702' -TypeDefinition @'
using System;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

public static class W409Audit
{
    const string Counter = "steamUnexpectedPeers";
    static readonly string[] Fields = { "steamLastEnterDetail", "steamError", "pendingSteamRemovedReturnToMenu" };
    static readonly string[] Views = { "LastEnterDetail", "Error", "MenuReturnPending" };
    static readonly string[] Types = { "string", "string", "bool" };
    public static int Commands;
    static SyntaxNode FullAccess(SyntaxNode expr)
    {
        var qualifier = expr.Parent as MemberAccessExpressionSyntax;
        if (qualifier != null && qualifier.Name == expr) expr = qualifier;
        while (expr.Parent is ParenthesizedExpressionSyntax) expr = expr.Parent;
        return expr;
    }
    static bool ReadOnly(PropertyDeclarationSyntax p)
    {
        return p.AccessorList != null && p.AccessorList.Accessors.Count == 1
            && p.AccessorList.Accessors[0].IsKind(SyntaxKind.GetAccessorDeclaration);
    }
    static void CheckAccess(SyntaxNode expr, bool insideOwner)
    {
        var parent = expr.Parent;
        var arg = parent as ArgumentSyntax;
        if ((arg != null && arg.RefKindKeyword.RawKind != 0) || parent is RefExpressionSyntax
            || parent.IsKind(SyntaxKind.AddressOfExpression)) throw new Exception("Alias: " + parent);
        if (insideOwner) return;
        var assign = parent as AssignmentExpressionSyntax;
        if ((assign != null && assign.Left == expr) || parent.IsKind(SyntaxKind.PreIncrementExpression)
            || parent.IsKind(SyntaxKind.PostIncrementExpression) || parent.IsKind(SyntaxKind.PreDecrementExpression)
            || parent.IsKind(SyntaxKind.PostDecrementExpression)) throw new Exception("Write: " + parent);
    }
    static bool NamespaceOwner(TypeDeclarationSyntax type, string name)
    {
        var ns = type == null ? null : type.Parent as NamespaceDeclarationSyntax;
        return ns != null && ns.Name.ToString() == "EtgMultiplayer"
            && type is ClassDeclarationSyntax && type.Arity == 0 && type.TypeParameterList == null
            && type.Identifier.ValueText == name;
    }
    static bool ReceiveUnexpected(IdentifierNameSyntax id)
    {
        var invocation = id.Parent as InvocationExpressionSyntax;
        var statement = invocation == null ? null : invocation.Parent as ExpressionStatementSyntax;
        var block = statement == null ? null : statement.Parent as BlockSyntax;
        var method = block == null ? null : block.Parent as MethodDeclarationSyntax;
        return method != null && NamespaceOwner(method.Parent as TypeDeclarationSyntax, "EtgMultiplayerPlugin")
            && method.ExplicitInterfaceSpecifier != null
            && method.ExplicitInterfaceSpecifier.Name.ToString() == "EtgMultiplayer.DatagramReceiveFlow.IPort"
            && method.Identifier.ValueText == "Unexpected" && method.Arity == 0 && method.TypeParameterList == null
            && method.ReturnType.ToString() == "void" && method.ParameterList.Parameters.Count == 0
            && method.Body == block && block.Statements.Count == 1 && statement.Expression == invocation
            && invocation.Expression == id && invocation.ArgumentList.Arguments.Count == 0;
    }
    public static SyntaxNode Scan(string source, bool coreFile, bool writerFile, string path = "", SemanticModel model = null)
    {
        var tree = model == null ? CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.CSharp5)) : model.SyntaxTree;
        IPropertySymbol directoryDisposition = null;
        if (model != null)
        {
            var host = model.Compilation.GetTypeByMetadataName("EtgMultiplayer.EtgMultiplayerPlugin+SteamDirectoryHost");
            if (host == null) throw new Exception("Missing SteamDirectoryHost symbol");
            directoryDisposition = host.GetMembers("Disposition").OfType<IPropertySymbol>().Single();
        }
        foreach (var d in tree.GetDiagnostics())
            if (d.Severity == DiagnosticSeverity.Error) throw new Exception(d.ToString());
        var root = tree.GetRoot();
        var owners = root.DescendantNodes().OfType<ClassDeclarationSyntax>()
            .Where(c => c.Identifier.ValueText == "SteamRoomDispositionCore").ToArray();
        if (owners.Length != (coreFile ? 1 : 0)) throw new Exception("Owner declaration");
        var owner = coreFile ? owners[0] : null;
        if (owner != null)
        {
            if (owner.Modifiers.ToString() != "internal sealed") throw new Exception("Owner visibility");
            var fields = owner.Members.OfType<FieldDeclarationSyntax>().ToArray();
            if (fields.SelectMany(f => f.Declaration.Variables).Count() != Fields.Length
                || owner.Members.OfType<PropertyDeclarationSyntax>().Count() != Views.Length)
                throw new Exception("Surface: storage or query count");
            for (int i = 0; i < Fields.Length; ++i)
            {
                var field = fields.Single(f => f.Declaration.Variables.Any(v => v.Identifier.ValueText == Fields[i]));
                var view = owner.Members.OfType<PropertyDeclarationSyntax>().Single(p => p.Identifier.ValueText == Views[i]);
                if (field.Modifiers.ToString() != "private" || field.Declaration.Type.ToString() != Types[i]
                    || view.Modifiers.ToString() != "internal" || view.Type.ToString() != Types[i] || !ReadOnly(view))
                    throw new Exception("Surface: " + Fields[i]);
            }
            if (owner.Members.Any(m => !(m is FieldDeclarationSyntax || m is PropertyDeclarationSyntax || m is MethodDeclarationSyntax))
                || owner.Members.OfType<MethodDeclarationSyntax>().Any(m => m.Modifiers.ToString() != "internal" || m.ReturnType.ToString() != "void")
                || owner.DescendantTokens().Any(t => t.IsKind(SyntaxKind.RefKeyword) || t.IsKind(SyntaxKind.OutKeyword)))
                throw new Exception("Surface: mutable/ref/static API");
        }
        foreach (var n in root.DescendantNodes())
        {
            var f = n as FieldDeclarationSyntax;
            if (f != null && f.Declaration.Variables.Any(v => v.Identifier.ValueText == Counter)
                && (path != "Networking/EtgMultiplayerSteamBridge.cs" || !NamespaceOwner(f.Parent as TypeDeclarationSyntax, "EtgMultiplayerPlugin")
                    || f.Modifiers.ToString() != "public" || f.Declaration.Type.ToString() != "long"))
                throw new Exception("Outside field: expected public instance long " + Counter);
            if (f != null && f.Parent != owner && f.Declaration.Variables.Any(v => Fields.Contains(v.Identifier.ValueText)))
                throw new Exception("Outside field: " + f);
            var prop = n as PropertyDeclarationSyntax;
            if (prop != null && prop.Identifier.ValueText == Counter) throw new Exception("Counter ABI: property is not a field");
            if (prop != null && Fields.Contains(prop.Identifier.ValueText) && !ReadOnly(prop)) throw new Exception("Setter: " + prop);
            var id = n as IdentifierNameSyntax;
            if (id == null) continue;
            if (Fields.Contains(id.Identifier.ValueText))
                CheckAccess(FullAccess(id), owner != null && id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault() == owner);
            if (id.Identifier.ValueText == Counter)
            {
                var writer = id.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
                CheckAccess(FullAccess(id), path == "Networking/EtgMultiplayerSteamBridge.cs" && writer != null
                    && NamespaceOwner(writer.Parent as TypeDeclarationSyntax, "EtgMultiplayerPlugin") && writer.Identifier.ValueText == "NoteUnexpectedSteamPeer");
            }
            if (path == "Networking/EtgMultiplayerChallengeRoomTransport.cs" && id.Identifier.ValueText == "NoteUnexpectedSteamPeer")
            {
                if (!ReceiveUnexpected(id)) throw new Exception("Owner escape: " + id.Parent);
                Commands++;
            }
            if (directoryDisposition != null && id.Identifier.ValueText == "Disposition"
                && SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(id).Symbol, directoryDisposition))
            {
                var carried = FullAccess(id);
                var operation = carried.Parent as MemberAccessExpressionSyntax;
                if (path != "Networking/EtgMultiplayerSteamDirectory.cs"
                    || !NamespaceOwner(id.Ancestors().OfType<TypeDeclarationSyntax>().FirstOrDefault(), "SteamDirectoryCoordinator")
                    || operation == null || operation.Expression != carried)
                    throw new Exception("Owner escape: " + carried.Parent);
                var command = operation.Name.Identifier.ValueText;
                var invocation = operation.Parent as InvocationExpressionSyntax;
                if (command == "Error") CheckAccess(FullAccess(operation), false);
                else if ((command == "RecordError" || command == "ClearError" || command == "MarkMidRunEntry")
                    && invocation != null && invocation.Expression == operation) Commands++;
                else throw new Exception("Command escape: " + operation);
            }
            if (id.Identifier.ValueText != "steamRoomDisposition") continue;
            var access = FullAccess(id);
            var use = access.Parent as MemberAccessExpressionSyntax;
            if (path == "Networking/EtgMultiplayerChallengeRoomTransport.cs") throw new Exception("Owner escape: " + access.Parent);
            var enclosing = access.Ancestors().OfType<TypeDeclarationSyntax>().ToArray();
            var propOwner = access.Ancestors().OfType<PropertyDeclarationSyntax>().FirstOrDefault();
            var statement = access.Parent as ReturnStatementSyntax;
            bool pluginPort = enclosing.Length == 2 && enclosing[0].TypeParameterList == null
                && enclosing[1].TypeParameterList == null && enclosing[1].Identifier.ValueText == "EtgMultiplayerPlugin"
                && enclosing[1].Parent is NamespaceDeclarationSyntax
                && ((NamespaceDeclarationSyntax)enclosing[1].Parent).Name.ToString() == "EtgMultiplayer";
            if (pluginPort && statement != null && access.ToString() == "owner.steamRoomDisposition"
                && propOwner != null && propOwner.Modifiers.ToString() == "internal" && ReadOnly(propOwner)
                && propOwner.AccessorList.Accessors[0].Body != null && propOwner.AccessorList.Accessors[0].Body.Statements.Count == 1
                && path == "Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs"
                && enclosing[0] is StructDeclarationSyntax && enclosing[0].Identifier.ValueText == "SteamDirectoryHost"
                && propOwner.Identifier.ValueText == "Disposition" && propOwner.Type.ToString() == "SteamRoomDispositionCore")
                continue;
            var arg = access.Parent as ArgumentSyntax;
            var call = arg == null ? null : arg.Parent.Parent as InvocationExpressionSyntax;
            var method = access.Ancestors().OfType<MethodDeclarationSyntax>().FirstOrDefault();
            if (path == "Networking/EtgMultiplayerSteamBridge.cs" && access.ToString() == "steamRoomDisposition"
                && method != null && call != null && arg.RefKindKeyword.RawKind == 0 && call.ArgumentList.Arguments.Count == 1
                && ((method.Identifier.ValueText == "UninstallSteamSocketsBackend" && call.Expression.ToString() == "steamBackendTransportSlots.RetireSockets")
                    || (method.Identifier.ValueText == "UninstallSteamLegacyBackend" && call.Expression.ToString() == "steamBackendTransportSlots.RetireLegacy")))
                continue;
            if (!writerFile || use == null || use.Expression != access) throw new Exception("Owner escape: " + access.Parent);
            if (Views.Contains(use.Name.Identifier.ValueText)) CheckAccess(FullAccess(use), false);
            else if (use.Parent is InvocationExpressionSyntax && ((InvocationExpressionSyntax)use.Parent).Expression == use) Commands++;
            else throw new Exception("Command escape: " + use);
        }
        return root;
    }
}
'@

$owned = 'Networking/EtgMultiplayerSteamBridge.cs','Networking/EtgMultiplayerModReceivePump.cs',
    'Networking/EtgMultiplayerSteamDirectory.cs','Networking/EtgMultiplayerSteamRecovery.cs',
    'Session/EtgMultiplayerIdentity.cs','Session/EtgMultiplayerSession.cs'
$corePath = 'Networking/EtgMultiplayerSteamRoomDispositionCore.cs'
$receivePath = 'Networking/EtgMultiplayerChallengeRoomTransport.cs'
$units = @{}
$index = New-TestInputIndex -SourceFiles $files.FullName
$trees = @{}
foreach ($tree in $index.Compilation.SyntaxTrees) { $trees[$tree.FilePath] = $tree }
foreach ($f in $files) {
    $path = [IO.Path]::GetRelativePath($src,$f.FullName).Replace('\','/')
    $isCore = $path -ceq $corePath
    $code = [IO.File]::ReadAllText($f.FullName)
    $model = $index.Compilation.GetSemanticModel($trees[$f.FullName])
    try { $ast = [W409Audit]::Scan($code,$isCore,($path -cin $owned),$path,$model) }
    catch { throw "$path : $_" }
    if ($isCore) { $coreText = $code; $coreType = $ast.Members[0].Members[0] }
    if ($path -ceq $receivePath) { $receiveAst = $ast; $receiveText = $code }
    if ($path -ceq 'Session/EtgMultiplayerSessionAuthorityAccess.cs') { $sessionPortUnit = $ast.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' } }
    if ($path -cin $owned) {
        $ownerName = switch -CaseSensitive ($path) {
            'Networking/EtgMultiplayerSteamRecovery.cs' { 'SteamMembershipRecovery' }
            'Networking/EtgMultiplayerModReceivePump.cs' { 'DatagramReceiveFlow' }
            'Networking/EtgMultiplayerSteamDirectory.cs' { 'SteamDirectoryCoordinator' }
            'Session/EtgMultiplayerIdentity.cs' { 'ParticipantIdentityFlow' }
            default { 'EtgMultiplayerPlugin' }
        }
        $plugin = @($ast.Members[0].Members | Where-Object { $_.Identifier.ValueText -ceq $ownerName })
        if ($plugin.Count -ne 1) { throw "Expected one $ownerName in $path" }
        $units[$path] = $plugin[0]
    }
}
if (!$coreType -or $units.Count -ne $owned.Count) { throw 'Missing input unit' }
$commands = [W409Audit]::Commands

$bad = [ordered]@{
    'void F(){ p.steamError = "x"; }' = 'Write:'
    'void F(){ steamLastEnterDetail += "x"; }' = 'Write:'
    'void F(){ ++(this.steamUnexpectedPeers); }' = 'Write:'
    'void F(){ p.\u0073teamUnexpectedPeers--; }' = 'Write:'
    'void F(){ M(ref p.pendingSteamRemovedReturnToMenu); }' = 'Alias:'
    'void F(){ M(out steamError); }' = 'Alias:'
    'void F(){ M(ref this.steamRoomDisposition.Error); }' = 'Alias:'
    'void F(){ M(ref this.steamUnexpectedPeers); }' = 'Alias:'
    'string steamError { get; set; }' = 'Setter:'
    'long steamUnexpectedPeers;' = 'Outside field:'
    'object F(){ return steamRoomDisposition; }' = 'Owner escape:'
    'object F(){ return owner.steamRoomDisposition; }' = 'Owner escape:'
    'void F(){ external.RetireSockets(steamRoomDisposition); }' = 'Owner escape:'
}
foreach ($snippet in $bad.Keys) {
    try { $null = [W409Audit]::Scan("class Bad { $snippet }",$false,$true) }
    catch { if ($_.Exception.GetBaseException().Message.StartsWith($bad[$snippet])) { continue }; throw }
    throw "Missed negative: $snippet"
}
$foyerPath = 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs'
$portBad = @(
    @{ Path=$foyerPath; Code='namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { struct SteamDirectoryHost { object Leak() { return owner.steamRoomDisposition; } } } }' }
    @{ Path=$foyerPath; Code='namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { struct Decoy { internal SteamRoomDispositionCore Disposition { get { return owner.steamRoomDisposition; } } } } }' }
    @{ Path='Networking/EtgMultiplayerSteamDirectory.cs'; Code='namespace EtgMultiplayer { class SteamDirectoryCoordinator { object Leak(EtgMultiplayerPlugin.SteamDirectoryHost port) { return port.Disposition; } } }' }
    @{ Name='directory-disposition-alias'; Path='Networking/EtgMultiplayerSteamDirectory.cs'; Code='namespace EtgMultiplayer { class SteamDirectoryCoordinator { object Leak(EtgMultiplayerPlugin.SteamDirectoryHost source) { var alias = source; return alias.Disposition; } } }' }
    @{ Name='receive-command-outside-boundary'; Path=$receivePath; Code='namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { void Outside() { NoteUnexpectedSteamPeer(); } } }' }
    @{ Name='session-disposition-escape'; Path='Session/EtgMultiplayerSessionAuthorityAccess.cs'; Code='namespace EtgMultiplayer { partial class EtgMultiplayerPlugin { struct ParticipantIdentityPort { internal EtgMultiplayer.SteamRoomDispositionCore steamRoomDisposition { get { return owner.steamRoomDisposition; } } } } }' }
)
foreach ($case in $portBad) {
    $model = $null
    if ($case.Path -ceq 'Networking/EtgMultiplayerSteamDirectory.cs') {
        $oldTree = $trees[(Join-Path $src $case.Path)]
        $caseTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($case.Code,$oldTree.Options,$oldTree.FilePath)
        $mutated = $index.Compilation.ReplaceSyntaxTree($oldTree,$caseTree)
        $model = $mutated.GetSemanticModel($caseTree)
    }
    try { $null = [W409Audit]::Scan($case.Code,$false,$true,$case.Path,$model); throw 'Missed disposition port escape' }
    catch { if (!$_.Exception.GetBaseException().Message.StartsWith('Owner escape:')) { throw } }
    if ($case.Name) { Write-Output "W4-09 negative PASS $($case.Name)" }
}
$leak = $coreText.Insert($coreType.OpenBraceToken.Span.End, ' internal string[] Leak() { return new string[1]; } ')
try { $null = [W409Audit]::Scan($leak,$true,$false); throw 'Missed mutable return' }
catch { if (!$_.Exception.GetBaseException().Message.StartsWith('Surface:')) { throw } }

function Pick($type,$name) {
    $match = @($type.Members | Where-Object {
        if ($_.Kind() -eq 'FieldDeclaration') { $_.Declaration.Variables.Identifier.ValueText -ccontains $name }
        else { $_.Identifier.ValueText -ceq $name }
    })
    if ($match.Count -ne 1) { throw "Expected one member $name" }
    $match[0]
}
function CallSite($method,$command,$statementKind,$receiver='steamRoomDisposition') {
    $match = @($method.DescendantNodes() | Where-Object {
        $_.Kind() -eq 'InvocationExpression' -and $_.Expression.ToString() -ceq "$receiver.$command"
    })
    if ($match.Count -ne 1) { throw "$($method.Identifier): expected one $command" }
    $n = $match[0]
    while ($n -and $n.Kind() -ne $statementKind) { $n = $n.Parent }
    if (!$n) { throw "No enclosing $statementKind for $command" }
    $n
}
$bridge = $units[$owned[0]]
$holder = Pick $bridge 'steamRoomDisposition'
$errorGetter = Pick $bridge 'steamError'
$counter = Pick $bridge 'steamUnexpectedPeers'
$command = Pick $bridge 'NoteUnexpectedSteamPeer'
if ($holder.Modifiers.ToString() -cne 'private readonly' -or $holder.Declaration.Variables[0].Initializer.Value.ToString() -cne 'new SteamRoomDispositionCore()' -or
    $errorGetter.Modifiers.ToString() -cne 'private' -or $counter.Modifiers.ToString() -cne 'public') { throw 'Plugin read facade / per-instance owner' }

$enterMethod = Pick $bridge 'HandleSteamLobbyEnter'
$enter = CallSite $enterMethod 'RecordEnterResult' 'ExpressionStatement'
$stale = @($enterMethod.Body.Statements | Where-Object { $_.Kind() -eq 'IfStatement' -and $_.Condition.ToString() -ceq 'stale' })
$validate = @($enterMethod.DescendantNodes() | Where-Object { $_.Kind() -eq 'InvocationExpression' -and $_.Expression.ToString() -ceq 'ValidateSteamRoomAuthority' })
if ($stale.Count -ne 1 -or $validate.Count -ne 1 -or $stale[0].Span.End -gt $enter.Span.Start -or $enter.Span.End -gt $validate[0].Span.Start) { throw 'Enter result must be after stale exit and before authority/midrun marker' }
$midrun = CallSite (Pick $units[$owned[2]] 'ValidateSteamRoomAuthority') 'MarkMidRunEntry' 'IfStatement' 'port.Disposition'
function Receive-Forwarders($root) {
    $owners = @(foreach ($ns in $root.Members) {
        if ($ns.Kind() -ne 'NamespaceDeclaration' -or $ns.Name.ToString() -cne 'EtgMultiplayer') { continue }
        $ns.Members | Where-Object {
            $_.Kind() -eq 'ClassDeclaration' -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and
            $_.Arity -eq 0 -and $null -eq $_.TypeParameterList
        }
    })
    if ($owners.Count -ne 1) { throw 'Receive port boundary: EtgMultiplayerPlugin owner' }
    foreach ($spec in @(
        @{ Name='IsSteam'; Type='bool'; Args='PeerHandle'; Statement='ReturnStatement' }
        @{ Name='Authorized'; Type='bool'; Args='PeerHandle,byte[],int,int'; Statement='ReturnStatement' }
        @{ Name='Unexpected'; Type='void'; Args=''; Statement='ExpressionStatement' }
    )) {
        $nodes = @($owners[0].Members | Where-Object {
            $_.Kind() -eq 'MethodDeclaration' -and $_.Identifier.ValueText -ceq $spec.Name -and
            $_.Arity -eq 0 -and $null -eq $_.TypeParameterList -and $_.Modifiers.Count -eq 0 -and
            $_.ReturnType.ToString() -ceq $spec.Type -and $null -ne $_.ExplicitInterfaceSpecifier -and
            $_.ExplicitInterfaceSpecifier.Name.ToString() -ceq 'EtgMultiplayer.DatagramReceiveFlow.IPort' -and
            ($_.ParameterList.Parameters.Type -join ',') -ceq $spec.Args -and
            !($_.ParameterList.Parameters | Where-Object { $_.Modifiers.Count -ne 0 })
        })
        if ($nodes.Count -ne 1 -or $nodes[0].Body.Statements.Count -ne 1 -or
            $nodes[0].Body.Statements[0].Kind() -ne $spec.Statement -or !$nodes[0].Body.Statements[0].Expression -or
            $nodes[0].Body.Statements[0].Expression.Kind() -ne 'InvocationExpression') {
            throw "Receive port boundary: $($spec.Name)"
        }
        $nodes[0]
    }
}
$forwarders = @(Receive-Forwarders $receiveAst)
$unexpected = $forwarders[2]
$receiveBad = [ordered]@{
    'receive-unexpected-missing' = $receiveText.Remove($unexpected.Span.Start,$unexpected.Span.Length)
    'receive-unexpected-comment-only' = $receiveText.Remove($unexpected.Body.Span.Start,$unexpected.Body.Span.Length).
        Insert($unexpected.Body.Span.Start,'{ /* { NoteUnexpectedSteamPeer(); } */ }')
}
foreach ($name in $receiveBad.Keys) {
    $mutatedAst = [W409Audit]::Scan($receiveBad[$name],$false,$false,$receivePath)
    try { $null = Receive-Forwarders $mutatedAst; throw "Missed negative: $name" }
    catch { if ($_.Exception.GetBaseException().Message -cne 'Receive port boundary: Unexpected') { throw } }
    Write-Output "W4-09 negative PASS $name"
}
$receiveFlow = $units[$owned[1]]
$inbound = Pick $receiveFlow 'SteamInboundStillAuthorized'
$unattributed = Pick $receiveFlow 'pumpUnattributed'
$interface = Pick $receiveFlow 'IPort'
$portApi = $(foreach ($method in $forwarders) { Pick $interface $method.Identifier.ValueText }) -join [Environment]::NewLine
$forwarderText = $forwarders -join [Environment]::NewLine
$midrun = $midrun.ToString().Replace('port.Disposition.', 'steamRoomDisposition.')
$hello = CallSite (Pick $units[$owned[4]] 'HandleParticipantHello') 'NoteUnexpectedSteamPeer' 'IfStatement' 'port'
$identityPort = Pick $sessionPortUnit 'ParticipantIdentityPort'
$sessionApi = $(foreach ($member in 'owner','ParticipantIdentityPort','IsSteamPeerHandle','BindSteamParticipant','NoteUnexpectedSteamPeer','BuildPacket','SendTo','MsgReject','RejectReasonContentManifest','LogBoth') {
    Pick $identityPort $member
}) -join [Environment]::NewLine
foreach ($m in 'TickSteamSocketsFlow','OnSteamLobbyChatUpdate','LeaveSteamLobby') {
    $branch = CallSite (Pick $bridge $m) 'DeferMenuReturn' 'IfStatement'
    if ($branch.Condition.ToString() -cne 'GameManager.Instance.IsLoadingLevel') { throw "$m no longer defers on loading" }
}
$reject = CallSite (Pick $units[$owned[5]] 'HandleClientReject') 'DeferMenuReturn' 'IfStatement'
$tick = (Pick $bridge 'TickSteamBridge').Body.Statements[0..1] -join [Environment]::NewLine
$clientStart = (Pick $bridge 'BeginSteamClientSession').Body.Statements[0..1] -join [Environment]::NewLine
$hostStart = (Pick $bridge 'BeginSteamHostSession').Body.Statements[0..1] -join [Environment]::NewLine
$leave = (Pick $bridge 'LeaveSteamLobby').Body.Statements
$sentinel = @($leave | Where-Object { $_.ToString() -ceq 'steamLeaves++;' })
if ($sentinel.Count -ne 1) { throw 'Leave cleanup boundary' }
$leavePrefix = $leave[0..($leave.IndexOf($sentinel[0]))] -join [Environment]::NewLine

# Exercise real production statements/guards. Only the Steam/game side effects are replaced.
$fixture = @"
using System;
using UnityEngine = EtgMultiplayer;
$coreText
namespace EtgMultiplayer {
internal struct Vector3 { public static readonly Vector3 zero = new Vector3(); }
internal struct PeerHandle { public bool steam, admitted; }
internal sealed class DatagramReceiveFlow {
    internal interface IPort {
        $portApi
    }
    $unattributed
    $inbound
}
public sealed class EtgMultiplayerPlugin : EtgMultiplayer.DatagramReceiveFlow.IPort {
    $holder
    $errorGetter
    $counter
    $command
    internal struct ParticipantIdentityPort { $sessionApi }
    void Enter(EnterResult result, bool ioFailure, int members) { $enter }
    void MidRun(bool recovering, string phase, bool midRunAllowed, int memberCap, int effectiveCount) { $midrun }
    $forwarderText
    void Hello(PeerHandle endpoint, Guid identity, int assignedSlot) { var port = new ParticipantIdentityPort(this); $hello accepted++; }
    void Reject(bool loadingLevel, bool inDungeon) { $reject }
    void TickReturn() { $tick }
    void BeginClient() { $clientStart }
    bool BeginHost() { $hostStart return false; }
    void LeavePrefix() { $leavePrefix }
"@ + @'

    readonly DatagramReceiveFlow receiveFlow = new DatagramReceiveFlow();
    bool SteamInboundStillAuthorized(PeerHandle from, byte[] data, int offset, int count) {
        return receiveFlow.SteamInboundStillAuthorized(this, from, data, offset, count);
    }
    struct EnterResult { public uint m_EChatRoomEnterResponse; public bool m_bLocked; }
    bool IsSteamPeerHandle(PeerHandle peer) { return peer.steam; }
    bool SteamPeerPacketAuthorized(PeerHandle peer, byte[] data, int offset, int count) { return peer.admitted; }
    bool BindSteamParticipant(PeerHandle peer, Guid identity, int slot) { return peer.admitted; }
    const byte MsgReject = 1, RejectReasonContentManifest = 7;
    static byte[] BuildPacket(byte type, byte slot, Vector3 position, byte reason) { return new byte[] {type, reason}; }
    void SendTo(byte[] packet, PeerHandle peer) { countAtRejection = steamUnexpectedPeers; }
    void LogBoth(string text) {}
    long countAtRejection, steamLeaves;
    int accepted;

    sealed class GameManager {
        internal static GameManager Instance; internal static bool HasInstance;
        internal bool IsFoyer, IsPaused, IsLoadingLevel;
        internal string calls = ""; internal Action onLoad;
        internal void ForceUnpause() { calls += "unpause;"; IsPaused = false; }
        internal void LoadMainMenu() { calls += "menu;"; onLoad(); }
    }
    bool sessionStarted, transportReady, hosting, UsesSteamTransport;
    readonly Admission sessionAdmission = new Admission();
    bool reopenNetworkMenuAfterLeave { get { return sessionAdmission.Reopen; } set { sessionAdmission.Reopen = value; } }
    sealed class Admission {
        internal bool Reopen;
        internal void RequestMenuReopenAfterLeave() { Reopen = true; }
    }
    bool UseSteamTransport() { return transportReady; }
    void SetSteamEvent(string value) {}
    object steamLobby;
    struct CSteamID { public ulong m_SteamID; }
    CSteamID steamLobbyId;
    bool SteamIsHostSide() { return true; }
    static class SteamLobbyMetadata { public const string PingLocationKey = "ping"; }
    static class SteamMatchmaking {
        internal static void SetLobbyJoinable(CSteamID lobby, bool open) { throw new Exception("joinable"); }
        internal static void DeleteLobbyData(CSteamID lobby, string key) { throw new Exception("metadata"); }
        internal static Action onLeave;
        internal static void LeaveLobby(CSteamID lobby) { onLeave(); }
    }
    string cancelSaw, bindingsSaw, closeSaw;
    void CancelSteamMembershipRecovery() { cancelSaw = steamError; }
    void ClearSteamParticipantBindings() { bindingsSaw = steamError; }
    void CloseSteamTransportSessions() { closeSaw = steamError; throw new Exception("close"); }

    static int checks;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); checks++; }
    bool Fresh() { return steamRoomDisposition.LastEnterDetail == "none" && steamError == ""
        && steamUnexpectedPeers == 0 && !steamRoomDisposition.MenuReturnPending; }

    public static int Run() {
        checks = 0;
        var a = new EtgMultiplayerPlugin(); var b = new EtgMultiplayerPlugin();
        var abi = typeof(EtgMultiplayerPlugin).GetField("steamUnexpectedPeers");
        Check(abi != null && abi.FieldType == typeof(long) && !abi.IsStatic && !abi.IsInitOnly && !abi.IsLiteral, "public writable long field");
        var s = a.steamRoomDisposition;
        Check(a.Fresh() && b.Fresh() && s != b.steamRoomDisposition, "defaults / distinct owners");

        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 8, m_bLocked = true }, true, 0);
        Check(s.LastEnterDetail == "response=8 locked=1 io=1 members=0", "failed enter detail");
        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 1 }, false, 3);
        const string detail = "response=1 locked=0 io=0 members=3";
        Check(s.LastEnterDetail == detail, "replace with current result");
        a.MidRun(true,"in_run",true,4,3);
        a.MidRun(false,"lobby",true,4,3);
        a.MidRun(false,"in_run",false,4,3);
        a.MidRun(false,"in_run",true,0,-1);
        a.MidRun(false,"in_run",true,4,4);
        Check(s.LastEnterDetail == detail, "no mark on recovery / lobby / closed / no capacity / full");
        a.MidRun(false,"in_run",true,4,3);
        const string marked = detail + " midrun=1";
        Check(s.LastEnterDetail == marked, "midrun appends to recorded detail");

        var local = new PeerHandle();
        var allowed = new PeerHandle { steam=true, admitted=true };
        var refused = new PeerHandle { steam=true };
        Check(a.SteamInboundStillAuthorized(local,null,0,0) && a.SteamInboundStillAuthorized(allowed,null,0,0)
            && a.steamUnexpectedPeers == 0 && a.receiveFlow.pumpUnattributed == 0, "unrelated/authorized receive");
        Check(!a.SteamInboundStillAuthorized(refused,null,0,0) && a.steamUnexpectedPeers == 1
            && a.receiveFlow.pumpUnattributed == 1, "first rejected receive");
        Check(!a.SteamInboundStillAuthorized(refused,null,0,0) && a.steamUnexpectedPeers == 2
            && a.receiveFlow.pumpUnattributed == 2, "second rejected receive");
        a.Hello(local,Guid.Empty,1); a.Hello(allowed,Guid.Empty,1);
        Check(a.accepted == 2 && a.countAtRejection == 0 && a.steamUnexpectedPeers == 2, "unrelated/authorized Hello");
        a.Hello(refused,Guid.Empty,1);
        Check(a.accepted == 2 && a.countAtRejection == 3 && a.steamUnexpectedPeers == 3, "count rejected hello before refusal");
        Check(b.Fresh(), "other plugin unaffected");

        a.Reject(true,false);
        s.RecordError("queued");
        Check(s.MenuReturnPending && a.steamError == "queued", "defer during load; report readable");
        a.LeavePrefix();
        Check(a.cancelSaw == "queued" && a.steamError == "" && a.bindingsSaw == null && a.steamLeaves == 0,
            "leave clears error after cancel, before null-lobby return");
        Check(s.MenuReturnPending && s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3, "leave preserves disposition");
        s.RecordError("previous");
        a.steamLobby = new object(); a.steamLobbyId.m_SteamID = 10;
        SteamMatchmaking.onLeave = delegate { Check(a.steamError == "close", "cleanup error visible before leave"); throw new Exception("leave"); };
        a.LeavePrefix();
        Check(a.cancelSaw == "previous" && a.bindingsSaw == "" && a.closeSaw == "joinable" && a.steamLeaves == 1
            && a.steamError == "leave", "leave stage order and last exception wins");
        Check(s.MenuReturnPending && s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3, "cleanup is not a full reset");

        GameManager.HasInstance = false; GameManager.Instance = null;
        a.TickReturn(); Check(s.MenuReturnPending, "no manager yet");
        GameManager.HasInstance = true; a.TickReturn(); Check(s.MenuReturnPending, "manager not bound");
        var gm = GameManager.Instance = new GameManager { IsLoadingLevel=true, IsPaused=true };
        gm.onLoad = delegate { Check(!s.MenuReturnPending && !gm.IsPaused && !a.reopenNetworkMenuAfterLeave, "clear before unpause/load/reopen"); };
        a.TickReturn(); Check(s.MenuReturnPending && gm.calls == "", "still loading");
        gm.IsLoadingLevel = false; a.TickReturn(); a.TickReturn();
        Check(!s.MenuReturnPending && a.reopenNetworkMenuAfterLeave && gm.calls == "unpause;menu;", "single return");
        s.DeferMenuReturn(); gm.IsFoyer = true; gm.calls = ""; a.reopenNetworkMenuAfterLeave = false;
        a.TickReturn(); Check(!s.MenuReturnPending && !a.reopenNetworkMenuAfterLeave && gm.calls == "", "foyer consumes without load");
        s.DeferMenuReturn(); a.sessionStarted = true; gm.IsFoyer = false;
        a.TickReturn(); Check(!s.MenuReturnPending && gm.calls == "", "running session cancels stale return");
        a.sessionStarted = false; s.DeferMenuReturn(); a.transportReady = false; a.BeginClient();
        Check(!s.MenuReturnPending && a.steamError == "Steam transport unavailable.", "client cancels even on rejected start");
        s.DeferMenuReturn(); a.hosting = a.UsesSteamTransport = true;
        Check(a.BeginHost() && !s.MenuReturnPending && a.steamError == "Steam transport unavailable.", "host cancels before existing-host fast path");
        Check(s.LastEnterDetail == marked && a.steamUnexpectedPeers == 3 && b.Fresh(), "session changes preserve diagnostics");
        a.Enter(new EnterResult { m_EChatRoomEnterResponse = 2 }, false, 1);
        Check(s.LastEnterDetail == "response=2 locked=0 io=0 members=1", "next enter replaces old midrun marker");
        b.steamRoomDisposition.RecordError("other"); b.steamRoomDisposition.DeferMenuReturn();
        Check(a.steamError != b.steamError && !s.MenuReturnPending && b.steamUnexpectedPeers == 0, "isolation in both directions");
        abi.SetValue(b, 8L); b.Hello(refused,Guid.Empty,1);
        Check(b.countAtRejection == 9 && b.steamUnexpectedPeers == 9 && a.steamUnexpectedPeers == 3, "external write / second instance");
        return checks;
    }
}}
'@
Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $fixture
$count = [EtgMultiplayer.EtgMultiplayerPlugin]::Run()

# Reject the historical getter-only ABI on the actual bridge, independently of run-time projection compilation.
$bridgeText = [IO.File]::ReadAllText((Join-Path $src $owned[0]))
$getter = $bridgeText.Remove($counter.Span.Start,$counter.Span.Length).Insert($counter.Span.Start,'public long steamUnexpectedPeers { get { return 0; } }')
try { $null = [W409Audit]::Scan($getter,$false,$true,$owned[0]); throw 'Missed getter-only' }
catch { if ($_.Exception.GetBaseException().Message -cne 'Counter ABI: property is not a field') { throw } }
Write-Output 'W4-09 negative PASS getter-only'

# Each mutant is derived from the real projected member and must compile and fail its designated observation.
$cases = @(
    @{ Name='missing-increment'; Old=$command.Body.ToString(); New='{ }'; Expected='first rejected receive' }
    @{ Name='double-increment'; Old=$command.Body.ToString(); New=('{ ' + $command.Body + $command.Body + ' }'); Expected='first rejected receive' }
    @{ Name='session-command-missing'; Old=(Pick $identityPort 'NoteUnexpectedSteamPeer').ToString(); New='internal void NoteUnexpectedSteamPeer() {}'; Expected='count rejected hello before refusal' }
    @{ Name='broad-leave-reset'; Old=(Pick $coreType 'ClearError').ToString(); New='internal void ClearError() { steamError = ""; pendingSteamRemovedReturnToMenu = false; }'; Expected='leave preserves disposition' }
)
foreach ($case in $cases) {
    $ns = 'W409' + ($case.Name -replace '-','')
    if ([regex]::Matches($fixture,[regex]::Escape($case.Old)).Count -ne 1) { throw "Not one mutation site: $($case.Name)" }
    $mutant = $fixture.Replace($case.Old,$case.New) -creplace '\bEtgMultiplayer\b',$ns
    $probe = @(Add-Type -CompilerOptions '/langversion:5' -TypeDefinition $mutant -PassThru | Where-Object FullName -ceq "$ns.EtgMultiplayerPlugin")
    if ($probe.Count -ne 1) { throw "Missing mutant: $ns" }
    try { $null = $probe[0]::Run(); throw "Missed mutant: $ns" }
    catch { if ($_.Exception.GetBaseException().Message -cne $case.Expected) { throw } }
    Write-Output "W4-09 negative PASS $($case.Name)"
}
$negatives = $bad.Count + $portBad.Count + $receiveBad.Count + $cases.Count + 2 # Mutable return and getter-only field replacement.
Write-Output "PASS T3-P2-W4-09 src=$($files.Count) dispositionFields=3 publicCounter=1 commands=$commands externalWrites=0 ref/out=0 mutableEscapes=0 C#5=$count/$count negative=$negatives/$negatives"
