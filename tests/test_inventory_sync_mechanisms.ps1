#requires -Version 7
<#
  tests/test_inventory_sync_mechanisms.ps1
  --------------------------------------------------------------------------
  I8 / #14 机制**候选目录**（candidate 清单；denominatorKnown=false）的离线验证 runner。

  它只做四件事：
    1. 用全新独占 GUID Temp 根 + nonce 归属文件，跑 tools/inventory_sync_mechanisms.ps1；
    2. 对真实产品目录（src/ + 冻结矩阵 + 真实 Assembly-CSharp 元数据）做一次候选快照；
       快照是"静态证据清单"，不是完整分母，也不构成覆盖结论（UNKNOWN 一律留在清单里）；
    3. 对 tests/fixtures/sync-mechanism-inventory-20261013 的合成模型做正负控
       （别名解析/歧义、动态入口 UNKNOWN、缺 case、设计停用、原生绑定、遗漏组）；
    4. 记录输入身份、失败清单、清理前后字节，并**只清理本轮自己创建的根**。

  明确不做：不执行 Unity/native/Wwise，不启动游戏，不部署，不扫描或删除任何旧 Temp/local，
  不使用名称 grep 命中数当机制数，不把 UNKNOWN 当实现，不宣称覆盖完整或 Goal 完成。
#>
[CmdletBinding()]
param(
    [string]$OutputRoot,
    [string]$Label = 'run',
    [switch]$SafetySelfTest,
    [switch]$KeepTemp,
    [switch]$FreezeInputs,
    [switch]$FrozenProbe
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '..')).Path
$toolPath = Join-Path $repoRoot 'tools/inventory_sync_mechanisms.ps1'
$fixtureRoot = Join-Path $repoRoot 'tests/fixtures/sync-mechanism-inventory-20261013'
$matrixPath = Join-Path $repoRoot 'docs/current/issue14-sync-acceptance-matrix-20261012.md'
$srcDirectory = Join-Path $repoRoot 'src'
$nativeAssembly = Join-Path (Split-Path -Parent $repoRoot) 'EtG_Data/Managed/Assembly-CSharp.dll'
$cscPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
# 真实只读 BCL 元数据：让夹具程序集的 base 链能在**真实** System.Object（BaseType 为空）处闭合，
# 而不是靠夹具自造的假根（主审 I11 明确禁止假 System.Object 垫片冒充真实 BCL 链）。
$mscorlibPath = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\mscorlib.dll'
$localRoot = Join-Path $repoRoot 'local/issue14-mechanism-inventory-20261013'
$selfPowerShell = Join-Path $PSHOME 'pwsh.exe'
$roslynRoot = Join-Path $repoRoot 'tools/sync_audit/bin/Debug/net8.0'
$roslynDlls = @((Join-Path $roslynRoot 'Microsoft.CodeAnalysis.dll'), (Join-Path $roslynRoot 'Microsoft.CodeAnalysis.CSharp.dll'))
$cecilPath = @((Join-Path $roslynRoot 'Mono.Cecil.dll'), (Join-Path $repoRoot 'tools/probe/bin/Debug/net8.0/Mono.Cecil.dll')) |
    Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
$script:ownership = $null
$script:partialCreation = $null
# 本轮额外自建根（selftest 的 nonce / locked / unknown-child 探针）：全部经 New-OwnedRoot 生成前登记，
# 并在 finally 里独立收尾 —— 任何异常或 Require 抛出都不许把它们漏成残留。
$script:extraRoots = [Collections.Generic.List[object]]::new()
# 额外根的回收记录（finally 填写；空数组必须序列化成 [] 而不是 null —— 空数组走 $(if ...) 会被折叠成 null）
$extraRootsField = [object[]]@()
$stamp = (Get-Date).ToString('yyyyMMdd-HHmmss-fff')
$invocationId = [Guid]::NewGuid().ToString('N')

$checks = 0; $failures = [Collections.Generic.List[string]]::new()
$cases = [Collections.Generic.List[object]]::new()
$stepNotes = [Collections.Generic.List[string]]::new()
$resultErrors = [Collections.Generic.List[string]]::new()
$childRuns = [Collections.Generic.List[object]]::new()
$fenceBefore = $null; $fenceAfter = $null; $fenceDrift = [Collections.Generic.List[string]]::new()
$cleanupRecord = $null
$owned = $null
$script:status = 'UNKNOWN'

