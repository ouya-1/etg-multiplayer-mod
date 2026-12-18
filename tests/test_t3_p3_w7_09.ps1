#requires -Version 7
# Project live source backwards only across this explicit ownership boundary.
# Historical tests retain every older differential/negative control; M6 compiles and
# runs the actual class and plugin adapter, not this comparison projection.
param([switch]$ProjectionOnly)
function Undo-W709([string]$s,[string]$post,[string]$prior,[int]$count) {
    $n=[regex]::Matches($s,[regex]::Escape($post)).Count
    if ($n -ne $count) {throw "W7-09 expected $count occurrences, found ${n}: $post"}
    $s.Replace($post,$prior)
}
function Get-W709Adapter {
@'
        private readonly PlayerOutlines playerOutlines = new PlayerOutlines();

        private bool HighlightTeammates
        {
            get { return cfgHighlightTeammates == null || cfgHighlightTeammates.Value; }
        }
        bool PlayerOutlines.IView.HighlightTeammates { get { return HighlightTeammates; } }
        void PlayerOutlines.IView.MarkCold() { playerOutlineColdFrameMarker.Mark(); }
        void PlayerOutlines.IView.LogOutlineError(string message) { LogBoth(message); }

        private void TickLocalOutline()
        {
            bool client = IsClient;
            PlayerController player = cfgHighlightSelf != null && cfgHighlightSelf.Value
                && (client ? mySlot > 0 && link == LinkState.Connected : hosting)
                && GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;
            playerOutlines.TickLocalOutline(this, player, client ? mySlot : 0, RemoteOverrideColorId);
        }
        private void RestoreLocalOutline() { playerOutlines.RestoreLocalOutline(RemoteOverrideColorId); }
        private void EnsureRemoteOutline(int slot, tk2dBaseSprite body, byte character)
        {
            playerOutlines.EnsureRemoteOutline(this, slot, body, character);
        }
        private void ReleaseRemoteOutline(int slot, string reason, bool count) { playerOutlines.ReleaseRemoteOutline(slot, reason, count); }
        private void SetRemoteOutlineVisible(int slot, bool value) { playerOutlines.SetRemoteOutlineVisible(slot, value); }
        private void RecordOutlineCpu(float ms, bool warm) { playerOutlines.RecordOutlineCpu(ms, warm); }

        // FourPlayerScenario and PerfOutlineProbe use these names on the plugin instance.
        private long outlineCreated { get { return playerOutlines.Created; } }
        private int outlineSpritesLive { get { return playerOutlines.Live; } }
        private float[] outlineCpuMs { get { return playerOutlines.Samples; } }
        private int outlineCpuCount { get { return playerOutlines.SampleCount; } }
        private int outlineCpuCursor { get { return playerOutlines.Cursor; } }
        private long outlineFrames { get { return playerOutlines.Frames; } }
        private long outlineColdFrames { get { return playerOutlines.ColdFrames; } }
        private string DescribeOutlines() { return playerOutlines.DescribeOutlines(); }
'@
}
function Get-W709PriorPresentation([string]$source) {
    # No projection is needed here now that the outline adapter belongs to the marker UI.
    $source.Replace([string][char]13,'')
}
function Get-W709PriorHost([string]$source) {
    $s=$source.Replace([string][char]13,'')
    $s=Undo-W709 $s ((Get-W709Adapter).Replace([string][char]13,'')+"`n`n") '' 1
    Undo-W709 $s 'public partial class EtgMultiplayerPlugin : PlayerOutlines.IView' 'public partial class EtgMultiplayerPlugin' 1
}
function Get-W709PriorOutlines([string]$source) {
    $s=$source.Replace([string][char]13,'')
    $s = Undo-W709 $s 'internal string DescribeOutlines' 'private string DescribeOutlines' 1
    $s = Undo-W709 $s 'internal void ReleaseRemoteOutline' 'private void ReleaseRemoteOutline' 1
    $s = Undo-W709 $s 'internal void SetRemoteOutlineVisible' 'private void SetRemoteOutlineVisible' 1
    $s = Undo-W709 $s 'view.LogOutlineError("outline for slot "' 'LogBoth("outline for slot "' 1
    $s = Undo-W709 $s 'if (body == null || !view.HighlightTeammates)' 'if (body == null || !HighlightTeammates)' 1
    $s = Undo-W709 $s 'internal void EnsureRemoteOutline(IView view, int slot' 'private void EnsureRemoteOutline(int slot' 1
    $s = Undo-W709 $s '        private void EnsureRemoteOutline(int slot' '        private bool HighlightTeammates
        {
            get { return cfgHighlightTeammates == null || cfgHighlightTeammates.Value; }
        }

        private void EnsureRemoteOutline(int slot' 1
    $s = Undo-W709 $s 'internal void RestoreLocalOutline(int colorId)' 'private void RestoreLocalOutline()' 1
    $s = Undo-W709 $s 'view.MarkCold();' 'playerOutlineColdFrameMarker.Mark();' 2
    $s = Undo-W709 $s '            if (outlinesDisplayState.localOutline.sprite != null &&' '            int slot = client ? mySlot : 0;
            if (outlinesDisplayState.localOutline.sprite != null &&' 1
    $s = Undo-W709 $s '                RestoreLocalOutline(colorId);' '                RestoreLocalOutline();' 1
    $s = Undo-W709 $s '        internal void TickLocalOutline(IView view, PlayerController player, int slot, int colorId)
        {' '        private void TickLocalOutline()
        {
            bool client = IsClient;
            PlayerController player = cfgHighlightSelf != null && cfgHighlightSelf.Value
                && (client ? mySlot > 0 && link == LinkState.Connected : hosting)
                && GameManager.HasInstance ? GameManager.Instance.PrimaryPlayer : null;' 1
    $s = Undo-W709 $s 'internal void RecordOutlineCpu(' 'private void RecordOutlineCpu(' 1
    $s = Undo-W709 $s 'Color baseColor = EtgMultiplayerPlugin.SlotColor(slot);' 'Color baseColor = SlotColor(slot);' 1
    $s = Undo-W709 $s 'new OutlineBinding[EtgMultiplayerPlugin.MaxPeers + 1]' 'new OutlineBinding[MaxPeers + 1]' 1
    $s = Undo-W709 $s '        internal interface IView
        {
            bool HighlightTeammates { get; }
            void MarkCold();
            void LogOutlineError(string message);
        }

        internal long Created { get { return outlineCreated; } }
        internal int Live { get { return outlineSpritesLive; } }
        internal float[] Samples { get { return outlineCpuMs; } }
        internal int SampleCount { get { return outlinesDisplayState.outlineCpuCount; } }
        internal int Cursor { get { return outlinesDisplayState.outlineCpuCursor; } }
        internal long Frames { get { return outlinesDisplayState.outlineFrames; } }
        internal long ColdFrames { get { return outlinesDisplayState.outlineColdFrames; } }

        // A missing/unsupported' '        // A missing/unsupported' 1
    $s = Undo-W709 $s '    internal sealed class PlayerOutlines' '    public partial class EtgMultiplayerPlugin' 1
    $s = Undo-W709 $s 'colorId' 'RemoteOverrideColorId' 6
    $s
}
if($ProjectionOnly){return}
$root=Split-Path $PSScriptRoot
foreach ($item in @(
    @('src/Gameplay/ItemsAndOther/UI/EtgMultiplayerOutlines.cs','Get-W709PriorOutlines'),
    @('src/Gameplay/ItemsAndOther/UI/EtgMultiplayerNames.cs','Get-W709PriorHost'),
    @('src/Presentation/EtgMultiplayerPlayerPresentation.cs','Get-W709PriorPresentation'))) {
    $actual=[IO.File]::ReadAllText((Join-Path $root $item[0]))
    $prior=& $item[1] $actual
    $pin=git --no-optional-locks -C $root show ("6ff46b50:"+$item[0])
    if ($LASTEXITCODE -or $prior.TrimEnd([char]10) -cne ($pin -join [char]10)) {throw "W7-09 non-adapter change in $($item[0])"}
}
'W7-09 source checks PASS: standalone, adapter host and original presentation match their pinned source after reversing only the exact wiring.'
# M6 exercises native-outline stand-ins, disconnection/flash/swap/teardown
# and 20,000 actual warm calls. Run it fresh, with /langversion:5.
& (Join-Path $PSScriptRoot 'test_m6_perf_outline.ps1')
'PASS W7-09: actual standalone and plugin outline adapter compiled and exercised.'
