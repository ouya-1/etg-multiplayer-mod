param([string]$OutputDirectory = '')

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSEdition -eq 'Core') { throw 'Use Windows PowerShell 5.1 for .NET Framework contract validation.' }
$project = Split-Path -Parent $PSScriptRoot
function Resolve-EtgmSrc([string]$fileName) {
    $hits = @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Recurse -File -Force -Filter $fileName)
    if ($hits.Count -ne 1) { throw "Expected one $fileName under src, found $($hits.Count)" }
    $hits[0].FullName
}
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\ui-contracts-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under build/next-round' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

# The UI text helpers live in the Unity-free SteamLobby.cs: the offline suite must compile
# the *same source* the product ships. Strip comments before the boundary scan (this file
# names the forbidden patterns itself).
$stateMachine = Resolve-EtgmSrc 'EtgMultiplayerSteamLobby.cs'
$stateBody = [IO.File]::ReadAllText($stateMachine, (New-Object Text.UTF8Encoding($false)))
$stateBody = [Text.RegularExpressions.Regex]::Replace($stateBody, '/\*.*?\*/', ' ', 'Singleline')
$stateBody = [Text.RegularExpressions.Regex]::Replace($stateBody, '//[^\n]*', '')
$boundary = @()
foreach ($pattern in @('Steam' + 'works', 'Unity' + 'Engine', 'using ' + 'System.Net')) {
    if ($stateBody -match [Text.RegularExpressions.Regex]::Escape($pattern)) {
        $boundary += [pscustomobject]@{ file = 'EtgMultiplayerSteamLobby.cs'; pattern = $pattern }
    }
}
$boundary | Export-Csv -LiteralPath (Join-Path $out 'boundary.csv') -NoTypeInformation -Encoding UTF8

$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerTransport.cs'),
    $stateMachine,
    (Join-Path $PSScriptRoot 'UiContractTests.cs'),
    (Join-Path $PSScriptRoot 'UiContractMain.cs')
)
# Product sources the source-level guards read; keep a hashed copy in the run directory.
$guardedSources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerUiSkin.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerLobbyPanel.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerMenu.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerSteamBridge.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerNames.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerReconnect.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerHostContinuation.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerFoyerGate.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerExits.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerLifecycle.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerClipboard.cs'),
    (Resolve-EtgmSrc 'EtgMultiplayerMod.cs')
)
$inputs = @($sources) + $guardedSources + @($PSCommandPath)
$inputs | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }
foreach ($source in $guardedSources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'UiContracts.exe'
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$compiled = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:exe "-out:$dll" @compiled 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "UI contract compile failed: $out`n$compileLog" }

$runLog = & $dll $out 2>&1
$runLog | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding UTF8
$failures = 0
if ($LASTEXITCODE -ne 0) { $failures = 1 }
foreach ($line in $runLog) {
    if ($line -match '^UI_CONTRACT_FAILURES (\d+)$') { $failures = [int]$Matches[1] }
}
if ($boundary.Count -gt 0) { $failures++ }

# ---- source-level presentation guards --------------------------------------
# IMGUI 通知层只能靠源码检查：这里的规则是"玩家可见的通知不再允许 GUI.skin.box
# 白底系统样式（用户截图里的白色弹窗），一律走 UiSkin 的像素骨框/深底金边"。
function Get-CodeOnly([string]$path) {
    $body = [IO.File]::ReadAllText($path, (New-Object Text.UTF8Encoding($false)))
    $body = [Text.RegularExpressions.Regex]::Replace($body, '/\*.*?\*/', ' ', 'Singleline')
    return [Text.RegularExpressions.Regex]::Replace($body, '//[^\n]*', '')
}
$noticeFiles = @{
    steamBridge = (Resolve-EtgmSrc 'EtgMultiplayerSteamBridge.cs')
    names = (Resolve-EtgmSrc 'EtgMultiplayerNames.cs')
    reconnect = (Resolve-EtgmSrc 'EtgMultiplayerReconnect.cs')
    hostContinuation = (Resolve-EtgmSrc 'EtgMultiplayerHostContinuation.cs')
    foyerGate = (Resolve-EtgmSrc 'EtgMultiplayerFoyerGate.cs')
    exits = (Resolve-EtgmSrc 'EtgMultiplayerExits.cs')
    lifecycle = (Resolve-EtgmSrc 'EtgMultiplayerLifecycle.cs')
}
$notices = @{}
foreach ($name in $noticeFiles.Keys) { $notices[$name] = Get-CodeOnly $noticeFiles[$name] }
function Get-PresentationReasons([hashtable]$text) {
    $reasons = New-Object System.Collections.Generic.List[string]
    foreach ($name in @('steamBridge','names','reconnect','hostContinuation','foyerGate','exits','lifecycle')) {
        if ($text[$name] -match 'GUI\.skin\.box') {
            $reasons.Add('white-box-notice-still-present:' + $name)
        }
        if ($text[$name] -match 'GUI\.skin\.button') {
            $reasons.Add('white-button-notice-still-present:' + $name)
        }
    }
    return $reasons.ToArray()
}
$noticeReasons = @(Get-PresentationReasons $notices)
$noticeReasons | ForEach-Object { Write-Host "UI_PRESENTATION_GUARD $_" }
$noticeControl = 0
$mutated = @{}
foreach ($name in $notices.Keys) { $mutated[$name] = $notices[$name] }
$mutated['steamBridge'] = $notices['steamBridge'] + "`n        private void DrawLegacy() { GUI.Box(new Rect(0f, 0f, 10f, 10f), GUI.skin.box); }`n"
if (@(Get-PresentationReasons $mutated).Count -eq 0) { $noticeControl++ }

