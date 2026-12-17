#requires -Version 7.0
using namespace Microsoft.CodeAnalysis.CSharp
using namespace Microsoft.CodeAnalysis.CSharp.Syntax
# J2: production declarations and dialog logic, no Unity install or build output.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$options = [CSharpParseOptions]::Default.WithLanguageVersion([LanguageVersion]::CSharp5)
$expected = [ordered]@{
    LobbyPanel = @(
        'steamBoardCards steamBoardSlotStrip steamBoardChipBg steamBoardChipText lanCopyFeedbackUntil steamBoardUsingFallback'
        'ruleDialogFrame ruleTitle rulePlayers rulePreset ruleSummary rulePreview ruleDraftPreview'
        'rulePrevious ruleNext ruleCustom ruleCancel ruleApply ruleReset ruleChecks ruleTabs ruleLoads ruleMinus rulePlus'
        'ruleDialog ruleDraft ruleTemplate rulePage rulePages'
    ) -join ' '
    LobbyPresentation = 'menuTopRule menuBottomRule menuTitleBar menuTabRule menuAddressRing menuRoomNameRing menuGateFrame'
}
$baseline = @{ LobbyPanel = 46; LobbyPresentation = 23 }
$owners = [Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$parts = foreach ($name in $expected.Keys) {
    $path = Join-Path $root "src/Session/EtgMultiplayer$name.cs"
    $tree = [CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $options)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq Error)
    if ($errors.Count) { throw ($errors -join '; ') }
    $plugin = @($tree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [ClassDeclarationSyntax] -and $_.Identifier.Text -ceq 'EtgMultiplayerPlugin'
    })
    if ($plugin.Count -ne 1) { throw "Plugin missing or repeated: $path" }
    $type = $name + 'State'
    $field = 'l' + $type.Substring(1)
    $box = @($plugin[0].Members | Where-Object {
        $_ -is [ClassDeclarationSyntax] -and $_.Identifier.Text -ceq $type
    })
    if ($box.Count -ne 1 -or $box[0].Modifiers.ToString() -cne 'private sealed') { throw "Invalid $type" }
    $moved = @(foreach ($m in $box[0].Members) {
        if ($m -isnot [FieldDeclarationSyntax] -or $m.Modifiers.ToString() -cnotin 'public','public readonly') {
            throw "Unexpected $type member: $m"
        }
        foreach ($v in $m.Declaration.Variables) {
            $owners.Add($v.Identifier.Text, $path)
            $v.Identifier.Text
        }
    })
    if (($moved -join ' ') -cne $expected[$name]) { throw "Changed fields/order: $type" }
    $owners.Add($type, $path)
    $owners.Add($field, $path)
    $direct = @($plugin[0].Members | Where-Object {
        $_ -is [FieldDeclarationSyntax] -and $_.Modifiers.ToString() -notmatch '\b(static|const)\b'
    })
    $vars = @($direct | ForEach-Object { $_.Declaration.Variables })
    $holder = "private readonly $type $field = new $type();"
    if (@($direct | Where-Object { $_.ToString() -ceq $holder }).Count -ne 1 -or
        $vars.Count -ne $baseline[$name] - $moved.Count + 1) { throw "Invalid direct fields: $name" }
    foreach ($v in $vars) {
        if ($v.Identifier.Text -cin $moved) { throw "Duplicate plugin state: $v" }
    }
    $initialized = @(foreach ($v in $vars) {
        if ($v.Identifier.Text -ceq $field) {
            foreach ($m in $box[0].Members) {
                foreach ($item in $m.Declaration.Variables) { if ($item.Initializer) { $item.Identifier.Text } }
            }
        } elseif ($v.Initializer) { $v.Identifier.Text }
    })
    $order = if ($name -eq 'LobbyPanel') {
        'ruleChecks ruleTabs ruleLoads ruleMinus rulePlus ruleNames ruleValues ruleBits ruleNavigation'
    } else { '' }
    if (($initialized -join ' ') -cne $order) { throw "Changed initializer order: $name" }
    foreach ($node in $plugin[0].DescendantNodes()) {
        if ($node -is [IdentifierNameSyntax] -and $node.Identifier.Text -cin $moved -and
            ($node.Parent -isnot [MemberAccessExpressionSyntax] -or $node.Parent.Expression.ToString() -cne $field)) {
            throw "Unqualified access: $node"
        }
    }
    Write-Host "$name direct $($baseline[$name]) -> $($vars.Count), moved $($moved.Count)"
    $box[0].ToString()
    foreach ($d in $direct) { $d.ToString() }
    foreach ($method in $plugin[0].Members) {
        if ($method -is [MethodDeclarationSyntax] -and $method.Identifier.Text -cin 'SetBossReviveValue','CloseRuleDialog') {
            $method.ToString()
        }
    }
}

