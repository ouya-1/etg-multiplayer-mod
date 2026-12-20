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

$summary = Read-SourceType DeathSummary
$methods = $summary.Members | Where-Object { $_.Identifier.ValueText -cin @(
    'ApplyDeathSummary', 'PollDeathSummarySwitchInput',
    'DeathSummarySlots', 'SlotStrings', 'DeathSummaryStats') }
$state = $summary.Members | Where-Object { $_.Identifier.ValueText -ceq 'DeathSummaryState' }
$names = $methods.DescendantTokens().ValueText
$fields = $state.Members | Where-Object { $_.Declaration.Variables[0].Identifier.ValueText -cin $names }
$rules = Read-SourceType SettlementFlowRules SettlementFlowRules
$pages = Read-SourceType DeathSummaryPagesCore EtgMultiplayerDeathSummaryPagesCore
Add-Type -TypeDefinition @"
using System;
using System.Collections.Generic;
using System.Globalization;
namespace EtgMultiplayer {
    $rules
    public class SummarySwitchTest {
        enum KeyCode { LeftArrow, A, RightArrow, D }
        static class UnityEngine {
            internal static class Input {
                internal static HashSet<KeyCode> pressed = new HashSet<KeyCode>();
                internal static bool GetKeyDown(KeyCode key) { return pressed.Contains(key); }
            }
        }
        class AmmonomiconController {
            internal static AmmonomiconController Instance = new AmmonomiconController();
            internal static bool HasInstance { get { return Instance != null; } }
            internal bool IsOpening, IsClosing, HandlingQueuedUnlocks;
        }
        internal class AmmonomiconDeathPageController {
            internal AmmonomiconDeathPageController gameObject { get { return this; } }
            internal bool activeInHierarchy = true, isRightPage = false;
            internal Transform transform = new Transform();
        }
        internal class Transform { internal Transform root { get { return this; } } }
        $pages
        class PlayerRunStats { internal int character; internal Guid participantId = Guid.NewGuid(); }
        class DeathSummaryState { $($fields -join "`n") }
        readonly DeathSummaryState deathSummaryState = new DeathSummaryState();
        readonly EtgMultiplayerDeathSummaryPagesCore deathSummaryPages = new EtgMultiplayerDeathSummaryPagesCore();
        readonly Dictionary<int, PlayerRunStats> runStats = new Dictionary<int, PlayerRunStats>();
        readonly Dictionary<int, PlayerRunStats> settlementStats = new Dictionary<int, PlayerRunStats>();
        const int MaxPeers = 3;
        int mySlot = 2, deathSummarySlots, deathSummarySwitches, probes;
        bool IsClient = true, settlementFinalized, failLeft;
        string deathSummaryReport = "";
        readonly List<string> writes = new List<string>();
        bool CoopSlotConnected(int slot) { probes++; return !settlementFinalized; }
        void LogBoth(string text) {}
        string BuildDeathSummaryCounters(List<int> slots, bool kills) { return ""; }
        void ApplyDeathSummaryNumbersPage(AmmonomiconDeathPageController page, PlayerRunStats stats,
            string who, List<int> slots, string kills, string deaths) {
            writes.Add("L" + who);
            if (failLeft) throw new InvalidOperationException("label");
        }
        void ApplyDeathSummaryEquipmentPage(AmmonomiconDeathPageController page, PlayerRunStats stats,
            string who, List<int> slots) { writes.Add("R" + who); }
        $($methods -join "`n")
        void Refresh(string expected, int switches, params KeyCode[] keys) {
            UnityEngine.Input.pressed = new HashSet<KeyCode>(keys);
            writes.Clear(); probes = 0;
            ApplyDeathSummary();
            string actual = string.Join(",", writes);
            int expectedProbes = deathSummaryPages.Page == null ? 0 : MaxPeers + 1;
            if (actual != expected || deathSummarySwitches != switches || probes != expectedProbes)
                throw new Exception("expected " + expected + " got " + actual + ", switches=" + deathSummarySwitches + ", probes=" + probes);
        }
        public static void Run() {
            var game = new SummarySwitchTest();
            var left = new AmmonomiconDeathPageController();
            var right = new AmmonomiconDeathPageController { isRightPage = true };
            game.deathSummaryPages.Select(left, right);
            game.Refresh("", 0, KeyCode.D);
            if (game.deathSummaryReport != "no-slots") throw new Exception("empty roster");
            game.runStats[2] = new PlayerRunStats { character = 12 };
            game.Refresh("L2/12,R2/12", 0);
            game.runStats[0] = new PlayerRunStats { character = 10 };
            game.runStats[3] = new PlayerRunStats { character = 13 };
            game.Refresh("L3/13,R3/13", 1, KeyCode.D);
            game.Refresh("L0/10,R0/10", 2, KeyCode.RightArrow);
            game.Refresh("L3/13,R3/13", 3, KeyCode.A, KeyCode.D);
            game.Refresh("L2/12,R2/12", 4, KeyCode.LeftArrow);
            var book = AmmonomiconController.Instance;
            book.IsOpening = true; game.Refresh("L2/12,R2/12", 4, KeyCode.A);
            book.IsOpening = false; book.IsClosing = true; game.Refresh("L2/12,R2/12", 4, KeyCode.A);
            book.IsClosing = false; book.HandlingQueuedUnlocks = true; game.Refresh("L2/12,R2/12", 4, KeyCode.D);
            book.HandlingQueuedUnlocks = false;
            right.activeInHierarchy = false;
            game.Refresh("L2/12,R2/12", 4, KeyCode.D);
            right.activeInHierarchy = true;
            game.failLeft = true; game.Refresh("L3/13", 5, KeyCode.D);
            if (!game.deathSummaryReport.StartsWith("apply-failed:")) throw new Exception("missing page failure");
            game.failLeft = false; game.Refresh("L3/13,R3/13", 5);
            game.deathSummaryPages.Select(null, right);
            game.Refresh("R3/13", 5);
            game.deathSummaryPages.Select(null, new AmmonomiconDeathPageController { isRightPage = true });
            game.Refresh("R2/12", 5);
            game.settlementFinalized = true;
            game.settlementStats[0] = new PlayerRunStats { character = 20 };
            game.settlementStats[3] = new PlayerRunStats { character = 23 };
            game.Refresh("R0/20", 5);
            game.Refresh("R3/23", 6, KeyCode.D);
            game.deathSummaryPages.Unbind();
            game.Refresh("", 6, KeyCode.D);
            game.deathSummaryPages.Select(left, null);
            game.IsClient = false; game.Refresh("L0/20", 6);
            game.settlementStats.Clear(); game.settlementStats[0] = null;
            game.Refresh("", 6);
            if (game.deathSummaryReport != "no-stats slot=0") throw new Exception("missing statistics");
            game.settlementStats.Remove(0); game.runStats.Clear();
            game.runStats[1] = new PlayerRunStats { character = 11 };
            game.Refresh("L1/11", 6, KeyCode.LeftArrow);
        }
    }
}
"@
[EtgMultiplayer.SummarySwitchTest]::Run()
'DEATH_SUMMARY: one roster, one selection, one update per available page'
