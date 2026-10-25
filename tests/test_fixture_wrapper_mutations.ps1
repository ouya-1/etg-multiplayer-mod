#Requires -Version 7.0
# 参数化变异负控：对 9 个 fixture wrapper 逐一复制到临时目录、删掉一行「声明/转发」，
# 断言同一个 binding 门必须变红，且失败信息带三点（fixture / key / wrapper）。
# 生命周期：每个 mutant 用独立的 build/mut-<GUID>，跑完在 finally 里删除，并把「已删除」写成 check。
param([string]$RepoRoot = (Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference = 'Stop'
$gate = Join-Path $RepoRoot 'tests/check-fixture-launcher-binding.ps1'
$fixtures = Join-Path $RepoRoot 'tests/fixtures'
$build = Join-Path $RepoRoot 'build'
$pwshExe = (Get-Process -Id $PID).Path
$targets = @(
    @{ name = 'template'; dir = 'boss-presentation-template' },
    @{ name = 'beholster'; dir = 'boss-presentation-beholster-room' },
    @{ name = 'bulletking'; dir = 'boss-presentation-bulletking-room' },
    @{ name = 'dragun'; dir = 'boss-presentation-dragun-room' },
    @{ name = 'gorgun'; dir = 'boss-presentation-gorgun-room' },
    @{ name = 'ammoconda'; dir = 'boss-presentation-ammoconda-room' },
    @{ name = 'gull'; dir = 'boss-presentation-gull-room' },
    @{ name = 'highpriest'; dir = 'boss-presentation-highpriest-room' },
    @{ name = 'treadnaught'; dir = 'boss-presentation-treadnaught-room' }
)
$checks = [Collections.Generic.List[object]]::new()
$mutantRoots = [Collections.Generic.List[string]]::new()
function Check([string]$Name,[bool]$Ok,[string]$Detail = '') { $checks.Add([pscustomobject]@{name=$Name;ok=$Ok;detail=$Detail}) }

function Invoke-Gate([string]$Root, [string]$Only) {
    $out = & $pwshExe -NoProfile -File $gate -Root $Root -Only $Only 2>&1 | Out-String
    $code = $LASTEXITCODE
    $json = $null
    # 门输出 = JSON + 一行人读摘要；只截取第一个 { 到最后一个 } 之间的 JSON。
    $first = $out.IndexOf('{')
    $last = $out.LastIndexOf('}')
    if ($first -ge 0 -and $last -gt $first) {
        try { $json = $out.Substring($first, $last - $first + 1) | ConvertFrom-Json } catch { $json = $null }
    }
    return [pscustomobject]@{ exitCode = $code; json = $json; text = $out }
}

function New-MutantRoot([string]$Dir, [string]$Kind) {
    $root = Join-Path $build ('mut-' + [Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $root -Force
    $mutantRoots.Add($root)
    Copy-Item -LiteralPath (Join-Path $fixtures $Dir) -Destination $root -Recurse -Force
    return [pscustomobject]@{ root = $root; wrapper = (Join-Path (Join-Path $root $Dir) 'run.ps1'); dir = $Dir }
}

function Get-FailureMessage($json, [string]$Token) {
    if ($null -eq $json) { return '' }
    $row = @($json.assertions | Where-Object { $_.token -eq $Token }) | Select-Object -First 1
    if ($null -eq $row) { return '' }
    if ($row.PSObject.Properties.Name -contains 'message') { return [string]$row.message }
    return ''
}

$positiveGreen = 0
$mutationARed = 0
$mutationBApplicable = 0
$mutationBRed = 0
try {
    foreach ($target in $targets) {
        $pos = Invoke-Gate $fixtures $target.name
        $ok = ($pos.exitCode -eq 0 -and $pos.json -and $pos.json.status -eq 'PASS')
        if ($ok) { $positiveGreen++ }
        Check ('positive green: ' + $target.name) $ok ('status=' + $(if ($pos.json) { $pos.json.status } else { 'no-json' }))
    }

    # 变异 A（9/9 通用）：删掉 $arguments 里的 RoutePlan 转发行
    foreach ($target in $targets) {
        $mut = New-MutantRoot $target.dir 'routeplan'
        $text = Get-Content -LiteralPath $mut.wrapper -Raw
        $m = [regex]::Match($text, '(?m)^\s*RoutePlan\s*=.*$')
        if (-not $m.Success) { Check ('mutation A pattern: ' + $target.name) $false 'no RoutePlan binding'; continue }
        $mutated = $text.Remove($m.Index, $m.Length)
        Set-Content -LiteralPath $mut.wrapper -Value $mutated -Encoding UTF8
        $res = Invoke-Gate $mut.root $target.name
        $token = 'WRAPPER_' + $target.name.ToUpperInvariant() + '_ARGUMENTS_HAS_ROUTE_PLAN'
        $red = ($res.exitCode -ne 0 -and $res.json -and ($res.json.failures -contains $token))
        if ($red) { $mutationARed++ }
        $msg = Get-FailureMessage $res.json $token
        Check ('mutation A red: ' + $target.name) $red ('failures=' + $(if ($res.json) { ($res.json.failures -join ',') } else { 'no-json' }))
        Check ('mutation A three-point message: ' + $target.name) ($msg -match ('^argv:RoutePlan-missing fixture=' + [regex]::Escape($target.dir) + ' key=RoutePlan wrapper=')) $msg
    }

    # 变异 B（适用 target）：删掉 $arguments.Seed 的转发赋值
    foreach ($target in $targets) {
        $wrapperPath = Join-Path (Join-Path $fixtures $target.dir) 'run.ps1'
        $text = Get-Content -LiteralPath $wrapperPath -Raw
        $lineMatch = [regex]::Match($text, '(?m)^\s*\$arguments\.Seed\s*=.*$')
        if (-not $lineMatch.Success) { continue }
        $mutationBApplicable++
        $mut = New-MutantRoot $target.dir 'seed'
        $mutText = Get-Content -LiteralPath $mut.wrapper -Raw
        $mutated = $mutText.Remove($lineMatch.Index, $lineMatch.Length)
        Set-Content -LiteralPath $mut.wrapper -Value $mutated -Encoding UTF8
        $res = Invoke-Gate $mut.root $target.name
        $token = 'WRAPPER_' + $target.name.ToUpperInvariant() + '_ARGUMENTS_BINDS_SEED'
        $red = ($res.exitCode -ne 0 -and $res.json -and ($res.json.failures -contains $token))
        if ($red) { $mutationBRed++ }
        $msg = Get-FailureMessage $res.json $token
        Check ('mutation B red: ' + $target.name) $red ('failures=' + $(if ($res.json) { ($res.json.failures -join ',') } else { 'no-json' }))
        Check ('mutation B three-point message: ' + $target.name) ($msg -match ('^argv:Seed-missing fixture=' + [regex]::Escape($target.dir) + ' key=Seed wrapper=')) $msg
    }
} finally {
    # 清理本身也要是判据：删除后必须不存在，否则 finally 也会静默失败。
    foreach ($root in $mutantRoots) {
        if (Test-Path -LiteralPath $root) { Remove-Item -LiteralPath $root -Recurse -Force }
    }
    $left = @($mutantRoots | Where-Object { Test-Path -LiteralPath $_ })
    Check 'mutant roots cleaned' ($left.Count -eq 0) ('roots=' + $mutantRoots.Count + ' leftover=' + $left.Count)
}

Check 'positive green covers all targets' ($positiveGreen -eq $targets.Count) ('green=' + $positiveGreen + '/' + $targets.Count)
Check 'mutation A covers all targets' ($mutationARed -eq $targets.Count) ('red=' + $mutationARed + '/' + $targets.Count)
Check 'mutation B applied to at least one target' ($mutationBApplicable -ge 1) ('applicable=' + $mutationBApplicable)
Check 'mutation B red for every applicable target' ($mutationBRed -eq $mutationBApplicable) ('red=' + $mutationBRed + '/' + $mutationBApplicable)

$checks | Format-Table -AutoSize | Out-String -Width 220 | Write-Output
$fail = @($checks | Where-Object { -not $_.ok })
$skipped = @($checks | Where-Object { $_.name -like '*_SKIP*' }).Count
Write-Output ('SUMMARY positive_green=' + $positiveGreen + '/' + $targets.Count + ' mutationA_red=' + $mutationARed + '/' + $targets.Count + ' mutationB_red=' + $mutationBRed + '/' + $mutationBApplicable + ' checks=' + $checks.Count + ' skipped=' + $skipped + ' real=' + ($checks.Count - $skipped))
if ($fail.Count) { throw ('fixture wrapper mutation checks failed: ' + (($fail | ForEach-Object name) -join ',')) }
Write-Output ('PASS fixture wrapper mutation checks=' + $checks.Count + ' skipped=' + $skipped + ' real=' + ($checks.Count - $skipped))
