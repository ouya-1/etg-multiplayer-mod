#requires -Version 7.0
# #83 离线门：不启动游戏、不碰产品，只验证本 lane 自有文件自洽。
#
# 检查项（逐项打印 PASS/FAIL，任何一项失败退出码非 0）：
#   1. PS7 AST：wrapper 与本脚本都能被 PowerShell 解析器解析，0 error；
#   2. 实例记录：etg-test-lab/fixtures/projectile-instances/bossintro-glitchbeholster.json 的 schema/issue/testId/
#      native_entry（script/wrapper/cases/repeats）与本 lane 的文件一致；
#   3. 纯函数抽取：从驱动 "offline-gate pure functions" 标记区间原样抽出的源码 + tests/
#      GlitchBeholsterCaseTests.cs 用 csc（-langversion:5，与 probe 编译同一种）编译并运行；
#   4. 5 个突变必须被拒绝（编译通过但测试退出码非 0 且输出 FAIL）：未知 case 放行、
#      control 用故障房间名、pair 只算一具、材质独立性不比较 prefab shared、客机缺口不算缺口；
#   5. analyzer 自检：用合成收据跑 etg-test-lab/support/analyze_glitchbeholster.py，PRODUCT_GAP 通过；
#      篡改一条收据为 FAIL_NATIVE、删除一条客机收据都必须被拒绝。
#
# 默认输出 build/issue83-offline-<stamp>（build/ 不入 Git；本脚本不写仓库跟踪文件）。
[CmdletBinding()]
param([string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../..'))
$driver = Join-Path $PSScriptRoot '../../probes/RealPlayBossPresentationGlitchBeholster.cs'
$unit = Join-Path $PSScriptRoot '../Gameplay/GlitchBeholsterCaseTests.cs'
$recordPath = Join-Path $PSScriptRoot '../../fixtures/projectile-instances/bossintro-glitchbeholster.json'
$wrapper = Join-Path $PSScriptRoot '../../probes/test_glitchbeholster_native.ps1'
$analyzer = Join-Path $PSScriptRoot '../../support/analyze_glitchbeholster.py'
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')
# The unified runner supplies a unique, private TEMP; the standalone invocation
# retains its normal build/ destination. Never reuse an existing output tree.
$parent = if ($env:ETGM_TEST_TEMP_OUTPUT -ceq '1') {
    [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
} else { [IO.Path]::GetFullPath((Join-Path $project 'build')) }
$build = if ($Out) { [IO.Path]::GetFullPath($Out) } else {
    Join-Path $parent ('issue83-offline-' + $stamp + '-' + [Guid]::NewGuid().ToString('N'))
}
if (-not $build.StartsWith($parent + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Use a child of the selected scratch/output parent for -Out.'
}
for ($cursor = $build; $cursor; $cursor = Split-Path -Parent $cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Output ancestor is a reparse point: $cursor"
    }
}
if (Test-Path -LiteralPath $build) { throw "Refusing to reuse output: $build" }
New-Item -ItemType Directory -Path $build | Out-Null
$items = [Collections.Generic.List[object]]::new()
$failed = 0
function Add-Item([string]$name, [bool]$ok, [string]$detail) {
    $script:items.Add([pscustomobject]@{ name = $name; ok = $ok; detail = $detail })
    if (-not $ok) { $script:failed++; Write-Output ("FAIL " + $name + ": " + $detail) }
    else { Write-Output ("PASS " + $name + ": " + $detail) }
}
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc -PathType Leaf)) { throw 'csc v4 is missing.' }

# ---------------------------------------------------------------- 1. PS7 AST
foreach ($file in @($wrapper, $PSCommandPath)) {
    $tokens = $null; $errors = $null
    [void][System.Management.Automation.Language.Parser]::ParseFile($file, [ref]$tokens, [ref]$errors)
    Add-Item ('ast.' + [IO.Path]::GetFileName($file)) ($errors.Count -eq 0) ("errors=" + $errors.Count)
}

# ---------------------------------------------------------------- 2. instance record
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json
$recordOk = $record.schema -eq 1 -and $record.issue_id -eq 83 -and
    $record.test_id -ceq 'bossintro-glitchbeholster' -and
    $record.native_entry.admitted -eq $true -and
    $record.native_entry.instance -ceq 'bossintro-glitchbeholster' -and
    $record.native_entry.issue -eq 83 -and
    $record.native_entry.script -ceq 'etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs' -and
    $record.native_entry.wrapper -ceq 'etg-test-lab/probes/test_glitchbeholster_native.ps1' -and
    $record.native_entry.cases_parameter -match 'control,single,pair' -and
    $record.native_entry.repeats_parameter -match '1\.\.5' -and
    @($record.cases).Count -eq 3
Add-Item 'record.identity' $recordOk 'issue/testId/native_entry/cases are bound to this lane'
$recordHash = (Get-FileHash -LiteralPath $recordPath).Hash

# ---------------------------------------------------------------- 3. extract pure functions
$driverLines = [IO.File]::ReadAllLines($driver)
$start = -1; $end = -1
for ($i = 0; $i -lt $driverLines.Length; $i++) {
    if ($start -lt 0 -and $driverLines[$i] -match 'offline-gate pure functions') { $start = $i }
    if ($driverLines[$i] -match 'end offline-gate pure functions') { $end = $i; break }
}
if ($start -lt 0 -or $end -le $start) { throw 'The offline-gate pure-function markers are missing from the driver.' }
$snippet = ($driverLines[($start + 1)..($end - 1)] -join "`n")
$extracted = Join-Path $build 'extracted-pure.cs'
$extractedText = "using System;`nusing System.Collections.Generic;`n`npublic sealed partial class RealPlayProbe`n{`n" +
    $snippet + "`n}`n"
[IO.File]::WriteAllText($extracted, $extractedText, [Text.UTF8Encoding]::new($false))
$exe = Join-Path $build 'GlitchBeholsterCaseTests.exe'
$compileLog = & $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" $extracted $unit 2>&1
$compileExit = $LASTEXITCODE
Add-Item 'unit.compile' ($compileExit -eq 0 -and (Test-Path -LiteralPath $exe)) ("exit=$compileExit out=" + ($compileLog -join ' '))
if ($compileExit -ne 0) {
    $items | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $build 'offline-result.json') -Encoding utf8NoBOM
    exit 1
}
$runLog = & $exe 2>&1
$runExit = $LASTEXITCODE
$summary = @($runLog | Where-Object { $_ -match '^SUMMARY ' })
Add-Item 'unit.run' ($runExit -eq 0 -and $summary.Count -eq 1 -and $summary[0] -match 'fail=0') ("exit=$runExit " + ($summary -join ' '))
if ($runExit -ne 0) { $runLog | ForEach-Object { Write-Output $_ } }

