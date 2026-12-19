#requires -Version 7.0
# Offline F6: real nested field initializers and selected production methods.
# No history lookup, Unity, file emission, or baseline checkout is required.
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../../tools/test_input_index.ps1')
$sourceFiles = @(Get-EtgmSourceFile (Join-Path $PSScriptRoot '../../../src'))
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
$opts = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
$parts = [Collections.Generic.List[string]]::new()
$helpers = [Collections.Generic.List[string]]::new()
function Read-Owner($leaf,$name) {
    $f = @($sourceFiles | Where-Object Name -ceq $leaf)
    if ($f.Count -ne 1) { throw "Expected one $leaf" }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($f[0].FullName),$opts)
    if (@($tree.GetDiagnostics()).Count) { throw "$leaf syntax: $($tree.GetDiagnostics())" }
    $type = @($tree.GetRoot().Members.Members | Where-Object {$_.Identifier.Text -ceq $name})
    if ($type.Count -ne 1) { throw "$leaf owner: $name" }
    $type[0]
}
$before = $after = $moved = 0
foreach ($row in @(
    @('EtgMultiplayerDeathSummaryRegistry.cs','ScoreboardState','ResetSettlement',83,47),
    @('EtgMultiplayerMinimapDockDrop.cs','DropInfoPanelState','ClearDropInfoIcon',54,40),
    @('EtgMultiplayerMinigameAuthority.cs','MinigameRuntimeState','ClearMinigameResult',51,37),
    @('EtgMultiplayerDeathSummary.cs','DeathSummaryState','CountDeathSummaryWrite',40,28)
)) {
    $path,$state,$method,$old,$expected = $row
    $found = @($sourceFiles | Where-Object Name -ieq $path)
    if ($found.Count -ne 1) { throw "Expected one $path in src, found $($found.Count)" }
    $file = $found[0]
    if ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw $path }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($file.FullName),$opts)
    if (@($tree.GetDiagnostics()).Count) { throw "$path syntax: $($tree.GetDiagnostics())" }
    $plugin = $tree.GetRoot().Members.Members | Where-Object { $_.Identifier.Text -ceq 'EtgMultiplayerPlugin' }
    $nested = @($plugin.Members | Where-Object { $_.Identifier.Text -ceq $state })
    if ($nested.Count -ne 1 -or $nested[0].Modifiers.ToString() -cne 'private sealed') { throw "$state type" }
    $members = @($nested[0].Members)
    foreach ($item in $members) {
        if ($item -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
            $item.Modifiers.Text -contains 'static') { throw "$state must contain only instance fields" }
    }
    $n = @($members.Declaration.Variables).Count
    $fields = @($plugin.Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Modifiers.Text -notcontains 'static' -and $_.Modifiers.Text -notcontains 'const'
    })
    $remaining = @($fields.Declaration.Variables).Count
    # F6 originally retained 13 direct summary fields. M3 moved exactly five of those
    # to a separate core held in Registry; do not credit those five to F6.
    $incoming = 0
    $later = 0
    $added = 0
    if ($state -ceq 'ScoreboardState') {
        # Registry also hosts death-summary storage unrelated to F6's scoreboard.
        $remaining = @($fields.Declaration.Variables.Identifier.Text | Where-Object {$_ -cnotmatch '^deathSummary'}).Count
        $renderer = @($members | Where-Object {$_.Declaration.Type.ToString() -ceq 'TeamSettlementRenderer'})
        if ($renderer.Count -ne 1 -or $renderer[0].Modifiers.Text -notcontains 'readonly' -or
            $renderer[0].Declaration.Variables[0].Initializer.Value.ToString() -cne 'new TeamSettlementRenderer()') {throw 'renderer owner'}
        $added = $renderer.Count
        # Five display data fields now share one owner; the one-field view
        # cache is count neutral. Exercise the actual reset callees.
        $dc=Read-Owner 'EtgMultiplayerScoreboard.cs' 'SettlementScoreboard'
        $vc=@($plugin.Members|Where-Object {$_.Identifier.Text -ceq 'SettlementViewCacheCore'})
        $displayFields=@($dc.Members|Where-Object {$_.Kind() -eq 'FieldDeclaration' -and $_.Modifiers.Text -notcontains 'const' -and $_.Modifiers.Text -notcontains 'static'})
        if ($vc.Count -ne 1 -or
            ($displayFields.Declaration.Variables.Identifier.Text -join ',') -cne 'pending,finalized,visible,nativePage,packet'){throw 'display state split'}
        # W3-08 moved this existing holder here from the view-key partial. It
        # is a transfer, not a change to the F6 reduction.
        $keys=@($fields | Where-Object {$_.Declaration.Variables.Identifier.Text -ccontains 'settlementViewKeys'})
        if ($keys.Count -ne 1 -or $keys[0].ToString() -cne 'private readonly SettlementViewKeyCache settlementViewKeys = new SettlementViewKeyCache();') {throw 'transferred key owner'}
        $incoming = $keys.Count
        $later = 4
        $displayNames = 'Pending','Finalized','Visible','NativePage','HasPacket','BeginDisplay','RefreshPageVisibility','CommitFinalRows','SelectResultPage','ReleaseNativePage','CacheFinalPacket','ForgetFinalPacket','ResetDisplayFlags'
        $displayMembers = @($dc.Members | Where-Object {$_.Identifier.Text -cin $displayNames})
        if ($displayMembers.Count -ne $displayNames.Count) {throw 'display reset projection'}
        $helpers.Add('internal sealed class SettlementScoreboard {' + ((@($displayFields) + @($displayMembers) | ForEach-Object ToString) -join [Environment]::NewLine) + '}')
        $view=@($vc.Members|Where-Object {$_.Kind() -eq 'FieldDeclaration' -or $_.Identifier.Text -ceq 'Invalidate'})
        if ($view.Count -ne 2) {throw 'view reset projection'}
        $parts.Add('private sealed class SettlementViewCacheCore {' + (($view|ForEach-Object ToString) -join ' ') + '}')
    }
    if ($state -ceq 'DropInfoPanelState') {
        # Count the panel domain, not the minimap and HUD fields now sharing its file.
        $remaining = @($fields.Declaration.Variables.Identifier.Text | Where-Object {$_ -cmatch '^(dropInfo|interactableInfo$)'}).Count
        $presentation = @($members | Where-Object {$_.Declaration.Type.ToString() -ceq 'EtgMultiplayer.DropInfoPanelPresentation'})
        $scale = @((Read-Owner 'EtgMultiplayerDropInfoPanel.cs' 'DropInfoPanelPresentation').Members |
            Where-Object {$_.Kind() -eq 'FieldDeclaration' -and $_.Declaration.Variables.Identifier.Text -ccontains 'RectScale'})
        $scaleView = @($plugin.Members | Where-Object {$_.Kind() -eq 'PropertyDeclaration' -and $_.Identifier.Text -ceq 'dropInfoRectScale'})
        if ($presentation.Count -ne 1 -or $presentation[0].Modifiers.Text -notcontains 'readonly' -or
            $presentation[0].Declaration.Variables[0].Initializer.Value.ToString() -cne 'new EtgMultiplayer.DropInfoPanelPresentation()' -or
            $scale.Count -ne 1 -or $scaleView.Count -ne 1) {throw 'panel presentation split'}
        $added = $presentation.Count
        $later = $scale.Count
        $helpers.Add('internal sealed class DropInfoPanelPresentation {' + $scale[0].ToString() + '}')
    }
    if ($state -ceq 'DeathSummaryState') {
        $removed = 'deathSummaryPage','deathSummaryLeftPage','deathSummaryRightPage','deathSummaryBound','deathSummaryScanCount'
        $later = $removed.Count
        if ($remaining -ne 8 -or @($fields.Declaration.Variables.Identifier.Text | Where-Object { $_ -cin $removed }).Count) {
            throw 'M3 summary field split'
        }
    }
    $owner = @($fields | Where-Object { $_.Declaration.Type.ToString() -ceq $state })
    if (($n - $added) -ne $expected -or ($remaining - $incoming + $later) -ne ($old - $expected + 1) -or $owner.Count -ne 1 -or
        $owner[0].Modifiers.ToString() -cne 'private readonly' -or
        $owner[0].Declaration.Variables.Count -ne 1 -or
        $owner[0].Declaration.Variables[0].Initializer.Value.ToString() -cne "new $state()") { throw "$state shape" }
    $fn = $plugin.Members | Where-Object { $_.Identifier.Text -ceq $method }
    $tokens = @($fn.DescendantTokens().Text)
    $parts.Add($nested[0].ToString())
    $parts.Add($owner[0].ToString())
    foreach ($field in $fields) {
        if ($field.Declaration.Type.ToString() -ceq $state) { continue }
        foreach ($v in $field.Declaration.Variables) {
            if ($tokens -ccontains $v.Identifier.Text) { $parts.Add($field.ToString()); break }
        }
    }
    $parts.Add($fn.ToString())
    $before += $old
    $after += $remaining - $incoming + $later
    $moved += $n - $added
    "$state F6 direct $old -> $($remaining - $incoming + $later) moved=$($n-$added); later reduction=$later transferred in=$incoming current domain direct=$remaining"
}
if ($before - $after -ne 148 -or $moved -ne 152) { throw 'F6 reduction' }

