# Gitea #22 · 装备状态原生 primitive 编解码 runner（tracked，可独立执行）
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

    [switch]$ExpectFailure,
    [ValidateSet('none', 'null-tag-dropped', 'null-folded-to-empty-string', 'decoder-accepts-any-tag')][string]$Mutate = 'none',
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
$equipmentSource = Join-Path $project 'src\EtgMultiplayerPickupState.cs'
$ownsRoot = $true
$tempBase = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$Out = Join-Path $tempBase ('etgm-issue22-equipment-state-' + [guid]::NewGuid().ToString('N'))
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
    $script:fenceOk = $true
    $script:fenceError = ""
    $script:runError = ""
    $script:inputIdentity = @()
    $script:copyChecks = @()
    $script:positiveChecks = 0
    $script:mutantChecks = 0
    $script:mutantRecords = @()
$script:caseRecords = @()
$script:spanProof = @()
    $script:productAssertions = @()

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
    $rec = [pscustomobject]@{ tag = $Tag; pid = $proc.Id; terminated = $false; timedOut = $false; drained = $false; exitCode = $null; startedAt = $(try { $proc.StartTime.ToString('o') } catch { 'unknown' }); identity = $proc.Id }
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
    # Only a genuine "no such process" may count as gone.  Any other scan failure
    # (denied, provider error, unknown) is UNKNOWN and must refuse deletion.
    foreach ($c in $script:children) {
        if ($c.terminated -ne $true -or $c.drained -ne $true) { return $false }
        if ([string]::IsNullOrWhiteSpace($c.startedAt) -or $c.startedAt -eq 'unknown') { return $false }
        try { $live = Get-Process -Id $c.pid -ErrorAction Stop }
        catch {
            # The exception type alone is not enough: only the documented
            # "NoProcessFoundForGivenId" failure may count as gone.
            $e = $_.Exception
            $noSuch = ($e -is [System.Management.Automation.ItemNotFoundException]) -or ($e -is [Microsoft.PowerShell.Commands.ProcessCommandException])
            if (-not $noSuch -or $_.FullyQualifiedErrorId -notlike 'NoProcessFoundForGivenId*') { return $false }
            $live = $null
        }
        if ($null -ne $live) { return $false }
    }
    return $true
}
function Invoke-OwnedRootCleanup([string]$Root) {
    # This round may only delete its own GUID-reserved Temp root; anything else is BLOCKED.
    $resolvedRoot = [IO.Path]::GetFullPath($Root)
    if ($resolvedRoot -ne $Out) {
        $script:cleanupNote = 'BLOCKED'
        if ($script:exitCode -eq 0) { $script:exitCode = 3 }
        Write-Output ("CLEANUP-BLOCKED root is not this round's own reserved root: " + $resolvedRoot)
        return
    }
    if (-not (Test-Path -LiteralPath $Root)) { $script:cleanupNote = 'none'; Write-Output 'CLEANUP none: 目标从未建立'; return }
    $script:bytesBefore = Get-TreeBytes $Root
    $chain = Get-PathChainReparse -Start $Root
    $links = @(Get-ReparseChildren -Path $Root)
    $kidsOk = (Test-ChildrenAllConfirmed)
    if ($null -ne $chain.Bad -or $links.Count -gt 0 -or -not $kidsOk) {
        $script:bytesAfter = Get-TreeBytes $Root
        $script:cleanupNote = 'BLOCKED'
        if ($script:exitCode -eq 0) { $script:exitCode = 3 }
        Write-Output ("CLEANUP-BLOCKED badChain={0} reparseChildren={1} childrenAllConfirmed={2} residual={3} bytes={4}" -f `
                $chain.Bad, $links.Count, $kidsOk, $Root, $script:bytesAfter)
        return
    }
    [System.IO.Directory]::Delete($resolvedRoot, $true)
    $script:bytesAfter = Get-TreeBytes $Root
    $script:cleanupNote = $(if (Test-Path -LiteralPath $Root) { 'residual' } else { 'deleted' })
    if ($script:cleanupNote -ne 'deleted' -and $script:exitCode -eq 0) { $script:exitCode = 3 }
    Write-Output ("CLEANUP before={0} after={1} deleted={2} ancestorsChecked={3} reparseChildren=0 residual={4} childrenAllConfirmed={5} standaloneSelfClean={6}" -f `
            $script:bytesBefore, $script:bytesAfter, ($script:bytesBefore - $script:bytesAfter), $chain.Levels, $script:cleanupNote, $kidsOk, $true)
}


# ---- 生成前预检：输出根的上游逐级查重解析点；任何一级是 junction/reparse 就**不生成**（exit 9）----
$preflightBase = $tempBase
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
    $source = Join-Path $project 'src\EtgMultiplayerPickupState.cs'
    $fixtureFile = Join-Path $project 'tests\EquipmentStatePrimitiveTests.cs'
    $runnerPath = $PSCommandPath
    $roslynRoot = Join-Path $project 'tools/sync_audit/bin/Debug/net8.0'
    $roslynCoreSrc = Join-Path $roslynRoot 'Microsoft.CodeAnalysis.dll'
    $roslynCSharpSrc = Join-Path $roslynRoot 'Microsoft.CodeAnalysis.CSharp.dll'
    # Every real input: product source, fixture, this runner, the compiler, the running shell and
    # the Roslyn assemblies the extractor loads.  Missing input is a hard failure, never a skip.
    $inputs = @($source, $fixtureFile, $runnerPath, $cscPath, $pwshPath, $roslynCoreSrc, $roslynCSharpSrc)
    foreach ($p in $inputs) { if (-not (Test-Path -LiteralPath $p)) { Fail 6 "missing real input: $p" } }
    foreach ($inputPath in $inputs) {
        $sha = (Get-FileHash -LiteralPath $inputPath -Algorithm SHA256).Hash
        $script:fenceBefore[$inputPath] = $sha
        $script:inputIdentity += [ordered]@{ path = $inputPath; sha256 = $sha; bytes = (Get-Item -LiteralPath $inputPath).Length }
    }

    $manifest = foreach ($inputPath in $inputs) {
        $target = Join-Path $Out (Split-Path -Leaf $inputPath)
        Copy-Item -LiteralPath $inputPath -Destination $target -Force
        $copySha = (Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash
        $srcSha = $script:fenceBefore[$inputPath]
        if ($copySha -cne $srcSha) { Fail 4 ("snapshot copy differs from the fenced source: " + $inputPath) }
        $script:copyChecks += [ordered]@{ source = $inputPath; copy = $target; sha256 = $copySha; equal = $true }
        [ordered]@{ source = $inputPath; snapshot = $target; sha256 = $copySha; bytes = (Get-Item -LiteralPath $target).Length }
    }
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'inputs.json') -Encoding utf8NoBOM

    try { Add-Type -Path (Join-Path $Out 'Microsoft.CodeAnalysis.dll'); Add-Type -Path (Join-Path $Out 'Microsoft.CodeAnalysis.CSharp.dll') }
    catch { Fail 6 ("Roslyn 程序集加载失败（跨度实证是硬要求，不许跳过）：" + $_.Exception.Message) }

    $text = [IO.File]::ReadAllText((Join-Path $Out 'EtgMultiplayerPickupState.cs'))
    # Every extracted part is a single member declaration, so the Roslyn span proof can
    # verify it verbatim.  A multi-member block is never called "a member".
    $coreParts = @()
    foreach ($pattern in @('(?m)^\s*(private const int MaxPickupStateBytes = \d+;)\s*$',
            '(?m)^\s*(private const int PickupStateMinimum = \d+;)\s*$',
            '(?m)^\s*(private static readonly FieldInfo PassivePickedThisRun = [^;]+;)\s*$',
            '(?m)^\s*(private static readonly FieldInfo ActivePickedThisRun = [^;]+;)\s*$',
            '(?m)^\s*(private bool applyingPickupState;)\s*$')) {
        $hit = [regex]::Match($text, $pattern)
        if (-not $hit.Success) { Fail 6 ('member anchor missing: ' + $pattern) }
        $coreParts += $hit.Groups[1].Value
    }
    foreach ($anchor in @('private sealed class PickupState',
            'private static byte EquipmentKind(PickupObject pickup)',
            'private static PickupState CapturePickupState(PickupObject pickup)',
            'private static PickupState CapturePickupStateCore(PickupObject pickup, bool preserveMergedGun)',
            'private static byte[] EncodePickupState(PickupState state)',
            'private static PickupState DecodePickupState(byte[] packet, int offset, int length)')) {
        $coreParts += (Extract $text $anchor)
    }
    $spanIndex = Get-MemberSpanIndex -Text $text
    $spanVerified = @(); $spanFailed = @()
    foreach ($part in $coreParts) {
        $key = $part.Trim()
        if ($spanIndex.ContainsKey($key)) {
            $hit = $spanIndex[$key]
            $spanVerified += [ordered]@{ startLine = $hit.startLine; endLine = $hit.endLine; chars = $part.Length }
        }
        else { $spanFailed += $part.Substring(0, [Math]::Min(60, $part.Length)) }
    }
    if ($spanFailed.Count -gt 0) { Fail 6 ("Roslyn 跨度实证失败：{0} 个抽取片段不是完整成员声明" -f $spanFailed.Count) }
    $script:spanProof = @($spanVerified)
    Write-Output ("SPAN-PROOF members={0} verified-by=roslyn-syntax-tree" -f $spanVerified.Count)

    $adapter = "using System;`nusing System.Collections.Generic;`nusing System.IO;`nusing System.Reflection;`nusing System.Text;`nusing UnityEngine;`nnamespace EtgMultiplayer`n{`n    public partial class EtgMultiplayerPlugin`n    {`n" + ($coreParts -join "`n") + "`n    }`n}`n"
    $fixtureCopy = Join-Path $Out 'EquipmentStatePrimitiveTests.cs'

    function Register-Attempt([string]$Name, [string]$Stage, [object]$Result, [string]$ExeSha, [string]$Note) {
        $script:caseRecords += [ordered]@{ name = $Name; stage = $Stage; note = $Note
            exit = $(if ($null -ne $Result) { $Result.exitCode } else { $null })
            stdout = $(if ($null -ne $Result) { $Result.stdout } else { '' })
            stderr = $(if ($null -ne $Result) { $Result.stderr } else { '' })
            exeSha256 = $ExeSha; checks = 0; productFail = 0; killed = $false; consistent = $false }
    }
    function Invoke-Case([string]$Name, [string]$AdapterText, [string]$ExpectSignal, [int]$ExpectedExit) {
        $dir = Join-Path $Out $Name
        $null = New-Item -ItemType Directory -Path $dir -Force
        [IO.File]::WriteAllText((Join-Path $dir 'production-adapters.cs'), $AdapterText, [Text.UTF8Encoding]::new($false))
        Copy-Item -LiteralPath $fixtureCopy -Destination (Join-Path $dir 'EquipmentStatePrimitiveTests.cs') -Force
        $exe = Join-Path $dir 'equip.exe'
        $compile = Invoke-Bounded -File $cscPath -ArgList @('-nologo', '-langversion:5', '-target:exe', '-optimize+', ('-out:' + $exe),
            (Join-Path $dir 'production-adapters.cs'), (Join-Path $dir 'EquipmentStatePrimitiveTests.cs')) -TimeoutSec $CompileTimeoutSeconds -Tag ('csc-' + $Name)
        $exeSha = $(if (Test-Path -LiteralPath $exe) { (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash } else { '' })
        if ($compile.timedOut -or -not $compile.terminated -or -not $compile.drained) { Register-Attempt $Name 'compile-infra' $compile $exeSha 'compile did not reach a terminal drained state'; Fail 7 ("compile infra failure " + $Name) }
        if ($compile.exitCode -ne 0) { Register-Attempt $Name 'compile-failed' $compile $exeSha ('csc exit=' + $compile.exitCode); Fail 7 ("fixture compile failed (infra, not product red) " + $Name + " :: " + $compile.stdout) }
        $run = Invoke-Bounded -File $exe -ArgList @() -TimeoutSec $TestTimeoutSeconds -Tag ('run-' + $Name)
        if ($run.timedOut -or -not $run.terminated -or -not $run.drained) { Register-Attempt $Name 'run-infra' $run $exeSha 'run did not reach a terminal drained state'; Fail 7 ("run infra failure " + $Name) }
        # Windows emits CRLF; split structurally so a trailing CR can never hide a contract line.
        $lines = @($run.stdout -split "\r?\n")
        $asserts = @(); $error = ''; $productFail = 0; $checks = 0; $seenFail = $false; $seenChecks = $false
        foreach ($line in $lines) {
            if ($line -match '^ASSERT (.+) (PASS|FAIL)$') { $asserts += [ordered]@{ id = $Matches[1]; result = $Matches[2] } }
            elseif ($line -match '^PRODUCT-ERROR (.+)$') { $error = $Matches[1] }
            elseif ($line -match '^PRODUCT-FAIL (\d+)$') { $productFail = [int]$Matches[1]; $seenFail = $true }
            elseif ($line -match '^CHECKS (\d+)$') { $checks = [int]$Matches[1]; $seenChecks = $true }
        }
        $failed = @($asserts | Where-Object { $_.result -eq 'FAIL' } | ForEach-Object { $_.id })
        $signal = if ($error) { 'error:' + $error } elseif ($failed.Count -gt 0) { 'assert:' + ($failed -join ',') } else { 'none' }
        # The fixture contract must be readable: a product that produces no ASSERT and no
        # PRODUCT-ERROR line is a broken format contract, not a silent pass.
        if ($asserts.Count -eq 0 -and $error.Length -eq 0) { Register-Attempt $Name 'format-contract' $run $exeSha 'no ASSERT and no PRODUCT-ERROR line'; Fail 7 ("no ASSERT lines parsed (fixture contract broken) " + $Name + " :: " + $run.stdout) }
        if ($seenChecks -and $checks -gt 0 -and $asserts.Count -ne $checks) { Register-Attempt $Name 'assert-count' $run $exeSha ("ASSERT {0} != CHECKS {1}" -f $asserts.Count, $checks); Fail 7 ("ASSERT count {0} != CHECKS {1} for {2}" -f $asserts.Count, $checks, $Name) }
        if ($seenFail -eq $false -and $error.Length -eq 0) { Register-Attempt $Name 'no-product-fail' $run $exeSha 'no PRODUCT-FAIL line'; Fail 7 ("no PRODUCT-FAIL line parsed for " + $Name) }
        # Reaching this point already proves the compile succeeded and no infra gate tripped
        # (those paths Fail 7 above), so the kill decision can rely on the product exit code,
        # the ASSERT/CHECKS/PRODUCT-FAIL consistency and the exact target signal.
        $productExitOk = ($run.exitCode -eq $ExpectedExit)
        $consistent = ($checks -gt 0 -or $run.exitCode -eq 3) -and (
            ($run.exitCode -eq 0 -and $productFail -eq 0 -and $error.Length -eq 0) -or
            ($run.exitCode -eq 2 -and $productFail -gt 0 -and $error.Length -eq 0 -and $failed.Count -eq $productFail) -or
            ($run.exitCode -eq 3 -and $error.Length -gt 0))
        $signalMatch = ($ExpectSignal -ne '') -and $signal.StartsWith($ExpectSignal, [StringComparison]::Ordinal)
        $record = [pscustomobject]@{ name = $Name; exit = $run.exitCode; checks = $checks; productFail = $productFail
            failed = $failed; error = $error; signal = $signal; asserts = $asserts; log = $run.stdout
            expect = $ExpectSignal; expectedExit = $ExpectedExit; compileOk = $true; infraOk = $true
            productExitOk = $productExitOk; consistent = $consistent
            killed = ($true -and $true -and $productExitOk -and $consistent -and $signalMatch) }
        # Evidence is registered here, before any caller-side Fail can abort the round.
        $script:caseRecords += [ordered]@{ name = $Name; stage = 'product'; note = ''; exeSha256 = $exeSha; stderr = $run.stderr; exit = $run.exitCode; expectedExit = $ExpectedExit; checks = $checks
            productFail = $productFail; failed = @($failed); error = $error; signal = $signal; expect = $ExpectSignal
            consistent = [bool]$consistent; killed = [bool]$record.killed; log = $run.stdout }
        if ($Name -ne 'positive') { $script:mutantRecords += $script:caseRecords[-1] } else { $script:positiveChecks = $checks }
        $script:mutantChecks = [int](@($script:caseRecords | Where-Object { $_.name -ne 'positive' } | ForEach-Object { $_.checks }) | Measure-Object -Sum).Sum
        return $record
    }

    $positive = Invoke-Case -Name 'positive' -AdapterText $adapter -ExpectSignal '' -ExpectedExit 0
    $script:productAssertions = @($positive.asserts)
    if ($positive.error.Length -gt 0) { Fail 7 ("unexpected product exception is not a product red: " + $positive.error) }
    if (-not $positive.consistent -or $positive.exit -ne 0 -or $positive.productFail -ne 0 -or $positive.checks -lt 20) {
        Fail 1 ("positive product control is red: exit={0} productFail={1} checks={2} failed={3}" -f $positive.exit, $positive.productFail, $positive.checks, ($positive.failed -join ','))
    }
    Write-Output ("POSITIVE checks={0} productFail=0 exit=0" -f $positive.checks)

    $mutantResults = @()
    if ($Mutate -ne 'none') {
        $mutAdapters = @{
            'null-tag-dropped' = $adapter.Replace('else if (value == null) { writer.Write((byte)5); }', '')
            'null-folded-to-empty-string' = $adapter.Replace('else if (value == null) { writer.Write((byte)5); }', 'else if (value == null) { writer.Write((byte)4); writer.Write((ushort)0); }')
            'decoder-accepts-any-tag' = $adapter.Replace('else if (tag == 5) state.extra.Add(null);', 'else if (tag >= 1) state.extra.Add(null);')
        }
        $expects = @{
            'null-tag-dropped' = 'error:InvalidDataException: Equipment state contains an unsupported primitive.'
            'null-tag-dropped-exit' = 3
            'null-folded-to-empty-string' = 'assert:the receiver sees null, not an empty string'
            'decoder-accepts-any-tag' = 'assert:an unknown wire tag is still refused'
        }
        $mutated = $mutAdapters[$Mutate]
        if ($null -eq $mutated -or $mutated -eq $adapter) { Fail 6 ("mutation anchor did not apply: " + $Mutate) }
        $script:mutation.applied = $true
        $script:mutation.from = 'null tag 5 present'
        $script:mutation.to = $Mutate
        $expectedExit = if ($Mutate -eq 'null-tag-dropped') { 3 } else { 2 }
        $mr = Invoke-Case -Name ('mutant-' + $Mutate) -AdapterText $mutated -ExpectSignal $expects[$Mutate] -ExpectedExit $expectedExit
        $mutantResults += $mr
        Write-Output ("MUTANT {0} exit={1} expectedExit={2} signal={3} expected={4} killed={5} checks={6}" -f $Mutate, $mr.exit, $mr.expectedExit, $mr.signal, $mr.expect, $mr.killed, $mr.checks)
        if (-not $mr.killed) { Fail 1 ("mutant survived (its product signal did not match the expected one): " + $Mutate) }
        $script:mutationKilled = $true
    }

    $script:testPassed = $true
    $script:testExit = 0
    $script:compileExit = 0
    $script:testLog = @($positive.log)
    $script:failures = @()
    $script:memberCount = $coreParts.Count
    $script:spanVerified = @($spanVerified)
    $script:executableSha = (Get-FileHash -LiteralPath (Join-Path (Join-Path $Out 'positive') 'equip.exe')).Hash
    # mutantRecords already registered per case inside Invoke-Case (evidence survives an early Fail)
    Write-Output ($positive.log -join "`n")
    Write-Output ("EQUIPMENT-STATE-PRIMITIVES out={0} positiveChecks={1} mutants={2} mutantChecks={3} spanProof={4}/{5}" -f `
            $Out, $script:positiveChecks, @($mutantResults).Count, $script:mutantChecks, $spanVerified.Count, $coreParts.Count)
}catch {
    if ($script:exitCode -eq 0) { $script:exitCode = 8 }
    $script:runError = $_.Exception.Message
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
            $script:fenceOk = $false
            if ($script:exitCode -eq 0) { $script:exitCode = 4 }
            Write-Output ("FENCE inputs={0} DRIFT {1}" -f $script:fenceBefore.Count, ($script:drift -join ';'))
        }
        else { Write-Output ("FENCE inputs={0} OK 全部实际输入逐字节未变" -f $script:fenceBefore.Count) }
    }
    catch {
        $script:fenceOk = $false
        $script:fenceError = $_.Exception.Message
        if ($script:exitCode -eq 0) { $script:exitCode = 4 }
        Write-Output ("FENCE-FAIL 身份重算抛错（不许当通过）：{0}" -f $_.Exception.Message)
    }

    # ---- 本轮启动的每个 child 都必须已终态且排空 ----
    foreach ($c in $script:children) {
        try { $live = Get-Process -Id $c.pid -ErrorAction Stop }
        catch { $e = $_.Exception; $noSuch = ($e -is [System.Management.Automation.ItemNotFoundException]) -or ($e -is [Microsoft.PowerShell.Commands.ProcessCommandException])
                if ($noSuch -and $_.FullyQualifiedErrorId -like 'NoProcessFoundForGivenId*') { $live = $null } else { $live = 'UNKNOWN' } }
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
    $script:childrenConfirmedFinal = $false
    try { $script:childrenConfirmedFinal = [bool](Test-ChildrenAllConfirmed) }
    catch { $script:childrenConfirmedFinal = $false; $script:failures += ('children gate threw during payload assembly: ' + $_.Exception.Message) }
    $payload = [ordered]@{
        kind = 'equipment-state-primitives'; expectFailure = $ExpectFailure.IsPresent
        testPassed = [bool]$script:testPassed
        passed = [bool]($script:exitCode -eq 0)
        wholeRunStatus = $(if ($script:exitCode -eq 0) { 'ok' } else { 'exit-' + $script:exitCode })
        cleanup = [ordered]@{ note = $script:cleanupNote; ownsRoot = $ownsRoot; bytesBefore = $script:bytesBefore; bytesAfter = $script:bytesAfter
                              residual = $(if ($rootExists) { $Out } else { 'none' }) }
        compileExit = $script:compileExit; testExit = $script:testExit
        positiveChecks = $script:positiveChecks; mutantChecks = $script:mutantChecks; mutants = @($script:mutantRecords)
        mutation = $script:mutation; mutationExpectsRed = ($Mutate -ne 'none'); mutationKilled = [bool]$script:mutationKilled
        protocol = $(if ($null -ne $revision) { [int]$revision } else { 0 })
        nativeUnityExecution = $false; harmonyExecution = $false; runError = $script:runError; productAssertions = @($script:productAssertions)
        productMethods = 'actual extracted codec members only (PickupState, EquipmentKind, capture/encode/decode)'
        spanProof = [ordered]@{ verified = @($script:spanVerified).Count; total = $script:memberCount; by = 'roslyn-syntax-tree'; members = @($script:spanVerified) }
        inputsIdentity = @($script:inputIdentity); copiesVerified = @($script:copyChecks).Count; copyRows = @($script:copyChecks)
        fixtureBoundaries = 'UnityEngine/game stubs for the offline codec only; no Unity native body, no transport, no persistence writer'
        childrenAllConfirmed = [bool]$script:childrenConfirmedFinal
        cases = @($script:caseRecords); spanProofRows = @($script:spanProof)
        fence = [ordered]@{ inputs = $script:fenceBefore.Count; drift = @($script:drift); ok = [bool]$script:fenceOk; error = $script:fenceError }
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
            $allowedReceiptRoot = [IO.Path]::GetFullPath((Join-Path $project 'local\issue22'))
            if (-not $ReceiptDir) { $ReceiptDir = $allowedReceiptRoot }
            $ReceiptDir = [IO.Path]::GetFullPath($ReceiptDir)
            $sep = [IO.Path]::DirectorySeparatorChar
            $insideReceiptRoot = ($ReceiptDir -eq $allowedReceiptRoot) -or $ReceiptDir.StartsWith($allowedReceiptRoot + $sep, [StringComparison]::OrdinalIgnoreCase)
            if (-not $insideReceiptRoot) { $resultWriteFail = $true; Write-Output 'RECEIPT-REFUSED outside local/issue22' }
            # The receipt directory is a real write target: refuse a reparse chain before creating it,
            # and never write a receipt when this round's own cleanup was not confirmed.
            $rc = Get-PathChainReparse -Start $ReceiptDir
            if ($null -ne $rc.Bad) { $resultWriteFail = $true; Write-Output ("RECEIPT-REFUSED reparse in chain: " + $rc.Bad) }
            elseif ($script:cleanupNote -eq 'BLOCKED' -or $script:cleanupNote -eq 'FAIL') { $resultWriteFail = $true; Write-Output 'RECEIPT-REFUSED cleanup not confirmed' }
            elseif (-not $resultWriteFail -and -not (Test-Path -LiteralPath $ReceiptDir)) { $null = New-Item -ItemType Directory -Path $ReceiptDir }
            if (-not $resultWriteFail -and (Test-Path -LiteralPath $Out)) { $resultWriteFail = $true; Write-Output 'RECEIPT-REFUSED root still present after cleanup (not re-verified)' }
            $payload.selfCleanedRoot = $Out
            if ($resultWriteFail) { Write-Output 'RECEIPT-SKIPPED no write attempted on a refused receipt path' }
            $target = Join-Path $ReceiptDir ('equipment-state-standalone-' + [guid]::NewGuid().ToString('N').Substring(0, 8) + '.json')
            if ($resultWriteFail) { $target = '' }
            $json = $payload | ConvertTo-Json -Depth 8
            $bytes = [Text.Encoding]::UTF8.GetBytes($json)
            if (-not $resultWriteFail) {
                $fs = [IO.File]::Open($target, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
                try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
                $readBack = [IO.File]::ReadAllText($target) | ConvertFrom-Json
                if ($null -eq $readBack -or $readBack.passed -isnot [bool]) { $resultWriteFail = $true }
            }
            Write-Output ("RECEIPT {0} bytes={1} mode=CreateNew testPassed={2} passed={3} status={4} cleanup={5} selfCleanedRoot={6}" -f `
                    $target, $bytes.Length, $script:testPassed, $payload.passed, $payload.wholeRunStatus, $script:cleanupNote, $Out)
        }
    }
    catch { $resultWriteFail = $true; Write-Output ("RESULT-FAIL（不许当通过）：{0}" -f $_.Exception.Message) }
    if ($resultWriteFail -and $script:exitCode -eq 0) { $script:exitCode = 5 }
    Write-Output ("EQUIPMENT-STATE-FINAL exit={0} testPassed={1} cleanup={2} fenceDrift={3} children={4} childrenAllConfirmed={5}" -f `
            $script:exitCode, $script:testPassed, $script:cleanupNote, $script:drift.Count, @($script:children).Count, [bool]$script:childrenConfirmedFinal)
}
exit $script:exitCode


