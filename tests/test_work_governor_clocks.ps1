[CmdletBinding()]
param(
    [string]$OutputRoot = '',
    [string]$SourceRoot = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$srcRoot = if ([string]::IsNullOrWhiteSpace($SourceRoot)) { Join-Path $project 'src' } else { [IO.Path]::GetFullPath($SourceRoot) }
function Resolve-EtgmSrc([string]$fileName, [string]$directory = $srcRoot) {
    $hits = @(Get-ChildItem -LiteralPath $directory -Recurse -File -Force -Filter $fileName)
    if (!$hits.Count) { $script:missingInputs += "$directory/$fileName" }
    if ($hits.Count -ne 1) { throw "Expected one $fileName under $directory, found $($hits.Count)" }
    $hits[0].FullName
}
$outRoot = if ([string]::IsNullOrWhiteSpace($OutputRoot)) { Join-Path $project 'build' } else { [IO.Path]::GetFullPath($OutputRoot) }
$out = Join-Path $outRoot ('work-governor-clocks-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$script:outcome = 'ERROR'
$script:errorText = ''
$script:cscBefore = ''
$script:cscAfter = ''
$script:missingInputs = @()
$script:resultPath = Join-Path $out 'result.json'
# 结果与清理记录一律 CreateNew + 刷盘：已存在即报错，绝不覆盖既有证据。
function Write-NewJson([string]$Path, $Value) {
    $json = $Value | ConvertTo-Json -Depth 8
    $bytes = [Text.Encoding]::UTF8.GetBytes($json)
    $fs = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
    try { $fs.Write($bytes, 0, $bytes.Length); $fs.Flush($true) } finally { $fs.Dispose() }
}
try {
$null = New-Item -ItemType Directory -Path $out
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$msCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() * 1000.0 / System.Diagnostics.Stopwatch.Frequency)'
$secCanon = '(System.Diagnostics.Stopwatch.GetTimestamp() / (double)System.Diagnostics.Stopwatch.Frequency)'
# 接线后的源级正控：每个文件的精确毫秒钟出现次数（含别名定义），秒域按文件单独核对。
$wired = @('EtgMultiplayerMod.cs','EtgMultiplayerWorld.cs','EtgMultiplayerProjectiles.cs','EtgMultiplayerGoopBaseline.cs',
    'EtgMultiplayerBlanks.cs','EtgMultiplayerCannonbalrogSmokeHost.cs','EtgMultiplayerMineFlayerTrailHost.cs','EtgMultiplayerDemonWallDeathHost.cs',
    'EtgMultiplayerDemonWallDeathCapture.cs')
$msExpect = @{ 'EtgMultiplayerMod.cs'=26; 'EtgMultiplayerWorld.cs'=9; 'EtgMultiplayerProjectiles.cs'=2; 'EtgMultiplayerBlanks.cs'=1;
    'EtgMultiplayerGoopBaseline.cs'=2; 'EtgMultiplayerCannonbalrogSmokeHost.cs'=4; 'EtgMultiplayerMineFlayerTrailHost.cs'=4; 'EtgMultiplayerDemonWallDeathHost.cs'=4;
    'EtgMultiplayerDemonWallDeathCapture.cs'=1 }
$secExpect = @{ 'EtgMultiplayerGoopBaseline.cs'=3 }
$methods = 'BeginFrame|EndFrame|Enter|Exit|RemainingMsAt|TryReserveWorkFor|TryReserveWork|NoteStreamWaiting|NoteStreamDeferred|StreamWaitMs'

# Keep the original two-clock budget for the whole C5 domain, but retain
# per-file hashes and physical file/line coordinates at every call site.
$projectileFiles = @(
    'EtgMultiplayerProjectiles.cs', 'EtgMultiplayerProjectileNativeCapture.cs',
    'EtgMultiplayerProjectileTrapBridge.cs', 'EtgMultiplayerProjectileSnapshotRoute.cs',
    'EtgMultiplayerProjectileReplicaLifecycle.cs', 'EtgMultiplayerProjectileBirthRuntime.cs'
)
$physical = @($wired | Where-Object { $_ -ne 'EtgMultiplayerProjectiles.cs' }) + $projectileFiles
$sources = @($physical | ForEach-Object { Resolve-EtgmSrc $_ })
$sources += Resolve-EtgmSrc 'EtgMultiplayerWorkScheduler.cs'
$sources += Join-Path $PSScriptRoot 'WorkGovernorClockTests.cs'
$sources += $PSCommandPath
$sources += Join-Path $project 'tools\prune_local_outputs.ps1'
$sources += Join-Path $project 'tools\prune_local.ps1'
# 缺项一律失败关闭：不允许用 Test-Path 过滤悄悄跳过输入。
$inputs = @()
foreach ($source in $sources) {
    if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { $script:missingInputs += $source; continue }
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    $inputs += [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$script:cscBefore = (Get-FileHash -LiteralPath $csc).Hash
[pscustomobject]@{ csc=$csc; cscSha256=$script:cscBefore } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'toolchain.json') -Encoding utf8
if ($script:missingInputs.Count -ne 0) { throw ("Missing required inputs: " + ($script:missingInputs -join '; ')) }

function Resolve-Alias([string]$id, [string]$prefix) {
    $m = [regex]::Matches($prefix, "(?m)^\s*(?:(?:double|float|long)\s+)?$id\s*=\s*([^;]+);")
    if ($m.Count -eq 0) { return 'UNKNOWN' }
    $val = ($m[-1].Groups[1].Value -replace '\s+', ' ').Trim()
    if ($val -match 'realtimeSinceStartup') { return 'FLOAT' }
    if ($val.Contains($script:msCanon)) { return 'MS' }
    if ($val.Contains($script:secCanon)) { return 'SEC' }
    return 'UNKNOWN'
}
# 只接受两种规范表达式及其别名/差值组合；其余一律 UNKNOWN（fail closed）。
function Resolve-Clock([string]$expr, [string]$prefix) {
    $e = ($expr -replace '\s+', ' ').Trim()
    if ($e -match 'realtimeSinceStartup') { return 'FLOAT' }
    if ($e.Contains($script:msCanon)) {
        if ($e -eq $script:msCanon) { return 'MS' }
        $d = [regex]::Match($e, '^' + [regex]::Escape($script:msCanon) + ' - ([A-Za-z_]\w*)$')
        if ($d.Success) { return (Resolve-Alias $d.Groups[1].Value $prefix) }
        return 'UNKNOWN'
    }
    if ($e.Contains($script:secCanon)) {
        if ($e -eq $script:secCanon) { return 'SEC' }
        if ($e -eq ($script:secCanon + ' * 1000.0')) { return 'MS' }
        return 'UNKNOWN'
    }
    $alias = [regex]::Match($e, '^([A-Za-z_]\w*)( \* 1000\.0)?$')
    if ($alias.Success) {
        $base = Resolve-Alias $alias.Groups[1].Value $prefix
        if ($alias.Groups[2].Success) { if ($base -eq 'SEC') { return 'MS' } else { return 'UNKNOWN' } }
        return $base
    }
    return 'UNKNOWN'
}
function Get-Args([string]$text, [int]$openIndex) {
    $depth = 0; $i = $openIndex; $start = $openIndex + 1
    while ($i -lt $text.Length) {
        $c = $text[$i]
        if ($c -eq '(') { $depth++ } elseif ($c -eq ')') { $depth--; if ($depth -eq 0) { return $text.Substring($start, $i - $start) } }
        $i++
    }
    throw 'unbalanced call'
}
function Split-Args([string]$argText) {
    $list = @(); $depth = 0; $cur = ''
    foreach ($c in $argText.ToCharArray()) {
        if ($c -eq '(') { $depth++ } elseif ($c -eq ')') { $depth-- }
        if ($c -eq ',' -and $depth -eq 0) { $list += $cur.Trim(); $cur = '' } else { $cur += $c }
    }
    $list += $cur.Trim()
    return ,$list
}
# Count the same four live sender reads after extraction. Resolve the concrete
# adapter's actual return expression, not its name, so a wrong clock still fails.
$wallAdapter = Get-Content -LiteralPath (Resolve-EtgmSrc 'EtgMultiplayerDemonWallDeathCapture.cs') -Raw
$wallReturns = [regex]::Matches($wallAdapter, '\binternal\s+static\s+double\s+BudgetMilliseconds\s*\(\s*\)\s*\{\s*return\s+([^;{}]+);\s*\}')
if ($wallReturns.Count -ne 1) { throw 'Demon Wall budget clock adapter missing or ambiguous' }
function Get-ClockSource([string]$path) {
    $sourceText = Get-Content -LiteralPath $path -Raw
    if ([IO.Path]::GetFileName($path) -ceq 'EtgMultiplayerDemonWallDeathHost.cs') {
        return $sourceText.Replace('DemonWallDeathSendAdapter.BudgetMilliseconds()', $wallReturns[0].Groups[1].Value.Trim())
    }
    return $sourceText
}
function Get-Callsites([string]$path) {
    $text = Get-ClockSource $path
    $found = @()
    foreach ($hit in [regex]::Matches($text, "workGovernor\.($methods)\s*\(")) {
        $openIndex = $hit.Index + $hit.Length - 1
        $argText = Get-Args $text $openIndex
        $args = Split-Args $argText
        $method = $hit.Groups[1].Value
        $clockArg = if ($method -eq 'BeginFrame' -or $method -eq 'EndFrame') { $args[0] } else { $args[-1] }
        $kind = Resolve-Clock $clockArg $text.Substring(0, $hit.Index)
        $line = 1 + [regex]::Matches($text.Substring(0, $hit.Index), "`n").Count
        $found += [pscustomobject]@{ file=(Split-Path -Leaf $path); line=$line; method=$method; clock=$clockArg; kind=$kind }
    }
    $raw = [regex]::Matches($text, "workGovernor\.($methods)\s*\(").Count
    if ($found.Count -ne $raw) { throw "Unparsed clock callsite in $path ($($found.Count)/$raw)" }
    return ,$found
}

$calls = @()
foreach ($file in $physical) { $calls += Get-Callsites (Resolve-EtgmSrc $file (Join-Path $project 'src')) }
$float = @($calls | Where-Object kind -eq 'FLOAT')
$unknown = @($calls | Where-Object kind -eq 'UNKNOWN')
$sec = @($calls | Where-Object kind -eq 'SEC')
$perFile = @()
foreach ($file in $wired) {
    $files = if ($file -eq 'EtgMultiplayerProjectiles.cs') { $projectileFiles } else { $file }
    $text = ($files | ForEach-Object { Get-ClockSource (Resolve-EtgmSrc $_) }) -join [Environment]::NewLine
    $msCount = ([regex]::Matches($text, [regex]::Escape($msCanon))).Count
    $secCount = ([regex]::Matches($text, [regex]::Escape($secCanon))).Count
    $rtss = ([regex]::Matches($text, 'realtimeSinceStartup')).Count
    $perFile += [pscustomobject]@{ file=$file; preciseMs=$msCount; preciseSeconds=$secCount; floatClockRefs=$rtss
        files=@($files); callsites=@($calls | Where-Object { $_.file -in $files }).Count; expectedMs=$msExpect[$file]; expectedSeconds=([int]$secExpect[$file]) }
}
$calls | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'callsites.json') -Encoding utf8
$perFile | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'source-contract.json') -Encoding utf8

$contractErrors = @()
foreach ($row in $perFile) {
    if ($row.preciseMs -ne $row.expectedMs) { $contractErrors += ("$($row.file) preciseMs=$($row.preciseMs) expected=$($row.expectedMs)") }
    if ($row.preciseSeconds -ne $row.expectedSeconds) { $contractErrors += ("$($row.file) preciseSeconds=$($row.preciseSeconds) expected=$($row.expectedSeconds)") }
}
if ($calls.Count -lt 45) { $contractErrors += "too few live clock callsites: $($calls.Count)" }
if ($float.Count -ne 0) { $contractErrors += "float clock still used at $($float.Count) budget callsite(s): $(($float | ForEach-Object { $_.file + ':' + $_.line + ' ' + $_.method }) -join '; ')" }
if ($unknown.Count -ne 0) { $contractErrors += "unknown clock expression at $($unknown.Count) callsite(s): $(($unknown | ForEach-Object { $_.file + ':' + $_.line + ' ' + $_.method + ' -> ' + $_.clock }) -join '; ')" }
if ($sec.Count -ne 0) { $contractErrors += "seconds clock in a millisecond budget position: $($sec.Count)" }

# 负控：三类变异快照必须被判为不合格（不写产品源码）。
$mutants = @()
$victim = Resolve-EtgmSrc 'EtgMultiplayerMod.cs' (Join-Path $project 'src')
$victimText = Get-Content -LiteralPath $victim -Raw
$cases = @(
    @{ name='float-refill'; pat=$msCanon; rep='(Time.realtimeSinceStartup * 1000.0)'; want='FLOAT' },
    @{ name='missing-times-1000'; pat=$msCanon; rep='(System.Diagnostics.Stopwatch.GetTimestamp() / System.Diagnostics.Stopwatch.Frequency)'; want='UNKNOWN' },
    @{ name='cross-domain-seconds'; pat=$msCanon; rep=$secCanon; want='SEC' }
)
foreach ($case in $cases) {
    $mutated = Join-Path $out ('mutant-' + $case.name + '.cs')
    ($victimText -replace [regex]::Escape($case.pat), [regex]::Escape($case.rep).Replace('\','')) | Set-Content -LiteralPath $mutated -Encoding utf8
    $mutCalls = Get-Callsites $mutated
    $bad = @($mutCalls | Where-Object kind -ne 'MS')
    $ok = ($bad.Count -gt 0 -and @($bad | Where-Object kind -eq $case.want).Count -gt 0)
    $mutants += [pscustomobject]@{ name=$case.name; rejected=$ok; rejectedCallsites=$bad.Count; expectedKind=$case.want }
    if (-not $ok) { $contractErrors += "mutant not rejected: $($case.name)" }
}
# 历史基线红例：接线前的 float 表达式必须被判为不合格（证明检查真的能抓到它）。
$legacy = Join-Path $out 'legacy-baseline.cs'
"workGovernor.BeginFrame(Time.realtimeSinceStartup * 1000.0);`nworkGovernor.Exit(Time.realtimeSinceStartup * 1000.0);" |
    Set-Content -LiteralPath $legacy -Encoding utf8
$legacyKinds = @((Get-Callsites $legacy) | ForEach-Object { $_.kind })
$legacyRejected = ($legacyKinds.Count -eq 2 -and @($legacyKinds | Where-Object { $_ -eq 'FLOAT' }).Count -eq 2)
if (-not $legacyRejected) { $contractErrors += 'legacy float baseline was not rejected' }

$exe = Join-Path $out 'clocks.exe'
& $csc -nologo -langversion:5 "-out:$exe" (Join-Path $out 'EtgMultiplayerWorkScheduler.cs') `
    (Join-Path $out 'WorkGovernorClockTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log') | Out-Host
if ($LASTEXITCODE -ne 0) { throw 'Clock test compile failed' }
$text = (& $exe 2>&1 | Out-String)
$code = $LASTEXITCODE
$text | Set-Content -LiteralPath (Join-Path $out 'baseline.log') -Encoding utf8
$summary = [regex]::Match($text, 'Work governor clocks: (\d+) checks, (\d+) failures\.')
if ($code -ne 0 -or -not $summary.Success -or [int]$summary.Groups[2].Value -ne 0) {
    throw "Clock tests failed: $text"
}
foreach ($input in $inputs) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256 -or
        (Get-FileHash -LiteralPath $input.snapshot).Hash -ne $input.sha256) { throw "Clock test input drift: $($input.source)" }
}
$resultPayload = [pscustomobject]@{
    status=$(if ($contractErrors.Count -eq 0) { 'PASS' } else { 'FAIL' })
    checks=[int]$summary.Groups[1].Value
    clockCallsites=$calls.Count
    floatCallsites=$float.Count
    unknownCallsites=$unknown.Count
    secondsInMsPosition=$sec.Count
    mutants=$mutants
    legacyFloatBaselineRejected=$legacyRejected
    sourceContract=$perFile
    contractErrors=$contractErrors
    sourceDrift=0
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false
}
Write-NewJson (Join-Path $out 'result.json') $resultPayload
$text | Write-Host
foreach ($row in $perFile) { Write-Host ("  contract " + $row.file + " preciseMs=" + $row.preciseMs + "/" + $row.expectedMs + " preciseSeconds=" + $row.preciseSeconds + "/" + $row.expectedSeconds + " floatRefs=" + $row.floatClockRefs + " callsites=" + $row.callsites) }
foreach ($m in $mutants) { Write-Host ("  mutant " + $m.name + " rejected=" + $m.rejected + " badCallsites=" + $m.rejectedCallsites) }
Write-Host ("  legacy float baseline rejected=" + $legacyRejected)
if ($contractErrors.Count -ne 0) {
    foreach ($e in $contractErrors) { Write-Host ("  CONTRACT-ERROR " + $e) }
    throw ("Clock source contract failed: " + $contractErrors.Count + " error(s)")
}
Write-Host "WORK_GOVERNOR_CLOCKS_PASS $out"
$script:outcome = 'PASS'
}
catch {
    $script:errorText = ($_ | Out-String).Trim()
    Write-Host ("CLOCKS-ERROR " + $script:errorText)
}
finally {
    # 独立收尾：源/工具后围栏 + 结果与清理记录各自 CreateNew，任一步失败仍非 0。
    $script:cscAfter = if (Test-Path -LiteralPath $csc) { (Get-FileHash -LiteralPath $csc).Hash } else { '' }
    $drift = @()
    foreach ($i in $inputs) {
        foreach ($p in @($i.source, $i.snapshot)) {
            if (-not (Test-Path -LiteralPath $p)) { $drift += "missing: $p"; continue }
            if ((Get-FileHash -LiteralPath $p).Hash -ne $i.sha256) { $drift += "drift: $p" }
        }
    }
    if ($script:cscAfter -ne $script:cscBefore) { $drift += "drift: $csc" }
    if ($drift.Count -ne 0) {
        $script:outcome = 'FAIL'
        $script:errorText = (@($script:errorText) + @($drift -join '; ') | Where-Object { $_ }) -join ' | '
    }
    if (-not (Test-Path -LiteralPath $script:resultPath)) {
        try {
            Write-NewJson $script:resultPath ([ordered]@{ schema='issue8-dsh-workgovernor-clocks-result-v1'
                status=$script:outcome; error=$script:errorText; out=$out; sourceRoot=$srcRoot
                missingInputs=$script:missingInputs; cscBefore=$script:cscBefore; cscAfter=$script:cscAfter
                finalizedBy='finally'; finalizedAtUtc=[DateTime]::UtcNow.ToString('o') })
        } catch { Write-Host ('CLOCKS-RESULT-WRITE-ERROR ' + ($_ | Out-String).Trim()) }
    }
    try {
        Write-NewJson (Join-Path $out 'cleanup.json') ([ordered]@{ schema='issue8-dsh-workgovernor-clocks-cleanup-v1'
            out=$out; outcome=$script:outcome; inputDrift=$drift; cscDrift=($script:cscAfter -ne $script:cscBefore)
            resultWritten=(Test-Path -LiteralPath $script:resultPath); finalizedAtUtc=[DateTime]::UtcNow.ToString('o') })
    } catch { Write-Host ('CLOCKS-CLEANUP-WRITE-ERROR ' + ($_ | Out-String).Trim()) }
    Write-Host ("CLOCKS-SUMMARY outcome=" + $script:outcome + " out=" + $out)
    if ($script:outcome -ne 'PASS') { exit 1 }
}
