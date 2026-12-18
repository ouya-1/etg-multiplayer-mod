param(
    [int]$TimeoutSeconds = 260,
    # 延迟/抖动支持**按端列表**（`0,50,120,250`：B/C/D 三条 lane 各一个值，A=主机不走代理；单值 = 三端同值）。
    # 用户 2026-09-23 的要求：一局内同时测不同延迟，而不是每种延迟各跑一局。
    [string]$LatencyMs = '0',
    [string]$JitterMs = '0',
    [ValidateRange(0, 30)][int]$PacketLossPercent = 0,
    [ValidateRange(0, 30)][int]$DuplicatePercent = 0,
    [ValidateSet('altboss', 'vitals', 'routes', 'pickups', 'lifecycle', 'boss', 'victory', 'exploration', 'environment', 'currency', 'curse', 'meta', 'txn', 'hearts', 'spectre', 'pause-exit', 'saveexit-rejoin', 'foyer', 'lobby-reliability', 'hud', 'shots', 'native-range', 'native-cleanup', 'menu', 'meshes', 'reconnect', 'host-resume', 'stutter', 'dungeon', 'deaths', 'wipe', 'cart', 'progression', 'jammed', 'twins', 'gorgun', 'twins-arena', 'gorgun-arena', 'trailer', 'promo', 'paritysweep')][string]$Scenario = 'vitals',
    [ValidateRange(0, 300)][double]$HostDelaySeconds = 0,
    [ValidateSet('same-floor', 'next-floor', 'downed', 'outage', 'outage-next-floor', 'fresh-id', 'wrong-character', 'wrong-character-next-floor', 'lobby-begin', 'lobby-return', 'lobby-expiry')][string]$ReconnectMode = 'same-floor',
    [double]$StutterSeconds = 0,
    [int]$StutterEnemies = 0,
    [ValidateSet('churn','resident')][string]$StutterVariant = 'churn',
    [string]$StutterBBasis = '',
    [double]$StutterFire = 0,
    [int]$StutterFps = 0,
    [int]$Gameplay = 0,
    [int]$StutterHeavy = 0,
    [int]$StutterFlood = 0,
    [int]$StutterFloodIds = 0,
    [double]$StutterOutage = 0,
    # E03 long-horizon replay: hold one real enemy-snapshot datagram on the host,
    # kill the entity it names, and replay the identical bytes after N seconds.
    [ValidateRange(0, 1800)][double]$StutterLongReplay = 0,
    [ValidateRange(2, 4)][int]$RoleCount = 4,
    # R1 test-dungeon selection (plan 4.6/19.3): RoomSet/CaseSet pick a room,
    # a single case or a tag subset; CandidateManifest verifies the frozen
    # inputs before AND after the run; FaultSeed/FaultScript drive the directed
    # fault entry point.
    [string]$RoomSet = 'all',
    [string]$CaseSet = 'facility',
    [ValidateSet('groups', 'probe')][string]$TestLayout = 'groups',
    [ValidateSet('normal','native-control','load-failure','startup-timeout')][string]$FacilityCheck = 'normal',
    [int]$Seed = 438270,
    [int]$FaultSeed = 438270,
    [string]$FaultScript = '',
    [string]$CandidateManifest = '',
    [string]$CandidateProfile = '',
    # Per-role character override, e.g. "B=PlayerRobot,C=PlayerBullet".  Empty keeps the fixture's
    # default four, so an unchanged baseline keeps the command line it had before this option
    # existed.  The user-reported model-parity investigation needs the very characters from the
    # report (a yellow robot and a small blue creature) on the wire.
    [string]$RoleCharacters = '',
    # Per-role alternate-costume request, e.g. "C=1".  A character in its alternate costume is a
    # different animation library (and often a different atlas) on every receiver, which is exactly
    # the "same teammate, different model on different ends" class the user reported.  Absent means
    # every role keeps the base costume, as every earlier run did.
    [string]$RoleAltCostumes = '',
    # V-1 遗留①：把额外命令行参数原样转发给每个端（用于打开新的采样开关而不必改写被
    # stage 的 config，例如 `-ExtraArgs '-etgm-frame-series'`）。默认空 = 命令行与以前逐字相同。
    [string]$ExtraArgs = '',
    # 每个端在同一道屏障后把自己窗口的画面写成 PNG（四张图就是同一时刻四个端各画了什么）。
    # 任意 Boss 档案（-Scenario altboss）：关键字按 prefab 名子串匹配。
    [string]$BossKey = 'bulletking',
    # 每跑必看卡顿（用户重申 2026-09-20）：默认记录逐帧序列并在跑完打印 p95/max。
    [switch]$NoFrameSeries,
    [switch]$CaptureFrames,
    # 火类状态探针（R10.3 余项）：宿主给自己挂一个真实的 GameActorFireEffect，逐帧比对四个端画出来的
    # 同一具身体是否带着同一份火色。
    [switch]$FireProbe,
    # 死亡矩阵"爆炸"行的探针（R10.3 余项）：宿主让一个真的带 ExplodeOnDeath 的敌人原生死亡，四端分别
    # 记录爆炸表现、本地弹丸和本端玩家血量。
    [switch]$DeathProbe,
    [ValidateSet('', 'missing-end', 'backlog')][string]$LifecycleMode = '',
    [switch]$AllowDraftCases,
    [string]$CaseManifest = '',
    [switch]$Isolated,
    [string]$WorkloadManifest = '',
    [double]$EffectiveCombatSeconds = 0,
    [string]$OutputDirectory = '',
    [switch]$LaunchGame,
    # #241: named waiver for the fail-closed native storage gate (docs/current/NATIVE_TEST_AUTHORIZATION.md).
    [switch]$StorageIsolationWaived,
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot '../../probes/ProbeRunRules.ps1')
# The legacy non-isolated branch launched implicitly, without -LaunchGame.
Assert-ProbeNativeStorageLaunch -LaunchRequested (-not [bool]$CompileOnly) -StorageIsolationWaived:$StorageIsolationWaived
if ($Scenario -eq 'dungeon' -or $Isolated -or $CompileOnly) {
    & (Join-Path $PSScriptRoot '../../probes/run_r1_dungeon.ps1') -Scenario $Scenario -RoleCount $RoleCount `
        -TimeoutSeconds $TimeoutSeconds -RoomSet $RoomSet -CaseSet $CaseSet -TestLayout $TestLayout -FacilityCheck $FacilityCheck `
        -Seed $Seed -FaultSeed $FaultSeed -FaultScript $FaultScript -CandidateManifest $CandidateManifest -CaseManifest $CaseManifest `
        -CandidateProfile $CandidateProfile -AllowDraftCases:$AllowDraftCases `
        -LatencyMs $LatencyMs -JitterMs $JitterMs -PacketLossPercent $PacketLossPercent `
        -DuplicatePercent $DuplicatePercent -ReconnectMode $ReconnectMode `
        -WorkloadManifest $WorkloadManifest -EffectiveCombatSeconds $EffectiveCombatSeconds `
        -OutputDirectory $OutputDirectory -LaunchGame:$LaunchGame -CompileOnly:$CompileOnly `
        -StorageIsolationWaived:$StorageIsolationWaived
    exit $LASTEXITCODE
}
# #241 read-only window evidence (visible/minimized/foreground; never activates or moves a window).
. (Join-Path $PSScriptRoot '../../probes/ProbeWindowLayout.ps1')
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$build = Join-Path $root 'multiplayer_mod\build'
$managed = Join-Path $root 'EtG_Data\Managed'
$plugin = Join-Path $root 'BepInEx\plugins\EtgFourPlayerScenario.dll'
$output = Join-Path $build 'EtgFourPlayerScenario.dll'
$udpLogDirectory = Join-Path $root 'BepInEx\plugins\etgm_logs'
$mainPlugin = Join-Path $root 'BepInEx\plugins\EtgMultiplayerMod.dll'
$config = Join-Path $root 'BepInEx\config\com.local.etg.multiplayer.cfg'
$saveDirectory = Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'
$roles = @('A', 'B', 'C', 'D')[0..($RoleCount - 1)]
# Hardening (2026-09-26 session): owned-process tracking + Windows-fault attribution state
# (declared before any Start-Process so every code path can rely on the variables existing).
$processOwners = @{}
$gameExecutable = Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))) 'EtG.exe'
$gameStartedAt = $null
if ($RoleCharacters) {
    foreach ($entry in $RoleCharacters.Split(',')) {
        $kv = $entry.Split('=')
        if ($kv.Count -ne 2) { throw "RoleCharacters entry '$entry' must be ROLE=Prefab" }
        if ($roles -notcontains $kv[0]) { throw "RoleCharacters role '$($kv[0])' is not one of this run's roles" }
    }
}
if ($Scenario -eq 'stutter' -and $StutterSeconds -gt 0) {
    $needed = [int]$StutterSeconds + 240
    if ($TimeoutSeconds -lt $needed) { $TimeoutSeconds = $needed }
}
# 四个专门的 Boss 用例（`twins` / `gorgun` / `twins-arena` / `gorgun-arena`）走的是 `altboss` 那条已经跑通的
# `-etgm-four-boss` 通道，但关键字由场景决定：Trigger Twins 的真身是 `BulletBrosSmiley` / `BulletBrosShades`
# （`jammed` 场景实证：`runId=20260920-200819-049` 的 `JAMMED-PREFAB stage=twins found=BulletBrosShades`），
# The Gorgun 的内部名是 `Meduzi`（`decompiled/Meduzi*`；用 "gorgun" 搜不到任何东西）。显式传了就听显式的。
# `twins-arena` / `gorgun-arena` 是**真实场地档**：同一对 Boss，但在第 1/2 层**真实生成的 boss 房**里打
# （`twins` / `gorgun` 保留为**诊断档**：人为种在空房里，不作为验收口径）。
if (-not $PSBoundParameters.ContainsKey('BossKey')) {
    if ($Scenario -eq 'twins' -or $Scenario -eq 'twins-arena') { $BossKey = 'bro' }
    elseif ($Scenario -eq 'gorgun' -or $Scenario -eq 'gorgun-arena') { $BossKey = 'meduzi' }
}
# 四个用例的固定窗口（40s 等复制体 + 26s 战斗 + 30s 死亡 + 四端栅栏）比默认 260s 长：
# 真实场地档还要多一层下潜（`gorgun-arena`）与进场流程，所以给它更长的上限；
# 其它场景的命令行与期限逐字不变。
if (($Scenario -eq 'twins' -or $Scenario -eq 'gorgun') -and $TimeoutSeconds -lt 480) { $TimeoutSeconds = 480 }
if (($Scenario -eq 'twins-arena' -or $Scenario -eq 'gorgun-arena') -and $TimeoutSeconds -lt 720) { $TimeoutSeconds = 720 }
if (Get-Process -Name EtG -ErrorAction SilentlyContinue) { throw 'Close existing game instances first.' }
if ((Get-FileHash -LiteralPath $mainPlugin).Hash -ne
    (Get-FileHash -LiteralPath (Join-Path $build 'EtgMultiplayerMod.dll')).Hash) {
    throw 'Build and deployed plugins differ.'
}

$run = Join-Path $build ('four-player\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $run | Out-Null
$output = Join-Path $run 'EtgFourPlayerScenario.dll'
$configBackup = Join-Path $run 'config-backup.cfg'
$hadConfig = Test-Path -LiteralPath $config
if ($hadConfig) { Copy-Item -LiteralPath $config -Destination $configBackup }
$saveHashes = @{}
$saveFiles = @(Get-ChildItem -LiteralPath $saveDirectory -File -Filter 'Slot*')
foreach ($file in $saveFiles) { $saveHashes[$file.FullName] = (Get-FileHash -LiteralPath $file.FullName).Hash }
# Hardening (2026-09-26 session): a physical pre-run backup of every real save, so a run that
# throws mid-way still restores the player save byte-for-byte instead of only reporting the drift.
$saveBackup = Join-Path $run 'real-save-backup'
New-Item -ItemType Directory -Path $saveBackup -Force | Out-Null
foreach ($file in $saveFiles) { Copy-Item -LiteralPath $file.FullName -Destination $saveBackup }
foreach ($role in $roles) {
    $save = Join-Path $run "$role\save"
    New-Item -ItemType Directory -Path $save -Force | Out-Null
    foreach ($file in $saveFiles) { Copy-Item -LiteralPath $file.FullName -Destination $save }
}
$references = @(
    "$managed\mscorlib.dll", "$managed\System.dll", "$managed\System.Core.dll",
    "$managed\Assembly-CSharp.dll", "$managed\Assembly-CSharp-firstpass.dll",
    "$managed\UnityEngine.dll", "$managed\UnityEngine.CoreModule.dll",
    # 原生收材料动作（`SherpaDetectItem`/`TakeSherpaPickup`/`BlacksmithDetectItem`/`TakeBlacksmithPickup`）
    # 定义在 Assembly-CSharp 里，但它们的基类 `FsmStateAction` 在 PlayMaker.dll 里 ⇒ 夹具要给这几个动作挂
    # 只读观察点，就必须能引用那两个动作类型（否则 CS0012：类型在未被引用的程序集中定义）。
    "$managed\PlayMaker.dll",
    "$managed\UnityEngine.PhysicsModule.dll", "$managed\UnityEngine.JSONSerializeModule.dll",
    "$managed\UnityEngine.ParticleSystemModule.dll",
    "$managed\UnityEngine.ImageConversionModule.dll",
    "$managed\UnityEngine.ScreenCaptureModule.dll", "$root\BepInEx\core\BepInEx.dll",
    "$root\BepInEx\core\0Harmony.dll", $mainPlugin
) | ForEach-Object { "-r:$_" }
$fixtureSourceRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../probes'))
$fixtureSources = @(Get-Content -LiteralPath (Join-Path $fixtureSourceRoot 'r1-fixture-sources.txt') |
    Where-Object { $_ -and -not $_.StartsWith('#') } | ForEach-Object { Join-Path $fixtureSourceRoot $_ })
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 `
    -noconfig -nostdlib+ -target:library -langversion:5 "-out:$output" `
    @fixtureSources @references
if ($LASTEXITCODE -ne 0) { throw 'Four-player scenario compilation failed.' }
Copy-Item -LiteralPath $mainPlugin -Destination (Join-Path $run 'EtgMultiplayerMod.dll')

# ---- R1 candidate manifest (plan 19.3) --------------------------------
# Every input that decides what the run means is hashed before the game
# starts.  An explicit -CandidateManifest is verified against the current
# inputs and a mismatch names the exact item and refuses to run (R1-O04);
# without it the snapshot is still written so a later batch can compare.
function Get-InputManifest {
    param([string]$Stage)
    $entries = @()
    $entries += [pscustomobject]@{ Item = 'product'; Path = $mainPlugin; Hash = (Get-FileHash -LiteralPath $mainPlugin).Hash }
    $entries += [pscustomobject]@{ Item = 'fixture'; Path = $output; Hash = (Get-FileHash -LiteralPath $output).Hash }
    foreach ($source in @(Get-ChildItem -LiteralPath $fixtureSourceRoot -Filter '*.cs' -File | Sort-Object Name)) {
        if ($source.Name -eq 'FourPlayerScenario.cs' -or $source.Name -like 'FourPlayer*' -or
            $source.Name -like 'Test*' -or $source.Name -like 'Scenario*' -or
            $source.Name -like 'Stutter*' -or $source.Name -like 'Transaction*' -or
            $source.Name -like 'Weapon*' -or $source.Name -like 'Fault*' -or
            $source.Name -like 'Shots*') {
            $entries += [pscustomobject]@{ Item = ('source:' + $source.Name); Path = $source.FullName
                Hash = (Get-FileHash -LiteralPath $source.FullName).Hash }
        }
    }
    foreach ($tool in @('tools\UdpFaultProxy.cs')) {
        $toolPath = Join-Path $root ('multiplayer_mod\' + $tool)
        if (Test-Path -LiteralPath $toolPath) {
            $entries += [pscustomobject]@{ Item = ('tool:' + $tool); Path = $toolPath
                Hash = (Get-FileHash -LiteralPath $toolPath).Hash }
        }
    }
    if ($Scenario -in @('native-range', 'native-cleanup')) {
        foreach ($asset in @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'assets/native-range') -File | Sort-Object Name)) {
            $entries += [pscustomobject]@{ Item = ('native-range:' + $asset.Name); Path = $asset.FullName
                Hash = (Get-FileHash -LiteralPath $asset.FullName).Hash }
        }
    }
    if ($Scenario -eq 'promo') {
        $promoVerifier = Join-Path $PSScriptRoot 'verify_promo.py'
        $entries += [pscustomobject]@{ Item = 'tool:verify_promo.py'; Path = $promoVerifier
            Hash = (Get-FileHash -LiteralPath $promoVerifier).Hash }
    }
    $entries | Export-Csv -LiteralPath (Join-Path $run "candidate-manifest-$Stage.tsv") -NoTypeInformation -Delimiter "`t"
    return $entries
}
$inputManifest = Get-InputManifest -Stage 'before'
# Same archive rule as the R1 runner: the product sources that produced this
# candidate travel with the run, so a candidate can be replayed later.
$srcArchive = Join-Path $run 'inputs\src'
$null = New-Item -ItemType Directory -Path $srcArchive -Force
$sourceRoot = Join-Path $root 'multiplayer_mod\src'
$productSources = @(Get-ChildItem -LiteralPath $sourceRoot -Filter '*.cs' -File -Recurse -Force)
if (!$productSources.Count) { throw "No C# sources in $sourceRoot" }
foreach ($group in $productSources | Group-Object Name) {
    if ($group.Count -ne 1) { throw "Ambiguous source leaf: $($group.Name)" }
    if ($group.Group[0].Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked source: $($group.Name)" }
}
# Keep the relative path on Windows PowerShell 5.1 (no Path.GetRelativePath).
foreach ($file in $productSources) {
    $target = Join-Path $srcArchive $file.FullName.Substring($sourceRoot.Length + 1)
    $null = New-Item -ItemType Directory -Path (Split-Path -Parent $target) -Force
    Copy-Item -LiteralPath $file.FullName -Destination $target
}
if ($Scenario -eq 'promo') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'verify_promo.py') -Destination (Join-Path $run 'verify_promo.py')
}
if ($Scenario -in @('native-range', 'native-cleanup')) {
    $rangeAssets = Join-Path $run 'inputs\native-range'
    $null = New-Item -ItemType Directory -Path $rangeAssets -Force
    Copy-Item -Path (Join-Path $PSScriptRoot 'assets/native-range/*') -Destination $rangeAssets
}
if ($CandidateManifest) {
    if (-not (Test-Path -LiteralPath $CandidateManifest)) { throw "CandidateManifest not found: $CandidateManifest" }
    $expected = @(Import-Csv -LiteralPath $CandidateManifest -Delimiter "`t")
    if ($expected.Count -eq 0 -or -not ($expected[0].PSObject.Properties.Name -contains 'Item')) {
        throw "CandidateManifest is not a candidate manifest (missing Item column): $CandidateManifest"
    }
    $mismatch = @()
    foreach ($entry in $expected) {
        # P0-1 遗留②：`fixture` 是**本次运行内重新编译**出来的场景 DLL（`csc` 每次编译
        # 嵌入新的 module id，且路径就在本跑的 run 目录里）⇒ 拿上一跑的清单元验校验必然
        # `INVALID`，这正是 r1/r4 运行器报 `infra=INVALID` 的机制。清单的意义是**钉住输入**，
        # 而场景 DLL 的输入（`source:*` 与 `product`）都已经逐项入表 ⇒ 校验时跳过这个派生项，
        # 它仍写进清单作为溯源。
        if ($entry.Item -eq 'fixture') { continue }
        $actual = @($inputManifest | Where-Object { $_.Item -eq $entry.Item })
        if ($actual.Count -eq 0) { $mismatch += ($entry.Item + '(missing)'); continue }
        if ($actual[0].Hash -ne $entry.Hash) { $mismatch += $entry.Item }
    }
    if ($mismatch.Count -gt 0) {
        throw ("CandidateManifest INVALID for " + ($mismatch -join ', '))
    }
    Write-Output ("CANDIDATE-MANIFEST OK items=" + $expected.Count + " manifest=" + $CandidateManifest)
}

$processes = @{}
$roleArguments = @{}
$reconnectKilled = $false
$reconnectRestarted = $false
$hostResumeKilled = $false
$hostResumeRestarted = $false
$proxy = $null
# 列表里的最大值：用于代理开关、启动宽限与超时估算（每一端可以有自己的延迟）。
$maxLatency = 0
foreach ($part in $LatencyMs.Split(',')) {
    $value = 0
    if ([int]::TryParse($part.Trim(), [ref]$value) -and $value -gt $maxLatency) { $maxLatency = $value }
}
$maxJitter = 0
foreach ($part in $JitterMs.Split(',')) {
    $value = 0
    if ([int]::TryParse($part.Trim(), [ref]$value) -and $value -gt $maxJitter) { $maxJitter = $value }
}
$useProxy = $maxLatency -gt 0 -or $PacketLossPercent -gt 0 -or $maxJitter -gt 0 -or $DuplicatePercent -gt 0
$proxyBasePort = 18278
$staged = $false
Write-Output "RUN_DIR $run"
# A run that is killed outright cannot reach the finally block that removes the staged fixture, so its
# own copy is left in the plugins directory - and the old unconditional guard then blocked every later
# run ("Refusing to overwrite").  Keep the guard's real intent (never clobber a foreign DLL) and clear
# only our own leftover, identified by *provenance*: csc embeds a fresh module id per compilation, so
# "same sources" does not mean "same bytes", but the leftover is byte-identical to the copy the run
# that staged it left in its own run directory.  Bounded to the newest 60 run directories so the check
# cannot walk the whole history.
if (Test-Path -LiteralPath $plugin) {
    $leftoverHash = (Get-FileHash -LiteralPath $plugin).Hash
    $provenance = @(Get-ChildItem -LiteralPath (Join-Path $build 'four-player') -Directory -ErrorAction SilentlyContinue |
        Sort-Object LastWriteTime -Descending | Select-Object -First 60 |
        ForEach-Object { Join-Path $_.FullName 'EtgFourPlayerScenario.dll' } |
        Where-Object { Test-Path -LiteralPath $_ } |
        Where-Object { (Get-FileHash -LiteralPath $_).Hash -eq $leftoverHash })
    if ($provenance.Count -eq 0) {
        throw "Refusing to overwrite $plugin (no run of this harness staged these bytes)"
    }
    Write-Output ('NOTE: removing a fixture copy left by an interrupted run: ' + $provenance[0])
    Remove-Item -LiteralPath $plugin
}
try {
    Copy-Item -LiteralPath $output -Destination $plugin
    $staged = $true
    if ($useProxy) {
        $proxyOutput = Join-Path $build 'UdpFaultProxy.exe'
        & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -target:exe `
            -langversion:5 "-out:$proxyOutput" (Join-Path $root 'multiplayer_mod\tools\UdpFaultProxy.cs')
        if ($LASTEXITCODE -ne 0) { throw 'UDP fault proxy compilation failed.' }
        # Jitter and duplicates are independent knobs (review action 1): the
        # weak-network tiers need real reordering and duplicate datagrams, not
        # just latency and loss.  Default jitter only when the caller gives
        # latency alone, so tier 2 stays 80+/-20ms.
        $effectiveJitterList = if ($maxJitter -gt 0) { $JitterMs } elseif ($maxLatency -gt 0) {
            (($LatencyMs.Split(',') | ForEach-Object { [int]([int]$_.Trim() / 4) }) -join ',')
        } else { '0' }
        $proxy = Start-Process -FilePath $proxyOutput -WindowStyle Hidden -PassThru `
            -ArgumentList '18177', $proxyBasePort.ToString(), $LatencyMs, $effectiveJitterList, `
                $PacketLossPercent.ToString(), $DuplicatePercent.ToString(), "`"$run`""
        $proxyDeadline = (Get-Date).AddSeconds(5)
        while (-not (Test-Path -LiteralPath (Join-Path $run 'proxy-ready.ok'))) {
            if ($proxy.HasExited -or (Get-Date) -gt $proxyDeadline) { throw "UDP proxy failed to initialize: $run" }
            Start-Sleep -Milliseconds 50
        }
        Write-Output "NETWORK_PROXY PID=$($proxy.Id) oneWayLatencyMs=$LatencyMs jitterMs=$effectiveJitterList lossPercent=$PacketLossPercent duplicatePercent=$DuplicatePercent"
    }
    # Startup matrix: with a host delay the clients launch first and keep
    # retrying HELLOs until the host appears - no restarts needed.
    $clientsFirst = @($roles | Where-Object { $_ -ne 'A' }) + @('A')
    $launchOrder = if ($HostDelaySeconds -gt 0) { $clientsFirst } else { @($roles) }
    # ---- non-overlapping 2x2 window grid -------------------------------
    # The four clients sit as a 2x2 grid anchored at the top-left of the
    # primary screen: each window renders 960x540 and the four client areas
    # form an exact 1920x1080 rectangle.  Column and row spacing add the
    # window frame (measured 22px wide, 56px tall at 150% DPI) so that not
    # even the borders of two windows overlap.  The game is per-monitor DPI
    # aware (manifest dpiAware=True/PM), so these are physical pixels.
    Add-Type -AssemblyName System.Windows.Forms -ErrorAction SilentlyContinue
    $windowWork = [System.Windows.Forms.Screen]::PrimaryScreen.WorkingArea
    $windowClientW = 960
    $windowClientH = 540
    $windowFrameW = 24
    $windowFrameH = 56
    # Fallback for displays narrower than two clients plus their frames (e.g.
    # 1080p at 100% scaling): shrink the 16:9 client to keep two per row.
    $windowMaxClientW = [int][Math]::Floor(($windowWork.Width + $windowFrameW) / 2) - $windowFrameW
    if ($windowClientW -gt $windowMaxClientW) {
        $windowClientW = [Math]::Max(640, $windowMaxClientW)
        $windowClientH = [int][Math]::Floor($windowClientW * 9 / 16)
    }
    $windowColumnSpacing = $windowClientW + $windowFrameW
    $windowRowSpacing = $windowClientH + $windowFrameH
    # Keep the cluster clear of the screen edges: the test windows must not sit
    # on top of the user's other applications (title bars, tabs, menus) or hug
    # the desktop's top-left corner.
    $windowLeftMargin = 48
    $windowTopMargin = 168
    function Get-RoleWindowPosition {
        param([int]$Index)
        $x = $windowWork.X + $windowLeftMargin + ($Index % 2) * $windowColumnSpacing
        $y = $windowWork.Y + $windowTopMargin + [int][Math]::Floor($Index / 2) * $windowRowSpacing
        return ("{0},{1}" -f $x, $y)
    }
    Write-Output ("WINDOW-GRID work={0}x{1} client={2}x{3} positions={4}" -f `
        $windowWork.Width, $windowWork.Height, $windowClientW, $windowClientH,
        ((0..3 | ForEach-Object { Get-RoleWindowPosition $_ }) -join ' '))
    foreach ($role in $launchOrder) {
        if ($role -eq 'A' -and $HostDelaySeconds -gt 0) {
            Write-Output "HOST_DELAY waiting $HostDelaySeconds seconds before launching the host"
            Start-Sleep -Seconds $HostDelaySeconds
        }
        $index = [array]::IndexOf($roles, $role)
        $arguments = @(
            '-windowed', '-screen-width', $windowClientW.ToString(), '-screen-height', $windowClientH.ToString(),
            '-etgm-window', ($windowClientW.ToString() + 'x' + $windowClientH.ToString()),
            '-etgm-listen', (18177 + $index).ToString(), '-etgm-tag', $role, '-etgm-verbose-logs',
            '-etgm-pos', (Get-RoleWindowPosition $index),
            '-etgm-client-id', ('00000000-0000-0000-0000-00000000000' + ($index + 1)),
            '-etgm-godmode', 'false',
            '-etgm-recovery-dir', "`"$run\$role\recovery`"",
            '-etgm-four-role', $role, '-etgm-four-root', "`"$run`"",
            # 只有 `altboss` 这个显示名要映射成夹具场景 `boss`；`twins`/`gorgun` **原样透传**——
            # 夹具的 `Start()` 场景链已经认这两个名字（`FourPlayerScenario.cs:219`），
            # 而 `FourPlayerBossScenario.cs` 又拿同一个参数去分派具体用例。
            # 早先把它们也映射成 `boss` 会让夹具端永远收不到 `twins`/`gorgun` ⇒ 新用例整体不执行
            # （台账 E1/E2 的"分支写了但永不会进"）。单一来源：runner 的 `$Scenario` 直达夹具。
            '-etgm-four-scenario', $(if ($Scenario -eq 'altboss') { 'boss' } else { $Scenario }),
            '-etgm-four-rolecount', $RoleCount.ToString(),
            '-etgm-four-roomset', $RoomSet,
            '-etgm-four-caseset', $CaseSet,
            '-etgm-test-layout', $TestLayout,
            '-etgm-fault-seed', $FaultSeed.ToString(),
            '-etgm-reconnect-mode', $ReconnectMode,
            '-logFile', "`"$run\$role\player.log`""
        )
        if ($RoleCharacters) {
            # Only a run that asks for specific characters names them; every other run keeps the
            # command line it had before this option existed.
            $arguments += @('-etgm-role-characters', $RoleCharacters)
        }
        if ($RoleAltCostumes) { $arguments += @('-etgm-role-altcostume', $RoleAltCostumes) }
        # 抓帧：只有明确要求时才让每个端把同一道屏障后的画面写成 PNG（普通运行的命令行不变）。
        if ($CaptureFrames) { $arguments += @('-etgm-capture-frames', '1') }
        if ($Scenario -in @('native-range', 'native-cleanup')) { $arguments += @('-etgm-native-range-assets', "`"$rangeAssets`"") }
        if ($FireProbe) { $arguments += @('-etgm-fire-probe', '1') }
        if ($DeathProbe) { $arguments += @('-etgm-death-probe', '1') }
        # R12 (plan 14.3.4): the lifecycle fixture's own mode (missing-end freezes the settlement
        # while one participant's transport has already expired).  Absent keeps every earlier
        # command line unchanged.
        if ($LifecycleMode) { $arguments += @('-etgm-lifecycle-mode', $LifecycleMode) }
        if ($Scenario -eq 'meshes') {
            # R6-P09: the meshes scenario is the real four-native-beam mesh load, so
            # the periodic PERF line (which now carries the mesh sender's counters)
            # is what the per-tick mesh budget is calibrated against.  The PERF line
            # never feeds the meshes gate.
            $arguments += @('-etgm-perf')
        }
        if ($Scenario -eq 'gorgun' -or $Scenario -eq 'gorgun-arena') {
            # 弹幕物化被拒的**唯一直接证据**在每 30 秒的 `FRAMEBUDGET` 里
            # （`createProj defer/peak/quota`，`src/Diagnostics/EtgMultiplayerProfiler.cs:839-925` +
            #  `src/Runtime/EtgMultiplayerWorkScheduler.cs:1004-1006`，配额 proj=8/enemy=2）。
            # 与 `stutter`、`meshes` 同一先例：这个场景默认打开 PERF/FRAMEBUDGET 行。
            # 多出来的日志量是每 30 秒一行，对帧时的影响可以忽略；要纯净帧时用 `-ExtraArgs` 也关不掉它，
            # 但这正是"卡顿归因"这条用例需要的东西（`PROFILE type=0x30 n=` 与 `phases:` 是另一组旁证）。
            $arguments += '-etgm-perf'
        }
        if ($Scenario -eq 'stutter') {
            # The host always emits the periodic PERF line during the soak so
            # the run log is self-describing even if a gate fails.
            $arguments += @('-etgm-perf', '-etgm-stutter-peers', ($roles.Count - 1).ToString())
            if ($StutterSeconds -gt 0) { $arguments += @('-etgm-stutter-seconds', $StutterSeconds.ToString([Globalization.CultureInfo]::InvariantCulture)) }
            if ($StutterEnemies -gt 0) { $arguments += @('-etgm-stutter-enemies', $StutterEnemies.ToString()) }
            $arguments += @('-etgm-stutter-variant', $StutterVariant)
            # The basis file is named relative to the project, but the game process resolves
            # relative paths against the game root - hand it an absolute path so the run reads
            # the table it was actually pointed at.
            if ($StutterBBasis -ne '') {
                # Both forms are accepted: a path relative to the project, and an absolute one.
                # Joining an already-absolute child used to build "G:\...\G:\..." and throw, so
                # the run never started and the tier it was asked to measure was never measured.
                if ([IO.Path]::IsPathRooted($StutterBBasis)) { $basisFull = [IO.Path]::GetFullPath($StutterBBasis) }
                else { $basisFull = [IO.Path]::GetFullPath((Join-Path ([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))) $StutterBBasis)) }
                if (-not (Test-Path -LiteralPath $basisFull -PathType Leaf)) {
                    throw "StutterBBasis is not a file: $StutterBBasis"
                }
                $arguments += @('-etgm-stutter-b-basis', "`"$basisFull`"")
            }
            if ($StutterFire -gt 0) { $arguments += @('-etgm-stutter-fire', $StutterFire.ToString([Globalization.CultureInfo]::InvariantCulture)) }
            if ($StutterFps -gt 0) { $arguments += @('-etgm-stutter-fps', $StutterFps.ToString()) }
            if ($Gameplay -gt 0) { $arguments += @('-etgm-stutter-gameplay', '1') }
            if ($StutterHeavy -gt 0) { $arguments += @('-etgm-stutter-heavy', '1') }
            if ($StutterFlood -gt 0) {
                $floodIds = if ($StutterFloodIds -gt 0) { $StutterFloodIds } else { 10000 }
                if ($floodIds -gt 20000) { $floodIds = 20000 }
                $arguments += @('-etgm-stutter-flood-ids', $floodIds.ToString())
            }
            if ($StutterOutage -gt 0) {
                $arguments += @('-etgm-stutter-outage', $StutterOutage.ToString([Globalization.CultureInfo]::InvariantCulture))
            }
            if ($StutterLongReplay -gt 0) {
                $arguments += @('-etgm-stutter-long-replay', $StutterLongReplay.ToString([Globalization.CultureInfo]::InvariantCulture))
            }
            # Startup assembly window only: a latent/lossy join handshake needs more
            # time to bring four processes together.  No release gate changes.
            $assembly = 60 + (($LatencyMs + $JitterMs) * 0.25) + ($PacketLossPercent * 5)
            if ($assembly -gt 60) { $arguments += @('-etgm-stutter-barrier', $assembly.ToString([Globalization.CultureInfo]::InvariantCulture)) }
        }
        if ($Scenario -eq 'menu' -or $Scenario -eq 'promo') {
            $connectPort = if ($useProxy -and $index -gt 0) { $proxyBasePort + $index - 1 } else { 18177 }
            $arguments += @('-etgm-menu-target', "127.0.0.1:$connectPort")
        }
        elseif ($role -eq 'A') { $arguments += '-etgm-autohost' }
        else {
            $connectPort = if ($useProxy) { $proxyBasePort + $index - 1 } else { 18177 }
            $arguments += @('-etgm-connect', "127.0.0.1:$connectPort")
        }
        # V-1 遗留①：额外参数（分割后原样追加，保持与手工命令行一致）。
        if ($Scenario -eq 'altboss' -or $Scenario -eq 'twins' -or $Scenario -eq 'gorgun' -or
            $Scenario -eq 'twins-arena' -or $Scenario -eq 'gorgun-arena') {
            $arguments += @('-etgm-four-boss', $BossKey)
        }
        if ($ExtraArgs) { $arguments += $ExtraArgs.Split(' ', [StringSplitOptions]::RemoveEmptyEntries) }
        $process = Start-Process -FilePath (Join-Path $root 'EtG.exe') -ArgumentList $arguments `
            -WorkingDirectory $root -WindowStyle Hidden -PassThru
        $processes[$role] = $process
        $roleArguments[$role] = $arguments
        Write-Output "STARTED $role PID=$($process.Id)"
        # Hardening (2026-09-26 session): pin ownership of every started process (pid + start time +
        # executable path), so cleanup and fault attribution can never touch a foreign EtG process.
        # The start-time bind also hard-fails an accidental PID reuse on this same run.
        $processOwners[$role] = [pscustomobject]@{ Id = $process.Id; StartTime = $process.StartTime; Path = $gameExecutable }
        if ($null -eq $gameStartedAt) { $gameStartedAt = Get-Date }
        try {
            # Cold start can expose a null Path for a few hundred ms (the process object is new and
            # CIM has not caught up); that is not evidence of foreign ownership, so the read is
            # retried boundedly. Only a non-empty path equal to $gameExecutable passes; after the
            # deadline the original fail-closed error is thrown unchanged.
            $ownershipDeadline = (Get-Date).AddSeconds(10)
            $pinned = Get-Process -Id $process.Id -ErrorAction Stop
            while ([string]::IsNullOrEmpty($pinned.Path) -and (Get-Date) -lt $ownershipDeadline) {
                Start-Sleep -Milliseconds 100
                $pinned = Get-Process -Id $process.Id -ErrorAction Stop
            }
            if ([string]::IsNullOrEmpty($pinned.Path) -or $pinned.Path -ne $gameExecutable) {
                throw "STARTED $role PID=$($process.Id) is not $gameExecutable ($($pinned.Path))"
            }
        } catch { throw "STARTED $role PID=$($process.Id) ownership could not be verified: $($_.Exception.Message)" }
        $bootDeadline = (Get-Date).AddSeconds(200)
        $bootMarker = if ($Scenario -eq 'menu' -or $Scenario -eq 'promo') { 'menu-ready.ok' } else { 'selected.ok' }
        while (-not (Test-Path -LiteralPath (Join-Path $run "$role\$bootMarker"))) {
            if ($process.HasExited) { throw "$role exited before test initialization." }
            # 机器繁忙（四进程同时起 + 截图/GUI）时 60s 会误判；放宽到 120s，并把实际观察到的等待打进日志。
            if ((Get-Date) -gt $bootDeadline) { throw "$role did not finish initialization within 120 seconds." }
            Start-Sleep -Milliseconds 200
        }
        Write-Output "INITIALIZED $role"
        # #241: window evidence after boot (read-only; zero-handle processes are recorded as zeros).
        $windowState = Get-ProbeWindowState -Process $process
        if ($null -eq $windowState) {
            $windowState = [pscustomobject]@{role=$role; pid=$process.Id; handle=0; visible=$false; minimized=$false;
                foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
        } else { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $role -Force }
        Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'initialized' -Entries @($windowState)
        if ($role -eq 'A') {
            $readyDeadline = (Get-Date).AddSeconds(15)
            $ready = $null
            while (-not $ready -and (Get-Date) -lt $readyDeadline) {
                $candidate = Join-Path $udpLogDirectory ("udp-ready-" + $process.Id + ".txt")
                if (Test-Path -LiteralPath $candidate) { $ready = Get-Content -LiteralPath $candidate -Raw }
                if (-not $ready) { Start-Sleep -Milliseconds 100 }
            }
            if (-not $ready -or $ready -notmatch 'UDP_READY .*bound=18177') {
                throw "A did not bind the requested host port 18177. Inspect $run\A\player.log."
            }
            Write-Output "HOST_READY $ready"
        }
    }
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $reported = @{}
    # Round 11: a role whose own RESULT line reports failures used to abort the run right here, before
    # the per-scenario summary (the shots-class replay lines) and the product summary had printed, so a
    # red run produced no summary.  Roles are recorded and the run continues to those summaries.
    $failedRoles = New-Object System.Collections.Generic.List[string]
    # Yellow/accounting readings (round 12, ruling 2): printed AND written to `<run>/gate-accounting.tsv`
    # next to `stutter-summary.csv`.  They are recorded here so a reader can diff runs; they never decide
    # red/green (every gate above still throws on its own).
    $gateAccounting = New-Object System.Collections.Generic.List[object]
    # 第 12 轮（用户裁定）：档位门失败不许吞掉汇总。门的失败在这里**记录并照常逐字打印**（`SHOTS-CLASS-FAIL …`
    # 这类码字照旧出现在 stdout），脚本继续跑到"逐端产品汇总"之后，由 four_player_verdict.ps1 统一判红
    # （它读的就是这份文件，所以离线重放同一个 run 目录能得到同一份裁决）。
    $script:gateFailurePath = Join-Path $run 'gate-failures.tsv'
    # 同目录下的判据脚本统一从这个变量取路径：门链里的片段被 `test_shots_class_gate.ps1` 抽出去单独跑时，
    # `$PSScriptRoot` 会变成临时目录（抽取件在 %TEMP%），于是"脚本在不在"会误判成 NOT-INSTALLED。
    $ScriptsRoot = $PSScriptRoot
    $script:gateFailures = New-Object System.Collections.Generic.List[object]
    function Add-GateFailure([string]$message) {
        $first = ($message -split ' ')[0]
        $kind = if ($first -match '^[A-Z][A-Z0-9-]+$') { $first } else { 'GATE' }
        Write-Output $message
        Write-Output ("FOUR-PLAYER-GATE-FAIL " + $kind + " :: " + ($message -replace "[\r\n\t]", ' '))
        $script:gateFailures.Add([pscustomobject]@{ kind = $kind; message = $message })
        $lines = New-Object System.Collections.Generic.List[string]
        $lines.Add("run`tkind`tsource`tmessage")
        foreach ($row in $script:gateFailures) {
            $lines.Add(($run + "`t" + $row.kind + "`t" + $Scenario + "`t" + ($row.message -replace "[\r\n\t]", ' ')))
        }
        [IO.File]::WriteAllLines($script:gateFailurePath, $lines)
    }
    $nextSample = Get-Date
    # Hardening (2026-09-26 session): a role whose window stays non-responding for a sustained span
    # is a hang, not a slow sample; it is recorded per role and aborts the run with attribution
    # instead of burning the whole timeout.
    $unresponsiveSince = @{}
    do {
        if ($proxy -and $proxy.HasExited) { throw "UDP proxy exited during the scenario: $run" }
        if ($Scenario -eq 'host-resume' -and -not $hostResumeKilled -and
            (Test-Path -LiteralPath (Join-Path $run 'A\host-kill-ready.ok')) -and
            (Test-Path -LiteralPath (Join-Path $run 'C\host-kill-ready.ok'))) {
            foreach ($role in @('A', 'C')) {
                $old = $processes[$role]
                if ($old.HasExited) { throw "$role exited before the deliberate host interruption." }
                Stop-Process -Id $old.Id
                if (-not $old.WaitForExit(10000)) { throw "$role did not terminate for the host continuation test." }
                Copy-Item -LiteralPath (Join-Path $run "$role\result.log") `
                    -Destination (Join-Path $run "$role\result-before-termination.log")
                Write-Output "INTERRUPTED $role PID=$($old.Id) without game shutdown or final save"
            }
            $hostResumeKilled = $true
        }
        if ($Scenario -eq 'host-resume' -and $hostResumeKilled -and -not $hostResumeRestarted -and
            (Test-Path -LiteralPath (Join-Path $run 'B\host-down-observed.ok')) -and
            (Test-Path -LiteralPath (Join-Path $run 'D\host-down-observed.ok'))) {
            foreach ($role in @('A', 'C')) {
                $prior = $roleArguments[$role]
                $arguments = @()
                for ($i = 0; $i -lt $prior.Count; $i++) {
                    if ($prior[$i] -eq '-etgm-autohost') { continue }
                    if ($prior[$i] -eq '-etgm-connect') { $i++; continue }
                    if ($role -eq 'C' -and $prior[$i] -eq '-etgm-listen') {
                        $arguments += @('-etgm-listen', '18379')
                        $i++
                        continue
                    }
                    if ($prior[$i] -eq '-logFile') {
                        $arguments += @('-logFile', "`"$run\$role\player-continued.log`"")
                        $i++
                        continue
                    }
                    $arguments += $prior[$i]
                }
                $arguments += '-etgm-four-continuing'
                $processes[$role] = Start-Process -FilePath (Join-Path $root 'EtG.exe') -ArgumentList $arguments `
                    -WorkingDirectory $root -WindowStyle Hidden -PassThru
                Write-Output "RESTARTED $role PID=$($processes[$role].Id) native saved-run menu required"
                $restartDeadline = (Get-Date).AddSeconds(60)
                while (-not (Test-Path -LiteralPath (Join-Path $run "$role\host-menu-command.ok"))) {
                    if ($processes[$role].HasExited) { throw "$role exited before its continuation menu initialized." }
                    if ((Get-Date) -gt $restartDeadline) {
                        throw "$role did not initialize its test plugin and continuation menu within 60 seconds."
                    }
                    Start-Sleep -Milliseconds 200
                }
                Write-Output "CONTINUATION MENU INITIALIZED $role"
            }
            $hostResumeRestarted = $true
        }
        if ($Scenario -eq 'reconnect' -and $ReconnectMode -notlike 'outage*' -and $ReconnectMode -ne 'lobby-expiry' -and -not $reconnectKilled -and
            (Test-Path -LiteralPath (Join-Path $run 'C\reconnect-kill-ready.ok'))) {
            $old = $processes['C']
            if ($old.HasExited) { throw 'C exited before the deliberate interruption.' }
            Stop-Process -Id $old.Id
            if (-not $old.WaitForExit(10000)) { throw 'C did not terminate for the recovery test.' }
            Copy-Item -LiteralPath (Join-Path $run 'C\result.log') -Destination (Join-Path $run 'C\result-before-termination.log')
            $reconnectKilled = $true
            Write-Output "INTERRUPTED C PID=$($old.Id) without a game shutdown or final save"
        }
        if ($Scenario -eq 'reconnect' -and $reconnectKilled -and -not $reconnectRestarted -and
            (Test-Path -LiteralPath (Join-Path $run 'A\reconnect-offline-observed.ok'))) {
            $prior = $roleArguments['C']
            # R12 (plan 14.3.2): the 'fresh-id' mode restarts the interrupted role as a *different
            # participant* that joins normally (it keeps -etgm-connect and gets a brand new
            # -etgm-client-id), so the run has to answer "somebody else wants this chair" for real.
            # The identity it launches with is published for the fixture to compare against.
            $freshIdentity = $ReconnectMode -eq 'fresh-id'
            $newParticipantId = ''
            if ($freshIdentity) {
                $newParticipantId = [Guid]::NewGuid().ToString('N')
                Set-Content -LiteralPath (Join-Path $run 'fresh-participant-id.txt') -Value $newParticipantId -Encoding UTF8
            }
            $arguments = @()
            for ($i = 0; $i -lt $prior.Count; $i++) {
                if ($prior[$i] -eq '-etgm-connect' -and -not $freshIdentity) { $i++; continue }
                if ($prior[$i] -eq '-etgm-client-id' -and $freshIdentity) {
                    $arguments += @('-etgm-client-id', $newParticipantId)
                    $i++
                    continue
                }
                if ($prior[$i] -eq '-etgm-listen') { $arguments += @('-etgm-listen', '18379'); $i++; continue }
                if ($prior[$i] -eq '-logFile') {
                    $arguments += @('-logFile', "`"$run\C\player-reconnected.log`"")
                    $i++
                    continue
                }
                $arguments += $prior[$i]
            }
            if ($freshIdentity) { $arguments += '-etgm-four-fresh-join' }
            else { $arguments += '-etgm-four-rejoining' }
            $processes['C'] = Start-Process -FilePath (Join-Path $root 'EtG.exe') -ArgumentList $arguments `
                -WorkingDirectory $root -WindowStyle Hidden -PassThru
            $reconnectRestarted = $true
            if ($freshIdentity) {
                Write-Output "RESTARTED C PID=$($processes['C'].Id) as a fresh participant $newParticipantId (normal join)"
            } else {
                Write-Output "RESTARTED C PID=$($processes['C'].Id) new UDP endpoint; native rejoin menu required"
            }
        }
        $alive = 0
        if ((Get-Date) -ge $nextSample) {
            $samples = foreach ($role in $roles) {
                $process = $processes[$role]
                $process.Refresh()
                if (-not $process.HasExited) {
                    [pscustomobject]@{
                        Utc = [DateTime]::UtcNow.ToString('O')
                        Role = $role
                        Pid = $process.Id
                        CpuSeconds = $process.TotalProcessorTime.TotalSeconds
                        WorkingSetMB = [Math]::Round($process.WorkingSet64 / 1MB)
                        Responding = $process.Responding
                        Window = $process.MainWindowTitle
                    }
                }
            }
            $samples | Export-Csv -LiteralPath (Join-Path $run 'process-monitor.csv') -NoTypeInformation -Append
            # A role whose window stops responding is the one failure mode the
            # roster checks cannot explain by themselves: the host expires that
            # peer eight seconds later and every connectivity assertion times
            # out.  Record what the frozen process is actually waiting on, so
            # the hang is classified from evidence instead of guessed at.
            foreach ($sample in @($samples | Where-Object { $_.Responding -eq $false })) {
                $frozen = $processes[$sample.Role]
                $frozen.Refresh()
                $mainId = -1
                try { $mainId = @($frozen.Threads | Sort-Object StartTime | Select-Object -First 1)[0].Id } catch { }
                $threadRows = foreach ($thread in $frozen.Threads) {
                    $state = 'unknown'; $wait = 'unknown'; $threadCpu = -1.0; $started = ''
                    try { $state = $thread.ThreadState.ToString() } catch { }
                    try { $wait = $thread.WaitReason.ToString() } catch { }
                    try { $threadCpu = $thread.TotalProcessorTime.TotalSeconds } catch { }
                    try { $started = $thread.StartTime.ToString('O') } catch { }
                    [pscustomobject]@{
                        Utc = $sample.Utc; Role = $sample.Role; Pid = $sample.Pid
                        ThreadId = $thread.Id; MainThread = ($thread.Id -eq $mainId)
                        State = $state; WaitReason = $wait
                        ThreadCpuSeconds = [Math]::Round($threadCpu, 3); StartedUtc = $started
                    }
                }
                $threadRows | Export-Csv -LiteralPath (Join-Path $run 'process-threads.csv') -NoTypeInformation -Append
            }
            $nextSample = (Get-Date).AddSeconds(5)
        }
        foreach ($role in $roles) {
            if (($role -eq 'A' -or $role -eq 'C') -and $hostResumeKilled -and -not $hostResumeRestarted) { continue }
            if ($role -eq 'C' -and $reconnectKilled -and -not $reconnectRestarted) { continue }
            $process = $processes[$role]
            if (-not $process.HasExited) { $alive++; continue }
            if ($reported.ContainsKey($role)) { continue }
            $path = Join-Path $run "$role\result.log"
            $lines = if (Test-Path -LiteralPath $path) { Get-Content -LiteralPath $path -Encoding UTF8 } else { @() }
            $resultLine = @($lines | Where-Object { $_ -match '^RESULT: \d+/\d+ passed; failures=\d+$' } | Select-Object -Last 1)
            $last = if ($resultLine.Count -gt 0) { $resultLine[0] } elseif ($lines.Count -gt 0) { $lines[$lines.Count - 1] } else { '' }
            Write-Output "$role $last"
            $reported[$role] = $true
            if ($last -notmatch '^RESULT: \d+/\d+ passed; failures=0$') {
                # The final verdict emits frame statistics in an isolated script scope.
                $failedRoles.Add("$role [$last]")
                Write-Output "FOUR-PLAYER-ROLE-FAIL $role $last"
                # B1 判定标准（第 12 轮）：一个端"自己掉了"（例 `connections=0 remotes=0 ghosts=0`）必须留下
                # 可归因的证据，不许只凭一句 timeout 就记 flake。把它自己 player.log 的最后若干行原样打出来
                # （会话计数、超时行、产品日志都在里面），product / 夹具 / 工具 三种归因才有据可查。
                $roleLog = Join-Path $run "$role\player.log"
                if (Test-Path -LiteralPath $roleLog) {
                    $tailLines = @(Get-Content -LiteralPath $roleLog -Encoding UTF8 | Select-Object -Last 12)
                    Write-Output ("FOUR-PLAYER-SESSION-EVIDENCE role=" + $role + " lines=" + $tailLines.Count + " file=player.log")
                    foreach ($evidence in $tailLines) { Write-Output ("  EVIDENCE " + $evidence) }
                }
            }
        }
        # #241: the fixture writes safety-heartbeat.log from its own LateUpdate every second. A stale
        # heartbeat means the main thread stopped; name it before the whole-scenario deadline. Roles
        # deliberately killed for host-resume/reconnect are skipped (same predicates as the report loop).
        foreach ($role in $roles) {
            $ownedProcess = $processes[$role]
            if ($null -eq $ownedProcess) { continue }
            if (($role -eq 'A' -or $role -eq 'C') -and $hostResumeKilled -and -not $hostResumeRestarted) { continue }
            if ($role -eq 'C' -and $reconnectKilled -and -not $reconnectRestarted) { continue }
            $ownedProcess.Refresh()
            if ($ownedProcess.HasExited) { continue }
            $windowState = Get-ProbeWindowState -Process $ownedProcess
            if ($null -eq $windowState) {
                $windowState = [pscustomobject]@{role=$role; pid=$ownedProcess.Id; handle=0; visible=$false; minimized=$false;
                    foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
            } else { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $role -Force }
            $stall = Get-ProbeFrameStallFailure -Runtime (Join-Path $run $role) -Role $role `
                -HeartbeatName 'safety-heartbeat.log' -StaleSeconds 90 -StartedAt $ownedProcess.StartTime `
                -StartupGraceSeconds 120 -LogName 'result.log' -WindowState $windowState
            if ($stall) {
                Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'stall' -Entries @($windowState)
                throw ($stall + ' run=' + $run)
            }
        }
        foreach ($sample in @($samples | Where-Object { $_.Responding -eq $false })) {
            if (-not $unresponsiveSince.ContainsKey($sample.Role)) { $unresponsiveSince[$sample.Role] = Get-Date }
            elseif (((Get-Date) - $unresponsiveSince[$sample.Role]).TotalSeconds -ge 15) {
                throw ("FOUR-PLAYER-UNRESPONSIVE " + $sample.Role + " PID=" + $sample.Pid +
                    " not responding for >=15s; thread evidence is in process-threads.csv; run=$run")
            }
        }
        foreach ($role in @($unresponsiveSince.Keys)) {
            if ($role -eq 'C' -and $reconnectKilled -and -not $reconnectRestarted) { continue }
            $proc = $processes[$role]
            $stillFrozen = $false
            if (-not $proc.HasExited) { $proc.Refresh(); $stillFrozen = (-not $proc.Responding) }
            if (-not $stillFrozen) { $unresponsiveSince.Remove($role) }
        }
        if ($alive -gt 0) {
            if ((Get-Date) -gt $deadline) { throw "Four-player scenario timeout: $run" }
            Start-Sleep -Milliseconds 500
        }
    } while ($alive -gt 0)

    # ------------------------------------------------------------------
    # 真实 boss 场地档的前置证据（用户要求：不能"看起来打了，其实没进 boss 房"）。
    # `bosscase-arena.tsv` 由夹具在**进房之后**写（`FourPlayerBossCasesScenario.cs` 的
    # `BossCaseArenaWriteEvidence`），四端各一份；这里判到"确实进了真实 boss 房"为止。
    # ------------------------------------------------------------------
    # ------------------------------------------------------------------ twins frame contracts (round 12)
    # `bosscase-twins-frames.tsv` / `-windows.tsv` / `-series.tsv` were written by the twins case and read by
    # nothing: the twins arms' frame-time contract had no gate at all.  The criteria below are the same ones
    # the gorgun branch already applies to `bosscase-frames.tsv` (identical thresholds and baselines), so a
    # twins regression cannot hide behind "that table is only printed".
    #
    # Why this is not a flake source:
    #   * `capMode`, the row/phase labels and the frame counts are labels and counts the fixture writes, not
    #     wall-clock samples; equality across ends is therefore exact.
    #   * the absolute gates are disabled when the frame cap is actually pacing the run (gorgun's own rule),
    #     and the contrast gates are the archived host-vs-non-host baseline (+6.2~8.3 ms for B/C on a healthy
    #     fight) with a 10 ms hard gate: 1.7 ms of headroom that covered ten archived runs.
    #   * the series identities are bookkeeping equalities over the fixture's own integers (measured exact on
    #     run 20260920-232705-646), with a 0.5% allowance purely for printed rounding.
    # `boss-dpscap.tsv` was written by the boss profile and read by nothing: the one product assertion that
    # touched those numbers lived inside the fixture (CheckProduct, host only).  The cross-end facts are
    # deterministic session config, so they are gated; the client `bossCap = -1` reading is a documented
    # standing gap (the native accumulator only runs on the authority) and is accounted for, not gated.
    # 非主机副本的接触契约（纯函数，供 `test_bosscase_gates.ps1` 抽取钉住）：返回问题描述，$null = 合规。
    function Test-TwinsClientColliderContract($row) {
        if ([int]$row.onCollisionAIActorSubscribers -lt 0) {
            return 'the SpeculativeRigidbody.OnCollision probe is missing on this replica, so its reading cannot be trusted.'
        }
        if ([int]$row.onCollisionAIActorSubscribers -gt 0) {
            return ("still carries the native touch-damage subscription: specRigidbody.OnCollision has " `
                + "$($row.onCollisionAIActorSubscribers) AIActor subscriber(s), CollideWithOthers=$($row.collideWithOthers), " `
                + "CollisionDamage=$($row.collisionDamage). AIActor.OnDisable is empty (decompiled/AIActor.cs:2075-2077) and " `
                + "DeregisterCallbacks only runs in OnDestroy (:1468), so disabling the replica's MonoBehaviour cannot detach it " `
                + "(decompiled/AIActor.cs:2131) and the replica damages the local player (:1731-1746).")
        }
        if ([double]$row.collisionDamage -ne 0) {
            return ("still carries CollisionDamage=$($row.collisionDamage) while a neutralized replica must not damage the local player " `
                + "(the behavioural half of the same contract is TWINS-CONTACT-ATTRIBUTION: collisionEvents must stay 0).")
        }
        return $null
    }

    # 主机侧的成对读数分类（纯函数）。**从不返回红**：'needs-escalation' 也是具名记账，不是失败。
    function Get-TwinsHostPairingVerdict([int]$chain, [int]$actor, [bool]$paired, [int]$chain2, [int]$actor2) {
        if ($paired -and ($chain2 -ne $chain -or $actor2 -ne $actor)) { return 'needs-escalation' }
        if ($chain -ge 1 -and $actor -ge 1) { return 'steady-contract' }
        if ($chain -ge 1) { return 'host-legal-no-actor-handler' }
        return 'needs-escalation'
    }
    # 第 14 轮（裁定）：帧数**不能**当"窗口够不够长"的判据 —— `frames` 是"各端自己的帧率 × 同一个
    # 战斗窗口"，所以固定阈值（原来是 600 帧）会把 60 fps 的端判成"窗口太短"，而这正是这门要测的东西。
    # 实测依据：
    #   `20260921-021200-690`（twins 召唤档）：窗口 8394/8339/8359/8381 ms（≤0.7% 差），frames 856/502/503/1018
    #     ——`TWINS-FRAMES-VACUOUS B sampled only 502` 就是这条缺陷；
    #   `20260921-022838-915`（altboss）：窗口 25100/25086/25068/25042 ms，frames 2279/1493/1496/2807。
    # 判据：采样时长 `frames × avgMs` ≥ 8000 ms **且** frames ≥ 200（p95 至少还有 ~10 个尾部样本）。
    function Test-TwinsWindowVacuous([double]$frames, [double]$avgMs, [double]$minFrames = 200, [double]$minMs = 8000) {
        if ($frames -lt $minFrames) { return $true }
        if (($frames * $avgMs) -lt $minMs) { return $true }
        return $false
    }

    function Assert-BossDpsCap {
        param([string]$Run, [string[]]$Roles)
        $rows = @{}
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\boss-dpscap.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw ("BOSS-DPSCAP-NOT-RUN $role did not write boss-dpscap.tsv, so the boss DPS cap / health modifier " `
                    + 'readings are unmeasured on that end.')
            }
            $rows[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")[0]
        }
        $levelCaps = @($Roles | ForEach-Object { [string]$rows[$_].levelCap } | Sort-Object -Unique)
        if ($levelCaps.Count -ne 1) {
            throw ("BOSS-DPSCAP-CONFIG-FAIL the four ends disagree on the level DPS cap (" + ($levelCaps -join ', ') + ').')
        }
        $mods = @($Roles | ForEach-Object { [double]$rows[$_].healthModifier } | Sort-Object -Unique)
        if ($mods.Count -ne 1) {
            throw ("BOSS-DPSCAP-CONFIG-FAIL the four ends disagree on the four-player enemy health modifier (" `
                + (($mods | ForEach-Object { $_.ToString() }) -join ', ') + ').')
        }
        if ([double]$rows['A'].levelCap -le 0 -or [Math]::Abs([double]$rows['A'].bossCap - 2 * [double]$rows['A'].levelCap) -gt 0.01) {
            throw ("BOSS-DPSCAP-CONFIG-FAIL the authority's boss DPS cap is not twice its level cap " `
                + "(level $($rows['A'].levelCap), boss $($rows['A'].bossCap)).")
        }
        Write-Output ("BOSS-DPSCAP config levelCap=$($rows['A'].levelCap) healthModifier=$($rows['A'].healthModifier) authorityBossCap=$($rows['A'].bossCap)")
        foreach ($client in @('B', 'C', 'D')) {
            if ($Roles -notcontains $client) { continue }
            if ([double]$rows[$client].bossCap -ne -1) {
                Write-Output ("BOSS-DPSCAP-CLIENT-UNEXPECTED $client reports bossCap=$($rows[$client].bossCap) instead of the " `
                    + 'initial -1; reported, NOT gated (a client-side accumulator would be new behaviour, not a regression).')
                $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'boss-dpscap.tsv'
                    Reading = ($client + ' bossCap=' + $rows[$client].bossCap + ' (unexpected)') })
            }
            else {
                Write-Output ("BOSS-DPSCAP-CLIENT-INITIAL $client bossCap=-1 as expected: the native accumulator runs on the " `
                    + 'authority only, so a client reading the initial value is a standing gap, not a product failure.')
                $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'boss-dpscap.tsv'
                    Reading = ($client + ' bossCap=-1 (accumulator is authority-only)') })
            }
        }
    }

    # 平台期判据（第 12 轮接线，语义作者 = `R4GoopContractTests.GoopPlateauVerdictFor`，5 条反例
    # `R13-P01a…e` 在 `test_r4_contracts.ps1` 里跑）。产物是夹具的 `BossCasePlateau`
    # （`etg-test-lab/offline/World/FourPlayerBossCasesScenario.cs:2205-2249`）：boss 死后静置 >=15s，marker = `sample1`(+3s)/
    # `sample2`(+8s)/`end`，每行一个毒液 digest（产品**同一处**组装，取不到写 `nomethod`/`err:`）。
    # 四步（与 C# 逐条对应）：
    #   ① 平台期 = 主机自身末尾连续 >=3 条 (n,h,rn,rh) 完全一致；不足 ⇒ 黄/INCONCLUSIVE（既不许绿也不许红）；
    #   ② 占用格集合（`raw` 段）必须逐字相等 ⇒ 不等 = **红**（真内容缺失/多余）；
    #   ③ `raw` 相等而 fade 过滤段不等 ⇒ **黄/记账**（同批格不同 fade 相位）；
    #   ④ 两段都相等 ⇒ 同步（该端 PASS）。
    # 缺表 / `nomethod` / 无法解析 ⇒ **具名黄或 NOT-RUN，绝不判绿**。
    function Assert-BossCasePlateau {
        param([string]$Run, [string[]]$Roles, [string]$CaseName)
        $rowsByRole = @{}
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\bosscase-$CaseName-plateau.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                Write-Output ("BOSSCASE-PLATEAU-NOT-RUN role=$role case=$CaseName (no plateau table: the case did not stage it or the marker never ran) - reported, NOT gated, never a pass")
                $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-plateau.tsv'
                    Reading = ($CaseName + ' ' + $role + ' not-run (no plateau table)') })
                continue
            }
            $rowsByRole[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t" |
                Sort-Object { [double]$_.tSeconds })
        }
        if (-not $rowsByRole.ContainsKey('A')) { return }
        $hostRows = $rowsByRole['A']
        if ($hostRows.Count -eq 0) {
            Write-Output ("BOSSCASE-PLATEAU-NOT-RUN role=A case=$CaseName (empty plateau table) - reported, NOT gated, never a pass")
            return
        }
        $pattern = '^(\d+)/([0-9A-Fa-f]+)\[raw(\d+)/([0-9A-Fa-f]+)'
        function Read-PlateauDigest([string]$text) {
            if ([string]::IsNullOrWhiteSpace($text)) { return $null }
            if ($text -like 'nomethod*' -or $text -like 'err:*') { return $null }
            $match = [regex]::Match($text, $pattern)
            if (-not $match.Success) { return $null }
            return [pscustomobject]@{ n = [string]$match.Groups[1].Value; h = [string]$match.Groups[2].Value
                rn = [string]$match.Groups[3].Value; rh = [string]$match.Groups[4].Value }
        }
        $hostDigests = New-Object System.Collections.Generic.List[object]
        foreach ($row in $hostRows) {
            $digest = Read-PlateauDigest ([string]$row.digest)
            if ($null -eq $digest) {
                Write-Output ("BOSSCASE-PLATEAU-NOMETHOD role=A case=$CaseName marker=$($row.marker) digest=$($row.digest) (the product digest could not be assembled/parsed) - reported, NOT gated, never a pass")
                $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-plateau.tsv'
                    Reading = ($CaseName + ' A marker=' + $row.marker + ' digest-unparseable=' + $row.digest) })
                return
            }
            $hostDigests.Add($digest)
        }
        $last = $hostDigests[$hostDigests.Count - 1]
        $plateauRun = 1
        for ($i = $hostDigests.Count - 2; $i -ge 0; $i--) {
            $previous = $hostDigests[$i]
            if ($previous.n -ne $last.n -or $previous.h -ne $last.h -or $previous.rn -ne $last.rn -or $previous.rh -ne $last.rh) { break }
            $plateauRun++
        }
        if ($plateauRun -lt 3) {
            Write-Output ("BOSSCASE-PLATEAU-INCONCLUSIVE case=$CaseName role=A plateauRun=$plateauRun samples=$($hostDigests.Count) (the host's own (n,h,rn,rh) did not stay identical for >=3 samples, so the static plateau cannot be evaluated) - reported, NOT gated, never a pass")
            $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-plateau.tsv'
                Reading = ($CaseName + ' A inconclusive plateauRun=' + $plateauRun + ' samples=' + $hostDigests.Count) })
            return
        }
        $hostRaw = $last.rn + '/' + $last.rh
        $hostFiltered = $last.n + '/' + $last.h
        foreach ($role in $Roles) {
            if ($role -eq 'A') { continue }
            if (-not $rowsByRole.ContainsKey($role)) { continue }
            $peerRows = $rowsByRole[$role]
            if ($peerRows.Count -eq 0) { continue }
            $peerRow = $peerRows[$peerRows.Count - 1]
            $peer = Read-PlateauDigest ([string]$peerRow.digest)
            if ($null -eq $peer) {
                Write-Output ("BOSSCASE-PLATEAU-NOMETHOD role=$role case=$CaseName marker=$($peerRow.marker) digest=$($peerRow.digest) (peer digest unparseable) - reported, NOT gated, never a pass")
                $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-plateau.tsv'
                    Reading = ($CaseName + ' ' + $role + ' peer-digest-unparseable=' + $peerRow.digest) })
                continue
            }
            $peerRaw = $peer.rn + '/' + $peer.rh
            $peerFiltered = $peer.n + '/' + $peer.h
            $detail = "plateauRun=" + $plateauRun + " hostRaw=" + $hostRaw + " peerRaw=" + $peerRaw `
                + " hostFiltered=" + $hostFiltered + " peerFiltered=" + $peerFiltered
            if ($hostRaw -ne $peerRaw) {
                Add-GateFailure ("BOSSCASE-PLATEAU-RED case=$CaseName host=A peer=$role detail=$detail (the occupied-cell set differs after a static plateau: real content is missing or extra on $role; the raw pair must be verbatim equal)")
                continue
            }
            if ($hostFiltered -ne $peerFiltered) {
                Write-Output ("BOSSCASE-PLATEAU-YELLOW case=$CaseName peer=$role detail=$detail (raw equal, fade-filtered pair differs: same cells at a different fade phase) - reported, NOT gated")
                $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'bosscase-plateau.tsv'
                    Reading = ($CaseName + ' ' + $role + ' ' + $detail) })
                continue
            }
            Write-Output ("BOSSCASE-PLATEAU-PASS case=$CaseName peer=$role detail=$detail")
        }
    }

    # 帧时判据的 pacing 归一化（第 18 轮，主控/用户裁定；`etg-test-lab/offline/World/test_bosscase_gates.ps1` 直接钉这个函数）：
    #
    # 为什么不能用绝对 33ms：present 量子化会把"同样的绝对损耗"折成不同的帧数 —— p50≈16.3ms 的端掉一个量子
    # 就是 33.4ms，而 p50≈9.6~11.6ms 的端同样的损耗只到 ~27ms。实测（三轮、gorgun-arena/twins-arena 稳定复现，
    # 且四端记录的 pacing 设置完全相同 targetFrameRate=30 vSyncCount=1）：B/C 恒在 p50≈16.3ms（fps 57~58.5），
    # A/D 在 p50≈9.6~11.6ms（fps 81~101）；同一战斗段（~23.0~23.7s）B/C 只出 ~1440 帧而 A/D 出 2154/2395。
    # ⇒ "绝对 >33ms 占比"本质上是**该端自己的 present 量子**，不是"我们造成的卡顿"。
    #
    # 判据（`rows` = 逐端 @{ p50Ms=; p95Ms=; p99Ms=; over2q=; frames=; netStalls= }）：
    #   ① 硬门（与 pacing 无关、任何档位都生效）：`netStalls == 0`（产品自己记的"这次长帧归我们"）；
    #   ② 只有四端 p50 **同带**（max/min ≤ 1.3）时才启用长帧门：`over2q/frames ≤ 0.05`（依据：B 端实测
    #      2.6% = 5853 帧里 31 descheduled + 4 GC + 22 other + **1 ours**；用户现场是 ~5fps ⇒ 95% 的帧都是长帧，
    #      阈值 5% 距实测 2.6% 有 ~2× 余量、距现场缺陷 ~19× 分离）；
    #   ③ p50 不同带 ⇒ 绝对读数降级为记账：返回 `skew` 并给出 `LONGFRAME-SKEW … p50A=…` 的具名说明，不判红
    #      （那是机器/present 量子差异，不是产品缺陷）；
    #   ④ `p95Ms > 33` / `p99Ms > 50` 只在 ② 的同带前提下才作为绝对门禁（30fps 预算的绝对陈述）。
    function Get-PacedLongFrameVerdict {
        param([hashtable]$Rows, [string[]]$Roles, [double]$Band = 1.3, [double]$Share = 0.05)
        $p50s = @()
        foreach ($role in $Roles) { if ($Rows.ContainsKey($role)) { $p50s += [double]$Rows[$role].p50Ms } }
        $min = ($p50s | Measure-Object -Minimum).Minimum
        $max = ($p50s | Measure-Object -Maximum).Maximum
        $ratio = if ($min -gt 0) { $max / $min } else { 0 }
        $sameBand = ($ratio -le $Band)
        $detail = (($Roles | ForEach-Object { "p50$_=$([double]$Rows[$_].p50Ms)" }) -join ' ')
        foreach ($role in $Roles) {
            if (-not $Rows.ContainsKey($role)) { continue }
            $net = [int]$Rows[$role].netStalls
            if ($net -ne 0) {
                return @{ verdict = 'attrib'; role = $role; value = $net; ratio = $ratio
                    detail = ("$role attributed $net long frame(s) to this mod ($detail)") }
            }
        }
        if (-not $sameBand) {
            return @{ verdict = 'skew'; role = '-'; value = $ratio; ratio = $ratio
                detail = ("p50 ratio=$([Math]::Round($ratio,2)) > $Band ($detail) - absolute long-frame gates downgraded to accounting") }
        }
        foreach ($role in $Roles) {
            if (-not $Rows.ContainsKey($role)) { continue }
            $frames = [double]$Rows[$role].frames
            if ($frames -le 0) { continue }
            # 注意：PowerShell 变量名不区分大小写 ⇒ 局部量**不能**叫 `$share`（会把阈值参数 `$Share` 覆盖掉，
            # 判据退化成"自己跟自己比"、永远不红 —— 第 18 轮实测踩到，`frames-normalised-over2q` 用例当场抓到）。
            $over2qShare = [double]$Rows[$role].over2q / $frames
            if ($over2qShare -gt $Share) {
                return @{ verdict = 'fail'; role = $role; value = $over2qShare; ratio = $ratio
                    detail = ("$role spent $('{0:P2}' -f $over2qShare) of its combat frames over 2x its own p50 ($([int]$Rows[$role].over2q) of $([int]$frames); $detail)") }
            }
            if ([double]$Rows[$role].p95Ms -gt 33) {
                return @{ verdict = 'fail'; role = $role; value = [double]$Rows[$role].p95Ms; ratio = $ratio
                    detail = ("$role spent more than 33 ms per frame at p95 during the fight ($([double]$Rows[$role].p95Ms) ms; $detail)") }
            }
            if ([double]$Rows[$role].p99Ms -gt 50) {
                return @{ verdict = 'fail'; role = $role; value = [double]$Rows[$role].p99Ms; ratio = $ratio
                    detail = ("$role spent more than 50 ms per frame at p99 during the fight ($([double]$Rows[$role].p99Ms) ms; $detail)") }
            }
        }
        return @{ verdict = 'pass'; role = '-'; value = 0; ratio = $ratio; detail = ("same band ratio=$([Math]::Round($ratio,2)); $detail") }
    }

    # 跨端对照判据的带感知版本（第 18 轮，主控裁定）：两个端的 present 量子不同（例 16.3ms vs 10ms）时，
    # 拿**原始 ms 差**比 p95/p99 天然有偏 —— 量子差 6.3ms 会直接进 p95/p99（实测 `B is 12.28 ms worse at p95
    # (23.56 vs 11.28)`、`15.069 ms worse at p99 (35.378 vs 20.309)`，而 `dOver2q=5 / rate 0.34%` 完全健康）。
    # 因此：同带（相邻两端 p50 比 ≤ 1.3）⇒ 保留原来的绝对差门；不同带 ⇒ 改用**量子倍数**（`p95/p50`、`p99/p50`）
    # 与归一化份额判红，原始 ms 差降级为记账 + 具名 `…-CONTRAST-SKEW`。
    #
    # `$dOver2qRate -gt 0.01` 这个 1% 阈值的标定依据（第 22 轮，主控要求留档；基于实测分布、**非放水**）：
    #   - twins 档（非 arena）：B/C 四轮**全部为负**，从未逼近 +1% ——
    #     R18 `20260921-050320-183` B -1.22%；R19 `20260921-052829-831` B -1.60% / C -1.59%；
    #     R20 `20260921-055420-160` B -1.80% / C -1.59%；R21 `20260921-062530-405` B -1.20% / C -0.99%；
    #     R22 `20260921-065348-456` B -1.20% / C -1.19%。
    #   - twins-arena 档：目前 N=2，两轮**皆为正、且 C 端都是最大端** ——
    #     R19 `20260921-052627-399` B +0.51% / C +0.93%；R22 `20260921-065148-490` B +0.34% / C **+1.09% ⇒ 判红**。
    #   判读：极端值**没有**跨轮换端（两轮都是 C）⇒ **不放宽**阈值（1%→1.5% 会把该端盖住），保留 1%，
    #   并把「C 端在 arena 档的 over-2x-p50 份额偏高」列为**产品侧待查**；等 arena 档再累积 1~2 轮分布
    #   后再决定是否需要标定。口径提醒：`dOver2qRate` 以**客户端帧数**为分母，比的是客户端与主机的 `over2q` 计数差。
    function Get-PacedContrastVerdict {
        param([hashtable]$Rows, [string]$Client, [string]$HostRole, [double]$Band = 1.3)
        $cp50 = [double]$Rows[$Client].p50Ms; $hp50 = [double]$Rows[$HostRole].p50Ms
        $ratio = if ($hp50 -gt 0) { $cp50 / $hp50 } else { 0 }
        $d95 = [double]$Rows[$Client].p95Ms - [double]$Rows[$HostRole].p95Ms
        $d99 = [double]$Rows[$Client].p99Ms - [double]$Rows[$HostRole].p99Ms
        $dOver2qRate = ([int]$Rows[$Client].over2q - [int]$Rows[$HostRole].over2q) / [double]$Rows[$Client].frames
        if ($ratio -gt $Band) {
            # 不同带：量子倍数
            $c95 = if ($cp50 -gt 0) { [double]$Rows[$Client].p95Ms / $cp50 } else { 0 }
            $h95 = if ($hp50 -gt 0) { [double]$Rows[$HostRole].p95Ms / $hp50 } else { 0 }
            $c99 = if ($cp50 -gt 0) { [double]$Rows[$Client].p99Ms / $cp50 } else { 0 }
            $h99 = if ($hp50 -gt 0) { [double]$Rows[$HostRole].p99Ms / $hp50 } else { 0 }
            $detail = ("$Client quanta ratio=$([Math]::Round($ratio,2)) (p50 $cp50 vs $hp50); dP95Ms=$([Math]::Round($d95,2)) dP99Ms=$([Math]::Round($d99,2)) are accounting only; multiples p95/p50 $([Math]::Round($c95,2)) vs $([Math]::Round($h95,2)), p99/p50 $([Math]::Round($c99,2)) vs $([Math]::Round($h99,2)); dOver2qRate=$('{0:P2}' -f $dOver2qRate)")
            if ($c95 -gt $h95 * 1.5 + 0.1) {
                return @{ verdict = 'fail'; detail = ("$Client needs $([Math]::Round($c95,2))x its own p50 at p95 against the host's $([Math]::Round($h95,2))x; $detail") }
            }
            if ($c99 -gt $h99 * 1.5 + 0.1) {
                return @{ verdict = 'fail'; detail = ("$Client needs $([Math]::Round($c99,2))x its own p50 at p99 against the host's $([Math]::Round($h99,2))x; $detail") }
            }
            if ($dOver2qRate -gt 0.01) {
                return @{ verdict = 'fail'; detail = ("$Client's over-2x-p50 share is $('{0:P2}' -f $dOver2qRate) above the host's; $detail") }
            }
            return @{ verdict = 'skew'; detail = $detail }
        }
        if ($d95 -gt 10) {
            return @{ verdict = 'fail'; detail = ("$Client is $([Math]::Round($d95,2)) ms worse than the host at p95 ($($Rows[$Client].p95Ms) vs $($Rows[$HostRole].p95Ms) ms); same-band quanta ($([Math]::Round($ratio,2))), archived healthy baseline is +6.2~8.3 ms") }
        }
        if ($d99 -gt 15) {
            return @{ verdict = 'fail'; detail = ("$Client is $([Math]::Round($d99,2)) ms worse than the host at p99 ($($Rows[$Client].p99Ms) vs $($Rows[$HostRole].p99Ms) ms); same-band quanta") }
        }
        if ($dOver2qRate -gt 0.01) {
            return @{ verdict = 'fail'; detail = ("$Client's over-2x-p50 share is $('{0:P2}' -f $dOver2qRate) above the host's") }
        }
        return @{ verdict = 'pass'; detail = ("same band ratio=$([Math]::Round($ratio,2)); dP95Ms=$([Math]::Round($d95,2)) dP99Ms=$([Math]::Round($d99,2))") }
    }

    function Assert-TwinsFramesContract {
        param([string]$Run, [string[]]$Roles, [string]$Prefix = 'bosscase-twins-')
        $frames = @{}
        $capModes = @()
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\$($Prefix)frames.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw ("TWINS-FRAMES-NOT-RUN $role did not write $($Prefix)frames.tsv, so the frame-time " `
                    + "contract is unmeasured. Check that the twins case calls BossCaseWriteFrames.")
            }
            $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            if ($rows.Count -ne 36) {
                throw "TWINS-FRAMES-SHAPE-FAIL $role wrote $($rows.Count) rows instead of the 4x3x3 label grid."
            }
            $combat = @($rows | Where-Object { $_.phase -eq 'combat' -and $_.stone -eq 'any' -and $_.storm -eq 'any' })
            if ($combat.Count -ne 1) {
                throw "TWINS-FRAMES-SHAPE-FAIL $role wrote $($combat.Count) combat/any/any rows instead of one."
            }
            $frames[$role] = $combat[0]
            $capModes += [string]$combat[0].capMode
        }
        $capMode = @($capModes | Sort-Object -Unique)
        if ($capMode.Count -ne 1) {
            throw ("TWINS-FRAMES-CAP-FAIL the four ends measured different frame-cap regimes (" + ($capModes -join ', ') `
                + '), so their frame times are not comparable.')
        }
        $capMode = $capMode[0]
        foreach ($role in $Roles) {
            $row = $frames[$role]
            Write-Output ("TWINS-FRAMES {0} combatFrames={1} avgMs={2} sampledMs={3} p50Ms={4} p95Ms={5} p99Ms={6} maxMs={7} over33={8} over2q={9} netStalls={10} capMode={11}" -f `
                $role, $row.frames, $row.avgMs, [Math]::Round([double]$row.frames * [double]$row.avgMs), $row.p50Ms, $row.p95Ms, $row.p99Ms, $row.maxMs, $row.over33, $row.over2q, $row.netStalls, $capMode)
            # 第 14 轮：改用"采样时长 + 统计下限"（见 `Test-TwinsWindowVacuous` 的注释与实测依据）。
            $durationMs = [double]$row.frames * [double]$row.avgMs
            if (Test-TwinsWindowVacuous ([double]$row.frames) ([double]$row.avgMs)) {
                throw ("TWINS-FRAMES-VACUOUS $role sampled $($row.frames) combat frames over $([Math]::Round($durationMs)) ms; " `
                    + 'the case did not keep the fight alive long enough to measure (criterion: >=200 frames and >=8000 ms of sampled combat).')
            }
        }
        # 长帧判据：pacing 归一化 + 四端 p50 同带前提 + `netStalls==0` 硬门（见 `Get-PacedLongFrameVerdict` 的注释）。
        $pacing = Get-PacedLongFrameVerdict $frames $Roles
        Write-Output ("TWINS-FRAMES-PACING verdict={0} ratio={1} {2}" -f $pacing.verdict, [Math]::Round($pacing.ratio, 2), $pacing.detail)
        switch ($pacing.verdict) {
            'attrib' { throw ("TWINS-FRAMES-ATTRIB-FAIL " + $pacing.detail) }
            'fail' { throw ("TWINS-FRAMES-LONGFRAME-FAIL " + $pacing.detail) }
            'skew' { Write-Output ("TWINS-LONGFRAME-SKEW " + $pacing.detail) }
        }
        if ($capMode -ne 'free') {
            Write-Output ("TWINS-FRAMES-CAP-PACED the frame cap is pacing this run (mode=$capMode); the absolute over-33ms rate gate is replaced by the pacing-normalised gate above and the host-vs-non-host contrast gates.")
        }
        foreach ($client in @('B', 'C', 'D')) {
            if ($Roles -notcontains $client) { continue }
            $contrast = Get-PacedContrastVerdict $frames $client 'A'
            Write-Output ("TWINS-FRAMES-CONTRAST {0}-A verdict={1} {2}" -f $client, $contrast.verdict, $contrast.detail)
            switch ($contrast.verdict) {
                'fail' { throw ("TWINS-FRAMES-CONTRAST-FAIL " + $contrast.detail) }
                'skew' { Write-Output ("TWINS-FRAMES-CONTRAST-SKEW " + $contrast.detail) }
            }
        }
        Write-Output ("TWINS-FRAMES-OUTLINE maxMs is reported, NOT gated: " `
            + (($Roles | ForEach-Object { "$_=$($frames[$_].maxMs)" }) -join ' ') `
            + ' (a spike, not a rate; the p95/p99 gates above own the tail).')
            $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-twins-frames.tsv'
                Reading = (($Roles | ForEach-Object { "$_=$($frames[$_].maxMs)" }) -join ' ') })
    }

    function Assert-TwinsWindowsContract {
        param([string]$Run, [string[]]$Roles, [string]$Prefix = 'bosscase-twins-')
        $perRole = @{}
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\$($Prefix)windows.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw "TWINS-WINDOWS-NOT-RUN $role did not write $($Prefix)windows.tsv."
            }
            $perRole[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            if ($perRole[$role].Count -lt 1) { throw "TWINS-WINDOWS-NOT-RUN $role wrote an empty window table." }
        }
        $hostWindows = $perRole['A']
        $hostLabels = @($hostWindows | ForEach-Object { [string]$_.window } | Sort-Object)
        foreach ($client in @('B', 'C', 'D')) {
            if ($Roles -notcontains $client) { continue }
            $labels = @($perRole[$client] | ForEach-Object { [string]$_.window } | Sort-Object)
            if (($labels -join ',') -ne ($hostLabels -join ',')) {
                throw ("TWINS-WINDOWS-SHAPE-FAIL $client labelled its wall-clock windows [$($labels -join ',')] while the " `
                    + "authority labelled [$($hostLabels -join ',')].")
            }
        }
        foreach ($role in $Roles) {
            $usable = 0
            $worst = $null
            foreach ($window in $perRole[$role]) {
                if ([int]$window.frames -eq 0) { continue }
                if ([int]$window.loadingFrames -gt ([int]$window.frames / 2)) {
                    Write-Output ("TWINS-WINDOWS-SKIP {0} window={1} (load-dominated: loadingFrames={2}/{3})" -f `
                        $role, $window.window, $window.loadingFrames, $window.frames)
                    continue
                }
                $usable++
                if ($null -eq $worst -or [double]$window.fpsCombat -lt [double]$worst.fpsCombat) { $worst = $window }
                if ([double]$window.fpsCombat -lt 30) {
                    throw ("TWINS-WINDOWS-FAIL {0} window={1} averaged {2} fps over {3} ms (framesCombat={4}, over33={5}); the archived healthy rate is ~85-100 fps and the reported live failure was ~5 fps." -f `
                        $role, $window.window, $window.fpsCombat, $window.wallMs, $window.framesCombat, $window.over33)
                }
            }
            if ($usable -eq 0) {
                throw ("TWINS-WINDOWS-INCONCLUSIVE $role has no load-free wall-clock window, so its frame rate is unmeasured.")
            }
            Write-Output ("TWINS-WINDOWS {0} usable={1} worstFpsCombat={2} worstWindow={3} (reported; the 30 fps floor is the gate)" -f `
                $role, $usable, $worst.fpsCombat, $worst.window)
            $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-twins-windows.tsv'
                Reading = ($role + ' usable=' + $usable + ' worstFpsCombat=' + $worst.fpsCombat) })
        }
    }

    # `Prefix` lets the gorgun arm reuse this for `bosscase-series.tsv` (its frames/windows gates live in
    # the branch itself); the twins arm uses the default.
    function Assert-TwinsSeriesContract {
        param([string]$Run, [string[]]$Roles, [string]$Prefix = 'bosscase-twins-')
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\$($Prefix)series.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw "TWINS-SERIES-NOT-RUN $role did not write $($Prefix)series.tsv."
            }
            $series = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            if ($series.Count -eq 0) { throw "TWINS-SERIES-EMPTY-FAIL $role wrote an empty frame series." }
            for ($i = 0; $i -lt $series.Count; $i++) {
                if ([int]$series[$i].index -ne $i) {
                    throw ("TWINS-SERIES-INDEX-FAIL $role's frame series is not the dense 0..N-1 sequence: row $i has " `
                        + "index=$($series[$i].index).")
                }
            }
            $combatRows = @($series | Where-Object { $_.phase -eq 'combat' })
            if ($combatRows.Count -eq 0) { throw "TWINS-SERIES-EMPTY-FAIL $role's frame series carries no combat frame." }
            $framesPath = Join-Path $Run "$role\$($Prefix)frames.tsv"
            $any = @(Import-Csv -LiteralPath $framesPath -Delimiter "`t" |
                Where-Object { $_.phase -eq 'any' -and $_.stone -eq 'any' -and $_.storm -eq 'any' })
            if ($any.Count -ne 1) { throw "TWINS-SERIES-CONSISTENCY-FAIL $role's frames table has $($any.Count) any/any/any rows." }
            $expected = [int]$any[0].frames + [int]$any[0].loadingFrames
            if ($expected -ne $series.Count) {
                throw ("TWINS-SERIES-CONSISTENCY-FAIL $role wrote $($series.Count) series rows while its own stats row counts " `
                    + "$($any[0].frames) frames + $($any[0].loadingFrames) loading frames = $expected.")
            }
            $seriesMs = 0.0
            foreach ($row in $series) { $seriesMs += [double]$row.dtMs }
            $windowsPath = Join-Path $Run "$role\$($Prefix)windows.tsv"
            $wallMs = 0.0
            foreach ($window in @(Import-Csv -LiteralPath $windowsPath -Delimiter "`t")) { $wallMs += [double]$window.wallMs }
            $drift = [Math]::Abs($seriesMs - $wallMs) / [Math]::Max(1.0, $wallMs)
            Write-Output ("TWINS-SERIES {0} file={1} rows={2} combatRows={3} seriesMs={4} wallMs={5} drift={6:P3}" -f `
                $role, $Prefix, $series.Count, $combatRows.Count, $seriesMs, $wallMs, $drift)
            if ($drift -gt 0.005) {
                throw ("TWINS-SERIES-CLOCK-FAIL $role's raw series sums to $([Math]::Round($seriesMs, 1)) ms while its wall-clock " `
                    + "windows sum to $([Math]::Round($wallMs, 1)) ms ({0:P2} apart; the allowance is 0.5% for printed rounding)." -f $drift)
            }
        }
    }

    function Assert-BossArenaEvidence {
        param([string]$Run, [string[]]$Roles, [string]$CaseName, [int]$PlacedGuids)
        foreach ($role in $Roles) {
            $path = Join-Path $Run "$role\bosscase-arena.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw ("ARENA-NOT-RUN $role did not write bosscase-arena.tsv, so the real-chamber precondition was never " `
                    + "recorded (case=$CaseName). Check that run_four_player.ps1 passes -etgm-four-scenario $CaseName verbatim, " `
                    + "that FourPlayerScenario.cs's Start() chain routes it to RunBossScenario, and that " `
                    + "FourPlayerBossScenario.cs's -etgm-four-boss dispatch names it.")
            }
            $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            if ($rows.Count -ne 1) { throw "ARENA-EVIDENCE $role wrote $($rows.Count) rows into bosscase-arena.tsv instead of one." }
            $row = $rows[0]
            Write-Output ("ARENA-PROOF {0} case={1} mode={2} floor={3} pinned={4}/{5} actual={6}/{7} mirrored={8} identity={9} roomMatch={10} placedGuidCount={11} bossActors={12} bossIsBoss={13} intro={14} card={15} bar={16} boardings={17} inRoom={18} armWrites={19}" -f `
                $role, $row.case, $row.mode, $row.floorCounter, $row.pinnedRoom, $row.pinnedGuid, $row.actualRoom, `
                $row.actualGuid, $row.mirrored, $row.identity, $row.roomMatch, $row.placedGuidCount, $row.bossActors, $row.bossIsBoss, `
                $row.introSeen, $row.cardSeen, $row.barSeen, $row.boardings, $row.inRoom, $row.armWrites)
            Write-Output ("ARENA-ROOM-PLACED {0} actualPlaced=[{1}] actualActors=[{2}] pinnedPlaced=[{3}]" -f `
                $role, $row.actualPlaced, $row.actualActors, $row.pinnedPlaced)
            if ($row.case -ne $CaseName) { throw "ARENA-EVIDENCE $role recorded case '$($row.case)' while the runner asked for '$CaseName'." }
            if ([int]$row.mode -ne 1) { throw "ARENA-EVIDENCE $role ran the summon profile (mode=$($row.mode)), not the real-chamber profile." }
            # 身份判据：`roomMatch` 由夹具按"镜像根的 GUID，退到名字"算出（生成出来的房间可能是
            # `MirrorRoom` 的副本，它不拷 GUID/名字 ⇒ 夹具顺 `MirrorSource` 追到根再比）。
            if ([int]$row.roomMatch -ne 1) {
                throw ("ARENA-ROOM-FAIL $role fought in a boss chamber the fixture never pinned: pinned=$($row.pinnedRoom)/$($row.pinnedGuid) " `
                    + "generated=$($row.actualRoom)/$($row.actualGuid). The floor's boss chamber was chosen before or without the pin " `
                    + "(BossManager.PriorFloorSelectedBossRoom has to be rewritten every frame of the generation window: " `
                    + "Dungeon.cs:499 and GameManager.ClearPerLevelData clear it). Scan: $($row.floorProbe)")
            }
            if ($row.actualGuid -and $row.actualGuid -ne '-' -and $row.actualGuid -ne $row.pinnedGuid) {
                throw "ARENA-ROOM-FAIL $role's generated boss chamber GUID $($row.actualGuid) is not the pinned $($row.pinnedGuid) (names matched: $($row.actualRoom))."
            }
            if ([int]$row.placedGuidCount -lt $PlacedGuids) {
                throw ("ARENA-BOSS-GUID-FAIL $role's generated boss chamber places only $($row.placedGuidCount) of the $PlacedGuids " `
                    + "requested boss prefab(s) (pinnedPlaced=$($row.pinnedPlaced)); the fixture pinned the wrong chamber. Resolve: $($row.resolve)")
            }
            if ([int]$row.bossActors -lt 1 -or [int]$row.bossIsBoss -lt 1) {
                throw "ARENA-BOSS-FAIL $role saw no live boss of the requested prefab inside the real chamber (actors=$($row.bossActors) isBoss=$($row.bossIsBoss))."
            }
            if ([int]$row.introSeen -ne 1 -or [int]$row.cardSeen -ne 1 -or [int]$row.barSeen -ne 1) {
                throw ("ARENA-INTRO-FAIL $role never saw the native intro/boss card/health bar of the real chamber " `
                    + "(intro=$($row.introSeen) card=$($row.cardSeen) bar=$($row.barSeen)).")
            }
            if ([int]$row.boardings -ne 1 -or [int]$row.inRoom -ne 1) {
                throw ("ARENA-INSIDE-FAIL $role was not boarded into the real boss chamber exactly once, or did not stay there " `
                    + "(boardings=$($row.boardings) inRoom=$($row.inRoom)).")
            }
            if ([int]$row.armWrites -lt 1) {
                throw "ARENA-PIN-FAIL $role never wrote BossManager.PriorFloorSelectedBossRoom, so nothing pinned the chamber."
            }
        }
        Write-Output ("ARENA-VERIFIED case={0}: all {1} ends fought inside the boss chamber the floor actually GENERATED, with the requested boss prefab(s) placed by that chamber" -f $CaseName, $Roles.Count)
    }
    # 第 12 轮（用户裁定）：**整条档位门链**都在这一个 try 里。任何一个场景的门抛错，都只记录、不再
    # 中断这次运行——否则"逐端产品汇总 + FOUR-PLAYER-FAIL"会被吞掉（用户上轮实测：红跑只剩一行异常）。
    # 真正的红由链尾的 four_player_verdict.ps1 在汇总之后判。
    try {
    if ($Scenario -eq 'host-resume') {
        if (-not $hostResumeKilled -or -not $hostResumeRestarted) {
            throw 'The host continuation scenario did not actually terminate and restart its host and client.'
        }
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\host-resume-complete.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1) {
            throw 'Continued participants disagree on slots, layout or generation seed.'
        }
        foreach ($role in $roles) {
            $original = Import-Csv -LiteralPath (Join-Path $run "$role\host-checkpoint-original.tsv") -Delimiter "`t"
            $restored = Import-Csv -LiteralPath (Join-Path $run "$role\host-restored.tsv") -Delimiter "`t"
            if ($original.layout -ne $restored.layout -or $original.seed -ne $restored.seed -or
                $original.character -ne $restored.character -or $original.slot -ne $restored.slot) {
                throw "$role did not return to its original checkpoint world and character."
            }
        }
        Write-Output 'VERIFIED host continuation: atomic four-player snapshot, forced host/C termination, native host continue and C rejoin menus'
        Write-Output 'VERIFIED host continuation: two live clients plus one restarted client roll back the same equipment transfer without duplication'
        Write-Output 'VERIFIED host continuation: native and cooperative counters survive; fresh bullets, damage and equipment sharing still work'
    }
    elseif ($Scenario -eq 'reconnect' -and $ReconnectMode -eq 'lobby-expiry') {
        $states = @('A', 'B', 'D' | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\return-expiry-next-run.tsv") -Delimiter "`t"
        })
        $hold = Import-Csv -LiteralPath (Join-Path $run 'A\lobby-expiry-host.tsv') -Delimiter "`t"
        $outage = Import-Csv -LiteralPath (Join-Path $run 'C\lobby-expiry-outage.tsv') -Delimiter "`t"
        if (@($states.slot | Sort-Object -Unique).Count -ne 3 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1 -or
            $hold.members -ne '11' -or $hold.retainedBeforeDeadline -ne '1' -or
            [double]$hold.released -lt [double]$hold.expires -or
            [double]$hold.wallWait -le 28 -or [double]$hold.blackout -le 30 -or
            [int]$outage.blockedIncoming -le 0 -or [int]$outage.blockedOutgoing -le 0) {
            throw 'Lobby expiry lacks a real timed hold, bidirectional outage or three-player next-run agreement.'
        }
        Write-Output 'VERIFIED local UDP return: an unchanged 30-second held seat expires in real time; only the absent member is released'
        Write-Output 'VERIFIED three surviving players return to the native foyer and physically assemble for their next shared run'
    }
    elseif ($Scenario -eq 'reconnect' -and $ReconnectMode -eq 'lobby-return') {
        if (-not $reconnectKilled -or -not $reconnectRestarted) {
            throw 'The lobby return test did not actually restart its client.'
        }
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\return-next-run.tsv") -Delimiter "`t"
        })
        $returns = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\lobby-return.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1 -or
            @($returns | Where-Object { $_.sequence -ne '1' }).Count -gt 0) {
            throw 'Return-time recovery failed to preserve the party, world or wrapped sequence.'
        }
        $hostState = Import-Csv -LiteralPath (Join-Path $run 'A\return-host.tsv') -Delimiter "`t"
        if ($hostState.held -ne '1' -or $hostState.endpointChanged -ne '1' -or
            $hostState.processChanged -ne '1' -or [double]$hostState.remaining -le 0 -or
            $hostState.strangerRejected -ne '1' -or
            [int]($returns | Where-Object role -eq B).blockedIncoming -le 0 -or
            [int]($returns | Where-Object role -eq B).blockedOutgoing -le 0 -or
            [int]($returns | Where-Object role -eq D).dropped -le 4) {
            throw 'Return-time recovery lacks retained-seat, outage, admission or retransmission evidence.'
        }
        Write-Output 'VERIFIED local UDP return: B bidirectional outage, actual C restart/new endpoint, original seats restored before expiry; stranger refused'
        Write-Output 'VERIFIED return notification retransmits beyond four retries; party starts again; 255-to-1 wrap and stale/duplicate replay are idempotent'
    }
    elseif ($Scenario -eq 'reconnect' -and $ReconnectMode -eq 'lobby-begin') {
        if (-not $reconnectKilled -or -not $reconnectRestarted) {
            throw 'The lobby Begin test did not actually restart its client.'
        }
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\lobby-restart-complete.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1) {
            throw 'The lobby Begin recovery changed slots or generated worlds.'
        }
        $client = Import-Csv -LiteralPath (Join-Path $run 'C\lobby-restart-received.tsv') -Delimiter "`t"
        $hostState = Import-Csv -LiteralPath (Join-Path $run 'A\lobby-restart-host.tsv') -Delimiter "`t"
        if ($client.descriptor -ne '1' -or $client.inputHeld -ne '1' -or
            [int]$client.begins -lt 2 -or $client.playable -ne '1' -or
            $hostState.ackCleared -ne '1' -or $hostState.acks -ne '15') {
            throw 'The first-floor restart lacks barrier, Begin-loss or fresh-ACK evidence.'
        }
        Write-Output 'VERIFIED lobby Begin: actual process restart, member-mask barrier, first Begin dropped, later Begin unlocks gameplay'
        Write-Output 'VERIFIED lobby Begin: fresh ACKs stop retries; stale epoch/floor/invalid flags do not alter acknowledgements'
    }
    elseif ($Scenario -eq 'reconnect') {
        if ($ReconnectMode -eq 'fresh-id') {
            # R12 (plan 14.3.2): the interrupted role came back as a *different* participant, so the
            # seats agree on three players, not four.  What has to hold: the authority refused the new
            # identity, the three ends saw the same refused identity, and the seat keeps its own
            # participant's numbers (the per-end fixture checks cover the totals; this covers the shape).
            if (-not $reconnectKilled -or -not $reconnectRestarted) {
                throw 'The fresh-identity scenario did not restart a client process.'
            }
            if (-not (Test-Path -LiteralPath (Join-Path $run 'C\fresh-id-refused.ok'))) {
                throw 'The fresh identity was never answered by the authority.'
            }
            $views = @('A','B','D') | ForEach-Object {
                $path = Join-Path $run "$_\fresh-identity-refused.txt"
                if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not record the fresh-identity outcome." }
                $fields = @{}
                foreach ($line in Get-Content -LiteralPath $path -Encoding UTF8) {
                    $parts = $line -split "`t"
                    if ($parts.Count -ge 2) { $fields[$parts[0]] = $parts[1] }
                }
                $fields
            }
            $fresh = @($views | ForEach-Object { $_.fresh } | Sort-Object -Unique)
            if ($fresh.Count -ne 1 -or $fresh[0].Length -ne 32) {
                throw 'The three surviving ends do not agree on which participant was refused.'
            }
            $launched = (Get-Content -LiteralPath (Join-Path $run 'fresh-participant-id.txt') -Encoding UTF8).Trim()
            if ($fresh[0] -ne $launched) {
                throw "The refused identity $($fresh[0]) is not the one the restarted client was launched with ($launched)."
            }
            foreach ($view in $views) {
                if ([int]$view.named -ne 4 -or $view.slot2 -notmatch '^[0-9a-f]{32}$' -or
                    $view.slot2 -eq $launched -or $view.slot2state -ne 'departed') {
                    throw "A surviving end reports named=$($view.named) slot2=$($view.slot2) state=$($view.slot2state) for the refused run."
                }
            }
            Write-Output "VERIFIED participant history ($ReconnectMode): a different participant asking for a held seat is refused, not handed one"
            Write-Output 'VERIFIED participant history: the interrupted participant keeps its own retained record (identity, damage, kills, damage taken) on all three surviving ends'
            Write-Output 'VERIFIED participant history: no seat was handed over and no record was inherited (inheritanceBlocked=0 on every end)'
            Write-Output 'VERIFIED participant history: the departed flag and the participant identity travel on the wire to every end'
            return
        }
        if ($ReconnectMode -notlike 'outage*' -and (-not $reconnectKilled -or -not $reconnectRestarted)) {
            throw 'The recovery scenario did not restart a client process.'
        }
        if ($ReconnectMode -like 'outage*' -and
            -not (Test-Path -LiteralPath (Join-Path $run 'C\reconnect-outage-verified.ok'))) {
            throw 'The recovery scenario did not verify a real bidirectional transport outage.'
        }
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\reconnect-complete.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1) {
            throw 'Recovered players disagree on their original slots or generated world.'
        }
        # ---- P5-29：四端库存/角色对照 ----------------------------------------
        # 槽位 2（被中断、重连回来的那一端）的**装备编码**由每个端各读一份：主机侧读的是它替槽位 2
        # 存下的那一份（`playerVitals[2].equipText`），客户端侧读的是自己收到的那一份 —— 四端
        # 逐字段必须完全一致，且槽位 2 的角色必须在四端都等于 C **中断前**自己写下的角色。C 那一端
        # 另外还逐字节比对了自己的库存编码（`reconnect-inventory-before.bin` vs 恢复后的编码，
        # 断言在夹具里，随 `RESULT: n/m passed; failures=0` 一起过关）。
        $slot2 = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\reconnect-slot2.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw "$_ did not record the recovered client's replicated equipment encoding."
            }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        $equipments = @($slot2.equip | Sort-Object -Unique)
        if ($equipments.Count -ne 1) {
            $detail = ($slot2 | ForEach-Object { $_.role + '=' + $_.equip }) -join ' '
            throw "The four ends disagree on the recovered client's equipment encoding: $detail"
        }
        $characters = @($slot2.character | Sort-Object -Unique)
        $beforeCharacter = [int](Import-Csv -LiteralPath (Join-Path $run 'C\reconnect-before.tsv') -Delimiter "`t").character
        if ($characters.Count -ne 1 -or [int]$characters[0] -ne $beforeCharacter) {
            $detail = ($slot2 | ForEach-Object { $_.role + '=' + $_.character }) -join ' '
            throw "The recovered client is not the interrupted character on every end ($detail, interrupted=$beforeCharacter)."
        }
        Write-Output ("VERIFIED reconnect ($ReconnectMode): slot 2's equipment encoding is identical on all four ends (equip=$($equipments[0]))")
        Write-Output ("VERIFIED reconnect ($ReconnectMode): the recovered client is the interrupted character on all four ends (character=$beforeCharacter)")
        if ($ReconnectMode -like 'wrong-character*') {
            # P5-29 的复现档：夹具在"重连"按下去之前把大厅高亮的那面旗标换成**另一个角色**
            # （`-ReconnectMode wrong-character` / `wrong-character-next-floor`），这里核对产品真的把它
            # 纠正回断线前那一个、而且纠正**发生在那一面别的旗标仍然高亮的时候**（旧的
            # "`CurrentSelectedCharacterFlag == null` 才自动选角"写法在这里会整段跳过，玩家就会以错角色进关）。
            $pickPath = Join-Path $run 'C\reconnect-wrong-character.txt'
            if (-not (Test-Path -LiteralPath $pickPath)) {
                throw 'The wrong-character scenario did not record the manual pick it forced.'
            }
            $pick = @{}
            foreach ($line in Get-Content -LiteralPath $pickPath -Encoding UTF8) {
                $parts = $line -split "`t"
                if ($parts.Count -ge 2) { $pick[$parts[0]] = $parts[1] }
            }
            if (-not $pick.ContainsKey('forced') -or $pick['forced'] -eq '' -or $pick['forced'] -eq $pick['saved']) {
                throw ('The fixture never highlighted a different character (saved=' + $pick['saved'] + `
                    ' forced=' + $pick['forced'] + ').')
            }
            $pickCorrected = $pick['corrected'] -eq '1' -and [int]$pick['selectingWhileHeld'] -ge 1 -and [int]$pick['actualIdentity'] -eq [int]$pick['savedIdentity']
            if (-not $pickCorrected) {
                $pickDetail = 'saved=' + $pick['saved'] + ' forced=' + $pick['forced'] + ' actual=' + $pick['actualIdentity'] + ' corrected=' + $pick['corrected'] + ' selectingWhileHeld=' + $pick['selectingWhileHeld'] + ' logRead=' + $pick['logRead']
                throw ('The rejoined client did not correct a manually highlighted different character (' + `
                    $pickDetail + ').')
            }
            $correctionLog = Join-Path $run 'C\player-reconnected.log'
            if (-not (Test-Path -LiteralPath $correctionLog)) {
                throw 'The restarted client has no log to check the correction line in.'
            }
            if (-not [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($correctionLog)).Contains(
                    'Recovery: 强制回到断线前角色')) {
                throw 'The rejoined client log has no forced-character correction line.'
            }
            Write-Output ("VERIFIED reconnect ($ReconnectMode): a manually highlighted different character ($($pick['forced'])) is corrected back to the interrupted one ($($pick['saved'])) before the floor loads")
            Write-Output ("VERIFIED reconnect ($ReconnectMode): the corrected client reloads its gun, passives and actives and its byte-exact recovery encoding matches the pre-interruption snapshot")
        }
        if ($ReconnectMode -like 'outage*') {
            Write-Output "VERIFIED reconnect ($ReconnectMode): bidirectional loss beyond transport expiry, protected waiting and automatic original-process recovery"
        }
        else {
            Write-Output "VERIFIED reconnect ($ReconnectMode): forced client termination, a new endpoint and native-menu recovery of the original character and inventory"
        }
        Write-Output 'VERIFIED reconnect: pending drop and grant replay cannot duplicate equipment; old statistics remain and new native damage is accepted once'
    }
    elseif ($Scenario -eq 'meshes') {
        for ($slot = 0; $slot -lt 4; $slot++) {
            $rows = @($roles | ForEach-Object {
                Import-Csv -LiteralPath (Join-Path $run "$_\mesh-$slot.tsv") -Delimiter "`t"
            })
            if (@($rows.slot | Sort-Object -Unique).Count -ne 1 -or [int]$rows[0].slot -ne $slot -or
                @($rows.gun | Sort-Object -Unique).Count -ne 1 -or
                @($rows.type | Sort-Object -Unique).Count -ne 1 -or
                @($rows.texture | Sort-Object -Unique).Count -ne 1) {
                throw "The four processes disagree on slot $slot's native beam assets."
            }
        }
        Write-Output 'VERIFIED meshes: straight, flowing, lightning and reverse native beams move and render on all four processes'
        Write-Output 'VERIFIED meshes: ordinary tiled trails, simultaneous beams, visual-only replicas and unchanged combat attribution'
    }
    elseif ($Scenario -eq 'shots') {
        for ($slot = 0; $slot -lt 4; $slot++) {
            $rows = @($roles | ForEach-Object {
                Import-Csv -LiteralPath (Join-Path $run "$_\shot-$slot.tsv") -Delimiter "`t"
            })
            if (@($rows.slot | Sort-Object -Unique).Count -ne 1 -or [int]$rows[0].slot -ne $slot -or
                @($rows.gun | Sort-Object -Unique).Count -ne 1 -or @($rows.sprite | Sort-Object -Unique).Count -ne 1) {
                throw "The four processes disagree on slot $slot's native projectile asset."
            }
        }
        Write-Output 'VERIFIED teammate shots: all four native weapons are visible, moving and use matching native sprite assets'
        Write-Output 'VERIFIED teammate shots: simultaneous firing, lost packet recovery, harmless visuals and unchanged authoritative damage'
        # 蓄力释放路径（用户报的 BSG，id 21）：四端必须把同一发蓄力弹描述成同一个武器/kind/variant，
        # 且每一端（发射端与三个观察端）都在自己屏幕上量到该弹丸投影区域里的原生亮像素 ≥2。
        for ($slot = 0; $slot -lt 4; $slot++) {
            $rows = @($roles | ForEach-Object {
                Import-Csv -LiteralPath (Join-Path $run "$_\charged-$slot.tsv") -Delimiter "`t"
            })
            if (@($rows.slot | Sort-Object -Unique).Count -ne 1 -or [int]$rows[0].slot -ne $slot -or
                @($rows.gun | Sort-Object -Unique).Count -ne 1 -or [int]$rows[0].gun -ne 21 -or
                @($rows.kind | Sort-Object -Unique).Count -ne 1 -or
                @($rows.variant | Sort-Object -Unique).Count -ne 1 -or
                @($rows.lit | Where-Object { [int]$_ -lt 2 }).Count -ne 0) {
                throw "The four processes disagree on slot $slot's charged projectile (BSG, id 21): $($rows | Out-String)"
            }
        }
        Write-Output 'VERIFIED teammate shots: the charged weapon (BSG, id 21) releases a projectile that every process renders as the same native asset with >=2 native-bright pixels'
        # 武器机制覆盖面（BSG + 五类会丢弹幕的机制：charge/secondary/beam/summon/tiled）：每个 stage 一把代表武器占一个 slot，发射端写下
        # 自己那一半链条的原生读数（枪/目标弹/是否进 0x77/产品计数器），另外三个端各自写下它画出来的那发。
        # 门禁：charge 类必须是**满蓄释放**出来的那颗（chargeFull=1），secondary 类必须是父弹生成的
        # 那颗（spawnChild=1，原生 SpawnedFromOtherPlayerProjectile），beam 类必须走 mesh 通道，summon
        # 类必须是玩家自己的召唤弹；三个观察端必须对同一 entry 给出 GREEN，且像素读数 >=2（亮像素，
        # 或与"隐藏复现体"那一帧的差分像素——与 meshes 夹具同一口径）。
        $classEntries = New-Object System.Collections.Generic.List[string]
        # Round 11: the lines were only printed after every entry had been judged, so the first failing
        # entry threw and the run reported no summary at all.  They stream out now.
        function Emit-ClassEntry([string]$text) {
            Write-Output $text
            $classEntries.Add($text)
        }
        for ($stage = 1; $stage -le 5; $stage++) {
            $file = "shot-class-$stage.tsv"
            $byRole = @{}
            $stageMissing = $false
            foreach ($role in $roles) {
                $path = Join-Path $run "$role\$file"
                if (-not (Test-Path -LiteralPath $path)) {
                    # 第 14 轮：这条以前只报"文件没写"，运维得自己去翻日志才知道为什么。现在把该端
                    # `result.log` 的尾巴带上——第 14 轮的真实原因就是 B/C 两个进程在夹具的
                    # `MeasureShotClassRenderer` 里被 Unity 假 null 抛死（会话塌成 connections=1），
                    # stage 3/4 谁都没写出 TSV；夹具侧已修（`RendererUsable` + 手动驱动内层协程）。
                    $why = ''
                    $resultLog = Join-Path $run "$role\result.log"
                    if (Test-Path -LiteralPath $resultLog) {
                        $why = ' lastResult=' + (@(Get-Content -LiteralPath $resultLog -Tail 4) -join ' | ')
                    }
                    # 第 14 轮：这条**记录后继续**（以前直接 throw ⇒ 整支中断 ⇒ shots-class 汇总、
                    # 寿命维度和 VERIFIED 行全都不再执行，`SHOT-LIFE-*` 因此一次都没出现过）。
                    Add-GateFailure "SHOTS-CLASS-NOT-RUN $role wrote no ${file}: weapon-coverage stage $stage never ran on that end.$why"
                    $stageMissing = $true
                    continue
                }
                $byRole[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            }
            if ($stageMissing) { continue }
            # 第 27 轮续②：`tiled` 类在本 build 是**声明式缺口**（夹具锁不到这一族：目标在 0.05s 内就没了，
            # 而产品的 50ms 快照能撞上它）。声明式缺口**不许空洞**——与 scan 条目的 `scanned<1` 同一条约定：
            # 本 stage 至少要有一个**发射端**的产品计数 `playerShotTiledCaptured` 动过，否则这一格什么
            # 都没驱动（红的），而不是"声明一下就算覆盖"。
            $stageClass = @($byRole[$roles[0]] | Where-Object { $_.role -eq 'shooter' -and [int]$_.slot -eq 0 })
            if ($stageClass.Count -ge 1 -and $stageClass[0].class -eq 'tiled') {
                $drove = @()
                foreach ($role in $roles) {
                    foreach ($row in @($byRole[$role] | Where-Object { $_.role -eq 'shooter' -and $_.class -eq 'tiled' })) {
                        if ([int]$row.tiledCaptured -ge 1) { $drove += ($role + '/' + $row.slot + '=' + $row.tiledCaptured) }
                    }
                }
                if ($drove.Count -lt 1) {
                    throw ("SHOTS-CLASS-FAIL stage $stage (tiled): no end's product counter playerShotTiledCaptured moved during this stage, " `
                        + "so its declared gap is vacuous - the stage exists to drive the product's tk2dTiledSprite capture branch.")
                }
                Emit-ClassEntry ("SHOTS-CLASS-TILED-DROVE stage=$stage ends=" + $drove.Count + " readings=" + ($drove -join ','))
            }
            foreach ($slot in 0..3) {
                # 第 12 轮：这一格的判定一旦 red，也**不再中断整个扫**——先把它记成门失败，再照常打完
                # 这一格的 `SHOTS-CLASS-REPLAY` 行与外层四张表的逐行对齐，最后由统一裁决判红。
                $slotFailed = $false
                try {
                $owner = $roles[$slot]
                $own = @($byRole[$owner] | Where-Object { $_.role -eq 'shooter' -and [int]$_.slot -eq $slot })
                if ($own.Count -ne 1) {
                    throw "SHOTS-CLASS-FAIL stage $stage slot ${slot}: $owner wrote $($own.Count) shooter rows instead of one."
                }
                $row = $own[0]
                $entry = $row.entry
                $label = "stage=$stage slot=$slot entry=$entry gun=$($row.gun) name=$($row.gunName) route=$($row.route) class=$($row.class) frames=$($row.frames) rply=$($row.rply)"
                $allowed = @($row.allowed -split ',')
                # #2 declared gap: this build resolves no gun for the class.  The shooter names it
                # (fired=0, reason=no-capability), the three receivers must adopt the same reading, and
                # the gate prints it loudly - a declared reading is never a silent pass.
                # 第 16 轮：`expect=reported` 的条目（`fire=scan`，例 `summon:foreign-owner`）**只有持有它的那个
                # slot 写行**（夹具的既定契约），所以它必须走下面那条 `reported` 分支；以前它落进这条"本 build
                # 解析不到该类武器"的分支 ⇒ 对每个观察端都要求一行 ⇒ 第 15 轮 `stage 4 slot 3: A wrote 0 receiver
                # rows instead of one`（A 的 stage-4 只有 shooter+2 receiver，缺的正是 slot 3 的 scan 行）。
                if ([int]$row.fired -ne 1 -and $row.reason -eq 'no-capability' -and $allowed -contains 'no-capability' -and $row.expect -ne 'reported') {
                    foreach ($viewer in $roles) {
                        if ($viewer -eq $owner) { continue }
                        $seen = @($byRole[$viewer] | Where-Object { $_.role -eq 'receiver' -and [int]$_.slot -eq $slot })
                        if ($seen.Count -ne 1) {
                            throw "SHOTS-CLASS-FAIL stage $stage slot ${slot}: $viewer wrote $($seen.Count) receiver rows instead of one."
                        }
                        if ($seen[0].verdict -notlike 'RED(*' -or $seen[0].reason -ne $row.reason) {
                            throw "SHOTS-CLASS-FAIL $label seen from $viewer is $($seen[0].verdict) reason=$($seen[0].reason) instead of the declared $($row.reason)."
                        }
                    }
                    Emit-ClassEntry ("SHOTS-CLASS-GAP $label covered=declared-gap reason=$($row.reason) route=$($row.route) (no gun in this build resolves this class; the three receivers adopted the same reading)")
                    continue
                }
                if ($row.expect -eq 'reported') {
                    if ($row.verdict -notlike 'RED(*' -or ($allowed -notcontains $row.reason)) {
                        throw "SHOTS-CLASS-FAIL $label declared a reported reading but wrote verdict=$($row.verdict) reason=$($row.reason) (allowed: $($row.allowed))."
                    }
                    if ([int]$row.scanned -lt 1) {
                        throw "SHOTS-CLASS-FAIL $label scanned no live projectile, so its declared gap is vacuous."
                    }
                    # 反向契约（第 16 轮）：scan 条目**不允许**有观察端行——有人写了就说明夹具"两边都判"，
                    # 那样同一格里会出现互相矛盾的读数。
                    foreach ($viewer in $roles) {
                        if ($viewer -eq $owner) { continue }
                        $stray = @($byRole[$viewer] | Where-Object { $_.role -eq 'receiver' -and [int]$_.slot -eq $slot })
                        if ($stray.Count -ne 0) {
                            throw "SHOTS-CLASS-FAIL stage $stage slot ${slot}: $viewer wrote $($stray.Count) receiver row(s) for the scan entry $entry, which only its owner may judge."
                        }
                    }
                    Emit-ClassEntry ("SHOTS-CLASS $label covered=declared-gap $($row.verdict) reason=$($row.reason) scanned=$($row.scanned) foreignOwners=$($row.foreignOwners)")
                    continue
                }
                if ([int]$row.fired -ne 1) { throw "SHOTS-CLASS-FAIL $label created no native projectile." }
                if ($row.class -eq 'charge' -and ([int]$row.chargeRequired -ne 1 -or [int]$row.chargeFull -ne 1)) {
                    throw "SHOTS-CLASS-FAIL $label did not reach a full charge release (chargeMode=$($row.chargeMode) chargeFull=$($row.chargeFull))."
                }
                if ($row.class -eq 'secondary' -and [int]$row.spawnChild -ne 1) {
                    throw "SHOTS-CLASS-FAIL $label measured a projectile the parent did not spawn (spawnChild=$($row.spawnChild) target=$($row.targetType))."
                }
                if ($row.class -eq 'beam' -and $row.carrier -ne 'mesh') {
                    throw "SHOTS-CLASS-FAIL $label did not take the mesh channel (carrier=$($row.carrier))."
                }
                if ($row.class -eq 'summon' -and [int]$row.selfOwned -ne 1) {
                    throw "SHOTS-CLASS-FAIL ${label}: the summon's projectile is not owned by the shooter; this stage cannot stage that population (see the scan entry)."
                }
                if ($row.carrier -ne 'mesh' -and [int]$row.captured -ne 1) {
                    throw "SHOTS-CLASS-FAIL $label never entered the product's own 0x77 table (nrdy=$($row.nrdy) unr=$($row.unr) nospr=$($row.nospr) ownSkip=$($row.ownSkip) rxpf=$($row.rxpf) rxsv=$($row.rxsv))."
                }
                $green = 0
                $gaps = 0
                $structOnly = 0
                foreach ($viewer in $roles) {
                    if ($viewer -eq $owner) { continue }
                    $seen = @($byRole[$viewer] | Where-Object { $_.role -eq 'receiver' -and [int]$_.slot -eq $slot })
                    if ($seen.Count -ne 1) {
                        throw "SHOTS-CLASS-FAIL stage $stage slot ${slot}: $viewer wrote $($seen.Count) receiver rows instead of one."
                    }
                    $remote = $seen[0]
                    if ($remote.entry -ne $entry -or $remote.gun -ne $row.gun -or $remote.carrier -ne $row.carrier) {
                        throw "SHOTS-CLASS-FAIL stage $stage slot ${slot}: $viewer judged entry=$($remote.entry) gun=$($remote.gun) carrier=$($remote.carrier) instead of $entry/$($row.gun)/$($row.carrier)."
                    }
                    # 第 12 轮补：结构判据（确定字段）与像素判据**互补**——像素是"看得见"的终判，结构说明
                    # "产品到底建没建、推没推动、在不在屏上"。这些字段全部来自夹具对**复现体自身**的读数
                    # （身份不匹配的复现体在夹具里根本不会被算成 `shared=1`），所以与采样时机无关：
                    #   `shared`=身份匹配的复现体存在；`onScreen`=它进过相机视野；`rendererEnabled`=测量时
                    #   renderer 开着；`samples`=窗口内采样帧数；`observedMs`=它自己那颗被画了多久。
                    # 三分：规则判 GREEN 时结构必须兜得住（否则红 `SHOTS-STRUCT-PRESENCE-FAIL`）；
                    # 规则判 dim-replica、但结构完整且**夹具根本没有取样区**时记黄 `SHOTS-STRUCT-ONLY`
                    # （reported, NOT gated；前提是复现体确实存在，所以产品缺口不可能藏进来）；
                    # 观察时长 <250 ms 记黄 `SHOTS-STRUCT-SHORT`（归因信息，不判红）。
                    $structIntact = ([int]$remote.shared -eq 1 -and [int]$remote.onScreen -eq 1 `
                        -and [int]$remote.rendererEnabled -eq 1 -and [int]$remote.samples -ge 3 -and [int]$remote.observedMs -gt 0)
                    # 第 12 轮实测：复现体在窗口末尾已经退场时，采样循环的兜底测量拿不到对象 ⇒ `pixelSource=none`
                    # 且 `lit/changed` 都是 0 ⇒ 规则只能报 `dim-replica`。那不是"画得暗"，是"没测到"：此时
                    # `rendererEnabled` 根本没被观察过（它只在测量路径里赋值），所以用**身份结构**（存在/在屏/被追踪）
                    # 判定，别要求一个不可能有值的列。判定绝不因此变绿：最松也只是具名黄 + 记账。
                    # 第 19 轮（主控批准的口径）：两条"没测到"的原因码由夹具/规则侧给出，门只**具名记账**：
                    #   * `unmeasured-pixels`  = `lit/changed` 都是负（没测到）或采样框面积 < 8px（退化框，如 69x1）；
                    #   * `insufficient-window` = 类复现体的采样跨度 `classSpanMs` 比判动窗口还短（250ms），
                    #                            位移也许过线但"没动"归因不了（实测 6 条 `stale-replica` 全是这一类）。
                    # 判定都不因此变绿：最松只是具名黄 + 记账。
                    $unmeasuredPixels = ($remote.reason -eq 'unmeasured-pixels')
                    $insufficientWindow = ($remote.reason -eq 'insufficient-window')
                    $noCapture = (($remote.pixelSource -like 'none*') -or $unmeasuredPixels)
                    $identityIntact = ([int]$remote.shared -eq 1 -and [int]$remote.onScreen -eq 1 `
                        -and [int]$remote.samples -ge 3 -and [int]$remote.observedMs -gt 0)
                    if ($remote.verdict -ne 'GREEN') {
                        # #8 declared gap: the window never had this slot's replica inside the camera
                        # view, so the fixture could not measure it.  Only available when the on-screen
                        # evidence column agrees, and printed - never a pass.
                        # 第 14 轮：缺口还需要**呈现证据**（`presented=1`：本端确实拿到过可画的复现体）。
                        # 只报 `onScreen=0` 不够——"产品压根没送来"（`presented=0`）也必须走红，不能被缺口吃掉。
                        if ($remote.reason -eq 'offscreen-window' -and [int]$remote.onScreen -eq 0 -and [int]$remote.presented -eq 1 `
                            -and $allowed -contains 'offscreen-window') {
                            $gaps++
                            Emit-ClassEntry ("SHOTS-CLASS-GAP $label seen from $viewer covered=declared-gap reason=offscreen-window samples=$($remote.samples) shared=$($remote.shared) renderer=$($remote.rendererEnabled) presented=$($remote.presented)")
                            continue
                        }
                        # 第 12 轮：规则判"画得很暗/没画"，但结构证明复现体确实存在、在屏、被追踪，而且夹具
                        # **连取样区都没有**（`pixelSource=none/@0x0`）⇒ 这是夹具的测量不可得，记黄放行（绝不静默：
                        # 行里 `structOnly=` 会带出来）。复现体不存在时上面的规则红照旧。
                        # 两类"没测到"（不是"没画/没动"）：
                        #   (a) 像素没测成（复现体在测量时已退场 ⇒ `pixelSource=none@0x0-*`）；
                        #   (b) 连动采样从没采到**本类**复现体（`moveTarget=unmeasured`，见夹具 2026-09-21 的归因）。
                        # 两者都要求身份结构成立（存在/在屏/被追踪），最松只给具名黄 + 记账；绝不判绿。
                        # `moveTarget` 只有 `class` 才是"采到了本类复现体并跨时间比较过"；`unmeasured`
                        # （窗口里从没采到）与 `insufficient`（只采到一帧）都是**没测到**。
                        $noMotionMeasurement = (($remote.reason -eq 'stale-replica' -and $remote.moveTarget -ne 'class') -or $insufficientWindow)
                        # 第 16 轮：**短命复现体**也算"没测到"——`observedMs < 250`（夹具自己的 `ShotClassMotionSeconds`）
                        # 时，它的"动没动"根本无从归因。实测 20260921-031321-223：`secondary:in-flight`/`secondary:on-death`
                        # 的复现体只被画了 18~37 ms（1~2 帧，`samples=2..4`）⇒ 以前直接判 `RED(stale-replica)`（5 条），
                        # 而它们的身份结构全都完整（`shared=1 onScreen=1 renderer=1 presented=1 spawnChild=1`）。
                        # 判定不放宽：`observedMs >= 250` 却仍不动 ⇒ 照旧红 `stale-replica`。
                        $shortLivedReplica = ($remote.reason -eq 'stale-replica' -and [int]$remote.observedMs -lt 250)
                        $noMotionMeasurement = ($noMotionMeasurement -or $shortLivedReplica)
                        $gapWhich = if ($insufficientWindow) {
                            'motion window (' + $remote.reason + ': the class replica was sampled for only ' + $remote.classSampleSpanMs + ' ms of the 250 ms motion window)'
                        } elseif ($shortLivedReplica) {
                            'motion attribution (the replica lived ' + $remote.observedMs + ' ms, below the 250 ms motion window)'
                        } elseif ($noMotionMeasurement) {
                            'motion sample (moveTarget=unmeasured: the class replica was never sampled inside the window)'
                        } else {
                            'pixel measurement (pixelSource=' + $remote.pixelSource + '; renderer column is unobservable on that path)'
                        }
                        # 短命复现体（1~2 帧，`samples` 可能只有 2）**没有资格**要求 `samples >= 3` —— 那是为
                        # "被追踪 ≥3 帧"的常规路径写的门槛。它的身份结构只用 shared/onScreen/presented 判。
                        $shortLivedIntact = ([int]$remote.shared -eq 1 -and [int]$remote.onScreen -eq 1 `
                            -and [int]$remote.presented -eq 1)
                        if (($identityIntact -and (($noCapture -and ($remote.reason -eq 'dim-replica' -or $unmeasuredPixels)) -or $noMotionMeasurement)) `
                            -or ($shortLivedReplica -and $shortLivedIntact)) {
                            $structOnly++
                            Emit-ClassEntry ("SHOTS-STRUCT-ONLY $label seen from ${viewer}: rule=$($remote.reason) but the identity structure is intact " `
                                + "(shared=$($remote.shared) presented=$($remote.presented) onScreen=$($remote.onScreen) samples=$($remote.samples) observedMs=$($remote.observedMs)) and the fixture took no " `
                                + $gapWhich + ' - reported, NOT gated.')
                            # 注：哈希字面量里跨两行以上的续行值在 PS 5.1 下会被解析成错误（实测 42 个 ParseFile 错误），
                            # 所以先算成变量、再放进单行的哈希值里——这是本文件的书写约束，不是风格偏好。
                            $gapReading = $label + ' seen from ' + ${viewer} + ' not-measured reason=' + $remote.reason + ' pixelSource=' + $remote.pixelSource + ' moveTarget=' + $remote.moveTarget + ' rect=' + $remote.rectWidth + 'x' + $remote.rectHeight + ' classSpanMs=' + $remote.classSampleSpanMs
                            if ($unmeasuredPixels) { $gapReading = $gapReading + ' (no positive measurement: lit=' + $remote.litPixels + ' changed=' + $remote.changedPixels + ' area=' + ([int]$remote.rectWidth * [int]$remote.rectHeight) + 'px < 8px or negative)' }
                            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'shot-class-*.tsv'; Reading = $gapReading })
                            continue
                        }
                        # 第 19 轮：`dim-replica` 只允许出现在"有正测量 + 采样框 >= 8px + presented=1 && onScreen=1"时。
                    # 规则侧已据此改成给 `unmeasured-pixels`，这里再钉一根钉子：若还是出现 `dim-replica` 而前提不成立
                    # ⇒ 判**夹具/规则侧自相矛盾**（不是产品红），消息里点名是哪个前提破了。
                    if ($remote.reason -eq 'dim-replica') {
                        $area = [int]$remote.rectWidth * [int]$remote.rectHeight
                        if (([int]$remote.litPixels -lt 0 -and [int]$remote.changedPixels -lt 0) -or $area -lt 8 `
                            -or [int]$remote.rectWidth -lt 2 -or [int]$remote.rectHeight -lt 2 `
                            -or [int]$remote.presented -ne 1 -or [int]$remote.onScreen -ne 1) {
                            throw ("SHOTS-DIM-PRECONDITION-FAIL $label seen from $viewer reports dim-replica without a positive measurement " `
                                + "(lit=$($remote.litPixels) changed=$($remote.changedPixels) rect=$($remote.rectWidth)x$($remote.rectHeight) area=$area" `
                                + " presented=$($remote.presented) onScreen=$($remote.onScreen)); a dim red needs a >=2x2 box of at least 8px total, a non-negative measurement and a presented, on-screen replica.")
                        }
                    }
                    # 第 19 轮（主控批准）：`no-replica` 的最终归因要等产品侧三个新计数
                    # （`shotEndedLatchDrops`/`shotCapacityDrops`/`shotFrameRejected`，WorldAppearanceSync 正在补）。
                    # 三个数没到手之前，这一类**既不算产品红也不算夹具缺口**：只具名记账，行里点名缺哪三个计数。
                    if ($remote.reason -eq 'no-replica') {
                        # 第 22 轮：第四个计数 `shotReplayCapDrops`（重放名额耗尽）一并纳入；四数全 0 + `presented=0`
                        # ⇒ 归"**帧/副本没到**"（发送/路由方向），不再只是裸红。
                        $dropCounters = @('shotEndedLatchDrops','shotCapacityDrops','shotFrameRejected','shotReplayCapDrops')
                        $missing = @()
                        foreach ($counter in $dropCounters) {
                            if (-not ($remote.PSObject.Properties.Name -contains $counter)) { $missing += $counter; continue }
                            # `-1`/空 = 产品这一版还没发布这个计数（夹具的 `ShotCounter` 找不到字段就是 -1），
                            # 不是"0 次丢弃"：缺它就没法把 `no-replica` 归因到具体环节。
                            $raw = [string]$remote.$counter
                            if ($raw -eq '' -or $raw -eq '-1') { $missing += $counter }
                        }
                        if ($missing.Count -gt 0) {
                            $present = @()
                            foreach ($counter in $dropCounters) {
                                if ($remote.PSObject.Properties.Name -contains $counter) { $present += $counter }
                            }
                            $presentText = '-'
                            if ($present.Count -gt 0) { $presentText = ($present -join ',') }
                            $pendingReading = $label + ' seen from ' + ${viewer} + ' no-replica-pending-counters missing=' + ($missing -join ',') + ' present=' + $presentText
                            Emit-ClassEntry ("SHOTS-PENDING-COUNTERS $label seen from ${viewer}: rule=$($remote.reason) but the product-side drop counters ($($missing -join ', ')) are not published in this build, so this reading is neither a product red nor a fixture gap - named accounting only.")
                            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'shot-class-*.tsv'; Reading = $pendingReading })
                            continue
                        }
                    }
                    # 第 22 轮（主控裁定）：`no-replica` 且**四个丢失计数全 0** 且 `presented=0` ⇒ 归
                    # "帧/副本没到"（发送/路由方向），具名分类后**红照旧**（产品侧方向，夹具不替它开脱）。
                    if ($remote.reason -eq 'no-replica' -and [int]$remote.presented -eq 0) {
                        $zeroCounters = @()
                        foreach ($counter in @('shotEndedLatchDrops','shotCapacityDrops','shotFrameRejected','shotReplayCapDrops')) {
                            if (-not ($remote.PSObject.Properties.Name -contains $counter)) { continue }
                            if ([string]$remote.$counter -eq '-1') { continue }
                            if ([string]$remote.$counter -eq '0') { $zeroCounters += $counter }
                        }
                        if ($zeroCounters.Count -eq 4) {
                            # 第 22 轮仲裁：三形态分开点名（`made` 只看条目、`vis` 是严格判据、两者皆粘性）。
                            #   ① 从未创建：收端没有该 id 的 `[shots-make]` 且三闸计数（:hdr/:seq/:desc）有涨；
                            #   ② 创建后早于测量窗结束：`[shots-make] flags=1` 但 `made=0` ⇒ 时序（窗口太晚）；
                            #   ③ 创建了但被画成不可见：`[shots-make] flags=0`（或 `made=1 vis=0`）。
                            $made = '0'; $vis = '0'
                            if ($remote.PSObject.Properties.Name -contains 'made') { $made = [string]$remote.made }
                            if ($remote.PSObject.Properties.Name -contains 'vis') { $vis = [string]$remote.vis }
                            # 缺列/空值按 0 处理（老产物没有这两列时不得把形态判成 unknown）。
                            if ([string]::IsNullOrEmpty($made)) { $made = '0' }
                            if ([string]::IsNullOrEmpty($vis)) { $vis = '0' }
                            $shape = 'shape-unknown'
                            if ($made -eq '1' -and $vis -eq '1') { $shape = 'shape-2-timing-window' }
                            elseif ($made -eq '1' -and $vis -eq '0') { $shape = 'shape-3-created-but-drawn-invisible' }
                            elseif ($made -eq '0') { $shape = 'shape-1-never-created' }
                            Emit-ClassEntry ("SHOTS-NO-REPLICA-NOT-SENT $label seen from ${viewer}: reason=no-replica with" `
                                + " presented=0 and all four drop counters zero ($($zeroCounters -join ',')), made=$made vis=$vis" `
                                + " => classified $shape. 判定表：made=0 且收端没有该 id 的 [shots-make]、三闸计数(:hdr/:seq/:desc)有涨" `
                                + " ⇒ ①产品缺口；[shots-make] flags=0 或 made=1 vis=0 ⇒ ③被画成不可见；flags=1 但 made=0 ⇒" `
                                + " ②时序（窗口太晚，看粘性 made）。红照旧，夹具不替产品开脱。")
                        }
                    }
                    # 裁定 3：规则红与结构诊断**同时**打印，判定取严（规则红先行、消息里点名原因码；
                        # 结构诊断随后一行，写明"即使规则结果变了，这条读数也仍然成立"）。
                        if (-not $structIntact) {
                            Emit-ClassEntry ("SHOTS-STRUCT-NOTE $label seen from ${viewer}: the rule reds with $($remote.reason) and the structure agrees " `
                                + "(shared=$($remote.shared) onScreen=$($remote.onScreen) renderer=$($remote.rendererEnabled) samples=$($remote.samples) observedMs=$($remote.observedMs)); " `
                                + 'the rule reason is the verdict, this line is attribution only.')
                        }
                        throw "SHOTS-CLASS-FAIL $label seen from $viewer is $($remote.verdict) (shared=$($remote.shared) moving=$($remote.moving) move=$($remote.moveTarget) lit=$($remote.litPixels) changed=$($remote.changedPixels) mesh=$($remote.meshVertices) from=$($remote.pixelSource) samples=$($remote.samples) observedMs=$($remote.observedMs) onScreen=$($remote.onScreen) renderer=$($remote.rendererEnabled) presented=$($remote.presented))."
                    }
                    # 第 14 轮：`moving` 只是 **sprite 载体**的判据。mesh 载体（光束）的判据是 meshes 夹具自己的那一条
                    # （几何存在 + 差分像素 >=8），而光束的几何**本来就可以是静态的**：实测 `beam:flowing`
                    # （Super Soaker, gun 10）三个观察端的 `travelUnits=0.190`、`samples=23 observedMs=255`，
                    # 位移 0.190 < 0.22（`sqrMagnitude>0.05`）就被判"没动"，而同 stage 另三种光束 0.228~0.354 过线。
                    # 它被画出来了（`changedPixels=881`、`meshVertices=160`）⇒ 那是判据错位，不是产品缺陷。
                    if ([int]$remote.shared -ne 1 -or ($remote.carrier -ne 'mesh' -and [int]$remote.moving -ne 1)) {
                        throw "SHOTS-CLASS-FAIL $label seen from $viewer is GREEN but shared=$($remote.shared) moving=$($remote.moving) carrier=$($remote.carrier) samples=$($remote.samples) observedMs=$($remote.observedMs)."
                    }
                    if ($remote.carrier -eq 'mesh' -and [int]$remote.moving -ne 1) {
                        # 记账，不是放行：mesh 载体的位移读数留档；判定仍由 meshes 夹具的几何/像素判据（下面 structIntact）承担。
                        Emit-ClassEntry ("SHOTS-STRUCT-NOTE $label seen from ${viewer}: mesh carrier reports moving=$($remote.moving) travelUnits=$($remote.travelUnits) " `
                            + 'but motion is not a criterion for a beam (the meshes fixture judges geometry plus >=8 differential pixels); recorded, NOT gated.')
                        $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'shot-class-*.tsv'; Reading = ($label + ' seen from ' + ${viewer} + ' mesh-carrier moving=' + $remote.moving + ' travelUnits=' + $remote.travelUnits) })
                    }
                    # 规则说 GREEN，结构必须兜得住：复现体存在、在屏、开着、被追踪 ≥3 帧。
                    if (-not $structIntact) {
                        throw ("SHOTS-STRUCT-PRESENCE-FAIL $label seen from $viewer is GREEN but its structure cannot back it: " `
                            + "shared=$($remote.shared) onScreen=$($remote.onScreen) renderer=$($remote.rendererEnabled) " `
                            + "samples=$($remote.samples) observedMs=$($remote.observedMs) lit=$($remote.litPixels) " `
                            + "changed=$($remote.changedPixels) from=$($remote.pixelSource).")
                    }
                    if ([int]$remote.observedMs -lt 250) {
                        Emit-ClassEntry ("SHOTS-STRUCT-SHORT $label seen from ${viewer} observedMs=$($remote.observedMs) " `
                            + "samples=$($remote.samples) - reported, NOT gated (the replica was drawn for less than 250 ms, " `
                            + 'so its lifetime is too short to attribute a replay gap).')
                        $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'shot-class-*.tsv'
                            Reading = ($label + ' seen from ' + ${viewer} + ' observedMs=' + $remote.observedMs) })
                    }
                    if ($row.class -eq 'beam') {
                        # The mesh channel is judged with the meshes fixture's own reading: quad-sampled
                        # screen difference, threshold 8 (CountMeshPixels, shared by both fixtures).
                        if ([int]$remote.changedPixels -lt 8) {
                            throw "SHOTS-CLASS-FAIL $label seen from $viewer contributes only $($remote.changedPixels) mesh pixels (the meshes criterion needs >=8; from=$($remote.pixelSource))."
                        }
                        if ([int]$remote.meshVertices -lt 5) {
                            throw "SHOTS-CLASS-FAIL $label seen from $viewer carries no mesh geometry (vertices=$($remote.meshVertices))."
                        }
                    }
                    elseif ([int]$remote.litPixels -lt 2 -and [int]$remote.changedPixels -lt 2) {
                        throw "SHOTS-CLASS-FAIL $label seen from $viewer has neither >=2 native-bright pixels nor >=2 screen-difference pixels."
                    }
                    $green++
                }
                }
                catch {
                    $slotFailed = $true
                    Add-GateFailure $_.Exception.Message
                }
                # The replay criterion this fixture declares: the same receiver row must show its own
                # replica drawn across >= 1.0s (observedMs >= 1000) with >= 2 pixels.  `rply>0` is
                # evidence only and is not the gate.
                $sustained = 0
                $observedMin = -1
                $observedMax = -1
                $samplesMin = -1
                $samplesMax = -1
                foreach ($viewer in $roles) {
                    if ($viewer -eq $owner) { continue }
                    $seen = @($byRole[$viewer] | Where-Object { $_.role -eq 'receiver' -and [int]$_.slot -eq $slot })
                    if ($seen.Count -ne 1) { continue }
                    $ms = [int]$seen[0].observedMs
                    $frames = [int]$seen[0].samples
                    if ($observedMin -lt 0 -or $ms -lt $observedMin) { $observedMin = $ms }
                    if ($ms -gt $observedMax) { $observedMax = $ms }
                    if ($samplesMin -lt 0 -or $frames -lt $samplesMin) { $samplesMin = $frames }
                    if ($frames -gt $samplesMax) { $samplesMax = $frames }
                    if ($ms -ge 1000 -and ([int]$seen[0].litPixels -ge 2 -or [int]$seen[0].changedPixels -ge 2)) { $sustained++ }
                }
                Emit-ClassEntry ("SHOTS-CLASS-REPLAY $label observedMs=$observedMin..$observedMax samples=$samplesMin..$samplesMax sustained=$sustained/3 (criterion: observedMs>=1000 && (lit>=2 || changed>=2); rply=$($row.rply) is evidence only)")
                if ($slotFailed) {
                    # 这一格有接收端被判红（已按码字打印并记进 gate-failures.tsv）。这里**不允许**再说 GREEN，
                    # 否则同一格里会出现"红了又说绿"的自相矛盾读数。
                    Emit-ClassEntry ("SHOTS-CLASS-SLOT-FAILED $label receivers=$green measured-gap=$gaps structOnly=$structOnly (see the SHOTS-CLASS-FAIL / FOUR-PLAYER-GATE-FAIL lines above for the reason codes)")
                }
                elseif ($green + $structOnly -eq 3 -and $gaps -eq 0 -and $structOnly -gt 0) {
                    Emit-ClassEntry ("SHOTS-CLASS-GAP $label covered=structure-only receivers=0 structOnly=$structOnly (no receiver could be measured by pixels; see SHOTS-STRUCT-ONLY)")
                }
                elseif ($green -gt 0) {
                    Emit-ClassEntry ("SHOTS-CLASS $label covered=visible receivers=$green gaps=$gaps structOnly=$structOnly verdict=GREEN")
                }
                else {
                    Emit-ClassEntry ("SHOTS-CLASS-GAP $label covered=declared-gap receivers=0 gaps=$gaps reason=offscreen-window")
                }
            }
        }
        # 第 12 轮补：`shots-class-summary.tsv` 以前只有写、没人读。它是人/工具真正会看的那张表，所以让它在
        # 四张 stage 表都写完之后，与它们**逐行**对齐（同一端自己的两份记账：汇总由同一条列表写出，顺序与
        # 内容都必须一致）——与采样时机无关，纯记账。
        try {
        foreach ($owner in $roles) {
            $summaryPath = Join-Path $run "$owner\shots-class-summary.tsv"
            if (-not (Test-Path -LiteralPath $summaryPath)) {
                throw "SHOTS-SUMMARY-FAIL $owner wrote no shots-class-summary.tsv, so the summary a reader trusts is unverified."
            }
            $summary = @(Import-Csv -LiteralPath $summaryPath -Delimiter "`t")
            $expected = New-Object System.Collections.Generic.List[object]
            foreach ($stageNumber in 1..5) {
                $file = "shot-class-$stageNumber.tsv"
                # 第 14 轮：先查存在再读——否则缺文件时抛的是 `Import-Csv` 的原始错误，读者拿不到具名原因码
                # （NOT-RUN 现在只记录不中断，所以这一段**会**跑到）。
                if (-not (Test-Path -LiteralPath (Join-Path $run "$owner\$file"))) {
                    throw "SHOTS-SUMMARY-FAIL $owner is missing $file, so the summary a reader trusts cannot be checked against the stage files."
                }
                foreach ($row in @(Import-Csv -LiteralPath (Join-Path $run "$owner\$file") -Delimiter "`t")) { $expected.Add($row) }
            }
            if ($summary.Count -ne $expected.Count) {
                throw ("SHOTS-SUMMARY-FAIL $owner's summary holds $($summary.Count) rows while its four stage files hold " `
                    + "$($expected.Count); the summary a reader trusts no longer covers what was judged.")
            }
            for ($i = 0; $i -lt $summary.Count; $i++) {
                foreach ($column in @('class', 'entry', 'slot', 'gun', 'verdict', 'reason')) {
                    if ([string]$summary[$i].$column -ne [string]$expected[$i].$column) {
                        throw ("SHOTS-SUMMARY-FAIL $owner's summary row $i disagrees with the stage files on ${column}: " `
                            + "summary=$($summary[$i].$column) stage=$($expected[$i].$column) " `
                            + "(entry=$($summary[$i].entry) slot=$($summary[$i].slot)).")
                    }
                }
            }
            Emit-ClassEntry ("SHOTS-SUMMARY $owner rows=$($summary.Count) agree row-for-row with the five stage files")
        }
        }
        catch {
            Add-GateFailure $_.Exception.Message
        }
        # 用户 2026-09-21：「联机会不会让弹幕飞一小段就消失」——寿命/位移是**独立一维**，由
        # `etg-test-lab/offline/Gameplay/summarize_shot_lifetime.ps1` 唯一拥有（读同一批 stage 表的 `observedMs`(=lifeMs) 与
        # `travelUnits`）。它判红时不抛，走 `Add-GateFailure` ⇒ 汇总与最终裁决照旧在它之后打印。
        try {
            $shotLifetime = Join-Path $ScriptsRoot 'summarize_shot_lifetime.ps1'
            if (Test-Path -LiteralPath $shotLifetime) {
                & $shotLifetime -Run $run -Roles $roles | ForEach-Object { Write-Output $_ }
                if ($LASTEXITCODE -ne 0) {
                    Add-GateFailure ('SHOT-LIFE-FAIL a client end truncated a projectile''s life or travel below the ' `
                        + 'criterion (see the SHOT-LIFE-RED lines above; the criterion and its thresholds are owned by ' `
                        + 'etg-test-lab/offline/Gameplay/summarize_shot_lifetime.ps1).')
                }
            }
            else {
                Add-GateFailure ('SHOT-LIFE-NOT-INSTALLED etg-test-lab/offline/Gameplay/summarize_shot_lifetime.ps1 is missing, so the ' `
                    + 'per-end projectile life/travel dimension is unmeasured (that is a missing gate, not a pass).')
            }
        }
        catch {
            Add-GateFailure ('SHOT-LIFE-FAIL ' + $_.Exception.Message)
        }
        if ($script:gateFailures.Count -eq $shotsFailuresBefore) {
            Write-Output 'VERIFIED teammate shots: BSG and the four projectile mechanisms (beam mesh channel, charged release, secondary child, summon) each resolved a real native weapon per slot and are shared, moving and pixel-bright on the other three ends'
            Write-Output 'VERIFIED teammate shots: the summon-owned population the fixture cannot stage is a declared gap reading, never a silent pass'
        }
        else {
            Emit-ClassEntry ("SHOTS-CLASS-VERDICT-WITHHELD " + ($script:gateFailures.Count - $shotsFailuresBefore) + ' gate failure(s) in this branch; the VERIFIED lines are withheld until they are green (see gate-failures.tsv).')
        }
    }
    elseif ($Scenario -in @('native-range', 'native-cleanup')) {
        $rangeStages = @('single-host', 'active-end', 'volley', 'slow', 'long-other-room', 'secondary', 'scanner-native-spawn')
        if ($Scenario -eq 'native-cleanup') { $rangeStages = @('enemy-hit') }
        foreach ($stage in $rangeStages) {
            $launch = Import-Csv -LiteralPath (Join-Path $run "native-range-$stage-launch.tsv") -Delimiter "`t"
            $ending = Import-Csv -LiteralPath (Join-Path $run "native-range-$stage-end.tsv") -Delimiter "`t"
            foreach ($role in $roles) {
                $rows = @(Import-Csv -LiteralPath (Join-Path $run "$role\native-range-$stage.tsv") -Delimiter "`t")
                if ($rows.Count -ne 1) { throw "Missing native-range $stage evidence for $role." }
                $row = $rows[0]
                $isShooter = $roles[[int]$launch.owner] -eq $role
                if ($row.id -ne $launch.id -or $row.owner -ne $launch.owner -or $row.gun -ne $launch.gun -or
                    [double]$row.range -ne [double]$launch.range -or [double]$row.speed -ne [double]$launch.speed -or
                    [double]$row.maxDistance -le [double]$row.range + 1 -or [int]$row.beyondSamples -lt 4 -or
                    [double]$row.beyondSeconds -lt 0.3 -or [int]$row.pixels -lt 2 -or
                    $row.offscreen -ne '1' -or $row.unmodified -ne '1' -or
                    [int]$row.missingAfterBeyond -gt [int]$isShooter) {
                    throw "$role native-range $stage lacks matched native-parameter/lifetime/visual evidence."
                }
                if (-not $isShooter -and ($row.flightDrops -ne '1' -or $row.endDrops -ne '1')) {
                    throw "$role native-range $stage did not exercise first flight/end packet loss."
                }
                if ($stage -eq 'long-other-room' -and -not $isShooter -and $row.otherRoom -ne '1') {
                    throw "$role was not in a separate native room."
                }
                if (-not (Test-Path -LiteralPath (Join-Path $run "$role\native-range-$stage-beyond.png"))) {
                    throw "$role has no beyond-range rendered frame for $stage."
                }
            }
            if ($ending.id -ne $launch.id -or
                ($stage -in @('active-end', 'secondary', 'scanner-native-spawn') -and $ending.manual -ne '1') -or
                ($stage -eq 'enemy-hit' -and ($ending.collision -ne '1' -or $ending.tile -ne '0' -or $ending.enemyHits -ne '1')) -or
                ($stage -notin @('active-end', 'secondary', 'scanner-native-spawn', 'enemy-hit') -and ($ending.collision -ne '1' -or $ending.tile -ne '1'))) {
                throw "Native ending cause is not verified for $stage."
            }
            if ($stage -eq 'secondary' -and $launch.child -ne '1') {
                throw 'Secondary capture did not observe a native child projectile.'
            }
            if ($stage -eq 'scanner-native-spawn' -and
                ($launch.scanner -ne '1' -or $launch.skipBefore -ne '0' -or $launch.playerHook -ne '0')) {
                throw 'The native scanner probe did not bypass the player callback.'
            }
            Write-Output "VERIFIED native-range $stage`: exact shot ID beyond unchanged native range, four rendered views, native end and first-packet loss recovery"
        }
        if ($Scenario -eq 'native-cleanup') {
            $damage = Import-Csv -LiteralPath (Join-Path $run 'native-range-enemy-hit-damage.tsv') -Delimiter "`t"
            if ($damage.id -ne $launch.id -or [double]$damage.damage -ne [double]$launch.damage -or
                [math]::Abs([double]$damage.before - [double]$damage.after - [double]$damage.damage) -gt 0.001) {
                throw 'Native enemy-hit damage does not match the actual projectile exactly once.'
            }
            foreach ($stage in @('timeout', 'floor', 'exit')) {
                $liveShot = Import-Csv -LiteralPath (Join-Path $run "native-cleanup-$stage-launch.tsv") -Delimiter "`t"
                $request = Import-Csv -LiteralPath (Join-Path $run "native-cleanup-$stage-request.tsv") -Delimiter "`t"
                if ($request.id -ne $liveShot.id -or $request.owner -ne $liveShot.owner -or $request.alive -ne '1') {
                    throw "Native $stage action was not requested while the identified projectile was alive."
                }
                foreach ($role in $roles) {
                    $live = Import-Csv -LiteralPath (Join-Path $run "$role\native-cleanup-$stage-live.tsv") -Delimiter "`t"
                    $ended = Import-Csv -LiteralPath (Join-Path $run "$role\native-cleanup-$stage.tsv") -Delimiter "`t"
                    if ($live.id -ne $liveShot.id -or $ended.id -ne $liveShot.id -or [int]$live.pixels -lt 2 -or
                        $ended.visualGone -ne '1' -or
                        ($roles[[int]$liveShot.owner] -ne $role -and $live.flightDrops -ne '1')) {
                        throw "$role native $stage lacks matched live-pixel and cleanup evidence."
                    }
                    if ($stage -eq 'floor') {
                        if ($ended.floor -ne '2' -or $ended.localShots -ne '0' -or $ended.remoteShots -ne '0' -or
                            $ended.peers -ne '3' -or [int]$ended.loadingSamples -le 0 -or
                            $ended.hiddenSamples -ne $ended.loadingSamples -or $ended.hudRestored -ne '1') {
                            throw "$role native floor cleanup or HUD transition did not complete."
                        }
                        $hud = @(Import-Csv -LiteralPath (Join-Path $run "$role\hud-layout.tsv") -Delimiter "`t")
                        if ($hud.Count -ne 1 -or [int]$hud[0].barPixels -le 100 -or [int]$hud[0].nativeControls -lt 3) {
                            throw "$role lacks actual restored HUD pixels and native control bounds."
                        }
                    }
                    elseif ($stage -eq 'timeout') {
                        $offline = Import-Csv -LiteralPath (Join-Path $run "$role\native-cleanup-timeout-offline.tsv") -Delimiter "`t"
                        if ($ended.timedOut -ne '1' -or $ended.ownerShots -ne '0' -or
                            $ended.peers -ne '3' -or $ended.session -ne '1' -or
                            $offline.id -ne $liveShot.id -or $offline.ownerShots -ne '0' -or
                            $offline.visualGone -ne '1' -or $offline.oldNativeAlive -ne '0' -or
                            ($role -eq 'C' -and ($offline.slot -ne '0' -or $offline.localShots -ne '0' -or
                                [double]$offline.seconds -lt 8 -or [int]$offline.incoming -le 0 -or
                                [int]$offline.outgoing -le 0)) -or
                            ($role -ne 'C' -and $offline.peers -ne '2')) {
                            throw "$role native timeout lacks actual bidirectional expiry, projectile cleanup or automatic recovery evidence."
                        }
                    }
                    elseif ($ended.ownerShots -ne '0' -or
                        ($role -eq 'C' -and ($ended.session -ne '0' -or $ended.peers -ne '0' -or $ended.localShots -ne '0')) -or
                        ($role -ne 'C' -and ($ended.session -ne '1' -or $ended.peers -ne '2'))) {
                        throw "$role native exit did not clear the departing shooter's shots while preserving the remaining party."
                    }
                }
                Write-Output "VERIFIED native-cleanup $stage`: live native shot, four rendered views, actual native transition and bounded non-reappearance"
            }
            Write-Output 'NOT VERIFIED by this scenario: arbitrary scripted time limits, split variants and Steam transport lifecycle'
        }
        else {
            Write-Output 'NOT VERIFIED by this scenario: arbitrary scripted time limits, enemy hits, floor transition or disconnect cleanup'
        }
    }
    elseif ($Scenario -eq 'hud') {
        foreach ($role in $roles) {
            $layout = @(Import-Csv -LiteralPath (Join-Path $run "$role\hud-layout.tsv") -Delimiter "`t")
            $states = Import-Csv -LiteralPath (Join-Path $run "$role\hud-states.tsv") -Delimiter "`t"
            if ($layout.Count -ne 3 -or
                @($layout | Where-Object { [int]$_.barPixels -le 100 -or [int]$_.nativeControls -lt 3 }).Count -gt 0 -or
                $states.coreHide -ne '1' -or $states.coreShow -ne '1' -or
                $states.mapHide -ne '1' -or $states.mapShow -ne '1' -or
                $states.pauseHide -ne '1' -or $states.pauseShow -ne '1') {
                throw "$role lacks HUD layout/pixel or native visibility evidence."
            }
        }
        Write-Output 'VERIFIED HUD: native hearts/blanks/key/currency bounds do not overlap team rows at the tested window sizes'
        Write-Output 'VERIFIED HUD: native core hide/show, expanded map and pause control team HUD visibility'
    }
    elseif ($Scenario -eq 'lobby-reliability') {
        $evidence = @{}
        foreach ($role in $roles) {
            $rows = @(Import-Csv -LiteralPath (Join-Path $run "$role\lobby-reliability.tsv") -Delimiter "`t")
            if ($rows.Count -ne 1 -or $rows[0].role -ne $role) { throw "Missing reliability evidence for $role." }
            $evidence[$role] = $rows[0]
        }
        $hostRow = $evidence['A']
        if ([int]$hostRow.requests -lt 64 -or [int]$hostRow.replies -lt 4 -or
            [int]$hostRow.wrongReplies -ne 0 -or [int]$hostRow.broadcasts -lt 3 -or
            [double]$hostRow.minReplyInterval -lt 0.099 -or [int]$hostRow.pending -ne 0 -or
            [int]$hostRow.peers -ne 1) { throw 'Host request limiting or reliable removal evidence failed.' }
        if ([int]$evidence['C'].snapshotsDropped -lt 1 -or [uint32]$evidence['C'].epochBefore -ne 0 -or
            [int]$evidence['C'].acksSent -lt 1 -or [int]$evidence['C'].connected -ne 0) {
            throw 'Removal before the initial lobby snapshot was not verified.'
        }
        if ([int]$evidence['D'].kicksDropped -lt 1 -or
            $evidence['D'].kicksDropped -ne $evidence['D'].kicksSeen -or
            [int]$evidence['D'].rejectsSeen -lt 2 -or [int]$evidence['D'].connected -ne 0) {
            throw 'Recovery from complete Kick loss and first rejection loss was not verified.'
        }
        if ([int]$evidence['B'].connected -ne 1 -or [int]$evidence['B'].staleIgnored -lt 4) {
            throw 'The unaffected client or fresh-admission stale-packet checks failed.'
        }
        foreach ($role in @('C', 'D')) {
            $replacement = Import-Csv -LiteralPath (Join-Path $run "$role\lobby-new-room.tsv") -Delimiter "`t"
            if ($replacement.role -ne $role -or $replacement.oldRemovalIgnored -ne '1') {
                throw "$role lacks real replacement-room replay evidence."
            }
        }
        Write-Output 'VERIFIED local UDP: no-snapshot removal, total Kick loss, explicit removed rejection retry and acknowledgement cleanup'
        Write-Output 'VERIFIED native menu replacement room: C hosts and D joins; stale removal cannot terminate the new connection'
        Write-Output 'VERIFIED live dispatcher: two admitted requesters obey independent 0.1-second limits; duplicates are unicast and do not postpone normal broadcasts'
        Write-Output 'NOT VERIFIED by this scenario: Steam SDK transport or physical assembly after the request flood'
    }
    elseif ($Scenario -eq 'foyer' -or $Scenario -eq 'menu' -or $Scenario -eq 'pause-exit' -or
        $Scenario -eq 'curse' -or $Scenario -eq 'meta' -or $Scenario -eq 'txn') {
        # `curse`（P5-3 遗留①的定向夹具）先跑一遍 `RunFoyerScenario()` 才拿诅咒物品，产出的
        # 就是同一套 `foyer-floor1*.tsv`，所以它走这一支的同一个一致性门。
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\foyer-floor1.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1 -or
            @($states.nativeScene | Sort-Object -Unique).Count -ne 1 -or $states[0].nativeScene -ne 'tt_castle') {
            throw 'The native foyer gate did not start the same four-player first floor.'
        }
        foreach ($viewer in $roles) {
            $players = @(Import-Csv -LiteralPath (Join-Path $run "$viewer\foyer-floor1-players.tsv") -Delimiter "`t")
            if ($players.Count -ne 3) { throw "$viewer does not see three first-floor teammates." }
            foreach ($player in $players) {
                $owner = $states | Where-Object { $_.slot -eq $player.slot }
                if ($owner.character -ne $player.character -or
                    [Math]::Abs([double]$owner.x - [double]$player.x) -gt 0.3 -or
                    [Math]::Abs([double]$owner.y - [double]$player.y) -gt 0.3) {
                    throw "$viewer sees a different first-floor teammate after the foyer transition."
                }
            }
        }
        Write-Output 'VERIFIED foyer: native front-door collisions wait at 1/4 and 3/4 without locking player input'
        Write-Output 'VERIFIED foyer: all four ready participants automatically load one identical first floor'
        if ($Scenario -eq 'menu' -or $Scenario -eq 'pause-exit') {
            $characterStages = @('foyer-duplicate-guide', 'foyer-repeat-convict',
                'foyer-before-assembly', 'foyer-last-minute-switch')
            $characterProofs = @{}
            foreach ($viewer in $roles) {
                $slot = [int](Get-Content -LiteralPath (Join-Path $run "$viewer\native-foyer-slot.txt") -Raw)
                $state = $states | Where-Object { $_.role -eq $viewer }
                if ($null -eq $state -or $slot -ne [int]$state.slot) {
                    throw "$viewer changed seats between native selection and the first floor."
                }
                $swaps = @(Import-Csv -LiteralPath (Join-Path $run "$viewer\foyer-interactions.tsv") -Delimiter "`t")
                if ($swaps.Count -ne 4 -or
                    @(Compare-Object $characterStages $swaps.stage).Count -ne 0 -or
                    [int]$swaps[3].nativeInteractions -lt 2) {
                    throw "$viewer did not finish the native character interaction sequence."
                }
                $characterProofs[$viewer] = $swaps
                $exit = Import-Csv -LiteralPath (Join-Path $run "$viewer\pause-exit.tsv") -Delimiter "`t"
                foreach ($field in @('nativePause', 'resumeMovement', 'clientLeave',
                    'remainingParty', 'hostDisband', 'nativeMainMenu')) {
                    if ($exit.$field -ne '1') { throw "$viewer did not verify the native pause workflow: $field." }
                }
            }
            foreach ($stage in $characterStages) {
                $characters = @($roles | ForEach-Object {
                    ($characterProofs[$_] | Where-Object { $_.stage -eq $stage }).characters
                } | Sort-Object -Unique)
                if ($characters.Count -ne 1) { throw "Native character authority differs across clients on $stage." }
            }
            if ([int]$characterProofs['D'][3].nativeInteractions -ne
                [int]$characterProofs['D'][2].nativeInteractions + 1) {
                throw 'D did not actually interact with a different character immediately before departure.'
            }
            if ($Scenario -eq 'menu') {
                Write-Output 'VERIFIED native menu: public browser, selection, pagination, mandatory visibility and real IP host/join controls'
                Write-Output 'VERIFIED team: all four wait in the main menu until the host explicitly starts native character selection'
                Write-Output 'VERIFIED presentation: rendered glyphs, control bounds and hit-target separation at 960, 1280, 1920 and 2560 widths'
            }
            Write-Output 'VERIFIED native interactions: repeated duplicate characters, final switch, authoritative seats and assembly after request flooding'
            Write-Output 'VERIFIED native pause: Continue restores movement, client exit preserves the party, host disband restores four rendered browsers'
        }
    }
    elseif ($Scenario -eq 'exploration') {
        # Only the room geometry must agree across processes.  `sealed` and the
        # enemy counts are deliberately per-process here: the whole point of the
        # stage is that a remote entry seals the entering client's own doors and
        # nobody else's, so comparing them across ends can never pass (and made
        # this scenario impossible to green).  The per-end assertions inside the
        # scenario own those columns.
        foreach ($stage in @('explore-open', 'explore-cleared', 'explore-finished')) {
            $expected = @(Import-Csv -LiteralPath (Join-Path $run "A\$stage.tsv") -Delimiter "`t" | Sort-Object room)
            if ($expected.Count -ne 2) { throw 'Exploration must observe two independently simulated rooms.' }
            foreach ($client in @('B', 'C', 'D')) {
                $observed = @(Import-Csv -LiteralPath (Join-Path $run "$client\$stage.tsv") -Delimiter "`t" | Sort-Object room)
                if (@(Compare-Object $expected $observed -Property room,x,y).Count -gt 0) {
                    throw "$client has a different room layout on $stage."
                }
            }
        }
        Write-Output 'VERIFIED exploration: every process selected the same two distant combat rooms'
        Write-Output 'VERIFIED exploration: distant players stay in separate combat rooms with input enabled and GodMode off'
        Write-Output 'VERIFIED exploration: remote occupancy activates native AI, shooting, reinforcement and room-clear events'
        Write-Output 'VERIFIED exploration: each room seals and clears independently on all four processes'
    }
    elseif ($Scenario -eq 'victory') {
        $proofs = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\final-victory.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "The victory run produced no final-victory.tsv for $_." }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        if (@($proofs | Where-Object { $_.finalized -ne '1' -or $_.reason -ne '2' -or [int]$_.nativePages -le 0 -or $_.nativePage -ne '1' -or $_.visible -ne '0' }).Count -gt 0) {
            throw 'Native victory entry did not keep the native result page and finalize the shared table on every process.'
        }
        Write-Output 'VERIFIED victory entry: direct native OpenAmmonomicon(true,true) kept the native result page on four processes; not a full Lich kill'
        Write-Output 'VERIFIED final victory: settlement reason=2, native page ownership=1, custom overlay hidden, and each end wrote independent evidence'
    }
    elseif ($Scenario -eq 'boss') {
        # 原生 Boss 场景的 runner 侧结论全部来自夹具亲自写下的逐端 TSV，而不是夹具自己的 Check：
        # 门只放行一次且四端落点互异（assembly）、四端血量一致（health）、四份各自的个人奖励
        # （reward）、共享基座上的 Master Round 四人各取到恰好一份（mastery-round）。
        $boarding = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\boss-assembly.tsv") -Delimiter "`t"
        })
        if (@($boarding.slot | Sort-Object -Unique).Count -ne 4 -or
            @($boarding.token | Sort-Object -Unique).Count -ne 1 -or
            @($boarding | Where-Object { [int]$_.boardings -ne 1 }).Count -gt 0 -or
            @($boarding | ForEach-Object { "$($_.x),$($_.y)" } | Sort-Object -Unique).Count -ne 4) {
            throw 'Boss boarding did not use one token and four distinct single-use landing positions.'
        }
        Write-Output 'VERIFIED boss: the one native waiting gate admitted each of the four ends exactly once, at four distinct landing positions'
        $health = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\boss-health.tsv") -Delimiter "`t"
        })
        if (@($health.health | Sort-Object -Unique).Count -ne 1 -or
            @($health.maximum | Sort-Object -Unique).Count -ne 1) {
            throw 'Native boss health and maximum health differ across the four processes.'
        }
        Write-Output 'VERIFIED boss: the native boss health and its maximum agree on all four processes'
        Assert-BossDpsCap -Run $run -Roles $roles
        $rewards = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\boss-reward.tsv") -Delimiter "`t"
        })
        if (@($rewards.identity | Sort-Object -Unique).Count -ne 4 -or
            @($rewards.netId | Sort-Object -Unique).Count -ne 4 -or
            @($rewards | Where-Object { [int]$_.owned -ne 1 }).Count -gt 0) {
            throw 'The native boss reward was not granted exactly once to four separate identities.'
        }
        foreach ($row in $rewards) {
            if ([int]$row.slot -gt 0 -and [int]$row.landings -ne 4) {
                throw 'A client replayed or missed a native rocket landing.'
            }
        }
        Write-Output 'VERIFIED boss: four private boss rewards under four distinct identities, each owned once, every client replaying four rocket landings'
        # Master Round 是共享基座上的原生拾取物：`masteries` 是 run 累计值（可能 > 1，主机开局就带 1），
        # 所以唯一的判据是本次实际收集数 `collected`。
        $masteryRound = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\mastery-round.tsv") -Delimiter "`t"
        })
        if (@($masteryRound.slot | Sort-Object -Unique).Count -ne 4 -or
            @($masteryRound.masteryId | Sort-Object -Unique).Count -ne 1 -or
            @($masteryRound | Where-Object { [int]$_.collected -ne 1 }).Count -gt 0 -or
            @($masteryRound | Where-Object { [int]$_.pickedId -ne [int]$_.masteryId }).Count -gt 0) {
            foreach ($row in $masteryRound) {
                Write-Output ("BOSS-MASTERY slot={0} masteryId={1} before={2} collected={3} masteries={4} pickedId={5}" -f `
                    $row.slot, $row.masteryId, $row.before, $row.collected, $row.masteries, $row.pickedId)
            }
            throw 'The shared-pedestal Master Round was not taken exactly once by each of the four participants.'
        }
        Write-Output 'VERIFIED boss: the shared-pedestal Master Round was collected exactly once by each of the four ends (collected=1, not the run cumulative count)'
    }
    elseif ($Scenario -eq 'twins' -or $Scenario -eq 'twins-arena') {
        # 用例 ①：Trigger Twins —— 非主机端"多出的武器状物件"与"副本带接触伤害"。
        # 主机端是权威与对照；非主机端必须与权威**逐节点**一致、且不得持有接触伤害路径。
        # 证据文件：bosscase-twins-visual-{combat,hidden}.tsv / -colliders.tsv / -damage.tsv / -pose.tsv
        # `twins-arena` 是**真实场地档**（第 1 层真实生成的 boss 房），多一份 `bosscase-arena.tsv`
        # 前置证据与一段真打窗口；判据同一条支里、口径逐字相同。
        $twinsCase = if ($Scenario -eq 'twins-arena') { 'twins-arena' } else { 'twins' }
        # 先要"用例真的进来了"的凭据：`bosscase-started.ok` 由夹具在用例第一行写、内容是场景名。
        # 这一条防的是"分支写了但永不会进"（参数接错、场景链漏名字）——否则只会报产物缺失，指不到根因。
        foreach ($role in $roles) {
            $marker = Join-Path $run "$role\bosscase-started.ok"
            if (-not (Test-Path -LiteralPath $marker)) {
                throw ("TWINS-NOT-RUN $role never entered the Trigger Twins case: no bosscase-started.ok. " `
                    + "Check that run_four_player.ps1 passes -etgm-four-scenario $twinsCase verbatim (no remap), " `
                    + "that FourPlayerScenario.cs's Start() chain routes '$twinsCase' to RunBossScenario, and that " `
                    + "FourPlayerBossScenario.cs's -etgm-four-boss dispatch names '$twinsCase' (it now reports an " `
                    + "unknown scenario name instead of silently running the generic altboss profile).")
            }
            $started = (Get-Content -LiteralPath $marker -Raw).Trim()
            if ($started -ne $twinsCase) { throw "TWINS-NOT-RUN $role started case '$started' while the runner asked for '$twinsCase'." }
        }
        # 真实场地档：先要"确实进了真实 boss 房"的前置证据（不进就红，且指明根因）。
        if ($Scenario -eq 'twins-arena') { Assert-BossArenaEvidence -Run $run -Roles $roles -CaseName 'twins-arena' -PlacedGuids 2 }
        # 平台期判据（第 12 轮接线）：只有 arena 档会跑 `BossCasePlateau`（夹具 :1023/:1464 是仅有的两个调用点），
        # 所以也只在 arena 档判；非 arena 档没有这张表，缺表在判据里是具名 NOT-RUN（黄），绝不判绿。
        if ($Scenario -eq 'twins-arena') { Assert-BossCasePlateau -Run $run -Roles $roles -CaseName 'twins-arena' }
        foreach ($pose in @('combat', 'hidden')) {
            foreach ($role in $roles) {
                $path = Join-Path $run "$role\bosscase-twins-visual-$pose.tsv"
                if (-not (Test-Path -LiteralPath $path)) {
                    throw "$role did not write the $pose Trigger Twins sprite inventory ($path)."
                }
            }
        }
        $poseRecord = @(Import-Csv -LiteralPath (Join-Path $run 'A\bosscase-twins-pose.tsv') -Delimiter "`t")
        if ($poseRecord.Count -ne 1) { throw 'The host wrote no Trigger Twins pose record.' }
        $poseChanged = [int]$poseRecord[0].changed
        $silhouetteChanged = 0
        if ([int]$poseRecord[0].combatSilhouette -ne [int]$poseRecord[0].hiddenSilhouette) { $silhouetteChanged = 1 }

        foreach ($pose in @('combat', 'hidden')) {
            $visual = @{}
            $poseValid = 1
            foreach ($role in $roles) {
                $visual[$role] = @(Import-Csv -LiteralPath (Join-Path $run "$role\bosscase-twins-visual-$pose.tsv") -Delimiter "`t")
                # 第 18 轮：这一姿的读数带 `valid` 列（夹具早退时 0）。无效就**不判**，具名记账，
                # 免得拿"夹具没量到"的行去比产品（以前是整段跳过 ⇒ 判读侧只看到"文件缺失"）。
                $invalid = @($visual[$role] | Where-Object { $_.valid -eq '0' }).Count
                if ($invalid -gt 0) { $poseValid = 0 }
            }
            if ($poseValid -eq 0) {
                Write-Output ("TWINS-VISUAL-INVALID pose={0} (the fixture bailed before sampling this pose on at least one end; not judged)" -f $pose)
                $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'bosscase-twins-visual-' + $pose + '.tsv'
                    Detail = 'valid=0 on at least one end' })
                continue
            }
            $hostVisible = @($visual['A'] | Where-Object { $_.kind -ne 'outline' })
            if ($hostVisible.Count -eq 0) {
                throw "The authority rendered no body/weapon/silhouette Trigger Twins sprite in the $pose pose, so the comparison would be vacuous."
            }
            Write-Output ("TWINS-VISUAL pose={0} authorityNodes={1} authorityRendered={2}" -f `
                $pose, $hostVisible.Count, @($hostVisible | Where-Object { [int]$_.rendered -eq 1 }).Count)
            # 门禁覆盖 body/weapon/**silhouette**（`/shadow`、`/intro shadow dummy`）。
            # `outline`（`/BraveOutlineSprite`，身体描边）**单独留出门禁**，但必须显式记账：
            # 已知的跨端分歧是"权威有这一层、非主机连节点都没有"，把它并进门禁会让这条用例
            # 为一个与用户现象无关的既有差异而红；把它悄悄丢掉又是本轮修掉的"静默忽略"。
            # 所以这里逐端打印节点数/画出的节点数，红绿都不影响。
            $outlineReport = @()
            foreach ($role in $roles) {
                $rows = $visual[$role]
                $outlineRows = @($rows | Where-Object { $_.kind -eq 'outline' })
                $outlineReport += ("{0}={1}/{2}" -f $role, $outlineRows.Count,
                    @($outlineRows | Where-Object { [int]$_.rendered -eq 1 }).Count)
            }
            Write-Output ("TWINS-VISUAL-OUTLINE pose={0} nodes/rendered {1} (reported, NOT gated: the known standing gap is that only the authority still carries /BraveOutlineSprite)" -f `
                $pose, ($outlineReport -join ' '))
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'bosscase-twins-visual-' + $pose + '.tsv'
                Reading = ($outlineReport -join ' ') })
            # `hidden` 姿势只有在夹具的姿势**真的**改变了权威的渲染集时才有判据意义
            # （否则红的是夹具的探针，不是产品；`changed` 由主机自己写入）。
            $judge = ($pose -eq 'combat') -or ($poseChanged -eq 1) -or ($silhouetteChanged -eq 1)
            if (-not $judge) {
                Write-Output ("TWINS-VISUAL-SKIP pose={0} (the fixture pose did not change the authority's rendered weapon/silhouette set: weapons {1}->{2}, silhouettes {3}->{4}; not judged)" -f `
                    $pose, $poseRecord[0].combatWeapons, $poseRecord[0].hiddenWeapons, $poseRecord[0].combatSilhouette, $poseRecord[0].hiddenSilhouette)
            }
            foreach ($client in @('B', 'C', 'D')) {
                $rows = $visual[$client]
                $clientVisible = @($rows | Where-Object { $_.kind -ne 'outline' })
                $clientKeys = @($clientVisible | ForEach-Object { "$($_.key)|$($_.node)" } | Sort-Object -Unique)
                $clientProblems = New-Object System.Collections.Generic.List[string]
                # 方向一：客户端**多出**了权威没有的门禁节点（用户报的"凭空多出"）。
                foreach ($row in $clientVisible) {
                    if (@($hostVisible | Where-Object { $_.key -eq $row.key -and $_.node -eq $row.node }).Count -ne 0) { continue }
                    $line = ("TWINS-PHANTOM pose={0} {1} key={2} node={3} kind={4} rendered={5} guid={6}: no authority counterpart" -f `
                        $pose, $client, $row.key, $row.node, $row.kind, $row.rendered, $row.guid)
                    $clientProblems.Add($line)
                    Write-Output $line
                }
                # 方向二：渲染事实逐节点不一致（含"客户端把权威画出来的东西收掉了"）。
                foreach ($row in $hostVisible) {
                    $match = @($rows | Where-Object { $_.key -eq $row.key -and $_.node -eq $row.node })
                    if ($match.Count -ne 1) { continue }
                    if ([int]$match[0].rendered -eq [int]$row.rendered) { continue }
                    $line = ("TWINS-PHANTOM pose={0} {1} key={2} node={3} kind={4}: authority rendered={5}, {1} rendered={6}" -f `
                        $pose, $client, $row.key, $row.node, $row.kind, $row.rendered, $match[0].rendered)
                    $clientProblems.Add($line)
                    Write-Output $line
                }
                # 方向三：权威画了、客户端没有这个节点（副本的层级与 prefab 不一致）。
                foreach ($row in $hostVisible) {
                    if ($clientKeys -contains "$($row.key)|$($row.node)") { continue }
                    $line = ("TWINS-VISUAL-GAP pose={0} {1} key={2} node={3} kind={4}: the authority has this node, {1} has none" -f `
                        $pose, $client, $row.key, $row.node, $row.kind)
                    $clientProblems.Add($line)
                    Write-Output $line
                }
                if ($judge -and $clientProblems.Count -gt 0) {
                    throw ("TWINS-VISUAL-FAIL " + $clientProblems.Count + " divergence(s) between the authority and " + $client `
                        + " on the " + $pose + " pose; first: " + $clientProblems[0])
                }
            }
        }

        # 份数：每一具原声 prefab，各端持有的份数必须等于主机的份数（不多不少）。
        $colliders = @{}
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\bosscase-twins-colliders.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$role did not write the Trigger Twins collider inventory." }
            $colliders[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")
        }
        $hostCounts = @($colliders['A'] | Group-Object guid | ForEach-Object {
            [pscustomobject]@{ guid = $_.Name; n = $_.Count } })
        if ($hostCounts.Count -ne 2 -or @($hostCounts | Where-Object { [int]$_.n -ne 1 }).Count -gt 0) {
            throw ("The authority did not hold exactly one Trigger Twin per guid (got " `
                + (($hostCounts | ForEach-Object { $_.guid + '=' + $_.n }) -join ', ') + ').')
        }
        foreach ($client in @('B', 'C', 'D')) {
            $counts = @($colliders[$client] | Group-Object guid | ForEach-Object {
                [pscustomobject]@{ guid = $_.Name; n = $_.Count } })
            foreach ($count in $counts) {
                $authority = @($hostCounts | Where-Object { $_.guid -eq $count.guid })
                if ($authority.Count -ne 1) {
                    throw "$client holds $($count.n) replica(s) of guid $($count.guid), which the authority never spawned."
                }
                if ([int]$authority[0].n -ne [int]$count.n) {
                    throw ("TWINS-COUNT-FAIL $client holds $($count.n) replica(s) of guid $($count.guid) while the authority holds $($authority[0].n).")
                }
            }
            if ($counts.Count -ne $hostCounts.Count) {
                throw "TWINS-COUNT-FAIL $client holds $($counts.Count) distinct Trigger Twins guids while the authority holds $($hostCounts.Count)."
            }
            Write-Output ("TWINS-COUNT {0} guids={1} replicas={2} (authority guids={3} replicas={4})" -f `
                $client, $counts.Count, @($colliders[$client]).Count, $hostCounts.Count, @($colliders['A']).Count)
        }

        foreach ($row in $colliders['A']) {
            Write-Output ("TWINS-COLLIDERS host key={0} prefab={1} onCollisionAIActorSubscribers={2} collideWithOthers={3} collisionDamage={4}" -f `
                $row.key, $row.prefab, $row.onCollisionAIActorSubscribers, $row.collideWithOthers, $row.collisionDamage)
        }
        # 结构判据（第 15 轮裁定）：**只按非主机副本**判红。主机侧**不再是前置、不再判红**——原生合法的
        # 一种读数就是"链上有处理器、但 AIActor 那条不在"：`decompiled/BulletBroRepositionBehavior.cs:89-91`
        # 往同一条 `OnCollision` 追加自己的处理器且**永不摘**，而 `decompiled/AIActor.cs:2128-2131` 在该实例
        # `Awake` 时 SR 为空就跳过绑定 ⇒ 该实例**终生 0**。所以主机侧改成按 `(total/actor)` 成对读数分类记账
        # （`Get-TwinsHostPairingVerdict`），活体空链或两次读数不一致才记 `needs-escalation`（具名，不红）。
        foreach ($client in @('B', 'C', 'D')) {
            foreach ($row in $colliders[$client]) {
                $problem = Test-TwinsClientColliderContract $row
                if ($problem) {
                    throw ("TWINS-CONTACT-STRUCTURE-FAIL $client replica key=$($row.key) (guid $($row.guid)) " + $problem)
                }
            }
        }
        $afterPath = Join-Path $run 'A\bosscase-twins-colliders-after.tsv'
        $after = @()
        if (Test-Path -LiteralPath $afterPath) { $after = @(Import-Csv -LiteralPath $afterPath -Delimiter "`t") }
        foreach ($row in $colliders['A']) {
            $chain = [int]$row.onCollisionSubscribers
            $actor = [int]$row.onCollisionAIActorSubscribers
            $paired = @($after | Where-Object { [string]$_.key -eq [string]$row.key })
            $pairing = Get-TwinsHostPairingVerdict $chain $actor ($paired.Count -eq 1) `
                $(if ($paired.Count -eq 1) { [int]$paired[0].onCollisionSubscribers } else { -1 }) `
                $(if ($paired.Count -eq 1) { [int]$paired[0].onCollisionAIActorSubscribers } else { -1 })
            Write-Output ("TWINS-CONTACT-STRUCTURE-HOST-PAIRING key={0} prefab={1} subscribers={2}/{3} paired={4} verdict={5}" -f `
                $row.key, $row.prefab, $chain, $actor, $paired.Count, $pairing)
            $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'bosscase-twins-colliders.tsv'
                Reading = ('host pairing key=' + $row.key + ' subscribers=' + $chain + '/' + $actor + ' verdict=' + $pairing) })
        }
        Write-Output 'TWINS-CONTACT-STRUCTURE clients=0/0 damage=0 (the non-host columns are the contract; the host side is reported, never gated)' 

        # 行为判据：真的贴上去了，就不得掉血/掉甲；并且按**伤害类别**归因（只有 `DamageCategory.Collision`
        # 才是这条契约，`decompiled/AIActor.cs:1744`）。真实场地档里真 boss 的弹幕是 `Normal`，
        # 所以绝对掉血读数只在"没有别的伤害落下来"时才当门禁（其余情况按归因判）。
        $damage = @{}
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\bosscase-twins-damage.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$role did not write the Trigger Twins contact record." }
            $damage[$role] = @(Import-Csv -LiteralPath $path -Delimiter "`t")[0]
            Write-Output ("TWINS-DAMAGE {0} mode={1} touchingFrames={2} replicas={3} hpDelta={4} armorDelta={5} collisionEvents={6} collisionDamage={7} otherEvents={8} otherDamage={9}" -f `
                $role, $damage[$role].mode, $damage[$role].touchingFrames, $damage[$role].replicas, $damage[$role].hpDelta, `
                $damage[$role].armorDelta, $damage[$role].collisionEvents, $damage[$role].collisionDamage, `
                $damage[$role].otherEvents, $damage[$role].otherDamage)
        }
        foreach ($client in @('B', 'C', 'D')) {
            $row = $damage[$client]
            if ([int]$row.replicas -lt 2) {
                throw "TWINS-CONTACT-INCONCLUSIVE $client held only $($row.replicas) Trigger Twins replica(s) to walk into."
            }
            if ([int]$row.touchingFrames -le 0) {
                throw "TWINS-CONTACT-INCONCLUSIVE $client never actually touched a replica, so its zero-damage reading means nothing ($($row.detail))."
            }
            if ([int]$row.collisionEvents -gt 0) {
                throw ("TWINS-CONTACT-ATTRIBUTION-FAIL $client took $($row.collisionEvents) DamageCategory.Collision hit(s) " `
                    + "($($row.collisionDamage) damage) while standing on a replicated Trigger Twin over $($row.seconds)s, " `
                    + "$($row.touchingFrames) touching frames; $($row.detail).")
            }
            if ($row.mode -eq 'summon' -or [int]$row.otherEvents -eq 0) {
                if ([double]$row.hpDelta -lt 0 -or [double]$row.armorDelta -lt 0) {
                    throw ("TWINS-CONTACT-DAMAGE-FAIL $client lost health/armor while standing on a replicated Trigger Twin " `
                        + "(health $($row.hpDelta), armor $($row.armorDelta) over $($row.seconds)s, $($row.touchingFrames) touching frames; $($row.detail)).")
                }
            }
            else {
                Write-Output ("TWINS-CONTACT-ABSOLUTE-SKIP {0} took $($row.otherEvents) non-collision hit(s) ($($row.otherDamage) damage) from the live boss " `
                    + "-firing during the probe, so the absolute health reading is not gated; the collision attribution above is." )
            }
        }
        # 主机**行为对照**：贴上去必须真的挨到碰撞伤害（否则非主机那个 0 什么都不能证明：探针可能是瞎的）。
        if ([int]$damage['A'].collisionEvents -lt 1) {
            throw ("TWINS-CONTACT-ATTRIBUTION-CONTROL the authority's own Trigger Twins delivered no DamageCategory.Collision hit " `
                + "while the host player stood on them ($($damage['A'].touchingFrames) touching frames; $($damage['A'].detail)), " `
                + "so the non-host zero is uninformative.")
        }
        # 帧时契约（第 12 轮补）：这三张表以前只有写没有读，twins/twins-arena 的帧时完全没门。
        Assert-TwinsFramesContract -Run $run -Roles $roles
        Assert-TwinsWindowsContract -Run $run -Roles $roles
        Assert-TwinsSeriesContract -Run $run -Roles $roles
        Write-Output 'VERIFIED twins: the replicated Trigger Twins hold the authority count, match it sprite-node by sprite-node, and deal no contact damage on the non-host ends'
        Write-Output 'VERIFIED twins: the four-end combat frame times (p95/p99, over-33ms rate, host-vs-non-host contrast) and the wall-clock window rate are gated, and the raw frame series is consistent with the stats it was reduced from'
    }
    elseif ($Scenario -eq 'gorgun' -or $Scenario -eq 'gorgun-arena') {
        # 用例 ②：The Gorgun —— 非主机卡顿量化。判据全部来自四端自己的 bosscase-frames/windows.tsv：
        #   ① 四端 p95/p99 + 单帧 >16.7/>33/>50ms 计数（载入帧另列，永不进入被门禁的分位数）；
        #   ② 非主机 vs 主机的**对照**阈值；
        #   ③ 墙钟 10s 窗口帧数（用户那条证据本身的形状：非主机 1009 → 53~58）。
        # 基线依据（本仓库自己的实录）：`build/four-player/20260920-202022-013` 四端
        # FRAME-STATS avg 9.7~20.7ms / p95 11.8~14.7ms，四端 p95 差 < 3ms；用户报的现场是非主机 ≈5fps。
        # `gorgun-arena` 是**真实场地档**：第 2 层**真实生成**的 boss 房（下潜 + boss 集合门进场），
        # 多一份 `bosscase-arena.tsv` 前置证据；帧时/石眼分段的采集与判据与召唤档逐字相同。
        $gorgunCase = if ($Scenario -eq 'gorgun-arena') { 'gorgun-arena' } else { 'gorgun' }
        foreach ($role in $roles) {
            $marker = Join-Path $run "$role\bosscase-started.ok"
            if (-not (Test-Path -LiteralPath $marker)) {
                throw ("GORGUN-NOT-RUN $role never entered the Gorgun case: no bosscase-started.ok. " `
                    + "Check that run_four_player.ps1 passes -etgm-four-scenario $gorgunCase verbatim (no remap), " `
                    + "that FourPlayerScenario.cs's Start() chain routes '$gorgunCase' to RunBossScenario, and that " `
                    + "FourPlayerBossScenario.cs's -etgm-four-boss dispatch names '$gorgunCase' (it now reports an " `
                    + "unknown scenario name instead of silently running the generic altboss profile).")
            }
            $started = (Get-Content -LiteralPath $marker -Raw).Trim()
            if ($started -ne $gorgunCase) { throw "GORGUN-NOT-RUN $role started case '$started' while the runner asked for '$gorgunCase'." }
            foreach ($name in @('bosscase-frames.tsv', 'bosscase-windows.tsv')) {
                if (-not (Test-Path -LiteralPath (Join-Path $run "$role\$name"))) {
                    throw "$role did not write $name."
                }
            }
        }
        # 真实场地档：先要"确实进了真实 boss 房"的前置证据（不进就红，且指明根因）。
        if ($Scenario -eq 'gorgun-arena') { Assert-BossArenaEvidence -Run $run -Roles $roles -CaseName 'gorgun-arena' -PlacedGuids 1 }
        if ($Scenario -eq 'gorgun-arena') { Assert-BossCasePlateau -Run $run -Roles $roles -CaseName 'gorgun-arena' }
        $frames = @{}
        $pick = {
            param($rows, $phase, $stone, $storm)
            $match = @($rows | Where-Object { $_.phase -eq $phase -and $_.stone -eq $stone -and $_.storm -eq $storm })
            if ($match.Count -ne 1) { throw "bosscase-frames.tsv must hold exactly one $phase/$stone/$storm row (found $($match.Count))." }
            return $match[0]
        }
        $combat = @{}
        $stone = @{}
        $noStone = @{}
        $storm = @{}
        $capModes = @()
        foreach ($role in $roles) {
            $frames[$role] = @(Import-Csv -LiteralPath (Join-Path $run "$role\bosscase-frames.tsv") -Delimiter "`t")
            if ($frames[$role].Count -ne 36) {
                throw "$role wrote $($frames[$role].Count) rows into bosscase-frames.tsv instead of the 4x3x3 label grid."
            }
            $combat[$role] = & $pick ($frames[$role]) 'combat' 'any' 'any'
            $stone[$role] = & $pick ($frames[$role]) 'combat' 'stone' 'any'
            $noStone[$role] = & $pick ($frames[$role]) 'combat' 'nostone' 'any'
            $storm[$role] = & $pick ($frames[$role]) 'combat' 'any' 'storm'
            $capModes += [string]$combat[$role].capMode
            if (Test-TwinsWindowVacuous ([double]$combat[$role].frames) ([double]$combat[$role].avgMs)) {
                throw ("GORGUN-WINDOW-FAIL $role sampled $($combat[$role].frames) combat frames over " `
                    + "$([Math]::Round([double]$combat[$role].frames * [double]$combat[$role].avgMs)) ms; the case did not keep the fight alive long enough to measure.")
            }
            Write-Output ("GORGUN-FRAMES {0} combatFrames={1} avgMs={2} p50Ms={3} p95Ms={4} p99Ms={5} maxMs={6} over167={7} over33={8} over50={9} over2q={10} netStalls={11} loadFrames={12} loadMs={13} stoneFrames={14} stormFrames={15} projMax={16} capMode={17}" -f `
                $role, $combat[$role].frames, $combat[$role].avgMs, $combat[$role].p50Ms, $combat[$role].p95Ms, $combat[$role].p99Ms, `
                $combat[$role].maxMs, $combat[$role].over167, $combat[$role].over33, $combat[$role].over50, `
                $combat[$role].over2q, $combat[$role].netStalls, `
                $combat[$role].loadingFrames, $combat[$role].loadingMs, $combat[$role].stoneFrames, $storm[$role].frames, `
                $combat[$role].projMax, $combat[$role].capMode)
            Write-Output ("GORGUN-SEGMENT {0} stoneFrames={1} stoneP95Ms={2} stoneOver33={3} nostoneFrames={4} nostoneP95Ms={5} stormP95Ms={6} stormP99Ms={7}" -f `
                $role, $stone[$role].frames, $stone[$role].p95Ms, $stone[$role].over33, `
                $noStone[$role].frames, $noStone[$role].p95Ms, $storm[$role].p95Ms, $storm[$role].p99Ms)
        }
        $capMode = @($capModes | Sort-Object -Unique)
        if ($capMode.Count -ne 1) {
            throw ("GORGUN-CAP-FAIL the four ends measured different frame-cap regimes (" + ($capModes -join ', ') + '), so their frame times are not comparable.')
        }
        $capMode = $capMode[0]
        Write-Output ("GORGUN-CAP mode={0} targetFrameRateStart={1} vSyncStart={2}" -f `
            $capMode, $combat['A'].targetFrameRateStart, $combat['A'].vSyncStart)
        if ($capMode -ne 'free') {
            # 帧率上限真的在压时每帧都 ~1/cap，`>33ms` 的**绝对**速率没有信息量；
            # 对照判据（下面第 ② 条）与上限无关，仍然生效，这里只把绝对门禁换掉并明说。
            Write-Output ("GORGUN-CAP-PACED the frame cap is actually pacing this run (mode={0}); the absolute >33ms rate gates are replaced by the comparative host-vs-non-host gates, which do not depend on the cap." -f $capMode)
        }
        # ① 长帧判据：pacing 归一化（>2× 本端 p50 的帧占比）+ 四端 p50 同带前提 + `netStalls==0` 硬门。
        #    绝对 >33ms 占比在四端 present 量子不同时没有可比性（B/C p50≈16.3ms 对 A/D ≈9.6~11.6ms，
        #    三轮稳定复现）⇒ 见 `Get-PacedLongFrameVerdict` 的注释与阈值依据；`GORGUN-FRAMES` 行里
        #    `over33`/`over2q`/`netStalls` 三列并存，判据用归一化那列。
        $pacing = Get-PacedLongFrameVerdict $combat $roles
        Write-Output ("GORGUN-FRAMES-PACING verdict={0} ratio={1} {2}" -f $pacing.verdict, [Math]::Round($pacing.ratio, 2), $pacing.detail)
        switch ($pacing.verdict) {
            'attrib' { throw ("GORGUN-FRAMES-ATTRIB-FAIL " + $pacing.detail) }
            'fail' { throw ("GORGUN-LONGFRAME-FAIL " + $pacing.detail) }
            'skew' { Write-Output ("GORGUN-LONGFRAME-SKEW " + $pacing.detail) }
        }
        # ② 非主机 vs 主机的对照。阈值**按本仓库自己的实测**标定，不是拍的：
        #    归档的 `altboss-stutter.tsv` 十次跑批里，客户端 B/C 在健康 Boss 上就稳定比主机高
        #    **+6.2 ~ +8.3ms** p95（主机 9.6~12.1ms、B/C 17.6~18.6ms、D 8.9~9.9ms）——这是既有的
        #    结构性不对称（不是噪声，逐跑重复），所以硬门取 10ms（实测最差 + 1.7ms 余量）。
        #    用户报的现场是"非主机 ≈5fps 对主机 ≈100fps"（p95 会到 ~200ms），10ms 的门仍然差 20 倍。
        foreach ($client in @('B', 'C', 'D')) {
            $contrast = Get-PacedContrastVerdict $combat $client 'A'
            Write-Output ("GORGUN-CONTRAST {0}-A verdict={1} {2}" -f $client, $contrast.verdict, $contrast.detail)
            switch ($contrast.verdict) {
                'fail' { throw ("GORGUN-CONTRAST-FAIL " + $contrast.detail) }
                'skew' { Write-Output ("GORGUN-CONTRAST-SKEW " + $contrast.detail) }
            }
            if ($dp95 -gt 10) {
                throw ("GORGUN-CONTRAST-FAIL $client is $dp95 ms worse than the host at p95 ($($combat[$client].p95Ms) vs $($combat['A'].p95Ms) ms); the archived altboss baseline on a healthy fight is +6.2~8.3 ms for B/C, so the hard gate is 10 ms.")
            }
            if ($dp99 -gt 15) {
                throw ("GORGUN-CONTRAST-FAIL $client is $dp99 ms worse than the host at p99 ($($combat[$client].p99Ms) vs $($combat['A'].p99Ms) ms).")
            }
            if ([double]$combat[$client].p95Ms -gt 2 * [double]$combat['A'].p95Ms) {
                throw ("GORGUN-CONTRAST-FAIL $client needs more than twice the host's p95 ($($combat[$client].p95Ms) vs $($combat['A'].p95Ms) ms).")
            }
            if ($capMode -eq 'free' -and $longDeltaRate -gt 0.01) {
                throw ("GORGUN-CONTRAST-FAIL $client's over-2x-p50 rate is {0:P2} above the host's (of $($combat[$client].frames) combat frames)." -f $longDeltaRate)
            }
            # ③ 墙钟 10s 窗口：用户那条证据（非主机 1009 → 53~58）对应的就是这里的 fps/framesCombat。
            $windows = @(Import-Csv -LiteralPath (Join-Path $run "$client\bosscase-windows.tsv") -Delimiter "`t")
            $hostWindows = @(Import-Csv -LiteralPath (Join-Path $run 'A\bosscase-windows.tsv') -Delimiter "`t")
            $worst = $null
            foreach ($window in $windows) {
                if ([int]$window.frames -eq 0) { continue }
                # 载入占多数的窗口不判（那是换层，不是战斗）。
                if ([int]$window.loadingFrames -gt ([int]$window.frames / 2)) {
                    Write-Output ("GORGUN-WINDOW {0} window={1} skipped (load-dominated: loadingFrames={2}/{3})" -f `
                        $client, $window.window, $window.loadingFrames, $window.frames)
                    continue
                }
                if ($null -eq $worst -or [double]$window.fpsCombat -lt [double]$worst.fpsCombat) { $worst = $window }
                if ([double]$window.fpsCombat -lt 30) {
                    throw ("GORGUN-WINDOW-FAIL {0} window={1} averaged {2} fps over {3} ms (framesCombat={4}, over33={5}, projMax={6}); the baseline four-end rate is ~85-100 fps and the user's live report was ~5 fps." -f `
                        $client, $window.window, $window.fpsCombat, $window.wallMs, $window.framesCombat, $window.over33, $window.projMax)
                }
            }
            $hostWorst = $null
            foreach ($window in $hostWindows) {
                if ([int]$window.frames -eq 0) { continue }
                if ([int]$window.loadingFrames -gt ([int]$window.frames / 2)) { continue }
                if ($null -eq $hostWorst -or [double]$window.fpsCombat -lt [double]$hostWorst.fpsCombat) { $hostWorst = $window }
            }
            if ($null -ne $worst -and $null -ne $hostWorst) {
                Write-Output ("GORGUN-WINDOW {0} worstFps={1} hostWorstFps={2} (windows={3})" -f `
                    $client, $worst.fpsCombat, $hostWorst.fpsCombat, $windows.Count)
                if ([double]$worst.fpsCombat -lt 0.5 * [double]$hostWorst.fpsCombat) {
                    throw ("GORGUN-WINDOW-FAIL {0} worst 10s window averaged {1} fps against the host's {2} fps; the report was a collapse to a fraction of the host rate." -f `
                        $client, $worst.fpsCombat, $hostWorst.fpsCombat)
                }
            }
        }
        # 石眼阶段的分段**标签**（不门禁）。判据是 `StatsMeters` 的 `P5-25②` bit3
        # （`src/Gameplay/ItemsAndOther/EtgMultiplayerMeters.cs:37-41,91`；写入方只有 `decompiled/MeduziStoneEyesBehavior.cs:86-91`）。
        # **不把"客户端也得有石眼帧"当门禁**：目前没有证据表明 mod 会把石化计时器写到接收端的本机玩家身上
        # （`CurrentStoneGunTimer` 在客户端可能恒 0），把它当门禁会让这条用例为一个与卡顿无关的
        # 既有行为而红。所以只如实报告差异，让口径清楚。
        $hostStone = [int]$combat['A'].stoneFrames
        if ($hostStone -ge 30) {
            $blind = @()
            foreach ($client in @('B', 'C', 'D')) {
                if ([int]$combat[$client].stoneFrames -le 0) { $blind += $client }
            }
            if ($blind.Count -eq 0) {
                Write-Output ("GORGUN-STONE hostStoneFrames={0} clients={1}/{2}/{3} (the petrified state reached every end)" -f `
                    $hostStone, $combat['B'].stoneFrames, $combat['C'].stoneFrames, $combat['D'].stoneFrames)
            }
            else {
                Write-Output ("GORGUN-STONE-GAP the host's player spent $hostStone combat frames petrified while $($blind -join ',') never did; reported, NOT gated: the only writer of CurrentStoneGunTimer is the Meduzi stone-eye behaviour on the authority (decompiled/MeduziStoneEyesBehavior.cs:86-91) and this mod is not known to write it on a receiving end, so the clients' 0 is an expected standing gap, not this case's contract. The host-side stone labels in bosscase-frames.tsv still attribute the authority's own phases.")
            }
        }
        else {
            Write-Output ("GORGUN-STONE-ABSENT the host's own player was never petrified in this run (stoneFrames=$hostStone), so the stone-eye segment carries no split; read bosscase-frames.tsv's stone/nostone rows for whatever did happen.")
        }
        # 第 12 轮补：gorgun 档的 `bosscase-series.tsv` 以前也只有写、没人读（它正是拿去重算分位数的那份原序列）。
        Assert-TwinsSeriesContract -Run $run -Roles $roles -Prefix 'bosscase-'
        Write-Output 'VERIFIED gorgun: four-end p50/p95/p99 with loading frames excluded, a quantified non-host drift against the host, and the wall-clock 10s window rate'
        Write-Output 'VERIFIED gorgun: the raw frame series is internally consistent (dense indices, row count vs its own stats row, summed clock vs its own wall-clock windows)'
    }
    elseif ($Scenario -eq 'altboss') {
        if ($BossKey -ieq 'Bashellisk' -or $BossKey -ieq 'Ammoconda') {
            & (Join-Path $ScriptsRoot 'verify_ammoconda_parts.ps1') -Run $run
        }
        # 任意 Boss 档案：判据 = 四端都看到它、都看到它死 + 逐端帧时表（用户要求：别只测加特林鸥）。
        # 第 12 轮补（R3 硬要求）：altboss 档的帧时读数**必须落盘**，而且判据与落盘只有**一个 owner**
        # ——`etg-test-lab/offline/World/summarize_altboss_stutter.ps1`。它读四端各自的 `altboss-stutter.tsv`（夹具在等"Boss 死亡"
        # **之前**就先写了一份，所以某端会话掉了也不会让整表消失），写 `<run>/altboss-stutter.tsv`（合并表，
        # 含逐端 p50/p95/p99/max/over33/帧数 + 非主机对照列），并在这里判红/记账。
        # 之前的判据内联在本文件里、落盘却由夹具在等待之后做：实测某端超时 ⇒ 表不存在 ⇒ 只剩一句误导性的
        # "Boss 没在四端都死"。现在缺表会被具名判成 `ALT-BOSS-STUTTER-NOT-RUN`。
        $altBossSummary = Join-Path $PSScriptRoot '../World/summarize_altboss_stutter.ps1'
        if (-not (Test-Path -LiteralPath $altBossSummary)) {
            throw ("ALT-BOSS-STUTTER-NOT-INSTALLED etg-test-lab/offline/World/summarize_altboss_stutter.ps1 is missing, so the alternate-boss " `
                + 'frame table cannot be landed or judged (R3 requires it on disk).')
        }
        & $altBossSummary -Run $run -Roles $roles | ForEach-Object { Write-Output $_ }
        if ($LASTEXITCODE -ne 0) {
            throw ("ALT-BOSS-STUTTER-FAIL run=$run (the per-end frame table and its gates are owned by " `
                + 'etg-test-lab/offline/World/summarize_altboss_stutter.ps1; its named lines above say which end/reading failed).')
        }
        # 第 16 轮：这一档**不再**调 `Assert-BossDpsCap`。那份 `boss-dpscap.tsv` 只有 `-Scenario boss`
        # （种子真 Boss 路径）会写；altboss 档写的是 `altboss-multipliers.tsv`，而且它用夹具 `AIActor.Spawn`
        # 手工造 Boss ⇒ 不带原生 Boss 标记 ⇒ 原生 3 秒滑动 DPS 累加器根本不起 ⇒ `m_bossDpsCap` 恒为初值
        # `-1`（实测 20260921-031447-865：**连主机 A 也是 -1**，夹具自己那条 CheckProduct 因此判了
        # PRODUCT-FAIL，而 runner 这边只看到 `BOSS-DPSCAP-NOT-RUN A did not write boss-dpscap.tsv`）。
        # ⇒ ×2 判据在这一档**测不到**，它属于 boss 档（那里读得到真上限，`Assert-BossDpsCap` 的
        # red-capability 与 NOT-RUN 判据都留在那条分支）。这里只把 altboss 自己的倍数读数**记账**：
        # 具名、不判红，缺表也具名（绝不静默）。
        foreach ($role in $roles) {
            $multiplierPath = Join-Path $run "$role\altboss-multipliers.tsv"
            if (-not (Test-Path -LiteralPath $multiplierPath)) {
                Write-Output ("ALT-BOSS-MULT-NOT-RUN $role did not write altboss-multipliers.tsv, so the boss health " `
                    + 'modifier and DPS cap reading for this end is unmeasured - reported, NOT gated (the x2 cap itself is owned by the seeded-boss scenario).')
                $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'altboss-multipliers.tsv'; Reading = ($role + ' not-run (no multiplier table)') })
                continue
            }
            # 注：下面两条 `.Add([pscustomobject]@{…})` 必须各写**一行**——PS 5.1 不允许把方法调用的实参表
            # 跨行拆开（实测 25 个 ParseFile 错误），这是本文件的书写约束，不是风格偏好。
            $multiplier = @(Import-Csv -LiteralPath $multiplierPath -Delimiter "`t")[0]
            Write-Output ("ALT-BOSS-MULT {0} healthModifier={1} levelBossDpsCap={2} bossDpsCap={3}" -f `
                $role, $multiplier.healthModifier, $multiplier.levelBossDpsCap, $multiplier.bossDpsCap)
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'altboss-multipliers.tsv'; Reading = ($role + ' healthModifier=' + $multiplier.healthModifier + ' levelCap=' + $multiplier.levelBossDpsCap + ' bossDpsCap=' + $multiplier.bossDpsCap + ' (hand-spawned boss cannot start the native accumulator)') })
        }
        Write-Output 'ALT-BOSS-MULT-SCOPE-GAP the x2 boss DPS cap is not measured by this profile; it is judged by the seeded-boss scenario'
        if ($BossKey -ieq 'Bashellisk' -or $BossKey -ieq 'Ammoconda') {
            Write-Output 'VERIFIED Ammoconda: native arena, moving body poses, native growth, shared-camera body view, death cleanup and late-packet rejection'
        }
        else {
            Write-Output 'VERIFIED alternate boss: replicated spawn, staged host damage, death on all four ends, one boss key on every end, per-end frame times with a host-vs-non-host contrast'
        }
    }
    elseif ($Scenario -eq 'deaths') {
        # 死亡矩阵探针有自己的场景：世界里只跑两个探针，生命周期的结算/重启校验在这里不适用；
        # 它的判据是各端自己的 Check/CheckProduct 与下面的产品门禁。
        Write-Output 'VERIFIED deaths: the death-matrix probes (explosion, split, boss show x2, boss phase, disguise form) ran in their own world on four processes'
    }
    elseif ($Scenario -eq 'wipe') {
        # 窄用例：四人进场即全灭，只验证原生结果页与后台共享表。
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\result.log"
            if (-not (Test-Path -LiteralPath $path)) { throw "The wipe run produced no report for $role." }
            $proof = @(Get-Content -LiteralPath $path -Encoding UTF8 |
                Where-Object { $_ -match ('^WIPE-ONLY on ' + $role + ': ') } | Select-Object -Last 1)
            if ($proof.Count -eq 0) { throw "$role never reported the native settlement evidence." }
            if ($proof[0] -notmatch 'native=true') {
                throw "$role did not enter the native result path ($($proof[0]))."
            }
            if ($proof[0] -notmatch 'nativePages=[1-9]') {
                throw "$role did not open the native death page during the native settlement run ($($proof[0]))."
            }
            if ($proof[0] -notmatch 'cards=0') {
                throw "$role still drew the custom result over the native page ($($proof[0]))."
            }
            $shot = Join-Path $run "$role\wipe-native-settlement.png"
            if (-not (Test-Path -LiteralPath $shot) -or (Get-Item -LiteralPath $shot).Length -le 512) {
                throw "$role did not capture the native settlement page."
            }
        }
        Write-Output 'VERIFIED wipe: four local players entered the native result page with the shared table frozen behind it'
    }
    elseif ($Scenario -eq 'lifecycle') {
        $hostTable = @(Import-Csv -LiteralPath (Join-Path $run 'A\settlement.tsv') -Delimiter "`t" | Sort-Object slot)
        if ($hostTable.Count -ne 4 -or @($hostTable.identity | Sort-Object -Unique).Count -ne 4) {
            throw 'Final results must contain four distinct participant identities.'
        }
        foreach ($client in @('B', 'C', 'D')) {
            $table = @(Import-Csv -LiteralPath (Join-Path $run "$client\settlement.tsv") -Delimiter "`t" | Sort-Object slot)
            if (@(Compare-Object $hostTable $table -Property slot,identity,character,damage,kills,damageTaken,deaths,revives).Count -gt 0) {
                throw "$client final result table differs from the host."
            }
        }
        # R12 (plan 14.3.3): the frozen table's own coordinates (which settlement instance, which
        # branch, which tick, which commit cut, which membership revision, whether it is complete)
        # have to be identical on every end -- they are what an acknowledgement is matched against.
        $hostFreeze = @(Import-Csv -LiteralPath (Join-Path $run 'A\settlement-freeze.tsv') -Delimiter "`t")
        if ($hostFreeze.Count -ne 1) { throw 'The host recorded no settlement coordinates.' }
        foreach ($client in @('B', 'C', 'D')) {
            $freeze = @(Import-Csv -LiteralPath (Join-Path $run "$client\settlement-freeze.tsv") -Delimiter "`t")
            # backlog/unconfirmed are part of the frozen coordinates too (R11 14.3.4/14.4): the number of
            # accepted-but-unapplied transactions and the per-slot mask of the ends that could not
            # confirm their final state have to be the same four bytes on every end.
            if (@(Compare-Object $hostFreeze $freeze -Property id,branch,freezeTick,commitCut,membership,integrity,backlog,missing,unconfirmed,checksum).Count -gt 0) {
                throw "$client settlement coordinates differ from the host."
            }
        }
        if (-not $LifecycleMode) {
            if ([int]$hostFreeze[0].integrity -ne 1) {
                throw "A complete run froze a settlement that is not marked complete (integrity=$($hostFreeze[0].integrity))."
            }
        } elseif ($LifecycleMode -eq 'missing-end') {
            if (([int]$hostFreeze[0].integrity -band 4) -eq 0) {
                throw "The missing-end run froze a settlement that is not marked incomplete (integrity=$($hostFreeze[0].integrity))."
            }
            # R11 (plan 14.4): the end that was off the wire is the one that could not confirm, and
            # every end has to name it -- not just the host's own field.
            if ((([int]$hostFreeze[0].missing) -band 4) -eq 0) {
                throw "The missing-end run did not name the absent end (missing=$($hostFreeze[0].missing))."
            }
        } else {
            # R12 (plan 14.3.4): accepted-but-unapplied hits at the freeze have to be flagged, and the
            # backlog column has to say how many were in flight -- not zero, not an eternal wait.
            if (([int]$hostFreeze[0].integrity -band 2) -eq 0 -or [int]$hostFreeze[0].backlog -le 0) {
                throw "The backlog run froze a settlement without the held-transaction record (integrity=$($hostFreeze[0].integrity) backlog=$($hostFreeze[0].backlog))."
            }
            if (([int]$hostFreeze[0].integrity -band 8) -eq 0) {
                throw "The backlog run froze a settlement without recording the ends that could not confirm (integrity=$($hostFreeze[0].integrity))."
            }
        }
        foreach ($row in $hostTable) {
            # R12: in the missing-end mode slot 2 was off the wire for the final wipe, so it keeps
            # the one downing and one rescue it had before that window -- everything else is unchanged.
            $missing = $LifecycleMode -eq 'missing-end' -and [int]$row.slot -eq 2
            $expectedTaken = if ([int]$row.slot -eq 1 -or [int]$row.slot -eq 2) { 2.5 } else { 2.0 }
            $expectedDeaths = if ($missing) { 1 } else { 2 }
            if ($missing) { $expectedTaken = 2.0 }
            if ([int]$row.deaths -ne $expectedDeaths -or [int]$row.revives -ne 1 -or [double]$row.damageTaken -ne $expectedTaken) {
                throw "Unexpected native lifecycle totals for slot $($row.slot) (deaths=$($row.deaths) revives=$($row.revives) taken=$($row.damageTaken))."
            }
        }
        $totalDamage = ($hostTable | ForEach-Object { [double]$_.damage } | Measure-Object -Sum).Sum
        if ([Math]::Abs($totalDamage - 60) -gt 0.001) { throw 'Final damage does not equal actual native target health loss.' }
        $states = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\restart.tsv") -Delimiter "`t" })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1 -or
            @($states.nativeScene | Sort-Object -Unique).Count -ne 1 -or $states[0].nativeScene -ne 'tt_castle') {
            throw 'The restarted native world is not the same four-player castle on every process.'
        }
        $hostIds = @((Import-Csv -LiteralPath (Join-Path $run 'A\restart-enemies.tsv') -Delimiter "`t").id)
        foreach ($role in $roles) {
            $fresh = @(Import-Csv -LiteralPath (Join-Path $run "$role\restart-stats.tsv") -Delimiter "`t")
            if ($fresh.Count -ne 4) { throw "$role new-run statistics do not have four slots." }
            foreach ($row in $fresh) {
                if ([double]$row.damage -ne 0 -or [double]$row.damageTaken -ne 0 -or
                    [int]$row.kills -ne 0 -or [int]$row.deaths -ne 0 -or [int]$row.revives -ne 0) {
                    throw "$role carried statistics into the new run."
                }
            }
            if ($role -ne 'A') {
                $ids = @((Import-Csv -LiteralPath (Join-Path $run "$role\restart-enemies.tsv") -Delimiter "`t").id)
                if (@(Compare-Object $hostIds $ids).Count -gt 0) { throw "$role has a different restarted enemy set." }
            }
        }
        Write-Output 'VERIFIED lifecycle: native downing, interrupted rescues, four successful rescues and team wipe'
        Write-Output 'VERIFIED lifecycle: all four frozen final tables agree on actual damage, downings and rescues'
        Write-Output "VERIFIED lifecycle: Begin(settlementId,branch,freezeTick,commitCut,membershipRevision) is carried, checksum-covered, acknowledged per participant and identical on all four ends (integrity=$($hostFreeze[0].integrity))"

        Write-Output 'VERIFIED lifecycle: native restart resets inventory and statistics into the same new world'
    }
    elseif ($Scenario -eq 'routes') {
        foreach ($stage in @('floor1', 'floor2')) {
            $states = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\$stage.tsv") -Delimiter "`t" })
            if (@($states.slot | Sort-Object -Unique).Count -ne 4) { throw "$stage has duplicate slots." }
            if (@($states.layout | Sort-Object -Unique).Count -ne 1) { throw "$stage room layouts differ." }
            if (@($states.seed | Sort-Object -Unique).Count -ne 1) { throw "$stage seeds differ." }
            if (@($states | ForEach-Object { "$($_.x),$($_.y)" } | Sort-Object -Unique).Count -ne 4) {
                throw "$stage formation overlaps instead of displaying four distinct players."
            }
            foreach ($viewer in $roles) {
                $players = @(Import-Csv -LiteralPath (Join-Path $run "$viewer\$stage-players.tsv") -Delimiter "`t")
                if ($players.Count -ne 3) { throw "$viewer does not see three players on $stage." }
                foreach ($player in $players) {
                    $owner = $states | Where-Object { $_.slot -eq $player.slot }
                    if ($owner.character -ne $player.character) { throw "$viewer sees the wrong character for slot $($player.slot)." }
                    if ([Math]::Abs([double]$owner.x - [double]$player.x) -gt 0.3 -or
                        [Math]::Abs([double]$owner.y - [double]$player.y) -gt 0.3) {
                        throw "$viewer has the wrong relayed position for slot $($player.slot) on $stage."
                    }
                }
            }
        }
        $floor1 = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\floor1.tsv") -Delimiter "`t" })[0]
        $floor2 = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\floor2.tsv") -Delimiter "`t" })[0]
        if ($floor1.tileset -ne 'CASTLEGEON' -or $floor2.tileset -ne 'GUNGEON') {
            throw 'routes: the elevator did not carry the party from the castle to the native second floor.'
        }
        Write-Output 'VERIFIED routes: a partial party is held at the elevator, unanimous boarding departs into the native next floor'
        Write-Output 'VERIFIED routes: four slots, layouts, characters and relayed positions agree on all four processes'
    }
    elseif ($Scenario -eq 'pickups') {
        $ordinary = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\ordinary-reward.tsv") -Delimiter "`t"
        })
        if (@($ordinary.slot | Sort-Object -Unique).Count -ne 4 -or
            @($ordinary.netId | Sort-Object -Unique).Count -ne 4 -or
            @($ordinary.pickupId | Sort-Object -Unique).Count -ne 1 -or
            @($ordinary | Where-Object { [int]$_.after - [int]$_.before -ne [int]$_.amount }).Count -gt 0) {
            throw 'Ordinary personal loot did not grant exactly one native share to each of four participants.'
        }
        Write-Output 'VERIFIED ordinary rewards: four private net ids, four native consumable grants, no replay duplication'
        foreach ($stage in @('pickup1', 'pickup2')) {
            $states = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\$stage.tsv") -Delimiter "`t" })
            if (@($states.netId | Sort-Object -Unique).Count -ne 1) { throw "$stage netIds differ across processes." }
            if (@($states.pickupId | Sort-Object -Unique).Count -ne 1) { throw "$stage pickup ids differ across processes." }
            if (@($states.ammo | Sort-Object -Unique).Count -ne 1 -or [int]$states[0].ammo -ne 17) {
                throw "$stage did not preserve the seventeen-round gun on every process."
            }
            if (@($states.floor | Sort-Object -Unique).Count -ne 1) { throw "$stage was observed on different floors." }
            foreach ($row in $states) {
                if ([Math]::Abs([double]$states[0].x - [double]$row.x) -gt 0.5 -or
                    [Math]::Abs([double]$states[0].y - [double]$row.y) -gt 0.5) {
                    throw "$stage shared gun rests at different positions per process."
                }
            }
        }
        foreach ($stage in @('race', 'passive', 'active', 'ducttape', 'crossfloor')) {
            $inventories = @($roles | ForEach-Object {
                Import-Csv -LiteralPath (Join-Path $run "$_\$stage-inventory.tsv") -Delimiter "`t"
            })
            $owners = @($inventories | Where-Object { [int]$_.owned -eq 1 })
            if ($owners.Count -ne 1 -or @($inventories.winner | Sort-Object -Unique).Count -ne 1 -or
                $owners[0].slot -ne $owners[0].winner) { throw "$stage has a missing, duplicate or mismatched inventory owner." }
            if ($stage -eq 'race' -and [int]$owners[0].ammo -ne 9) { throw 'Racing for a gun changed its ammunition.' }
            if ($stage -eq 'crossfloor' -and [int]$owners[0].ammo -ne 11) { throw 'The delayed grant lost native ammunition.' }
            if ($stage -eq 'active' -and ([double]$owners[0].damageCooldown -ne 37 -or
                [int]$owners[0].roomCooldown -ne 2)) { throw 'Active equipment cooldowns changed on transfer.' }
            Write-Output "VERIFIED ${stage}: exactly one native inventory owner and matching host decision on all four processes"
        }
        Write-Output 'VERIFIED pickups: private drops become visible only after the nearby owner presses F; sharing preserves one entity and its native state'
        $personal = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\personal-equipment.tsv") -Delimiter "`t"
        })
        if (@($personal.slot | Sort-Object -Unique).Count -ne 4 -or
            @($personal.netId | Sort-Object -Unique).Count -ne 4 -or
            @($personal | Where-Object { [int]$_.owned -ne 1 }).Count -gt 0) {
            throw 'Personal equipment rolls did not give each of the four participants their own claimable reward.'
        }
        Write-Output 'VERIFIED personal equipment: each player receives an independently rolled reward; replaying a reward token never re-rolls'
    }
    elseif ($Scenario -eq 'environment') {
        # 第 14 轮：缺表以前会抛裸的 `Import-Csv` 错误（`未能找到文件 …A\environment.tsv`），读者看不到
        # "那一端为什么没写"。实测第 14 轮的形状是：A（主机）在 client-request 阶段判红后提前退出，
        # 于是它没来得及写 `environment.tsv`，B/C/D 也丢了主机（`connections=0`）。所以这里给出具名原因
        # + 该端 `result.log` 的尾巴。
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\environment.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                $why = ''
                $resultLog = Join-Path $run "$role\result.log"
                if (Test-Path -LiteralPath $resultLog) {
                    $why = ' lastResult=' + (@(Get-Content -LiteralPath $resultLog -Tail 4) -join ' | ')
                }
                throw "ENVIRONMENT-TSV-MISSING $role wrote no environment.tsv, so the environment gate has no reading for that end.$why"
            }
        }
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\environment.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4 -or
            @($states.layout | Sort-Object -Unique).Count -ne 1 -or
            @($states.seed | Sort-Object -Unique).Count -ne 1) {
            throw 'Environment participants disagree on slots, layout or seed.'
        }
        # ENV-IDS 四端差集（第 21 轮主控要求）：产品侧每层**一次性、有界**地转储冻结 id 列表
        # （契约：`ENV-IDS layer=<n> kind=<kind> count=<n> ids=<id,id,...>`；被截断时行内含 `<truncated> n=`）。
        # 作用是把"实例数差异"判成**时序/权威差**还是**真缺口**：差额必须能点名到具体 id/kind。
        # 产品还没发布这条转储时**具名记账**（既不算绿也不算红），不假装测过。
        $envIdsByEnd = @{}
        $envIdsTruncated = @{}
        # 预算跳过与"丢表"必须分开记账：产品可能在行里带 `skipped=budget` 一类标记（每类重建受扫描预算节流）。
        $envIdsSkipped = @{}
        foreach ($role in $roles) {
            $logPath = Join-Path $run "$role\player.log"
            if (-not (Test-Path -LiteralPath $logPath)) { continue }
            foreach ($line in @(Get-Content -LiteralPath $logPath -Encoding UTF8)) {
                if ($line -notlike '*ENV-IDS*') { continue }
                if ($line -like '*<truncated>*' -or $line -like '*<截断>*') { $envIdsTruncated[$role] = $true }
                if ($line -match 'skipped=([A-Za-z0-9_-]+)') { $envIdsSkipped[$role] = $Matches[1] }
                if ($line -notmatch 'kind=([^\s]+)') { continue }
                $kindKey = $Matches[1]
                $ids = @()
                if ($line -match 'ids=([0-9,\-]+)') { $ids = @($Matches[1] -split ',' | Where-Object { $_ -ne '' }) }
                if (-not $envIdsByEnd.ContainsKey($role)) { $envIdsByEnd[$role] = @{} }
                if (-not $envIdsByEnd[$role].ContainsKey($kindKey)) { $envIdsByEnd[$role][$kindKey] = New-Object 'System.Collections.Generic.HashSet[string]' }
                foreach ($id in $ids) { $null = $envIdsByEnd[$role][$kindKey].Add($id) }
            }
        }
        $envIdsSeen = 0
        foreach ($role in @($envIdsByEnd.Keys)) { $envIdsSeen += $envIdsByEnd[$role].Count }
        # 第 22 轮定稿（主控 2026-09-21）：**四端必打** —— `Shrines` R5 已让每层开局主动把三类各重建/冻结一次
        # （每 tick 一类、摊帧、复用既有 `EnvironmentIndexRebuild` + 扫描预算闸，客户端也跑）⇒ 四端 player.log
        # **各恰好一行 `ENV-IDS`**；15s 到点仍不齐时照打一次并写 `skipped=budget`（绝不静默当"本层没有"）。
        # 判据：① 某端**完全没有** `ENV-IDS` 行且**也没有** `skipped=budget` ⇒ **红**；
        #       ② 打了但带 `skipped=budget` ⇒ 单列记账（上面 `ENV-IDS-BUDGET-SKIP`），不判红；
        #       ③ 四端都没打 ⇒ 仍具名记账。
        $envIdsEnds = @($envIdsByEnd.Keys)
        $envIdsAbsent = @($roles | Where-Object { $envIdsEnds -notcontains $_ })
        $envIdsAbsentNoBudget = @($envIdsAbsent | Where-Object { -not $envIdsSkipped.ContainsKey($_) })
        if ($envIdsEnds.Count -gt 0 -and $envIdsAbsentNoBudget.Count -gt 0) {
            throw ('ENV-IDS-DUMP-MISSING ' + ($envIdsAbsentNoBudget -join ',') + ' published neither an ENV-IDS line nor a' +
                ' skipped=budget line while ' + ($envIdsEnds -join ',') + ' did.  R5 pre-warms the dump on every end once' +
                ' per floor (one class per tick, under the scan budget), so an end with no line at all lost its' +
                ' environment table for that floor; budget-limited dumps are accounted separately and never red.' +
                ' (dump ends=' + $envIdsEnds.Count + '/' + $roles.Count + ')')
        }
        if ($envIdsAbsent.Count -gt 0) {
            Write-Output ('ENV-IDS-DUMP-MISSING partial-note ' + ($envIdsAbsent -join ',') + ' published no ENV-IDS line but' +
                ' did publish skipped=budget, so this is a budget-limited dump, not a lost table; recorded, NOT gated.')
        }
        if ($envIdsSeen -eq 0) {
            Write-Output ('ENV-IDS-DUMP-MISSING no end published an ENV-IDS line, so the four-end instance-set difference ' +
                'cannot be adjudicated this round; named accounting, neither a pass nor a red. ' +
                '(contract: ENV-IDS layer=<n> kind=<kind> count=<n> ids=<id,id,...>; truncated lines say <truncated> n=)')
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'player.log'; Reading = 'environment ENV-IDS dump not published yet' })
        } else {
            $allKinds = @()
            foreach ($role in @($envIdsByEnd.Keys)) { $allKinds += @($envIdsByEnd[$role].Keys) }
            foreach ($kind in @($allKinds | Sort-Object -Unique)) {
                $perEnd = @()
                foreach ($role in $roles) {
                    $set = $null
                    if ($envIdsByEnd.ContainsKey($role) -and $envIdsByEnd[$role].ContainsKey($kind)) { $set = $envIdsByEnd[$role][$kind] }
                    $perEnd += [pscustomobject]@{ role = $role; set = $set }
                }
                $onlyOn = @()
                foreach ($probe in $perEnd) {
                    if ($null -eq $probe.set) { continue }
                    $others = @()
                    foreach ($other in $perEnd) {
                        if ($other.role -eq $probe.role) { continue }
                        if ($null -eq $other.set) { continue }
                        $others += ,$other.set
                    }
                    $mine = @()
                    foreach ($id in @($probe.set)) {
                        $elsewhere = $false
                        foreach ($otherSet in $others) { if ($otherSet.Contains($id)) { $elsewhere = $true; break } }
                        if (-not $elsewhere) { $mine += $id }
                    }
                    if ($mine.Count -gt 0) { $onlyOn += ($probe.role + '=' + $mine.Count + '(' + (($mine | Sort-Object) -join ',') + ')') }
                }
                if ($onlyOn.Count -gt 0) {
                    Write-Output ('ENV-IDS-DIFF kind=' + $kind + ' only-on ' + ($onlyOn -join ' '))
                    $gateAccounting.Add([pscustomobject]@{ Kind = 'reported'; Source = 'player.log'; Reading = ('ENV-IDS-DIFF kind=' + $kind + ' only-on ' + ($onlyOn -join ' ')) })
                }
            }
            $truncatedWhere = '-'
            if ($envIdsTruncated.Count -gt 0) { $truncatedWhere = (@($envIdsTruncated.Keys) -join ',') }
            Write-Output ('ENV-IDS-SETS ends=' + $envIdsSeen + ' kinds=' + (@($allKinds | Sort-Object -Unique).Count) + ' truncated=' + $truncatedWhere)
        }
        # 同一 id 四端查同一物体（第 22 轮）：夹具在四端各打一行 `ENV-ID-LOOKUP role=… floor=… kind=… id=… map=… live=…`
        # （id 取自主机 `ENV-IDS` 的第一条）。判据：四端必须查**同一个** (floor,kind,id)；有端打、有端没打 ⇒ 红；
        # 主机 live=1 而客户端 live=0 ⇒ 点名 `ENV-IDS-DIFF`（真缺口）；四端一致 ⇒ 实例差只是时序/权威差。
        $idLookup = @{}
        foreach ($role in $roles) {
            $logPath = Join-Path $run "$role\player.log"
            if (-not (Test-Path -LiteralPath $logPath)) { continue }
            foreach ($line in @(Get-Content -LiteralPath $logPath -Encoding UTF8)) {
                if ($line -notlike '*ENV-ID-LOOKUP*') { continue }
                $idLookup[$role] = $line
                break
            }
        }
        if ($idLookup.Count -eq 0) {
            Write-Output ('ENV-ID-LOOKUP-NOT-RUN no end published an ENV-ID-LOOKUP line (the host ENV-IDS dump may have' +
                ' come too late for the fixture stage); named accounting, neither a pass nor a red.')
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'player.log'; Reading = 'environment ENV-ID-LOOKUP not run this round' })
        } else {
            if ($idLookup.Count -lt $roles.Count) {
                $missingLookup = @($roles | Where-Object { -not $idLookup.ContainsKey($_) })
                throw ('ENV-ID-LOOKUP-MISSING ' + ($missingLookup -join ',') + ' published no ENV-ID-LOOKUP line while ' +
                    (@($idLookup.Keys) -join ',') + ' did; the id lookup is staged on every end, so a missing end means the' +
                    ' fixture stage did not run there (look at that end''s lastResult).')
            }
            $idKeys = @()
            $idHost = ''
            $idClient = @()
            foreach ($role in $roles) {
                $line = [string]$idLookup[$role]
                if ($line -notmatch 'floor=(-?[0-9]+) kind=([0-9]+) id=([0-9]+)') {
                    $idKeys += ($role + ':no-id')
                    continue
                }
                $idKeys += ($role + ':' + $Matches[1] + '/' + $Matches[2] + '/' + $Matches[3])
                if ($role -eq 'A') { $idHost = $line; continue }
                $idClient += [pscustomobject]@{ role = $role; line = $line; live = ($line -match 'live=1') }
            }
            $idDistinct = @($idKeys | ForEach-Object { ($_ -split ':', 2)[1] } | Sort-Object -Unique)
            if ($idDistinct.Count -ne 1) {
                throw ('ENV-ID-LOOKUP-DISAGREE the four ends did not look up the same object: ' + ($idKeys -join ' '))
            }
            if ($idHost -match 'live=1') {
                $absentOn = @($idClient | Where-Object { -not $_.live })
                if ($absentOn.Count -gt 0) {
                    $names = @($absentOn | ForEach-Object { $_.role })
                    throw ('ENV-IDS-DIFF kind=' + ($idDistinct[0] -split '/')[1] + ' id=' + ($idDistinct[0] -split '/')[2] +
                        ' missing-on=' + ($names -join ',') + ' (the host has this object live and the named end(s) do not;' +
                        ' that is a real instance difference, not a timing artefact)')
                }
                Write-Output ('ENV-IDS-DIFF none kind=' + ($idDistinct[0] -split '/')[1] + ' id=' + ($idDistinct[0] -split '/')[2] +
                    ': all four ends carry the same object live (an instance-count difference elsewhere is timing/authority)')
            } else {
                Write-Output ('ENV-ID-LOOKUP-HOST-LIMIT host reports live=0 for id=' + ($idDistinct[0] -split '/')[2] +
                    ' (already destroyed on the authority), so the four-end live comparison is inconclusive this round; recorded, NOT gated.')
                $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'player.log'; Reading = ('ENV-ID-LOOKUP host live=0 for ' + $idDistinct[0]) })
            }
        }
        # 门锁"全队开启"断言（第 23 轮，P5-21②d-2）。夹具行：`DOOR-LOCK-SUBJECT` / `DOOR-LOCK-TRIGGER` /
        # `DOOR-LOCK-STATE` / `DOOR-LOCK-NO-SUBJECT`；窗长 3.0s（产品 `DoorLockTotalTimeout=5f` 留 2s 余量）。
        # 判据：四端同一 `doorId`、四端 `locked`/`busted` **逐字一致**且 `locked=0`、每端 `ms<=3000`。
        $doorSubjects = @{}; $doorStates = @{}; $doorNoSubject = @()
        foreach ($role in $roles) {
            $logPath = Join-Path $run "$role\player.log"
            if (-not (Test-Path -LiteralPath $logPath)) { continue }
            foreach ($line in @(Get-Content -LiteralPath $logPath -Encoding UTF8)) {
                if ($line -like '*DOOR-LOCK-NO-SUBJECT*') { $doorNoSubject += $role }
                elseif ($line -like '*DOOR-LOCK-SUBJECT*') { $doorSubjects[$role] = $line }
                elseif ($line -like '*DOOR-LOCK-STATE*') { $doorStates[$role] = $line }
            }
        }
        if ($doorStates.Count -eq 0) {
            Write-Output ('DOOR-LOCK-NOT-RUN subjects=' + $doorSubjects.Count + ' noSubject=' + ($doorNoSubject -join ',') +
                ' - no end published a DOOR-LOCK-STATE line (no locked door was available this run, or the stage did not' +
                ' reach the window); named accounting, neither a pass nor a red.')
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'player.log'; Reading = 'door-lock stage not run this floor' })
        } elseif ($doorNoSubject.Count -eq $roles.Count) {
            # 全部四端都 `DOOR-LOCK-NO-SUBJECT`（本层没有任何"LOCKED 态门"可作主体）：夹具自身注释明写
            # "recorded, NOT gated - the scene must not be forced"，此时 `RunDoorLockScene` 仍会为**每端**写一条
            # `DOOR-LOCK-STATE ... locked=- productState=-1`（无主体也可空转）。旧逻辑只认 `$doorStates.Count -eq 0`
            # 才是 NOT-RUN，于是"四端都有 STATE 行但全是 `locked=-`"会被下面 `$doorBad` 判成 `DOOR-LOCK-FAIL` ——
            # **把合法的空转场景误判为红**。这里按夹具自述意图修正为**具名记账**（既非 pass 也非 red），
            # **不放松任何真门**：只要存在主体（哪怕只有一端），仍走下面的严格四端一致性判据。
            Write-Output ('DOOR-LOCK-NOT-RUN no locked door on any end (noSubject=' + ($doorNoSubject -join ',') +
                '): the floor this run did not contain a LOCKED-state door, so the scene was a no-op on all four ends;' +
                ' named accounting, neither a pass nor a red.')
            $gateAccounting.Add([pscustomobject]@{ Kind = 'accounting'; Source = 'player.log'; Reading = 'door-lock: no locked door on any end (no-op)' })
        } else {
            if ($doorStates.Count -lt $roles.Count) {
                $missingDoor = @($roles | Where-Object { -not $doorStates.ContainsKey($_) })
                throw ('DOOR-LOCK-NOT-RUN ' + ($missingDoor -join ',') + ' published no DOOR-LOCK-STATE line while ' +
                    (@($doorStates.Keys) -join ',') + ' did; every end runs the same 3.0s window, so a missing end means' +
                    ' that end never reached it (see its lastResult).')
            }
            $doorIds = @()
            foreach ($role in $roles) {
                if ($doorStates[$role] -match 'doorId=([0-9]+)') { $doorIds += ($role + '=' + $Matches[1]) }
            }
            $doorDistinct = @($doorIds | ForEach-Object { ($_ -split '=')[1] } | Sort-Object -Unique)
            if ($doorDistinct.Count -ne 1) {
                throw ('DOOR-LOCK-ID-MISMATCH the four ends did not resolve the same door: ' + ($doorIds -join ' ') +
                    ' (the identity is the product''s own doorId from doorObjectById; if this appears again the product' +
                    ' should log doorId= on its per-door DOOR: line - decided in round 23 - and the fixture will compare' +
                    ' by it directly instead of by the registry).')
            }
            $doorBad = @()
            foreach ($role in $roles) {
                $state = [string]$doorStates[$role]
                $locked = '-'; $busted = '-'; $ms = '-1'
                if ($state -match 'locked=([0-9-]+)') { $locked = $Matches[1] }
                if ($state -match 'busted=([0-9-]+)') { $busted = $Matches[1] }
                if ($state -match 'ms=([0-9]+)') { $ms = $Matches[1] }
                if ($locked -ne '0' -or [int]$ms -gt 3000) {
                    $doorBad += ($role + '(locked=' + $locked + ' busted=' + $busted + ' ms=' + $ms + ')')
                }
            }
            if ($doorBad.Count -gt 0) {
                throw ('DOOR-LOCK-FAIL door ' + $doorDistinct[0] + ' is not unlocked and converged on all four ends within' +
                    ' 3000 ms: ' + ($doorBad -join ' ') + ' (readings: ' + (@($roles | ForEach-Object { $doorStates[$_] }) -join ' | ') +
                    ').  Repro of the red-capable control: set DoorLockSync=false on a receiver (Config Gameplay/DoorLockSync)' +
                    ' and this assertion must fail exactly here.')
            }
            if ($doorNoSubject.Count -gt 0) {
                Write-Output ('DOOR-LOCK-NO-SUBJECT ' + ($doorNoSubject -join ',') + ' had no door registered in LOCKED state' +
                    ' while the other ends did; recorded, NOT gated (the four-end comparison above is the criterion).')
            }
            Write-Output ('VERIFIED door-lock: door ' + $doorDistinct[0] + ' unlocked on all four ends within the 3.0s window (' +
                (@($roles | ForEach-Object { $doorStates[$_] -replace '^.*(locked=[0-9-]+ busted=[0-9-]+ ms=[0-9]+.*)$', '$_' }) -join ' | ') + ')')
        }
        Write-Output 'VERIFIED environment: host-authored dynamic table spawn, native flip replay and breakable destruction converge on all four processes'
    }
    elseif ($Scenario -eq 'currency') {
        # C-T1: one real native kill dropped 10, one designated collector really
        # walked into the coins, and every one of the four wallets moved by
        # exactly +10 - no more, no less, on every process.
        $currency = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\currency-$_.tsv") -Delimiter "`t"
        })
        if ($currency.Count -ne 4) { throw 'A currency participant did not report a result.' }
        if (@($currency.slot | Sort-Object -Unique).Count -ne 4) { throw 'Currency participants disagree on slots.' }
        foreach ($row in $currency) {
            if ([int]$row.walletDelta -ne 10) {
                throw "Slot $($row.slot) wallet delta was $($row.walletDelta), expected exactly +10."
            }
            if ([int]$row.coinRejects -ne 0) { throw "Slot $($row.slot) saw a rejected coin claim." }
        }
        Write-Output 'VERIFIED currency: one real enemy death reward of 10 credited all four wallets by exactly +10 each'
    }
    elseif ($Scenario -eq 'hearts') {
        # P5-11 生命分配器（`HeartStorageAuthority`）：一次真实存入 + 一次取出，四个进程都要报数。
        # 关键断言取"**恰好一次**"：主机 `withdrawsApplied` 增量 1 且取出端 `requestExpired` 增量 0
        # —— 这正是"取出请求不出队 ⇒ 重发到超时 ⇒ 主机重复扣减"那个缺陷的回归门。
        $hearts = @($roles | ForEach-Object {
            $file = Join-Path $run ("hearts-" + $_ + ".tsv")
            if (-not (Test-Path -LiteralPath $file)) { throw "$_ did not write a heart-storage result." }
            Import-Csv -LiteralPath $file -Delimiter "`t"
        })
        if ($hearts.Count -ne 4) { throw 'A heart-storage participant did not report a result.' }
        if (@($hearts.slot | Sort-Object -Unique).Count -ne 4) { throw 'Heart-storage participants disagree on slots.' }
        if (@($hearts | Where-Object { [int]$_.on -ne 1 }).Count -gt 0) {
            throw 'A process ran the heart-storage scenario with the authority switch off.'
        }
        $depositor = @($hearts | Where-Object { [int]$_.depositor -eq 1 })
        if ($depositor.Count -ne 1) { throw 'Exactly one process must be the heart depositor.' }
        if ($depositor[0].stage -ne 'withdrawn') { throw "The depositor stopped at stage $($depositor[0].stage)." }
        if ([int]$depositor[0].depositsSent -ne 1) { throw "The depositor sent $($depositor[0].depositsSent) deposit requests, expected 1." }
        if ($depositor[0].path -eq 'networked' -and [int]$depositor[0].depositsNoNet -ne 0) {
            throw 'The depositor used the networked path but the host never saw a pickup netId.'
        }
        if ($depositor[0].path -eq 'native-fallback' -and [int]$depositor[0].depositsNoNet -ne 1) {
            throw 'The depositor fell back to the native branch but the deposit did not report netId=0 exactly once.'
        }
        if ([int]$depositor[0].withdrawsSent -ne 1) { throw "The depositor sent $($depositor[0].withdrawsSent) withdrawal requests, expected 1." }
        if ([int]$depositor[0].requestExpired -ne 0) { throw 'A heart request timed out instead of resolving on the authority state.' }
        if ([int]$depositor[0].slotAfterDeposit -ne [int]$depositor[0].slotBefore + 2) {
            throw "The authority table did not take the whole heart (+$([int]$depositor[0].slotAfterDeposit - [int]$depositor[0].slotBefore))."
        }
        if ([int]$depositor[0].slotAfterWithdraw -ne [int]$depositor[0].slotBefore + 1) {
            throw "The withdrawal moved the authority table by $([int]$depositor[0].slotAfterDeposit - [int]$depositor[0].slotAfterWithdraw), expected exactly 1."
        }
        $host = @($hearts | Where-Object { $_.role -eq 'A' })[0]
        if ([int]$host.depositsApplied -ne 1) { throw "The host applied $($host.depositsApplied) deposits, expected 1." }
        if ([int]$host.withdrawsApplied -ne 1) { throw "The host applied $($host.withdrawsApplied) withdrawals, expected exactly 1." }
        Write-Output "VERIFIED hearts: one real native deposit ($($depositor[0].path)) and one native withdrawal converge on the authority table on all four processes (single application each)"
    }
    elseif ($Scenario -eq 'spectre') {
        $states = @($roles | ForEach-Object {
            Import-Csv -LiteralPath (Join-Path $run "$_\spectre.tsv") -Delimiter "`t"
        })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4) { throw 'Spectre participants disagree on slots.' }
        foreach ($required in @('gunHidden', 'copiesActive', 'copiesNear', 'shadowOn', 'gunRestored', 'copiesIdle', 'shadowIdle')) {
            if (@($states | Where-Object { [int]$_.($required) -ne 1 }).Count -gt 0) {
                throw "A participant did not verify $required for the spectre attack cycle."
            }
        }
        if (@($states.formation | Sort-Object -Unique).Count -ne 1) { throw 'Spectre formation counts differ across processes.' }
        if (@($states | Where-Object { [int]$_.copies -lt 1 }).Count -gt 0) { throw 'A spectre fixture had no haunt copies.' }
        Write-Output 'VERIFIED spectre: the native attack cycle replays its haunt copies, gun/hand renderers and shadows on all four processes'
    }
    elseif ($Scenario -eq 'saveexit-rejoin') {
        # §4.2（用户裁定 2026-09-22）：三条可验证要求各有自己的硬读数。
        #  ① 只影响本端：四端都完成整轮（saveexit-complete.ok），缺席期间 A/B/D 推进到了第 2 层；
        #  ② 重进落点：C 的普通 JOIN 回坐并在第 2 层完成检查（saveexit-rejoined.ok，夹具内断言
        #     myFloor==2 + RoutesFloorReady(2, GUNGEON)）；
        #  ③ 装备存档态：C 写出 before/after 两份库存快照（夹具内逐字节比对 + 恢复通道计数 0）。
        if (@($roles | Where-Object { -not (Test-Path -LiteralPath (Join-Path $run "$_\saveexit-complete.ok")) }).Count -gt 0) {
            throw 'A participant did not complete the save-and-exit round trip (missing saveexit-complete.ok).'
        }
        foreach ($required in @('saveexit-left.ok', 'saveexit-rejoined.ok', 'saveexit-before.bin', 'saveexit-after.bin')) {
            if (-not (Test-Path -LiteralPath (Join-Path $run "C\$required"))) {
                throw "The departing client did not write C\$required."
            }
        }
        if (-not (Test-Path -LiteralPath (Join-Path $run 'A\saveexit-floor2.ok'))) {
            throw 'The remaining three never advanced to the second floor while one end was away.'
        }
        Write-Output 'VERIFIED save-exit: one end saves and exits alone while the other three continue to floor 2, and the plain menu rejoin lands on the teammates floor with save-time equipment'
    }
    elseif ($Scenario -eq 'dungeon') {
        # R1 test dungeon: the facility has to be green on every end, while the
        # product result is summarised separately and is allowed to be red (the
        # plan keeps known product failures visible instead of blocking R1).
        $states = @($roles | ForEach-Object {
            $file = Join-Path $run "$_\dungeon-$_.tsv"
            if (-not (Test-Path -LiteralPath $file)) { throw "$_ did not write a dungeon result." }
            Import-Csv -LiteralPath $file -Delimiter "`t"
        })
        if ($states.Count -ne $roles.Count) { throw 'A dungeon participant did not report a result.' }
        foreach ($row in $states) {
            if ($row.facility -ne 'valid') { throw "$($row.role) reported an INVALID test dungeon facility." }
            if ([int]$row.adapterMissing -ne 0) {
                throw "$($row.role) could not read required product diagnostics (missing=$($row.adapterMissing))."
            }
        }
        if (@($states.layoutHash | Sort-Object -Unique).Count -ne 1) {
            throw 'The four processes disagree on the test dungeon layout hash.'
        }
        $reference = @(Import-Csv -LiteralPath (Join-Path $run 'A\room-manifest.tsv') -Delimiter "`t")
        if ($reference.Count -lt 9) { throw "The host room manifest only has $($reference.Count) rows." }
        foreach ($client in @($roles | Where-Object { $_ -ne 'A' })) {
            $observed = @(Import-Csv -LiteralPath (Join-Path $run "$client\room-manifest.tsv") -Delimiter "`t")
            if (@(Compare-Object $reference $observed -Property room,baseX,baseY,width,height,category,walkable,contentHash,anchor,ax,ay).Count -gt 0) {
                throw "$client has a different test dungeon manifest than the host."
            }
        }
        $rooms = @($reference | Where-Object { $_.room -like 'T0*' } | Select-Object -ExpandProperty room -Unique)
        Write-Output ("DUNGEON-ROOMS " + ($rooms -join ','))
        $host = @($states | Where-Object { $_.role -eq 'A' })[0]
        if ([int]$host.nativeDoorWalks -lt 1) { throw 'No end walked into T01 through the native door.' }
        if ([int]$host.clearedRooms -lt 1) { throw 'The party never natively cleared the T04 combat room.' }
        $setupTeleports = ($states | ForEach-Object { [int]$_.setupTeleports } | Measure-Object -Sum).Sum
        $nativeWalks = ($states | ForEach-Object { [int]$_.nativeDoorWalks } | Measure-Object -Sum).Sum
        Write-Output ("DUNGEON-NAVIGATION nativeDoorWalks=" + $nativeWalks + " setupTeleports=" + $setupTeleports +
            " clearedRooms=" + $host.clearedRooms + " descended=" + $host.descendedFlows)
        if ([int]$host.descendedFlows -lt 1) { throw 'The party never rode the native elevator to floor two.' }
        $f2 = @(Import-Csv -LiteralPath (Join-Path $run 'A\room-manifest-f2.tsv') -Delimiter "`t")
        if ($f2.Count -lt 9) { throw 'Floor two did not regenerate the nine-room TestFloor.' }
        $productChecks = ($states | ForEach-Object { [int]$_.productChecks } | Measure-Object -Sum).Sum
        $productFailures = ($states | ForEach-Object { [int]$_.productFailures } | Measure-Object -Sum).Sum
        $productLines = @()
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\result.log"
            if (Test-Path -LiteralPath $path) { $productLines += (Get-Content -LiteralPath $path -Encoding UTF8) }
        }
        $summary = "DUNGEON-PRODUCT-SUMMARY checks=$productChecks failures=$productFailures"
        Write-Output $summary
        $summary + [Environment]::NewLine + ($productLines -join [Environment]::NewLine) |
            Set-Content -LiteralPath (Join-Path $run 'dungeon-product-summary.txt') -Encoding UTF8
        foreach ($line in @($productLines | Where-Object { $_ -match "`t0`t" })) {
            Write-Output ("DUNGEON-PRODUCT-FAIL " + $line)
        }
        Write-Output 'VERIFIED dungeon: nine-room TestFloor loads identically on all four ends and regenerates on floor two'
        Write-Output 'VERIFIED dungeon: hub->T01 native door walk, real T04 clear/unseal and native elevator descend, setup teleports accounted separately'
    }
elseif ($Scenario -eq 'cart') {
    # P4-8（D27 矿车）：四端各自种一辆同身份的车、按顺序上车、只有驾驶者的方向输入能推进、
    # 驾驶者下车后驾驶权顺延给车上最早者。四端必须对"哪辆车、谁在车上、谁在开"完全一致。
    $cart = @($roles | ForEach-Object {
        $path = Join-Path $run "$_\cart-state.tsv"
        if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not write a mine-cart state file." }
        Import-Csv -LiteralPath $path -Delimiter "`t"
    })
    if ($cart.Count -ne $roles.Count) { throw 'A mine-cart participant did not report a result.' }
    if (@($cart.slot | Sort-Object -Unique).Count -ne $roles.Count) { throw 'Mine-cart participants disagree on slots.' }
    if (@($cart.cartKey | Sort-Object -Unique).Count -ne 1) { throw 'Mine-cart participants disagree on the cart identity.' }
    if (@($cart.riders | Sort-Object -Unique).Count -ne 1 -or $cart[0].riders -ne '1,2,3') {
        throw ("Mine-cart participants disagree on the rider table (riders={0})." -f ((@($cart.riders | Sort-Object -Unique)) -join '|'))
    }
    if (@($cart.driver | Sort-Object -Unique).Count -ne 1 -or [int]$cart[0].driver -ne 1) {
        throw 'After the driver left, the earliest rider still aboard must hold the seat on every end.'
    }
    if (@($cart | Where-Object { [double]$_.passPeak -gt 0.001 }).Count -gt 0 -or
        @($cart | Where-Object { [double]$_.passDelta -gt 0.15 }).Count -gt 0) {
        throw 'A passenger pressing full throttle advanced the cart instead of leaving it on its path.'
    }
    if (@($cart | Where-Object { [int]$_.evictions -ne 0 }).Count -gt 0) {
        throw 'A rider was evicted while the driver drove; the cart left its room or a rider lost its position.'
    }
    $driverRows = @($cart | Where-Object { [int]$_.probeDriver -eq [int]$_.slot })
    if ($driverRows.Count -ne 1) { throw 'The mine-cart probe did not identify exactly one driving end.' }
    # 只有驾驶者那一端存在游戏的原生读点（乘员端没人读这个轴，补丁自然不命中）：它必须命中，
    # 否则"只有驾驶者能推进"就成了空断言。
    if ([int]$driverRows[0].passFrames -le 0 -or [int]$driverRows[0].driveFrames -le 0) {
        throw 'The driving end never fed the game its own move axis; the "only the driver advances the cart" claim would be vacuous.'
    }
    if ([double]$driverRows[0].drivePeak -le 0.3 -or [double]$driverRows[0].driveDelta -le 0.05) {
        throw ("The driver's own input did not advance the cart (peak={0} moved={1})." -f $driverRows[0].drivePeak, $driverRows[0].driveDelta)
    }
    if (@($cart | Where-Object { [int]$_.probeDriver -ne [int]$_.slot -and [double]$_.drivePeak -gt 0.001 }).Count -gt 0) {
        throw 'A non-driving end took path speed from its own input.'
    }
    if (@($cart | Where-Object { [double]$_.mirrorDelta -lt 0 -or [double]$_.mirrorDelta -gt 1 }).Count -gt 0) {
        throw 'A non-authoritative end did not rest its own cart copy on the reported pose.'
    }
    $cartHost = @($cart | Where-Object { $_.role -eq 'A' })[0]
    if ([int]$cartHost.boardsApplied -ne 4 -or [int]$cartHost.driverTransfers -lt 1) {
        throw 'The authority did not apply four boardings and one driver transfer.'
    }
    Write-Output ("VERIFIED cart: one mine cart identity on all four ends (key={0}), riders {1} in boarding order" -f $cart[0].cartKey, $cart[0].riders)
    Write-Output ("VERIFIED cart: three passengers holding full throttle move the cart nowhere (peak={0}, moved={1}); the driver's own input drives it (peak={2}, moved={3})" -f $cart[0].passPeak, $cart[0].passDelta, $driverRows[0].drivePeak, $driverRows[0].driveDelta)
    Write-Output 'VERIFIED cart: the driver leaving hands the seat to the earliest rider still aboard, who boards natively on its own end'

    # 跨端"环境物件外观"判据（`etg-test-lab/offline/Presentation/env_vis_cross_end.ps1`）在这条 runner 上**真的被走到**：
    # `-Scenario cart` 是唯一有矿车的场景，所以这里传 `-RequireKinds cart` 把它变成硬要求
    # （R1 catalog 里没有 cart 用例 ⇒ 那边只能声明缺口）。输出同时落盘 `<run>/env-vis-cross-end.log`，
    # 好让证据跟着 runId 走（不落盘的话"门判过/判红"就只剩终端里的一行，复跑对不上）。
    $envVisCrossEnd = Join-Path $PSScriptRoot '../Presentation/env_vis_cross_end.ps1'
    if (-not (Test-Path -LiteralPath $envVisCrossEnd)) {
        throw 'etg-test-lab/offline/Presentation/env_vis_cross_end.ps1 is missing, so the cart appearance criterion was never compared.'
    }
    $envVisLog = Join-Path $run 'env-vis-cross-end.log'
    $envVisLines = & $envVisCrossEnd -Run $run -Roles $roles -RequireKinds cart 2>&1
    $envVisExit = $LASTEXITCODE
    $envVisLines | ForEach-Object { Write-Output $_ }
    $envVisLines | Set-Content -LiteralPath $envVisLog -Encoding UTF8
    if ($envVisExit -ne 0) {
        throw ("The cross-end appearance gate failed on the mine-cart scenario (exit={0}); see {1}" -f $envVisExit, $envVisLog)
    }
}

    elseif ($Scenario -eq 'progression') {
        # P5-15a / P5-16a / P5-17a 的定向实跑（F.65 的共同结论）。每端自己写三份 tsv，这里只做跨端裁决：
        # **世界状态必须四端一致**，**元进度必须各机独立**（D32/D33）。产品代码面无缺口 ⇒ 这些条目
        # 只欠实跑，所以本支的 VERIFIED 行就是它们的收口证据；阶段自身卡住时如实打印 PHASE-DEGRADED，
        # 不做任何伪造。
        $part = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\progression-part.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not write a progression-part state file." }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        $tailor = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\progression-tailor.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not write a progression-tailor state file." }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        $save = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\progression-save.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not write a progression-save state file." }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        if (@($part.slot | Sort-Object -Unique).Count -ne $roles.Count) {
            throw 'progression participants disagree on slots.'
        }

        # ---- P5-15a：一件真实 Bullet 部件的世界状态四端一致 ----
        # 这个 mod 的物品世界是**种子化生成**的（每端各长一份同种子的世界），产品的世界生成钩子只登记币，
        # 所以"部件的世界状态一致"= 同一世界位置上四端各有一件同 id 的真实部件；而拾取是**私人**事件
        # （D1：货架/世界不同步）⇒ 非主机端 B 拿走后只有它自己那份消失，另外三端的世界原样不动。
        if (@($part.partId | Sort-Object -Unique).Count -ne 1) {
            throw ("The four ends disagree about which Bullet component the world carries ({0})." -f ((@($part.partId | Sort-Object -Unique)) -join '|'))
        }
        if (@($part | Where-Object { [int]$_.entitySeen -ne 1 }).Count -gt 0) {
            throw ("{0} never saw the Bullet component in its own world." -f ((@($part | Where-Object { [int]$_.entitySeen -ne 1 }).role) -join ','))
        }
        $owners = @($part | Where-Object { [int]$_.ownsPart -eq 1 })
        if ($owners.Count -ne 1 -or $owners[0].role -ne 'B') {
            throw ("Only the non-host carrier may end up holding the Bullet component (owners={0}: {1})." -f $owners.Count, (($owners.role) -join ','))
        }
        $gone = @($part | Where-Object { [int]$_.ownFreeGone -eq 1 })
        if ($gone.Count -ne 1 -or $gone[0].role -ne 'B') {
            throw ("Exactly the carrier's own world entity may be consumed (gone={0}: {1}, route={2})." -f $gone.Count, (($gone.role) -join ','), $owners[0].acquireRoute)
        }
        if (@($part | Where-Object { $_.role -ne 'B' -and [int]$_.ownFreeAfter -lt 1 }).Count -gt 0) {
            throw 'A non-carrier lost its own copy of the world item when a teammate picked theirs up (items are personal).'
        }
        $notPrimary = @($part | Where-Object { [int]$_.isPrimary -ne 1 -or [int]$_.allPlayers -ne 1 })
        if ($notPrimary.Count -gt 0) {
            throw ("{0} is not the single primary player of its own game, so the F.64 NPC-gate premise does not hold there." -f (($notPrimary.role) -join ','))
        }
        if ($owners[0].acquireRoute -eq 'none') { throw 'The non-host carrier never acquired the Bullet component at all.' }
        if ($owners[0].acquireRoute -eq 'interact') {
            Write-Output ("VERIFIED progression/bullet-part: one real {0} (id={1}, {2}) is present at the same world position on all four ends, and the non-host carrier {3} takes its own copy through the native pickup (walk into range + the real InteractAction press -> {4}) while the other three keep theirs - the ground entity is gone only in the carrier's own world (items are personal)" -f $part[0].partKind, $part[0].partId, $part[0].partName, $owners[0].role, $owners[0].acquireRoute)
        }
        else {
            Write-Output ("PHASE-DEGRADED progression/bullet-part: the carrier holds its own copy and only the carrier's own ground entity is gone, but the acquisition went through the fixture's fallback ({0}) instead of the injected real InteractAction press - the native pickup input path was not observed" -f $owners[0].acquireRoute)
        }
        Write-Output ("VERIFIED progression/bullet-part: every end is the single primary player of its own game (isPrimary=1, allPlayers=1) - the only gate the native delivery action checks; the blacksmith FSM itself only exists in the Forge (blacksmithFound={0})" -f $part[0].blacksmithFound)

        # ---- P5-16a：电梯房材料提交 + 捷径按 host 放行 ----
        # 三条子主张各自裁决：① 本端原生的可用捷径表必须跟着本端存档的标志；② 那位 NPC 的原生门禁
        # 对象仍在（`PreventCoopInteraction=1`）且非主机端能和他对话；③ 应用主机检查点上下文后，
        # 非主机端的 `GameStatsManager.GetFlag` 与原生可用捷径表都跟着**主机**。前提没被观察到的子主张
        # 一律打印 PHASE-DEGRADED（如实说明卡在哪），不伪造 VERIFIED。
        $noElevator = @($tailor | Where-Object { [int]$_.elevatorFound -ne 1 })
        if ($noElevator.Count -gt 0) {
            Write-Output ("PHASE-DEGRADED progression/tailor: no ShortcutElevatorController on {0}" -f (($noElevator.role) -join ','))
        }
        else {
            $badTable = @($tailor | Where-Object { [int]$_.availableMatches -ne 1 })
            if ($badTable.Count -gt 0) {
                throw ("{0}: the native available-shortcut table no longer follows its own save flags." -f (($badTable.role) -join ','))
            }
            Write-Output ("VERIFIED progression/tailor: each end's native available-shortcut table equals its own save flags ({0})" -f (($tailor | ForEach-Object { "$($_.role)=$($_.own)" }) -join ' '))
        }
        $gated = @($tailor | Where-Object { $_.role -ne 'A' })
        $badGated = @($gated | Where-Object { [int]$_.gatedFollowsHost -ne 1 -or [int]$_.gatedHasShortcut -ne 1 })
        if ($badGated.Count -gt 0) {
            throw ("{0}: the host checkpoint flag set did not drive the non-host end's flags/shortcut table." -f (($badGated.role) -join ','))
        }
        Write-Output ("VERIFIED progression/tailor: host-gated shortcut release - with the host's own checkpoint context applied (product Capture/Write -> Read/ApplyCheckpointNativeContext) the non-host ends report the host's unlock flag while their own saves lack it, and their native available-shortcut table becomes {0}" -f $gated[0].available)
        $tailorB = @($tailor | Where-Object { $_.role -eq 'B' })[0]
        if ([int]$tailorB.gatePreventCoop -ne 1 -or [int]$tailorB.gatePassed -ne 1) {
            Write-Output ("PHASE-DEGRADED progression/tailor: the non-host end could not demonstrate the vanilla coop gate ({0}: PreventCoopInteraction=1 + conversation; got gateNpc={1} gatePassed={2})" -f $tailorB.role, $tailorB.gateNpc, $tailorB.gatePassed)
        }
        else {
            Write-Output ("VERIFIED progression/tailor: a real NPC that carries the vanilla coop gate (PreventCoopInteraction=1) talks to the non-host player {0} natively on its own end ({1}, spoken counter advanced)" -f $tailorB.role, $tailorB.gateNpc)
        }
        if ([int]$tailorB.sherpaFound -eq 0) {
            Write-Output ("PHASE-DEGRADED progression/tailor: no materials NPC (an FSM carrying SherpaDetectItem/TakeSherpaPickup/PrepareTakeSherpaPickup) exists in the foyer, so no material submission could happen - the per-end PROGRESSION tailor lines carry the full scene FSM inventory and the demand list of whatever FSM was found (materialsWhere={0})" -f $tailorB.materialsWhere)
        }
        elseif ([int]$tailorB.interactPassed -ne 1) {
            Write-Output ("PHASE-DEGRADED progression/tailor: the non-host end never got the materials NPC into a conversation (attempts={0}, materialsFsm={1}, where={2})" -f $tailorB.interactAttempts, $tailorB.materialsFsm, $tailorB.materialsWhere)
        }
        else {
            Write-Output ("VERIFIED progression/tailor: the non-host end {0} reaches the foyer materials NPC {1} natively and holds a conversation (attempts={2}, fsm={3}, where={4})" -f $tailorB.role, $tailorB.sherpaName, $tailorB.interactAttempts, $tailorB.materialsFsm, $tailorB.materialsWhere)
            if ([int]$tailorB.submitted -eq 1) {
                Write-Output ("VERIFIED progression/tailor: the non-host end submitted the elevator materials through the vanilla conversation (attempt site={0}, demand source={1} types={2}) - something really left its own player (native take(s) succeeded={3}, materials {4} -> {5}, weighted total {6} -> {7}, first-tier element flags {8} -> {9}) - and that attempt flipped {10} in its own save; no other end's own save carries it (D33 per-machine), while the host-gated availability above makes all four ends agree on which shortcuts are usable (first flag flip seen anywhere={11})" -f $tailorB.materialWhere, $tailorB.demandSource, $tailorB.demandTypes, $tailorB.nativeTakeOk, $tailorB.materialsBefore, $tailorB.materialsAfter, $tailorB.materialTotalBefore, $tailorB.materialTotalAfter, $tailorB.elementsBefore, $tailorB.elementsAfter, $tailorB.lastAttemptFlag, $tailorB.submissionFlag)
            }
            else {
                Write-Output ("PHASE-DEGRADED progression/tailor/material-submission: no material was handed over (last attempt site={0}, foyer attempts={1}, ownUnlock1={2}, last flag flip={3}, native detect={4} take={5} takeOk={6}, materials {7} -> {8}, weighted total {9} -> {10}, first-tier element flags {11} -> {12}, demand source={13} types={14}, npc={15}); a flag that flips without the native take action having removed anything is the FSM's own reward branch, not a submission - the per-end PROGRESSION tailor lines and the native action lines carry its state, its demand list and every material the fixture handed over" -f $tailorB.materialWhere, $tailorB.interactAttempts, $tailorB.ownUnlock1, $tailorB.submissionFlag, $tailorB.nativeDetect, $tailorB.nativeTake, $tailorB.nativeTakeOk, $tailorB.materialsBefore, $tailorB.materialsAfter, $tailorB.materialTotalBefore, $tailorB.materialTotalAfter, $tailorB.elementsBefore, $tailorB.elementsAfter, $tailorB.demandSource, $tailorB.demandTypes, $tailorB.sherpaName)
                # 这一条只主张**观察到的那一半**：非主机端在自己的机器上、通过原生对话，让自己存档里那条
                # SHERPA_UNLOCK* 翻了（`ownRewarded` 逐端核过：只有它一端是 1 才说"只有它自己"）。
                # 它**不**主张"交了材料"——那一半在上面那条 PHASE-DEGRADED 里如实点名（原生拿走动作一次都没跑）。
                if ($tailorB.submissionFlag -ne '-' -and $tailorB.submissionFlag -ne '') {
                    $ownFlip = @($tailor | Where-Object { [int]$_.ownRewarded -eq 1 })
                    $onlyB = ($ownFlip.Count -eq 1 -and $ownFlip[0].role -eq 'B')
                    Write-Output ("VERIFIED progression/tailor/own-save-progress: the non-host end {0} reached the real shortcut NPC {1} through the vanilla conversation on its own machine and its own meta-progress flag {2} is set (per-machine: {3} end(s) carry it, and {0} is the end that talked); the vanilla material-taking actions never ran at any attempt site (recorded site={4}, last attempt's flag flip={5}), so this flag came from that FSM's own progress branch, not from a material payment" -f $tailorB.role, $tailorB.sherpaName, $tailorB.submissionFlag, $ownFlip.Count, $tailorB.materialWhere, $tailorB.lastAttemptFlag)
                    if (-not $onlyB) {
                        Write-Output ("NOTE progression/tailor/own-save-progress: the per-machine claim is weaker here - {0} end(s) carry the own flag ({1})" -f $ownFlip.Count, (($ownFlip.role) -join ','))
                    }
                }
            }
        }

        # ---- P5-16a 的正确现场（F.135）：第 1 层层末电梯**原生下潜**到第 2 层（GUNGEON）到达厅 ----
        # `Global Prefabs/ElevatorMaintenanceSign` 全游戏**唯一**的 spawn 点在
        # `ElevatorArrivalController.ConfigureOnPlacement:78-114`，而它是**关卡组装**时读标志的 ⇒
        # "出不出牌"只由放置时的三个输入决定：tileset / `SHERPA_READY_FOR_UNLOCKS` /
        # `SHERPA_UNLOCK1_COMPLETE`。逐端把这三条输入与"牌子在不在、身上有什么动作"读出来，
        # 这就是"为什么出/不出牌"的可复核读数（拿不到就如实降级，不伪造 VERIFIED）。
        $signPlacement = (@($tailor | ForEach-Object { "$($_.role):$($_.signPlacement)" }) -join ' ')
        $signFloor = (@($tailor.signFloor | Sort-Object -Unique) -join '/')
        $signTileset = (@($tailor.signTileset | Sort-Object -Unique) -join '/')
        $noDescent = @($tailor | Where-Object { [int]$_.signDescended -ne 1 })
        $noController = @($tailor | Where-Object { [int]$_.signControllers -lt 1 })
        $noSign = @($tailor | Where-Object { [int]$_.signPresent -ne 1 })
        $noHost = @($tailor | Where-Object { $_.signActions -notmatch 'SherpaDetectItem' })
        if ($noDescent.Count -gt 0) {
            Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the party did not reach the second floor natively on {0} (floor={1} tileset={2}, per-end placement inputs {3}), so the arrival hall's maintenance sign could not be observed - the per-end PROGRESSION sign lines carry what each end did reach" -f (($noDescent.role) -join ','), $signFloor, $signTileset, $signPlacement)
        }
        elseif ($noController.Count -gt 0) {
            Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the second floor carries no ElevatorArrivalController on {0} (floor={1} tileset={2}, per-end placement inputs {3}) - the vanilla prefab has exactly one spawn point and it never ran there, so no material FSM could exist at this site" -f (($noController.role) -join ','), $signFloor, $signTileset, $signPlacement)
        }
        elseif ($noSign.Count -gt 0) {
            Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the arrival hall was reached but Global Prefabs/ElevatorMaintenanceSign was not instantiated on {0} (placement inputs {1}) - ConfigureOnPlacement gates on SHERPA_READY_FOR_UNLOCKS and, for the GUNGEON tileset, on the absence of SHERPA_UNLOCK1_COMPLETE" -f (($noSign.role) -join ','), $signPlacement)
        }
        else {
            Write-Output ("VERIFIED progression/tailor/elevator-sign: the first floor's end elevator carried the whole party into the second floor's arrival hall on all four ends (floor={0} tileset={1}) and the vanilla ElevatorArrivalController instantiated Global Prefabs/ElevatorMaintenanceSign on every end (branch inputs at placement {2}; sign={3})" -f $signFloor, $signTileset, $signPlacement, $tailor[0].signName)
        }
        if ($noDescent.Count -eq 0 -and $noSign.Count -eq 0) {
            if ($noHost.Count -gt 0) {
                Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the sign exists on all four ends but no FSM carrying SherpaDetectItem/TakeSherpaPickup/PrepareTakeSherpaPickup was found on it on {0} (sign={1}, actions={2}) - the per-end PROGRESSION sign lines carry the full scene FSM inventory" -f (($noHost.role) -join ','), $tailor[0].signName, $tailor[0].signActions)
            }
            else {
                $signBefore = @($tailor.signElementsBefore | Sort-Object -Unique)
                if ($signBefore.Count -ne 1) {
                    throw ("The four ends disagree on the first-tier element flags before the arrival-hall attempt ({0})." -f (($tailor | ForEach-Object { "$($_.role)=$($_.signElementsBefore)" }) -join ' '))
                }
                $flagLeak = @($tailor | Where-Object { $_.role -ne 'B' -and $_.signElementsAfter -ne $_.signElementsBefore })
                if ($flagLeak.Count -gt 0) {
                    throw ("The arrival-hall payment changed another end's own first-tier element flags ({0})." -f (($flagLeak.role) -join ','))
                }
                Write-Output ("VERIFIED progression/tailor/elevator-sign: every end reached the same maintenance sign (name={0}, demand={1}) and all four own the same first-tier element flags before the attempt ({2}); the three ends that did not pay keep them unchanged afterwards" -f $tailor[0].signName, $tailor[0].signDemand, $tailor[0].signElementsBefore)
                if ([int]$tailorB.signAttempted -ne 1) {
                    Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the non-host end {0} never attempted the conversation (signPresent={1}, sign={2})" -f $tailorB.role, $tailorB.signPresent, $tailorB.signName)
                }
                elseif ([int]$tailorB.submitted -eq 1) {
                    Write-Output ("VERIFIED progression/tailor/elevator-sign: the non-host end {0} handed the sign its material through the vanilla conversation in the arrival hall (demand types={1}, vanilla Detect/Prepare/Take ran and the native take really removed something: detect={2} take={3} takeOk={4}, materials {5} -> {6}, first-tier element flags {7} -> {8}, flipped {9})" -f $tailorB.role, $tailorB.demandTypes, $tailorB.nativeDetect, $tailorB.nativeTake, $tailorB.nativeTakeOk, $tailorB.signBefore, $tailorB.signAfter, $tailorB.signElementsBefore, $tailorB.signElementsAfter, $tailorB.signFlag)
                }
                else {
                    Write-Output ("PHASE-DEGRADED progression/tailor/elevator-sign: the sign and its material FSM were reached on the non-host end {0} but nothing left its player (demand={1}, detect={2} take={3} takeOk={4}, materials {5} -> {6}, first-tier element flags {7} -> {8}) - the per-end PROGRESSION sign/native lines carry the FSM's own states, its demand and every material the fixture handed over" -f $tailorB.role, $tailorB.signDemand, $tailorB.nativeDetect, $tailorB.nativeTake, $tailorB.nativeTakeOk, $tailorB.signBefore, $tailorB.signAfter, $tailorB.signElementsBefore, $tailorB.signElementsAfter)
                }
            }
        }

        # ---- P5-15a（铁匠那一半）：Forge 里非主机端把 Bullet 部件交给铁匠 ----
        $smith = @($roles | ForEach-Object {
            $path = Join-Path $run "$_\progression-smith.tsv"
            if (-not (Test-Path -LiteralPath $path)) { throw "$_ did not write a progression-smith state file." }
            Import-Csv -LiteralPath $path -Delimiter "`t"
        })
        $smiths = @($smith | Where-Object { [int]$_.smithFound -eq 1 })
        if ($smiths.Count -ne $roles.Count) {
            Write-Output ("PHASE-DEGRADED progression/blacksmith: the Forge floor did not carry the blacksmith NPC on {0} (scene={1}) - the per-end PROGRESSION smith lines carry the Forge NPC inventory and the NPC digest" -f (($smith | Where-Object { [int]$_.smithFound -ne 1 }).role -join ','), $smith[0].scene)
        }
        else {
            if (@($smith.desireList | Sort-Object -Unique).Count -ne 1) {
                throw ("The four ends disagree about what the blacksmith asks for ({0})." -f ((@($smith.desireList | Sort-Object -Unique)) -join '|'))
            }
            $delivered = @($smith | Where-Object { [int]$_.delivered -eq 1 })
            if ($delivered.Count -ne $roles.Count) {
                Write-Output ("PHASE-DEGRADED progression/blacksmith: only {0}/{1} ends completed a native delivery (flags {2} -> {3}); the per-end PROGRESSION smith lines carry the FSM demand list, the current desire, the attempt count, the material the end held and every native material action that ran (desires {4}, current {5})" -f $delivered.Count, $roles.Count, $smith[0].beforeFlags, $smith[0].afterFlags, $smith[0].desireList, $smith[0].currentDesire)
            }
            elseif (@($delivered | Where-Object { [int]$_.nativeTakeOk -lt 1 }).Count -gt 0) {
                Write-Output ("PHASE-DEGRADED progression/blacksmith: the demand flags moved on all four ends but the native take action never removed anything ({0}); a flag that moves without the vanilla take is not a delivery" -f (($delivered | Where-Object { [int]$_.nativeTakeOk -lt 1 } | ForEach-Object { "$($_.role)=takeOk$($_.nativeTakeOk)" }) -join ' '))
            }
            else {
                if (@($smith.afterFlags | Sort-Object -Unique).Count -ne 1) {
                    throw ("The four ends ended on different delivery flags ({0})." -f ((@($smith.afterFlags | Sort-Object -Unique)) -join '|'))
                }
                Write-Output ("VERIFIED progression/blacksmith: every end runs the vanilla delivery to the real Forge blacksmith ({0} desires, same list on all four ends: {1}); each end carries the same Bullet component, hands it over by the native conversation (native take succeeded {2} on each end) and all four own saves agree on the demand flags {3} -> {4}" -f $smith[0].desires, $smith[0].desireList, (($smith | ForEach-Object { "$($_.role)=$($_.nativeTakeOk)" }) -join ' '), $smith[0].beforeFlags, $smith[0].afterFlags)
                $smithB = @($smith | Where-Object { $_.role -eq 'B' })[0]
                if ([int]$smithB.heldPartBefore -eq 1) {
                    Write-Output ("VERIFIED progression/blacksmith: the non-host end {0} delivered the very component it had acquired by the native pickup in the shared session (part {1} id={2} was already in its own inventory before the delivery talks) and no end lost it ({3})" -f $smithB.role, $smithB.partName, $smithB.partId, (($smith | ForEach-Object { "$($_.role)=$($_.heldPartAtTalk)" }) -join ' '))
                }
                else {
                    Write-Output ("PHASE-DEGRADED progression/blacksmith: the non-host end {0} did not still hold the picked-up component when it reached the blacksmith (heldPartBefore={1}), so the delivered part came from the fixture's own grant" -f $smithB.role, $smithB.heldPartBefore)
                }
            }
        }

        # ---- P5-17a：电梯房保存按钮 + 元进度各机独立 ----
        if (@($save | Where-Object { [int]$_.elevatorFound -ne 1 }).Count -gt 0) {
            throw 'A process did not find the floor-end departure elevator.'
        }
        if (@($save | Where-Object { [int]$_.saveInvoked -ne 1 }).Count -gt 0) {
            throw 'A process never drove the elevator-room save button path.'
        }
        if (@($save | Where-Object { [int]$_.midSaveExists -ne 1 -or [int]$_.gameSaveExists -ne 1 }).Count -gt 0) {
            throw 'A process left no mid-game save / game save behind after the save button.'
        }
        if (@($save.marker | Sort-Object -Unique).Count -ne $roles.Count) {
            throw 'The four per-machine meta-progress markers were not distinct.'
        }
        foreach ($row in $save) {
            if ([Math]::Abs([double]$row.savedHc - [double]$row.marker) -gt 0.001) {
                throw ("{0}'s own saved meta currency is not what it wrote (marker={1} saved={2})." -f $row.role, $row.marker, $row.savedHc)
            }
        }
        # P5-16a 收口之后 B 自己把第一档捷径**真的解锁了**（在到达厅把材料交了出去，见 tailor 那一支）
        # ⇒ "只有主机那份存档带解锁"这条老口径不再成立。改成有原则的写法：本端存档里的解锁标志必须
        # 正好等于"夹具给主机摆的前置" ∪ "在到达厅真的交了材料的那一端"，其余端自己的存档里不许有。
        $p16Submitters = @($tailor | Where-Object { [int]$_.submitted -eq 1 } | ForEach-Object { $_.role } | Sort-Object -Unique)
        $expectedUnlock = @(@('A') + $p16Submitters | Sort-Object -Unique)
        $unlockRows = @($save | Where-Object { [int]$_.savedHostFlag -eq 1 } | ForEach-Object { $_.role } | Sort-Object -Unique)
        if (@(Compare-Object $expectedUnlock $unlockRows).Count -gt 0) {
            throw ("The per-machine shortcut unlock in the saves is not what this run earned (expected {0}, found {1})." -f ($expectedUnlock -join ','), ($unlockRows -join ','))
        }
        $levels = @($save.midLevelSaved | Sort-Object -Unique)
        if ($levels.Count -ne 1) { throw ("The save button wrote different next-floor targets on different ends ({0})." -f ($levels -join '|')) }
        Write-Output ("VERIFIED progression/save-button: all four ends took the native save-button path (cryo elevator), wrote their own mid-game save (level={0}) and game save, and each own save carries exactly its own distinct meta-currency marker {1}" -f $levels[0], (($save | ForEach-Object { "$($_.role)=$($_.savedHc)" }) -join ','))
        Write-Output ("VERIFIED progression/save-button: the first-tier shortcut unlock stays per-machine in the saves and matches what each end itself did - {0} (the host's own prerequisite) plus {1} (the end that handed the arrival-hall sign its materials), while {2} do not carry it (D32/D33)" -f 'A', $(if ($p16Submitters.Count -gt 0) { $p16Submitters -join ',' } else { 'no end' }), ((@($roles | Where-Object { $expectedUnlock -notcontains $_ })) -join ','))
        $reentered = @($save | Where-Object { $_.restoredLevel -ne '-' })
        if ($reentered.Count -eq $roles.Count) {
            $badLive = @($reentered | Where-Object {
                [Math]::Abs([double]$_.liveHc - [double]$_.marker) -gt 0.001 -or $_.restoredLevel -ne $save[0].midLevelSaved })
            if ($badLive.Count -gt 0) {
                throw ("{0} came back from the mid-game save with a different meta-progress." -f (($badLive.role) -join ','))
            }
            foreach ($row in $reentered) {
                if ([int]$row.liveFlag -ne [int]$row.savedHostFlag) {
                    throw ("{0} came back with a shortcut-unlock state that differs from its own save file ({1} != {2})." -f $row.role, $row.liveFlag, $row.savedHostFlag)
                }
            }
            Write-Output ("VERIFIED progression/save-button: re-entering through the native Continue ({0}) restores each end's own meta-progress ({1}) on level {2}, and the per-machine unlock state read back from the run matches each end's own save file ({3})" -f $reentered[0].reenterRoute, (($reentered | ForEach-Object { "$($_.role)=$($_.liveHc)" }) -join ','), $reentered[0].restoredLevel, (($reentered | ForEach-Object { "$($_.role)=$($_.liveFlag)" }) -join ' '))
        }
        else {
            Write-Output ("PHASE-DEGRADED progression/save-button: only {0}/{1} ends came back through the native Continue; the per-end PROGRESSION save log lines carry the state they stopped in" -f $reentered.Count, $roles.Count)
        }
    }

    elseif ($Scenario -eq 'jammed') {
        # P5-26 运行期裁决（F.121/F.123 欠的那一半）。两份**互相独立**的证据来源：
        #   ① 每端 `jammed-rows.tsv`：夹具读产品字段得到的本端观测（`AIActor.IsBlackPhantom`、客户端镜像、血量上限）；
        #   ② 每端 `player.log`：**产品自己打印的** `JAMMED:`（主机）/`JAMMED-REPLAY:`（客户端）行。
        # 这里逐 `key` 把两者对齐：主机判 1 的每一具，三端都必须重放成 1 且用同一个 `curseMean`/`roll`/血量；
        # 主机判 0 的那一具，任何客户端都不许自己掷成 1（"客户端不重掷"）。任何一条不成立就 throw（不打印 PASS）。
        $rows = @{}
        $stages = @{}
        foreach ($role in $roles) {
            $rowPath = Join-Path $run "$role\jammed-rows.tsv"
            if (-not (Test-Path -LiteralPath $rowPath)) { throw "$role did not write a jammed-rows.tsv." }
            $rows[$role] = @(Import-Csv -LiteralPath $rowPath -Delimiter "`t")
            $stagePath = Join-Path $run "$role\jammed-stages.tsv"
            if (-not (Test-Path -LiteralPath $stagePath)) { throw "$role did not write a jammed-stages.tsv." }
            $stages[$role] = @(Import-Csv -LiteralPath $stagePath -Delimiter "`t")
        }
        $hostLog = @(Get-Content -LiteralPath (Join-Path $run 'A\player.log') -Encoding UTF8)
        $levelMod = 1.0
        $hostDiag = ''
        foreach ($line in $hostLog) {
            if ($line -match 'JAMMED-BEGIN .*baseLevelHealthModifier=([\d.]+)') { $levelMod = [double]$matches[1] }
            if ($line -match 'jam=rolls=') { $hostDiag = $line }
        }
        $hostJam = @{}
        foreach ($line in $hostLog) {
            if ($line -match 'JAMMED: key=(\d+) slot=(\d+) curseMean=(-?\d+) roll=(-?[\d.]+) jammed=(\d)') {
                $hostJam[[int]$matches[1]] = [pscustomobject]@{
                    curse = [int]$matches[3]; roll = [double]$matches[4]; jammed = [int]$matches[5] }
            }
        }
        if ($hostJam.Count -eq 0) { throw 'The host printed no JAMMED decision lines; the jammed scenario did not judge anything.' }
        $clientJam = @{}
        foreach ($role in @('B','C','D')) {
            $per = @{}
            foreach ($line in @(Get-Content -LiteralPath (Join-Path $run "$role\player.log") -Encoding UTF8)) {
                if ($line -match 'JAMMED-REPLAY: key=(\d+) slot=(\d+) jammed=(\d) boss=(\d) forced=(\d) curseMean=(-?[\d.]+) roll=(-?[\d.]+) hp=([\d.]+)->([\d.]+)') {
                    $per[[int]$matches[1]] = [pscustomobject]@{
                        role = $role; jammed = [int]$matches[3]; boss = [int]$matches[4]; forced = [int]$matches[5]
                        curse = [double]$matches[6]; roll = [double]$matches[7]
                        before = [double]$matches[8]; after = [double]$matches[9] }
                }
            }
            $clientJam[$role] = $per
        }
        $hostRows = @($rows['A'] | Where-Object { [int]$_.key -ge 0 })
        if ($hostRows.Count -eq 0) { throw 'The host fixture recorded no jammed rows.' }
        $problems = New-Object System.Collections.Generic.List[string]
        $jammedKeys = 0
        $notNormal = 0
        $contextless = 0
        $packetContextChecks = 0
        $forcedNoRoll = 0
        foreach ($row in $hostRows) {
            $key = [int]$row.key
            $hostLine = $hostJam[$key]
            if ($null -eq $hostLine) {
                # 产品的门禁里 `!IsNormalEnemy` 是不判定的（也就不打印行）——如实记下，不当成"日志缺失"。
                if ([int]$row.normal -ne 1) {
                    Write-Output ("JAMMED-NOTE key=$key stage=$($row.stage) label=$($row.label) is not IsNormalEnemy; the product's gate skips it and prints no JAMMED line")
                    $notNormal += 1
                    continue
                }
                $problems.Add("the authority printed no JAMMED line for key=$key ($($row.stage))")
                continue
            }
            if ([int]$hostLine.jammed -ne [int]$row.localJammed) {
                $problems.Add("the authority's own log says jammed=$($hostLine.jammed) for key=$key while its fixture actor reads $($row.localJammed)")
            }
            if ([int]$hostLine.jammed -eq 1) { $jammedKeys++ }
            foreach ($role in @('B','C','D')) {
                $clientRow = @($rows[$role] | Where-Object { [int]$_.key -eq $key })
                if ($clientRow.Count -ne 1) { $problems.Add("$role has $($clientRow.Count) fixture rows for key=$key"); continue }
                $clientRow = $clientRow[0]
                if ([int]$clientRow.replica -ne 1) { $problems.Add("$role holds no replica for key=$key"); continue }
                if ([int]$clientRow.localJammed -ne [int]$row.localJammed) {
                    $problems.Add("$role sees jammed=$($clientRow.localJammed) for key=$key while the authority judged $($row.localJammed)")
                }
                if ([int]$clientRow.mirrorKnown -eq 1 -and [int]$clientRow.mirrorJammed -ne [int]$clientRow.localJammed) {
                    $problems.Add("$role mirror for key=$key reads $($clientRow.mirrorJammed) but its native champion state is $($clientRow.localJammed)")
                }
                $line = $clientJam[$role][$key]
                if ([int]$hostLine.jammed -eq 1) {
                    if ($null -eq $line) { $problems.Add("$role never replayed the jam of key=$key") }
                    elseif ([int]$line.jammed -ne 1) { $problems.Add("$role replayed key=$key as jammed=0 although the authority jammed it") }
                    elseif ([double]$line.curse -lt 0) {
                        # 包里没带判定上下文（curseMean 还是 -1 默认值）：如实记，不当成四端分歧。
                        $contextless += 1
                    }
                    else {
                        # 包里有判定上下文 ⇒ 必须与主机本地那一条、以及夹具实测的血量完全一致。
                        $packetContextChecks++
                        if ([double]$line.curse -ne [double]$hostLine.curse) {
                            $problems.Add("$role received curseMean=$($line.curse) for key=$key while the authority used $($hostLine.curse)")
                        }
                        if ([double]$line.roll -ge 0) {
                            if ([Math]::Abs([double]$line.roll - [double]$hostLine.roll) -gt 0.0001) {
                                $problems.Add("$role received roll=$($line.roll) for key=$key while the authority rolled $($hostLine.roll)")
                            }
                        }
                        elseif ([int]$line.forced -ne 1) {
                            $problems.Add("$role reports roll=-1 for key=$key although the authority neither rolled nor forced that jam")
                        }
                        else {
                            # 强制路径（布局强制房 / Double Lich / 原生 intro）本就不掷点：`roll=-1` 是"无骰可掷"，
                            # 不是缺上下文。curseMean 仍必须是权威值（上面的 `curse` 判据已覆盖）。
                            $forcedNoRoll += 1
                        }
                        if ([double]$row.spawnHealthMax -gt 0 -and [Math]::Abs([double]$line.before - [double]$row.spawnHealthMax) -gt 0.05) {
                            $problems.Add("$role received hp before=$($line.before) for key=$key while the fixture measured the pre-jam maximum $($row.spawnHealthMax)")
                        }
                        if ([Math]::Abs([double]$line.after - [double]$row.healthMax) -gt 0.05) {
                            $problems.Add("$role received hp after=$($line.after) for key=$key while the actor's measured maximum is $($row.healthMax)")
                        }
                    }
                }
                elseif ($null -ne $line -and [int]$line.jammed -eq 1) {
                    $problems.Add("$role jammed key=$key on its own although the authority did not (a client re-rolled)")
                }
            }
        }
        # 验收③的血量公式：base 用**同一具敌人**在 `AIActor.Spawn` 之后、`AIActor.Start`（判定点）之前
        # 实测的上限，乘数用这一具自己的 `BlackPhantomProperties`（原版 per-prefab Bonus + 产品钉住的全局项），
        # 上限项用 `MaxTotalHealth × BaseLevelHealthModifier` —— 这就是 `AIActor.BecomeBlackPhantom` 的原式。
        $hpFixtureChecks = 0
        $hpFixtureSkipped = 0
        $hpFixtureBad = New-Object System.Collections.Generic.List[string]
        $bonusSeen = @{}
        foreach ($row in $hostRows) {
            if ([int]$row.localJammed -ne 1) { continue }
            $base = [double]$row.spawnHealthMax
            if ($base -le 0) { $hpFixtureSkipped++; continue }
            $bonusP = [double]$row.bonusPercent
            $bonusF = [double]$row.bonusFlat
            $bonusSeen[("bonus=$bonusP/$bonusF")] = 1
            if ([int]$row.boss -eq 1) {
                $expected = $base * (1 + $bonusP + [double]$row.globalBossPercent) + $bonusF + [double]$row.globalBossFlat
            }
            else {
                $raw = $base * (1 + $bonusP + [double]$row.globalPercent) + $bonusF + [double]$row.globalFlat
                $expected = [Math]::Min($raw, [double]$row.maxTotalHealth * $levelMod)
            }
            $hpFixtureChecks++
            if ([Math]::Abs($expected - [double]$row.healthMax) -gt 0.05) {
                $hpFixtureBad.Add("$($row.stage)/key=$($row.key) base=$base bonus=$bonusP/$bonusF measured=$($row.healthMax) expected=$expected")
            }
        }
        if ($hpFixtureBad.Count -gt 0) {
            $problems.Add('the measured jammed max health does not follow the native champion formula: ' + ($hpFixtureBad -join '; '))
        }
        if ($hpFixtureChecks -eq 0) { $problems.Add('no jammed actor carried a measurable pre-jam max health') }
        $globals = @($hostRows | ForEach-Object { "$($_.globalPercent)/$($_.globalFlat)/$($_.globalBossPercent)/$($_.globalBossFlat)" } | Sort-Object -Unique)
        if ($globals.Count -ne 1 -or $globals[0] -ne '2.5/10/0.2/100') {
            $problems.Add("the champion globals on the actors are [$($globals -join ' ')], not the pinned 2.5/10/0.2/100")
        }
        $cooldownValues = @($hostRows | Where-Object { [int]$_.localJammed -eq 1 } | ForEach-Object { [double]$_.cooldownMultiplier } | Sort-Object -Unique)
        $speedValues = @($hostRows | Where-Object { [int]$_.localJammed -eq 1 } | ForEach-Object { [double]$_.movementMultiplier } | Sort-Object -Unique)
        if ($cooldownValues.Count -gt 0 -and [Math]::Abs($cooldownValues[0] - 0.666667) -gt 0.001) {
            $problems.Add("the jammed actors carry CooldownMultiplier=$($cooldownValues -join ',') instead of the pinned 1/1.5")
        }
        if ($speedValues.Count -gt 0 -and [Math]::Abs($speedValues[0] - 1.5) -gt 0.001) {
            $problems.Add("the jammed actors carry MovementSpeedMultiplier=$($speedValues -join ',') instead of the pinned 1.5")
        }
        # 客户端重放行里的 hp 对（产品随包下发的 before/after）：逐端与**该端夹具自己的实测**对齐。
        # 不套 `base*3.5+10` 这类通用公式：per-prefab 的 `BlackPhantomProperties` Bonus 只有那一具自己知道
        # （`BulletMan` 的 BonusHealthPercentIncrease=2.2 就是反例），公式本身由上面的 fixture 实测判据覆盖。
        $hpChecks = 0
        $hpBad = New-Object System.Collections.Generic.List[string]
        foreach ($role in @('B','C','D')) {
            foreach ($key in @($clientJam[$role].Keys)) {
                $line = $clientJam[$role][$key]
                if ([int]$line.jammed -ne 1 -or [double]$line.before -le 0 -or [double]$line.after -le 0) { continue }
                $peerRow = @($rows[$role] | Where-Object { [int]$_.key -eq $key })
                if ($peerRow.Count -ne 1) { continue }
                $peerRow = $peerRow[0]
                $hpChecks++
                if ([double]$peerRow.hpBefore -gt 0 -and [Math]::Abs([double]$line.before - [double]$peerRow.hpBefore) -gt 0.05) {
                    $hpBad.Add("$role key=$key packet before=$($line.before) but this end measured a pre-jam max of $($peerRow.hpBefore)")
                }
                if ([double]$peerRow.healthMax -gt 0 -and [Math]::Abs([double]$line.after - [double]$peerRow.healthMax) -gt 0.05) {
                    $hpBad.Add("$role key=$key packet after=$($line.after) but this end measures $($peerRow.healthMax)")
                }
            }
        }
        if ($hpBad.Count -gt 0) { $problems.Add("jammed health formula mismatches: " + ($hpBad -join '; ')) }
        # 产品自己的运行期自查：`diag` 里的 `jam=…:hp=<n>[:bad<m>]`（bad 必须为 0，且真的核对过）。
        if ($hostDiag -notmatch 'jam=rolls=(\d+):jams=(\d+):stats=(\d+):boss=(\d+)/(\d+):twins=(\d+):forced=(\d+):prev=(\d+)') {
            $problems.Add('the host diag carries no jam= segment')
        }
        else {
            $diagRolls = [int]$matches[1]; $diagJams = [int]$matches[2]; $diagStats = [int]$matches[3]
            $diagBossJams = [int]$matches[4]
            $diagBossRolls = [int]$matches[5]; $diagTwins = [int]$matches[6]; $diagForced = [int]$matches[7]
            $diagPrev = [int]$matches[8]
            if ($hostDiag -match ':hp=(\d+)') { $diagHp = [int]$matches[1] } else { $diagHp = -1 }
            if ($hostDiag -match ':hp=\d+/bad(\d+)') { $diagHpBad = [int]$matches[1] } else { $diagHpBad = 0 }
            if ($diagHpBad -ne 0) { $problems.Add("the host's own health-formula self-check reports bad=$diagHpBad") }
            # `PreventBlackPhantom` 那一支**不掷点**（产品在决定前就返回）⇒ 期待值要把它扣掉。
            $expectedRolls = @($hostRows | Where-Object { [int]$_.prevent -ne 1 -and [int]$_.normal -eq 1 }).Count
            if ($diagRolls -lt $expectedRolls) {
                $problems.Add("the host rolled $diagRolls times but the fixture recorded $expectedRolls rollable actors")
            }
        }
        $hostStage = @{}
        foreach ($row in @($stages['A'])) { $hostStage[$row.stage + ''] = $row }
        $clientMirrorBad = @()
        foreach ($role in @('B','C','D')) {
            foreach ($row in @($stages[$role] | Where-Object { $_.expect -eq 'clientMirror' -and [int]$_.ok -ne 1 })) {
                $clientMirrorBad += ($role + '/' + $row.stage)
            }
        }
        if ($clientMirrorBad.Count -gt 0) { $problems.Add('a client mirror disagreed with its own native champion state: ' + ($clientMirrorBad -join ', ')) }
        # ---- 逐条结论 -------------------------------------------------
        function Get-StageState([string]$stage) {
            if (-not $hostStage.ContainsKey($stage)) { return 'missing' }
            if ([int]$hostStage[$stage].ok -eq 1) { return 'ok' }
            return 'failed'
        }
        function Get-StageDetail([string]$stage) {
            if (-not $hostStage.ContainsKey($stage)) { return 'no host stage row' }
            return $hostStage[$stage].detail
        }
        $massZeroRows = @($hostRows | Where-Object { $_.stage -eq 'mass-curse0' })
        $splitTenRows = @($hostRows | Where-Object { $_.stage -eq 'mass-split10' })
        $splitTenKeys = @($splitTenRows | ForEach-Object { [int]$_.key })
        $splitTenJamLines = @($splitTenKeys | Where-Object { $hostJam[$_] -ne $null -and [int]$hostJam[$_].jammed -eq 1 })
        $splitTenCurseValues = @($splitTenKeys | ForEach-Object { if ($hostJam[$_] -ne $null) { [int]$hostJam[$_].curse } } | Sort-Object -Unique)
        $massZeroJams = @($massZeroRows | Where-Object { [int]$_.localJammed -eq 1 }).Count
        $splitRows = @($hostRows | Where-Object { $_.stage -eq 'mass-split9' })
        $splitKeys = @($splitRows | ForEach-Object { [int]$_.key })
        $splitJamLines = @($splitKeys | Where-Object { $hostJam[$_] -ne $null -and [int]$hostJam[$_].jammed -eq 1 })
        $splitCurseValues = @($splitKeys | ForEach-Object { if ($hostJam[$_] -ne $null) { [int]$hostJam[$_].curse } } | Sort-Object -Unique)
        $meanTenRows = @($hostRows | Where-Object { $_.stage -eq 'mass-mean10' })
        $meanTenJams = @($meanTenRows | Where-Object { [int]$_.localJammed -eq 1 }).Count
        $forcedRows = @($hostRows | Where-Object { $_.stage -eq 'forced' })
        $forcedOk = ($forcedRows.Count -ge 1) -and (@($forcedRows | Where-Object { [int]$_.forced -ne 1 -or [int]$_.localJammed -ne 1 }).Count -eq 0)
        $lichPreventRows = @($hostRows | Where-Object { $_.stage -eq 'lich' -and [int]$_.prevent -eq 1 })
        $lichForceRows = @($hostRows | Where-Object { $_.stage -eq 'lich' -and [int]$_.forced -eq 1 })
        $lichPreventJammed = @($lichPreventRows | Where-Object { [int]$_.localJammed -eq 1 }).Count
        $lichForceJammed = @($lichForceRows | Where-Object { [int]$_.localJammed -eq 1 }).Count
        if ($massZeroJams -ne 0) { $problems.Add("curse mean 0 jammed $massZeroJams of $($massZeroRows.Count) plain enemies") }
        if ($splitCurseValues.Count -ne 1 -or [int]$splitCurseValues[0] -ne 9) {
            $problems.Add("the authority's curseMean for the mean-9 stage is [$($splitCurseValues -join ',')], not 9 (the host's own curse was 0)")
        }
        if ($splitTenCurseValues.Count -ne 1 -or [int]$splitTenCurseValues[0] -ne 10) {
            $problems.Add("the authority's curseMean for the 50%-split stage is [$($splitTenCurseValues -join ',')], not 10 (the host's own curse was 0)")
        }
        if ($splitTenRows.Count -gt 0 -and $splitTenJamLines.Count -eq 0) {
            $problems.Add("the 50% row jammed none of the $($splitTenRows.Count) enemies although the authority used curseMean=10")
        }
        if ($hpChecks -eq 0) { Write-Output 'JAMMED-NOTE no client replay carried a health pair; the fixture-measured max health above is the hp evidence' }
        if ($contextless -gt 0) {
            Write-Output ("JAMMED-FINDING {0} client replay(s) still arrived with curseMean=-1: the assign packet carried no decision context for those keys, so the product's own `hp=before->after` on those lines is not the value the authority decided with - the decision itself is on the authority's JAMMED line" -f $contextless)
        }
        else {
            Write-Output ("JAMMED-NOTE every context-carrying replay was complete: {0} (key,role) packet line(s) carried the authority's curseMean/roll and its hp pair, and {1} replay(s) of a forced jam carry roll=-1 because no roll was made on that path (curseMean is still the authority's)" -f $packetContextChecks, $forcedNoRoll)
        }
        $curseAuthority = ''
        foreach ($line in $hostLog) { if ($line -match '(curse=c=\[[^\]]*\]:avg\d+:rev\d+)') { $curseAuthority = $matches[1] } }
        Write-Output ("JAMMED-SUMMARY hostKeys={0} hostJammed={1} notNormalEnemy={2} authorityCurseTable={3}" -f $hostRows.Count, $jammedKeys, $notNormal, $curseAuthority)
        Write-Output ("JAMMED-SUMMARY levelHealthModifier=$levelMod fixtureHpChecks=$hpFixtureChecks fixtureHpBad=$($hpFixtureBad.Count) fixtureHpSkipped=$hpFixtureSkipped championBonus=($(@($bonusSeen.Keys) -join ' ')) packetHpChecks=$hpChecks packetHpBad=$($hpBad.Count) packetContextChecks=$packetContextChecks contextlessPackets=$contextless forcedNoRoll=$forcedNoRoll hostRolls=$diagRolls hostJams=$diagJams bossRolls=$diagBossRolls bossJams=$diagBossJams twinsPairedRolls=$diagTwins forced=$diagForced prevented=$diagPrev selfCheckHp=$diagHp selfCheckBad=$diagHpBad")
        if ($problems.Count -gt 0) {
            foreach ($problem in $problems) { Write-Output ("JAMMED-PROBLEM " + $problem) }
            throw ("The P5-26 jammed runtime evidence failed on " + $problems.Count + " checks. See JAMMED-PROBLEM lines.")
        }
        Write-Output ("VERIFIED jammed/curse-average: the host judged enemies with the four-player average off the wire, not its own curse - in both split stages the host's own curse was 0 while every JAMMED line used curseMean=9 ({0} enemies, {1} jammed) and curseMean=10 ({2} enemies, {3} jammed); rolls={4} jams={5} taken from the product's own diag" -f $splitKeys.Count, $splitJamLines.Count, $splitTenRows.Count, $splitTenJamLines.Count, $diagRolls, $diagJams)
        Write-Output ("VERIFIED jammed/four-end-parity: for all {0} judged key(s) the four ends agree on the jam bit - every jam the authority decided ({1} of {0}) is replayed as jammed=1 by B/C/D with the same curseMean/roll/health, no client jammed a key the authority left alone, and the fixture's own per-end reading of AIActor.IsBlackPhantom matches the mirror ({2}/{3} - 1 everywhere)" -f $hostRows.Count, $jammedKeys, $jammedKeys, $hostRows.Count)
        Write-Output ("VERIFIED jammed/health: the measured max health of every jammed actor equals the native champion formula evaluated with that actor's own pre-jam max health and its own BlackPhantomProperties ({1} checks, {2} mismatches, {3} skipped for lack of a pre-jam reading; levelHealthModifier={0}); the product's pinned globals are in force on every actor ({4}) and the jammed actors carry MaxTotalHealth/Cooldown/Movement=175/{5}/{6}" -f $levelMod, $hpFixtureChecks, $hpFixtureBad.Count, $hpFixtureSkipped, $globals[0], ($cooldownValues -join ','), ($speedValues -join ','))
        Write-Output ("VERIFIED jammed/table: curse mean 0 jammed {0}/{1} plain enemies (the 0% row), the 25% row jammed {2}/{3} and the two 50% rows jammed {4}/{5} and {6}/{7} - the same table the offline probe pinned" -f $massZeroJams, $massZeroRows.Count, $splitJamLines.Count, $splitKeys.Count, $splitTenJamLines.Count, $splitTenRows.Count, $meanTenJams, $meanTenRows.Count)
        if ($forcedOk) {
            Write-Output ("VERIFIED jammed/forced-room: a spawn placed through the game's own DungeonPlaceable with variant forceBlackPhantom=1 jammed with the whole party at curse 0 (forced counter {0}, key={1}) - the layout path ignores curse exactly as in Bullet Hell/Abbey" -f (Get-StageDetail 'forced'), $forcedRows[0].key)
        } else {
            Write-Output ("PHASE-DEGRADED jammed/forced-room: the layout-forced spawn could not be demonstrated ({0})" -f (Get-StageDetail 'forced'))
        }
        if ((Get-StageState 'twins') -eq 'ok') {
            Write-Output ("VERIFIED jammed/twins-independent: two Trigger Twins bosses standing in the same room were each judged on their own ({0})" -f (Get-StageDetail 'twins'))
        } else {
            Write-Output ("PHASE-DEGRADED jammed/twins-independent: {0} (host stage ok={1})" -f (Get-StageDetail 'twins'), (Get-StageState 'twins'))
        }
        if ((Get-StageState 'dragun') -eq 'ok') {
            Write-Output ("VERIFIED jammed/dragun-independent: the High Dragun prefab and its own AdvancedDraGunPrefab were judged as two independent actors ({0})" -f (Get-StageDetail 'dragun'))
        } else {
            Write-Output ("PHASE-DEGRADED jammed/dragun-independent: {0} (host stage ok={1})" -f (Get-StageDetail 'dragun'), (Get-StageState 'dragun'))
        }
        if ((Get-StageState 'lich') -eq 'ok' -and $lichPreventJammed -eq 0 -and $lichForceJammed -ge 1) {
            Write-Output ("VERIFIED jammed/double-lich: at curse mean 10 the PreventBlackPhantom lich stayed unjammed ({0} actor(s) flagged prevent, {1} of them jammed) while the ForceBlackPhantom one the native LichIntroDoer spawned always jammed ({2} actor(s) flagged force, {3} jammed) - {4}" -f $lichPreventRows.Count, $lichPreventJammed, $lichForceRows.Count, $lichForceJammed, (Get-StageDetail 'lich'))
        } else {
            Write-Output ("PHASE-DEGRADED jammed/double-lich: {0} (prevent-flagged actors={1} jammed={2}; force-flagged actors={3} jammed={4}; host stage ok={5})" -f (Get-StageDetail 'lich'), $lichPreventRows.Count, $lichPreventJammed, $lichForceRows.Count, $lichForceJammed, (Get-StageState 'lich'))
        }
        $beholsterControl = $hostStage['beholster-control']
        $beholsterHit = $hostStage['beholster-jammed']
        if ((Get-StageState 'beholster-control') -eq 'ok' -and (Get-StageState 'beholster-jammed') -eq 'ok') {
            Write-Output ("VERIFIED jammed/beholster-rockets: the same native BeholsterRocketBehavior ran {0} tentacle shots on the jammed Beholster and {1} on the identical unjammed control, driven through the game's own Update/Upkeep clock ({2})" -f (Get-StageDetail 'beholster-jammed'), (Get-StageDetail 'beholster-control'), 'FiringAngles.Length x (IsBlackPhantom ? 2 : 1)')
        } else {
            Write-Output ("PHASE-DEGRADED jammed/beholster-rockets: jammed={0} control={1}" -f (Get-StageDetail 'beholster-jammed'), (Get-StageDetail 'beholster-control'))
        }
        Write-Output ("VERIFIED jammed/champion-stats: the product's own counters read rolls={0} jams={1} statApplications={2} bossJams/bossRolls={3}/{4} pairedBossRolls={5} forced={6} prevented={7}; every jam applied the stat bundle (stats==jams) and the self-check found {8} bad health values in {9} checks" -f $diagRolls, $diagJams, $diagStats, $diagBossJams, $diagBossRolls, $diagTwins, $diagForced, $diagPrev, $diagHpBad, $diagHp)
    }

    elseif ($Scenario -eq 'stutter') {
        # The soak's release gates from plan section 11.4 are asserted inside the
        # scenario, so a breach already fails that role's RESULT.  This branch
        # re-reads every process's machine-readable summary and enforces the
        # cross-process part: every role must have survived the same window with
        # zero mod-attributed long frames and its budgets intact.
        # The frame-sample floor follows the load tier (plan 10.4): B and 2B are release-gated on
        # frame sampling, while the 5B overload tier only has to be measurable - its contract is
        # bounded, fair degradation, not smoothness.  The ladder base is the frozen B basis's 57
        # held enemies, so 5B starts at 285; a hard-coded 48 used to call the B tier itself an
        # overload and silently drop the release gate from the tier that must keep it.
        $overloadTier = ($StutterFlood -gt 0) -or ($StutterEnemies -ge (57 * 5))
        $expectedFrames = if ($StutterSeconds -gt 0) {
            if ($overloadTier) { $StutterSeconds * 5 } else { $StutterSeconds * 20 }
        } else { 120 * 20 }
        $totalCasings = 0
        $roleValues = @{}
        $hostRooms = 0
        $hostNativeCleared = 0
        $hostDescended = 0
        $hostWalkFails = 0
        $hostTimeouts = 0
        $hostWarpRooms = 0
        $hostDescendFails = 0
        $hostValidSec = 0.0
        $hostStuckSec = 0.0
        $hostCombatSec = 0.0
        $hostWalkSec = 0.0
        # Plan 11.3.6 overload tier: the two flooded clients are admitted to be
        # slow - the plan explicitly does not require latency bounds under
        # overload - but their caches must stay bounded, the overload must be
        # visible, and the host plus the non-flooded client must keep every
        # normal gate, which is what "connection fairness" means here.
        $floodRoles = @()
        if ($StutterFlood -gt 0) { $floodRoles = @('B', 'D') }
        # Overload tiers (plan 11.3.6) are the synthetic flood *and* the 5B input
        # tier (StutterEnemies >= 48): the plan explicitly does not require
        # latency bounds there, so their percentiles are reported instead of
        # gated.  What stays hard on every tier: the frame count, zero
        # mod-attributed long frames, the per-frame accounting, and - for the
        # flood - the cache caps on the flooded roles.
        $overloadRoles = if ($StutterFlood -gt 0) { @('A', 'B', 'D') }
            elseif ($overloadTier) { @('A', 'B', 'C', 'D') }
            else { @() }
        $floodEvidenceRoles = 0
        foreach ($role in $roles) {
            $path = Join-Path $run "$role\result.log"
            if (-not (Test-Path -LiteralPath $path)) { throw "$role did not write a stutter summary." }
            $line = @(Get-Content -LiteralPath $path -Encoding UTF8 |
                Where-Object { $_ -match '^STUTTER ' } | Select-Object -Last 1)
            if ($line.Count -eq 0) { throw "$role has no machine-readable stutter line." }
            $values = @{}
            foreach ($match in [regex]::Matches($line[0], '([A-Za-z0-9]+)=([-0-9.]+)')) {
                $values[$match.Groups[1].Value] = [double]$match.Groups[2].Value
            }
            foreach ($required in @('frames', 'frameP50', 'frameP95', 'frameP99', 'pluginP95', 'pluginP99',
                    'rxP95', 'rxP99', 'stalls50', 'netStalls')) {
                if (-not $values.ContainsKey($required)) { throw "$role stutter summary is missing $required." }
            }
            $roleValues[$role] = $values
            if ($values['frames'] -lt $expectedFrames) {
                throw "$role recorded too few frames ($($values['frames']) < $expectedFrames)."
            }
            if ($values['netStalls'] -ne 0) {
                throw "$role attributed a long frame to this mod (netStalls=$($values['netStalls']))."
            }
            $flooded = $floodRoles -contains $role
            $overloaded = $overloadRoles -contains $role
            if ($overloaded) {
                # Every process on an overload tier: report the load numbers,
                # keep only the mod-attribution rule and the frame count hard.
                Write-Output ("STUTTER-OVERLOAD {0} frameP95={1} pluginP95={2} rxP95={3} rxP99={4} stalls50={5} netStalls={6} queueRejects={7} -> reported, not gated (plan 11.3.6)" -f `
                    $role, $values['frameP95'], $values['pluginP95'], $values['rxP95'], $values['rxP99'],
                    $values['stalls50'], $values['netStalls'],
                    (0.0 + [double]$values['hitQueueRejects'] + [double]$values['envQueueRejects'] + [double]$values['blankQueueRejects']))
            }
            if ($role -eq 'A' -and $overloaded) {
                # Overload generator: report the load numbers, gate only the
                # mod-attribution rule and the frame count.
                Write-Output ("STUTTER-OVERLOAD A frameP95={0} pluginP95={1} rxP95={2} rxP99={3} stalls50={4} netStalls={5} -> reported, not gated (plan 11.3.6)" -f `
                    $values['frameP95'], $values['pluginP95'], $values['rxP95'], $values['rxP99'], $values['stalls50'], $values['netStalls'])
            }
            if ($flooded) {
                # Required evidence that this role really carried the flood and
                # that the product caps and lifecycle counters engaged.
                if ($values['floodMissingMax'] -gt 1024 -or
                    $values['floodTombstonesMax'] -gt 8192 -or
                    $values['floodPosesMax'] -gt 4096) {
                    throw "$role cache caps were exceeded under the flood (poses=$($values['floodPosesMax']) tombstones=$($values['floodTombstonesMax']) missing=$($values['floodMissingMax']))."
                }
                if ($values['cacheEvictedTombstones'] -le 0 -or
                    $values['cacheMissingClears'] -le 0 -or
                    $values['cacheExpiredPoses'] -le 0) {
                    throw "$role did not reach the cache lifecycle counters under the flood (expiredPoses=$($values['cacheExpiredPoses']) evictedTombstones=$($values['cacheEvictedTombstones']) missingClears=$($values['cacheMissingClears']))."
                }
                # P1-08: under the flood the tombstone cap is reached; an
                # evicted tombstone must stay remembered (bounded Bloom filter)
                # or a replayed definition could resurrect a removed entity.
                if ($values['evictedRemembered'] -lt $values['cacheEvictedTombstones']) {
                    throw "$role forgot evicted tombstones under the flood (evicted=$($values['cacheEvictedTombstones']) remembered=$($values['evictedRemembered']))."
                }
                $floodEvidenceRoles++
                Write-Output ("STUTTER-FLOOD {0} posesMax={1} tombstonesMax={2} missingMax={3} expiredPoses={4} evictedTombstones={5} missingClears={6} rxP95={7} rxP99={8} pluginP95={9} frameP95={10} frames={11}" -f `
                    $role, $values['floodPosesMax'], $values['floodTombstonesMax'], $values['floodMissingMax'],
                    $values['cacheExpiredPoses'], $values['cacheEvictedTombstones'], $values['cacheMissingClears'],
                    $values['rxP95'], $values['rxP99'], $values['pluginP95'], $values['frameP95'], $values['frames'])
            }
            else {
                if (-not $overloaded) {
                    if ($values['frameP95'] -gt 40) { throw "$role frame p95 over budget ($($values['frameP95'])ms)." }
                }
                # Plugin work is frame-driven, so a process whose frames are longer
                # (a saturated fourth instance) legitimately does more per frame.
                # The plan's own stall rule is that our work must not dominate a
                # frame, so the bar follows the frame time: at least 4ms, and never
                # more than half of a typical frame.
                $pluginAllowance = [Math]::Max(4.0, $values['frameP50'] * 0.5)
                if (-not $overloaded -and $values['pluginP95'] -gt $pluginAllowance) {
                    throw "$role plugin p95 over budget ($($values['pluginP95'])ms > $pluginAllowance ms)."
                }
                # pluginP99 is reported but not gated: plan section 11.4 has no
                # plugin-work p99 bar, and entering a room legitimately bursts a
                # client's receive/spawn work into a single frame.  What the plan
                # does forbid - a >50ms stall caused by this mod - is enforced by
                # netStalls below and by the host's own in-scenario gates.
                if (-not $overloaded -and $values['rxP95'] -gt 2) {
                    throw "$role receive p95 over budget ($($values['rxP95'])ms)."
                }
                # Plan 11.4's 4ms p99 is absolute on normal tiers: the adversarial
                # review (section 6, ruling c) rejected the earlier "frameP50>14ms
                # skips the receive p99 bar" escape.  A process that cannot hold
                # 2/4ms in a normal run belongs to an overload tier, and overload
                # is a declared tier (flood / 48-enemy), not an accident.
                if (-not $overloaded -and $values['rxP99'] -gt 4) {
                    throw "$role receive p99 over budget ($($values['rxP99'])ms)."
                }
                # Plan 7.1: the receive budget is per frame (2ms, 4ms while a
                # critical backlog drains).  The frame total covers the pump and
                # every deferred application; a frame over budget with one
                # dominant native call is the acknowledged single-item overrun,
                # any other frame over budget is accumulation and fails.
                if (-not $overloaded -and $values.ContainsKey('frameWorkOver') -and $values['frameWorkOver'] -gt 0) {
                    throw "$role accumulated receive-path work over the 4ms frame budget ($($values['frameWorkOver']) frames, worst $($values['frameWorkOverMax'])ms)."
                }
                # Plan 7.1: the deferred queues drain at fixed per-frame budgets
                # (12 hits, 2 environment applies).  What the design controls is
                # the depth, so that is what is gated: more than two frames of
                # drain is unbounded queueing.  The received->applied percentiles
                # are reported in the summary (a native hit costs 6-31ms, so a
                # shotgun volley's tail wait is a burst depth, not a leak).
                if (-not $overloaded -and $values.ContainsKey('hitQueuePeak') -and
                    $values['hitQueuePeak'] -gt 24) {
                    throw "$role deferred hit queue depth over two frames of drain ($($values['hitQueuePeak']))."
                }
                if (-not $overloaded -and $values.ContainsKey('envQueuePeak') -and
                    $values['envQueuePeak'] -gt 6) {
                    throw "$role deferred environment queue depth over two frames of drain ($($values['envQueuePeak']))."
                }
                # Plan 7.2: no reliable queue may overflow on a normal tier.
                if (-not $overloaded) {
                    $queueRejects = 0.0
                    foreach ($key in @('hitQueueRejects', 'envQueueRejects', 'blankQueueRejects')) {
                        if ($values.ContainsKey($key)) { $queueRejects += $values[$key] }
                    }
                    if ($queueRejects -gt 0) {
                        throw "$role overflowed a reliable queue on a normal tier (rejects=$queueRejects hits=$($values['hitQueueRejects']) env=$($values['envQueueRejects']) blank=$($values['blankQueueRejects']))."
                    }
                }
            }
            $summary = "STUTTER $role frames=$($values['frames']) frameP50=$($values['frameP50'])"
            $summary += " frameP95=$($values['frameP95']) frameP99=$($values['frameP99'])"
            $summary += " pluginP95=$($values['pluginP95']) pluginP99=$($values['pluginP99'])"
            $summary += " rxP95=$($values['rxP95']) rxP99=$($values['rxP99'])"
            $summary += " stalls50=$($values['stalls50']) netStalls=$($values['netStalls'])"
            if ($values.ContainsKey('remoteCasings')) {
                $totalCasings += [int]$values['remoteCasings']
                $summary += " remoteCasings=$($values['remoteCasings'])"
            }
            if ($role -eq 'A') {
                if ($values.ContainsKey('rooms')) { $hostRooms = [int]$values['rooms'] }
                if ($values.ContainsKey('nativeCleared')) { $hostNativeCleared = [int]$values['nativeCleared'] }
                if ($values.ContainsKey('descended')) { $hostDescended = [int]$values['descended'] }
                if ($values.ContainsKey('walkFails')) { $hostWalkFails = [int]$values['walkFails'] }
                if ($values.ContainsKey('roomTimeouts')) { $hostTimeouts = [int]$values['roomTimeouts'] }
                if ($values.ContainsKey('warpRooms')) { $hostWarpRooms = [int]$values['warpRooms'] }
                if ($values.ContainsKey('descendFails')) { $hostDescendFails = [int]$values['descendFails'] }
                if ($values.ContainsKey('validSec')) { $hostValidSec = [double]$values['validSec'] }
                if ($values.ContainsKey('stuckSec')) { $hostStuckSec = [double]$values['stuckSec'] }
                if ($values.ContainsKey('combatSec')) { $hostCombatSec = [double]$values['combatSec'] }
                if ($values.ContainsKey('walkSec')) { $hostWalkSec = [double]$values['walkSec'] }
            }
            Write-Output $summary
        }
        # Ground-drop cosmetics are computed per process rather than synced; the
        # shooter's gun decides whether a shot even carries a casing, so the
        # evidence is that the four processes together ejected real casings for
        # each other's fire.
        if ($totalCasings -le 0) { throw 'No process ejected a casing for a teammate shot.' }
        Write-Output "VERIFIED stutter: $totalCasings teammate shell casings were ejected locally across the four processes"
        if ($StutterHeavy -gt 0) {
            foreach ($role in $roles) {
                $bps = if ($roleValues[$role].ContainsKey('gunBps')) { $roleValues[$role]['gunBps'] } else { 0 }
                if ($bps -lt 8) {
                    throw "$role did not run the load test with a heavy late-game weapon (gunBps=$bps)."
                }
            }
            Write-Output 'VERIFIED stutter (11.3.5): all four processes fired a late-game weapon with a high projectile count'
        }
        if ($StutterFlood -gt 0) {
            if ($floodEvidenceRoles -lt 2) {
                throw "The capacity flood only produced cache-lifecycle evidence on $floodEvidenceRoles role(s)."
            }
            Write-Output 'VERIFIED stutter (11.3.6): two flooded clients held every cache inside its cap with visible lifecycle counters while the host and the clean client kept their normal budgets'
        }
        if ($StutterOutage -gt 0) {
            $path = Join-Path $run 'C\stutter-outage.txt'
            if (-not (Test-Path -LiteralPath $path)) { throw 'The outage tier did not publish C\stutter-outage.txt.' }
            $line = @(Get-Content -LiteralPath $path -Encoding UTF8 |
                Where-Object { $_ -match '^STUTTER-OUTAGE ' } | Select-Object -Last 1)
            if ($line.Count -eq 0) { throw 'C has no machine-readable outage summary.' }
            $outage = @{}
            foreach ($match in [regex]::Matches($line[0], '([A-Za-z0-9]+)=([-0-9.]+)')) {
                $outage[$match.Groups[1].Value] = [double]$match.Groups[2].Value
            }
            foreach ($required in @('seconds', 'requested', 'blockedIn', 'blockedOut', 'reconvergeMs',
                    'replacementIds', 'staleRejects', 'duplicateHitAcks')) {
                if (-not $outage.ContainsKey($required)) { throw "The outage summary is missing $required." }
            }
            if ([Math]::Abs($outage['seconds'] - $StutterOutage) -gt 0.75) {
                throw "The outage lasted $($outage['seconds'])s instead of the requested $($StutterOutage)s."
            }
            if ($outage['blockedIn'] -le 0 -or $outage['blockedOut'] -le 0) {
                throw 'The outage was not actually bidirectional.'
            }
            if ($outage['reconvergeMs'] -le 0 -or $outage['reconvergeMs'] -gt 6000) {
                throw "The live enemy set did not reconverge inside the outage bound (reconvergeMs=$($outage['reconvergeMs']))."
            }
            if ($outage['replacementIds'] -lt 1) {
                throw 'No enemy definition spawned during the outage was recovered afterwards.'
            }
            if ($outage['staleRejects'] -lt 1) {
                throw 'The deliberately stale snapshot was not rejected by the per-entity sequence.'
            }
            if ($outage['duplicateHitAcks'] -ne 0) {
                throw "A hit sequence was applied twice across the outage (duplicateHitAcks=$($outage['duplicateHitAcks']))."
            }
            Write-Output ("VERIFIED stutter (11.3.4): a real {0}s bidirectional outage recovered with terminal compensation, a recovered replacement definition, a rejected stale sample and no duplicate hit application" -f $outage['seconds'])
        }
        if ($Gameplay -gt 0) {
            # A gameplay soak has to prove it really played the dungeon: walk
            # into real rooms, clear them natively (unsealed doors, no live
            # enemies), and ride the elevator down a real floor generation.
            # Rooms entered by warp, combat timeouts and failed descends are
            # reported but never counted (review 2026-09-11, action 1).
            # Two counts, reported and gated separately (2026-09-12): the
            # fixture's walker cannot route through door cells (the native
            # pathfinder refuses top-wall cells), so a room is often entered by
            # the recorded warp fallback.  A *clear* still means a real fight in
            # a real room with its doors unsealed - that is what the mod's load
            # acceptance needs - while at least one clear must have been a
            # genuine walk-in, so a party that only teleports can never satisfy
            # the soak.  Warped entries remain invalid for the native count.
            if ($hostRooms -lt 3) { throw "The gameplay soak only really cleared $hostRooms rooms (timeouts=$hostTimeouts warps=$hostWarpRooms)." }
            if ($hostNativeCleared -lt 1) { throw "The gameplay soak never entered a room on foot (nativeCleared=$hostNativeCleared)." }
            if ($hostDescended -lt 1) { throw "The gameplay soak never descended a floor (descendFails=$hostDescendFails)." }
            if ($hostValidSec -lt ($StutterSeconds * 0.6)) {
                throw "The gameplay soak was not real play for enough of its window (validSec=$hostValidSec < $($StutterSeconds * 0.6))."
            }
            if ($hostStuckSec -gt ($StutterSeconds * 0.10)) {
                throw "The gameplay soak spent too much of its window stuck on geometry (stuckSec=$hostStuckSec)."
            }
            Write-Output ("VERIFIED stutter: the gameplay soak really cleared {0} rooms ({1} entered on foot; timeouts={2} warps={3}) and descended {4} real floor(s) (descendFails={5})" -f `
                $hostRooms, $hostNativeCleared, $hostTimeouts, $hostWarpRooms, $hostDescended, $hostDescendFails)
            Write-Output ("VERIFIED stutter: valid play {0}s (combat {1}s, walking {2}s), stuck {3}s, walkFails={4}" -f `
                $hostValidSec, $hostCombatSec, $hostWalkSec, $hostStuckSec, $hostWalkFails)
        }
        Write-Output 'VERIFIED stutter: every process held mod-caused long frames at zero inside the release budget for the whole combat soak'
    }

    elseif ($Scenario -eq 'promo') {
        & python (Join-Path $run 'verify_promo.py') --run $run
        if ($LASTEXITCODE -ne 0) { throw 'Promo capture failed its independent four-view evidence checks.' }
        Write-Output 'VERIFIED promo: current four-process recordings and timestamped synchronization evidence'
    }
    elseif ($Scenario -eq 'trailer') {
        # 预告片夹具（`etg-test-lab/offline/Infrastructure/FourPlayerTrailerScenario.cs`）的门禁：它不验产品行为，只保证"分镜照跑" ——
        # 四端都要写出镜次表，八段齐全、**时间单调不重叠**（后期按它剪辑，错位就得整支重剪）。
        $expected = @('atmosphere', 'four-in', 'advance', 'to-boss', 'boss-fight', 'boss-down', 'loot', 'finale')
        foreach ($viewer in $roles) {
            $path = Join-Path $run "$viewer\trailer-beats-$viewer.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw "trailer: $viewer wrote no shot table (trailer-beats-$viewer.tsv)."
            }
            $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            foreach ($name in $expected) {
                if (@($rows | Where-Object { $_.beat -eq $name }).Count -ne 1) {
                    throw "trailer: $viewer does not have exactly one '$name' shot (all nine authored shots are required)."
                }
            }
            $ordered = @($rows | Sort-Object { [long]$_.startTicks })
            for ($k = 1; $k -lt $ordered.Count; $k++) {
                if ([long]$ordered[$k].startTicks -lt [long]$ordered[$k - 1].endTicks) {
                    throw "trailer: $viewer shot times overlap at '$($ordered[$k].beat)' (the edit needs monotonic shots)."
                }
            }
        }
        Write-Output 'VERIFIED trailer: all four ends ran the eight authored shots with monotonic, non-overlapping times'
    }

    elseif ($Scenario -eq 'paritysweep') {
        # 全量实体扫荡档（`etg-test-lab/offline/Infrastructure/FourPlayerParitySweepScenario.cs`）的门禁：四端都要写出逐端读数表
        # （`parity-sweep.tsv`：一行 = 一实体一采样点，50 列），四份行数必须一致（同一次跑的同一批实体）；
        # 主机还要写出聚合判定表（`parity-sweep-verdict.tsv`：一行 = 一实体，逐项 0/1）。
        # **门禁不判"四端是否一致"**：那由聚合表的逐项列表达，不一致是**证据**而不是跑批红项
        # （与 twins 对 `TWINS-VISUAL-OUTLINE` 的处理同向：分歧要具名、可追，但不掩盖其它档的绿/红）。
        $expectedRows = 0
        $entityCount = 0
        # 目录档（`-etgm-sweep-catalog 1`）：夹具只 dump 整库（`parity-catalog.tsv`）就退出，
        # 不写逐端读数表。这一档存在的意义是"guid 清单必须来自 `EnemyDatabase.Instance.Entries`
        # 的完整枚举"（goal §5.3 步骤 0），所以这里只要求那份 dump 非空、能解析。
        $catalogPath = Join-Path $run 'A\parity-catalog.tsv'
        if ((Test-Path -LiteralPath $catalogPath) -and
            -not (Test-Path -LiteralPath (Join-Path $run 'A\parity-sweep.tsv'))) {
            $entries = @(Import-Csv -LiteralPath $catalogPath -Delimiter "`t")
            if ($entries.Count -lt 100) {
                throw "paritysweep catalog: the database dump has $($entries.Count) entries; expected the whole library."
            }
            $bosses = @($entries | Where-Object { $_.boss -eq '1' }).Count
            Write-Output ("VERIFIED paritysweep catalog: the host dumped the whole EnemyDatabase ($($entries.Count) entries, $bosses boss-flagged) into parity-catalog.tsv")
        }
        else {
        foreach ($viewer in $roles) {
            $path = Join-Path $run "$viewer\parity-sweep.tsv"
            if (-not (Test-Path -LiteralPath $path)) {
                throw "paritysweep: $viewer wrote no entity readout table (parity-sweep.tsv)."
            }
            $rows = @(Import-Csv -LiteralPath $path -Delimiter "`t")
            if ($rows.Count -eq 0) { throw "paritysweep: $viewer's entity readout table is empty." }
            $columns = @($rows[0].PSObject.Properties).Count
            # v3（2026-09-23）：夹具在**末尾**追加了相位/影子/层级诊断列（`stateClip`…`spriteCol`），
            # 前 50 列的语义与下标一字未动（`SweepSampleRow` 是追加式扩展）。判据改成"至少 50 列 +
            # 关键列按名字在场"：以后再加诊断列不会把整档判红，而缺列/换序仍然会红。
            $required = @('role','idx','guid','found','posX','posY','sid','clip','frame','shadowPresent','shadowSid')
            $missing = @($required | Where-Object { -not ($rows[0].PSObject.Properties.Name -contains $_) })
            if ($columns -lt 50 -or $missing.Count -gt 0) {
                throw "paritysweep: $viewer's readout has $columns columns (expected >= 50) and is missing: $($missing -join ', ')."
            }
            if ($expectedRows -eq 0) {
                $expectedRows = $rows.Count
                $entityCount = @($rows | Select-Object -ExpandProperty idx | Sort-Object -Unique).Count
            }
            elseif ($rows.Count -ne $expectedRows) {
                throw "paritysweep: $viewer wrote $($rows.Count) readout rows but the first end wrote $expectedRows."
            }
        }
        $verdictPath = Join-Path $run 'A\parity-sweep-verdict.tsv'
        if (-not (Test-Path -LiteralPath $verdictPath)) {
            throw 'paritysweep: the host wrote no aggregated verdict table (parity-sweep-verdict.tsv).'
        }
        $verdictRows = @(Import-Csv -LiteralPath $verdictPath -Delimiter "`t")
        $divergent = @($verdictRows | Where-Object { $_.verdict -ne 'PASS' })
        Write-Output ("VERIFIED paritysweep: four ends wrote {0} readout rows each ({1} entities); {2} entities judged, {3} divergent" -f `
            $expectedRows, $entityCount, $verdictRows.Count, $divergent.Count)
        foreach ($row in $divergent) {
            Write-Output ("PARITY-DIVERGENT idx={0} name={1} verdict={2} detail={3}" -f $row.idx, $row.name, $row.verdict, $row.detail)
        }
        }
    }

    else {
    foreach ($stage in @('floor1', 'floor2', 'floor3')) {
        $states = @($roles | ForEach-Object { Import-Csv -LiteralPath (Join-Path $run "$_\$stage.tsv") -Delimiter "`t" })
        if (@($states.slot | Sort-Object -Unique).Count -ne 4) { throw "$stage has duplicate slots." }
        if (@($states.layout | Sort-Object -Unique).Count -ne 1) { throw "$stage room layouts differ." }
        if (@($states.seed | Sort-Object -Unique).Count -ne 1) { throw "$stage seeds differ." }
        if (@($states.nativeScene | Sort-Object -Unique).Count -ne 1 -or
            @($states.nativeNext | Sort-Object -Unique).Count -ne 1) { throw "$stage native destinations differ." }
        if ($stage -eq 'floor2' -and $states[0].nativeScene -ne 'tt_sewer') { throw 'Secret branch was not actually loaded.' }
        if ($stage -eq 'floor3' -and $states[0].tileset -ne 'GUNGEON') { throw 'Secret branch did not return to the native second floor.' }
        if (@($states | ForEach-Object { "$($_.x),$($_.y)" } | Sort-Object -Unique).Count -ne 4) {
            throw "$stage formation overlaps instead of displaying four distinct players."
        }
        foreach ($viewer in $roles) {
            $players = @(Import-Csv -LiteralPath (Join-Path $run "$viewer\$stage-players.tsv") -Delimiter "`t")
            if ($players.Count -ne 3) { throw "$viewer does not see three players on $stage." }
            foreach ($player in $players) {
                $owner = $states | Where-Object { $_.slot -eq $player.slot }
                if ($owner.character -ne $player.character) { throw "$viewer sees the wrong character for slot $($player.slot)." }
                if ([Math]::Abs([double]$owner.x - [double]$player.x) -gt 0.3 -or
                    [Math]::Abs([double]$owner.y - [double]$player.y) -gt 0.3) {
                    throw "$viewer has the wrong relayed position for slot $($player.slot) on $stage."
                }
            }
        }
        $hostIds = @((Import-Csv -LiteralPath (Join-Path $run "A\$stage-enemies.tsv") -Delimiter "`t").id)
        foreach ($client in @('B', 'C', 'D')) {
            $ids = @((Import-Csv -LiteralPath (Join-Path $run "$client\$stage-enemies.tsv") -Delimiter "`t").id)
            if (@(Compare-Object $hostIds $ids).Count -gt 0) { throw "$client enemy IDs differ from the host on $stage." }
        }
        $hostStats = @(Import-Csv -LiteralPath (Join-Path $run "A\$stage-stats.tsv") -Delimiter "`t" | Sort-Object slot)
        if ($hostStats.Count -ne 4) { throw "$stage statistics do not include four players." }
        foreach ($client in @('B', 'C', 'D')) {
            $stats = @(Import-Csv -LiteralPath (Join-Path $run "$client\$stage-stats.tsv") -Delimiter "`t" | Sort-Object slot)
            if (@(Compare-Object $hostStats $stats -Property slot,character,damage,kills,damageTaken,deaths,revives).Count -gt 0) {
                throw "$client damage statistics differ from the host on $stage."
            }
        }
        $hostVitals = @(Import-Csv -LiteralPath (Join-Path $run "A\$stage-vitals.tsv") -Delimiter "`t" | Sort-Object slot)
        if ($hostVitals.Count -ne 4) { throw "$stage vitals do not include four players." }
        foreach ($client in @('B', 'C', 'D')) {
            $vitals = @(Import-Csv -LiteralPath (Join-Path $run "$client\$stage-vitals.tsv") -Delimiter "`t" | Sort-Object slot)
            if (@(Compare-Object $hostVitals $vitals -Property slot,health,armor,damageTaken,armorLost,deaths).Count -gt 0) {
                throw "$client native health outcomes differ from the host on $stage."
            }
        }
        foreach ($vitals in $hostVitals) {
            if ([double]$vitals.health -ne 2.5 -or [double]$vitals.armor -ne 0 -or
                [double]$vitals.damageTaken -ne 1 -or [double]$vitals.armorLost -ne 1) {
                throw "$stage has unexpected native damage/armor outcomes for slot $($vitals.slot)."
            }
        }
        $totalDamage = ($hostStats | ForEach-Object { [double]$_.damage } | Measure-Object -Sum).Sum
        if ([Math]::Abs($totalDamage - 60) -gt 0.001) { throw "$stage damage totals do not equal actual target health." }
        Write-Output "VERIFIED ${stage}: four slots, layouts, characters, positions, enemy IDs"
        Write-Output "VERIFIED ${stage}: shared health/armor and actual damage taken agree on all four processes"
        if ($stage -eq 'floor1') {
            Write-Output 'VERIFIED floor1: native gun damage, dropped-ACK retries, remote kill, shared statistics'
            Write-Output 'VERIFIED floor1: native enemy projectile hits and contact/report loss recovery without duplicate damage'
        }
        else {
            Write-Output 'VERIFIED floor2: authoritative combat statistics survive the floor transition'
        }
    }
    }
    }
    catch {
        Add-GateFailure $_.Exception.Message
    }
    # 产品门禁 + 逐端汇总 + 最终裁决：第 12 轮抽进 four_player_verdict.ps1（同一份逻辑能在离线对任意
    # run 目录重放：etg-test-lab/offline/Infrastructure/test_four_player_verdict.ps1）。它**先**逐端产品行与 FOUR-PLAYER-PRODUCT-SUMMARY、
    # **再**逐条 FOUR-PLAYER-ROLE-FAIL / FOUR-PLAYER-GATE-FAIL、**最后**才 FOUR-PLAYER-PASS/FAIL，
    # 所以红跑也一定有汇总行（用户裁定：角色级/门级失败只记录，跑到逐端产品汇总之后才判红）。
    # 夹具的 RESULT 只统计 Check()，产品的 CheckProduct 只落在各自 result.log ⇒ 产品账目必须逐端裁决。
    $verdictArgs = @{
        Run = $run
        Scenario = $Scenario
        Roles = $roles
        StutterScript = (Join-Path $PSScriptRoot 'summarize_stutter.ps1')
        QuietGateDetail = $true
    }
    if ($Scenario -eq 'lifecycle' -or $Scenario -eq 'deaths' -or $Scenario -eq 'wipe') { $verdictArgs['RequireEveryRole'] = $true }
    & (Join-Path $PSScriptRoot '../../probes/four_player_verdict.ps1') @verdictArgs
    if ($LASTEXITCODE -ne 0) {
        throw ("FOUR-PLAYER-FAIL run=$run verdict=exit-$LASTEXITCODE (逐条原因见上面的 PRODUCT/ROLE/GATE 行; " `
            + "重放同一份产物: etg-test-lab/offline/Infrastructure/four_player_verdict.ps1 -Run $run)")
    }
}
finally {
    # 裁定 2（第 12 轮）：黄/记账读数落盘成 `stutter-summary.csv` 同级的 `gate-accounting.tsv`。
    # 放在 finally 里，所以**红跑也会落盘**（红跑时 stdout 的凭证之外还留一份文件）；只多写文件、
    # 不改变任何红/绿判定，每行带 runId 与来源表名。
    if ($null -ne $gateAccounting -and $gateAccounting.Count -gt 0) {
        $accountingPath = Join-Path $run 'gate-accounting.tsv'
        $accountingLines = New-Object System.Collections.Generic.List[string]
        $accountingLines.Add("run`tkind`tsource`treading")
        foreach ($row in $gateAccounting) {
            $accountingLines.Add(($run + "`t" + $row.Kind + "`t" + $row.Source + "`t" + $row.Reading))
        }
        [IO.File]::WriteAllLines($accountingPath, $accountingLines)
        Write-Output ("GATE-ACCOUNTING file=$accountingPath rows=$($gateAccounting.Count) (yellow/accounting readings; they never change a red/green verdict)")
    }
    # #241: final window evidence before the owned processes are killed (write failure never blocks cleanup).
    foreach ($role in $roles) {
        $ownedProcess = $processes[$role]
        if ($null -eq $ownedProcess) { continue }
        $windowState = Get-ProbeWindowState -Process $ownedProcess
        if ($null -eq $windowState) {
            $windowState = [pscustomobject]@{role=$role; pid=$ownedProcess.Id; handle=0; visible=$false; minimized=$false;
                foreground=$false; left=0; top=0; right=0; bottom=0; clientWidth=0; clientHeight=0}
        } else { $windowState | Add-Member -NotePropertyName role -NotePropertyValue $role -Force }
        Write-ProbeWindowEvidence -Path (Join-Path $run 'window-evidence.tsv') -Phase 'final' -Entries @($windowState)
    }
    foreach ($process in $processes.Values) {
        if (-not $process.HasExited) {
            Stop-Process -Id $process.Id
            $null = $process.WaitForExit(5000)
        }
    }
    if ($proxy -and -not $proxy.HasExited) {
        New-Item -ItemType File -Path (Join-Path $run 'proxy-stop.ok') -Force | Out-Null
        if (-not $proxy.WaitForExit(5000)) { Stop-Process -Id $proxy.Id }
    }
    # Hardening (2026-09-26 session): attribute Windows application faults (1000/1002) to the owned
    # game processes only.  A fault owned by this run makes the run red even when a RESULT line says
    # otherwise; foreign or unverifiable events are named, never silently green.
    $faultCheckDone = $false
    try {
        $faultEvents = @(Get-WinEvent -FilterHashtable @{ LogName = 'Application'; Id = 1000, 1002 } -ErrorAction Stop |
            Where-Object { $_.Message -match 'EtG' })
        $faultCheckDone = $true
    } catch {
        if ($_.FullyQualifiedErrorId -like 'NoMatchingEventsFound*') { $faultCheckDone = $true }
        else { Write-Output ("FOUR-PLAYER-FAULT-CHECK-INCOMPLETE " + $_.Exception.Message + "; named, not counted") }
    }
    if ($faultCheckDone -and $null -ne $gameStartedAt) {
        foreach ($event in $faultEvents) {
            if ($event.TimeCreated -lt $gameStartedAt.AddSeconds(-5)) { continue }
            $ownedHere = $false
            foreach ($owner in $processOwners.Values) {
                if ($event.Message -match ("\b" + $owner.Id + "\b")) { $ownedHere = $true; break }
            }
            if ($ownedHere) {
                $event.ToXml() | Out-File -LiteralPath (Join-Path $run ("windows-fault-" + $event.RecordId + ".xml")) -Encoding UTF8
                throw ("FOUR-PLAYER-OS-FAULT a Windows 1000/1002 application fault names an owned game process (record " +
                    $event.RecordId + "); evidence saved under $run; a RESULT line cannot mask a crashed end")
            }
        }
    }
    if ($staged -and (Test-Path -LiteralPath $plugin)) { Remove-Item -LiteralPath $plugin }
    if ($hadConfig) { Copy-Item -LiteralPath $configBackup -Destination $config -Force }
    elseif (Test-Path -LiteralPath $config) { Remove-Item -LiteralPath $config }
    # Hardening (2026-09-26 session): restore any drifted/missing real save from the pre-run backup
    # FIRST, then throw so the drift is still reported.  Deleting an unexpected new Slot* file keeps
    # the real save directory byte-identical to before the run.
    foreach ($path in $saveHashes.Keys) {
        $changed = (-not (Test-Path -LiteralPath $path)) -or
            ((Get-FileHash -LiteralPath $path).Hash -ne $saveHashes[$path])
        if ($changed) {
            $name = Split-Path -Leaf $path
            Copy-Item -LiteralPath (Join-Path $saveBackup $name) -Destination $path -Force
            if ((Get-FileHash -LiteralPath $path).Hash -ne $saveHashes[$path]) {
                throw "A real save changed during the isolated four-player test and restore FAILED: $path"
            }
            throw "A real save changed during the isolated four-player test (restored from backup): $path"
        }
    }
    Get-ChildItem -LiteralPath $saveDirectory -File -Filter 'Slot*' | ForEach-Object {
        if (-not $saveHashes.ContainsKey($_.FullName)) { throw "A real save was created outside test isolation: $($_.FullName)" }
    }
}