# ---- wiring guards: four-slot panel, banner dodge, clipboard, paste ---------
$uiFiles = @{
    panel = (Resolve-EtgmSrc 'EtgMultiplayerLobbyPanel.cs')
    skin = (Resolve-EtgmSrc 'EtgMultiplayerUiSkin.cs')
    menu = (Resolve-EtgmSrc 'EtgMultiplayerMenu.cs')
    bridge = (Resolve-EtgmSrc 'EtgMultiplayerSteamBridge.cs')
    names = (Resolve-EtgmSrc 'EtgMultiplayerNames.cs')
    mod = (Resolve-EtgmSrc 'EtgMultiplayerMod.cs')
    reconnect = (Resolve-EtgmSrc 'EtgMultiplayerReconnect.cs')
}
$ui = @{}
foreach ($name in $uiFiles.Keys) { $ui[$name] = Get-CodeOnly $uiFiles[$name] }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
function Get-WiringReasons([hashtable]$text) {
    $reasons = New-Object System.Collections.Generic.List[string]
    # 四格大厅（2026-09-19 三轮重做）：房间页整页 dfGUI 原生控件（指针/点击/导航走游戏
    # UI 栈）；IMGUI 浮层已删除——它画在菜单指针层之上，指针被盖住、点不到（用户实测）。
    if ($text['mod'] -match 'DrawSteamLobbyBoard') { $reasons.Add('imgui-lobby-board-still-wired-in-on-gui') }
    if ($text['panel'] -notmatch 'Foyer\.DoMainMenu') { $reasons.Add('board-shown-outside-the-main-menu') }
    if ($text['panel'] -notmatch 'EnsureSteamBoardControls') { $reasons.Add('room-page-has-no-native-lobby-board') }
    if ($text['panel'] -notmatch 'TickSteamBoardPage') { $reasons.Add('board-has-no-per-frame-refresh') }
    if ($text['panel'] -notmatch 'LayoutSteamBoard') { $reasons.Add('board-has-no-native-layout') }
    if ($text['panel'] -notmatch 'dfTextureSprite') { $reasons.Add('board-does-not-use-native-texture-sprites') }
    if ($text['panel'] -notmatch 'SteamBoardFallbackText|LobbyBoardEntry') {
        $reasons.Add('board-does-not-use-the-new-fixed-roster-layout')
    }
    if ($text['panel'] -match 'SlotsStrip|SlotsSrcW|SlotTextSourceRect') {
        $reasons.Add('rejected-four-card-artwork-is-still-wired-in')
    }
    if ($text['bridge'] -notmatch 'SteamLobbyBoardEntries') { $reasons.Add('board-is-not-fed-by-the-steam-roster') }
    if ($text['menu'] -notmatch 'networkSteamCopyButton') { $reasons.Add('board-has-no-copy-room-id-button') }
    # 复制/粘贴（2026-09-19 三轮）：dfGUI 的组合键 KeyDown 分发在本构建没有调用方，
    # 真实按键走 processKeyboard 的 OnKeyPress 控制字符（Ctrl+V='\x16'）；两条入口必须
    # 都被输入框子类接管，粘贴内容要清洗。
    if ($text['menu'] -notmatch 'protected override void OnKeyPress\(dfKeyEventArgs') {
        $reasons.Add('textbox-does-not-intercept-the-real-key-path')
    }
    if ($text['menu'] -notmatch 'protected override void OnKeyDown\(dfKeyEventArgs') {
        $reasons.Add('textbox-does-not-intercept-keys-for-paste')
    }
    if ($text['menu'] -notmatch '\\x16') { $reasons.Add('paste-control-character-not-handled') }
    if ($text['menu'] -notmatch 'ClipboardText\.Clean\(') { $reasons.Add('paste-is-not-sanitized') }
    # 复制房间号要写系统剪贴板（Win32 优先）。
    if (($text['menu'] + $text['panel']) -notmatch 'ClipboardBridge\.SetText\(') {
        $reasons.Add('menu-cannot-copy-the-lobby-id')
    }
    # Steam 页两行在两种形态下都出现：无房间=创建/加入，有房间=大厅的邀请/离开。
    if ($text['menu'] -notmatch 'IsVisible = networkSteamJoinButton\.IsVisible = steam') {
        $reasons.Add('room-page-does-not-hand-over-to-the-board')
    }
    # 状态行不再拼接一次性通知（旧版换行溢出压住成员名单）。
    if ($text['bridge'] -match '\bline\s*(?:=\s*line\s*\+|\+=)\s*"(?:\\n|\n)"\s*\+\s*(?:this\.)?(?:steamNotice\b|steamNoticeCore\.Text\b)') {
        $reasons.Add('steam-status-line-still-folds-in-the-notice')
    }
    # 通知横幅在大厅显示时必须让位（同屏压字）。
    if ($text['bridge'] -notmatch 'if \(SteamBoardActive\(\)\) return;') {
        $reasons.Add('steam-notice-overlaps-the-lobby-board')
    }
    # P2P 连接失败必须让玩家看见（2026-09-19 反馈）：失败写 steamError、
    # 加入页明说失败/超时，而不是永远"正在连接"。
    if ($text['bridge'] -notmatch 'steamError = reason;') {
        $reasons.Add('p2p-failure-never-reaches-steam-error')
    }
    if ($text['menu'] -notmatch 'STEAM P2P CONNECTION FAILED|STEAM P2P CONNECTION TIMED OUT') {
        $reasons.Add('connecting-page-hides-the-p2p-failure')
    }
    if ($text['menu'] -notmatch 'SteamJoinTimeoutSeconds') {
        $reasons.Add('connecting-page-has-no-p2p-timeout')
    }
    # 名单行必须按显示宽度截断（长名把名单行挤爆的回归门）。
    if ($text['bridge'] -notmatch 'FitDisplayWidth\(SteamRoster\.CleanName') {
        $reasons.Add('roster-lines-are-not-width-fitted')
    }
    return $reasons.ToArray()
}
$wiringReasons = @(Get-WiringReasons $ui)
$wiringControl = 0
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['panel'] = $ui['panel'] -replace 'SteamBoardFallbackText|LobbyBoardEntry', 'RosterFallback'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['menu'] = $ui['menu'] -replace 'protected override void OnKeyPress\(dfKeyEventArgs', 'void OnKeyPressFallback(dfKeyEventArgs'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['menu'] = $ui['menu'] -replace 'IsVisible = networkSteamJoinButton\.IsVisible = steam', 'IsVisible = false'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['bridge'] = $ui['bridge'] -replace 'if \(SteamBoardActive\(\)\) return;', 'if (false) return;'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['bridge'] = $ui['bridge'] -replace 'FitDisplayWidth\(SteamRoster\.CleanName', 'WidthFallback(CleanName'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['menu'] = $ui['menu'] -replace 'ClipboardText\.Clean\(', 'PasteFallback('
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }
foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
$mutated['bridge'] = $ui['bridge'] -replace 'steamError = reason;', 'steamError = null;'
if (@(Get-WiringReasons $mutated).Count -eq 0) { $wiringControl++ }