# Unrelated Unity types have no behavior in this projection except destruction counters.
$code = @'
using System;
using System.Collections.Generic;
using EtgMultiplayer;
namespace UnityEngine {
    static class Object {
        public static int destroyed;
        public static void Destroy(object target) { if (target != null) destroyed++; }
    }
}
public sealed class F6Check {
    class Texture {} struct Rect {} class SettlementPortrait {} class GUIStyle {}
    class RoomLedgerEntry {} class GameObject {} class Camera {} class Material {}
    class PlayerRunStats {} class SettlementViewModel {} class SettlementIcon {}
    class DropInfoVisualModel {} class DropInfoVisualLayout {} class DropInfoHeaderBadgeRect {}
    struct Vector2 {} class tk2dSpriteCollectionData {} class PunchoutController {}
    class PunchoutAIActor {} class dfLabel { public object gameObject = new object(); }
    enum MinigameOutcome { None } class ParallelPunchoutState {}
    struct ParallelPunchoutReport {} struct ParallelPunchoutTerminal {} struct ParallelPunchoutStatus {}
    static class MinigameAuthorityWire { public const int MaxSlots = 4; }
    class AmmonomiconDeathPageController {} class AmmonomiconPageRenderer {}
    class Transform {} class dfPanel {} class tk2dBaseSprite {} class DeathSummaryCell {}
    class GameManager { public enum GameType { Single } }
    int textures;
    string order = "";
    void DestroySettlementTexture(SettlementIcon icon) { if (icon != null) textures++; }
    void ResetTerminalCoordination() { order += "T"; }
    void ClearSettlementIconCache() { order += "C"; }
'@ + [Environment]::NewLine + ($parts -join [Environment]::NewLine) + @'

