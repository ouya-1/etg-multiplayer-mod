# Gitea #12 · 首层席位生命周期交叉验证 runner（tracked，可独立执行）
#
# 合同：
#   * `-Out` 给出时目录归调用方（正式 driver）所有并负责清理；未给出时本 runner 自建**全新 GUID Temp 根**
#     并在 finally 自清，独立执行**不留下整个 Temp 目录**。
#   * 全部真实输入在生成前与结束后各一次 SHA256 比对；漂移 ⇒ exit 4（不豁免）。
#   * `csc` 与测试 exe 都是**有界子进程**：超时/管道未排空/终态未确认 ⇒ exit 7（infra，不是产品红）。
#   * 每个抽取出来的产品成员都用 **Roslyn 语法树**实证完整跨度（`node.ToString()` 逐字相等），
#     任何成员对不上 ⇒ exit 6（不再把「字符串 + 花括号计数」称作 Roslyn）。
#   * `result.json` 用 FileMode::CreateNew 写并**回读校验**；写/读失败 ⇒ exit 5。
#   * 清理前核对目标与全部祖先无重解析点；清理失败或仍有残留 ⇒ exit 3。
param(
    [string]$FloorSource = '',
    [string]$FrozenCommon = '',
    [string]$Out = '',
    [switch]$ExpectFailure,
    [ValidateSet('none', 'drop-identity-guard', 'shrink-by-connected-mask')][string]$Mutate = 'none',
    [switch]$SafetySelfTest,
    [switch]$InjectDescendantUnknown,
    [switch]$InjectDescendantMissing,
    [string]$ReceiptDir = '',
    [int]$CompileTimeoutSeconds = 300,
    [int]$TestTimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
foreach ($pair in @(@('CompileTimeoutSeconds', $CompileTimeoutSeconds), @('TestTimeoutSeconds', $TestTimeoutSeconds))) {
    if ($pair[1] -lt 1 -or $pair[1] -gt 600) { throw ("{0} 必须在 1..600（有界，不许无界等待）：{1}" -f $pair[0], $pair[1]) }
}
$project = Split-Path -Parent $PSScriptRoot
if (-not $FloorSource) { $FloorSource = Join-Path $project 'src' }
$FloorSource = (Resolve-Path -LiteralPath $FloorSource).Path
$common = Join-Path $project 'src'
$nativeInput = Join-Path $project 'decompiled/GameManager.cs'
if ($FrozenCommon) {
    $common = (Resolve-Path -LiteralPath $FrozenCommon).Path
    $nativeInput = Join-Path $common 'GameManager.cs'
}
$ownsRoot = [string]::IsNullOrWhiteSpace($Out)
$tempBase = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if ($ownsRoot) { $Out = Join-Path $tempBase ('etgm-issue12-seat-lifecycle-' + [guid]::NewGuid().ToString('N')) }
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path -LiteralPath $Out) { throw "Refusing to overwrite evidence: $Out" }

$script:exitCode = 0
$script:children = @()
$script:drift = @()
$script:fenceBefore = @{}
$script:cleanupNote = 'not-created'
$script:bytesBefore = 0
$script:bytesAfter = 0
$script:testPassed = $false
$script:compileExit = $null
$script:testExit = $null
$script:failures = @()
$script:testLog = @()
$script:passLines = 0
$script:mutation = [ordered]@{ id = $Mutate; applied = $false; from = ''; to = '' }
$script:spanVerified = @()
$script:memberCount = 0
$script:executableSha = ''
$script:mutationKilled = $false

