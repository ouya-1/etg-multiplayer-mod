param([string]$SourceDirectory = '', [string]$Label = 'candidate',
    # 极窄故障注入：只影响**内存返回值**或**本轮自己的 GUID 证据目录**，
    # 不碰任何真实源文件、不借任何既有目录、不锁任何 reader。
    [ValidateSet('none','fence-after','result-exists')][string]$Fault = 'none')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = (Join-Path $PSScriptRoot '../../..')
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
function Resolve-OwnedSource([string]$leaf) {
    $hits = @(Get-ChildItem -LiteralPath $SourceDirectory -Filter $leaf -File -Recurse)
    if ($hits.Count -ne 1) { throw "Expected exactly one product source $leaf under $SourceDirectory; found $($hits.Count)" }
    return $hits[0].FullName
}
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }

# ── 身份：**真实路径** + 长度 + SHA256。不记录环境变量、不记录命令行。 ──────────
function Get-Identity([string]$path) {
    $resolved = $path
    try { $resolved = [IO.Path]::GetFullPath($path) } catch { }
    if (!(Test-Path -LiteralPath $path)) { return [pscustomobject]@{path = $resolved; bytes = -1; sha256 = 'MISSING'} }
    $item = Get-Item -LiteralPath $path -Force
    return [pscustomobject]@{path = $item.FullName; bytes = $item.Length;
        sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash}
}