# ---------------------------------------------------------------- 3b. lane contract assertions
# These three defects were all proven on a real window, so they are asserted against the actual
# sources rather than re-tested only through the pure functions.
$wrapperText = [IO.File]::ReadAllText($wrapper)
Add-Item 'wrapper.receipt-layout' (
    $wrapperText.Contains('$role/receipts/cycle-$cycle/$case.json') -and
    -not $wrapperText.Contains('native/$role/receipts') -and
    -not $wrapperText.Contains('native/$role/projectile-instance.json')
) 'the wrapper reads the paths the driver actually writes'
Add-Item 'wrapper.launch-flags' (
    $wrapperText.Contains('$runnerArgs.UserAuthorizedLive = $true') -and
    $wrapperText.Contains('$runnerArgs.SaveProtectionWaived = $true')
) 'launch forwards the standing native authorization flags'
$driverText = [IO.File]::ReadAllText($driver)
Add-Item 'driver.capture-is-awaited' (
    $driverText.Contains('yield return StartCoroutine(BossIntroGlitchBeholsterTryCapture(one));') -and
    $driverText.Contains('private IEnumerator BossIntroGlitchBeholsterTryCapture(string one)') -and
    $driverText.Contains('if (bytes > 0 && bytes == last) { landed = true; break; }')
) 'ScreenCapture.CaptureScreenshot is asynchronous; the check waits for a stable non-empty PNG'
Add-Item 'driver.alive-asserted' (
    $driverText.Contains('"bodies alive during measurement"') -and
    $driverText.Contains('BossIntroGlitchBeholsterWatchDeath(actor);')
) 'presentation is asserted on living bodies and premature deaths keep their source + stack'