function Fail([int]$Code, [string]$Message) { if ($script:exitCode -eq 0) { $script:exitCode = $Code }; throw $Message }
function Get-PathChainReparse([string]$Start) {
    $levels = 0; $bad = $null
    $cur = [IO.Path]::GetFullPath($Start)
    while ($true) {
        if (Test-Path -LiteralPath $cur) {
            $item = Get-Item -LiteralPath $cur -Force -ErrorAction Stop
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 -and $null -eq $bad) { $bad = $cur }
        }
        $parent = [IO.Path]::GetDirectoryName($cur)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $cur) { break }
        $levels++; $cur = $parent
    }
    return [pscustomobject]@{ Levels = $levels; Bad = $bad }
}
function Get-ReparseChildren([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return @() }
    return @(Get-ChildItem -LiteralPath $Path -Recurse -Force -ErrorAction Stop |
        Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
}
function Get-TreeBytes([string]$Path) {
    if (-not (Test-Path -LiteralPath $Path)) { return 0 }
    $sum = 0
    foreach ($f in @(Get-ChildItem -LiteralPath $Path -Recurse -Force -File -ErrorAction Stop)) { $sum += $f.Length }
    return $sum
}
# 唯一子进程助手：Start 成功即登记；有界等待 + 有界排空 + 终态确认；任何 child 未确认终态都不得当通过。
function Invoke-Bounded([string]$File, [string[]]$ArgList, [int]$TimeoutSec, [string]$Tag) {
    $psi = [System.Diagnostics.ProcessStartInfo]::new()
    $psi.FileName = $File
    foreach ($a in $ArgList) { $null = $psi.ArgumentList.Add($a) }
    $psi.UseShellExecute = $false
    $psi.RedirectStandardOutput = $true
    $psi.RedirectStandardError = $true
    $psi.CreateNoWindow = $true
    $psi.StandardOutputEncoding = [Text.Encoding]::UTF8
    $psi.StandardErrorEncoding = [Text.Encoding]::UTF8
    $proc = [System.Diagnostics.Process]::Start($psi)
    $rec = [pscustomobject]@{ tag = $Tag; pid = $proc.Id; terminated = $false; timedOut = $false; drained = $false; exitCode = $null; startedAt = (Get-Date).ToString('o') }
    $script:children += $rec
    $outTask = $proc.StandardOutput.ReadToEndAsync()
    $errTask = $proc.StandardError.ReadToEndAsync()
    $timedOut = $false
    if (-not $proc.WaitForExit($TimeoutSec * 1000)) {
        $timedOut = $true
        try { $proc.Kill($true) } catch { try { $proc.Kill() } catch { } }
        $null = $proc.WaitForExit(10000)
    }
    $rec.timedOut = $timedOut
    $rec.terminated = $proc.HasExited
    $outDone = $outTask.Wait(10000)
    $errDone = $errTask.Wait(10000)
    $stdout = ''; $stderr = ''
    if ($outDone) { $stdout = $outTask.GetAwaiter().GetResult() }
    if ($errDone) { $stderr = $errTask.GetAwaiter().GetResult() }
    $rec.drained = ($outDone -and $errDone)
    if ($rec.terminated) { $rec.exitCode = $proc.ExitCode }
    $proc.Dispose()
    return [pscustomobject]@{ pid = $rec.pid; exitCode = $rec.exitCode; stdout = $stdout; stderr = $stderr
                              timedOut = $timedOut; terminated = $rec.terminated; drained = $rec.drained }
}

# D13：独立运行也要含**实际 csc / 正在运行的 pwsh / Roslyn 程序集**与全部源的前后身份。
$pwshPath = (Get-Process -Id $PID).Path
if ([string]::IsNullOrWhiteSpace($pwshPath) -or -not (Test-Path -LiteralPath $pwshPath)) { Fail 6 "cannot resolve running pwsh identity: '$pwshPath'" }
$cscPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

# ---- 清理门（唯一实现，主路径与合成安全控共用；不是第三套框架）----
# 记录说 terminated=false / drained=false 就是**未知**：PID 查询为空**不能**把它当成已退出。
function Test-ChildrenAllConfirmed {
    foreach ($c in $script:children) {
        if ($c.terminated -ne $true -or $c.drained -ne $true) { return $false }
        if ($null -ne (Get-Process -Id $c.pid -ErrorAction SilentlyContinue)) { return $false }
    }
    return $true
}
function Invoke-OwnedRootCleanup([string]$Root, [switch]$IgnoreChildrenGate) {
    if (-not (Test-Path -LiteralPath $Root)) { $script:cleanupNote = 'none'; Write-Output 'CLEANUP none: 目标从未建立'; return }
    $script:bytesBefore = Get-TreeBytes $Root
    $chain = Get-PathChainReparse -Start $Root
    $links = @(Get-ReparseChildren -Path $Root)
    $kidsOk = $IgnoreChildrenGate.IsPresent -or (Test-ChildrenAllConfirmed)
    if ($null -ne $chain.Bad -or $links.Count -gt 0 -or -not $kidsOk) {
        $script:bytesAfter = Get-TreeBytes $Root
        $script:cleanupNote = 'BLOCKED'
        if ($script:exitCode -eq 0) { $script:exitCode = 3 }
        Write-Output ("CLEANUP-BLOCKED badChain={0} reparseChildren={1} childrenAllConfirmed={2} residual={3} bytes={4}" -f `
                $chain.Bad, $links.Count, $kidsOk, $Root, $script:bytesAfter)
        return
    }
    [System.IO.Directory]::Delete($Root, $true)
    $script:bytesAfter = Get-TreeBytes $Root
    $script:cleanupNote = $(if (Test-Path -LiteralPath $Root) { 'residual' } else { 'deleted' })
    if ($script:cleanupNote -ne 'deleted' -and $script:exitCode -eq 0) { $script:exitCode = 3 }
    Write-Output ("CLEANUP before={0} after={1} deleted={2} ancestorsChecked={3} reparseChildren=0 residual={4} childrenAllConfirmed={5} standaloneSelfClean={6}" -f `
            $script:bytesBefore, $script:bytesAfter, ($script:bytesBefore - $script:bytesAfter), $chain.Levels, $script:cleanupNote, $kidsOk, $true)
}

# 窄合成安全控：全新 GUID Temp 根 + 真实文件；child 记录合成，含「PID 已消失但记录仍是未知」的反例。
function Invoke-SafetySelfTest {
    $root = Join-Path $tempBase ('etgm-issue12-seat-safety-' + [guid]::NewGuid().ToString('N'))
    $pre = Get-PathChainReparse -Start $tempBase
    if ($null -ne $pre.Bad) { Write-Output ("SAFETY-CTL preflight-refuse badChain={0}" -f $pre.Bad); $script:exitCode = 9; return }
    $null = New-Item -ItemType Directory -Path $root
    [IO.File]::WriteAllText((Join-Path $root 'payload.txt'), 'safety-control', [Text.UTF8Encoding]::new($false))
    $dead = Start-Process -FilePath $env:ComSpec -ArgumentList '/c', 'exit', '0' -PassThru -WindowStyle Hidden
    $deadPid = $dead.Id
    for ($i = 0; $i -lt 40 -and $null -ne (Get-Process -Id $deadPid -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 50 }
    $pidAlive = $null -ne (Get-Process -Id $deadPid -ErrorAction SilentlyContinue)
    # 反例（主审的纯内存反例的实物版）：记录说未确认，PID 查询为空 ⇒ 必须**拒删**并 exit 3
    $script:children = @([pscustomobject]@{ tag = 'synthetic-unknown'; pid = $deadPid; terminated = $false; drained = $false; timedOut = $false; exitCode = $null })
    $script:exitCode = 0
    Invoke-OwnedRootCleanup -Root $root
    $refused = ($script:cleanupNote -eq 'BLOCKED') -and (Test-Path -LiteralPath $root) -and ($script:exitCode -eq 3)
    Write-Output ("SAFETY-CTL negative pidAlive={0} refusedDelete={1} exit={2} dirStillThere={3}" -f $pidAlive, ($script:cleanupNote -eq 'BLOCKED'), $script:exitCode, (Test-Path -LiteralPath $root))
    # 正控：同一根，记录改为已确认（PID 已消失）⇒ 必须可删
    $script:children = @([pscustomobject]@{ tag = 'synthetic-confirmed'; pid = $deadPid; terminated = $true; drained = $true; timedOut = $false; exitCode = 0 })
    $script:exitCode = 0
    Invoke-OwnedRootCleanup -Root $root
    $cleaned = ($script:cleanupNote -eq 'deleted') -and -not (Test-Path -LiteralPath $root)
    Write-Output ("SAFETY-CTL positive cleaned={0} note={1} exit={2}" -f $cleaned, $script:cleanupNote, $script:exitCode)
    if ($refused -and $cleaned) { Write-Output 'SAFETY-CTL OK：未知终态拒删 + 已确认可删，两条均实测' }
    else { $script:exitCode = 8; Write-Output 'SAFETY-CTL FAIL：拒删/可删两条合成控未按预期' }
}
if ($SafetySelfTest) { Invoke-SafetySelfTest; exit $script:exitCode }

# ---- 生成前预检：输出根的上游逐级查重解析点；任何一级是 junction/reparse 就**不生成**（exit 9）----
$preflightBase = if ($ownsRoot) { $tempBase } else { [IO.Path]::GetDirectoryName($Out) }
$preflight = Get-PathChainReparse -Start $preflightBase
if ($null -ne $preflight.Bad) {
    Write-Output ("PREFLIGHT-REFUSE base={0} badChain={1} levels={2}（未创建任何输出）" -f $preflightBase, $preflight.Bad, $preflight.Levels)
    exit 9
}
# D13：建根、输入存在性/身份、以及此后全部准备都必须在**受控 try/finally 内**——
# 独立模式下缺输入或哈希失败绝不允许漏下一个新根。

function Extract([string]$Text, [string]$Anchor) {
    $start = $Text.IndexOf($Anchor, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing actual-product anchor: $Anchor" }
    $body = $Text.IndexOf('{', $start)
    if ($body -lt 0) { throw "Missing body: $Anchor" }
    $depth = 1
    for ($i = $body + 1; $i -lt $Text.Length; $i++) {
        if ($Text[$i] -eq '{') { $depth++ }
        if ($Text[$i] -eq '}') { $depth--; if ($depth -eq 0) { return $Text.Substring($start, $i - $start + 1) } }
    }
    throw "Unclosed body: $Anchor"
}
function Get-MemberSpanIndex([string]$Text) {
    # Roslyn 语法树：成员声明节点 → 行跨度。用来**实证**逐字抽取确实是完整成员，而不是靠花括号计数自证。
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text)
    $root = $tree.GetRoot()
    $map = @{}
    foreach ($node in $root.DescendantNodes()) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax]) {
            $key = $node.ToString()
            if (-not $map.ContainsKey($key)) {
                $ls = $node.GetLocation().GetLineSpan()
                $map[$key] = [pscustomobject]@{ startLine = $ls.StartLinePosition.Line + 1; endLine = $ls.EndLinePosition.Line + 1 }
            }
        }
    }
    return $map
}