    static void Require(bool ok, string name) { if (!ok) throw new Exception(name); }
    public static void Run() {
        F6Check a = new F6Check(), b = new F6Check();
        Require(a.scoreboardState.settlementDrainStarted == -1f && a.scoreboardState.nativeFontSize == 16
            && a.scoreboardState.settlementCorrectionCut == -1, "settlement defaults");
        Require(a.dropInfoState.dropInfoSignature == -1 && a.dropInfoState.dropInfoIconSpriteId == -1,
            "panel defaults");
        Require(a.minigameRuntime.minigameConnected.Count == 0 &&
            a.minigameRuntime.parallelPunchoutTerminalRetryAt.Length == MinigameAuthorityWire.MaxSlots,
            "minigame defaults");
        Require(a.deathSummaryState.deathSummarySlot == -1 && a.deathSummaryState.deathSummaryLastApply == -99f
            && a.deathSummaryState.deathSummaryCaptureSkip == "none", "summary defaults");
        Require(!Object.ReferenceEquals(a.scoreboardState.teamRenderer,b.scoreboardState.teamRenderer) &&
            !Object.ReferenceEquals(a.dropInfoState.Presentation,b.dropInfoState.Presentation) &&
            a.dropInfoState.Presentation.RectScale == 1f, "presentation owners");
        b.settlementDisplay.BeginDisplay(); b.settlementDisplay.CacheFinalPacket(new byte[] {9});
        a.scoreboardState.settlementAcknowledged.Add(Guid.Empty);
        a.scoreboardState.settlementDrainStarted = 9f;
        a.scoreboardState.closingStatsRevision = 55;
        a.scoreboardState.settlementDeathRecorded = true;
        a.dropInfoState.dropInfoCurrentIcon = new SettlementIcon();
        a.dropInfoState.dropInfoIconCollection = new tk2dSpriteCollectionData();
        a.dropInfoState.dropInfoIconSpriteId = 99;
        a.dropInfoState.dropInfoIconResolved = true;
        a.minigameRuntime.minigameResultLabel = new dfLabel();
        a.minigameRuntime.minigameResultTimer = 3f;
        a.deathSummaryState.deathSummarySlot = 2;
        Require(b.scoreboardState.settlementAcknowledged.Count == 0 && b.dropInfoState.dropInfoCurrentIcon == null &&
            b.minigameRuntime.minigameResultLabel == null && b.deathSummaryState.deathSummarySlot == -1,"isolation");
        int initial = UnityEngine.Object.destroyed;
        for (int i=1; i<=2; i++) {
            a.settlementDisplay.BeginDisplay();
            if (i == 2) { a.settlementDisplay.CommitFinalRows(); a.settlementDisplay.SelectResultPage(false); }
            a.settlementDisplay.CacheFinalPacket(new byte[] {1});
            a.ResetSettlement();
            Require(!a.settlementDisplay.Pending && !a.settlementDisplay.Finalized && !a.settlementDisplay.NativePage &&
                !a.settlementDisplay.Visible && !a.settlementDisplay.HasPacket && b.settlementDisplay.Pending &&
                b.settlementDisplay.Visible && b.settlementDisplay.HasPacket, "display reset/isolation");
            a.ClearDropInfoIcon();
            a.ClearMinigameResult();
            a.CountDeathSummaryWrite();
            Require(a.scoreboardState.settlementAcknowledged.Count == 0 &&
                a.scoreboardState.settlementDrainStarted == -1f && a.scoreboardState.closingStatsRevision == 0 &&
                !a.scoreboardState.settlementDeathRecorded && a.order == (i == 1 ? "TC" : "TCTC"), "reset");
            Require(a.dropInfoState.dropInfoCurrentIcon == null && a.dropInfoState.dropInfoIconCollection == null &&
                a.dropInfoState.dropInfoIconSpriteId == -1 && !a.dropInfoState.dropInfoIconResolved &&
                a.textures == 1, "icon");
            Require(a.minigameRuntime.minigameResultTimer == 0f && a.minigameRuntime.minigameResultLabel == null &&
                UnityEngine.Object.destroyed == initial+1, "result");
            Require(a.deathSummaryState.deathSummaryWrites == i &&
                a.deathSummaryState.deathSummaryTitles == "slot=2", "summary");
        }
    }
}
'@
$code += [Environment]::NewLine + 'namespace EtgMultiplayer { internal sealed class TeamSettlementRenderer {}' + ($helpers -join [Environment]::NewLine) + '}'
Add-Type -TypeDefinition $code -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
[F6Check]::Run()
$mutant = $code.Replace('settlementDisplay.ForgetFinalPacket();',';')
if ($mutant -ceq $code) { throw 'missing F6 reset mutant site' }
Add-Type -TypeDefinition ("namespace F6MissingReset {" + [Environment]::NewLine + $mutant + [Environment]::NewLine + '}') -CompilerOptions '/langversion:5','/nowarn:0169,0414,0649'
try { [F6MissingReset.F6Check]::Run(); throw 'missed missing packet cleanup' }
catch { if ($_.Exception.GetBaseException().Message -cne 'display reset/isolation') { throw } }
"F6 C#5 projection: historical direct $before -> $after, net=$($before-$after), defaults, isolation and repeat paths passed; missing-packet-clear negative rejected."

