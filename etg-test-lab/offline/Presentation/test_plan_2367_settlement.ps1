#requires -Version 7.0
$ErrorActionPreference = 'Stop'

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../../../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerDifficultyRules.cs')
    (Resolve-EtgmSrc 'EtgMultiplayerScoreboard.cs')
    (Join-Path $PSScriptRoot 'DifficultySettlementTests.cs')
)
$out = Join-Path ([IO.Path]::GetTempPath()) ('DifficultySettlement-' + [guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $out
$exe = Join-Path $out 'DifficultySettlementTests.exe'
try {
    & $csc /nologo /codepage:65001 /langversion:5 /define:ETGM_DIFFICULTY_OFFLINE_TEST /target:exe "/out:$exe" @sources
    if ($LASTEXITCODE) { throw 'Difficulty settlement compilation failed.' }
    & $exe
    if ($LASTEXITCODE) { throw 'Difficulty settlement tests failed.' }
}
finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    [IO.Directory]::Delete($out)
}

# Inspect the Unity branch as syntax only. Match code in the relevant method, not comments.
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
function Read-SourceType($name, $typeName = 'EtgMultiplayerPlugin') {
    $source = Get-Content -LiteralPath (Resolve-EtgmSrc "EtgMultiplayer$name.cs") -Raw
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($source)
    $types = @($tree.GetRoot().Members.Members | Where-Object { $_.Identifier.ValueText -ceq $typeName })
    if ($types.Count -ne 1) { throw "Expected one $typeName in $name; found $($types.Count)" }
    $types[0]
}
function Assert-Code($plugin, $method, [string[]]$expected) {
    $node = if ($method) {
        $plugin.Members | Where-Object { $_.Identifier.ValueText -ceq $method }
    } else { $plugin }
    if (!$node) { throw "Missing plugin or method: $method" }
    $code = $node.DescendantTokens().Text -join ''
    foreach ($part in $expected) {
        if (!$code.Contains($part)) { throw "Missing settlement wiring in $method : $part" }
    }
}

$score = Read-SourceType DeathSummaryRegistry
$wire = Read-SourceType Scoreboard SettlementScoreboard
Assert-Code $wire '' @('MsgSettlement=0x54;', 'SettlementHeaderSize=92;',
    'SettlementDifficultyPresetOffset=88;', 'SettlementDifficultyModesOffset=89;')
Assert-Code $score FreezeSettlement @('GetLockedRunDifficultyRules()', 'FrozenDifficultyPresetId=rules.PresetId;',
    'FrozenDifficultyModesMask=DifficultySettlementFormat.PackModesMask(rules);')
Assert-Code $score BuildSettlementPacket 'returnsettlementDisplay.BuildSettlementPacket(newSettlementWirePort(this));'
$wirePort = $score.Members | Where-Object { $_.Identifier.ValueText -ceq 'SettlementWirePort' }
Assert-Code $wirePort FrozenDifficultyPresetId 'returnowner.FrozenDifficultyPresetId;'
Assert-Code $wirePort FrozenDifficultyModesMask 'returnowner.FrozenDifficultyModesMask;'
Assert-Code $wire BuildSettlementPacket @('newbyte[SettlementHeaderSize+4*SettlementRecordSize]',
    'packet[SettlementDifficultyPresetOffset]=host.FrozenDifficultyPresetId;',
    'packet[SettlementDifficultyModesOffset]=host.FrozenDifficultyModesMask;',
    'SettlementHeaderSize+slot*SettlementRecordSize', 'host.WriteSettlementRow(packet,offset,slot);')
Assert-Code $score HandleSettlement @('preset=packet[SettlementDifficultyPresetOffset];',
    'modes=packet[SettlementDifficultyModesOffset];', 'packet[90]!=0', 'packet[91]!=0',
    'SettlementHeaderSize+i*SettlementRecordSize', 'FrozenDifficultyPresetId=preset;', 'FrozenDifficultyModesMask=modes;')
Assert-Code $score ResetSettlement @('FrozenDifficultyPresetId=0;', 'FrozenDifficultyModesMask=0;')
$badge = 'DifficultySettlementFormat.FormatSettlementBadge(FrozenDifficultyPresetId,FrozenDifficultyModesMask,UiLanguageIsChinese())'
$teamType = Read-SourceType TeamSettlement TeamSettlementRenderer
$port = $score.Members | Where-Object { $_.Identifier.ValueText -ceq 'TeamPage' }
Assert-Code $score DrawTeamSettlement 'settlementDisplay.DrawTeam(scoreboardState.teamRenderer,newTeamPage(this,view));'
Assert-Code $wire DrawTeam 'renderer.DrawTeamSettlement(page);'
Assert-Code $teamType DrawTeamSettlement 'view.DifficultyBadge()'
Assert-Code $port DifficultyBadge 'DifficultySettlementFormat.FormatSettlementBadge(game.FrozenDifficultyPresetId,game.FrozenDifficultyModesMask,UiLanguageIsChinese())'
Assert-Code (Read-SourceType DeathSummary) DrawDeathSummaryDifficulty $badge

$hudHost = Read-SourceType MinimapDockDrop
$hudPort = $hudHost.Members | Where-Object { $_.Identifier.ValueText -ceq 'TeamHudPort' }
Assert-Code $hudHost DrawTeamVitals 'TeamHudPresentation.DrawTeamVitals(newTeamHudPort(this));'
Assert-Code $hudPort PresetId 'returnowner.GetActiveFloorDifficultyRules().PresetId;'
Assert-Code $hudPort ActivePlayerCount 'returnowner.GetActiveFloorPlayerCount();'
Assert-Code $hudPort Layout 'returnowner.teamVitalsLayout;'
$hud = Read-SourceType Hud TeamHudPresentation
Assert-Code $hud DrawTeamVitals @('bytepresetId=view.PresetId;', 'intplayerCount=view.ActivePlayerCount;',
    'TeamVitalsLayoutCoreteamVitalsLayout=view.Layout;',
    'DifficultySettlementFormat.FormatPresetLabel(presetId,chinese)',
    'blankCapHeight=string.IsNullOrEmpty(blankCapText)?0f:19f*scale;',
    'totalHeight=badgeHeight+blankCapHeight+visibleRows*42f*scale;', 'y+=badgeHeight;', 'y+=blankCapHeight;',
    'teamVitalsLayout.PublishPanelBottom(occupiesLeftTopColumn,y-viewport.y);')
$layout = $hud.Members | Where-Object { $_.Identifier.ValueText -ceq 'TeamVitalsLayoutCore' }
Assert-Code $layout PublishPanelBottom 'teamVitalsBottom=occupiesLeftTopColumn?Mathf.Max(0f,heightInViewport):0f;'
'DIFFICULTY_SETTLEMENT: 0x54, reset and UI static wiring passed (Unity not run)'