try {
    $null = New-Item -ItemType Directory -Path $Out
    $script:cleanupNote = 'created'
    $inputs = @(
        (Join-Path $FloorSource 'EtgMultiplayerFloors.cs'),
        (Join-Path $FloorSource 'EtgMultiplayerFoyerLobby.cs'),
        (Join-Path $FloorSource 'EtgMultiplayerSession.cs'),
        (Join-Path $FloorSource 'EtgMultiplayerIdentity.cs'),
        (Join-Path $FloorSource 'EtgMultiplayerBossRushFloors.cs'),
        (Join-Path $FloorSource 'BossRushRoutes.cs'),
        (Join-Path $common 'EtgMultiplayerCompatCustomFloor.cs'),
        (Join-Path $FloorSource 'EtgMultiplayerFloorTransitionTrace.cs'),
        (Join-Path $common 'EtgMultiplayerLayoutBarrier.cs'),
        (Join-Path $common 'EtgMultiplayerGenerationAuthority.cs'),
        (Join-Path $common 'EtgMultiplayerReconnect.cs'),
        (Join-Path $common 'EtgMultiplayerReadinessPolicy.cs'),
        (Join-Path $common 'EtgMultiplayerProtocol.cs'),
        (Join-Path $common 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $common 'EtgMultiplayerMod.cs'),
        $nativeInput,
        (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'),
        (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'),
        (Join-Path $PSScriptRoot 'FirstFloorSeatLifecycleTests.cs'),
        (Join-Path $PSScriptRoot 'FloorLoadFixtureHooks.cs'),
        $cscPath, $pwshPath, $PSCommandPath)
    foreach ($p in $inputs) { if (-not (Test-Path -LiteralPath $p)) { Fail 6 "missing real input: $p" } }
    foreach ($inputPath in $inputs) { $script:fenceBefore[$inputPath] = (Get-FileHash -LiteralPath $inputPath -Algorithm SHA256).Hash }

    $manifest = foreach ($inputPath in $inputs) {
        $target = Join-Path $Out (Split-Path -Leaf $inputPath)
        Copy-Item -LiteralPath $inputPath -Destination $target -Force
        [ordered]@{ source = $inputPath; snapshot = $target; sha256 = (Get-FileHash -LiteralPath $target).Hash }
    }
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM

    $roslynCore = Join-Path $Out 'Microsoft.CodeAnalysis.dll'
    $roslynCSharp = Join-Path $Out 'Microsoft.CodeAnalysis.CSharp.dll'
    try { Add-Type -Path $roslynCore; Add-Type -Path $roslynCSharp }
    catch { Fail 6 ("Roslyn 程序集加载失败（跨度实证是硬要求，不许跳过）：" + $_.Exception.Message) }

    $floors = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerFloors.cs'))
    $foyer = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerFoyerLobby.cs'))
    $session = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerSession.cs'))
    $identity = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerIdentity.cs'))
    $layout = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerLayoutBarrier.cs'))
    $gen = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerGenerationAuthority.cs'))
    $reconnect = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerReconnect.cs'))
    $native = [IO.File]::ReadAllText((Join-Path $Out 'GameManager.cs'))
    $protocol = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerProtocol.cs'))
    $revision = [regex]::Match($protocol, 'public const byte Revision = (\d+);').Groups[1].Value
    if (-not $revision) { throw 'Current protocol revision not found.' }
    $declarations = $floors.Substring($floors.IndexOf('private const byte MsgFloorDescriptor'),
        $floors.IndexOf('private void InstallFloorHooks') - $floors.IndexOf('private const byte MsgFloorDescriptor'))
    $memberParts = @()
    foreach ($anchor in @(
            'public static bool ClientDelayedFloorGuard(', 'public static bool LoadCustomLevelHook(',
            'public static void LoadCustomLevelPostfix(', 'private FloorDescriptor DescribeNativeDestination(',
            'private void BeginHostFloor(', 'private static byte[] BuildFloorDescriptor(',
            'private void AcceptFloorDescriptor(', 'private static bool FloorAlreadyStandsHere(',
            'private static bool NativeFloorReady(', 'private void HoldLobbyLoadInput(',
            'private void ReleaseLobbyLoadInput(', 'private void TickLobbyLoadBarrier(',
            'private byte LobbySeatReservationMask(', 'private bool LobbySeatReadyBindingMatches(',
            'private byte LobbyAckSeatsStillBound(',
            'private void AcceptLobbyGameplayBegin(', 'private static string NativeFloorReadyBreakdown(',
            'private static string InputOverrideBreakdown(', 'private void TickExplicitFloor(',
            'private void HandleFloorReady(', 'private void ResetFloorDescriptors(')) {
        $memberParts += Extract $floors $anchor
    }
    # #237 FLOOR-TIMING / 描述符前移：上面抽取的方法会调用这些产品成员，缺一整套就编不过
    # （floor 模式 runner 早已抽取同一组；seat 模式此前未同步，HEAD 上本就编译失败）。
    foreach ($anchor in @('private bool HostEarlyFloorDescriptorAllowed(', 'private void TryEarlyFloorDescriptor(',
            'private int SendEarlyFloorDescriptor(', 'private static long FloorTimingWallMs(',
            'private static string FloorTimingDeltaMs(', 'private void BeginHostFloorTiming(',
            'private void LogHostFloorTiming(', 'private void BeginClientFloorTiming(',
            'private void LogClientFloorTimingLoadEnd(', 'private void LogClientFloorTimingReadySent(',
            'private void LogHostPeerFloorTiming(')) {
        if ($floors.Contains($anchor)) { $memberParts += Extract $floors $anchor }
    }
    foreach ($anchor in @('private static bool NativeFloorDestinationMatches(',
            'private bool ExplicitFloorRecoveryReady(',
            'private void ReleaseNetworkRestartInput(', 'private void BeginClientFloorWait(',
            'private bool ClientFloorWaitMatches(', 'private bool ClientFloorWaitExpired(',
            'private bool ClientFloorWaitAllowsReady(', 'private void FailClientFloorWait(')) {
        if ($floors.Contains($anchor)) { $memberParts += Extract $floors $anchor }
    }
    foreach ($anchor in @('private uint LocalLayoutHash(', 'private void WriteLayoutHashToFloorReady(',
            'private void AcceptPeerLayoutHash(', 'private int JudgePeerLayout(',
            'private bool PeerLayoutAllowsBegin(', 'private void TickLayoutBarrier(',
            'private void ShowLayoutNotice(', 'private void ResetLayoutForHostFloor(')) {
        $memberParts += Extract $layout $anchor
    }
    $memberParts += Extract $reconnect 'private static bool NativePlayerInputReady('
    $floorFinalizer = $floors.Contains('public static Exception NativeFloorLoadFinalizer(')
    if ($floorFinalizer) { $memberParts += Extract $floors 'public static Exception NativeFloorLoadFinalizer(' }
    $deferredAdmission = $floors.Contains('private void TickRecoveryFloor(')
    if ($deferredAdmission) {
        foreach ($anchor in @('private void QueueRecoveryFloor(', 'private void TickRecoveryFloor(', 'private void ApplyRecoveryFloor(')) {
            $memberParts += Extract $floors $anchor
        }
    }
    if ($floors.Contains('private bool ClientFloorEstablished(')) { $memberParts += Extract $floors 'private bool ClientFloorEstablished(' }
    # #327/#111 之后被抽取方法调用的产品成员：换层窗口纯函数（位于声明块起点之前）与 Past 场景输入锁判定。
    $memberParts += Extract $floors 'internal static class FloorWindowState'
    foreach ($anchor in @('private bool IsPastSceneCutsceneScene(', 'private static bool PlayerHasOnlyInputOverride(')) {
        $memberParts += Extract $reconnect $anchor
    }
    foreach ($anchor in @('private static bool IsCompleteGenAuthorityPacket(', 'private void HandleGenAuthorityChunk(',
            'private static byte[] ComputeGenAuthSha256(', 'private bool ClientGenAuthorityReadyForFloor(',
            'private bool ClientGenAuthorityPendingForFloor(')) { $memberParts += Extract $gen $anchor }
    if ($gen.Contains('private static bool IsCompleteGenAuthorityPacketRange(')) {
        $memberParts += Extract $gen 'private static bool IsCompleteGenAuthorityPacketRange('
    }
    # #12-D11/D12：真实会话方法 —— 席位生命周期与回执绑定必须由产品代码决定，不由夹具改表。
    $sessionMembers = @('private void DropConnection(', 'private void HandlePeerLeaveRequest(',
        'private void ReleaseDepartedSeat(', 'private void DiscardConnectionWork(')
    foreach ($anchor in $sessionMembers) { $memberParts += Extract $session $anchor }
    $foyerMembers = @('private bool TryHoldLobbySeat(', 'private byte ConnectedLobbyMembers(')
    foreach ($anchor in $foyerMembers) { $memberParts += Extract $foyer $anchor }
    $identityMembers = @('private bool ParticipantSlotReserved(', 'private void ResetParticipantRun(')
    foreach ($anchor in $identityMembers) { $memberParts += Extract $identity $anchor }
    $nativeMethods = @('public void LoadCustomLevel(', 'public void LoadNextLevel(',
        'public GameLevelDefinition GetLevelDefinitionFromName(') | ForEach-Object { Extract $native $_ }

    # ---- Roslyn 跨度实证：每个抽取片段必须**逐字等于**语法树里某个完整成员声明 ----
    $spanIndex = @{}
    foreach ($pair in @(
            @((Join-Path $Out 'EtgMultiplayerFloors.cs'), $floors), @((Join-Path $Out 'EtgMultiplayerFoyerLobby.cs'), $foyer),
            @((Join-Path $Out 'EtgMultiplayerSession.cs'), $session), @((Join-Path $Out 'EtgMultiplayerIdentity.cs'), $identity),
            @((Join-Path $Out 'EtgMultiplayerLayoutBarrier.cs'), $layout), @((Join-Path $Out 'EtgMultiplayerGenerationAuthority.cs'), $gen),
            @((Join-Path $Out 'EtgMultiplayerReconnect.cs'), $reconnect), @((Join-Path $Out 'GameManager.cs'), $native))) {
        $spanIndex[$pair[0]] = Get-MemberSpanIndex -Text $pair[1]
    }
    $spanVerified = @(); $spanFailed = @()
    foreach ($member in $memberParts) {
        $hit = $null
        foreach ($path in $spanIndex.Keys) {
            if ($spanIndex[$path].ContainsKey($member)) { $hit = [pscustomobject]@{ file = $path; span = $spanIndex[$path][$member] }; break }
        }
        if ($null -eq $hit) { $spanFailed += $member.Substring(0, [Math]::Min(60, $member.Length)) }
        else { $spanVerified += [ordered]@{ file = (Split-Path -Leaf $hit.file); startLine = $hit.span.startLine; endLine = $hit.span.endLine } }
    }
    if ($spanFailed.Count -gt 0) {
        Fail 6 ("Roslyn 跨度实证失败：{0}/{1} 个抽取片段不是完整成员声明：{2}" -f $spanFailed.Count, $memberParts.Count, ($spanFailed -join ' | '))
    }
    Write-Output ("SPAN-PROOF members={0}/{1} verified-by=roslyn-syntax-tree declarationBlock=excluded(not-a-single-member)" -f $spanVerified.Count, $memberParts.Count)

    $parts = @($declarations) + $memberParts

    $generated = @'
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Text;
using Dungeonator;
using UnityEngine;
using HarmonyLib;
namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {
'@ + "`nprivate const byte ProtocolRevision = $revision;`n" + ($parts -join "`n") + "`n} }"
    # #12-D11/D12 编译期负控（不是造假 bug，是证明用例真的在检测语义）：
    # 只改抽取出来的产品片段，逐字替换成已知错误实现，期望用例由绿转红。
    $mutation = [ordered]@{ id = $Mutate; applied = $false; from = ''; to = '' }
    if ($Mutate -eq 'drop-identity-guard') {
        $from = 'if (!sessionStarted && old.participantId != Guid.Empty) participants.Remove(old.participantId);'
        $to = 'if (old.participantId != Guid.Empty) participants.Remove(old.participantId);'
        if (-not $generated.Contains($from)) { Fail 6 "Mutation anchor missing: $Mutate" }
        $generated = $generated.Replace($from, $to); $mutation.applied = $true
        $mutation.from = $from; $mutation.to = $to
    }
    elseif ($Mutate -eq 'shrink-by-connected-mask') {
        $from = 'foreach (Peer occupant in participants.Values)'
        $to = 'foreach (Peer occupant in peers.Values)'
        if (-not $generated.Contains($from)) { Fail 6 "Mutation anchor missing: $Mutate" }
        $generated = $generated.Replace($from, $to); $mutation.applied = $true
        $mutation.from = $from; $mutation.to = $to
    }
    [IO.File]::WriteAllText((Join-Path $Out 'SeatLifecycleProductPaths.cs'), $generated, [Text.UTF8Encoding]::new($false))
    $nativeGenerated = "using System; using System.Collections.Generic; using UnityEngine; using UnityEngine.SceneManagement;`npublic partial class GameManager {`n" + ($nativeMethods -join "`n") + "`n}"
    [IO.File]::WriteAllText((Join-Path $Out 'NativeRouteBoundary.cs'), $nativeGenerated, [Text.UTF8Encoding]::new($false))

    $exe = Join-Path $Out 'FirstFloorSeatLifecycleTests.exe'
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    $compileSources = @(
        (Join-Path $Out 'SeatLifecycleProductPaths.cs'), (Join-Path $Out 'NativeRouteBoundary.cs'),
        (Join-Path $Out 'EtgMultiplayerBossRushFloors.cs'), (Join-Path $Out 'BossRushRoutes.cs'),
        (Join-Path $Out 'EtgMultiplayerCompatCustomFloor.cs'),
        (Join-Path $Out 'EtgMultiplayerFloorTransitionTrace.cs'), (Join-Path $Out 'EtgMultiplayerLobbyRules.cs'),
        (Join-Path $Out 'EtgMultiplayerReadinessPolicy.cs'),
        (Join-Path $Out 'FirstFloorSeatLifecycleTests.cs'), (Join-Path $Out 'FloorLoadFixtureHooks.cs'))
    $compileArgs = @('/nologo', '/utf8output', '/langversion:5', "/out:$exe") + $compileSources
    $fixtureDefines = @('FLOOR_READINESS_FIXTURE_BOUNDARIES')
    if ($floorFinalizer) { $fixtureDefines += 'NATIVE_FLOOR_FINALIZER' }
    if ($deferredAdmission) { $fixtureDefines += 'DEFERRED_FIXTURE_FLOOR_ADMISSION' }
    $compileArgs += '/define:' + ($fixtureDefines -join ';')
    $compiler = [ordered]@{ path = $csc; sha256 = (Get-FileHash -LiteralPath $csc).Hash }
    $compiledInputs = @($compileSources | ForEach-Object {
            [ordered]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash }
        })
    $compile = Invoke-Bounded -File $csc -ArgList $compileArgs -TimeoutSec $CompileTimeoutSeconds -Tag 'csc'
    if ($compile.timedOut -or -not $compile.terminated -or -not $compile.drained) {
        Fail 7 ("编译子进程未确认终态/管道未排空 pid={0} timedOut={1} terminated={2} drained={3}" -f $compile.pid, $compile.timedOut, $compile.terminated, $compile.drained)
    }
    $compileExit = [int]$compile.exitCode
    $compileLog = @($compile.stdout -split "`r?`n") + @($compile.stderr -split "`r?`n") | Where-Object { $_ -ne '' }
    $compileLog | Set-Content -LiteralPath (Join-Path $Out 'compile.log') -Encoding utf8NoBOM
    if ($compileExit -ne 0) { Write-Output ($compileLog -join "`n"); Fail 6 ("Compilation failed ($compileExit)") }
    foreach ($inputIdentity in (@($compiler) + $compiledInputs)) {
        if ((Get-FileHash -LiteralPath $inputIdentity.path).Hash -cne $inputIdentity.sha256) {
            Fail 4 "Compiler input changed during compilation: $($inputIdentity.path)"
        }
    }

    $run = Invoke-Bounded -File $exe -ArgList @() -TimeoutSec $TestTimeoutSeconds -Tag 'seat-tests'
    if ($run.timedOut -or -not $run.terminated -or -not $run.drained) {
        Fail 7 ("测试子进程未确认终态/管道未排空 pid={0} timedOut={1} terminated={2} drained={3}" -f $run.pid, $run.timedOut, $run.terminated, $run.drained)
    }
    $testExit = [int]$run.exitCode
    $testLog = @($run.stdout -split "`r?`n") + @($run.stderr -split "`r?`n") | Where-Object { $_ -ne '' }
    $testLog | Set-Content -LiteralPath (Join-Path $Out 'test.log') -Encoding utf8NoBOM
    $failures = @($testLog | Where-Object { $_ -like 'FAIL *' })
    $passLines = @($testLog | Where-Object { $_ -like 'PASS *' }).Count
    if ($passLines -le 0) { Fail 6 '没有任何 PASS 行（结果日志缺失，不得当通过）' }
    $expectRed = $ExpectFailure.IsPresent -or $Mutate -ne 'none'
    $pass = if ($expectRed) { $testExit -ne 0 -and $failures.Count -gt 0 } else { $testExit -eq 0 -and $failures.Count -eq 0 }

    # D14 控制注入（只给本轮正负控用）：把某个真实 child 的记录改成**未知**——
    # 模拟「记录未确认、OS 也查不到」，用于证明父入口与独立入口都不会据此删根。
    if ($InjectDescendantUnknown -and @($script:children).Count -gt 0) {
        $script:children[0].terminated = $false
        $script:children[0].drained = $false
        Write-Output ("INJECT-DESCENDANT-UNKNOWN tag={0} pid={1}（记录改为未知；该进程实际已退出）" -f $script:children[0].tag, $script:children[0].pid)
    }

    $script:testPassed = $pass
    $script:compileExit = $compileExit
    $script:testExit = $testExit
    $script:failures = @($failures)
    $script:testLog = @($testLog)
    $script:passLines = $passLines
    $script:mutation = $mutation
    $script:spanVerified = @($spanVerified)
    $script:memberCount = $memberParts.Count
    $script:executableSha = (Get-FileHash -LiteralPath $exe).Hash
    $script:mutationKilled = ($Mutate -ne 'none') -and $pass -and ($compileExit -eq 0) -and (-not $run.timedOut)
    Write-Output ($testLog -join "`n")
    Write-Output ("SEAT-LIFECYCLE evidence={0} compileExit={1} testExit={2} expectedFailure={3} mutation={4} applied={5} spanProof={6}/{7} checks={8}" -f `
            $Out, $compileExit, $testExit, $ExpectFailure.IsPresent, $Mutate, $mutation.applied, $spanVerified.Count, $memberParts.Count, ($passLines + $failures.Count))
    if (-not $pass) { Fail 1 ("Seat lifecycle result did not match expectation: testExit=$testExit failures=$($failures.Count)") }
}
catch {
    if ($script:exitCode -eq 0) { $script:exitCode = 8 }
    Write-Output ("RUN-FAIL exit={0}: {1}" -f $script:exitCode, $_.Exception.Message)
}
finally {
    # ---- 结束 fence（独立受控；任何漂移都不许当通过）----
    try {
        foreach ($p in $script:fenceBefore.Keys) {
            $now = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
            if ($now -cne $script:fenceBefore[$p]) { $script:drift += $p }
        }
        if ($script:drift.Count -gt 0) {
            if ($script:exitCode -eq 0) { $script:exitCode = 4 }
            Write-Output ("FENCE inputs={0} DRIFT {1}" -f $script:fenceBefore.Count, ($script:drift -join ';'))
        }
        else { Write-Output ("FENCE inputs={0} OK 全部实际输入逐字节未变" -f $script:fenceBefore.Count) }
    }
    catch { if ($script:exitCode -eq 0) { $script:exitCode = 4 }; Write-Output ("FENCE-FAIL 身份重算抛错（不许当通过）：{0}" -f $_.Exception.Message) }

    # ---- 本轮启动的每个 child 都必须已终态且排空 ----
    foreach ($c in $script:children) {
        $live = Get-Process -Id $c.pid -ErrorAction SilentlyContinue
        if ($null -ne $live -or -not $c.terminated -or -not $c.drained) {
            if ($script:exitCode -eq 0) { $script:exitCode = 7 }
            Write-Output ("CHILD-UNCONFIRMED tag={0} pid={1} alive={2} terminated={3} drained={4}" -f $c.tag, $c.pid, ($null -ne $live), $c.terminated, $c.drained)
        }
    }

    # ---- 清理**先做**、结果**后写**：绝不让保留下来的 JSON 在清理被拒时仍称整轮成功 ----
    if ($ownsRoot) {
        try { Invoke-OwnedRootCleanup -Root $Out }
        catch {
            $script:cleanupNote = 'FAIL'
            if ($script:exitCode -eq 0) { $script:exitCode = 3 }
            Write-Output ("CLEANUP-FAIL（不许假装清干净）：{0} residual={1}" -f $_.Exception.Message, $Out)
        }
    }
    else {
        $script:cleanupNote = 'caller-owned'
        Write-Output ("CLEANUP caller-owned out={0}（由正式 driver 负责清理与记账）" -f $Out)
    }

    # ---- 轻量结果 / 最终回执：在结束 fence、child 终态门与清理**之后**构造 ----
    $resultWriteFail = $false
    $rootExists = Test-Path -LiteralPath $Out
    $includeChildren = -not $InjectDescendantMissing
    $payload = [ordered]@{
        kind = 'first-floor-seat-lifecycle'; expectFailure = $ExpectFailure.IsPresent
        testPassed = [bool]$script:testPassed
        passed = [bool]($script:exitCode -eq 0)
        wholeRunStatus = $(if ($script:exitCode -eq 0) { 'ok' } else { 'exit-' + $script:exitCode })
        cleanup = [ordered]@{ note = $script:cleanupNote; ownsRoot = $ownsRoot; bytesBefore = $script:bytesBefore; bytesAfter = $script:bytesAfter
                              residual = $(if ($rootExists) { $Out } else { 'none' }) }
        compileExit = $script:compileExit; testExit = $script:testExit
        mutation = $script:mutation; mutationExpectsRed = ($Mutate -ne 'none'); mutationKilled = [bool]$script:mutationKilled
        protocol = $(if ($null -ne $revision) { [int]$revision } else { 0 })
        nativeUnityExecution = $false; harmonyExecution = $false
        productMethods = 'actual extracted floor/barrier methods plus real Session seat-lifecycle methods'
        spanProof = [ordered]@{ verified = @($script:spanVerified).Count; total = $script:memberCount; by = 'roslyn-syntax-tree'; members = @($script:spanVerified) }
        sessionMembers = @($sessionMembers); foyerMembers = @($foyerMembers); identityMembers = @($identityMembers)
        fixtureBoundaries = 'native coroutine/assets/scene/player, transport handles and origin namespace, logging, remote-player visuals'
        childrenAllConfirmed = [bool](Test-ChildrenAllConfirmed)
        fence = [ordered]@{ inputs = $script:fenceBefore.Count; drift = @($script:drift); ok = ($script:drift.Count -eq 0) }
        executableSha256 = $script:executableSha; failures = @($script:failures); output = @($script:testLog)
    }
    if ($includeChildren) {
        $payload.children = @($script:children | ForEach-Object {
                [ordered]@{ tag = $_.tag; pid = $_.pid; startedAt = $_.startedAt; terminated = [bool]$_.terminated
                            drained = [bool]$_.drained; timedOut = [bool]$_.timedOut; exitCode = $_.exitCode }
            })
    }
    else { Write-Output 'INJECT-DESCENDANT-MISSING：结果故意不含 children 字段（父入口必须因此拒删）' }
    try {
        if ($rootExists) {
            $target = Join-Path $Out 'result.json'
            $json = $payload | ConvertTo-Json -Depth 8
            $bytes = [Text.Encoding]::UTF8.GetBytes($json)
            $fs = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
            $readBack = [IO.File]::ReadAllText($target) | ConvertFrom-Json
            if ($null -eq $readBack -or $readBack.passed -isnot [bool] -or $readBack.testPassed -isnot [bool]) { $resultWriteFail = $true }
            Write-Output ("RESULT {0} bytes={1} mode=CreateNew testPassed={2} passed={3} status={4} cleanup={5} children={6}" -f `
                    $target, $bytes.Length, $script:testPassed, $payload.passed, $payload.wholeRunStatus, $script:cleanupNote,
                $(if ($includeChildren) { @($script:children).Count } else { 'omitted' }))
        }
        else {
            # 独立模式自清后根已不在：写**最终回执**到稳定位置（CreateNew，不覆盖旧结果），供关联
            if (-not $ReceiptDir) { $ReceiptDir = Join-Path $project 'local\issue12' }
            if (-not (Test-Path -LiteralPath $ReceiptDir)) { $null = New-Item -ItemType Directory -Path $ReceiptDir }
            $payload.selfCleanedRoot = $Out
            $target = Join-Path $ReceiptDir ('seat-standalone-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
            $json = $payload | ConvertTo-Json -Depth 8
            $bytes = [Text.Encoding]::UTF8.GetBytes($json)
            $fs = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
            try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
            $readBack = [IO.File]::ReadAllText($target) | ConvertFrom-Json
            if ($null -eq $readBack -or $readBack.passed -isnot [bool]) { $resultWriteFail = $true }
            Write-Output ("RECEIPT {0} bytes={1} mode=CreateNew testPassed={2} passed={3} status={4} cleanup={5} selfCleanedRoot={6}" -f `
                    $target, $bytes.Length, $script:testPassed, $payload.passed, $payload.wholeRunStatus, $script:cleanupNote, $Out)
        }
    }
    catch { $resultWriteFail = $true; Write-Output ("RESULT-FAIL（不许当通过）：{0}" -f $_.Exception.Message) }
    if ($resultWriteFail -and $script:exitCode -eq 0) { $script:exitCode = 5 }
    Write-Output ("SEAT-LIFECYCLE-FINAL exit={0} testPassed={1} cleanup={2} fenceDrift={3} children={4} childrenAllConfirmed={5}" -f `
            $script:exitCode, $script:testPassed, $script:cleanupNote, $script:drift.Count, @($script:children).Count, (Test-ChildrenAllConfirmed))
}
exit $script:exitCode


