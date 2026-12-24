#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$out = Join-Path ([IO.Path]::GetTempPath()) ('etgm-difficulty-lobby-' + [Guid]::NewGuid().ToString('N'))
if ($out.StartsWith($project + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a TEMP directory outside the repository.'
}
$null = New-Item -ItemType Directory -Path $out
try {
    $exe = Join-Path $out 'DifficultyLobbyTests.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $actions = Join-Path $out 'LobbyActions.cs'
    $members = foreach ($unit in 'FoyerLobby','MidRunJoin') {
        $path = Resolve-EtgmSrc "EtgMultiplayer$unit.cs"
        $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path)).GetRoot()
        $tree.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -cin @(
                'CanLocalHostEditLobbyDifficulty','GetAuthoritativeLobbyDifficultyPresetCode','ChangeRulePreset',
                'ToggleLobbyDifficultyFlag','TryCommitHostLobbyDifficulty','CommitLobbyRuleChange','ToggleAllowMidRunJoin')
        } | ForEach-Object { $_.ToString() }
    }
    $menu = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerMenu.cs'))).GetRoot()
    $port = $menu.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'LobbyBoardPort'
    }
    $bindings = $port.Members | Where-Object {
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'owner' -or $_.Identifier.ValueText -cin @(
            'LobbyBoardPort','lobbyPanelState','DifficultyView','Difficulty','CreateNetworkMenuButton','LayoutMenuPresentation','ApplyRuleDraft')
    } | ForEach-Object { $_.ToString() }
    $panel = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerLobbyPanel.cs'))).GetRoot()
    $methods = $panel.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] }
    $ruleTypes = @($menu.DescendantNodes(); $panel.DescendantNodes()) | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BaseTypeDeclarationSyntax] -and $_.Identifier.ValueText -cin 'RuleUnit','RuleStep','RuleSlider'
    } | ForEach-Object { $_.ToString() }
    $dialog = $methods | Where-Object {
        $_.Identifier.ValueText -cin 'OpenRuleDialog','ApplyRuleDraft','CloseRuleDialog','RefreshGuestDraft','SetBossReviveValue','StepRule'
    } | ForEach-Object { $_.ToString() }
    $clicks = $methods | Where-Object { $_.Identifier.ValueText -cin 'EnsureRuleCard','EnsureRuleDialog' } |
        ForEach-Object { $_.Body.Statements } | Where-Object {
            $_.Expression.Left.Name.Identifier.ValueText -cin 'rulePages','ruleCustom','ruleApply','ruleCancel'
        } | ForEach-Object { $_.ToString() }
    [IO.File]::WriteAllText($actions, @"
using System;
namespace EtgMultiplayer {
    partial class EtgMultiplayerPlugin {
        $($members -join "`n")
        internal struct LobbyBoardPort { $($bindings -join "`n") }
        $($ruleTypes -join "`n")
        $($dialog -join "`n")
        void RegisterRuleButtons(LobbyBoardPort boardPort) { $($clicks -join "`n") }
    }
}
"@)
    $sources = @(
        (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
        (Resolve-EtgmSrc 'EtgMultiplayerDifficultyWire.cs')
        (Resolve-EtgmSrc 'EtgMultiplayerLobbyReadinessCore.cs')
        $actions
        (Join-Path $PSScriptRoot 'DifficultyLobbyTests.cs')
    )
    & $csc /nologo /codepage:65001 /langversion:5 /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY compilation failed.' }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'DIFFICULTY_LOBBY tests failed.' }
}
finally {
    Remove-Item -LiteralPath $out -Recurse -Force
}