# Whole tokens include reflection strings. Avoid following links into other worktrees.
$pattern = [regex]::new('\b(?:' + ($owners.Keys -join '|') + ')\b')
foreach ($dir in 'src','tests','etg-test-lab','tools') {
    foreach ($f in Get-ChildItem (Join-Path $root $dir) -File -Recurse -Attributes !ReparsePoint) {
        if ($f.FullName -eq $PSCommandPath -or $f.Extension -notin '.cs','.ps1','.psm1','.py','.sh','.csx') { continue }
        foreach ($hit in $pattern.Matches([IO.File]::ReadAllText($f.FullName))) {
            if ($owners[$hit.Value] -ne $f.FullName) { throw "Foreign token $($hit.Value) in $($f.FullName)" }
        }
    }
}

$fixture = @'
using System;
public class TrackJ2
{
    class dfTextureSprite {}
    class dfLabel {}
    class dfButton { public bool Focused; public void Focus() { Focused = true; } }
    class dfPanel { public bool IsVisible; }
    class LobbyFrame {}
    class RuleStep {}
    class LobbyNavigation {}
    enum DifficultyPresetId { Normal }
    struct RunDifficultyRules
    {
        public const byte FlagScaleByPlayers = 1, FlagEnhancedBoss = 2, FlagElites = 4, BossReviveVanillaSentinel = 255;
        public byte BossReviveArmor, BossReviveHalfHearts;
    }
    static class dfGUIManager
    {
        public static dfPanel Modal;
        public static dfPanel GetModalControl() { return Modal; }
        public static void PopModal() { Modal = null; }
    }
    public static void Run()
    {
        TrackJ2 a = new TrackJ2(), b = new TrackJ2();
        LobbyPanelState p = a.lobbyPanelState, q = b.lobbyPanelState;
        if (p == q || a.lobbyPresentationState == b.lobbyPresentationState ||
            p.ruleChecks == q.ruleChecks || p.ruleTabs == q.ruleTabs || p.ruleLoads == q.ruleLoads ||
            p.ruleMinus == q.ruleMinus || p.rulePlus == q.rulePlus || a.ruleNames == b.ruleNames ||
            a.ruleValues == b.ruleValues || a.ruleBits == b.ruleBits || a.ruleNavigation == b.ruleNavigation)
            throw new Exception("Shared UI state");
        if (p.ruleChecks.Length != 3 || p.ruleTabs.Length != 4 || p.ruleLoads.Length != 3 ||
            p.ruleMinus.Length != 6 || p.rulePlus.Length != 6 || a.ruleNames.Length != 6 ||
            a.ruleValues.Length != 6 || a.ruleBits.Length != 3 ||
            a.ruleBits[0] != 1 || a.ruleBits[1] != 2 || a.ruleBits[2] != 4 || p.steamBoardCards != null ||
            p.ruleDialog != null || p.rulePages != null) throw new Exception("Initial state");
        a.lobbyPresentationState.menuTopRule = new dfTextureSprite();
        p.ruleTabs[0] = new dfButton();
        p.rulePage = 2;
        p.ruleDialog = dfGUIManager.Modal = new dfPanel { IsVisible = true };
        p.ruleCustom = new dfButton();
        a.SetBossReviveValue(false, 0);
        a.SetBossReviveValue(true, 3);
        if (p.ruleDraft.BossReviveArmor != 3 || p.ruleDraft.BossReviveHalfHearts != 1 ||
            q.ruleDraft.BossReviveArmor != 0 || q.ruleTabs[0] != null || q.rulePage != 0 ||
            b.lobbyPresentationState.menuTopRule != null) throw new Exception("Cross-instance mutation");
        a.CloseRuleDialog(true);
        if (p.ruleDialog.IsVisible || dfGUIManager.Modal != null || !p.ruleCustom.Focused ||
            p.ruleDraft.BossReviveArmor != 0 || p.ruleDraft.BossReviveHalfHearts != 0 || p.rulePage != 2)
            throw new Exception("Close/reset");
    }
'@
$source = (@($fixture) + $parts + @('}')) -join [Environment]::NewLine
Add-Type -TypeDefinition $source -CompilerOptions '/langversion:5','/nowarn:0649,0414,0169'
[TrackJ2]::Run()
Write-Host 'PASS J2: ownership, C#5, initialization order, instance isolation, draft/reset'
