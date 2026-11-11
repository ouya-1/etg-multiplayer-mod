param([string]$Root = (Split-Path -Parent $PSScriptRoot), [string]$Out = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = (Resolve-Path -LiteralPath $Root).Path
$out = if ($Out) { [IO.Path]::GetFullPath($Out) } else { Join-Path $root ('build/version-badge-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$null = Get-Item -LiteralPath (Split-Path -Parent $out)
if (Test-Path -LiteralPath $out) { throw 'Output must be fresh' }
for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
    if ((Test-Path -LiteralPath $ancestor) -and
        ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Output ancestor is a reparse point'
    }
}
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
$generated = @('version-badge.exe', 'EtgMultiplayerVersionBadge.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerProtocol.cs', 'EtgMultiplayerHudCorner.cs', 'VersionBadgeTests.cs', 'test_version_badge.ps1')
try {
foreach ($path in @('src/EtgMultiplayerVersionBadge.cs', 'src/EtgMultiplayerMod.cs', 'src/EtgMultiplayerProtocol.cs',
    'src/EtgMultiplayerHudCorner.cs', 'tests/VersionBadgeTests.cs', 'tests/test_version_badge.ps1')) {
    $name = Split-Path -Leaf $path
    Copy-Item -LiteralPath (Join-Path $root $path) -Destination (Join-Path $out $name)
}
$candidateCommit = (& git -C $root rev-parse HEAD).Trim()
$exe = Join-Path $out 'version-badge.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -noconfig -nologo -langversion:5 -codepage:65001 -utf8output `
    -r:System.dll -r:System.Core.dll -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$exe" `
    (Join-Path $out 'EtgMultiplayerVersionBadge.cs') (Join-Path $out 'EtgMultiplayerHudCorner.cs') `
    (Join-Path $out 'VersionBadgeTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Version badge test compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'result.log')
if ($LASTEXITCODE -ne 0) { throw 'Version badge tests failed' }

# Wiring and version-rule checks run against the real product sources.
$mod = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerMod.cs'))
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
if (-not $body.StartsWith('DrawSystemClock();')) { throw 'OnGUI no longer starts with the system clock' }
if (-not $body.EndsWith('DrawVersionBadge();')) { throw 'Version badge is not the last draw in OnGUI' }
if (([regex]::Matches($body, 'DrawVersionBadge\(\);')).Count -ne 1) { throw 'Version badge drawn more than once' }
if (-not $mod.Contains('BeginVersionBadgeIdentity(typeof(EtgMultiplayerPlugin).Assembly.Location);')) {
    throw 'Plugin DLL identity not started in Awake'
}
# 2026-10-28 实机截图后加的一条：前厅集结面板/联机面板/结算页显示时，角标要落到左下角，
# 否则压住页面的「返回」按钮；判断必须只看已有界面页，不许在绘制路径上建控件或改版式。
# #365（2026-10-29 实机 960x540）：联机大厅里改落到大厅版式每帧写入的底栏空位。
$badge = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerVersionBadge.cs'))
if (-not $badge.Contains('private int VersionBadgePlacement()') -or
    -not $badge.Contains('networkMenu != null && networkMenu.IsVisible') -or
    -not $badge.Contains('foyerLobbyPanel != null && foyerLobbyPanel.IsVisible')) {
    throw 'Version badge corner-clearance placement missing'
}
$lobbyLayout = [IO.File]::ReadAllText((Join-Path $root 'src\EtgMultiplayerLobbyPresentation.cs'))
if (-not $lobbyLayout.Contains('lobbyBadgeSlot = LobbyBadgeSlot(w, h, screenScale);')) {
    throw 'Lobby layout no longer publishes the version badge slot'
}
# #365（2026-10-29 实机 960x540）：联机面板是 GUI.Window，总画在角标之上；高度上限必须按角标上沿算。
if (-not $mod.Contains('Mathf.Min(520f, PanelMaxHeightAboveBadge(Screen.height))')) {
    throw 'F9 panel height is not bounded by the version badge'
}
foreach ($pair in @(@('EtgMultiplayerMenu.cs', 'networkMenu'), @('EtgMultiplayerFoyerLobby.cs', 'foyerLobbyPanel'))) {
    $declared = [IO.File]::ReadAllText((Join-Path $root ('src\' + $pair[0])))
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
[ordered]@{ passed = $true; candidateCommit = $candidateCommit; nativeUnityExecution = $false; wiringChecks = 5; versionRule = ('0.' + $revision.Groups[1].Value + '.' + $version.Groups[2].Value) } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Output "VERSION-BADGE PASS $out (offline; visual validation pending)"
} finally {
    for ($ancestor = $out; $ancestor; $ancestor = Split-Path -Parent $ancestor) {
        if ((Get-Item -LiteralPath $ancestor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Output ancestor changed to a reparse point'
        }
    }
    if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'Output owner changed' }
    foreach ($name in $generated) {
        $path = Join-Path $out $name
        if ((Test-Path -LiteralPath $path) -and
            (((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) -or
             (Get-Acl -LiteralPath $path).Owner -ne $owner)) { throw 'Generated input owner/path changed' }
    }
    $consumers = @(Get-CimInstance Win32_Process -ErrorAction Stop | Where-Object {
        $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0))
    })
    if ($consumers.Count) { throw 'Output has a live consumer' }
    foreach ($name in $generated) {
        $path = Join-Path $out $name
        if (Test-Path -LiteralPath $path) { Remove-Item -LiteralPath $path -Force -Confirm:$false }
    }
}