function Get-Sha256([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) { return $null }
    return (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
}
function Get-TreeStat([string]$path) {
    # 诚实测量：枚举出错时返回 ok=false，绝不把"没测到"当成 measured/0。
    $out = [ordered]@{ ok = $false; bytes = $null; files = $null; errors = @(); path = $path }
    if (-not (Test-Path -LiteralPath $path)) { $out.ok = $true; $out.bytes = 0; $out.files = 0; return $out }
    try {
        $errors = [Collections.Generic.List[string]]::new()
        $items = @(Get-ChildItem -LiteralPath $path -Recurse -File -Force -ErrorAction SilentlyContinue -ErrorVariable enumErr)
        foreach ($e in @($enumErr)) { $errors.Add([string]$e.Exception.Message) | Out-Null }
        if ($errors.Count -gt 0) { $out.errors = @($errors); return $out }
        $sum = 0
        foreach ($i in $items) { $sum += $i.Length }
        $out.ok = $true; $out.bytes = $sum; $out.files = $items.Count
    } catch {
        $out.errors = @($_.Exception.Message)
    }
    return $out
}
function Invoke-RecordedChild([string]$name, [string]$file, [string[]]$arguments, [string]$logPath, [int]$timeoutMs = 900000) {
    # 有界子进程助手（本轮唯一一套，不新造框架）：
    #   * Start 之后**立刻**登记身份（pid/启动时间/参数行），异常也不丢身份；
    #   * 有界 WaitForExit(timeout)，超时按有界时间 Kill 并记录；
    #   * 输出合并进日志；调用方按 record.exited/exitCode 判定。
    $quoted = @($arguments | ForEach-Object {
            $a = [string]$_
            if ($a -match '\s' -and -not $a.StartsWith('"')) { '"' + $a + '"' } else { $a } })
    $record = [ordered]@{ name = $name; exe = $file; pid = $null; startedUtc = (Get-Date).ToUniversalTime().ToString('o')
        argumentLine = ($quoted -join ' '); registered = $false; exited = $false; exitCode = $null
        timedOut = $false; killAttempted = $false; killed = $false; waitedMs = $null; stdoutBytes = 0
        log = $logPath; mergeError = $null; startError = $null }
    $childRuns.Add($record) | Out-Null
    $outFile = "$logPath.out"
    $errFile = "$logPath.err"
    try {
        $proc = Start-Process -FilePath $file -ArgumentList $record.argumentLine -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput $outFile -RedirectStandardError $errFile
        $record.pid = $proc.Id
        $record.registered = $true
        $sw = [Diagnostics.Stopwatch]::StartNew()
        $exited = $proc.WaitForExit($timeoutMs)
        $sw.Stop()
        $record.waitedMs = [int64]$sw.ElapsedMilliseconds
        if (-not $exited) {
            $record.timedOut = $true
            $record.killAttempted = $true
            try { $proc.Kill(); $record.killed = $proc.WaitForExit(15000) }
            catch { $record.mergeError = 'kill failed: ' + $_.Exception.Message }
        }
        $record.exited = $proc.HasExited
        if ($record.exited) { $record.exitCode = $proc.ExitCode }
    } catch {
        $record.startError = $_.Exception.Message
    }
    try {
        $text = ''
        if (Test-Path -LiteralPath $outFile) {
            $text += [string](Get-Content -LiteralPath $outFile -Raw)
            $record.stdoutBytes = (Get-Item -LiteralPath $outFile).Length
        }
        if (Test-Path -LiteralPath $errFile) {
            $errText = [string](Get-Content -LiteralPath $errFile -Raw)
            if ($errText) { $text += "`n[stderr]`n" + $errText }
        }
        if ($logPath) { [IO.File]::WriteAllText($logPath, $text) }
    } catch {
        if (-not $record.mergeError) { $record.mergeError = 'output merge failed: ' + $_.Exception.Message }
    }
    $stdout = ''
    if ($logPath -and (Test-Path -LiteralPath $logPath)) { $stdout = [string](Get-Content -LiteralPath $logPath -Raw) }
    return [ordered]@{ record = $record; stdout = $stdout }
}
function Get-ReparseHits([string]$path) {
    $hits = [Collections.Generic.List[string]]::new()
    $cur = [IO.Path]::GetFullPath($path)
    while ($cur) {
        if (Test-Path -LiteralPath $cur) {
            $i = Get-Item -LiteralPath $cur -Force
            if ($i.Attributes -band [IO.FileAttributes]::ReparsePoint) { $hits.Add($cur) | Out-Null }
        }
        $parent = [IO.Path]::GetDirectoryName($cur)
        if (-not $parent -or $parent -eq $cur) { break }
        $cur = $parent
    }
    return $hits
}
function Assert-Check([string]$name, [scriptblock]$body) {
    $script:checks++
    try {
        $body.Invoke() | Out-Null
        Write-Output ("PASS " + $name)
    } catch {
        $failures.Add("$name :: " + $_.Exception.Message) | Out-Null
        Write-Output ("FAIL $name :: " + $_.Exception.Message)
    }
}
function Require-True([bool]$condition, [string]$message) {
    if (-not $condition) { throw $message }
}
function Get-PathSetDigest([string[]]$paths) {
    $entries = [ordered]@{}
    foreach ($p in @($paths | Sort-Object -Unique)) {
        $entries[$p] = (Get-Sha256 $p)
    }
    $lines = @($entries.Keys | ForEach-Object { $_ + '=' + [string]$entries[$_] })
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $digest = ($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))) | ForEach-Object { $_.ToString('x2') }) -join ''
    } finally { $sha.Dispose() }
    return [ordered]@{ digest = $digest; files = $entries.Count; entries = $entries }
}
function Get-FenceDrift($before, $after) {
    $drift = [Collections.Generic.List[string]]::new()
    if ($null -eq $before -or $null -eq $after) { $drift.Add('fence missing') | Out-Null; return $drift }
    foreach ($k in @($before.entries.Keys)) {
        if (-not $after.entries.Contains($k)) { $drift.Add("disappeared: $k") | Out-Null; continue }
        if ([string]$before.entries[$k] -ne [string]$after.entries[$k]) {
            $drift.Add("changed: $k (before=$([string]$before.entries[$k]) after=$([string]$after.entries[$k]))") | Out-Null
        }
    }
    foreach ($k in @($after.entries.Keys)) { if (-not $before.entries.Contains($k)) { $drift.Add("appeared: $k") | Out-Null } }
    return $drift
}
function Get-InputFencePaths {
    # 全量输入围栏：真实源码集（每个 .cs）+ 工具/runner + 夹具全树 + 冻结矩阵 + 原生程序集
    # + 编译器/宿主/Roslyn/Cecil 依赖。少一个文件就不能声称"整次扫描没漂移"。
    $paths = [Collections.Generic.List[string]]::new()
    $paths.Add($toolPath) | Out-Null
    $paths.Add($PSCommandPath) | Out-Null
    foreach ($f in @(Get-ChildItem -LiteralPath $srcDirectory -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch '\\(bin|obj|node_modules)\\' } | Sort-Object FullName)) { $paths.Add($f.FullName) | Out-Null }
    foreach ($f in @(Get-ChildItem -LiteralPath $fixtureRoot -Recurse -File | Sort-Object FullName)) { $paths.Add($f.FullName) | Out-Null }
    foreach ($p in @($matrixPath, $nativeAssembly, $cscPath, $selfPowerShell, $cecilPath, $mscorlibPath)) {
        if ($p -and (Test-Path -LiteralPath $p)) { $paths.Add([IO.Path]::GetFullPath($p)) | Out-Null }
    }
    foreach ($dll in @($roslynDlls)) { if ($dll -and (Test-Path -LiteralPath $dll)) { $paths.Add([IO.Path]::GetFullPath($dll)) | Out-Null } }
    return @($paths)
}
function Invoke-Tool([hashtable]$spec) {
    $args = [Collections.Generic.List[string]]::new()
    $args.Add('-NoProfile'); $args.Add('-File'); $args.Add('"' + $toolPath + '"')
    foreach ($k in @('SourceDirectory', 'AssemblyPath', 'MatrixPath', 'SyntheticModel', 'OutputPath', 'MatrixExpectSha', 'NativeExpectSha')) {
        if ($spec.ContainsKey($k)) { $args.Add('-' + $k); $args.Add('"' + [string]$spec[$k] + '"') }
    }
    if ($spec.ContainsKey('ReferenceAssembly')) {
        # pwsh -File 只把第一个值绑给数组参数（其余会变成"找不到位置参数"错误），
        # 因此参考程序集列表用 '|' 合并成单个 token，由工具侧拆分；工具对不存在的项显式失败。
        $refs = @($spec['ReferenceAssembly'] | Where-Object { $_ })
        if ($refs.Count -gt 0) { $args.Add('-ReferenceAssembly'); $args.Add('"' + ($refs -join '|') + '"') }
    }
    if ($spec['Strict']) { $args.Add('-Strict') }
    $tag = 'tool-' + ([Guid]::NewGuid().ToString('N').Substring(0, 8))
    $run = Invoke-RecordedChild -name $tag -file $selfPowerShell -arguments @($args) -logPath (Join-Path $owned.path ($tag + '.log'))
    $stdoutText = [string]$run.stdout
    $exit = $run.record.exitCode
    if (-not $run.record.exited) { $exit = 124; $stdoutText += "`n[runner] tool did not exit within the bound: timedOut=$($run.record.timedOut) killed=$($run.record.killed)" }
    $catalogPath = [string]$spec['OutputPath']
    $catalog = $null
    if (Test-Path -LiteralPath $catalogPath) {
        $catalog = (Get-Content -LiteralPath $catalogPath -Raw) | ConvertFrom-Json
    }
    return [ordered]@{ exit = $exit; stdout = $stdoutText; catalogPath = $catalogPath; catalog = $catalog; child = $run.record }
}
function New-OwnedRoot([string]$requested) {
    # 只允许"本轮新 GUID 直接落在 Temp 下"：任何其它 requested 路径在创建之前就被拒绝，
    # 且创建意图先登记，部分创建失败也要留下可核对的记录（绝不谎称没创建）。
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    $creation = [ordered]@{ requested = $requested; tempRoot = $tempRoot; directoryCreated = $false
        resolved = $null; intentRecorded = $false; ownerNonceWritten = $false; ownerNonceError = $null
        ancestorReparse = @(); refusedReason = $null; createdUtc = $null }
    $resolved = $null
    if ($requested) {
        $resolved = [IO.Path]::GetFullPath($requested)
        if ([IO.Path]::GetDirectoryName($resolved).TrimEnd('\') -ne $tempRoot) {
            $creation.refusedReason = 'requested root is not a direct child of the TEMP root'
            throw ('owned root refused: ' + $creation.refusedReason + ': ' + $resolved)
        }
        if ([IO.Path]::GetFileName($resolved) -notmatch '^etgm-issue14-mech-[0-9a-f]{32}$') {
            $creation.refusedReason = 'requested root is not a fresh GUID name'
            throw ('owned root refused: ' + $creation.refusedReason + ': ' + $resolved)
        }
        if (Test-Path -LiteralPath $resolved) {
            $creation.refusedReason = 'requested root already exists'
            throw ('owned root refused: ' + $creation.refusedReason + ': ' + $resolved)
        }
    } else {
        $resolved = Join-Path $tempRoot ('etgm-issue14-mech-' + [Guid]::NewGuid().ToString('N'))
    }
    $creation.resolved = $resolved
    $parentHits = @(Get-ReparseHits $resolved)
    $creation.ancestorReparse = @($parentHits)
    Require-True ($parentHits.Count -eq 0) ("owned root ancestor has a reparse point: " + ($parentHits -join ','))
    Require-True (Test-Path -LiteralPath $tempRoot) "TEMP root missing: $tempRoot"
    Require-True (-not (Test-Path -LiteralPath $resolved)) "owned root appeared before creation: $resolved"
    New-Item -ItemType Directory -Path $resolved | Out-Null
    $creation.directoryCreated = $true
    $creation.createdUtc = (Get-Date).ToUniversalTime().ToString('o')
    $nonce = [Guid]::NewGuid().ToString('N')
    $owner = [ordered]@{ schema = 'issue14-mechanism-inventory-root-v1'; runId = $invocationId; pid = $PID
        createdUtc = $creation.createdUtc; nonce = $nonce; resolved = $resolved }
    $ownerPath = Join-Path $resolved 'round-owner.json'
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($owner | ConvertTo-Json -Depth 5) + "`n")
        $fs = [IO.File]::Open($ownerPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
        try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
        $creation.ownerNonceWritten = $true
    } catch {
        $creation.ownerNonceError = $_.Exception.Message
        $script:partialCreation = $creation
        throw ("owned root was created but its nonce could not be written: $resolved :: " + $_.Exception.Message)
    }
    $creation.intentRecorded = $true
    $script:ownership = $creation
    return [ordered]@{ path = $resolved; nonce = $nonce; ownerPath = $ownerPath; created = $true
        ancestorReparse = @($parentHits); creation = $creation }
}
function Remove-OwnedRoot([hashtable]$record) {
    $out = [ordered]@{ attempted = $true; removed = $false; bytesBefore = 0; filesBefore = 0; bytesAfter = $null
        filesAfter = $null; bytesAfterSource = 'unknown'; residualPaths = @(); residualBytes = $null; blockedReason = $null
        nonceVerified = $false; ancestorReparse = @(); subtreeReparse = @(); subtreeScanErrors = @(); liveUsers = @(); processScanErrors = @()
        childrenWaited = @(); directTempChild = $false; ownershipVerified = $false }
    $path = [string]$record.path
    $tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
    try {
        if (-not (Test-Path -LiteralPath $path)) {
            $out.removed = $true; $out.bytesAfter = 0; $out.filesAfter = 0; $out.bytesAfterSource = 'measured'
            return $out
        }
        $stat0 = Get-TreeStat $path
        if ($stat0.ok) { $out.bytesBefore = $stat0.bytes; $out.filesBefore = $stat0.files }
        else { $out.bytesBefore = $null; $out.filesBefore = $null; $out.blockedReason = 'pre-delete measurement failed (usage unknown)' }
        # 1) 必须仍是 TEMP 的直接子目录
        $resolvedPath = [IO.Path]::GetFullPath($path)
        $out.directTempChild = ([IO.Path]::GetDirectoryName($resolvedPath).TrimEnd('\') -eq $tempRoot)
        if (-not $out.directTempChild) { $out.blockedReason = 'owned path is no longer a direct child of the TEMP root' }
        # 2) 归属：本轮 nonce，或"已登记的部分创建"（目录建了但 nonce 写失败）
        $ownerPath = Join-Path $path 'round-owner.json'
        if (-not $out.blockedReason) {
            if (Test-Path -LiteralPath $ownerPath) {
                $owner = (Get-Content -LiteralPath $ownerPath -Raw) | ConvertFrom-Json
                if ([string]$owner.nonce -ne [string]$record.nonce -or [string]$owner.runId -ne $invocationId) {
                    $out.blockedReason = 'round-owner nonce or runId mismatch'
                } else { $out.nonceVerified = $true; $out.ownershipVerified = $true }
            } elseif ($record.creation -and $record.creation.directoryCreated -and -not $record.creation.ownerNonceWritten) {
                if ([string]$record.creation.resolved -eq $resolvedPath) { $out.ownershipVerified = $true }
                else { $out.blockedReason = 'partial-creation record does not match this path' }
            } else {
                $out.blockedReason = 'round-owner.json missing and no verified partial-creation record'
            }
        }
        # 3) 祖先链与整棵子树的 reparse 检查（枚举出错 = 用途未知 → 拒删）
        $hits = @(Get-ReparseHits $path)
        $out.ancestorReparse = @($hits)
        $subErrors = [Collections.Generic.List[string]]::new()
        $sub = @(Get-ChildItem -LiteralPath $path -Recurse -Force -ErrorAction SilentlyContinue -ErrorVariable subErr |
                Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
        foreach ($e in @($subErr)) { $subErrors.Add([string]$e.Exception.Message) | Out-Null }
        $out.subtreeScanErrors = @($subErrors)
        $out.subtreeReparse = @($sub | ForEach-Object { $_.FullName })
        if (-not $out.blockedReason) {
            if ($hits.Count -gt 0) { $out.blockedReason = 'reparse point on the owned path chain' }
            elseif ($sub.Count -gt 0) { $out.blockedReason = 'reparse point inside the owned subtree' }
            elseif ($subErrors.Count -gt 0) { $out.blockedReason = 'subtree enumeration incomplete (usage unknown), refusing to delete' }
        }
        # 4) 本轮登记的真实 child 进程：有界等待到终态；未登记 pid / 终态未知 / 仍在跑 → 一律拒删
        $waited = [Collections.Generic.List[object]]::new()
        foreach ($c in @($childRuns)) {
            if (-not $c.pid) {
                $waited.Add([ordered]@{ name = $c.name; pid = $null; exitedWithin10s = $false; terminalState = 'unregistered' }) | Out-Null
                $out.blockedReason = "a registered child never obtained a pid, so its terminal state is unknown: $($c.name)"
                continue
            }
            $p = Get-Process -Id $c.pid -ErrorAction SilentlyContinue
            if ($p) {
                $exited = $p.WaitForExit(10000)
                $waited.Add([ordered]@{ name = $c.name; pid = $c.pid; exitedWithin10s = [bool]$exited; terminalState = 'waited' }) | Out-Null
                if (-not $exited) { $out.blockedReason = "child process still running: $($c.name):$($c.pid)" }
            } else {
                # 进程对象已不在：必须用**登记时的真实终态**核对，不能因为"查不到 PID"就当它退出了
                $known = [bool]$c.exited
                $waited.Add([ordered]@{ name = $c.name; pid = $c.pid; exitedWithin10s = $known
                    terminalState = $(if ($known) { 'recorded-exit:' + [string]$c.exitCode } else { 'unknown' }) }) | Out-Null
                if (-not $known) { $out.blockedReason = "child $($c.name):$($c.pid) vanished without a recorded exit code (terminal state unknown)" }
            }
        }
        $out.childrenWaited = @($waited)
        # 5) 其它进程引用：枚举/扫描出错一律当"用途未知"，不当"没人占用"
        if (-not $out.blockedReason) {
            $liveUsers = [Collections.Generic.List[string]]::new()
            $scanErrors = [Collections.Generic.List[string]]::new()
            $procs = @()
            try { $procs = @(Get-Process -ErrorAction Stop) }
            catch { $scanErrors.Add('process enumeration failed: ' + $_.Exception.Message) | Out-Null }
            foreach ($p in $procs) {
                if ($p.Id -eq $PID) { continue }
                try {
                    $mods = @($p.Modules | Where-Object { $_.FileName -and $_.FileName.StartsWith($path, [StringComparison]::OrdinalIgnoreCase) })
                    if ($mods.Count -gt 0) { $liveUsers.Add("$($p.ProcessName):$($p.Id)") | Out-Null }
                } catch {
                    $scanErrors.Add("$($p.ProcessName):$($p.Id) :: " + $_.Exception.Message) | Out-Null
                }
            }
            $out.liveUsers = @($liveUsers)
            $out.processScanErrors = @($scanErrors)
            if ($liveUsers.Count -gt 0) { $out.blockedReason = 'live process references the owned path: ' + ($liveUsers -join ',') }
            elseif ($scanErrors.Count -gt 0) { $out.blockedReason = 'process scan incomplete (usage unknown), refusing to delete' }
        }
        if (-not $out.blockedReason -and $KeepTemp) { $out.blockedReason = 'KeepTemp requested' }
        if (-not $out.blockedReason) {
            Remove-Item -LiteralPath $path -Recurse -Force
            $out.removed = -not (Test-Path -LiteralPath $path)
            if (-not $out.removed) { $out.blockedReason = 'remove completed but the path still exists' }
        }
        # 6) 结束测量：blocked 时也必须报真实残留（测不到就报 unknown，绝不默认 0）
        if (Test-Path -LiteralPath $path) {
            $stat1 = Get-TreeStat $path
            if ($stat1.ok) {
                $out.bytesAfter = $stat1.bytes; $out.filesAfter = $stat1.files; $out.bytesAfterSource = 'measured'
                $out.residualPaths = @($path); $out.residualBytes = $stat1.bytes
            } else {
                $out.bytesAfterSource = 'unknown'
                $out.residualPaths = @($path)
                if (-not $out.blockedReason) { $out.blockedReason = 'post-delete measurement failed (residual size unknown)' }
            }
        } else {
            $out.bytesAfter = 0; $out.filesAfter = 0; $out.bytesAfterSource = 'measured'; $out.removed = $true
        }
    } catch {
        $out.blockedReason = 'cleanup error: ' + $_.Exception.Message
        $stat2 = Get-TreeStat $path
        if ($stat2.ok) {
            $out.bytesAfter = $stat2.bytes; $out.filesAfter = $stat2.files; $out.bytesAfterSource = 'measured'
            if ($stat2.files -gt 0) { $out.residualPaths = @($path); $out.residualBytes = $stat2.bytes }
        } else {
            $out.bytesAfterSource = 'unknown'; $out.residualPaths = @($path)
        }
    }
    return $out
}
function Get-IdentityDigest([string[]]$lines) {
    # 纯身份摘要：对"相对路径=SHA256"行做 SHA256，不再重新读盘（避免又开一个竞态窗口）。
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        return (($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes((@($lines | Sort-Object) -join "`n"))) |
                ForEach-Object { $_.ToString('x2') }) -join '')
    } finally { $sha.Dispose() }
}
function Get-SourceSetIdentity([string]$live) {
    # 一次全量采集：完整的 .cs 集合（相对路径 + SHA256 + 字节数，Ordinal 排序）+ 聚合身份摘要。
    # 读不到/枚举不到的文件一律进 unreadable（调用方据此 FAIL），绝不当作"没这个文件"。
    $items = [Collections.Generic.List[object]]::new()
    $unreadable = [Collections.Generic.List[string]]::new()
    $capturedUtc = (Get-Date).ToUniversalTime().ToString('o')
    foreach ($f in @(Get-ChildItem -LiteralPath $live -Recurse -File -Filter '*.cs' |
            Where-Object { $_.FullName -notmatch '\\(bin|obj|node_modules)\\' } | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($live.Length).TrimStart('\').Replace('\', '/')
        try {
            $items.Add([ordered]@{ relative = $rel; sha256 = (Get-Sha256 $f.FullName); bytes = $f.Length }) | Out-Null
        } catch {
            $unreadable.Add($rel + ' :: ' + $_.Exception.Message) | Out-Null
        }
    }
    $sorted = @($items | Sort-Object { [string]$_.relative })
    $lines = @($sorted | ForEach-Object { [string]$_.relative + '=' + [string]$_.sha256 })
    return [ordered]@{ live = $live; capturedUtc = $capturedUtc; files = $sorted.Count
        digest = (Get-IdentityDigest $lines); identities = @($lines); items = @($sorted)
        unreadable = @($unreadable) }
}
function New-FrozenSource([string]$root, [string]$LiveDirectory = $null, [scriptblock]$BetweenPasses = $null) {
    # 外部并发编辑会让"整棵真实源码树"的围栏必然漂移（I12 已如实记录过这种 FAIL，且不许关围栏刷绿）。
    # 冻结模式必须给出**经过验证的稳定捕获窗口**，而不是"逐文件即时哈希"：
    #   1) 第一遍全量采集 live 的完整 .cs 集合（相对路径 + SHA256）；
    #   2) 逐字节复制进本轮自有根（保留仓库相对布局 <root>/frozen-root/src/**.cs）；
    #   3) 第二遍全量采集同一 live 集合；
    #   4) 只有"集合完全相同（无新增/删除/改名）且每个文件 SHA256 相同，且每份副本与第一遍身份一致"
    #      才认定窗口稳定、快照有资格。任何变化/新增/删除/不可读 → stable=false（整轮 FAIL）。
    # 这正是修掉"live A→B→C→D 而快照复制成 A/D 却自称一致"的反例：两遍全量采集 + 逐文件副本核对
    # 之后，快照只可能是某个真实存在过的版本。
    $live = if ($LiveDirectory) { $LiveDirectory } else { $srcDirectory }
    $frozen = Join-Path $root 'frozen-root'
    $frozenSrc = Join-Path $frozen 'src'
    New-Item -ItemType Directory -Path $frozenSrc | Out-Null
    $first = Get-SourceSetIdentity $live
    $copyMismatch = [Collections.Generic.List[string]]::new()
    $copyErrors = [Collections.Generic.List[string]]::new()
    foreach ($item in @($first.items)) {
        $dest = Join-Path $frozenSrc ([string]$item.relative)
        $dir = [IO.Path]::GetDirectoryName($dest)
        if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir | Out-Null }
        try {
            Copy-Item -LiteralPath (Join-Path $live ([string]$item.relative)) -Destination $dest
            $copySha = Get-Sha256 $dest
            if ($copySha -ne [string]$item.sha256) {
                $copyMismatch.Add([string]$item.relative + ' (copy=' + $copySha + ' expected=' + [string]$item.sha256 + ')') | Out-Null
            }
        } catch {
            $copyErrors.Add([string]$item.relative + ' :: ' + $_.Exception.Message) | Out-Null
        }
    }
    if ($BetweenPasses) { & $BetweenPasses }
    $second = Get-SourceSetIdentity $live
    $firstByRel = @{}
    foreach ($i in @($first.items)) { $firstByRel[[string]$i.relative] = [string]$i.sha256 }
    $secondByRel = @{}
    foreach ($i in @($second.items)) { $secondByRel[[string]$i.relative] = [string]$i.sha256 }
    $added = [Collections.Generic.List[string]]::new()
    $removed = [Collections.Generic.List[string]]::new()
    $changed = [Collections.Generic.List[string]]::new()
    foreach ($rel in @($secondByRel.Keys)) {
        if (-not $firstByRel.ContainsKey($rel)) { $added.Add($rel) | Out-Null }
        elseif ($firstByRel[$rel] -ne $secondByRel[$rel]) { $changed.Add($rel + ' (first=' + $firstByRel[$rel] + ' second=' + $secondByRel[$rel] + ')') | Out-Null }
    }
    foreach ($rel in @($firstByRel.Keys)) { if (-not $secondByRel.ContainsKey($rel)) { $removed.Add($rel) | Out-Null } }
    $stable = (($first.unreadable.Count + $second.unreadable.Count + $added.Count + $removed.Count +
            $changed.Count + $copyMismatch.Count + $copyErrors.Count) -eq 0) -and ($first.files -gt 0)
    $copySet = Get-PathSetDigest @(Get-ChildItem -LiteralPath $frozenSrc -Recurse -File -Filter '*.cs' |
            ForEach-Object { $_.FullName })
    return [ordered]@{
        sourceDirectory = $live
        snapshotPath = $frozen
        files = $first.files
        digest = [string]$first.digest
        copySetDigest = $copySet.digest
        captureWindow = [ordered]@{
            rule = 'two full passes over the complete .cs set plus a per-file copy check; the snapshot only qualifies when both passes and every copy agree'
            startUtc = [string]$first.capturedUtc
            endUtc = [string]$second.capturedUtc
            firstPassFiles = $first.files; secondPassFiles = $second.files
            firstPassDigest = [string]$first.digest; secondPassDigest = [string]$second.digest
            stable = [bool]$stable
            added = @($added); removed = @($removed); changed = @($changed)
            unreadableFirst = @($first.unreadable); unreadableSecond = @($second.unreadable)
            copyMismatch = @($copyMismatch); copyErrors = @($copyErrors)
        }
        stable = [bool]$stable
        # 准确声明：只覆盖窗口内真正捕获到的那一版字节；窗口之后 live 可以继续变化，
        # 这不是对当前 HEAD 或"live 一直一致"的声明。
        claims = 'the frozen scan covers exactly the byte version captured during this verified stable window; live files may change after endUtc and this is not a claim about the current HEAD or continuous live equality'
        fileIdentities = @($first.identities)
    }
}
function New-SyntheticSourceMirror([string]$root) {
    # 只在本轮自有根里造合成镜像（绝不写真实 src）：并发/同尺寸/成员变动负控都在这里做。
    $mirror = Join-Path $root 'mirror'
    $src = Join-Path $mirror 'src'
    New-Item -ItemType Directory -Path $src | Out-Null
    [IO.File]::WriteAllText((Join-Path $src 'Alpha.cs'), "class Alpha { int a; }`n")
    [IO.File]::WriteAllText((Join-Path $src 'Beta.cs'), "class Beta { int b; }`n")
    [IO.File]::WriteAllText((Join-Path $src 'Gamma.cs'), "class Gamma { int g; }`n")
    return $mirror
}
function Get-LegacyInstantHashCapture([string]$live, [string]$root, [scriptblock]$OnBeforeCopy = $null) {
    # 红控：复刻 I13 的旧逻辑 —— 逐文件"复制后立刻与当时的 live 哈希比较"，没有两遍全量集合核对。
    # 只要在复制过程中改动 live 的其它文件，就能造出"从未在 live 存在过的混合快照"却仍然 identical=true。
    # 只读/复制普通文本文件，不执行任何东西。
    $frozenSrc = Join-Path $root 'legacy-frozen/src'
    New-Item -ItemType Directory -Path $frozenSrc -Force | Out-Null
    $mismatch = [Collections.Generic.List[string]]::new()
    $identities = [Collections.Generic.List[string]]::new()
    foreach ($f in @(Get-ChildItem -LiteralPath $live -Recurse -File -Filter '*.cs' | Sort-Object FullName)) {
        $rel = $f.FullName.Substring($live.Length).TrimStart('\').Replace('\', '/')
        if ($OnBeforeCopy) { & $OnBeforeCopy $rel }
        $dest = Join-Path $frozenSrc $rel
        Copy-Item -LiteralPath $f.FullName -Destination $dest -Force
        $liveSha = Get-Sha256 $f.FullName
        $copySha = Get-Sha256 $dest
        if ($liveSha -ne $copySha) { $mismatch.Add($rel) | Out-Null }
        $identities.Add($rel + '=' + $copySha) | Out-Null
    }
    return [ordered]@{ rule = 'legacy per-file instant hash, no two-pass set comparison'
        identical = ($mismatch.Count -eq 0); mismatched = @($mismatch); identities = @($identities) }
}
function Invoke-ExtraRootCleanup([Collections.Generic.List[string]]$failureSink) {
    # 本轮"额外自建根"（selftest 的 nonce / locked / unknown-child 探针）的唯一回收路径：
    # finally 与 selftest 共用它，任何提前抛出都不会让这些根变成无人认领的残留；
    # 收不掉就如实进 failureSink（整轮非 0），绝不静默丢掉。
    $records = [Collections.Generic.List[object]]::new()
    foreach ($extra in @($script:extraRoots)) {
        try {
            $rec = Remove-OwnedRoot -record $extra
            $records.Add([ordered]@{ path = [string]$extra.path; removed = [bool]$rec.removed
                bytesBefore = $rec.bytesBefore; filesBefore = $rec.filesBefore; bytesAfter = $rec.bytesAfter
                bytesAfterSource = $rec.bytesAfterSource; residualPaths = @($rec.residualPaths)
                blockedReason = $rec.blockedReason }) | Out-Null
            if (-not $rec.removed) {
                $failureSink.Add('EXTRA_ROOT_NOT_REMOVED: ' + [string]$extra.path + ' :: ' + [string]$rec.blockedReason) | Out-Null
            }
        } catch {
            $records.Add([ordered]@{ path = [string]$extra.path; removed = $false; bytesBefore = $null
                filesBefore = $null; bytesAfter = $null; bytesAfterSource = 'unknown'
                residualPaths = @(); blockedReason = 'cleanup threw: ' + $_.Exception.Message }) | Out-Null
            $failureSink.Add('EXTRA_ROOT_CLEANUP_THREW: ' + [string]$extra.path + ' :: ' + $_.Exception.Message) | Out-Null
        }
    }
    $script:extraRoots.Clear()
    return @($records)
}
function Get-RoundResultObject {
    $cleanup = if ($cleanupRecord) { $cleanupRecord } else { [ordered]@{ attempted = $false; removed = $false } }
    return [ordered]@{
        schema = 'issue14-mechanism-inventory-run-v1'
        invocationId = $invocationId
        label = $Label
        status = $script:status
        selfTest = [bool]$SafetySelfTest
        finishedAtUtc = (Get-Date).ToUniversalTime().ToString('o')
        checks = $checks
        failureCount = $failures.Count
        failures = @($failures)
        cases = @($cases)
        stepNotes = @($stepNotes)
        childRuns = @($childRuns)
        fence = [ordered]@{ before = $(if ($fenceBefore) { $fenceBefore.digest } else { $null })
            after = $(if ($fenceAfter) { $fenceAfter.digest } else { $null })
            files = $(if ($fenceBefore) { $fenceBefore.files } else { 0 })
            drift = @($fenceDrift) }
        cleanup = $cleanup
        extraRoots = $extraRootsField
        frozenInputs = $(if ($frozenSource) { $frozenSource } else { $null })
        realProduct = $(if ($real -and $real.catalog) { [ordered]@{
                catalogPath = $real.catalogPath; catalogSha256 = (Get-Sha256 $real.catalogPath)
                counts = $real.catalog.counts; statusCounts = $real.catalog.statusCounts
                matrixFileIntersection = $real.catalog.matrixFileIntersection
                caseResolution = $real.catalog.caseResolution; identityCheck = $real.catalog.identityCheck
                modelGaps = @($real.catalog.modelGaps); groupCoverage = $real.catalog.groupCoverage
                nativeIdentityRule = [string]$real.catalog.nativeIdentityRule
                unknownEntries = @($real.catalog.unknownEntries).Count
                limits = @($real.catalog.limits) } } else { $null })
        ownership = $(if ($script:ownership) { $script:ownership } else { [ordered]@{ intentRecorded = $false } })
        partialCreation = $(if ($script:partialCreation) { $script:partialCreation } else { $null })
        partial = $true
        denominatorKnown = $false
        notCompletion = $true
        identity = [ordered]@{
            runner = [ordered]@{ path = $PSCommandPath; sha256 = (Get-Sha256 $PSCommandPath) }
            tool = [ordered]@{ path = $toolPath; sha256 = (Get-Sha256 $toolPath) }
            fixtureExpected = [ordered]@{ path = (Join-Path $fixtureRoot 'expected.json'); sha256 = (Get-Sha256 (Join-Path $fixtureRoot 'expected.json')) }
            fixtureMatrix = [ordered]@{ path = (Join-Path $fixtureRoot 'matrix.json'); sha256 = (Get-Sha256 (Join-Path $fixtureRoot 'matrix.json')) }
            frozenMatrix = [ordered]@{ path = $matrixPath; sha256 = (Get-Sha256 $matrixPath) }
            nativeAssembly = [ordered]@{ path = $nativeAssembly; sha256 = (Get-Sha256 $nativeAssembly) }
            compiler = [ordered]@{ path = $cscPath; sha256 = (Get-Sha256 $cscPath) }
            powerShell = [ordered]@{ path = $selfPowerShell; sha256 = (Get-Sha256 $selfPowerShell) }
            cecil = [ordered]@{ path = $cecilPath; sha256 = $(if ($cecilPath) { Get-Sha256 $cecilPath } else { $null }) }
            roslyn = @($roslynDlls | ForEach-Object {
                    [ordered]@{ path = $_; sha256 = $(if (Test-Path -LiteralPath $_) { Get-Sha256 $_ } else { $null }) } })
            inputFenceCount = $(if ($fenceBefore) { $fenceBefore.files } else { 0 })
        }
        limits = @(
            'static Roslyn + Cecil inventory only; runtime registration, reflection and Unity asset data stay UNKNOWN',
            'no Unity, no native or Wwise method bodies, no game start, no deployment',
            'counts describe static evidence, not completion; partial and denominatorKnown=false are part of the result'
        )
    }
}
function Write-RoundResult([hashtable]$payload, [string]$path) {
    $json = $payload | ConvertTo-Json -Depth 12
    $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json + "`n")
    $resolved = [IO.Path]::GetFullPath($path)
    $parent = [IO.Path]::GetDirectoryName($resolved)
    if (-not (Test-Path -LiteralPath $parent)) { New-Item -ItemType Directory -Path $parent | Out-Null }
    $fs = [IO.File]::Open($resolved, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
    try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
    return [ordered]@{ path = $resolved; sha256 = (Get-Sha256 $resolved); bytes = (Get-Item -LiteralPath $resolved).Length }
}
function Test-WrittenResult([string]$path, [hashtable]$payload) {
    if (-not (Test-Path -LiteralPath $path)) { return 'result file missing after write' }
    $raw = Get-Content -LiteralPath $path -Raw
    if (-not $raw -or $raw.Length -eq 0) { return 'result file is empty' }
    try { $parsed = $raw | ConvertFrom-Json } catch { return 'result file is not valid json: ' + $_.Exception.Message }
    if ([string]$parsed.status -ne [string]$payload.status) { return "status mismatch: $($parsed.status) vs $($payload.status)" }
    if ([string]$parsed.invocationId -ne $invocationId) { return 'invocationId mismatch' }
    if ([int]$parsed.failureCount -ne [int]$payload.failureCount) { return 'failureCount mismatch' }
    if (@($parsed.failures).Count -ne @($payload.failures).Count) { return 'failures length mismatch' }
    return $null
}

# ------------------------------------------------------------------ 合成夹具原生程序集（私有编译，仅元数据）
function New-SyntheticNative([string]$root) {
    # 夹具原生程序集（全部走有界子进程助手 → 真实 PID/启动/退出码都进 childRuns）：
    #   1) FixtureNativeSecond.dll  参考程序集（含跨程序集基类 ChainRoot；I12 已移除假 System.Object 垫片）
    #   2) Assembly-CSharp.dll      主夹具（含 Example.Native / ChainDerived 等）
    #   3) Correct.Library.dll      Example.Base 的"正确"程序集（Derived 的 BaseType.Scope 指向它）
    #   4) Wrong.Library.dll        同全名 Example.Base、但程序集身份不同（顶替反例）
    #   5) Hidden.Library.dll       不被供给的程序集（让 Partial 的 base 链不完整）
    #   6) ScopeDerived.dll         Derived : Correct.Base、Partial : Hidden.HiddenBase
    # 编译都引用真实 mscorlib（默认 corlib），base 链的根以 BaseType 为空为准。
    $dll2 = Join-Path $root 'FixtureNativeSecond.dll'
    $src2 = Join-Path $fixtureRoot 'native/FixtureNativeSecond.cs'
    $run2 = Invoke-RecordedChild -name 'csc-reference-native' -file $cscPath -logPath (Join-Path $root 'csc-reference.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $dll2), $src2)
    Require-True ($run2.record.exited -and $run2.record.exitCode -eq 0) ("synthetic reference native compile failed: " + $run2.stdout)
    Require-True (Test-Path -LiteralPath $dll2) 'synthetic reference dll missing after compile'
    $dll = Join-Path $root 'Assembly-CSharp.dll'
    $src = Join-Path $fixtureRoot 'native/FixtureNative.cs'
    $run1 = Invoke-RecordedChild -name 'csc-main-native' -file $cscPath -logPath (Join-Path $root 'csc-main.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $dll), ('-r:' + $dll2), $src)
    Require-True ($run1.record.exited -and $run1.record.exitCode -eq 0) ("synthetic native compile failed: " + $run1.stdout)
    Require-True (Test-Path -LiteralPath $dll) 'synthetic native dll missing after compile'
    $correct = Join-Path $root 'Correct.Library.dll'
    $wrong = Join-Path $root 'Wrong.Library.dll'
    $hidden = Join-Path $root 'Hidden.Library.dll'
    $rc = Invoke-RecordedChild -name 'csc-scope-correct' -file $cscPath -logPath (Join-Path $root 'csc-scope-correct.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $correct), (Join-Path $fixtureRoot 'native/ScopeCorrectLibrary.cs'))
    Require-True ($rc.record.exited -and $rc.record.exitCode -eq 0) ("scope correct library compile failed: " + $rc.stdout)
    $rw = Invoke-RecordedChild -name 'csc-scope-wrong' -file $cscPath -logPath (Join-Path $root 'csc-scope-wrong.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $wrong), (Join-Path $fixtureRoot 'native/ScopeWrongLibrary.cs'))
    Require-True ($rw.record.exited -and $rw.record.exitCode -eq 0) ("scope wrong library compile failed: " + $rw.stdout)
    $rh = Invoke-RecordedChild -name 'csc-scope-hidden' -file $cscPath -logPath (Join-Path $root 'csc-scope-hidden.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $hidden), (Join-Path $fixtureRoot 'native/ScopeHiddenLibrary.cs'))
    Require-True ($rh.record.exited -and $rh.record.exitCode -eq 0) ("scope hidden library compile failed: " + $rh.stdout)
    $derived = Join-Path $root 'ScopeDerived.dll'
    # 派生程序集只引用"正确"程序集与"隐藏"程序集：Wrong.Library 只在判定期作为干扰项供给
    # （编译期同时引用两个同全名类型会 CS0433，那属于编译期歧义，不是我们要测的元数据 scope 语义）。
    $rd = Invoke-RecordedChild -name 'csc-scope-derived' -file $cscPath -logPath (Join-Path $root 'csc-scope-derived.log') `
        -arguments @('-nologo', '-codepage:65001', '-target:library', ('-out:' + $derived), ('-r:' + $correct), ('-r:' + $hidden), (Join-Path $fixtureRoot 'native/ScopeDerived.cs'))
    Require-True ($rd.record.exited -and $rd.record.exitCode -eq 0) ("scope derived compile failed: " + $rd.stdout)
    foreach ($p in @($correct, $wrong, $hidden, $derived)) { Require-True (Test-Path -LiteralPath $p) "scope fixture dll missing: $p" }
    return [ordered]@{ main = $dll; reference = $dll2; correct = $correct; wrong = $wrong; hidden = $hidden; derived = $derived }
}

function New-CecilSelfNameAssembly([string]$root) {
    # [control:native-scope-self-name] 用 Cecil 直接构造"同名 self-base"的元数据：
    # 旧算法把 base.FullName == 当前 FullName 当成"类型系统根"，于是对不存在的方法断言 NOT_FOUND；
    # 新算法必须按真实 scope/环判定链不完整 → UNKNOWN。只写元数据，不执行任何方法体。
    # 说明（诚实边界）：Cecil 在写盘时会把同名 base 归一成本模块引用（scope=ModuleDefinition），
    # 因此本控制证明的是"同名 self-base 不是根"这条规则本身，不宣称它是跨程序集 scope 场景
    # （跨程序集 scope 由 Correct/Wrong/Hidden 三个程序集的正负控覆盖）。
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    $path = Join-Path $root 'SelfRef.Library.dll'
    $nameDef = [Mono.Cecil.AssemblyNameDefinition]::new('SelfRef.Library', [Version]'1.0.0.0')
    $asm = [Mono.Cecil.AssemblyDefinition]::CreateAssembly($nameDef, 'SelfRef.Library.dll', [Mono.Cecil.ModuleKind]::Dll)
    $mod = $asm.MainModule
    $attrs = [Mono.Cecil.TypeAttributes]::Public -bor [Mono.Cecil.TypeAttributes]::Abstract -bor [Mono.Cecil.TypeAttributes]::BeforeFieldInit
    $td = [Mono.Cecil.TypeDefinition]::new('Example', 'SelfRef', $attrs, $mod.TypeSystem.Object)
    $mod.Types.Add($td)
    $mattrs = [Mono.Cecil.MethodAttributes]::Public -bor [Mono.Cecil.MethodAttributes]::Abstract -bor [Mono.Cecil.MethodAttributes]::Virtual
    $mi = [Mono.Cecil.MethodDefinition]::new('Other', $mattrs, $mod.TypeSystem.Void)
    $td.Methods.Add($mi)
    # BaseType 指向**另一个程序集**里的同名类型（Missing.Library 不会被供给）
    $scope = [Mono.Cecil.AssemblyNameReference]::new('Missing.Library', [Version]'1.0.0.0')
    $tr = [Mono.Cecil.TypeReference]::new('Example', 'SelfRef', $mod, $scope)
    $td.BaseType = $tr
    $asm.Write($path)
    $asm.Dispose()
    Require-True (Test-Path -LiteralPath $path) 'the Cecil self-name control assembly was not written'
    return $path
}

function Get-LegacyProbeDecision([string]$assemblyPath, [string]$referencePath, [string]$typeText, [string]$method, [int]$arity) {
    # 红控探针：上一版（I9，blob 59DA0232…）算法的忠实复刻——
    #   Find-NativeType：完全限定名精确匹配，否则回退到"叶名/后缀"匹配（误绑来源）；
    #   Resolve-NativeMethod：只按 arity 取第一个匹配方法，忽略参数类型（歧义来源）。
    # 只读 Cecil 元数据；不执行任何方法体。
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    $paths = @($assemblyPath); if ($referencePath) { $paths += $referencePath }
    $types = [Collections.Generic.List[object]]::new()
    foreach ($p in $paths) {
        $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($p)
        foreach ($t in @($asm.MainModule.Types)) {
            if ($t.FullName -ne '<Module>') { $types.Add([ordered]@{ asm = [IO.Path]::GetFileName($p); type = $t }) | Out-Null }
        }
    }
    $cand = @($types | Where-Object { $_.type.FullName -eq $typeText })
    $rule = 'exact full name'
    if ($cand.Count -eq 0) {
        # 旧行为：带点号时取最后一段当简单名，再按叶名回退（这正是 WrongNamespace.Native 被误绑的原因）
        $leaf = @($typeText.Split('.'))[-1]
        $cand = @($types | Where-Object { $_.type.Name -eq $leaf -or $_.type.FullName.EndsWith('.' + $typeText) })
        $rule = 'leaf/suffix fallback'
    }
    if ($cand.Count -eq 0) { return [ordered]@{ status = 'NOT_FOUND'; rule = $rule; candidateCount = 0; picked = $null } }
    $methods = [Collections.Generic.List[object]]::new()
    foreach ($c in $cand) {
        foreach ($mm in @($c.type.Methods)) {
            if ($mm.Name -eq $method -and @($mm.Parameters).Count -eq $arity) {
                $methods.Add([ordered]@{ asm = $c.asm; type = $c.type.FullName; method = $mm.Name }) | Out-Null
            }
        }
    }
    if ($methods.Count -eq 0) { return [ordered]@{ status = 'NOT_FOUND'; rule = $rule; candidateCount = 0; picked = $null } }
    return [ordered]@{ status = 'BOUND_NATIVE'; rule = $rule + ' + first same-arity method'; candidateCount = $methods.Count
        picked = ([string]$methods[0].asm + '::' + [string]$methods[0].type + '::' + [string]$methods[0].method) }
}

function Get-AssemblyMvid([string]$path) {
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    return [string]([Mono.Cecil.AssemblyDefinition]::ReadAssembly($path).MainModule.Mvid.ToString())
}

function Get-LegacyCaseProbe([string]$assemblyPath, [string]$referencePath, [string]$typeText, [string]$method) {
    # 红控：复刻 I10 的缺陷机制 —— 默认 PowerShell Hashtable（忽略大小写）+ -eq 字符串比较。
    # 同一份元数据上，example.Native / hit 会被误绑到 Example.Native::Hit。
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    $types = @{}                     # 故意用默认（OrdinalIgnoreCase）表
    $methodsByType = @{}
    foreach ($p in @($assemblyPath, $referencePath)) {
        if (-not $p) { continue }
        $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($p)
        foreach ($t in @($asm.MainModule.Types)) {
            if ($t.FullName -eq '<Module>') { continue }
            $types[$t.FullName] = $t
            $ms = @{}
            foreach ($mm in @($t.Methods)) { $ms[$mm.Name] = $mm }
            $methodsByType[$t.FullName] = $ms
        }
    }
    if (-not $types.ContainsKey($typeText)) { return [ordered]@{ status = 'NOT_FOUND'; picked = $null; caseInsensitiveTable = $true } }
    $hitType = $types[$typeText]
    $ms = $methodsByType[$hitType.FullName]
    if (-not $ms.ContainsKey($method)) { return [ordered]@{ status = 'NOT_FOUND'; picked = $null; caseInsensitiveTable = $true } }
    $hitMethod = $ms[$method]
    return [ordered]@{ status = 'BOUND_NATIVE'; caseInsensitiveTable = $true
        requestedType = $typeText; requestedMethod = $method
        picked = ([string]$hitType.FullName + '::' + [string]$hitMethod.Name)
        pickedParameterCount = @($hitMethod.Parameters).Count }
}

function Get-LegacyTypeArrayProbe([string]$argumentText) {
    # 红控：复刻 I12 之前的 `Get-TypeArraySpec` —— `new Type[...]` 只要没有 initializer 就一律当
    # literal-array 且参数个数 = 0（不看 rank、不看长度表达式、不看元素）。于是 `new Type[1]`
    # 和 `new Type[Length()]` 会被当成"空签名"，把 ShapeUnknownSize 误绑到 0 参重载。
    # 这是纯字符串规则复刻，不读元数据、不执行任何方法体。
    $text = [string]$argumentText
    if ($text -match '^\s*new\s+Type\s*\[') {
        $hasInitializer = $text -match '\{\s*[^}]*\}'
        if (-not $hasInitializer) {
            return [ordered]@{ rule = 'legacy-no-initializer-means-zero-parameters'; mode = 'literal-array'
                parameterCount = 0; guessed = $true }
        }
        return [ordered]@{ rule = 'legacy-initializer-counted'; mode = 'literal-array'
            parameterCount = @([regex]::Matches($text, ',')).Count + 1; guessed = $true }
    }
    if ($text -match 'Type\.EmptyTypes') {
        return [ordered]@{ rule = 'legacy-empty-types'; mode = 'empty'; parameterCount = 0; guessed = $false }
    }
    return [ordered]@{ rule = 'legacy-unrecognised-shape'; mode = 'unknown'; parameterCount = $null; guessed = $true }
}

function Get-LegacyCalleeProbe([string]$calleeText) {
    # 红控：复刻 I12 之前的 `Get-TargetCall` —— 正则 `'AccessTools\.Method$'` 没有首边界、且 PowerShell
    # 的 -match 默认忽略大小写。于是 NotAccessTools.Method / accesstools.method /
    # SomeHelper.AccessTools.Method 都会被当成已知 API（并进一步精确绑定到 Example.Native::Nada）。
    # 纯字符串规则复刻，不读元数据、不执行任何方法体。
    $text = [string]$calleeText
    $recognized = [bool]($text -match 'AccessTools\.Method$')
    return [ordered]@{ rule = 'legacy-unbounded-case-insensitive-regex'; apiRecognized = $recognized
        memberNameOrdinal = [bool]($text -match '\.Method$') }
}

function Get-LegacySelfNameProbe([string]$assemblyPath, [string]$typeText, [string]$method) {
    # 红控：复刻 I11 的"同名 self-base 当类型系统根"规则（`base.FullName == cur.FullName` → 正常终点），
    # 于是对一个根本不存在的方法断言 NOT_FOUND_IN_METADATA。新算法必须按真实 scope/环判为不完整 → UNKNOWN。
    # 只读 Cecil 元数据；不执行任何方法体。
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($assemblyPath)
    $t = $asm.MainModule.GetType($typeText)
    if ($null -eq $t) { $asm.Dispose(); return [ordered]@{ status = 'TYPE_MISSING'; selfRule = $false; baseName = $null; scopeKind = $null } }
    $baseName = if ($t.BaseType) { [string]$t.BaseType.FullName } else { $null }
    $scopeKind = if ($t.BaseType) { $t.BaseType.Scope.GetType().Name } else { $null }
    $hasMethod = @($t.Methods | Where-Object { $_.Name -eq $method }).Count -gt 0
    $selfRule = ($null -ne $baseName) -and ($baseName -eq [string]$t.FullName)
    $status = if ($hasMethod) { 'BOUND_NATIVE' } elseif ($selfRule) { 'NOT_FOUND_IN_METADATA' } else { 'UNKNOWN' }
    $asm.Dispose()
    return [ordered]@{ status = $status; selfRule = $selfRule; baseName = $baseName; scopeKind = $scopeKind
        rule = 'base.FullName == current FullName treated as the type-system root' }
}

function Get-LegacyScopeProbe([string]$derivedPath, [string[]]$referencePaths, [string]$typeText, [string]$method) {
    # 红控：忠实复刻 I11 工具（B73C5761…）的缺陷机制 —— 索引只留 BaseType.FullName，
    # 解析时在所有已供给程序集里按类型名挑选。于是 BaseType.Scope 指向 Correct.Library 的类型，
    # 只要 Wrong.Library 里有同全名类型，就会被它顶替（主审 I11 原文反例）。
    # 只读 Cecil 元数据；不执行任何方法体。
    if (-not ('Mono.Cecil.AssemblyDefinition' -as [type])) { Add-Type -Path $cecilPath }
    $byFull = [Collections.Hashtable]::new([StringComparer]::Ordinal)
    $asmSha = [Collections.Hashtable]::new([StringComparer]::Ordinal)
    foreach ($p in @(@($derivedPath) + @($referencePaths))) {
        if (-not $p) { continue }
        $asm = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($p)
        $sha = (Get-FileHash -LiteralPath $p -Algorithm SHA256).Hash
        foreach ($t in @($asm.MainModule.Types)) {
            if ($t.FullName -eq '<Module>') { continue }
            if (-not $byFull.ContainsKey($t.FullName)) { $byFull[$t.FullName] = $t; $asmSha[$t.FullName] = $sha }
        }
    }
    $cur = $byFull[$typeText]
    if ($null -eq $cur) { return [ordered]@{ status = 'NOT_FOUND'; rule = 'type not indexed'; depth = $null; picked = $null; pickedSha = $null } }
    $depth = 0
    while ($cur -and $depth -le 12) {
        foreach ($m in @($cur.Methods)) {
            if ($m.Name -eq $method) {
                return [ordered]@{ status = $(if ($depth -eq 0) { 'BOUND_NATIVE' } else { 'BOUND_NATIVE_INHERITED' })
                    rule = 'base chain followed by FullName only (AssemblyReference scope ignored)'
                    depth = $depth; picked = [string]$cur.FullName; pickedSha = [string]$asmSha[$cur.FullName] }
            }
        }
        if (-not $cur.BaseType) { break }
        $baseName = [string]$cur.BaseType.FullName
        if (-not $byFull.ContainsKey($baseName)) { break }
        $cur = $byFull[$baseName]; $depth++
    }
    return [ordered]@{ status = 'NOT_FOUND'; rule = 'base chain followed by FullName only (AssemblyReference scope ignored)'; depth = $depth; picked = $null; pickedSha = $null }
}

# ================================================================== 主流程
try {
    $owned = New-OwnedRoot -requested $OutputRoot
    $stepNotes.Add("owned root: $($owned.path)") | Out-Null
    $stepNotes.Add("ancestor reparse hits: $(@($owned.ancestorReparse).Count)") | Out-Null

    if ($FrozenProbe) {
        # 最小针对性控：只在合成镜像上验证"稳定捕获窗口"判定与旧单遍逻辑的差别（不写真实 src、不跑工具/编译器）。
        $probeRoot = New-OwnedRoot -requested $null
        $script:extraRoots.Add($probeRoot) | Out-Null
        $mirror = New-SyntheticSourceMirror $probeRoot.path
        $mirrorSrc = Join-Path $mirror 'src'
        $alpha = Join-Path $mirrorSrc 'Alpha.cs'
        $beta = Join-Path $mirrorSrc 'Beta.cs'
        $gamma = Join-Path $mirrorSrc 'Gamma.cs'
        Assert-Check 'frozen-probe-quiet-mirror-is-stable' {
            $quiet = New-FrozenSource -root (Join-Path $probeRoot.path 'quiet') -LiveDirectory $mirrorSrc
            Require-True ([bool]$quiet.stable) ('a quiet mirror must qualify: ' + ((@($quiet.captureWindow.changed) + @($quiet.captureWindow.added) + @($quiet.captureWindow.removed)) -join ','))
            Require-True ([int]$quiet.files -eq 3) "the mirror must expose 3 files, got $($quiet.files)"
            Require-True ([string]$quiet.captureWindow.firstPassDigest -eq [string]$quiet.captureWindow.secondPassDigest) 'both passes must agree on a quiet mirror'
            Require-True ([string]$quiet.digest.Length -gt 0 -and [string]$quiet.copySetDigest.Length -gt 0) 'both digests must be recorded'
            Require-True ([string]$quiet.claims -match 'not a claim about the current HEAD') 'the claim must stay accurate'
            Require-True ([string]$quiet.captureWindow.startUtc.Length -gt 0 -and [string]$quiet.captureWindow.endUtc.Length -gt 0) 'the capture window must record both ends'
        }
        Assert-Check 'frozen-probe-concurrent-write-is-refused' {
            $r = New-FrozenSource -root (Join-Path $probeRoot.path 'w1') -LiveDirectory $mirrorSrc -BetweenPasses {
                [IO.File]::WriteAllText($beta, "class Beta { int b2; }`n")
            }
            Require-True (-not [bool]$r.stable) 'a file written during the window must not qualify'
            Require-True ((@($r.captureWindow.changed) -join ',') -match 'Beta.cs') ('the changed file must be named: ' + (@($r.captureWindow.changed) -join ','))
        }
        Assert-Check 'frozen-probe-same-size-different-bytes-is-refused' {
            $before = (Get-Item -LiteralPath $alpha).Length
            $r = New-FrozenSource -root (Join-Path $probeRoot.path 'w2') -LiveDirectory $mirrorSrc -BetweenPasses {
                # 同尺寸改字节：长度不变，只有 SHA256 能发现
                [IO.File]::WriteAllText($alpha, "class Alpha { int z; }`n")
            }
            $after = (Get-Item -LiteralPath $alpha).Length
            Require-True ($before -eq $after) "the same-size control must keep the length: $before vs $after"
            Require-True (-not [bool]$r.stable) 'a same-size byte change must not qualify'
            Require-True ((@($r.captureWindow.changed) -join ',') -match 'Alpha.cs') 'the same-size change must be named'
            [IO.File]::WriteAllText($alpha, "class Alpha { int a; }`n")
        }
        Assert-Check 'frozen-probe-member-change-is-refused' {
            $r = New-FrozenSource -root (Join-Path $probeRoot.path 'w3') -LiveDirectory $mirrorSrc -BetweenPasses {
                # 只改成员名（长度不变）：同样必须被 SHA256 抓住
                [IO.File]::WriteAllText($gamma, "class Gamma { int h; }`n")
            }
            Require-True (-not [bool]$r.stable) 'a member rename during the window must not qualify'
            Require-True ((@($r.captureWindow.changed) -join ',') -match 'Gamma.cs') 'the member change must be named'
            [IO.File]::WriteAllText($gamma, "class Gamma { int g; }`n")
        }
        Assert-Check 'frozen-probe-added-file-is-refused' {
            $r = New-FrozenSource -root (Join-Path $probeRoot.path 'w4') -LiveDirectory $mirrorSrc -BetweenPasses {
                [IO.File]::WriteAllText((Join-Path $mirrorSrc 'Delta.cs'), "class Delta { int d; }`n")
            }
            Require-True (-not [bool]$r.stable) 'a file added during the window must not qualify'
            Require-True ((@($r.captureWindow.added) -join ',') -match 'Delta.cs') ('the added file must be named: ' + (@($r.captureWindow.added) -join ','))
            Remove-Item -LiteralPath (Join-Path $mirrorSrc 'Delta.cs') -Force
        }
        Assert-Check 'frozen-probe-removed-file-is-refused' {
            $r = New-FrozenSource -root (Join-Path $probeRoot.path 'w5') -LiveDirectory $mirrorSrc -BetweenPasses {
                Remove-Item -LiteralPath $gamma -Force
            }
            Require-True (-not [bool]$r.stable) 'a file removed during the window must not qualify'
            Require-True ((@($r.captureWindow.removed) -join ',') -match 'Gamma.cs') ('the removed file must be named: ' + (@($r.captureWindow.removed) -join ','))
            [IO.File]::WriteAllText($gamma, "class Gamma { int g; }`n")
        }
        Assert-Check 'frozen-probe-legacy-single-pass-accepts-a-mix-that-never-existed' {
            # 主审原文反例：live A/B → C/B → C/D，而快照复制成 A/D（从未在 live 存在过），旧逻辑仍报 identical=true。
            $one = Join-Path $mirrorSrc 'One.cs'
            $two = Join-Path $mirrorSrc 'Two.cs'
            [IO.File]::WriteAllText($one, "class One { int a; }`n")   # A
            [IO.File]::WriteAllText($two, "class Two { int b; }`n")   # B
            $legacy = Get-LegacyInstantHashCapture -live $mirrorSrc -root (Join-Path $probeRoot.path 'legacy') -OnBeforeCopy {
                param($rel)
                # One.cs 已经复制完（那一刻 live=A，逐文件比较通过）；此刻把 live 推成 C/D，
                # 于是 Two.cs 复制到的是 D —— 快照 A/D 从未在 live 存在过。
                if ($rel -eq 'Two.cs') {
                    [IO.File]::WriteAllText($one, "class One { int c; }`n")
                    [IO.File]::WriteAllText($two, "class Two { int d; }`n")
                }
            }
            Require-True ([bool]$legacy.identical) 'the legacy per-file rule must report identical for the mixed snapshot (that is exactly the defect)'
            $legacyOne = Join-Path $probeRoot.path 'legacy/legacy-frozen/src/One.cs'
            $legacyTwo = Join-Path $probeRoot.path 'legacy/legacy-frozen/src/Two.cs'
            Require-True ((Get-Sha256 $legacyOne) -ne (Get-Sha256 $one)) 'the legacy snapshot must hold the stale A while live holds C'
            Require-True ((Get-Sha256 $legacyTwo) -eq (Get-Sha256 $two)) 'the second legacy copy matches live, which is why per-file checks passed'
            $stepNotes.Add("legacy mixed snapshot accepted: One copy=" + (Get-Sha256 $legacyOne).Substring(0, 12) + " live=" + (Get-Sha256 $one).Substring(0, 12)) | Out-Null
            # 同一份扰动交给新的两遍全量采集：必须判为不稳定
            [IO.File]::WriteAllText($one, "class One { int a; }`n")
            [IO.File]::WriteAllText($two, "class Two { int b; }`n")
            $fixed = New-FrozenSource -root (Join-Path $probeRoot.path 'fixed') -LiveDirectory $mirrorSrc -BetweenPasses {
                [IO.File]::WriteAllText($one, "class One { int c; }`n")
                [IO.File]::WriteAllText($two, "class Two { int d; }`n")
            }
            Require-True (-not [bool]$fixed.stable) 'the two-pass capture must refuse the same churn the legacy rule accepted'
            Require-True ((@($fixed.captureWindow.changed) -join ',') -match 'One.cs' -and (@($fixed.captureWindow.changed) -join ',') -match 'Two.cs') ('both changed files must be named: ' + (@($fixed.captureWindow.changed) -join ','))
            Remove-Item -LiteralPath $one -Force
            Remove-Item -LiteralPath $two -Force
        }
        $stepNotes.Add('frozen capture probes executed') | Out-Null
    }

    if ($SafetySelfTest) {
        # ---- 控制 1：已存在的输出根必须被拒，且内容原样存活
        $existing = Join-Path $owned.path 'existing-root'
        New-Item -ItemType Directory -Path $existing | Out-Null
        $victim = Join-Path $existing 'victim.txt'
        [IO.File]::WriteAllText($victim, 'must survive')
        $victimSha = Get-Sha256 $victim
        $refused = $false; $refuseMessage = $null
        try { $null = New-OwnedRoot -requested $existing } catch { $refused = $true; $refuseMessage = $_.Exception.Message }
        Assert-Check 'selftest-existing-output-root-refused' {
            Require-True $refused 'existing root was not refused'
            Require-True (Test-Path -LiteralPath $victim) 'victim file disappeared'
            Require-True ((Get-Sha256 $victim) -eq $victimSha) 'victim content changed'
        }
        # ---- 控制 2：nonce 不匹配时清理必须拒绝（必须真的打到 nonce 门禁）
        # 旧写法把探针根建在 owned 下，先被"非 TEMP 直接子目录"拒绝，根本没走到 nonce 检查。
        # 现在用本轮合法直接根，只篡改 nonce，并断言拒绝原因就是 nonce 门禁。
        $nonceProbe = New-OwnedRoot -requested $null
        $script:extraRoots.Add($nonceProbe) | Out-Null
        [IO.File]::WriteAllText((Join-Path $nonceProbe.path 'keep.txt'), 'keep')
        $tampered = [ordered]@{ path = $nonceProbe.path; nonce = 'not-the-nonce'; ownerPath = $nonceProbe.ownerPath }
        $refusedCleanup = Remove-OwnedRoot -record $tampered
        Assert-Check 'selftest-nonce-mismatch-refused' {
            Require-True (-not $refusedCleanup.removed) 'cleanup removed a root without matching nonce'
            Require-True ([bool]$refusedCleanup.directTempChild) 'this control must reach the nonce gate, not be refused as a nested path'
            Require-True ([string]$refusedCleanup.blockedReason -match 'nonce') "the refusal must come from the nonce gate, got '$($refusedCleanup.blockedReason)'"
            Require-True (Test-Path -LiteralPath (Join-Path $nonceProbe.path 'keep.txt')) 'the probe file disappeared'
            # 去 nonce 门禁会被抓：同一记录只把 nonce 换回正确值就必须可回收（唯一差别只有 nonce）
            $reclaimed = Remove-OwnedRoot -record $nonceProbe
            Require-True ([bool]$reclaimed.removed) ('the same root must be reclaimable with the correct nonce, otherwise this control proves nothing: ' + $reclaimed.blockedReason)
            for ($i = $script:extraRoots.Count - 1; $i -ge 0; $i--) {
                if ([string]$script:extraRoots[$i].path -eq [string]$nonceProbe.path) { $script:extraRoots.RemoveAt($i) }
            }
        }
        # ---- 控制 3：结果文件一次写、不得覆盖
        $target = Join-Path $owned.path 'once.json'
        $payload1 = [ordered]@{ schema = 'selftest'; status = 'PASS'; invocationId = $invocationId; failureCount = 0; failures = @() }
        $first = Write-RoundResult -payload $payload1 -path $target
        $firstSha = $first.sha256
        $overwriteRefused = $false
        try { $null = Write-RoundResult -payload $payload1 -path $target } catch { $overwriteRefused = $true }
        Assert-Check 'selftest-result-write-once' {
            Require-True $overwriteRefused 'second write to the same result path was allowed'
            Require-True ((Get-Sha256 $target) -eq $firstSha) 'first result was overwritten'
        }
        # ---- 控制 4：结果读回校验能发现不一致
        $badPayload = [ordered]@{ schema = 'selftest'; status = 'BLOCKED'; invocationId = $invocationId; failureCount = 1; failures = @('x') }
        $verifyError = Test-WrittenResult -path $target -payload $badPayload
        Assert-Check 'selftest-result-verify-detects-divergence' {
            Require-True ($null -ne $verifyError) 'verifier accepted a divergent result'
            Require-True ($verifyError -match 'status mismatch') "unexpected verifier message: $verifyError"
        }
        # ---- 控制 5：非 Temp 直接子目录一律拒删；活跃句柄下的清理必须拒绝并留真实残留
        $nested = Join-Path $owned.path 'locked'
        New-Item -ItemType Directory -Path $nested | Out-Null
        [IO.File]::WriteAllText((Join-Path $nested 'held.txt'), 'held')
        $nestedCleanup = Remove-OwnedRoot -record ([ordered]@{ path = $nested; nonce = 'nested-nonce' })
        Assert-Check 'selftest-nested-root-refused' {
            Require-True (-not $nestedCleanup.removed) 'a nested (non-TEMP-child) path was deleted'
            Require-True (Test-Path -LiteralPath $nested) 'the nested path disappeared although deletion must be refused'
            Require-True ([string]$nestedCleanup.directTempChild -eq 'False') 'the record must state the path is not a TEMP child'
            Require-True ((Get-TreeStat $nested).files -ge 1) 'nested residual was not measured'
        }
        # ---- 控制 5：活跃句柄下的清理必须拒绝并留真实残留
        # 本轮自建根必须走 New-OwnedRoot（生成前登记归属 + 真 nonce），并在 finally 里独立收尾。
        $locked = New-OwnedRoot -requested $null
        $script:extraRoots.Add($locked) | Out-Null
        $lockedFile = Join-Path $locked.path 'held.txt'
        [IO.File]::WriteAllText($lockedFile, 'held')
        $hold = [IO.File]::Open($lockedFile, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
        try {
            $lockedCleanup = Remove-OwnedRoot -record $locked
            Assert-Check 'selftest-cleanup-blocked-recorded' {
                Require-True (Test-Path -LiteralPath $locked.path) 'locked tree was removed despite open handle'
                Require-True ($lockedCleanup.bytesBefore -gt 0) 'bytesBefore was not recorded'
                Require-True (-not $lockedCleanup.removed) 'cleanup claimed removal while the handle was open'
                Require-True ([int64]$lockedCleanup.bytesAfter -gt 0) 'residual bytesAfter must be the measured residual, not 0'
                Require-True ([string]$lockedCleanup.bytesAfterSource -eq 'measured') 'blocked cleanup must measure the residual'
                Require-True ($lockedCleanup.residualPaths.Count -ge 1) 'blocked cleanup must name the residual path'
            }
        } finally { $hold.Dispose() }
        # ---- 控制 6：句柄释放后可回收，且记录前后字节
        $afterRelease = Remove-OwnedRoot -record $locked
        Assert-Check 'selftest-blocked-root-removable-after-release' {
            Require-True $afterRelease.removed ('locked root still present after release: ' + $afterRelease.blockedReason)
            Require-True ($afterRelease.bytesBefore -ge $afterRelease.bytesAfter) 'byte accounting regressed'
            for ($i = $script:extraRoots.Count - 1; $i -ge 0; $i--) {
                if ([string]$script:extraRoots[$i].path -eq [string]$locked.path) { $script:extraRoots.RemoveAt($i) }
            }
        }
        # ---- 控制 7：输入围栏能真的发现漂移，也能在内容不变时保持稳定
        $fenceA = Join-Path $owned.path 'fence-a.txt'
        $fenceB = Join-Path $owned.path 'fence-b.txt'
        [IO.File]::WriteAllText($fenceA, 'fence-one')
        [IO.File]::WriteAllText($fenceB, 'fence-two')
        $fenceBeforeProbe = Get-PathSetDigest @($fenceA, $fenceB)
        [IO.File]::WriteAllText($fenceB, 'fence-two-changed')
        $fenceAfterProbe = Get-PathSetDigest @($fenceA, $fenceB)
        $probeDrift = @(Get-FenceDrift $fenceBeforeProbe $fenceAfterProbe)
        [IO.File]::WriteAllText($fenceB, 'fence-two')
        $fenceRestored = Get-PathSetDigest @($fenceA, $fenceB)
        Assert-Check 'selftest-fence-detects-drift' {
            Require-True ($fenceBeforeProbe.digest -ne $fenceAfterProbe.digest) 'fence digest did not change when an input changed'
            Require-True ($probeDrift.Count -eq 1) "fence drift entries: $($probeDrift.Count)"
            Require-True (([string]$probeDrift[0]) -match 'changed') 'fence drift must name a changed input'
            Require-True ($fenceRestored.digest -eq $fenceBeforeProbe.digest) 'fence digest must be stable for identical content'
        }
        Assert-Check 'selftest-child-wait-is-bounded' {
            # 有界子进程：故意起一个 30s 的睡眠，1.5s 界到就 Kill，并把真实终态记下来
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $bounded = Invoke-RecordedChild -name 'selftest-sleeper' -file $selfPowerShell -timeoutMs 1500 `
                -logPath (Join-Path $owned.path 'selftest-sleeper.log') -arguments @('-NoProfile', '-Command', 'Start-Sleep -Seconds 30')
            $sw.Stop()
            Require-True ([bool]$bounded.record.registered -and [int]$bounded.record.pid -gt 0) 'the bounded child was not registered with a real pid'
            Require-True ([bool]$bounded.record.timedOut) 'the bounded child did not report the timeout'
            Require-True ([bool]$bounded.record.killAttempted) 'the bounded child did not attempt a bounded kill'
            Require-True ([bool]$bounded.record.killed) 'the bounded child was not confirmed killed'
            Require-True ([bool]$bounded.record.exited) 'the bounded child has no terminal state after the kill'
            Require-True ($sw.ElapsedMilliseconds -lt 30000) "the bounded wait did not bound: $($sw.ElapsedMilliseconds)ms"
            $stepNotes.Add("bounded child: pid=$($bounded.record.pid) timedOut=$($bounded.record.timedOut) killed=$($bounded.record.killed) waitedMs=$($bounded.record.waitedMs)") | Out-Null
        }
        Assert-Check 'selftest-cleanup-refuses-unknown-child-state' {
            # 未登记 pid / 终态未知的 child 必须拒删，且记录原因
            # 探针根同样走 New-OwnedRoot（生成前归属登记 + 真 nonce），并由 finally 独立兜底收尾。
            $probe = New-OwnedRoot -requested $null
            $script:extraRoots.Add($probe) | Out-Null
            $childRuns.Add([ordered]@{ name = 'selftest-unregistered'; pid = $null; registered = $false; exited = $false
                exitCode = $null; timedOut = $false; killAttempted = $false; killed = $false }) | Out-Null
            $refused = Remove-OwnedRoot -record $probe
            Require-True (-not $refused.removed) 'cleanup deleted a root while a registered child had no known terminal state'
            Require-True (Test-Path -LiteralPath $probe.path) 'the probe root disappeared although deletion must be refused'
            Require-True ([string]$refused.blockedReason -match 'terminal state') "unexpected blocked reason: $($refused.blockedReason)"
            Require-True ([int64]$refused.bytesAfter -gt 0) 'a refused cleanup must still measure the residual'
            # 清掉探针 child 记录后，本轮自建根必须可回收（否则会污染本轮清理）
            $childRuns.RemoveAt($childRuns.Count - 1)
            $reclaimed = Remove-OwnedRoot -record $probe
            Require-True ([bool]$reclaimed.removed) ('the probe root must be reclaimable once the unknown child is gone: ' + $reclaimed.blockedReason)
            for ($i = $script:extraRoots.Count - 1; $i -ge 0; $i--) {
                if ([string]$script:extraRoots[$i].path -eq [string]$probe.path) { $script:extraRoots.RemoveAt($i) }
            }
        }
        Assert-Check 'selftest-extra-roots-are-reclaimed' {
            # 与 finally 共用同一条回收路径：本轮额外根必须被真的收掉、登记进记录、且不误报失败。
            $extra = New-OwnedRoot -requested $null
            $script:extraRoots.Add($extra) | Out-Null
            [IO.File]::WriteAllText((Join-Path $extra.path 'payload.txt'), 'payload')
            $sink = [Collections.Generic.List[string]]::new()
            $records = @(Invoke-ExtraRootCleanup $sink)
            Require-True ($records.Count -eq 1) "the shared cleanup must report one extra root, got $($records.Count)"
            Require-True ([bool]$records[0].removed) ('the shared cleanup must reclaim a healthy extra root: ' + [string]$records[0].blockedReason)
            Require-True (-not (Test-Path -LiteralPath $extra.path)) 'the extra root survived the shared cleanup'
            Require-True ($sink.Count -eq 0) ('a healthy reclaim must not record a failure: ' + ($sink -join '; '))
            Require-True ($script:extraRoots.Count -eq 0) 'the shared cleanup must clear the registry'
        }
        Assert-Check 'selftest-extra-root-failure-is-recorded' {
            # 收不掉的额外根必须如实记成失败（而不是被 finally 静默丢掉），释放后同一条路径必须能收掉。
            $extra = New-OwnedRoot -requested $null
            $script:extraRoots.Add($extra) | Out-Null
            $held = Join-Path $extra.path 'held.txt'
            [IO.File]::WriteAllText($held, 'held')
            $hold = [IO.File]::Open($held, [IO.FileMode]::Open, [IO.FileAccess]::Read, [IO.FileShare]::Read)
            try {
                $sink = [Collections.Generic.List[string]]::new()
                $records = @(Invoke-ExtraRootCleanup $sink)
                Require-True ($records.Count -eq 1) 'the refused extra root must still be reported'
                Require-True (-not [bool]$records[0].removed) 'a held extra root must not be reported as removed'
                Require-True ([string]$records[0].bytesAfterSource -eq 'measured') 'a refused extra root must measure its residual'
                Require-True ($sink.Count -eq 1 -and [string]$sink[0] -match 'EXTRA_ROOT_NOT_REMOVED') ('a refused extra root must be recorded as a failure: ' + ($sink -join '; '))
            } finally { $hold.Dispose() }
            # 释放后必须真的回收掉，否则本轮就留下残留（诚实边界：这里不把"第一次拒绝"当成功收尾）
            $script:extraRoots.Add($extra) | Out-Null
            $sink2 = [Collections.Generic.List[string]]::new()
            $records2 = @(Invoke-ExtraRootCleanup $sink2)
            Require-True ($records2.Count -eq 1) 'the released extra root must be reported again'
            Require-True ([bool]$records2[0].removed) ('the released extra root must be reclaimable: ' + [string]$records2[0].blockedReason)
            Require-True ($sink2.Count -eq 0) 'the second attempt must not record a failure'
            Require-True (-not (Test-Path -LiteralPath $extra.path)) 'the released extra root survived'
        }
        Assert-Check 'selftest-extra-root-left-for-finally' {
            # 故意留一个额外根不在这里回收：它必须由 finally 的共用回收路径收掉，
            # 并出现在结果的 extraRoots 记录里（removed=True）—— 这是"异常/提前抛出也不漏残留"的端到端证据。
            $left = New-OwnedRoot -requested $null
            $script:extraRoots.Add($left) | Out-Null
            [IO.File]::WriteAllText((Join-Path $left.path 'left-behind.txt'), 'left-behind')
            Require-True (Test-Path -LiteralPath (Join-Path $left.path 'left-behind.txt')) 'the left-behind root was not created'
            Require-True ($script:extraRoots.Count -eq 1) 'the left-behind root must be registered for the finally path'
            $stepNotes.Add("left-behind extra root for the finally path: $($left.path)") | Out-Null
        }
        $stepNotes.Add('safety self-test controls executed') | Out-Null
    }

    if (-not $SafetySelfTest -and -not $FrozenProbe) {
        if ($FreezeInputs) {
            $frozenSource = New-FrozenSource -root $owned.path
            $srcDirectory = $frozenSource.snapshotPath
            $stepNotes.Add("frozen source snapshot: files=$($frozenSource.files) digest=$($frozenSource.digest) stable=$($frozenSource.stable) window=$($frozenSource.captureWindow.startUtc)..$($frozenSource.captureWindow.endUtc)") | Out-Null
            Assert-Check 'frozen-inputs-come-from-a-verified-stable-window' {
                Require-True ($null -ne $frozenSource) 'the frozen snapshot is missing'
                Require-True ([int]$frozenSource.files -gt 200) "frozen file count too small: $($frozenSource.files)"
                Require-True ([bool]$frozenSource.stable) ('the snapshot must come from a verified stable window (two full passes + per-file copy check): added=' + (@($frozenSource.captureWindow.added) -join ',') + ' removed=' + (@($frozenSource.captureWindow.removed) -join ',') + ' changed=' + (@($frozenSource.captureWindow.changed) -join ',') + ' copyMismatch=' + (@($frozenSource.captureWindow.copyMismatch) -join ',') + ' unreadable=' + ((@($frozenSource.captureWindow.unreadableFirst) + @($frozenSource.captureWindow.unreadableSecond)) -join ','))
                Require-True ([string]$frozenSource.captureWindow.firstPassDigest -eq [string]$frozenSource.captureWindow.secondPassDigest) 'both full passes must agree on the source-set digest'
                Require-True ([int]$frozenSource.captureWindow.firstPassFiles -eq [int]$frozenSource.captureWindow.secondPassFiles) 'both full passes must see the same file count'
                Require-True ([string]$frozenSource.digest.Length -gt 0) 'the snapshot digest must be recorded'
                Require-True ([string]$frozenSource.copySetDigest.Length -gt 0) 'the copy-set digest must be recorded'
                Require-True (Test-Path -LiteralPath $frozenSource.snapshotPath) 'the snapshot directory is missing'
                Require-True ([string]$frozenSource.claims -match 'verified stable window') 'the snapshot must state what it really captured'
                Require-True ([string]$frozenSource.claims -match 'not a claim about the current HEAD') 'the snapshot must deny claiming the current HEAD or continuous live equality'
            }
        }
        $fenceBefore = Get-PathSetDigest (Get-InputFencePaths)
        $stepNotes.Add("input fence before: digest=$($fenceBefore.digest) files=$($fenceBefore.files)") | Out-Null
        $synthetic = New-SyntheticNative -root $owned.path
        $syntheticNative = $synthetic.main
        $syntheticReference = $synthetic.reference
        $stepNotes.Add("synthetic native: $syntheticNative reference: $syntheticReference") | Out-Null

        # ---------------- 正控 1：真实产品 + 冻结矩阵 + 真实原生元数据
        $realCatalog = Join-Path $owned.path 'catalog-real.json'
        $real = Invoke-Tool @{ SourceDirectory = $srcDirectory; AssemblyPath = $nativeAssembly; MatrixPath = $matrixPath
            OutputPath = $realCatalog; MatrixExpectSha = (Get-Sha256 $matrixPath); Strict = $true }
        $cases.Add([ordered]@{ name = 'real-product-run'; exit = $real.exit; catalog = $realCatalog
            catalogSha = (Get-Sha256 $realCatalog) }) | Out-Null
        Assert-Check 'real-product-run-exit-zero' {
            Require-True ($real.exit -eq 0) "tool exit $($real.exit); stdout tail: " + ($real.stdout.Substring([Math]::Max(0, $real.stdout.Length - 400)))
            Require-True ($null -ne $real.catalog) 'catalog missing'
        }
        Assert-Check 'real-product-schema-and-honesty-flags' {
            $c = $real.catalog
            Require-True ($c.schema -eq 'issue14-mechanism-catalog-v2') 'unexpected schema'
            Require-True ($c.catalogIsNotDenominator -eq $true) 'catalogIsNotDenominator must be true'
            Require-True ($c.coverageClaim -eq 'none') 'coverageClaim must stay none'
            Require-True ($c.partial -eq $true) 'partial flag missing'
            Require-True ($c.denominatorKnown -eq $false) 'denominatorKnown must stay false'
            Require-True ($c.notCompletion -eq $true) 'notCompletion flag missing'
            Require-True ([string]$c.title -match 'candidate catalogue') 'title must call itself a candidate catalogue'
            Require-True ([string]$c.title -notmatch '(真实分母|coverage ratio|denominator snapshot)') 'title contradicts denominatorKnown=false'
            Require-True ((@($c.limits) -join ' ') -match 'not the set of all player-visible mechanisms') 'limits must deny being the full mechanism set'
            Require-True ([string]$c.pump -match 'no execution') 'pump must state no execution'
            Require-True (@($c.failures).Count -eq 0) ('real run reported failures: ' + (@($c.failures) -join '; '))
        }
        Assert-Check 'real-product-catalogue-scope-and-model-gaps' {
            $c = $real.catalog
            Require-True ([int]$c.counts.parsedFiles -gt 200) "parsedFiles too small: $($c.counts.parsedFiles)"
            Require-True ([int]$c.counts.mechanisms -gt 300) "mechanism count too small: $($c.counts.mechanisms)"
            Require-True ([int]$c.counts.hooks -gt 20) "hook count too small: $($c.counts.hooks)"
            Require-True ([int]$c.counts.nativeChecked -gt 50) "nativeChecked too small: $($c.counts.nativeChecked)"
            $groups = @($c.groupCoverage.PSObject.Properties)
            Require-True ($groups.Count -ge 8) 'matrix groups not covered'
            foreach ($g in $groups) {
                Require-True ($null -ne $g.Value.status) "matrix group $($g.Name) has no status"
                Require-True (($g.Value.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'familyKeyed') "matrix group $($g.Name) lacks familyKeyed"
                Require-True (($g.Value.PSObject.Properties | ForEach-Object { $_.Name }) -contains 'stateSurface') "matrix group $($g.Name) lacks stateSurface"
                Require-True ([string]$g.Value.note -match 'not verified coverage') "matrix group $($g.Name) note claims coverage"
            }
            $gaps = @($c.modelGaps | ForEach-Object { [string]$_.group })
            Require-True ($gaps.Count -ge 1) 'state-machine-only groups must be reported as model gaps, never as covered'
            Require-True ((@($gaps | Where-Object { $_ -eq 'recovery-namespace' }).Count) -eq 1) 'the recovery state machine group must be a model gap'
            $ix = $c.matrixFileIntersection
            Require-True ([string]$ix.note -match 'does NOT verify') 'file intersection note must deny row-level verification'
            Require-True ([int]$ix.boundToMatrixEntryFiles -lt [int]$ix.mechanismsTotal) 'file intersection must not swallow the whole catalogue on the real product'
            $stepNotes.Add("real catalogue scope mechanisms=$($c.counts.mechanisms) entryFileIntersection=$($ix.boundToMatrixEntryFiles) modelGaps=" + ($gaps -join ',')) | Out-Null
        }
        Assert-Check 'real-product-mechanism-entries-are-bound' {
            $c = $real.catalog
            $bad = @($c.mechanisms | Where-Object { -not $_.key -or -not $_.kind -or -not $_.status -or -not $_.entry -or @($_.sourceBinding).Count -eq 0 })
            Require-True ($bad.Count -eq 0) "mechanisms without source binding: $($bad.Count)"
            $keys = @($c.mechanisms | ForEach-Object { [string]$_.key })
            Require-True (($keys | Sort-Object -Unique).Count -eq $keys.Count) 'duplicate mechanism keys in catalog'
            Require-True (([int]$c.statusCounts.HANDLER_CASE_PRESENT + [int]$c.statusCounts.VALIDATOR_CASE_PRESENT) -gt 0) 'no wire handler/validator case entries'
            Require-True ([int]$c.statusCounts.BOUND_NATIVE -gt 0) 'no BOUND_NATIVE entries'
            Require-True (@($c.unknownEntries).Count -gt 0) 'unknown budget must be non-empty (UNKNOWN entries are expected)'
            $cc = $c.counts
            $sum = [int]$cc.hooks + [int]$cc.hookTargets + [int]$cc.wireMessages + [int]$cc.profiles + [int]$cc.registers + [int]$cc.ownercalls + [int]$cc.stateSurfaces
            Require-True ($sum -eq [int]$cc.mechanisms) "family sum $sum != mechanisms $($cc.mechanisms): the same fact is double counted"
            Require-True ([string]$c.dedup.wireDeclarationsNote -match 'observation facet') 'wire declaration facet note missing'
            Require-True ([string]$c.dedup.rule -match 'never counted twice|counted once') 'dedup rule missing'
        }
        Assert-Check 'real-product-native-identities-are-complete' {
            $c = $real.catalog
            $targets = @($c.mechanisms | Where-Object { $_.kind -eq 'hooktarget' })
            $checkedTargets = @($targets | Where-Object { $null -ne $_.nativeIdentity })
            $unbindable = @($targets | Where-Object { $null -eq $_.nativeIdentity })
            Require-True ($checkedTargets.Count -eq [int]$c.counts.nativeChecked) 'nativeChecked does not match the targets that went through metadata resolution'
            Require-True ($targets.Count -eq ($checkedTargets.Count + $unbindable.Count)) 'hooktarget candidates are not partitioned into checked + unbindable'
            foreach ($m in $unbindable) {
                Require-True ([string]$m.why -match 'cannot be bound statically|not a literal type|cannot be called absent|not supplied|not present') "unbindable target reason is not honest: $($m.key) :: $($m.why)"
            }
            $bound = @($checkedTargets | Where-Object { $_.status -in @('BOUND_NATIVE', 'BOUND_NATIVE_INHERITED') })
            $missing = @($checkedTargets | Where-Object { $_.status -eq 'NOT_FOUND_IN_METADATA' })
            $unresolved = @($checkedTargets | Where-Object { $_.status -notin @('BOUND_NATIVE', 'BOUND_NATIVE_INHERITED', 'NOT_FOUND_IN_METADATA') })
            Require-True (($bound.Count + $missing.Count + $unresolved.Count) -eq $checkedTargets.Count) 'native statuses do not partition the checked targets'
            Require-True ($bound.Count -gt 0) 'no native symbol was resolved at all'
            foreach ($m in $bound) {
                Require-True ([string]$m.nativeIdentity.resolvedType -ne '') "bound target without resolved type: $($m.key)"
                Require-True ([string]$m.nativeIdentity.declaringType -ne '') "bound target without declaring type: $($m.key)"
                Require-True ($null -ne $m.nativeIdentity.methodToken) "bound target without a metadata token: $($m.key)"
                Require-True ($null -ne $m.nativeIdentity.parameterTypes) "bound target without parameter types: $($m.key)"
                Require-True ([int]$m.nativeIdentity.parameterCount -eq @($m.nativeIdentity.parameterTypes).Count) "parameterCount does not match parameterTypes: $($m.key)"
                Require-True ([string]$m.nativeIdentity.assemblySha256 -ne '') "bound target without an assembly SHA256: $($m.key)"
                Require-True ([string]$m.nativeIdentity.assemblyMvid -ne '') "bound target without an assembly MVID: $($m.key)"
                Require-True ([string]$m.nativeIdentity.method -ne '') "bound target without a method name: $($m.key)"
                Require-True (@($m.nativeResolution.callSites).Count -ge 1) "bound target without per-call-site resolutions: $($m.key)"
            }
            foreach ($m in @($bound | Where-Object { $_.status -eq 'BOUND_NATIVE_INHERITED' })) {
                Require-True ([string]$m.nativeIdentity.declaringType -ne [string]$m.nativeIdentity.resolvedType) 'an inherited binding must name a base declaring type'
                Require-True ([int]$m.nativeIdentity.depth -ge 1) 'an inherited binding must report inheritance depth >= 1'
            }
            foreach ($m in @($missing + $unresolved)) {
                Require-True ($null -eq $m.nativeIdentity.methodToken) 'an unresolved target must not carry a metadata token'
                Require-True ([string]$m.why -ne '') "unresolved target without a reason: $($m.key)"
                Require-True (@($m.nativeResolution.callSites).Count -ge 1) "unresolved target without per-call-site resolutions: $($m.key)"
            }
            $stepNotes.Add("real native targets=$($targets.Count) checked=$($checkedTargets.Count) bound=$($bound.Count) inherited=$(@($bound | Where-Object { $_.status -eq 'BOUND_NATIVE_INHERITED' }).Count) missing=$($missing.Count) unresolved=$($unresolved.Count) ambiguous=$(@($unresolved | Where-Object { $_.status -like 'AMBIGUOUS_*' }).Count)") | Out-Null
        }
        Assert-Check 'real-product-output-path-is-write-once' {
            $before = Get-Sha256 $realCatalog
            $again = Invoke-Tool @{ SourceDirectory = $srcDirectory; AssemblyPath = $nativeAssembly; MatrixPath = $matrixPath
                OutputPath = $realCatalog; Strict = $true }
            Require-True ($again.exit -ne 0) 'second run to the same catalog path was allowed'
            Require-True ((Get-Sha256 $realCatalog) -eq $before) 'catalog was overwritten by a second run'
        }

        # ---------------- 正控 2：合成模型（含别名解析、设计停用、原生绑定、遗漏组）
        $synCatalog = Join-Path $owned.path 'catalog-synthetic.json'
        $syn = Invoke-Tool @{ SyntheticModel = $fixtureRoot; AssemblyPath = $syntheticNative; ReferenceAssembly = @($syntheticReference, $mscorlibPath)
            MatrixPath = (Join-Path $fixtureRoot 'matrix.json'); OutputPath = $synCatalog; Strict = $true }
        $cases.Add([ordered]@{ name = 'synthetic-model-run'; exit = $syn.exit; catalog = $synCatalog
            catalogSha = (Get-Sha256 $synCatalog) }) | Out-Null
        Assert-Check 'synthetic-model-exit-zero' {
            Require-True ($syn.exit -eq 0) "tool exit $($syn.exit); stdout tail: " + ($syn.stdout.Substring([Math]::Max(0, $syn.stdout.Length - 400)))
            Require-True ($syn.catalog.mode -eq 'synthetic-model') 'mode is not synthetic-model'
            Require-True (@($syn.catalog.failures).Count -eq 0) ('failures: ' + (@($syn.catalog.failures) -join '; '))
        }
        Assert-Check 'synthetic-expected-keys-and-missing-key' {
            $ec = $syn.catalog.expectedCheck
            Require-True ($null -ne $ec) 'expectedCheck missing'
            Require-True (@($ec.matched).Count -ge 8) "expected matched too small: $(@($ec.matched).Count)"
            Require-True (@($ec.missing).Count -eq 1) "expected missing count: $(@($ec.missing).Count)"
            Require-True ([string]@($ec.missing)[0] -eq 'hook:DeliberatelyAbsentKeyFixture') 'wrong missing key reported'
        }
        Assert-Check 'synthetic-status-matrix-controls' {
            $byKey = @{}
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = [string]$m.status }
            $expect = [ordered]@{
                'hook:InstallFixtureHooks' = 'HAS_CALLSITE'
                'hook:InstallUnusedHooks' = 'MISSING_CALLSITE'
                'hook:InstallFixtureDisabledHooks' = 'DISABLED_BY_DESIGN'
                'hooktarget:FixtureNative.BoundMethod' = 'BOUND_NATIVE'
                'hooktarget:FixtureNative.OverloadedMethod' = 'BOUND_NATIVE'
                'hooktarget:FixtureNativeDerived.BaseOnlyMethod' = 'BOUND_NATIVE_INHERITED'
                'hooktarget:FixtureNative.AbsentMethodFromFixtureAssembly' = 'NOT_FOUND_IN_METADATA'
                'hooktarget:unresolved:InstallFixtureDynamicHooks:40' = 'UNKNOWN'
                'wire:FixturePlugin.MsgFixtureGamma' = 'DECLARED_ONLY'
                'wire:FixturePlugin.MsgFixtureDelta' = 'VALIDATOR_CASE_PRESENT'
                'wire:FixturePlugin.MsgFixtureBeta' = 'HANDLER_CASE_PRESENT'
                'wire:FixturePlugin.MsgFixtureAmbiguous' = 'DECLARED_ONLY'
                'wire:FixtureSharedA.MsgFixtureShared' = 'CASE_UNRESOLVED'
                'wire:FixtureSharedB.MsgFixtureShared' = 'CASE_UNRESOLVED'
                'register:RegisterFixtureAdapters' = 'MISSING_USE'
                'profile:active-item:1' = 'DECLARED_ONLY'
                'state:FixtureClockBudget.BeginBudgetWindow' = 'SURFACE_ONLY'
            }
            foreach ($k in $expect.Keys) {
                Require-True ($byKey.ContainsKey($k)) "missing synthetic key: $k"
                Require-True ($byKey[$k] -eq $expect[$k]) "status mismatch for $k : $($byKey[$k]) vs $($expect[$k])"
            }
            # 每个状态都必须是"静态证据等级"，不是"机制已实现"的断言
            foreach ($m in @($syn.catalog.mechanisms)) {
                Require-True (([string]$m.evidenceGrade).Length -gt 0) "mechanism without an evidence grade: $($m.key)"
                Require-True (([string]$m.why).Length -gt 0) "mechanism without a why: $($m.key)"
            }
            $grades = @($syn.catalog.evidenceGrades | ForEach-Object { [string]$_ })
            Require-True (($grades -join ' ') -match 'syntax') 'evidence grades must describe syntax-level evidence'
        }
        Assert-Check 'synthetic-wire-scope-and-case-resolution' {
            $c = $syn.catalog
            $cases = @($c.caseResolution)
            Require-True ($cases.Count -ge 3) "caseResolution too small: $($cases.Count)"
            $alpha = @($cases | Where-Object { [string]$_.leaf -eq 'MsgFixtureAlpha' -and $_.resolved })
            Require-True ($alpha.Count -ge 2) 'qualified+enclosing-type cases for MsgFixtureAlpha were not both resolved'
            $owners = @($alpha | ForEach-Object { [string]$_.resolvedOwner } | Sort-Object -Unique)
            Require-True (($owners -contains 'FixturePlugin') -and ($owners -contains 'FixtureWire')) ('cross-class case owners: ' + ($owners -join ','))
            # 非限定 case 必须落在自己的外层类型；跨类只有"限定写法"才允许归属到另一个声明类型
            foreach ($e in $alpha) {
                $declares = @($syn.catalog.mechanisms | Where-Object { [string]$_.key -eq ('wire:' + [string]$e.resolvedOwner + '.' + [string]$e.leaf) })
                Require-True ($declares.Count -ge 1) "a case was resolved to a type that does not declare the label: $($e.resolvedOwner)"
            }
            $unqualified = @($alpha | Where-Object { [string]$_.caseOwner -eq [string]$_.resolvedOwner })
            Require-True ($unqualified.Count -ge 1) 'the unqualified case in the enclosing type was not resolved to its own type'
            $qualified = @($alpha | Where-Object { [string]$_.caseOwner -ne [string]$_.resolvedOwner })
            Require-True ($qualified.Count -ge 1) 'the qualified cross-class case was not attributed to its declaring type'
            $shared = @($cases | Where-Object { [string]$_.leaf -eq 'MsgFixtureShared' })
            Require-True ($shared.Count -ge 1) 'the unqualified ambiguous case was not recorded'
            foreach ($e in $shared) {
                Require-True (-not $e.resolved) 'an unqualified case with two declaring types must stay unresolved'
                Require-True ([string]$e.reason -match 'FixtureSharedA' -and [string]$e.reason -match 'FixtureSharedB') 'the unresolved reason must name both candidate types'
            }
            $byKey = @{}
            foreach ($m in @($c.mechanisms)) { $byKey[[string]$m.key] = $m }
            Require-True ($byKey.ContainsKey('wire:FixtureSharedA.MsgFixtureShared') -and $byKey.ContainsKey('wire:FixtureSharedB.MsgFixtureShared')) 'same leaf in two declaring types must be two mechanisms'
            Require-True ($byKey['wire:FixtureSharedA.MsgFixtureShared'].resource -ne $byKey['wire:FixtureSharedB.MsgFixtureShared'].resource) 'the two same-named constants must carry different values'
            Require-True ([string]$byKey['wire:FixturePlugin.MsgFixtureBeta'].resource -match '65') 'the alias to a unique literal was not resolved'
            Require-True ([string]$byKey['wire:FixturePlugin.MsgFixtureAmbiguous'].resource -match 'alias') 'the ambiguous alias must stay an alias, never a guessed case'
        }
        Assert-Check 'synthetic-instance-and-unknown-receivers-are-not-native' {
            $owns = @($syn.catalog.mechanisms | Where-Object { $_.kind -eq 'ownercall' })
            Require-True ($owns.Count -ge 2) "ownercall candidates too small: $($owns.Count)"
            foreach ($o in $owns) {
                Require-True ([string]$o.status -eq 'OBSERVED') "ownercall is not OBSERVED: $($o.key)"
                Require-True ($null -eq $o.nativeIdentity) "a receiver-style registration was bound as native: $($o.key)"
            }
            $instance = @($owns | Where-Object { [string]$_.key -match 'RegisterEffect' })
            Require-True ($instance.Count -eq 1) 'the lower-case instance receiver was not recorded'
            Require-True ([string]$instance[0].resource -eq 'instance-registration') 'a lower-case receiver must be an instance registration, not a native type'
            $upper = @($owns | Where-Object { [string]$_.key -match 'RegisterDeathSummaryPage' })
            Require-True ($upper.Count -eq 1) 'the upper-case Instance receiver was not recorded'
            Require-True ([string]$upper[0].resource -eq 'unknown-receiver-registration') 'an unresolved upper-case receiver must stay unknown, never a native type'
            Require-True ([string]$upper[0].why -match 'offline') 'the unknown receiver needs an honest reason'
        }
        Assert-Check 'synthetic-inherited-target-reports-base-declaring-type' {
            $m = @($syn.catalog.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:FixtureNativeDerived.BaseOnlyMethod' })[0]
            Require-True ($null -ne $m) 'inherited target missing'
            Require-True ([string]$m.status -eq 'BOUND_NATIVE_INHERITED') 'inherited target status'
            Require-True ([string]$m.nativeIdentity.resolvedType -eq 'EtgMultiplayer.FixtureNativeDerived') 'inherited target resolved type'
            Require-True ([string]$m.nativeIdentity.declaringType -eq 'EtgMultiplayer.FixtureNativeBase') 'inherited target must name the base declaring type'
            Require-True ([int]$m.nativeIdentity.depth -ge 1) 'inherited target must report a depth >= 1'
            $over = @($syn.catalog.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:FixtureNative.OverloadedMethod' })[0]
            Require-True ([int]$over.nativeIdentity.parameterCount -eq 1) 'the arity-qualified overload must bind the matching signature'
            Require-True ((@($over.nativeIdentity.parameterTypes) -join ',') -eq 'System.Int32') 'the overload must report its full parameter types'
            Require-True ($null -ne $over.nativeIdentity.methodToken) 'the arity-qualified overload must report a metadata token'
        }
        Assert-Check 'synthetic-native-identity-assertions-hold' {
            $ic = $syn.catalog.identityCheck
            Require-True ($null -ne $ic) 'identityCheck missing'
            Require-True ([int]$ic.assertions -ge 22) "identity assertions checked: $($ic.assertions)"
            Require-True (@($ic.failures).Count -eq 0) ('identity assertion failures: ' + (@($ic.failures) -join '; '))
            # 精确身份，不是"名字出现过"：完整参数类型/声明类型/token/程序集身份都必须真的解析出来
            foreach ($m in @($syn.catalog.mechanisms | Where-Object { $_.status -in @('BOUND_NATIVE', 'BOUND_NATIVE_INHERITED') })) {
                Require-True ($null -ne $m.nativeIdentity.methodToken) "bound target without token: $($m.key)"
                Require-True (([string]$m.nativeIdentity.declaringType).Length -gt 0) "bound target without declaring type: $($m.key)"
                Require-True ($null -ne $m.nativeIdentity.parameterTypes) "bound target without parameter types: $($m.key)"
                Require-True (([string]$m.nativeIdentity.assemblySha256).Length -gt 0) "bound target without an assembly SHA256: $($m.key)"
                Require-True (([string]$m.nativeIdentity.assemblyMvid).Length -gt 0) "bound target without an assembly MVID: $($m.key)"
            }
        }
        Assert-Check 'synthetic-ambiguity-is-never-resolved-by-first-pick' {
            $byKey = @{}
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $expect = [ordered]@{
                'hooktarget:Example.Native.Ambiguous' = 'AMBIGUOUS_OVERLOADS'
                'hooktarget:Example.Native.Exact' = 'BOUND_NATIVE'
                'hooktarget:Example.Native.Nada' = 'BOUND_NATIVE'
                'hooktarget:Example.Native.OnlyInt' = 'NOT_FOUND_IN_METADATA'
                'hooktarget:Example.Native.Generic' = 'UNKNOWN'
                'hooktarget:Example.Wilson.Hidden' = 'AMBIGUOUS_HIDING'
                'hooktarget:WrongNamespace.Native.Ambiguous' = 'UNKNOWN'
                'hooktarget:Example.Cross.Alpha' = 'AMBIGUOUS_TYPE'
            }
            foreach ($k in @($expect.Keys)) {
                Require-True ($byKey.ContainsKey($k)) "identity control key missing: $k"
                Require-True ([string]$byKey[$k].status -eq [string]$expect[$k]) "control $k status $($byKey[$k].status) != $($expect[$k])"
                Require-True ([string]$byKey[$k].why -ne '') "control $k has no reason"
            }
            $exact = $byKey['hooktarget:Example.Native.Exact']
            Require-True ((@($exact.nativeIdentity.parameterTypes) -join ',') -eq 'System.Int32,System.String') ('a literal Type[] must pick (int,string), got ' + (@($exact.nativeIdentity.parameterTypes) -join ','))
            $nada = $byKey['hooktarget:Example.Native.Nada']
            Require-True ([int]$nada.nativeIdentity.parameterCount -eq 0) 'Type.EmptyTypes must pick the zero-parameter overload'
            foreach ($k in @('hooktarget:Example.Native.Ambiguous', 'hooktarget:Example.Wilson.Hidden', 'hooktarget:Example.Cross.Alpha', 'hooktarget:WrongNamespace.Native.Ambiguous')) {
                Require-True ($null -eq $byKey[$k].nativeIdentity.methodToken) "$k must not carry a token when it is not exactly resolved"
                Require-True (@($byKey[$k].nativeResolution.callSites).Count -ge 1) "$k lost its call-site evidence"
            }
            Require-True ([string]$byKey['hooktarget:WrongNamespace.Native.Ambiguous'].why -match 'no exact') 'a wrong fully-qualified namespace must not fall back to a leaf name'
            # 引用程序集身份：只在第二个程序集里存在的类型，必须报引用程序集自己的 SHA256/MVID
            $secondOnly = $byKey['hooktarget:Example.SecondOnly.Beta']
            Require-True ([string]$secondOnly.status -eq 'BOUND_NATIVE') 'a target that only exists in the supplied reference assembly must bind'
            Require-True ([string]$secondOnly.nativeIdentity.assemblySha256 -eq (Get-Sha256 $syntheticReference)) 'a reference-assembly binding must report the reference assembly SHA256, not the main assembly one'
            Require-True ([string]$secondOnly.nativeIdentity.assemblyMvid -eq (Get-AssemblyMvid $syntheticReference)) 'a reference-assembly binding must report the reference assembly MVID'
            Require-True ([string]$secondOnly.nativeIdentity.assemblyMvid -ne (Get-AssemblyMvid $syntheticNative)) 'the reference MVID must differ from the main assembly MVID'
        }
        Assert-Check 'synthetic-type-array-shapes-are-not-guessed' {
            # 只有 new Type[0] 与 Type.EmptyTypes 才是"空签名"。new Type[1] / new Type[Length()] 的
            # rank 与长度表达式都不足以推出参数个数，必须保持 UNKNOWN，绝不能猜成 0 参重载。
            $byKey = @{}
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $unknown = $byKey['hooktarget:Example.Native.ShapeUnknownSize']
            Require-True ($null -ne $unknown) 'the non-literal Type[] control key is missing'
            Require-True ([string]$unknown.status -eq 'UNKNOWN') ("a non-literal Type[] size must stay UNKNOWN, got " + [string]$unknown.status)
            Require-True ($null -eq $unknown.nativeIdentity.methodToken) 'a non-literal Type[] size must not carry a metadata token'
            Require-True (@($unknown.nativeResolution.callSites).Count -ge 2) 'both non-literal call sites must be kept as evidence'
            foreach ($cs in @($unknown.nativeResolution.callSites)) {
                Require-True ([string]$cs.typeArrayMode -eq 'unknown') ("a non-literal Type[] call site must report typeArrayMode=unknown, got " + [string]$cs.typeArrayMode)
            }
            $zero = $byKey['hooktarget:Example.Native.ShapeZeroSize']
            Require-True ($null -ne $zero) 'the literal Type[0] control key is missing'
            Require-True ([string]$zero.status -eq 'BOUND_NATIVE') ("new Type[0] must bind the zero-parameter overload, got " + [string]$zero.status)
            Require-True ([int]$zero.nativeIdentity.parameterCount -eq 0) 'new Type[0] must resolve to zero parameters'
            foreach ($cs in @($zero.nativeResolution.callSites)) {
                Require-True ([string]$cs.typeArrayMode -eq 'empty') ("the literal empty array must report typeArrayMode=empty, got " + [string]$cs.typeArrayMode)
            }
            # 红控：旧规则（无 initializer ⇒ 0 参数）会把这些形状"猜"成 0 参绑定，而 v4 拒绝。
            $legacyOne = Get-LegacyTypeArrayProbe 'new Type[1]'
            $legacyDynamic = Get-LegacyTypeArrayProbe 'new Type[Length()]'
            Require-True ([bool]$legacyOne.guessed -and [int]$legacyOne.parameterCount -eq 0) 'the legacy rule must reproduce the 0-parameter guess for new Type[1]'
            Require-True ([bool]$legacyDynamic.guessed -and [int]$legacyDynamic.parameterCount -eq 0) 'the legacy rule must reproduce the 0-parameter guess for new Type[Length()]'
            Require-True ([string]$legacyOne.rule -match 'no-initializer') 'the legacy probe must name the no-initializer rule'
            Require-True ([string]$unknown.status -ne 'BOUND_NATIVE') 'the v4 conclusion must differ from the legacy guess'
        }
        Assert-Check 'synthetic-unknown-apis-are-not-access-tools' {
            # NotAccessTools.Method / accesstools.method / SomeHelper.AccessTools.Method 都不是
            # AccessTools.Method：它们必须落进 unresolved（UNKNOWN），而不是被当成已知 API 去绑 Nada。
            $byKey = @{}
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $nada = $byKey['hooktarget:Example.Native.Nada']
            Require-True ($null -ne $nada) 'the Nada control key is missing'
            Require-True ([string]$nada.status -eq 'BOUND_NATIVE') 'the single legitimate AccessTools.Method(Type.EmptyTypes) call site must still bind'
            Require-True (@($nada.nativeResolution.callSites).Count -eq 1) ("Nada must keep exactly one legitimate call site, got " + @($nada.nativeResolution.callSites).Count)
            $unresolved = @($syn.catalog.mechanisms | Where-Object { [string]$_.key -like 'hooktarget:unresolved:*' })
            Require-True ($unresolved.Count -ge 3) ("the three unrecognised APIs must be recorded as unresolved targets, got " + $unresolved.Count)
            foreach ($m in $unresolved) {
                Require-True ([string]$m.status -eq 'UNKNOWN') ("an unresolved hook target must stay UNKNOWN: " + [string]$m.key)
            }
            $text = (@($unresolved | ForEach-Object { [string]$_.key + ' ' + (@($_.evidence) -join ' ') }) -join ' | ')
            foreach ($bad in @('NotAccessTools.Method', 'accesstools.method', 'SomeHelper.AccessTools.Method')) {
                Require-True ($text -match [regex]::Escape($bad)) ('the unrecognised API must be recorded as unresolved evidence: ' + $bad)
            }
            # 红控：旧正则（无首边界 + 忽略大小写）会认下这三个假 API，v4 必须拒绝。
            foreach ($bad in @('NotAccessTools.Method', 'accesstools.method', 'SomeHelper.AccessTools.Method')) {
                $legacy = Get-LegacyCalleeProbe $bad
                Require-True ([bool]$legacy.apiRecognized) ('the legacy regex must reproduce the false recognition of ' + $bad)
            }
            Require-True ([bool](Get-LegacyCalleeProbe 'AccessTools.Method').apiRecognized) 'the legacy probe must still recognise the real AccessTools.Method'
        }
        Assert-Check 'synthetic-case-exactness-controls' {
            $byKey = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            Require-True ($byKey.Contains('hooktarget:Example.Native.Hit')) 'the exact-case positive control is missing'
            Require-True ($byKey.Contains('hooktarget:example.Native.Hit')) 'the wrong-case type control must stay a distinct mechanism key'
            Require-True ($byKey.Contains('hooktarget:Example.Native.hit')) 'the wrong-case method control must stay a distinct mechanism key'
            $good = $byKey['hooktarget:Example.Native.Hit']
            Require-True ([string]$good.status -eq 'BOUND_NATIVE') "exact-case positive control: $($good.status)"
            Require-True ((@($good.nativeIdentity.parameterTypes) -join ',') -eq 'System.Int32') 'the exact-case positive must report System.Int32'
            $wrongType = $byKey['hooktarget:example.Native.Hit']
            Require-True ([string]$wrongType.status -eq 'UNKNOWN') "a wrong-case type name must not bind: $($wrongType.status)"
            Require-True ([string]$wrongType.nativeIdentity.methodToken -eq '') 'a wrong-case type must not carry a token'
            $wrongMethod = $byKey['hooktarget:Example.Native.hit']
            Require-True ([string]$wrongMethod.status -eq 'NOT_FOUND_IN_METADATA') "a wrong-case method name must not bind: $($wrongMethod.status)"
            Require-True ([string]$wrongMethod.nativeIdentity.methodToken -eq '') 'a wrong-case method must not carry a token'
            $badSite = @($good.nativeResolution.callSites | Where-Object { [string]$_.typeArrayText -match 'system\.int32' })
            Require-True ($badSite.Count -eq 1) 'the wrong-case parameter call site is missing'
            Require-True ([string]$badSite[0].status -eq 'NOT_FOUND_IN_METADATA') "a wrong-case parameter type must not bind: $($badSite[0].status)"
            Require-True ([bool]$good.nativeResolution.mixedCallSites) 'mixed call sites on one key must be recorded'
        }
        Assert-Check 'synthetic-cross-assembly-base-chain' {
            $byKey = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
            foreach ($m in @($syn.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $chain = $byKey['hooktarget:Example.ChainDerived.ChainOnly']
            Require-True ([string]$chain.status -eq 'BOUND_NATIVE_INHERITED') "a base type in a supplied reference assembly must still resolve: $($chain.status)"
            Require-True ([string]$chain.nativeIdentity.declaringType -eq 'Example.ChainRoot') 'the inherited binding must name the reference-assembly base type'
            Require-True ([string]$chain.nativeIdentity.assemblySha256 -eq (Get-Sha256 $syntheticReference)) 'the inherited binding must report the reference assembly SHA256'
            Require-True ([string]$chain.nativeIdentity.assemblyMvid -eq (Get-AssemblyMvid $syntheticReference)) 'the inherited binding must report the reference assembly MVID'
            Require-True ([bool]$chain.nativeIdentity.baseChainComplete) 'the cross-assembly chain must be recorded as complete'
            $absent = $byKey['hooktarget:Example.ChainDerived.AbsentEverywhere']
            Require-True ([string]$absent.status -eq 'NOT_FOUND_IN_METADATA') "absence may only be asserted when the whole chain was walked: $($absent.status)"
            Require-True ([bool]$absent.nativeIdentity.baseChainComplete) 'the absence control must record a complete chain'
            Require-True ($null -eq $absent.nativeIdentity.methodToken) 'an absent method must not carry a token'
        }
        Assert-Check 'legacy-case-insensitive-lookup-would-misbind' {
            # 红控：上一版（I10 工具 4335D323…）用默认 PowerShell Hashtable 与 -eq → 大小写不敏感，
            # 于是 example.Native / hit 也会绑到 Example.Native::Hit。这里用同一份元数据复刻该机制。
            $probe = Get-LegacyCaseProbe -assemblyPath $syntheticNative -referencePath $syntheticReference -typeText 'example.Native' -method 'hit'
            Require-True ([string]$probe.status -eq 'BOUND_NATIVE') 'the case-insensitive legacy lookup did not reproduce the mis-binding'
            Require-True ([string]$probe.picked -match 'Example\.Native::Hit') 'the legacy probe must show the exact-case target it wrongly matched'
            Require-True ([bool]$probe.caseInsensitiveTable) 'the legacy probe must use a case-insensitive default table'
            $cases.Add([ordered]@{ name = 'legacy-case-insensitive-probe'; rule = 'I10 default Hashtable + -eq (case-insensitive); tool blob 4335D32361CD410DDEAA45BBD8A33EFDCD37C13B1B7F5B45364B099AE703941F'
                wrongCase = $probe }) | Out-Null
        }        Assert-Check 'legacy-algorithm-misbinds-where-v3-refuses' {
            # 红控：同一份夹具字节上，上一版（I9 / 59DA0232…）"后缀或叶名匹配 + 同 arity 取第一个"的算法
            # 会给出绑定；v3 对同样输入必须拒绝（上一条断言已核对 v3 侧结论）。
            $legacy1 = Get-LegacyProbeDecision -assemblyPath $syntheticNative -referencePath $syntheticReference -typeText 'WrongNamespace.Native' -method 'Ambiguous' -arity 1
            Require-True ([string]$legacy1.status -eq 'BOUND_NATIVE') 'the legacy probe did not reproduce the wrong-namespace mis-binding'
            Require-True ([string]$legacy1.rule -match 'fallback') 'the legacy probe did not show the leaf/suffix fallback rule'
            $legacy2 = Get-LegacyProbeDecision -assemblyPath $syntheticNative -referencePath $syntheticReference -typeText 'Example.Native' -method 'Ambiguous' -arity 1
            Require-True ([string]$legacy2.status -eq 'BOUND_NATIVE') 'the legacy probe did not reproduce the first-pick overload binding'
            Require-True ([int]$legacy2.candidateCount -ge 2) 'the legacy probe must see >= 2 same-arity candidates'
            $legacy3 = Get-LegacyProbeDecision -assemblyPath $syntheticNative -referencePath $syntheticReference -typeText 'Example.Wilson' -method 'Hidden' -arity 0
            Require-True ([string]$legacy3.status -eq 'BOUND_NATIVE') 'the legacy probe did not reproduce the derived-first hiding binding'
            $legacy4 = Get-LegacyProbeDecision -assemblyPath $syntheticNative -referencePath $syntheticReference -typeText 'Example.Cross' -method 'Alpha' -arity 0
            Require-True ([string]$legacy4.status -eq 'BOUND_NATIVE') 'the legacy probe did not reproduce the cross-assembly first-pick binding'
            Require-True ([string]$legacy4.picked -match 'Assembly-CSharp') 'the legacy probe must pick the first assembly'
            $cases.Add([ordered]@{ name = 'legacy-algorithm-probe'; rule = 'I9 suffix/leaf + first same-arity (reimplemented from the reviewed algorithm, tool blob 59DA0232B9B09959FBC2482C18153D78BF78144DD818AC304921F38684980AC4)'
                wrongNamespace = $legacy1; ambiguousOverloads = $legacy2; hiding = $legacy3; crossAssembly = $legacy4 }) | Out-Null
        }
        # ---------------- I12：base 链 scope 精确绑定（主审 I11 原文反例的正负控）
        $scopeSelf = New-CecilSelfNameAssembly -root $owned.path
        $scopeModel = Join-Path $fixtureRoot 'scope-model'
        $stepNotes.Add("scope controls: model=$scopeModel correct=$($synthetic.correct) wrong=$($synthetic.wrong) hidden=$($synthetic.hidden) derived=$($synthetic.derived) selfRef=$scopeSelf mscorlib=$mscorlibPath") | Out-Null
        $scopeMatrix = Join-Path $scopeModel 'matrix.json'

        # A) 只供给 Wrong.Library（同全名 Example.Base）：Derived 的 BaseType.Scope 指向 Correct.Library，
        #    必须因"scope 未供给"判 UNKNOWN，绝不许拿同名类型顶替。
        $scopeWrongCatalog = Join-Path $owned.path 'catalog-scope-wrong.json'
        $scopeWrong = Invoke-Tool @{ SyntheticModel = $scopeModel; AssemblyPath = $synthetic.derived
            ReferenceAssembly = @($synthetic.wrong, $mscorlibPath); MatrixPath = $scopeMatrix; OutputPath = $scopeWrongCatalog; Strict = $true }
        $cases.Add([ordered]@{ name = 'scope-wrong-only-run'; exit = $scopeWrong.exit; catalog = $scopeWrongCatalog
            catalogSha = (Get-Sha256 $scopeWrongCatalog) }) | Out-Null
        Assert-Check 'synthetic-scope-wrong-assembly-is-not-substituted' {
            Require-True ($scopeWrong.exit -eq 0) "scope/wrong run exit $($scopeWrong.exit)"
            $byKey = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
            foreach ($m in @($scopeWrong.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $d = $byKey['hooktarget:Example.Derived.Hit']
            Require-True ($null -ne $d) 'the scope control target is missing'
            Require-True ([string]$d.status -eq 'UNKNOWN') "a base type scoped to an unsupplied assembly must stay UNKNOWN, got '$($d.status)'"
            Require-True ([string]$d.why -match 'requires assembly scope') "the reason must name the missing scope: $($d.why)"
            Require-True ([string]$d.nativeIdentity.methodToken -eq '') 'a scope-unresolved target must not carry a metadata token'
            Require-True ([string]$d.nativeIdentity.assemblySha256 -ne (Get-Sha256 $synthetic.wrong)) 'the same-named wrong assembly must never be reported as the binding identity'
            $p = $byKey['hooktarget:Example.Partial.Overloaded']
            Require-True ($null -ne $p) 'the incomplete-overload control target is missing'
            Require-True ([string]$p.status -eq 'UNKNOWN') "an incomplete chain with a local signature mismatch must stay UNKNOWN, got '$($p.status)'"
            Require-True ([string]$p.why -match 'could not be walked completely') "the incomplete-chain reason is missing: $($p.why)"
            Require-True (@($p.nativeResolution.callSites).Count -ge 1) 'the incomplete-overload control lost its call-site evidence'
        }

        # B) 正确 + 错误同时供给：必须按真实 scope 选中 Correct.Library，并报它自己的 SHA/MVID。
        $scopeBothCatalog = Join-Path $owned.path 'catalog-scope-both.json'
        $scopeBoth = Invoke-Tool @{ SyntheticModel = $scopeModel; AssemblyPath = $synthetic.derived
            ReferenceAssembly = @($synthetic.correct, $synthetic.wrong, $mscorlibPath); MatrixPath = $scopeMatrix
            OutputPath = $scopeBothCatalog; Strict = $true }
        $cases.Add([ordered]@{ name = 'scope-correct-and-wrong-run'; exit = $scopeBoth.exit; catalog = $scopeBothCatalog
            catalogSha = (Get-Sha256 $scopeBothCatalog) }) | Out-Null
        Assert-Check 'synthetic-scope-correct-assembly-binds-with-its-own-identity' {
            Require-True ($scopeBoth.exit -eq 0) "scope/both run exit $($scopeBoth.exit)"
            $d = @($scopeBoth.catalog.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:Example.Derived.Hit' })[0]
            Require-True ($null -ne $d) 'the scope positive control target is missing'
            Require-True ([string]$d.status -eq 'BOUND_NATIVE_INHERITED') "the scoped inherited target must bind, got '$($d.status)'"
            Require-True ([string]$d.nativeIdentity.declaringType -eq 'Example.Base') "declaring type: $($d.nativeIdentity.declaringType)"
            Require-True ([int]$d.nativeIdentity.depth -eq 1) "inheritance depth: $($d.nativeIdentity.depth)"
            Require-True ([string]$d.nativeIdentity.assemblySha256 -eq (Get-Sha256 $synthetic.correct)) 'the binding identity must be the scoped Correct.Library, not the same-named Wrong.Library'
            Require-True ([string]$d.nativeIdentity.assemblyMvid -eq (Get-AssemblyMvid $synthetic.correct)) 'the binding MVID must be Correct.Library'
            Require-True ([string]$d.nativeIdentity.assemblySha256 -ne (Get-Sha256 $synthetic.wrong)) 'the wrong assembly must not supply the identity'
        }

        # C) 只供给正确程序集 + Cecil 自造的同名 self-base：正控仍通过；链不完整/同名 self-base 都不许当根。
        $scopeSelfCatalog = Join-Path $owned.path 'catalog-scope-self.json'
        $scopeSelfRun = Invoke-Tool @{ SyntheticModel = $scopeModel; AssemblyPath = $synthetic.derived
            ReferenceAssembly = @($synthetic.correct, $scopeSelf, $mscorlibPath); MatrixPath = $scopeMatrix
            OutputPath = $scopeSelfCatalog; Strict = $true }
        $cases.Add([ordered]@{ name = 'scope-correct-only-run'; exit = $scopeSelfRun.exit; catalog = $scopeSelfCatalog
            catalogSha = (Get-Sha256 $scopeSelfCatalog) }) | Out-Null
        Assert-Check 'synthetic-scope-correct-only-and-self-name-are-not-roots' {
            Require-True ($scopeSelfRun.exit -eq 0) "scope/self run exit $($scopeSelfRun.exit)"
            $byKey = [Collections.Specialized.OrderedDictionary]::new([StringComparer]::Ordinal)
            foreach ($m in @($scopeSelfRun.catalog.mechanisms)) { $byKey[[string]$m.key] = $m }
            $d = $byKey['hooktarget:Example.Derived.Hit']
            Require-True ([string]$d.status -eq 'BOUND_NATIVE_INHERITED') "correct-only must still bind, got '$($d.status)'"
            Require-True ([string]$d.nativeIdentity.assemblySha256 -eq (Get-Sha256 $synthetic.correct)) 'correct-only identity mismatch'
            $p = $byKey['hooktarget:Example.Partial.Overloaded']
            Require-True ([string]$p.status -eq 'UNKNOWN') "local signature mismatch with an unwalked chain must be UNKNOWN, got '$($p.status)'"
            Require-True ([string]$p.status -ne 'NOT_FOUND_IN_METADATA') 'absence must never be asserted while the base chain is incomplete'
            $s = $byKey['hooktarget:Example.SelfRef.Hit']
            Require-True ($null -ne $s) 'the self-name control target is missing'
            Require-True ([string]$s.status -eq 'UNKNOWN') "a same-named self-base must not be treated as the type-system root, got '$($s.status)'"
            Require-True ([string]$s.why -match 'revisits|cycle') "the self-name reason must say the chain revisits itself: $($s.why)"
            Require-True ([string]$s.nativeIdentity.methodToken -eq '') 'the self-name control must not carry a token'
        }
        $cases.Add([ordered]@{ name = 'cecil-self-name-assembly'; path = $scopeSelf; sha256 = (Get-Sha256 $scopeSelf)
            mvid = (Get-AssemblyMvid $scopeSelf) }) | Out-Null

        Assert-Check 'legacy-scope-blind-base-chain-would-misbind' {
            # 同一份元数据：旧机制（base 只按 FullName 跳转）把 Derived.Hit 绑到 Wrong.Library 的同名 Example.Base，
            # v4 工具必须拒绝 —— 红绿配对，红例不是编造的目标，而是主审原文反例的机制复刻。
            $legacy = Get-LegacyScopeProbe -derivedPath $synthetic.derived -referencePaths @($synthetic.wrong) -typeText 'Example.Derived' -method 'Hit'
            Require-True ([string]$legacy.status -eq 'BOUND_NATIVE_INHERITED') "the legacy probe should misbind, got '$($legacy.status)'"
            Require-True ([int]$legacy.depth -eq 1) "the legacy probe should claim depth 1, got $($legacy.depth)"
            Require-True ([string]$legacy.pickedSha -eq (Get-Sha256 $synthetic.wrong)) 'the legacy probe must report the wrong assembly SHA for this control to be meaningful'
            $d = @($scopeWrong.catalog.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:Example.Derived.Hit' })[0]
            Require-True ([string]$d.status -eq 'UNKNOWN') "the v4 tool must refuse what the legacy algorithm misbinds, got '$($d.status)'"
            Require-True ([string]$d.nativeIdentity.assemblySha256 -ne (Get-Sha256 $synthetic.wrong)) 'the v4 tool must not report the wrong assembly as the identity'
        }

        Assert-Check 'legacy-self-name-base-would-be-called-a-root' {
            # 同一份元数据：旧规则把同名 self-base 当"类型系统根"，于是断言方法不存在；
            # v4 必须判成"链复访/不完整" → UNKNOWN。
            $legacySelf = Get-LegacySelfNameProbe -assemblyPath $scopeSelf -typeText 'Example.SelfRef' -method 'Hit'
            Require-True ([bool]$legacySelf.selfRule) 'the Cecil control must actually carry a same-name self-base for this control to be meaningful'
            Require-True ([string]$legacySelf.status -eq 'NOT_FOUND_IN_METADATA') "the legacy rule should assert absence, got '$($legacySelf.status)'"
            $s = @($scopeSelfRun.catalog.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:Example.SelfRef.Hit' })[0]
            Require-True ([string]$s.status -eq 'UNKNOWN') "the v4 tool must not assert absence from a same-name self-base, got '$($s.status)'"
        }

        Assert-Check 'synthetic-state-machine-groups-stay-unmodeled' {
            $c = $syn.catalog
            $gaps = @($c.modelGaps | ForEach-Object { [string]$_.group })
            foreach ($g in @('clock-and-budget', 'lease-aware-visual', 'recovery-namespace')) {
                Require-True ($gaps -contains $g) "state-machine group $g must be a listed model gap"
                $entry = $c.groupCoverage.$g
                Require-True ([string]$entry.status -eq 'SURFACE_ONLY_UNMODELED_SEMANTICS') "group $g status: $($entry.status)"
                Require-True ([int]$entry.familyKeyed -eq 0) "group $g must not claim a keyed family"
                Require-True ([int]$entry.stateSurface -ge 1) "group $g must record its declared surfaces"
            }
            $coverable = @($c.groupCoverage.PSObject.Properties | Where-Object { $_.Value.status -eq 'FAMILY_BOUND_SURFACE' })
            Require-True ($coverable.Count -ge 1) 'at least one family-bound group must exist in the fixture'
            foreach ($g in $coverable) {
                Require-True ([int]$g.Value.familyKeyed -ge 1) "family-bound group $($g.Name) has no keyed family"
            }
        }
        Assert-Check 'synthetic-file-intersection-is-not-coverage' {
            $c = $syn.catalog
            $ix = $c.matrixFileIntersection
            Require-True ([string]$ix.note -match 'does NOT verify') 'intersection note must deny row-level verification'
            $inEntryFile = @($c.mechanisms | Where-Object { [string]$_.key -eq 'hook:InstallFixtureNativeHooks' })[0]
            Require-True ([string]$inEntryFile.status -eq 'MISSING_CALLSITE') 'a candidate inside a matrix entry file must keep its own status'
            $targets = @($c.mechanisms | Where-Object { [string]$_.key -eq 'hooktarget:FixtureNative.BoundMethod' })[0]
            Require-True ([string]$targets.status -eq 'BOUND_NATIVE') 'a verified candidate keeps its metadata status'
            # 去重：族之和 == 机制总数
            $cc = $c.counts
            $sum = [int]$cc.hooks + [int]$cc.hookTargets + [int]$cc.wireMessages + [int]$cc.profiles + [int]$cc.registers + [int]$cc.ownercalls + [int]$cc.stateSurfaces
            Require-True ($sum -eq [int]$cc.mechanisms) "family sum $sum != mechanisms $($cc.mechanisms)"
            Require-True ([int]$cc.wireDeclarations -eq [int]$cc.wireMessages) 'wireDeclarations is a facet of the same mechanisms, not an extra set'
        }
        Assert-Check 'synthetic-entry-files-all-exist' {
            $missingEntryFiles = @($syn.catalog.failures | Where-Object { $_ -match 'MATRIX_ENTRY_FILE_MISSING' })
            Require-True ($missingEntryFiles.Count -eq 0) ('unexpected missing entry file: ' + ($missingEntryFiles -join '; '))
            Require-True (@($syn.catalog.groupCoverage.PSObject.Properties).Count -ge 8) 'synthetic matrix groups missing'
            foreach ($g in @($syn.catalog.groupCoverage.PSObject.Properties)) {
                Require-True ([string]$g.Value.status -in @('FAMILY_BOUND_SURFACE', 'SURFACE_ONLY_UNMODELED_SEMANTICS', 'UNMODELED')) "group $($g.Name) has an unknown status: $($g.Value.status)"
            }
        }
        # ---------------- 负控：缺输入 / 错 SHA
        $missingMatrix = Join-Path $owned.path 'missing-matrix.json'
        $missing = Invoke-Tool @{ SyntheticModel = $fixtureRoot; AssemblyPath = $syntheticNative; ReferenceAssembly = @($syntheticReference)
            MatrixPath = $missingMatrix; OutputPath = (Join-Path $owned.path 'catalog-missing.json'); Strict = $true }
        Assert-Check 'negative-missing-matrix-input-fails' {
            Require-True ($missing.exit -ne 0) 'missing matrix input did not fail the run'
            $fs = @($missing.catalog.failures)
            Require-True ((@($fs) -join ' ') -match 'MATRIX_MISSING') 'MATRIX_MISSING not reported'
        }
        $wrongSha = Invoke-Tool @{ SyntheticModel = $fixtureRoot; AssemblyPath = $syntheticNative; ReferenceAssembly = @($syntheticReference)
            MatrixPath = (Join-Path $fixtureRoot 'matrix.json'); MatrixExpectSha = ('0' * 64)
            OutputPath = (Join-Path $owned.path 'catalog-wrongsha.json'); Strict = $true }
        Assert-Check 'negative-wrong-sha-fails' {
            Require-True ($wrongSha.exit -ne 0) 'wrong expected SHA did not fail the run'
            $fs = @($wrongSha.catalog.failures)
            Require-True ((@($fs) -join ' ') -match 'MATRIX_SHA_MISMATCH') 'MATRIX_SHA_MISMATCH not reported'
        }
        # ---------------- 负控：请求了不存在的参考程序集必须显式失败（不许静默丢掉）
        # 这条控制来自本轮真实发现：pwsh -File 只会把第一个值绑给数组参数，其余被静默忽略，
        # 于是"少供给一个参考程序集"会让 base 链判定悄悄变松。工具现在必须按名字报错。
        $missingRef = Invoke-Tool @{ SyntheticModel = $fixtureRoot; AssemblyPath = $syntheticNative
            ReferenceAssembly = @($syntheticReference, (Join-Path $owned.path 'no-such-reference.dll'))
            MatrixPath = (Join-Path $fixtureRoot 'matrix.json'); OutputPath = (Join-Path $owned.path 'catalog-missing-ref.json'); Strict = $true }
        Assert-Check 'negative-missing-reference-assembly-fails' {
            Require-True ($missingRef.exit -ne 0) 'a requested reference assembly that does not exist must fail the run'
            $fs = @($missingRef.catalog.failures)
            Require-True ((@($fs) -join ' ') -match 'REFERENCE_ASSEMBLY_MISSING') 'REFERENCE_ASSEMBLY_MISSING not reported'
            Require-True ((@($fs) -join ' ') -match 'no-such-reference\.dll') 'the missing reference must be named'
        }
        # ---------------- 负控：矩阵 entry 文件缺失（真实合成，不改工具阈值）
        $missingEntryModel = Join-Path $owned.path 'model-missing-entry'
        Copy-Item -LiteralPath $fixtureRoot -Destination $missingEntryModel -Recurse
        $mxPath = Join-Path $missingEntryModel 'matrix.json'
        $mx = Get-Content -LiteralPath $mxPath -Raw | ConvertFrom-Json
        $mx.rows[0].entry = 'NoSuchFixtureFile.cs:1'
        [IO.File]::WriteAllText($mxPath, ($mx | ConvertTo-Json -Depth 6))
        $missingEntry = Invoke-Tool @{ SyntheticModel = $missingEntryModel; AssemblyPath = $syntheticNative; ReferenceAssembly = @($syntheticReference)
            MatrixPath = $mxPath; OutputPath = (Join-Path $owned.path 'catalog-missing-entry.json'); Strict = $true }
        Assert-Check 'negative-matrix-entry-file-missing-fails' {
            Require-True ($missingEntry.exit -ne 0) 'a matrix entry file that does not exist did not fail the run'
            $fs = @($missingEntry.catalog.failures)
            Require-True ((@($fs) -join ' ') -match 'MATRIX_ENTRY_FILE_MISSING') 'MATRIX_ENTRY_FILE_MISSING not reported'
            $g = $missingEntry.catalog.groupCoverage.'authority-events'
            Require-True ([string]$g.status -eq 'UNMODELED') "an entry-file-less group must be UNMODELED, got $($g.status)"
            Require-True ([int]$g.familyKeyed -eq 0) 'an entry-file-less group must not claim keyed families'
        }
        # ---------------- 负控：身份断言写错必须被抓（防止 token/声明类型静默为空）
        $badIdentityModel = Join-Path $owned.path 'model-bad-identity'
        Copy-Item -LiteralPath $fixtureRoot -Destination $badIdentityModel -Recurse
        $idPath = Join-Path $badIdentityModel 'identity-assertions.json'
        $idDoc = Get-Content -LiteralPath $idPath -Raw | ConvertFrom-Json
        $idDoc.assertions[0].declaringType = 'EtgMultiplayer.NotTheDeclaringType'
        [IO.File]::WriteAllText($idPath, ($idDoc | ConvertTo-Json -Depth 6))
        $badIdentity = Invoke-Tool @{ SyntheticModel = $badIdentityModel; AssemblyPath = $syntheticNative; ReferenceAssembly = @($syntheticReference)
            MatrixPath = (Join-Path $badIdentityModel 'matrix.json'); OutputPath = (Join-Path $owned.path 'catalog-bad-identity.json'); Strict = $true }
        Assert-Check 'negative-native-identity-mismatch-fails' {
            Require-True ($badIdentity.exit -ne 0) 'a wrong expected native identity did not fail the run'
            $fs = @($badIdentity.catalog.failures)
            Require-True ((@($fs) -join ' ') -match 'NATIVE_IDENTITY_MISMATCH') 'NATIVE_IDENTITY_MISMATCH not reported'
            Require-True ((@($fs) -join ' ') -match 'declaringType') 'the mismatch must name the declaringType field'
        }
        Assert-Check 'runner-children-are-recorded-with-real-exit' {
            $cscChildren = @($childRuns | Where-Object { $_.name -like 'csc-*' })
            Require-True ($cscChildren.Count -ge 2) "both csc compiles must be recorded as children: $($cscChildren.Count)"
            foreach ($c in $cscChildren) {
                Require-True ([bool]$c.registered -and [int]$c.pid -gt 0) "csc child without a real pid: $($c.name)"
                Require-True ([bool]$c.exited) "csc child without a terminal state: $($c.name)"
                Require-True ([int]$c.exitCode -eq 0) "csc child exit code: $($c.name) -> $($c.exitCode)"
                Require-True (-not [bool]$c.timedOut) "csc child timed out: $($c.name)"
            }
            $tools = @($childRuns | Where-Object { $_.name -like 'tool-*' })
            Require-True ($tools.Count -ge 1) 'tool invocations must be recorded as children'
            foreach ($c in $tools) {
                Require-True ([bool]$c.registered -and [int]$c.pid -gt 0) "tool child without a real pid: $($c.name)"
                Require-True ([bool]$c.exited) "tool child without a terminal state: $($c.name)"
                Require-True (-not [bool]$c.timedOut) "tool child timed out: $($c.name)"
            }
            $stepNotes.Add("children recorded=$(@($childRuns).Count) csc=$($cscChildren.Count) tools=$($tools.Count)") | Out-Null
        }
    }

    $script:status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
} catch {
    $failures.Add('runner-exception :: ' + $_.Exception.Message) | Out-Null
    $script:status = 'BLOCKED'
} finally {
    # 语义异常也必须走完：结束围栏 → 清理（含"部分创建"根）→ 结果 CreateNew → 读回校验。
    if ($null -ne $fenceBefore) {
        try {
            $fenceAfter = Get-PathSetDigest (Get-InputFencePaths)
            foreach ($d in @(Get-FenceDrift $fenceBefore $fenceAfter)) { $fenceDrift.Add($d) | Out-Null }
            if ($fenceDrift.Count -gt 0) { $failures.Add('INPUT_FENCE_DRIFT: ' + ($fenceDrift -join '; ')) | Out-Null }
            $stepNotes.Add("input fence after: digest=$($fenceAfter.digest) drift=$($fenceDrift.Count)") | Out-Null
        } catch {
            $failures.Add('input fence after failed: ' + $_.Exception.Message) | Out-Null
        }
    }
    try {
        if ($owned) {
            $cleanupRecord = Remove-OwnedRoot -record $owned
        } elseif ($script:partialCreation -and $script:partialCreation.directoryCreated) {
            # 目录已建但 nonce 写失败：按真实路径清理，残留必须留痕
            $cleanupRecord = Remove-OwnedRoot -record ([ordered]@{ path = $script:partialCreation.resolved
                    nonce = $null; creation = $script:partialCreation })
        } else {
            $cleanupRecord = [ordered]@{ attempted = $false; removed = $false; bytesBefore = 0; filesBefore = 0
                bytesAfter = $null; filesAfter = $null; bytesAfterSource = 'not-applicable'; residualPaths = @()
                residualBytes = $null; blockedReason = 'no owned root was created' }
        }
    } catch {
        $cleanupRecord = [ordered]@{ attempted = $true; removed = $false; bytesBefore = $null; filesBefore = $null
            bytesAfter = $null; filesAfter = $null; bytesAfterSource = 'unknown'; residualPaths = @()
            residualBytes = $null; blockedReason = 'cleanup threw: ' + $_.Exception.Message }
    }
    # 本轮额外自建根（selftest 的 nonce / locked / unknown-child 探针）：finally 里独立收尾。
    # 任何 Require/异常提前抛出都不会让它们变成无人认领的残留；收不掉就如实进 failures（整轮非 0）。
    $extraCleanup = [Collections.Generic.List[object]]::new()
    $extraRootsOut = [Collections.Generic.List[object]]::new()
    foreach ($rec in @(Invoke-ExtraRootCleanup $failures)) { $extraCleanup.Add($rec) | Out-Null; $extraRootsOut.Add($rec) | Out-Null }
    $extraRootsField = [object[]]@($extraRootsOut.ToArray())
    $finalStatus = if ($failures.Count -gt 0) { 'FAIL' } else { $script:status }
    if ($KeepTemp -and $cleanupRecord.blockedReason -eq 'KeepTemp requested') { $finalStatus = 'KEPT_TEMP' }
    $script:status = $finalStatus
    if ($finalStatus -eq 'PASS' -and (($null -eq $cleanupRecord) -or (-not $cleanupRecord.removed))) {
        $script:status = 'BLOCKED'
        $failures.Add('cleanup did not remove the owned root') | Out-Null
    }
    try {
        $payload = Get-RoundResultObject
        $durable = Join-Path $localRoot ("result-$stamp-$($invocationId.Substring(0,8)).json")
        $written = Write-RoundResult -payload $payload -path $durable
        $verifyError = Test-WrittenResult -path $written.path -payload $payload
        if ($verifyError) { $resultErrors.Add($verifyError) | Out-Null }
        Write-Output ("RESULT " + $written.path + " sha=" + $written.sha256 + " status=" + $script:status)
    } catch {
        $resultErrors.Add('result write failed: ' + $_.Exception.Message) | Out-Null
    }
    Write-Output ("SYNC-MECHANISM-INVENTORY checks=$checks failures=$($failures.Count) status=$($script:status)")
    Write-Output ("CLEANUP removed=$($cleanupRecord.removed) attempted=$($cleanupRecord.attempted) bytesBefore=$($cleanupRecord.bytesBefore) filesBefore=$($cleanupRecord.filesBefore) bytesAfter=$($cleanupRecord.bytesAfter) bytesAfterSource=$($cleanupRecord.bytesAfterSource) residual=$(@($cleanupRecord.residualPaths).Count) reason=$($cleanupRecord.blockedReason)")
    if ($fenceBefore) { Write-Output ("FENCE files=$($fenceBefore.files) drift=$($fenceDrift.Count)") }
    $extraResidual = 0
    foreach ($r in @($extraRootsField)) { if (-not [bool]$r.removed) { $extraResidual++ } }
    Write-Output ("EXTRA-ROOTS count=$(@($extraRootsField).Count) residual=$extraResidual bytesAfter=$((@($extraRootsField) | ForEach-Object { [int64]$_.bytesAfter }) -join ',')")
    foreach ($f in $failures) { Write-Output ("FAIL " + $f) }
    foreach ($e in $resultErrors) { Write-Output ("RESULT-ERROR " + $e) }
}
$bad = ($failures.Count -gt 0) -or ($resultErrors.Count -gt 0) -or ($null -eq $cleanupRecord) -or
    (-not $cleanupRecord.removed) -or ([string]$cleanupRecord.bytesAfterSource -eq 'unknown') -or ($extraResidual -gt 0) -or ($script:status -notin @('PASS', 'KEPT_TEMP'))
if ($bad) { exit 1 }
if ($script:status -eq 'KEPT_TEMP') { exit 2 }
exit 0
