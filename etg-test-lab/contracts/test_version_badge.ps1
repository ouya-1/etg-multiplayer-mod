param([string]$Root = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)), [string]$Out = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if (-not [IO.Path]::IsPathFullyQualified($Root)) { throw 'ROOT_MUST_BE_ABSOLUTE' }
$root = (Resolve-Path -LiteralPath $Root).Path
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
# Isolated workers can redirect the same guarded, unique output to their process TEMP.
$outputParent = if ($env:ETGM_TEST_TEMP_OUTPUT -ceq '1') {
    [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
} else { Join-Path $root 'build' }
$out = if ($Out) {
    if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'OUT_MUST_BE_ABSOLUTE' }
    [IO.Path]::GetFullPath($Out).TrimEnd('\', '/')
} else { Join-Path $outputParent ('version-badge-' + [Guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($out) -ine $outputParent) { throw 'OUT_MUST_BE_A_UNIQUE_OUTPUT_SUBDIRECTORY' }
if (Test-Path -LiteralPath $out) { throw 'OUT_ALREADY_EXISTS' }
$owner = $null
function Assert-OutputOwnership {
    for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ($null -ne $owner -or (Test-Path -LiteralPath $ancestor)) {
            if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output ancestor is a reparse point: $ancestor"
            }
        }
    }
    if ($null -ne $owner -and (Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed.' }
}
Assert-OutputOwnership
$null = New-Item -ItemType Directory -Path $outputParent -Force
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = [Collections.Generic.List[string]]::new()
$retired = [Collections.Generic.List[string]]::new()
$copyInputs = @(
    Resolve-EtgmSrc 'EtgMultiplayerVersionBadge.cs'
    Resolve-EtgmSrc 'EtgMultiplayerMod.cs'
    Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs'
    Resolve-EtgmSrc 'EtgMultiplayerHudCorner.cs'
    Resolve-EtgmSrc 'EtgMultiplayerHudCornerAvoidance.cs'
    Resolve-EtgmSrc 'EtgMultiplayerLobbyMetrics.cs'
    Join-Path $root 'etg-test-lab/contracts/VersionBadgeTests.cs'
    Join-Path $root 'etg-test-lab/contracts/test_version_badge.ps1'
)
$inputPaths = $copyInputs + @(
    Resolve-EtgmSrc 'EtgMultiplayerLobbyPresentation.cs'
    Resolve-EtgmSrc 'EtgMultiplayerLifecycle.cs'
    Resolve-EtgmSrc 'EtgMultiplayerMenu.cs'
    Resolve-EtgmSrc 'EtgMultiplayerFoyerLobby.cs'
)
$result = [ordered]@{
    passed = $false; status = 'blocked'; error = $null; candidateCommit = $null
    sourceRoot = $root; output = $out; inputPaths = $inputPaths
    compileExitCode = $null; testExitCode = $null; wiringChecks = 0; versionRule = $null
    nativeUnityExecution = $false; suiteStatus = $null; retiredGeneratedFiles = $retired
    cleanup = [ordered]@{ status = 'pending'; error = $null }
}
try {
$result.candidateCommit = (& git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Candidate commit unavailable' }
foreach ($path in $copyInputs) {
    $name = Split-Path -Leaf $path
    $copy = Join-Path $out $name
    $generated.Add($copy)
    Copy-Item -LiteralPath $path -Destination $copy
}
$exe = Join-Path $out 'version-badge.exe'
$generated.Add($exe)
$result.status = 'failed'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -noconfig -nologo -langversion:5 -codepage:65001 -utf8output `
    -r:System.dll -r:System.Core.dll -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerVersionBadge.cs') (Join-Path $out 'EtgMultiplayerHudCorner.cs') `
    (Join-Path $out 'EtgMultiplayerHudCornerAvoidance.cs') (Join-Path $out 'EtgMultiplayerLobbyMetrics.cs') (Join-Path $out 'VersionBadgeTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log')
$result.compileExitCode = $LASTEXITCODE
if ($result.compileExitCode -ne 0) { throw 'Version badge test compile failed' }
& $exe 2>&1 | Tee-Object -FilePath (Join-Path $out 'result.log')
$result.testExitCode = $LASTEXITCODE
if ($result.testExitCode -ne 0) { throw 'Version badge tests failed' }

# Wiring and version-rule checks run against the real product sources.
$mod = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerMod.cs'))
# The actual Update prelude publishes the measurement exactly once, at the original frame position.
if (([regex]::Matches($mod, 'TickHudCorner\(\);')).Count -ne 1 -or
    $mod -notmatch '(?s)TickCrestConversation\(\);\s*(?://[^\n]*\n\s*)?versionBadgeTailState\.TickHudCorner\(\);\s*TickNpcResponses\(false\);') {
    throw 'HUD corner is not sampled once at its original frame position'
}
$protocol = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerProtocol.cs'))
# The badge must be the LAST draw of OnGUI: IMGUI stacks draws in call order inside one OnGUI, so a
# full-screen surface drawn later (the settlement page) would cover it.
$start = $mod.IndexOf('private void OnGUI()')
if ($start -lt 0) { throw 'OnGUI not found' }
$open = $mod.IndexOf('{', $start)
$depth = 0; $close = -1
for ($i = $open; $i -lt $mod.Length; $i++) {
    if ($mod[$i] -eq '{') { $depth++ }
    elseif ($mod[$i] -eq '}') { $depth--; if ($depth -eq 0) { $close = $i; break } }
}
if ($close -lt 0) { throw 'OnGUI body not closed' }
$body = $mod.Substring($open + 1, $close - $open - 1).Trim()
# Execute the actual OnGUI body against a draw recorder. Bookkeeping/comments before
# the clock or after the badge are harmless; an overlay drawn over the badge isn't.
$drawMethods = @([regex]::Matches($body,'(?<![\w.])(Draw\w+)\s*\(\s*\)\s*;') |
    ForEach-Object { $_.Groups[1].Value } | Sort-Object -Unique | ForEach-Object {
        'void '+$_+'(){ Record("'+$_+'"); }' })
$recorder = @'
using System;
using System.Collections.Generic;
using System.Diagnostics;
public sealed class BadgeFrameProbe {
    static class GameManager { public static bool HasInstance; }
    readonly List<string> draws = new List<string>();
    bool profileEnabled = true;
    readonly Stopwatch profileClock = Stopwatch.StartNew();
    long guiFrameTicks, guiFrameGrowth;
    static long AllocNow() { return 0L; }
    void Record(string name) { draws.Add(name); }
    class Port {
        public void DrawVersionBadge(BadgeFrameProbe h) { h.Record("badge"); }
        public bool Draw(BadgeFrameProbe h) { h.Record("overlay"); return h.reconnect; }
        public void ClearPanel() {}
    }
    readonly Port versionBadgeTailState=new Port(),teamVitalsLayout=new Port(),coopCommsHud=new Port(),coopChatHud=new Port(),reconnectWait=new Port();
    enum SeqPastOverlayPhase { Hidden, Opaque }
    SeqPastOverlayPhase seqPastOverlayPhase;
    bool settlementVisible, blocking, panelOpen, reconnect;
    Action<int> panelWindow;
    string panelTitle, panelPrefix, panelTag;
    bool IsBlockingOverlayUiOpen() { return blocking; }
    class GUISkin {} struct Rect { public Rect(float x,float y,float w,float h) {} }
    class UiTheme { public static GUISkin PanelSkin() { return null; } }
    class GUI { public static GUISkin skin;
        public static void Window(int id,Rect r,Action<int> panel,string title) {panel(id);} }
    const int WindowId=1, ScreenshotPanelMaxWidth=418;
    const string PluginVersion="probe", tag="";
    class Screen { public const int width=960,height=540; }
    class VersionBadge { public static float PanelMaxHeightAboveBadge(int h) { return h; } }
    class Mathf { public static float Min(float a,float b){return Math.Min(a,b);} }
    string MenuText(string a,string b){return a;} void DrawPanel(int id){Record("window");}
    public static void Verify() {
        var preloader=new BadgeFrameProbe();
        preloader.Frame();
        if(preloader.draws.Count!=0) throw new Exception("HUD invoked before game initialization");
        GameManager.HasInstance=true;
        for(int mask=0;mask<64;mask++) {
            var h=new BadgeFrameProbe(); h.settlementVisible=(mask&1)!=0; h.blocking=(mask&2)!=0;
            h.profileEnabled=(mask&32)!=0;
            h.panelOpen=(mask&4)!=0; h.reconnect=(mask&8)!=0;
            h.seqPastOverlayPhase=(mask&16)!=0 ? SeqPastOverlayPhase.Opaque : SeqPastOverlayPhase.Hidden;
            h.Frame();
            if(h.draws.FindAll(x=>x=="DrawSystemClock").Count!=1 ||
               h.draws.FindAll(x=>x=="badge").Count!=1 || h.draws[h.draws.Count-1]!="badge")
                throw new Exception("Frame mask "+mask+" draw order: "+string.Join(",",h.draws.ToArray()));
        }
    }
'@
Add-Type -TypeDefinition ($recorder + [Environment]::NewLine + ($drawMethods -join [Environment]::NewLine) +
    ' void Frame() {' + $body + '} }') -CompilerOptions '/langversion:5'
[BadgeFrameProbe]::Verify()
if (-not $mod.Contains('VersionBadge.BeginVersionBadgeIdentity(typeof(EtgMultiplayerPlugin).Assembly.Location);')) {
    throw 'Plugin DLL identity not started in Awake'
}
# 2026-10-28 实机截图后加的一条：前厅集结面板/联机面板/结算页显示时，角标要落到左下角，
# 否则压住页面的「返回」按钮；判断必须只看已有界面页，不许在绘制路径上建控件或改版式。
# #365（2026-10-29 实机 960x540）：联机大厅里改落到大厅版式每帧写入的底栏空位。
$badge = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerVersionBadge.cs'))
if (-not $badge.Contains('internal int VersionBadgePlacement(IView view)') -or
    -not $badge.Contains('if (view.NetworkMenuVisible)') -or -not $badge.Contains('return view.CoveringPanelVisible') -or
    -not $mod.Contains('networkMenu != null && networkMenu.IsVisible') -or
    -not $mod.Contains('foyerLobbyPanel != null && foyerLobbyPanel.IsVisible')) {
    throw 'Version badge corner-clearance placement missing'
}
$lobbyLayout = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerLobbyPresentation.cs'))
$lobbyHost = [IO.File]::ReadAllText((Resolve-EtgmSrc 'EtgMultiplayerLifecycle.cs'))
if (-not $lobbyLayout.Contains('host.SetBadgeSlot(LobbyMetrics.LobbyBadgeSlot(w, h, screenScale));') -or
    -not $lobbyHost.Contains('internal void SetBadgeSlot(UnityEngine.Rect slot) { owner.versionBadgeTailState.LobbySlot = slot; }')) {
    throw 'Lobby layout no longer publishes the version badge slot'
}
# #365（2026-10-29 实机 960x540）：联机面板是 GUI.Window，总画在角标之上；高度上限必须按角标上沿算。
if (-not $mod.Contains('Mathf.Min(520f, VersionBadge.PanelMaxHeightAboveBadge(Screen.height))')) {
    throw 'F9 panel height is not bounded by the version badge'
}
foreach ($pair in @(@('EtgMultiplayerMenu.cs', 'networkMenu'), @('EtgMultiplayerFoyerLobby.cs', 'foyerLobbyPanel'))) {
    $declared = [IO.File]::ReadAllText((Resolve-EtgmSrc $pair[0]))
    if (-not [regex]::IsMatch($declared, '(?m)^\s+private [\w<>]+ ' + $pair[1] + ';')) {
        throw ('Version badge clearance reads a field that does not exist: ' + $pair[0] + ' ' + $pair[1])
    }
}
$version = [regex]::Match($mod, 'public const string PluginVersion = "0\.(\d+)\.(\d+)";')
$revision = [regex]::Match($protocol, 'public const int CompatibilityRevision = (\d+);')
if (-not $version.Success -or -not $revision.Success) { throw 'PluginVersion or WireProtocol.CompatibilityRevision not found' }
if ($version.Groups[1].Value -ne $revision.Groups[1].Value) {
    throw ('PluginVersion compatibility generation ' + $version.Groups[1].Value + ' != WireProtocol.CompatibilityRevision ' +
        $revision.Groups[1].Value + ' (rule 0.<CompatibilityGen>.<DeploySeq>; reset DeploySeq to 0 when compatibility moves)')
}
# Lightweight result and raw logs remain; only this run's copied sources and exe are regenerable.
$result.wiringChecks = 7
$result.versionRule = ('0.' + $revision.Groups[1].Value + '.' + $version.Groups[2].Value)
$result.status = 'passed'
} catch {
    $result.error = $_.Exception.Message
    if ($null -eq $result.compileExitCode) { $result.status = 'blocked' }
} finally {
    $result.suiteStatus = $result.status
    $outputOwned = $false
    try {
        Assert-OutputOwnership
        $outputOwned = $true
        $temporary = [Collections.Generic.List[string]]::new()
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName($path) -ine $out) { throw "Generated file is outside output: $path" }
            if (Test-Path -LiteralPath $path) {
                $item = Get-Item -LiteralPath $path -Force
                if (($item.Attributes -band ([IO.FileAttributes]::Directory -bor [IO.FileAttributes]::ReparsePoint)) -or
                    (Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "Generated file owner/path changed: $path" }
                $temporary.Add($path)
            }
        }
        $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
            $_.ProcessId -ne $PID -and
            (($_.ExecutablePath -and $_.ExecutablePath.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0) -or
             ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($consumers.Count) { throw 'An output consumer is still active.' }
        foreach ($path in $temporary) {
            Remove-Item -LiteralPath $path -Force -Confirm:$false
            $retired.Add([IO.Path]::GetFileName($path))
        }
        $result.cleanup.status = 'completed'
    } catch {
        $result.cleanup.status = 'blocked'
        $result.cleanup.error = $_.Exception.Message
        if ($result.status -eq 'passed') { $result.status = 'blocked' }
    }
    $result.passed = $result.status -eq 'passed'
    $resultJson = $result | ConvertTo-Json -Depth 6
    if ($outputOwned) {
        [IO.File]::WriteAllText((Join-Path $out 'result.json'), $resultJson, [Text.UTF8Encoding]::new($false))
    } else { Write-Output $resultJson }
}
Write-Output "VERSION-BADGE $($result.status) $out (offline; visual validation pending)"
if ($result.status -ne 'passed') { exit 1 }
exit 0