foreach ($expr in 'steamNotice','steamNoticeCore.Text') {
    foreach ($name in $ui.Keys) { $mutated[$name] = $ui[$name] }
    $mutated['bridge'] = $ui['bridge'] + 'line = line + "\n" + ' + $expr + ';'
    if ('steam-status-line-still-folds-in-the-notice' -notin @(Get-WiringReasons $mutated)) { $wiringControl++ }
}
$controlMissed = $noticeControl + $wiringControl
$noticeReasons | ForEach-Object { [pscustomobject]@{ reason = $_ } } |
    Export-Csv -LiteralPath (Join-Path $out 'presentation-reasons.csv') -NoTypeInformation -Encoding UTF8
$wiringReasons | ForEach-Object { [pscustomobject]@{ reason = $_ } } |
    Export-Csv -LiteralPath (Join-Path $out 'wiring-reasons.csv') -NoTypeInformation -Encoding UTF8
if ($noticeReasons.Count -gt 0) { $failures++ }
if ($wiringReasons.Count -gt 0) { $failures++ }
if ($controlMissed -gt 0) { $failures++ }

[pscustomobject]@{schema=1; batch='UI-2026-09-19'; infraResult=$(if ($failures) {'FAIL'} else {'PASS'})
    contractFailures=$failures; boundaryLeaks=$boundary.Count
    presentationReasons=$noticeReasons.Count; wiringReasons=$wiringReasons.Count; controlMissed=$controlMissed} |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding UTF8

Write-Host "UI_RESULT infra=$(if ($failures) {'FAIL'} else {'PASS'}) failures=$failures run=$out"
if ($failures) { exit 1 }