# ── 树检查：从某一路径一路走到**盘符根**，任一环是重解析点就拒绝 ────────────────
# 停在 Temp 根是不够的：Temp 之上任何一环被做成 junction，删除就会跟到别处去。
function Assert-NoReparseToDriveRoot([string]$path, [string]$label) {
    $cursor = [IO.Path]::GetFullPath($path)
    $driveRoot = [IO.Path]::GetPathRoot($cursor)
    if ([string]::IsNullOrEmpty($driveRoot)) { throw "Cannot resolve the drive root for $label" }
    while ($true) {
        $item = Get-Item -LiteralPath $cursor -Force -ErrorAction Stop
        if ($item -and (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0)) {
            throw "Refusing to proceed: reparse point on the $label chain at $cursor"
        }
        if ($cursor.TrimEnd('\') -eq $driveRoot.TrimEnd('\')) { break }
        $parent = Split-Path -Parent $cursor
        if (!$parent -or $parent -eq $cursor) { throw "Ancestor walk lost its footing at $cursor" }
        $cursor = $parent
    }
}

# ── 容量：只量本轮涉及的两个根，不扫历史产物 ──────────────────────────────
function Get-Usage([string]$path) {
    # 不存在 = 0 字节（真实为零），不是 -1；量不到 = UNKNOWN（抛出去让调用方如实标），
    # 两者绝不混用同一个哨兵值。
    if (!(Test-Path -LiteralPath $path)) { return 0 }
    # 吞错会把"量不到"伪装成"没占用"：这里 fail-closed，量不到就抛，绝不返回一个假的容量。
    $items = @(Get-ChildItem -LiteralPath $path -File -Recurse -Force -ErrorAction Stop)
    $sum = ($items | Measure-Object Length -Sum).Sum
    if ($null -eq $sum) { return 0 }
    return [int64]$sum
}

$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$localRoot = Join-Path $project 'local'
$work = $null
$run = Join-Path $localRoot ('issue13-companion-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$compileExit = $null
$testExit = $null
$output = @()
$cleanup = 'not-attempted'
$cleanupError = ''
$compilerPid = $null
$harnessPid = $null
$after = @()
$drifted = @()
$resultWritten = $false
$protocolIdentity = $null
$checks = -1
$failures = -1
$protocolRevision = $null
$localBefore = -1
$localAfter = -1
$tempBefore = -1

function Remove-Fixture([string]$path, [string]$root, [bool]$created, [string]$exactOwned) {
    # 内部核对：必须是**本轮 exactOwnedWork 本身**、且本轮确实建过它。缺任一条就不删。
    if (!$created) { throw "Refusing to clean: this round did not create $path" }
    $full = [IO.Path]::GetFullPath($path).TrimEnd('\')
    $owned = [IO.Path]::GetFullPath($exactOwned).TrimEnd('\')
    if (![string]::Equals($full, $owned, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Refusing to clean a path that is not this round's exact owned work: $full"
    }
    if ([string]::IsNullOrEmpty($path) -or !(Test-Path -LiteralPath $path)) { return 'absent' }
    $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
    # 只接受**本轮独占的 GUID 夹具**：TEMP 根的直接子目录，名字必须是本 runner 生成的形状。
    # 任意 TEMP 后代一律拒绝 —— "在 Temp 里"不构成删除许可。
    $expected = '^' + [regex]::Escape($rootFull + '\') + 'issue13-companion-[0-9a-f]{32}$'
    if (![regex]::IsMatch($full, $expected, [Text.RegularExpressions.RegexOptions]::IgnoreCase)) {
        throw "Refusing to clean anything but this round's GUID fixture: $full"
    }
    Assert-NoReparseToDriveRoot $full 'deletion target'
    # 子树重解析点扫描：吞错会把"扫不动"伪装成"没有"，这里 fail-closed。
    $inner = @(Get-ChildItem -LiteralPath $full -Recurse -Force -ErrorAction Stop |
        Where-Object { ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0 })
    if ($inner.Count -gt 0) { throw ('Refusing to clean a subtree containing reparse points: ' + $inner[0].FullName) }
    # `-ErrorAction SilentlyContinue` 会把"查不到"伪装成"没有进程"。这里必须 fail-closed：
    # 进程清单拿不到就 BLOCKED，绝不在可能仍被占用的目录上动手。
    $procs = @(Get-CimInstance Win32_Process -ErrorAction Stop)
    $holders = @()
    foreach ($proc in $procs) {
        $image = $proc.ExecutablePath
        $cmd = $proc.CommandLine
        if (($image -and $image.StartsWith($full + '\', [StringComparison]::OrdinalIgnoreCase)) -or
            ($cmd -and $cmd.IndexOf($full, [StringComparison]::OrdinalIgnoreCase) -ge 0)) {
            $holders += ($proc.ProcessId.ToString() + ':' + $proc.Name)
        }
    }
    if ($holders.Count -gt 0) { throw ('Refusing to clean a live fixture: ' + ($holders -join ', ')) }
    Remove-Item -LiteralPath $full -Recurse -Force
    return 'removed'
}

try {
    # 1) 生成之前先把边界与占用查清：任何一环不成立就根本不建目录。
    Assert-NoReparseToDriveRoot $tempRoot 'temp root'
    Assert-NoReparseToDriveRoot $localRoot 'evidence root'
    if (Test-Path -LiteralPath $run) { throw "Evidence path already exists: $run" }
    $work = Join-Path $tempRoot ('issue13-companion-' + [guid]::NewGuid().ToString('N'))
    if (Test-Path -LiteralPath $work) { throw "Fixture path already exists: $work" }
    # 本轮**独占**所有权：只有这两个精确路径是本轮拥有的。正则匹配到别的 GUID 兄弟目录
    # 不构成任何删除/写入许可 —— 所有权是精确路径，不是形状。
    $exactOwnedWork = [IO.Path]::GetFullPath($work).TrimEnd('\')
    $exactOwnedRun = [IO.Path]::GetFullPath($run).TrimEnd('\')
    $exclusiveCreated = $false
    # 子进程登记表：Start **之前**就把含 Process 对象的最小 record 塞进来，Start 后立刻填 pid，
    # 之后 metadata 与所有 Wait/drain 都在独立 try/finally 里更新这一条。函数局部变量不算登记。
    $childRecords = New-Object System.Collections.ArrayList
    $localBefore = Get-Usage $run
    $tempBefore = Get-Usage $work

    # 2) 协议号必须**从真实源读**，读不到就是 BLOCKED —— 不拿 fixture 手里那个常量充数。
    $protocolPath = Resolve-OwnedSource 'EtgMultiplayerProtocol.cs'
    if (!(Test-Path -LiteralPath $protocolPath)) { throw "Protocol source missing: $protocolPath" }
    $protocolMatch = [regex]::Match([IO.File]::ReadAllText($protocolPath), '(?m)^\s*public const byte Revision = (\d+);')
    if (!$protocolMatch.Success) { throw "Protocol revision not found in $protocolPath" }
    $protocolRevision = [int]$protocolMatch.Groups[1].Value
    # 协议源身份同轮保存：将来协议号变了，不得仍冒称"当前版本通过"。
    $protocolIdentity = Get-Identity $protocolPath
    # R13 动态锚点状态：正常由 gate 填充；gate 在填充前失败时这里也有确定初值供 finally 结果块使用。
    $r13AnchorMatches = @()
    $r13AnchorToken = ''
    $previousRevision = $null
    # 这个 gate 放在**正式执行之前**：先跑完再拒等于白跑一轮，还丢证据。
    # 独立锚点门：R13 夹具不再钉死当前协议号，而是携带唯一锚点，本轮复制进 work 后按真源注入。
    # 锚缺失/重复或无法派生上一代都是 BLOCKED（不硬编码任何协议号）。
    $r13RevisionPattern = '/\*REVISION\*/\d+'
    $r13FixtureDirectory = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../contracts/revision-inputs'))
    $r13FixturePath = Join-Path $r13FixtureDirectory 'R13ContractTests.cs'
    if (!(Test-Path -LiteralPath $r13FixturePath -PathType Leaf)) { throw "R13 fixture missing: $r13FixturePath" }
    $r13FixtureSourceText = [IO.File]::ReadAllText($r13FixturePath)
    $r13AnchorMatches = @([regex]::Matches($r13FixtureSourceText, $r13RevisionPattern))
    if ($r13AnchorMatches.Count -ne 1) {
        throw ('The R13 compatibility controls need exactly one revision anchor; observed ' + $r13AnchorMatches.Count)
    }
    $r13AnchorToken = $r13AnchorMatches[0].Value
    $previousRevision = $protocolRevision - 1
    if ($previousRevision -lt 1) { throw ('The protocol revision has no previous generation: ' + $protocolRevision) }

    $compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
    $extractor = Join-Path $project 'tools\extract_product_members.ps1'
    $roslyn = $PSHOME
    $sourceNames = @('EtgMultiplayerCompanions.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerPlayerPresentation.cs','EtgMultiplayerPacketSlice.cs')
    # R13 兼容补齐：这四份文件走**整文件编译**（不经成员抽取）。闭包已用内存
    # `CSharpCompilation::GetDiagnostics`（LanguageVersion.CSharp5 / OutputKind.Exe /
    # 仅 mscorlib+System+System.Core）验过 errors=0 —— 不需要任何 stub，也不许用假的。
    $r13ProductNames = @('EtgMultiplayerTransport.cs','EtgMultiplayerSteamLobby.cs')
    $r13FixtureNames = @('R13ContractTests.cs','R13ContractMain.cs')
    $r13Names = @($r13ProductNames | ForEach-Object { [IO.Path]::GetRelativePath($project,(Resolve-OwnedSource $_)).Replace('\','/') }) +
        @($r13FixtureNames | ForEach-Object { 'etg-test-lab/contracts/revision-inputs/' + $_ })
    $fixture = Join-Path $PSScriptRoot 'OwnedPresentationTests.cs'
    # 围栏覆盖**实际执行的一切**：本 runner、fixture、抽取器、csc、**正在运行的 pwsh 自身**、
    # Protocol 源、三个产品源、两个 Roslyn 解析器。缺一个都不算"绑定了实际输入与执行工具"。
    # 实际 csc 的引用输入也死死绑定：`-noconfig` 虽不读 csc.rsp，但 `mscorlib` 是**隐式**引用，
    # `System`/`System.Core` 是命令行 `-r` 引用 —— 三个都进围栏，不笼统声称 "all inputs"。
    $frameworkDir = Split-Path -Parent $compiler
    $fenceInputs = @($PSCommandPath, $fixture, $extractor, $compiler, $protocolPath,
        (Join-Path $PSHOME 'pwsh.exe'),
        (Join-Path $frameworkDir 'mscorlib.dll'), (Join-Path $frameworkDir 'System.dll'),
        (Join-Path $frameworkDir 'System.Core.dll')) +
        @($sourceNames | ForEach-Object { Resolve-OwnedSource $_ }) +
        @($r13ProductNames | ForEach-Object { Resolve-OwnedSource $_ }) +
        @($r13FixtureNames | ForEach-Object { Join-Path $r13FixtureDirectory $_ }) +
        @((Join-Path $roslyn 'Microsoft.CodeAnalysis.dll'), (Join-Path $roslyn 'Microsoft.CodeAnalysis.CSharp.dll'))
    $before = @($fenceInputs | ForEach-Object { Get-Identity $_ })
    $runnerSha = (Get-FileHash -LiteralPath $PSCommandPath -Algorithm SHA256).Hash

    # 独占创建：**不用 `-Force`**。路径已存在就失败，绝不复用、绝不接管别人的目录。
    # 两个都建成才算真正取得所有权；没拿到所有权，finally 一个字都不写、一个目录都不删。
    # 两个目录**各自**的 created 旗标：所有权是逐目录的，不是"建过就都算我的"。
    $workCreated = $false
    $runCreated = $false
    New-Item -ItemType Directory -Path $exactOwnedWork -ErrorAction Stop | Out-Null
    $workCreated = $true
    New-Item -ItemType Directory -Path $exactOwnedRun -ErrorAction Stop | Out-Null
    $runCreated = $true
    $exclusiveCreated = $true

    # 按**完整规范路径**建立身份映射：前后比较一律查表，绝不靠两个数组的顺序配对。
    $beforeMap = @{}
    foreach ($b in $before) { $beforeMap[[IO.Path]::GetFullPath($b.path).ToLowerInvariant()] = $b }
    # 逐副本证明：副本 hash 必须等于**最初的 before 源身份**，不是复制后重新采样的值。
    $copyProof = @()
    foreach ($name in $sourceNames) {
        $origin = Resolve-OwnedSource $name
        $copy = Join-Path $work $name
        $srcKey = [IO.Path]::GetFullPath($origin).ToLowerInvariant()
        if (-not $beforeMap.ContainsKey($srcKey)) { throw "No before identity for fenced source: $name" }
        $b0 = $beforeMap[$srcKey]
        Copy-Item -LiteralPath $origin -Destination $copy
        $c = Get-Identity $copy
        if ($b0.sha256 -ne $c.sha256 -or $b0.bytes -ne $c.bytes) {
            throw "Fixture copy does not match its fenced before identity: $name"
        }
        $copyProof += ($name + '|' + $c.bytes + '|' + $c.sha256 + '|fromBefore=' + $b0.sha256)
    }
    Copy-Item -LiteralPath $protocolPath -Destination $work
    Copy-Item -LiteralPath $PSCommandPath -Destination $work
    $fixtureText = [IO.File]::ReadAllText($fixture)
    # 把 fixture 里钉死的协议号**改写成真实值**，改不动就是 BLOCKED：不能手填一个数就声称验证了当前版本。
    $pinPattern = 'private const byte ProtocolRevision = \d+;'
    if (![regex]::IsMatch($fixtureText, $pinPattern)) { throw "Protocol pin not found in $fixture" }
    $fixtureText = [regex]::Replace($fixtureText, $pinPattern, "private const byte ProtocolRevision = $protocolRevision;")
    [IO.File]::WriteAllText((Join-Path $work 'OwnedPresentationTests.cs'), $fixtureText)
    # 编译副本也必须拿到 **before** 身份：只有 after 就形不成前后围栏，等于没绑。
    foreach ($name in @('EtgMultiplayerCompanions.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerPacketSlice.cs',
            'EtgMultiplayerPlayerPresentation.cs','EtgMultiplayerProtocol.cs','OwnedPresentationTests.cs')) {
        $candidate = Join-Path $work $name
        if (Test-Path -LiteralPath $candidate) {
            $id = Get-Identity $candidate
            $before += $id
            $beforeMap[[IO.Path]::GetFullPath($id.path).ToLowerInvariant()] = $id
        }
    }
    $before += Get-Identity (Join-Path $work 'OwnedPresentationTests.cs')

    $members = @{
        'EtgMultiplayerPlayerPresentation.cs' = @('ReleasePresentation')
        'EtgMultiplayerCompanions.cs' = @(
            'LocalCompanion','CompanionProxy','MsgCompanionState','MsgCompanionEnds',
            'CompanionKindActor','CompanionKindOrbital','?CompanionKindOrbitalUpgrade','CompanionKindHover',
            'CompanionIdentityCapacity','CompanionPhaseBlend','CompanionOrbitQuantum',
            'CompanionDefinitionResendSeconds',
            'HandleCompanionState','HandleCompanionEnds','RelayCompanionPacket','ApplyCompanionRecord',
            'TryResolveCompanionPrefab','ReadAscii','CompanionFrameDrift',
            'AdvanceCompanionFrame','DriveCompanionOrbital',
            'BuildCompanionProxy','TickCompanionProxies',
            'CompanionIdentityGraceSeconds','CompanionProxyGraceSeconds',
            'MarkLocalCompanion','PrepareCompanionDefinition',
            'RefreshLocalCompanions',
            'SendCompanionState','SendCompanionEnds',
            'TryResolveSourceLessOrbitalOwner','TryResolveProcessorOwner','CompanionProcessorPrefab',
            'companionOrbitalProcessorField','companionSourceLessOwned','companionVariantRejected',
            'companionVariantLogged','LogCompanionVariantRejected','companionHoverProxyAwaitingAnchor',
            '?TryParseCompanionVariant','?CompanionItemPrefab','?TryCompanionOrbitalVariantBytes',
            '?CompanionDecideVariant','?CompanionLegacyTemplatePrefab','?CompanionProcessorSlotsMatch',
            '?companionExtendedVariantWireEnabled','?CompanionVariantWireRevision','?ProtocolRevision',
            '?CompanionVariantItem','?CompanionVariantProcessorPrefix',
            '?CompanionCursor','?companionCursors','?TryAcceptCompanionPacket','?IsCompanionOrbital',
            '?AllocateCompanionKey','?CompanionOrbitalKind','?companionOrbitalInstanceField',
            '?companionOrbitalUpgradeField','?CompanionCursorCurrent'
        )
    }
    # 抽取器的有界调用放在**有界助手定义之后**（见下方 `Invoke-BoundedChild` 之后），
    # 否则函数还没定义就被调用 —— PowerShell 按执行顺序解析函数名，不是提升。
    # 子 pwsh **死绑宿主已核验的可执行文件**，禁止 PATH 回退：不用 Get-Command、不查 PATH、
    # 不接受任何环境变量覆盖。宿主自身必须是 7+，解析结果必须是绝对路径且真实存在。
    if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required for the child process' }
    $pwshPath = Join-Path $PSHOME 'pwsh.exe'
    if ([string]::IsNullOrEmpty($PSHOME) -or !(Test-Path -LiteralPath $pwshPath -PathType Leaf)) {
        throw "Host pwsh executable not found at the verified PSHOME: $pwshPath"
    }
    if (![IO.Path]::IsPathRooted($pwshPath)) { throw "Host pwsh path is not absolute: $pwshPath" }
    $pwshPath = [IO.Path]::GetFullPath($pwshPath)
    # 与围栏里登记的同一路径逐字符相符，否则两处描述的不是同一个可执行文件。
    $fencedPwsh = @($fenceInputs | Where-Object { [IO.Path]::GetFileName($_) -eq 'pwsh.exe' })
    if ($fencedPwsh.Count -ne 1 -or
        [IO.Path]::GetFullPath($fencedPwsh[0]).ToLowerInvariant() -ne $pwshPath.ToLowerInvariant()) {
        throw "Child pwsh binding does not match the fenced host executable: $pwshPath"
    }
    $pwshIdentity = Get-Identity $pwshPath
    $memberEntries = ($members.Keys | Sort-Object | ForEach-Object {
        $file = $_
        $names = ($members[$file] | ForEach-Object { "'" + $_ + "'" }) -join ','
        "'" + $file + "' = @(" + $names + ")"
    }) -join '; '
    $memberLiteral = '@{' + $memberEntries + '}'
    $extractOut = Join-Path $work 'Product.cs'
    $extractorIdentity = Get-Identity $extractor
    $memberSpans = @()
    $extractOutBytes = 'UNKNOWN'
    $extractInfo = $null
    # R13 兼容补齐的两个额外 child：初始化在这里，收尾裁决要看它们是否真的启动过。
    $r13CompileInfo = $null
    $r13RunInfo = $null
    $r13CompileExit = $null
    $r13Exit = $null
    # 这三个要在 finally 写 result.json **之前**就有值，所以在本轮 try 内算完，收尾只做裁决。
    $r13Pass = 0
    $r13FailLines = 0
    $r13Reported = -1
    # 清理前快照的容器：最终裁决只读这些，绝不再碰已删除的 work。
    $r13Legal132 = 0
    $r13Reject131 = 0
    $r13LogBytes = -1
    $r13LogSha = 'MISSING'
    $r13SourceHasControls = $false
    $r13Copies = @()

    $exe = Join-Path $work 'OwnedPresentationTests.exe'
    # `EtgMultiplayerProtocol.cs` 只进身份围栏、**不进编译集**：它依赖 ReliableTransactionReceiver 等
    # 一整片产品文件。真正的绑定是上面那次 pin 改写 —— fixture 拿到的就是刚从真实源读出来的值。
    $sources = @('Product.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerPacketSlice.cs','OwnedPresentationTests.cs' |
        ForEach-Object { Join-Path $work $_ }) + (Resolve-OwnedSource 'EtgMultiplayerProjectileWire.cs')
    $framework = Split-Path -Parent $compiler
    $cscArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$exe",
        "-r:$framework\System.dll","-r:$framework\System.Core.dll") + $sources
    # 有界子进程：保留 **Process 对象本身**，Start 一成功立刻登记 PID 与真实 StartTime，
    # 再开两路 ReadToEndAsync，最后走有界 WaitForExit。超时用**保留的 Process 对象** Kill，
    # 绝不拿裸 PID 盲 Stop。终态未证实、或任一路流未到 EOF ⇒ BLOCKED，绝不清理。
    function Test-ProcessGone([System.Diagnostics.Process]$p) {
        # 只有"确实没有这个进程了"才代表消失；其余查询失败一律抛出（BLOCKED），不当 gone。
        try { return $p.HasExited }
        catch {
            $ex = $_.Exception
            if ($ex -is [System.ComponentModel.Win32Exception] -and $ex.NativeErrorCode -eq 87) { return $true }
            if ("$ex" -match 'NoProcessFoundForGivenId') { return $true }
            throw "Process state query failed (not a proven exit): $ex"
        }
    }
    function Invoke-BoundedChild {
        param([string]$FilePath, [string[]]$Arguments, [string]$OutFile, [string]$ErrFile, [int]$TimeoutMs)
        $psi = New-Object System.Diagnostics.ProcessStartInfo
        $psi.FileName = $FilePath
        # 用 `ProcessStartInfo.ArgumentList` 逐个 Add，不再手拼字符串、不用反斜线转引号：
        # 含空格/引号的 extractCmd 与路径不会被不一致地解析。
        foreach ($arg in $Arguments) { $null = $psi.ArgumentList.Add([string]$arg) }
        $psi.UseShellExecute = $false
        $psi.CreateNoWindow = $true
        $psi.RedirectStandardOutput = $true
        $psi.RedirectStandardError = $true
        $p = New-Object System.Diagnostics.Process
        $p.StartInfo = $psi
        # Start **之前**先登记最小 record：之后任何一步抛错，外层都已经有一条可裁决的子记录。
        $rec = [pscustomobject]@{
            name = [IO.Path]::GetFileName($FilePath); process = $p; pid = $null; startTime = 'UNKNOWN'
            imagePath = $FilePath; imageSha = 'UNKNOWN'; timedOut = $null; terminal = 'UNPROVEN'
            exitCode = $null; outEof = $false; errEof = $false; killError = ''; queryError = ''
            outFault = ''; errFault = ''; blocked = $true; stage = 'created'
        }
        $null = $childRecords.Add($rec)
        try {
            $null = $p.Start()
            $rec.pid = $p.Id
            $rec.stage = 'started'
            try { $rec.startTime = $p.StartTime } catch { $rec.startTime = 'UNKNOWN' }
            try { $rec.imageSha = (Get-FileHash -LiteralPath $FilePath -Algorithm SHA256).Hash } catch { $rec.imageSha = 'UNKNOWN' }
            $outTask = $p.StandardOutput.ReadToEndAsync()
            $errTask = $p.StandardError.ReadToEndAsync()
            $rec.stage = 'draining'
            $exited = $p.WaitForExit($TimeoutMs)
            $rec.timedOut = -not $exited
            if (-not $exited) { try { $p.Kill() } catch { $rec.killError = "$_" } }
            $eofMs = 15000
            $null = $outTask.Wait($eofMs)
            $null = $errTask.Wait($eofMs)
            # 只有 IsCompleted 且没 Faulted/Canceled 才准取 Result；否则**立刻**返回 BLOCKED，
            # 绝不碰 .Result（未完成时 .Result 会无界等待，等于把有界等待作废）。
            $rec.outEof = $outTask.IsCompleted
            $rec.errEof = $errTask.IsCompleted
            if ($outTask.IsFaulted -or $outTask.IsCanceled) { $rec.outFault = "$($outTask.Exception)" }
            if ($errTask.IsFaulted -or $errTask.IsCanceled) { $rec.errFault = "$($errTask.Exception)" }
            if ($rec.outEof -and !$rec.outFault) { try { [IO.File]::WriteAllText($OutFile, [string]$outTask.Result) } catch { } }
            if ($rec.errEof -and !$rec.errFault) { try { [IO.File]::WriteAllText($ErrFile, [string]$errTask.Result) } catch { } }
            $rec.stage = 'drained'
            # 终态只认 `HasExited` 这个对象事实；异常字符串 / Win32 87 一律不作为 gone 的推断依据。
            try { $rec.terminal = $(if ($p.HasExited) { 'EXITED' } else { 'ALIVE' }) }
            catch { $rec.terminal = 'UNPROVEN'; $rec.queryError = "$_" }
            if ($exited) { try { $rec.exitCode = $p.ExitCode } catch { $rec.exitCode = 'UNKNOWN' } }
        } catch {
            $rec.stage = 'failed'; $rec.queryError = "$_"
        } finally {
            # 阻断条件：终态未证实 / 任一路未到 EOF / 任一路 Faulted / startTime 未取到 / 查询出错。
            $rec.blocked = ($rec.terminal -ne 'EXITED' -or !$rec.outEof -or !$rec.errEof -or
                $rec.outFault -ne '' -or $rec.errFault -ne '' -or
                $rec.startTime -eq 'UNKNOWN' -or $rec.queryError -ne '' -or $rec.imageSha -eq 'UNKNOWN')
        }
        return $rec
    }
    # ── 抽取器：**有界助手定义之后**的第一次真实调用 ──────────────────────────
    # 冻结副本说明：抽取器用 `$PSScriptRoot/../../../tests/sync_audit/bin/Debug/net8.0` 找 Roslyn，
    # 把副本挪到 `$work` 会让它解析不到解析器 —— 所以执行**原路径**，但把它当围栏输入绑定身份，
    # 并断言"实际执行的那个文件"与围栏里的源身份逐字节相符。
    $extractCmd = '& ' + "'" + $extractor + "'" + ' -Source ' + "'" + $work + "'" +
        ' -Out ' + "'" + $extractOut + "'" + ' -Members ' + $memberLiteral + " -Usings @('System.Collections')"
    $extractInfo = Invoke-BoundedChild -FilePath $pwshPath `
        -Arguments @('-NoProfile','-Command',$extractCmd) `
        -OutFile (Join-Path $work 'extract.log') -ErrFile (Join-Path $work 'extract.err.log') -TimeoutMs 300000
    # child blocked ⇒ 在**读它的输出/身份**之前就先拒绝，不许先读不完整文件。
    if ($extractInfo.blocked) {
        throw 'Extractor did not reach a proven terminal/EOF; refusing to read its output or identity'
    }
    # 子 pwsh 的**实际镜像**必须是绑定的那一份；被 PATH 解析到别处（例如 WindowsApps 里的
    # 商店版 pwsh）就当场拒绝，不许带着一个未经核验的解释器继续往下跑。
    if ([IO.Path]::GetFullPath($extractInfo.imagePath).ToLowerInvariant() -ne $pwshPath.ToLowerInvariant()) {
        throw ("Extractor ran under an unbound interpreter: " + $extractInfo.imagePath +
            ' (bound: ' + $pwshPath + ')')
    }
    if ($extractInfo.imageSha -ne $pwshIdentity.sha256) {
        throw ("Extractor interpreter image drifted: " + $extractInfo.imageSha + ' (bound: ' + $pwshIdentity.sha256 + ')')
    }
    $extractorAfterIdentity = Get-Identity $extractor
    if ($extractorAfterIdentity.sha256 -ne $extractorIdentity.sha256) {
        throw 'Executed extractor identity drifted from the fenced source identity'
    }
    # 抽取器自己写出的 `.identity.json` 才是**逐成员跨度**的真源：每个成员的源文件 /
    # FullSpan 起止 / 精确内容校验都在里面。`(Get-Item $extractOut).Length` 只是产物文件
    # 字节数，**绝不是**逐成员跨度，不许混叫。
    $identityPath = "$extractOut.identity.json"
    if (Test-Path -LiteralPath $extractOut) { $extractOutBytes = (Get-Item -LiteralPath $extractOut -Force).Length }
    if (Test-Path -LiteralPath $identityPath) {
        $identityJson = [IO.File]::ReadAllText($identityPath) | ConvertFrom-Json
        $generatedText = if (Test-Path -LiteralPath $extractOut) { [IO.File]::ReadAllText($extractOut) } else { '' }
        $alignErrors = @()
        foreach ($m in $identityJson.members) {
            # 逐成员对齐：用声明的 start/length 去**真实源文件**切出那一段，重算 hash，
            # 再确认这段**真的出现在生成的 Product.cs 里**。缺任一条就是歪了，不许静默跳过。
            $srcText = [IO.File]::ReadAllText($m.source)
            $start = [int]$m.start; $len = [int]$m.length
            # 生产者 schema（`tools/extract_product_members.ps1:35-37`）：`members[].sha256` 是
            # **整个 source 文件**的 SHA，`start/length` 才是该成员的 FullSpan。
            # 拿成员切片去跟文件 SHA 比，正常跨度必被判错 —— 这里按 schema 对齐。
            $sha = [Security.Cryptography.SHA256]::Create()
            $fileSha = [BitConverter]::ToString($sha.ComputeHash([IO.File]::ReadAllBytes($m.source))).Replace('-', '')
            if ($m.sha256 -and $fileSha -ne $m.sha256) {
                $alignErrors += ($m.member + ': declared sha is not the whole-source sha')
            }
            if ($start -lt 0 -or $len -le 0 -or ($start + $len) -gt $srcText.Length) {
                $alignErrors += ($m.member + ': span out of range on ' + [IO.Path]::GetFileName($m.source))
                continue
            }
            # 切片 hash 单独算，只用于记录与"生成字节里确有这一段"的核对，不跟文件 SHA 混。
            $slice = $srcText.Substring($start, $len)
            $sliceSha = [BitConverter]::ToString(
                [Security.Cryptography.SHA256]::Create().ComputeHash(
                    [Text.Encoding]::UTF8.GetBytes($slice))).Replace('-', '')
            if ($generatedText -eq '' -or $generatedText.IndexOf($slice, [StringComparison]::Ordinal) -lt 0) {
                $alignErrors += ($m.member + ': sliced span is absent from the generated Product.cs')
            }
            $memberSpans += ($m.member + '@' + [IO.Path]::GetFileName($m.source) +
                ':' + $m.start + '+' + $m.length + '#' + $sliceSha + '|fileSha=' + $fileSha)
        }
        if ($alignErrors.Count -gt 0) {
            throw ('Member span alignment failed: ' + ($alignErrors -join ' | '))
        }
    } else {
        throw "Extractor identity file missing: $identityPath"
    }
    if ($extractInfo.blocked) {
        $output += ('HARNESS-CHILD extractor pid=' + $extractInfo.pid + ' start=' + $extractInfo.startTime +
            ' terminal=' + $extractInfo.terminal + ' outEof=' + $extractInfo.outEof +
            ' errEof=' + $extractInfo.errEof + ' queryError=' + $extractInfo.queryError)
        throw 'Extractor did not reach a proven terminal state with both streams at EOF'
    }
    # 第一刀：**真实生成、且要编译的 Product.cs** 在成员切片校验完成后、csc 之前登记完整字节
    # SHA（before），并保留抽取器输出 SHA 作对照；之后按**同路径** after 核对。
    $productPath = Join-Path $work 'Product.cs'
    if (!(Test-Path -LiteralPath $productPath)) { throw "Generated Product.cs missing before compile: $productPath" }
    $productBefore = Get-Identity $productPath
    $before += $productBefore
    $beforeMap[[IO.Path]::GetFullPath($productBefore.path).ToLowerInvariant()] = $productBefore
    $productBeforeSha = $productBefore.sha256
    $extractOutSha = (Get-FileHash -LiteralPath $extractOut -Algorithm SHA256).Hash

    $compileInfo = Invoke-BoundedChild -FilePath $compiler -Arguments $cscArgs `
        -OutFile (Join-Path $work 'compile.log') -ErrFile (Join-Path $work 'compile.err.log') -TimeoutMs 600000
    $compilerPid = $compileInfo.pid
    $compileExit = $compileInfo.exitCode
    # 第二刀：blocked 时**在读取编译日志、启动 fixture 之前**就拒绝，不许启动下一个 child。
    if ($compileInfo.blocked) {
        $output += ('HARNESS-CHILD compile pid=' + $compileInfo.pid + ' start=' + $compileInfo.startTime +
            ' terminal=' + $compileInfo.terminal + ' outEof=' + $compileInfo.outEof +
            ' errEof=' + $compileInfo.errEof + ' queryError=' + $compileInfo.queryError)
        throw 'Compiler did not reach a proven terminal/EOF; refusing to read its logs or start the fixture'
    }
    if ($compileInfo.timedOut -or $compileInfo.terminal -ne 'EXITED') {
        $output += ('HARNESS-CHILD compile pid=' + $compileInfo.pid + ' start=' + $compileInfo.startTime +
            ' timedOut=' + $compileInfo.timedOut + ' terminal=' + $compileInfo.terminal)
    }
    $output += @(Get-Content -LiteralPath (Join-Path $work 'compile.log') -ErrorAction SilentlyContinue)
    $output += @(Get-Content -LiteralPath (Join-Path $work 'compile.err.log') -ErrorAction SilentlyContinue)
    if ($compileExit -eq 0) {
        $runInfo = Invoke-BoundedChild -FilePath $exe -Arguments @() `
            -OutFile (Join-Path $work 'run.log') -ErrFile (Join-Path $work 'run.err.log') -TimeoutMs 600000
        $harnessPid = $runInfo.pid
        $testExit = $runInfo.exitCode
        if ($runInfo.timedOut -or $runInfo.terminal -ne 'EXITED') {
            $output += ('HARNESS-CHILD run pid=' + $runInfo.pid + ' start=' + $runInfo.startTime +
                ' timedOut=' + $runInfo.timedOut + ' terminal=' + $runInfo.terminal)
        }
        $output += @(Get-Content -LiteralPath (Join-Path $work 'run.log') -ErrorAction SilentlyContinue)
        $output += @(Get-Content -LiteralPath (Join-Path $work 'run.err.log') -ErrorAction SilentlyContinue)
    }
    # ── R13 兼容补齐：上一代对当前拒绝 + 当前对当前合法正控（数值由真源注入） ──
    # 独立第二次编译 / 第二次运行，两个 child 都走**同一个**有界助手、进**同一张**登记表。
    # 编译参数显式 `-noconfig` + 显式框架引用：不读任何 rsp，不隐式引入未围栏输入。
    $r13Exe = Join-Path $work 'R13Contracts.exe'
    # 冻结副本：4 个 R13 输入**真正复制**进本轮唯一 work，csc 只准读副本。
    # 两个产品源来自 `$SourceDirectory`（-SourceDirectory 红控时才是被注入缺陷的那份），
    # 两个 fixture 来自 `$project\tests` —— 不许混成两套源。
    $r13CopySpecs = @(
        [pscustomobject]@{ name = 'EtgMultiplayerTransport.cs';  src = (Resolve-OwnedSource 'EtgMultiplayerTransport.cs') },
        [pscustomobject]@{ name = 'EtgMultiplayerSteamLobby.cs'; src = (Resolve-OwnedSource 'EtgMultiplayerSteamLobby.cs') },
        [pscustomobject]@{ name = 'R13ContractTests.cs';         src = (Join-Path $r13FixtureDirectory 'R13ContractTests.cs') },
        [pscustomobject]@{ name = 'R13ContractMain.cs';          src = (Join-Path $r13FixtureDirectory 'R13ContractMain.cs') }
    )
    $r13Copies = @()
    foreach ($spec in $r13CopySpecs) {
        if (!(Test-Path -LiteralPath $spec.src -PathType Leaf)) { throw ('R13 input missing: ' + $spec.src) }
        $dst = Join-Path $work $spec.name
        if (Test-Path -LiteralPath $dst) { throw ('R13 copy target already exists: ' + $dst) }
        # 复制**之前**用完整规范路径查初始 beforeMap：这才是"最初的源身份"。
        # 复制之后重新采样只能证明"复制没坏"，证明不了"复制的就是被围栏的那一份"。
        $srcKey = [IO.Path]::GetFullPath($spec.src).ToLowerInvariant()
        if (-not $beforeMap.ContainsKey($srcKey)) {
            throw ('No initial before identity for fenced R13 input: ' + $spec.src)
        }
        $b0 = $beforeMap[$srcKey]
        if ($b0.sha256 -eq 'MISSING' -or $b0.bytes -lt 0) {
            throw ('Fenced R13 input had no readable initial identity: ' + $spec.src)
        }
        Copy-Item -LiteralPath $spec.src -Destination $dst -ErrorAction Stop
        $c = Get-Identity $dst
        if ($b0.sha256 -ne $c.sha256 -or $b0.bytes -ne $c.bytes) {
            throw ('R13 frozen copy does not match its initial fenced identity: ' + $spec.name)
        }
        $rewrite = $null
        if ($spec.name -ceq 'R13ContractTests.cs') {
            $copyText = [IO.File]::ReadAllText($dst)
            $copyAnchors = @([regex]::Matches($copyText, $r13RevisionPattern))
            if ($copyAnchors.Count -ne 1) { throw ('R13 revision anchor must appear exactly once in the frozen copy; observed ' + $copyAnchors.Count) }
            $anchorToken = $copyAnchors[0].Value
            $rewrittenText = $copyText.Replace($anchorToken, [string]$protocolRevision)
            $utf8 = New-Object Text.UTF8Encoding($false)
            $expectedBytes = $utf8.GetBytes($rewrittenText)
            [IO.File]::WriteAllText($dst, $rewrittenText, $utf8)
            $actualBytes = [IO.File]::ReadAllBytes($dst)
            if ($actualBytes.Length -ne $expectedBytes.Length) { throw 'R13 injected frozen copy read-back length mismatch' }
            for ($i = 0; $i -lt $expectedBytes.Length; $i++) {
                if ($actualBytes[$i] -ne $expectedBytes[$i]) { throw ('R13 injected frozen copy read-back mismatch at byte ' + $i) }
            }
            $roundTrip = $rewrittenText.Replace('private const int CurrentProtocol = ' + $protocolRevision + ';',
                'private const int CurrentProtocol = ' + $anchorToken + ';')
            if ($roundTrip -cne $copyText) { throw 'R13 revision rewrite round-trip is not byte-identical to the fenced copy' }
            # 替换后锚残留必须为 0 —— 证明恰替换一次、没有第二锚。
            $residualAnchors = @([regex]::Matches($rewrittenText, $r13RevisionPattern)).Count
            if ($residualAnchors -ne 0) { throw ('R13 revision anchor still present after injection: ' + $residualAnchors) }
            $c = Get-Identity $dst
            $rewrite = [pscustomobject]@{ anchor = $anchorToken; replacement = $protocolRevision; sourceBeforeSha = $b0.sha256; expectedBytes = $expectedBytes.Length; residualAnchorCount = 0 }
        }
        $r13Copies += [pscustomobject]@{
            name       = $spec.name
            fromBefore = $b0      # **最初的** before 身份（查表所得，不是复制后重采样）
            copy       = $c       # 未改写=copyBytes/copySHA；改写件=注入后重算身份
            rewrite    = $rewrite
        }
        $copyProof += ($spec.name + '|' + $c.bytes + '|' + $c.sha256 + '|fromBefore=' + $b0.sha256 +
            $(if ($null -ne $rewrite) { '|rewrite=' + $rewrite.anchor + '->' + $rewrite.replacement } else { '' }))
    }
    # csc 的输入**只能是副本**，绝不直接喂原文件。
    $r13Sources = @($r13Copies | ForEach-Object { Join-Path $work $_.name })
    $r13CscArgs = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5',"-out:$r13Exe",
        "-r:$framework\System.dll","-r:$framework\System.Core.dll") + $r13Sources
    $r13CompileInfo = Invoke-BoundedChild -FilePath $compiler -Arguments $r13CscArgs `
        -OutFile (Join-Path $work 'r13-compile.log') -ErrFile (Join-Path $work 'r13-compile.err.log') -TimeoutMs 600000
    $r13CompileExit = $r13CompileInfo.exitCode
    if ($r13CompileInfo.blocked) {
        $output += ('HARNESS-CHILD r13-compile pid=' + $r13CompileInfo.pid + ' start=' + $r13CompileInfo.startTime +
            ' terminal=' + $r13CompileInfo.terminal + ' outEof=' + $r13CompileInfo.outEof +
            ' errEof=' + $r13CompileInfo.errEof + ' queryError=' + $r13CompileInfo.queryError)
        throw 'R13 compiler did not reach a proven terminal/EOF'
    }
    $output += @(Get-Content -LiteralPath (Join-Path $work 'r13-compile.log') -ErrorAction SilentlyContinue)
    $output += @(Get-Content -LiteralPath (Join-Path $work 'r13-compile.err.log') -ErrorAction SilentlyContinue)
    if ($r13CompileExit -eq 0) {
        # `R13ContractTests.Run(outDir)` 末尾会往 outDir 写 `r13-contract.log` ⇒ **必须**显式传
        # 本轮 GUID work，绝不允许落到默认 "." 或 `local/`。
        $r13RunInfo = Invoke-BoundedChild -FilePath $r13Exe -Arguments @($work) `
            -OutFile (Join-Path $work 'r13-run.log') -ErrFile (Join-Path $work 'r13-run.err.log') -TimeoutMs 600000
        $r13Exit = $r13RunInfo.exitCode
        if ($r13RunInfo.blocked) {
            $output += ('HARNESS-CHILD r13-run pid=' + $r13RunInfo.pid + ' start=' + $r13RunInfo.startTime +
                ' terminal=' + $r13RunInfo.terminal + ' outEof=' + $r13RunInfo.outEof +
                ' errEof=' + $r13RunInfo.errEof + ' queryError=' + $r13RunInfo.queryError)
            throw 'R13 suite did not reach a proven terminal/EOF'
        }
        $output += @(Get-Content -LiteralPath (Join-Path $work 'r13-run.log') -ErrorAction SilentlyContinue)
        $output += @(Get-Content -LiteralPath (Join-Path $work 'r13-run.err.log') -ErrorAction SilentlyContinue)
        # ── 清理前快照：日志字节/hash、逐行内容、pass/fail、目标标签、源字串证明 ──────
        # 全部在这里一次捕获进内存；finally 里的最终裁决**只读这份快照**，
        # 绝不再碰已被删除的 $work，也绝不重新读 live 源码。
        $r13LogPath = Join-Path $work 'r13-contract.log'
        if (!(Test-Path -LiteralPath $r13LogPath -PathType Leaf)) {
            throw 'The R13 suite never wrote r13-contract.log under the round work directory'
        }
        $r13LogInfo = Get-Identity $r13LogPath
        $r13LogBytes = $r13LogInfo.bytes
        $r13LogSha = $r13LogInfo.sha256
        $r13Log = @(Get-Content -LiteralPath $r13LogPath)
        $r13Pass = @($r13Log | Where-Object { $_ -match '^PASS ' }).Count
        $r13FailLines = @($r13Log | Where-Object { $_ -match '^FAIL ' }).Count
        # 两条当前/上一代控制必须**本轮实际输出精确 PASS 标签、各恰 1 条**（标签按真源拼接）。
        $r13Legal132Label = 'PASS join: the current protocol (' + $protocolRevision + ') and matching metadata open the transport'
        $r13Reject131Label = 'PASS join: a ' + $previousRevision + ' peer is refused by a ' + $protocolRevision + ' session and releases the half-built state'
        $r13Legal132 = @($r13Log | Where-Object { $_ -ceq $r13Legal132Label }).Count
        $r13Reject131 = @($r13Log | Where-Object { $_ -ceq $r13Reject131Label }).Count
        # 源字串证明也在清理前捕获（不许事后读 live 源）：符号形态 + CURRENT 声明==注入值 + 锚残留 0。
        $r13CopyText = [IO.File]::ReadAllText((Join-Path $work 'R13ContractTests.cs'))
        $r13SourceHasControls =
            ($r13CopyText -match ('private const int CurrentProtocol = ' + $protocolRevision + ';')) -and
            ($r13CopyText -match 'private const int PreviousProtocol = CurrentProtocol - 1;') -and
            ($r13CopyText -match 'GoodMetadata\(CurrentProtocol, 5\), 2, CurrentProtocol, 5') -and
            ($r13CopyText -match 'GoodMetadata\(PreviousProtocol, 5\), 2, CurrentProtocol, 5') -and
            (@([regex]::Matches($r13CopyText, $r13RevisionPattern)).Count -eq 0)
        # 副本冻结证明：未改写的 3 份==最初 before 身份；改写的 1 份==本轮注入后重算身份。
        foreach ($c in $r13Copies) {
            $now = Get-Identity (Join-Path $work $c.name)
            $expectedIdentity = if ($null -ne $c.rewrite) { $c.copy } else { $c.fromBefore }
            if ($now.sha256 -ne $expectedIdentity.sha256 -or $now.bytes -ne $expectedIdentity.bytes) {
                throw ('R13 frozen copy drifted from its registered identity: ' + $c.name)
            }
        }
        foreach ($line in $output) {
            if ($line -match '^R13_CONTRACT_FAILURES (\d+)$') { $r13Reported = [int]$Matches[1] }
        }
    }
} catch {
    $output += ('HARNESS-ERROR ' + "$_")
} finally {
    # 收尾三坨各自独立 try/catch：任何一坨炸了都不许跳过后面两坨，错误只记 HARNESS 事实，
    # 末尾统一折进非零退出码。产品红只由测试断言决定，收尾炸了不是产品红。
    #
    # 所有权门：没拿到本轮独占所有权（拒绝路径）就**一个字都不写、一个目录都不删**，
    # 也不在 finally 里兜底建目录。所有权是精确路径，不是形状匹配。
    $fenceError = ''
    if (-not $exclusiveCreated) {
        Write-Output 'OWNED_REFUSED no exclusive ownership: nothing written, nothing deleted'
    }
    try {
        if (-not $exclusiveCreated) { throw 'skipped: no exclusive ownership' }
        # 内存注入：模拟 after 阶段哈希不可读。不打开、不锁、不改任何真实文件。
        if ($Fault -eq 'fence-after') {
            throw 'injected fault: source identity unreadable at the after stage (in-memory, no file opened)'
        }
        $after = @($fenceInputs | ForEach-Object { Get-Identity $_ })
        # **完整编译副本**进最终围栏：三个产品副本（含 Wire）、抽取器产物、fixture 副本 —— 一个不漏。
        if ($work) {
            foreach ($name in @('EtgMultiplayerCompanions.cs','EtgMultiplayerCompanionsWire.cs','EtgMultiplayerPacketSlice.cs',
                    'EtgMultiplayerPlayerPresentation.cs','Product.cs','OwnedPresentationTests.cs',
                    'EtgMultiplayerProtocol.cs')) {
                $candidate = Join-Path $work $name
                if (Test-Path -LiteralPath $candidate) { $after += Get-Identity $candidate }
            }
        }
    } catch { $fenceError = "$_"; $after = @() }

    # 每步各自兜异常：量容量炸了不许跳过后面的清理与回执。
    # 阻断条件必须**真参与裁决**，不是注释一句 blocked：任一 child 未证退出/EOF、
    # 容量扫描 UNKNOWN、或本轮没建过这个目录 ⇒ 一律不清理。
    $childBlocked = @($childRecords | Where-Object { $_.blocked })
    $tempAfter = 'UNKNOWN'; $tempError = ''
    try { $tempAfter = Get-Usage $work } catch { $tempError = "$_" }
    $cleanupError = ''
    if ($childBlocked.Count -gt 0) {
        $cleanup = 'BLOCKED'
        $cleanupError = 'unproven child terminal/EOF: ' +
            (($childBlocked | ForEach-Object { $_.name + '#' + $_.pid + '/' + $_.terminal }) -join ',')
    } elseif ($tempError -ne '' -or $tempAfter -eq 'UNKNOWN') {
        $cleanup = 'BLOCKED'; $cleanupError = 'usage scan UNKNOWN: ' + $tempError
    } elseif (-not $workCreated) {
        $cleanup = 'BLOCKED'; $cleanupError = 'this round did not create the fixture directory'
    } else {
        try { $cleanup = Remove-Fixture $work $tempRoot $workCreated $exactOwnedWork }
        catch { $cleanup = 'BLOCKED'; $cleanupError = "$_" }
    }
    # 真正**删除之后**的字节数；`$tempAfter` 是删除前的，两者都记，别拿删除前冒充删除后。
    $tempAfterDelete = 'UNKNOWN'; $localAfter = 'UNKNOWN'
    try { $tempAfterDelete = Get-Usage $work } catch { $tempAfterDelete = 'UNKNOWN' }
    # 注意：这里的 local 测量发生在 **result.json 落盘之前**，所以不含本次回执自身。
    try { $localAfter = Get-Usage $run } catch { $localAfter = 'UNKNOWN' }
    # 前后比较按**完整规范路径查表**，不按两个数组的下标配对：before 最后追加的是 fixture、
    # after 先追加的是 Companions —— 按下标配对必然拿 fixture 去跟 Companions 比，正常路径必翻车。
    $afterMap = @{}
    foreach ($a in $after) { $afterMap[[IO.Path]::GetFullPath($a.path).ToLowerInvariant()] = $a }
    foreach ($b in $before) {
        $key = [IO.Path]::GetFullPath($b.path).ToLowerInvariant()
        if (-not $afterMap.ContainsKey($key)) { $drifted += ($b.path + ' (missing from the after fence)'); continue }
        $a = $afterMap[$key]
        if ($b.sha256 -ne $a.sha256 -or $b.bytes -ne $a.bytes) { $drifted += $b.path }
    }
    foreach ($line in $output) {
        if ($line -match 'OWNED checks=(\d+) failures=(\d+)') { $checks = [int]$Matches[1]; $failures = [int]$Matches[2] }
    }
    $resultError = ''
    try {
        # 被拒过的输出目录**不许**在收尾里兜底创建；已存在的 result.json **不许**覆盖。
        if (-not (Test-Path -LiteralPath $run)) {
            throw 'result directory was never created; refusing to create it during the finally stage'
        }
        $resultPath = Join-Path $run 'result.json'
        # 写之前必须：本轮**确实建过** $run，且路径精确等于 exactOwnedRun。缺一条就不写。
        if (-not $runCreated) { throw 'this round did not create the evidence directory; refusing to write' }
        if (![string]::Equals([IO.Path]::GetFullPath($run).TrimEnd('\'),
                [IO.Path]::GetFullPath($exactOwnedRun).TrimEnd('\'), [StringComparison]::OrdinalIgnoreCase)) {
            throw "Evidence path is not this round's exact owned run: $run"
        }
        if (Test-Path -LiteralPath $resultPath) {
            throw 'result.json already exists; refusing to overwrite prior evidence'
        }
        # 只在本轮自己的 GUID 证据目录里占位（不借任何既有目录），专门走 CreateNew 的原子拒绝。
        if ($Fault -eq 'result-exists') { [IO.File]::WriteAllText($resultPath, 'PREEXISTING') }
        $json = @{
            schema='issue13-companion-result-v1'
            label=$Label
            source=$SourceDirectory
            protocolRevision=$protocolRevision
            protocolSource=$protocolPath
            compileExit=$compileExit
            testExit=$testExit
            checks=$checks
            failures=$failures
            nativeUnityExecution=$false
            cleanup=$cleanup
            cleanupError=$cleanupError
            fenceError=$fenceError
            resultWritten=$true
            tempRoot=$tempRoot
            fixture=$work
            compiler=$compiler
            compilerPid=$compilerPid
            harnessPid=$harnessPid
            runnerSha256=$runnerSha
            inputsBefore=@($before | ForEach-Object { "{0}|{1}|{2}" -f $_.path, $_.bytes, $_.sha256 })
            inputsAfter=@($after | ForEach-Object { "{0}|{1}|{2}" -f $_.path, $_.bytes, $_.sha256 })
            inputsUnchanged=@($drifted.Count -eq 0)
            inputsChanged=@($drifted)
            localBytesBefore=$localBefore
            localBytesAfter=$localAfter
            tempBytesBefore=$tempBefore
            tempBytesAfter=$tempAfter
            tempBytesAfterDelete=$tempAfterDelete
            tempUsageError=$tempError
            # R13 兼容补齐：**单独**记录，不并入 OWNED 的 checks/failures；协议身份同轮绑定。
            r13Pass=$r13Pass
            r13Fail=$r13FailLines
            r13Checks=($r13Pass + $r13FailLines)
            r13Reported=$r13Reported
            r13CompileExit=$r13CompileExit
            r13Exit=$r13Exit
            r13ProtocolRevision=$protocolRevision
            r13PreviousProtocolRevision=$previousRevision
            r13RevisionAnchor=$r13AnchorToken
            r13SourceAnchorCount=@($r13AnchorMatches).Count
            r13ResidualAnchorCount=0
            r13ProtocolSha=$protocolIdentity.sha256
            # 清理前快照的日志身份与两条目标标签计数。
            r13LogBytes=$r13LogBytes
            r13LogSha=$r13LogSha
            r13Legal132Pass=$r13Legal132
            r13Reject131Pass=$r13Reject131
            r13CopySourceHasControls=$r13SourceHasControls
            # 冻结副本完整映射：原文件 before 身份 + 副本身份 + 本轮回执目录。
            r13Copies=@($r13Copies | ForEach-Object {
                [pscustomobject]@{
                    name           = $_.name
                    fromPath       = $_.fromBefore.path
                    fromBytes      = $_.fromBefore.bytes
                    fromSha256     = $_.fromBefore.sha256
                    copyPath       = $_.copy.path
                    copyBytes      = $_.copy.bytes
                    copySha256     = $_.copy.sha256
                    rewriteAnchor  = $(if ($null -ne $_.rewrite) { $_.rewrite.anchor } else { $null })
                    rewriteReplacement = $(if ($null -ne $_.rewrite) { $_.rewrite.replacement } else { $null })
                    rewriteCount   = $(if ($null -ne $_.rewrite) { 1 } else { 0 })
                }
            })
            r13Sources=@($r13Names)
            # 完整子记录：名字/镜像路径/**镜像 SHA**/pid/StartTime/终态/退出/两路 EOF/错误/blocked。
            childRecords=@($childRecords | ForEach-Object {
                "{0}|{1}|{2}|{3}|{4}|timedOut={5}|{6}|exit={7}|outEof={8}|errEof={9}|killError={10}|queryError={11}|outFault={12}|errFault={13}|blocked={14}|stage={15}" -f
                $_.name, $_.imagePath, $_.imageSha, $_.pid, $_.startTime, $_.timedOut, $_.terminal,
                $_.exitCode, $_.outEof, $_.errEof, $_.killError, $_.queryError, $_.outFault, $_.errFault,
                $_.blocked, $_.stage })
            # 逐副本证明：副本 hash 必须等于原源 hash；编译副本（含 Wire）也在 after 围栏里。
            copyProof=@($copyProof)
            memberSpans=@($memberSpans)
            # 抽取器产物**文件字节数** —— 只是文件大小，绝不是逐成员跨度。
            extractOutBytes=$extractOutBytes
            # Product.cs 的 before 完整字节 SHA 与抽取器输出 SHA 对照（after 按同路径核对）。
            productBeforeSha=$productBeforeSha
            extractOutSha=$extractOutSha
            extractorExecutedPath=$extractor
            extractorExecutedSha=$extractorIdentity.sha256
            output=$output
            boundaries='Native containers, network sends, prefab construction and anchors are explicit stand-ins. Product receive, registry, resolver, sender, animation and motion methods are unmodified.'
        } | ConvertTo-Json -Depth 8
        # 落盘前**复验证据目录的完整祖先链**：从目标一路到盘符根，任一环是重解析点就拒绝。
        Assert-NoReparseToDriveRoot $exactOwnedRun 'evidence directory'
        # CreateNew：已存在就直接失败，不做任何覆盖；Flush($true)：把证据真的刷到盘上再返回。
        $fs = [IO.File]::Open($resultPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
        try {
            $bytes = (New-Object Text.UTF8Encoding($false)).GetBytes($json)
            $fs.Write($bytes, 0, $bytes.Length)
            $fs.Flush($true)
        } finally { $fs.Dispose() }
        # 写完必须**回读验证**：`Test-Path` 只证明文件存在，不叫验证落盘。
        $readBack = [IO.File]::ReadAllBytes($resultPath)
        if ($readBack.Length -ne $bytes.Length) { throw 'result.json read-back length mismatch' }
        for ($i = 0; $i -lt $bytes.Length; $i++) {
            if ($readBack[$i] -ne $bytes[$i]) { throw 'result.json read-back content mismatch' }
        }
        $resultWritten = $true
    } catch { $resultError = "$_"; Write-Output ('RESULT-ERROR ' + $resultError) }
}
$output | Write-Output
Write-Output "OWNED_OUTPUT $run cleanup=$cleanup"
"OWNED_PROTOCOL revision=$protocolRevision source=$protocolPath"
"OWNED_CAPACITY local={0}->{1} temp={2}->{3}" -f $localBefore, $localAfter, $tempBefore, $tempAfter
# 每一条都必须真的让退出码非零 —— 只写注释不算。
if (!$resultWritten) { throw 'Evidence result.json was not written' }
if ($resultError -ne '') { throw ('Result writing failed: ' + $resultError) }
if ($fenceError -ne '') { throw ('Source fence failed: ' + $fenceError) }
if ($drifted.Count -gt 0) { throw ('Input identity drifted during the run: ' + ($drifted -join ', ')) }
if ($cleanup -ne 'removed') { throw "Fixture cleanup was not completed ($cleanup): $cleanupError" }
if ($checks -le 0) { throw 'The harness reported no checks; zero checks is not a pass' }
# 子进程裁决：超时、blocked、缺 EOF、缺身份，统统非零。
$badChildren = @($childRecords | Where-Object { $_.blocked -or $_.timedOut -eq $true })
if ($badChildren.Count -gt 0) {
    throw ('Child process did not reach a proven terminal/EOF: ' +
        (($badChildren | ForEach-Object { $_.name + '#' + $_.pid + '/' + $_.terminal + '/outEof=' + $_.outEof }) -join ', '))
}
if ($compileInfo -eq $null -or $runInfo -eq $null -or $extractInfo -eq $null -or
    $r13CompileInfo -eq $null -or $r13RunInfo -eq $null) {
    throw 'A required child process was never started (five are expected)'
}
if (@($childRecords).Count -ne 5) {
    throw ('Expected five registered children; observed ' + @($childRecords).Count)
}
# 摘要裁决：缺摘要、多摘要都非零；只有**恰好一条**具名正控摘要才算通过。
$summaryLines = @($output | Where-Object { $_ -match '^OWNED checks=\d+ failures=\d+ nativeUnityExecution=false$' })
if ($summaryLines.Count -eq 0) { throw 'The harness never emitted its OWNED summary line' }
if ($summaryLines.Count -gt 1) { throw ('The harness emitted ' + $summaryLines.Count + ' OWNED summary lines; exactly one is required') }
if ($compileExit -ne 0 -or $testExit -ne 0 -or $failures -ne 0) {
    throw 'Owned presentation regression failed; evidence retained'
}

# ── R13 兼容补齐的独立裁决（**不**并入 OWNED 的 checks/failures）─────────────
# 这份裁决**只读清理前捕获的快照**：不 Test-Path $work、不 Get-Content 日志、
# 不重新读 live 源码。$work 在 finally 里已被真删，再碰它就是必炸或读脏。
if (-not $exclusiveCreated) {
    throw 'No exclusive ownership was established; the R13 verdict has no evidence to read'
}
$r13Summary = @($output | Where-Object { $_ -match '^R13_CONTRACT_FAILURES \d+$' })
if ($r13Summary.Count -eq 0) { throw 'The R13 contract suite never emitted its summary line' }
if ($r13Summary.Count -gt 1) { throw ('The R13 suite emitted ' + $r13Summary.Count + ' summary lines; exactly one is required') }
if ($r13Reported -lt 0) { throw 'The R13 failure count was never captured before cleanup' }
if ($r13LogSha -eq 'MISSING' -or $r13LogBytes -le 0) {
    throw 'The r13-contract.log snapshot (bytes/sha) was never captured before cleanup'
}
if (($r13Pass + $r13FailLines) -le 0) { throw 'The R13 suite reported no checks; zero checks is not a pass' }
if ($r13FailLines -ne $r13Reported) {
    throw ('R13 snapshot has ' + $r13FailLines + ' FAIL lines but its summary reported ' + $r13Reported)
}
# 两条当前/上一代控制：必须本轮**实际输出**精确 PASS 标签，各恰 1 条。
if ($r13Legal132 -ne 1) {
    throw ('The current-vs-current legal control (' + $protocolRevision + ') must emit exactly one PASS label; observed ' + $r13Legal132)
}
if ($r13Reject131 -ne 1) {
    throw ('The previous-vs-current rejection control (' + $previousRevision + '-vs-' + $protocolRevision + ') must emit exactly one PASS label; observed ' + $r13Reject131)
}
# 源字串证明读的是**本轮冻结副本**在清理前捕获的文本，不是 live 源。
if (-not $r13SourceHasControls) {
    throw 'Both injected revision controls must be present in this round frozen copy of R13ContractTests.cs'
}
if (@($r13Copies).Count -ne 4) {
    throw ('Expected four frozen R13 copies with before/copy identity; observed ' + @($r13Copies).Count)
}
if ($r13CompileExit -ne 0 -or $r13Exit -ne 0 -or $r13Reported -ne 0) {
    throw 'R13 compatibility regression failed; evidence retained'
}