Add-Item 'driver.killcam-drained' (
    $driverText.Contains('yield return StartCoroutine(BossIntroGlitchBeholsterAwaitKillCam(one));') -and
    $driverText.Contains('BossKillCam.BossDeathCamRunning') -and
    $driverText.Contains('GetComponent<BossKillCam>()')
) 'native BossKillCam wipes the room every frame; each case boundary waits for it to finish'
$killcamIndex = $driverText.IndexOf('BossIntroGlitchBeholsterAwaitKillCam(one));')
$removalIndex = $driverText.IndexOf('BossIntroGlitchBeholsterAwaitRemoval(one));')
Add-Item 'driver.killcam-before-removal' ($killcamIndex -ge 0 -and $removalIndex -gt $killcamIndex) `
    'no new body may exist while the close-up is still wiping the room'

Add-Item 'driver.independent-scoped-to-glitch' (
    $driverText.Contains('object independentEqual = host && needs ? (object)independent : (object)null;')
) 'material independence is a glitch-only criterion; control must not fail on a shared native material'

# ---------------------------------------------------------------- 4. six mutations
$mutations = @(
    @{ name = 'accept-unknown-case'; old = 'if (!known)'; new = 'if (false)' },
    @{ name = 'control-uses-glitch-room'; old = 'if (String.Equals(one, "control", StringComparison.Ordinal)) return "etgm-glitch-control";';
        new = 'if (String.Equals(one, "control", StringComparison.Ordinal)) return "DoubleBeholsterRoom01";' },
    @{ name = 'pair-counts-one-body'; old = 'if (String.Equals(one, "single", StringComparison.Ordinal)) return 1;';
        new = 'if (String.Equals(one, "single", StringComparison.Ordinal)) return 2;' },
    @{ name = 'material-may-equal-prefab'; old = 'if (bodyMaterialId == prefabMaterialId) return false;';
        new = 'if (false) return false;' },
    @{ name = 'client-gap-never-pending'; old = 'if (!BossIntroGlitchBeholsterCaseNeedsGlitch(one)) return false;';
        new = 'if (true) return false;' },
    @{ name = 'corpse-counts-as-alive'; old = 'return !isDead && health > 0f;';
        new = 'return true;' }
)
foreach ($mutation in $mutations) {
    if (-not $snippet.Contains($mutation.old)) {
        Add-Item ('mutation.' + $mutation.name) $false 'the mutation anchor is stale; update the gate, not the driver'
        continue
    }
    $mutated = $snippet.Replace($mutation.old, $mutation.new)
    $mutatedPath = Join-Path $build ('mutated-' + $mutation.name + '.cs')
    $mutatedText = "using System;`nusing System.Collections.Generic;`n`npublic sealed partial class RealPlayProbe`n{`n" +
        $mutated + "`n}`n"
    [IO.File]::WriteAllText($mutatedPath, $mutatedText, [Text.UTF8Encoding]::new($false))
    $mutatedExe = Join-Path $build ('GlitchBeholsterCaseTests-' + $mutation.name + '.exe')
    $mutatedCompile = & $csc -nologo -codepage:65001 -langversion:5 -target:exe "-out:$mutatedExe" $mutatedPath $unit 2>&1
    if ($LASTEXITCODE -ne 0) {
        Add-Item ('mutation.' + $mutation.name) $false ('mutation did not compile: ' + ($mutatedCompile -join ' '))
        continue
    }
    $mutatedLog = & $mutatedExe 2>&1
    $mutatedExit = $LASTEXITCODE
    $hasFail = @($mutatedLog | Where-Object { $_ -match '^FAIL ' }).Count -gt 0
    Add-Item ('mutation.' + $mutation.name) ($mutatedExit -ne 0 -and $hasFail) ("exit=$mutatedExit failLines=" + @($mutatedLog | Where-Object { $_ -match '^FAIL ' }).Count)
}

