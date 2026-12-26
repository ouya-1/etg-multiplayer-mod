#requires -Version 7.3
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../..')).Path
. (Join-Path $root 'tools/test_input_index.ps1')
$src = Join-Path $root 'src'
$pluginName = 'EtgMultiplayer.EtgMultiplayerPlugin'
$coreName = 'EtgMultiplayer.EtgMultiplayerJoinClockCore'
$corePath = Join-Path $src 'Networking/EtgMultiplayerJoinClockCore.cs'
$storage = 'networkConnectStarted','networkConnectedAt'
$getters = 'ConnectStarted','ConnectedAt'

# Ban the old identifiers, including declarations. For getter writes, resolve the
# symbol so an unrelated type with a ConnectedAt member does not fail the check.
function Find-ClockViolations($index) {
    $c = $index.Compilation
    $core = $c.GetTypeByMetadataName($coreName)
    foreach ($tree in $c.SyntaxTrees) {
        $node = $tree.GetRoot()
        if ($node.ToString() -cnotmatch 'ConnectStarted|ConnectedAt|\\[uU]') { continue }
        $model = $null
        foreach ($token in $node.DescendantTokens()) {
            if ($token.RawKind -ne [int][Microsoft.CodeAnalysis.CSharp.SyntaxKind]::IdentifierToken) { continue }
            $name = $token.ValueText
            if ($name -cin $storage) {
                if ($tree.FilePath -ne $corePath) { "stale:$name" }
                continue
            }
            $id = $token.Parent
            if ($name -cnotin $getters -or $id -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.IdentifierNameSyntax]) { continue }
            $lhs = $id
            if ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberAccessExpressionSyntax] -and $lhs.Parent.Name -eq $lhs) {
                $lhs = $lhs.Parent
            }
            while ($lhs.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ParenthesizedExpressionSyntax]) { $lhs = $lhs.Parent }
            $op = $lhs.Parent
            if ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.AssignmentExpressionSyntax] -and $op.Left -eq $lhs) {
                $kind = $op.OperatorToken.Text
            } elseif ($op.Kind().ToString() -in 'PreIncrementExpression','PostIncrementExpression','PreDecrementExpression','PostDecrementExpression') {
                $kind = $op.OperatorToken.Text
            } elseif ($op -is [Microsoft.CodeAnalysis.CSharp.Syntax.ArgumentSyntax] -and $op.RefKindKeyword.Text -in 'ref','out') {
                $kind = $op.RefKindKeyword.Text
            } else { continue }
            if (!$model) { $model = $c.GetSemanticModel($tree) }
            $info = [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetSymbolInfo($model, $id)
            $symbol = $info.Symbol
            if (!$symbol -and $info.CandidateSymbols.Length -eq 1) { $symbol = $info.CandidateSymbols[0] }
            if (!$symbol -or [Microsoft.CodeAnalysis.SymbolEqualityComparer]::Default.Equals($symbol.ContainingType, $core)) {
                "${name}:$kind"
            }
        }
    }
}