# ---------------------------------------------------------------- 5. analyzer selftest
$python = Get-Command python -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
if ($null -eq $python) {
    Add-Item 'analyzer.python' $false 'python is not on PATH'
} else {
    function New-Receipt([string]$role, [int]$cycle, [string]$case, [string]$status,
        [int]$bodies, [bool]$glitch, [object[]]$gaps) {
        [ordered]@{
            schema = 1; issue = 83; testId = 'boss-presentation/beholster-glitch-pair'
            instanceId = 'bossintro-glitchbeholster'; case = $case; cycle = $cycle
            selected = $true; status = $status; role = $role
            cells = @(
                [ordered]@{ key = 'body.count'; observed = $bodies; equal = $true },
                [ordered]@{ key = 'material.dungeonFlag'; observed = $glitch; equal = $true }
            )
            checks = @([ordered]@{ name = 'synthetic'; passed = $true })
            productGaps = @($gaps)
            uncovered = @()
        }
    }
    function New-Evidence([string]$role, [string]$status, [object[]]$gaps) {
        $groups = [ordered]@{}
        foreach ($group in @('objectExists', 'screenVisible', 'peersSync', 'performance', 'glitchMaterial')) {
            $groups[$group] = [ordered]@{ passed = $true; checks = @([ordered]@{ passed = $true; text = 'synthetic' }) }
        }
        [ordered]@{
            schema = 1; issue = 83; instanceId = 'bossintro-glitchbeholster'
            testId = 'boss-presentation/beholster-glitch-pair'; role = $role
            validated = $true; passed = ($status -ne 'NATIVE_OBSERVED_PRODUCT_GAP')
            harnessFailed = $false; unobserved = $false; status = $status
            checks = @([ordered]@{ passed = $true; name = 'synthetic' })
            conclusions = $groups; productGaps = @($gaps); samples = @(); sampleDrops = 0
        }
    }
    $gap = [ordered]@{ id = 'client-glitch-material'; case = 'pair'; status = 'UNCOVERED(product-gap:client-glitch-material)' }
    $gapSingle = [ordered]@{ id = 'client-glitch-material'; case = 'single'; status = 'UNCOVERED(product-gap:client-glitch-material)' }
    $syn = Join-Path $build 'analyzer-synthetic'
    foreach ($role in @('A', 'B')) {
        foreach ($cycle in @(1, 2)) {
            # REAL driver layout: <output>/<role>/receipts/cycle-<n>/<case>.json (no native/ level).
            $dir = Join-Path $syn ("$role/receipts/cycle-" + $cycle)
            New-Item -ItemType Directory -Path $dir -Force | Out-Null
            foreach ($case in @('control', 'single', 'pair')) {
                $bodies = if ($case -eq 'single') { 1 } else { 2 }
                $status = if ($role -eq 'A') { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
                    elseif ($case -eq 'control') { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
                    else { 'NATIVE_OBSERVED_PRODUCT_GAP' }
                $glitch = if ($role -eq 'A') { $case -ne 'control' } else { $false }
                $gaps = if ($status -eq 'NATIVE_OBSERVED_PRODUCT_GAP') {
                    if ($case -eq 'pair') { @($gap) } else { @($gapSingle) }
                } else { @() }
                (New-Receipt $role $cycle $case $status $bodies $glitch $gaps) |
                    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $dir ($case + '.json')) -Encoding utf8NoBOM
            }
        }
        $evidenceStatus = if ($role -eq 'B') { 'NATIVE_OBSERVED_PRODUCT_GAP' } else { 'NATIVE_OBSERVED_REVIEW_REQUIRED' }
        $evidenceGaps = if ($role -eq 'B') { @($gap, $gapSingle) } else { @() }
        (New-Evidence $role $evidenceStatus $evidenceGaps) |
            ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $syn "$role/projectile-instance.json") -Encoding utf8NoBOM
    }
    $analysis = Join-Path $syn 'analysis.json'
    & $python.Source $analyzer $syn --json $analysis 2>&1 | ForEach-Object { Write-Output $_ }
    $analyzerExit = $LASTEXITCODE
    $verdict = if (Test-Path -LiteralPath $analysis) { (Get-Content -LiteralPath $analysis -Raw | ConvertFrom-Json).verdict } else { '<missing>' }
    Add-Item 'analyzer.product-gap' ($analyzerExit -eq 0 -and $verdict -eq 'PRODUCT_GAP') ("exit=$analyzerExit verdict=$verdict")

    # Backward compatibility: the legacy native/<role>/ layout must still recompute identically,
    # and a window that carries BOTH layouts must be refused rather than silently preferring one.
    $legacy = Join-Path $build 'analyzer-legacy'
    Copy-Item -LiteralPath $syn -Destination $legacy -Recurse
    New-Item -ItemType Directory -Path (Join-Path $legacy 'native') -Force | Out-Null
    foreach ($role in @('A', 'B')) { Move-Item -LiteralPath (Join-Path $legacy $role) -Destination (Join-Path $legacy "native/$role") }
    & $python.Source $analyzer $legacy --json (Join-Path $legacy 'analysis.json') 2>&1 | Out-Null
    $legacyVerdict = if (Test-Path -LiteralPath (Join-Path $legacy 'analysis.json')) {
        (Get-Content -LiteralPath (Join-Path $legacy 'analysis.json') -Raw | ConvertFrom-Json).verdict } else { '<missing>' }
    Add-Item 'analyzer.legacy-layout' ($LASTEXITCODE -eq 0 -and $legacyVerdict -eq 'PRODUCT_GAP') ("verdict=$legacyVerdict")

    $ambiguous = Join-Path $build 'analyzer-ambiguous'
    Copy-Item -LiteralPath $syn -Destination $ambiguous -Recurse
    foreach ($role in @('A', 'B')) {
        Copy-Item -LiteralPath (Join-Path $ambiguous $role) -Destination (Join-Path $ambiguous "native/$role") -Recurse
    }
    & $python.Source $analyzer $ambiguous --json (Join-Path $ambiguous 'analysis.json') 2>&1 | Out-Null
    $ambiguousVerdict = if (Test-Path -LiteralPath (Join-Path $ambiguous 'analysis.json')) {
        (Get-Content -LiteralPath (Join-Path $ambiguous 'analysis.json') -Raw | ConvertFrom-Json).verdict } else { '<missing>' }
    Add-Item 'analyzer.ambiguous-refused' ($LASTEXITCODE -ne 0 -and $ambiguousVerdict -eq 'INVALID') ("exit=$LASTEXITCODE verdict=$ambiguousVerdict")

    $corrupt = Join-Path $build 'analyzer-corrupt'
    Copy-Item -LiteralPath $syn -Destination $corrupt -Recurse
    $corruptReceipt = Join-Path $corrupt 'B/receipts/cycle-1/pair.json'
    $corruptJson = Get-Content -LiteralPath $corruptReceipt -Raw | ConvertFrom-Json
    $corruptJson.status = 'FAIL_NATIVE'
    $corruptJson | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $corruptReceipt -Encoding utf8NoBOM
    & $python.Source $analyzer $corrupt --json (Join-Path $corrupt 'analysis.json') 2>&1 | Out-Null
    Add-Item 'analyzer.corrupt-refused' ($LASTEXITCODE -ne 0) ("exit=$LASTEXITCODE")

    $missing = Join-Path $build 'analyzer-missing'
    Copy-Item -LiteralPath $syn -Destination $missing -Recurse
    Remove-Item -LiteralPath (Join-Path $missing 'B/receipts/cycle-2/single.json')
    & $python.Source $analyzer $missing --json (Join-Path $missing 'analysis.json') 2>&1 | Out-Null
    Add-Item 'analyzer.missing-refused' ($LASTEXITCODE -ne 0) ("exit=$LASTEXITCODE")
}

$result = [ordered]@{
    schema = 1; issue = 83; instance = 'bossintro-glitchbeholster'
    driver = 'etg-test-lab/probes/RealPlayBossPresentationGlitchBeholster.cs'
    driverSha256 = (Get-FileHash -LiteralPath $driver).Hash
    unitTest = 'etg-test-lab/offline/Gameplay/GlitchBeholsterCaseTests.cs'
    recordSha256 = $recordHash
    build = $build
    passed = ($failed -eq 0)
    failed = $failed
    items = $items
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $build 'offline-result.json') -Encoding utf8NoBOM
Write-Output ('OFFLINE-GATE ' + $(if ($failed -eq 0) { 'PASS' } else { 'FAIL' }) + ' items=' + $items.Count + ' failed=' + $failed)
if ($failed -eq 0) { exit 0 }
exit 1