$coreText = Get-Content -LiteralPath $corePath -Raw
$sample = New-TestInputIndex -VirtualSource @(@{ Path=$corePath; Text=$coreText }, @{ Path='Negative.cs'; Text=@'
namespace EtgMultiplayer {
    class Other { internal float ConnectedAt; }
    class Negative {
        float networkConnectStarted;
        void Touch(ref float x, out float y) { y = x; }
        void Check(EtgMultiplayerJoinClockCore clock, Other other) {
            networkConn\u0065ctedAt = -1f;
            other.ConnectedAt = clock.ConnectedAt;
            clock.ConnectedAt = 1f; (clock.ConnectStarted) += 2f;
            ++clock.ConnectedAt; clock.ConnectStarted--;
            Touch(ref clock.ConnectedAt, out clock.ConnectStarted);
        }
    }
}
'@ })
$bad = @(Find-ClockViolations $sample)
$expected = 'stale:networkConnectStarted','stale:networkConnectedAt','ConnectedAt:=','ConnectStarted:+=','ConnectedAt:++','ConnectStarted:--','ConnectedAt:ref','ConnectStarted:out'
if (($bad -join ',') -cne ($expected -join ',')) { throw "Clock scanner controls failed: $bad" }

$index = New-TestInputIndex -SourceDirectory $src
$violations = @(Find-ClockViolations $index)
if ($violations.Count) { throw "External clock access: $violations" }
$core = Get-TestMember -Index $index -Id "T:$coreName"
if ($core.Path -ne $corePath -or $core.Node.Modifiers.Text -contains 'partial') { throw 'Expected a standalone clock' }
foreach ($name in $storage) {
    $field = Get-TestMember -Index $index -Id "F:$coreName.$name"
    if (($field.Node.Modifiers.Text -join ' ') -cne 'private') { throw "Expected private instance storage: $name" }
}
foreach ($name in $getters) {
    $property = Get-TestMember -Index $index -Id "P:$coreName.$name"
    if (($property.Node.AccessorList.Accessors.Keyword.Text -join ',') -cne 'get') { throw "Writable getter: $name" }
}
$owner = Get-TestMember -Index $index -Id "F:$pluginName.joinClock"
$plugin = $index.Compilation.GetTypeByMetadataName($pluginName)
$members = [Microsoft.CodeAnalysis.INamespaceOrTypeSymbol].GetMethod('GetMembers', [type[]]@()).Invoke($plugin, @())
$owners = @($members | Where-Object { $_.Kind.ToString() -eq 'Field' -and $_.Type.ToString() -ceq $coreName })
if ($owners.Count -ne 1 -or $owners[0].Name -cne 'joinClock' -or ($owner.Node.Modifiers.Text -join ' ') -cne 'private readonly') {
    throw 'Expected private readonly joinClock'
}

# Match token sequences, not comments or line numbers. Keep the three accepted
# joins, four waits and both unscaled timeouts in their original branches.
function Require-Site($node, [string]$snippet) {
    $text = $node.DescendantTokens().Text -join ''
    if (!$text.Contains($snippet.Replace(' ',''))) { throw "Missing clock site: $snippet" }
}
$begin = (Get-TestMember -Index $index -Id "M:$pluginName.BeginMenuJoining").Node
$tick = (Get-TestMember -Index $index -Id "M:$pluginName.TickNativeNetworkMenu").Node
$directory = $index.Compilation.SyntaxTrees | Where-Object FilePath -eq (Join-Path $src 'Networking/EtgMultiplayerSteamDirectory.cs')
$callback = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($directory.GetRoot().DescendantNodes()) |
    Where-Object { $_.Identifier.ValueText -ceq 'OnDirectoryData' }
$directoryHost = $index.Compilation.SyntaxTrees | Where-Object FilePath -eq (Join-Path $src 'Gameplay/ItemsAndOther/Traversal/EtgMultiplayerFoyerBossRush.cs')
$accepted = @([Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax]($directoryHost.GetRoot().DescendantNodes()) |
    Where-Object { $_.Identifier.ValueText -ceq 'DirectoryJoinAccepted' -and $_.Parent.Identifier.ValueText -ceq 'SteamDirectoryHost' })
if (@($callback).Count -ne 1 -or $accepted.Count -ne 1 -or @($callback.DescendantTokens().Text -ceq 'joinClock').Count -ne 0 -or
    @($callback.DescendantTokens().Text -ceq 'DirectoryJoinAccepted').Count -ne 1) { throw 'Unexpected directory join forwarding' }
$direct = (Get-TestMember -Index $index -TypeName $pluginName -Kind Method -Name JoinDirect).Node
foreach ($method in $begin,$accepted[0],$direct) {
    $starts = @($method.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString().EndsWith('joinClock.BeginAttempt')
    })
    if ($starts.Count -ne 1) { throw "Expected one start on acceptance: $($method.Identifier)" }
}
$start = 'joinClock.BeginAttempt(Time.unscaledTime); SetNetworkMenuView(NetworkMenuView.Connecting);'
Require-Site $begin "networkMenuJoinView.SteamJoinAccepted(target); $start"
Require-Site $direct "if (!fromMenu) yield break; networkMenuJoinView.DirectJoinAccepted(); $start"
Require-Site $callback 'if (!port.Join(id)) { directoryError = port.Disposition.Error; return; } port.DirectoryJoinAccepted(id); return;'
Require-Site $accepted[0] 'owner.networkMenuJoinView.SteamJoinAccepted(id); owner.networkMenuJoinView.MarkDirectoryOrigin(); owner.joinClock.BeginAttempt(UnityEngine.Time.unscaledTime); owner.SetNetworkMenuView(NetworkMenuView.Connecting);'
$join = (Get-TestMember -Index $index -Id 'T:EtgMultiplayer.NetworkMenuJoinViewCore').Node
Require-Site $join 'void SteamJoinAccepted(string target) { steamJoining = true; steamJoinLobbyTarget = target; }'
Require-Site $join 'void DirectJoinAccepted() { steamJoining = false; }'
Require-Site $join 'void MarkDirectoryOrigin() { connectionFromBrowser = true; }'
Require-Site $tick 'if (steamJoining && !(mySlot > 0 && link == LinkState.Connected)) { joinClock.ResetConnectedAt();'
Require-Site $tick 'if (clientHostResumeRequired && clientHostCheckpoint == null) { joinClock.ResetConnectedAt();'
Require-Site $tick 'if (problem != null) { joinClock.ResetConnectedAt();'
Require-Site $tick 'return; } joinClock.ResetConnectedAt(); if (activeTransportKind == TransportKind.Steam'
Require-Site $tick 'else if (Time.unscaledTime - joinClock.ConnectStarted > SteamJoinTimeoutSeconds)'
Require-Site $tick ': Time.unscaledTime - joinClock.ConnectStarted > PeerTimeout'
Require-Site $tick 'if (joinClock.ConnectedAt < 0f) joinClock.MarkConnected(Time.unscaledTime); if (Time.unscaledTime - joinClock.ConnectedAt > 0.35f) { foyerLobbySelection.Collapse(); EnterFoyerFromNetworkMenu(); }'

# Exercise the actual two menu conditions, not a reimplementation of the gate.
$gate = [Linq.Enumerable]::OfType[Microsoft.CodeAnalysis.CSharp.Syntax.IfStatementSyntax]($tick.DescendantNodes()) |
    Where-Object { $_.Condition.ToString().Contains('joinClock.ConnectedAt') }
$probe = @"
$coreText
$([IO.File]::ReadAllText((Get-TestMember -Index $index -Id 'T:EtgMultiplayer.FoyerLobbyNavigationCore').Path))
namespace EtgMultiplayer {
    public sealed class JoinClockProbe {
        $($owner.Source)
        private static class Time { internal static float unscaledTime; }
        $((Get-TestMember -Index $index -Id "F:$pluginName.foyerLobbySelection").Source)
        bool entered;
        void EnterFoyerFromNetworkMenu() { entered = true; }
        void Expect(float start, float connected) {
            if (joinClock.ConnectStarted != start || joinClock.ConnectedAt != connected)
                throw new System.Exception("Bad join clock state");
        }
        void Tick(float now, bool ready) {
            entered = false; foyerLobbySelection.Expand();
            Time.unscaledTime = now;
            $($gate -join [Environment]::NewLine)
            if (entered != ready || foyerLobbySelection.IsCollapsed != ready)
                throw new System.Exception("Wrong lobby gate at " + now);
        }
        public void Run() {
            JoinClockProbe other = new JoinClockProbe();
            Expect(0f, -1f);
            joinClock.BeginAttempt(0f);
            Tick(0f, false); Tick(0.34999996f, false); Tick(0.35f, false); Tick(0.35000002f, true);
            Expect(0f, 0f);
            joinClock.BeginAttempt(9f);
            Expect(9f, -1f);
            Tick(10f, false); Tick(10.5f, true);
            Expect(9f, 10f);
            joinClock.ResetConnectedAt();
            Expect(9f, -1f);
            Tick(20f, false);
            Expect(9f, 20f);
            other.Expect(0f, -1f);
        }
    }
}
"@
Add-Type -TypeDefinition $probe -CompilerOptions '/langversion:5'
[EtgMultiplayer.JoinClockProbe]::new().Run()
"PASS J3 sources=$($index.Sources.Count) stale=0 externalWrites=0 controls=$($bad.Count) starts=3 waits=4 timeouts=2 strict >0.35f retry=-1f isolation OK"
