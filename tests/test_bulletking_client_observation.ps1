#Requires -Version 7.0
# #77 客机侧可复用观察器门（PREREG 7.29 / 7.29.1 / 7.29.3 / 7.29.4）。
# 结构断言 + 离线骨架自证 + R23 双向负控 + R23「门自身」反向负控（-SelfCheck）+ 变异负控。
param(
    [string]$RepoRoot = (Split-Path -Parent $PSScriptRoot),
    [switch]$SelfCheck,
    [switch]$RequireValueCompare
)
$ErrorActionPreference = 'Stop'
$NL = [Environment]::NewLine
$skeleton = Join-Path $RepoRoot 'tests/ClientPresentationObservationSkeleton.cs'
$harness = Join-Path $RepoRoot 'tests/ClientPresentationObservationSkeletonTests.cs'
$params = Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room/client-observation-params.json'
$presentation = Join-Path $RepoRoot 'tests/RealPlayBossPresentationBulletKing.cs'
$build = Join-Path $RepoRoot 'build'
New-Item -ItemType Directory -Force $build | Out-Null
$checks = [Collections.Generic.List[object]]::new()
# notRun 是**独立状态**：跳过不能算 PASS（「绿读数 + 没跑」比红更危险）。
$notRun = [Collections.Generic.List[object]]::new()
function NotRun([string]$Name, [string]$Reason) {
    $notRun.Add([pscustomobject]@{ name = $Name; reason = $Reason })
}
function Check([string]$Name, [bool]$Ok, [string]$Detail = '') {
    $checks.Add([pscustomobject]@{ name = $Name; ok = $Ok; detail = $Detail })
}
$exe = Join-Path $build 'client-observer.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$exe" $skeleton $harness
if ($LASTEXITCODE -ne 0) { throw 'client observer skeleton compilation failed.' }
$normal = (& $exe $RepoRoot) -join $NL
$normalExit = $LASTEXITCODE
Check 'skeleton self-check runs green' ($normalExit -eq 0 -and $normal -match 'failures=0') $normal
$d3 = if ($normal -match 'D3 skeletonSha256=([0-9a-f]{64})') { $Matches[1] } else { '-' }
Check 'D3: skeleton sha256 printed' ($d3 -ne '-') $d3
$breakUp = (& $exe $RepoRoot --break=observed-to-unobserved) -join $NL
$breakUpExit = $LASTEXITCODE
Check 'R23 up: expected observed => mutated to unobserved turns the gate red' ($breakUpExit -eq 1 -and $breakUp -match 'failures=1') $breakUp
$breakDown = (& $exe $RepoRoot --break=unobserved-to-observed) -join $NL
$breakDownExit = $LASTEXITCODE
Check 'R23 down: expected unobserved => mutated to observed turns the gate red' ($breakDownExit -eq 1 -and $breakDown -match 'failures=1') $breakDown
$token = 'gauge-pending:n1-client-fields-retargeted'
$sources = @(Get-ChildItem -Path (Join-Path $RepoRoot 'tests'), (Join-Path $RepoRoot 'src') -Recurse -File -Include *.cs | Where-Object { $_.FullName -notlike '*\build\*' })
$testsHits = 0
$srcHits = 0
$nonConstHits = 0
$testsRoot = Join-Path $RepoRoot 'tests'
foreach ($file in $sources) {
    $text = Get-Content -LiteralPath $file.FullName -Raw
    $hits = ([regex]::Matches($text, [regex]::Escape($token))).Count
    if ($file.FullName.StartsWith($testsRoot, [StringComparison]::OrdinalIgnoreCase)) { $testsHits += $hits } else { $srcHits += $hits }
    foreach ($line in ($text -split [Environment]::NewLine)) {
        if ($line.Contains($token) -and -not ($line -match 'const string N1FieldsRetargeted')) { $nonConstHits++ }
    }
}
# 每棵树侧只允许一处 const 定义：tests 侧 1（骨架）、src 侧 1（#317 的 const）；第三处或非 const 用法 ⇒ 红。
Check 'token: one const definition on the tests side' ($testsHits -eq 1) ("tests=$testsHits")
Check 'token: at most one const definition on the src side' ($srcHits -le 1) ("src=$srcHits")
Check 'token: every occurrence is a const definition (no third literal, no free text)' ($nonConstHits -eq 0) ("nonConst=$nonConstHits")
$skeletonText = Get-Content -LiteralPath $skeleton -Raw
Check 'skeleton: no boss name inside the matrix skeleton' (-not ($skeletonText -match 'Bullet|Gorgun|Dragun|Beholster|Wallmonger|Mineflayer')) ''
$packText = Get-Content -LiteralPath $params -Raw
Check 'params: pack carries no bare slot key' (-not ($packText -match '"slot"')) ''
Check 'params: pack carries no default key' (-not ($packText -match '"default')) ''
$presentationText = Get-Content -LiteralPath $presentation -Raw
$emptyCatches = ([regex]::Matches($presentationText, 'catch \(Exception\) \{ \}')).Count
Check 'G5: only the two documented non-probe empties remain' ($emptyCatches -eq 2) ("emptyCatches=$emptyCatches")
Check 'G5: probe failures are counted and carry a reason' (($presentationText -match 'bossPresentationCaptureProbeErrors\+\+') -and ($presentationText -match 'bossPresentationCaptureProbeReason = "probe-')) ''
# 记录项 2（minos）：精确计数而不是 -gt —— 只替换**一处**，断言恰为 $emptyCatches + 1。
$mutantG5 = ([regex]::new('catch \(Exception error\)')).Replace($presentationText, 'catch (Exception) { }', 1)
$mutantG5Empty = ([regex]::Matches($mutantG5, 'catch \(Exception\) \{ \}')).Count
Check 'mutant: adding back exactly one empty catch is detected' ($mutantG5Empty -eq ($emptyCatches + 1)) ("emptyCatches=$mutantG5Empty expected=$($emptyCatches + 1)")
Check 'G6: bossId helper exists and never fakes id 0' (($presentationText -match 'int BossPresentationBossId\(out string reason\)') -and ($presentationText -match 'reason = "unresolved"')) ''
$bossIdRows = ([regex]::Matches($presentationText, '"bossId", BossPresentationBossId\(out')).Count
Check 'G6: bossId is carried by capture, lights and death rows' ($bossIdRows -ge 3) ("rows=$bossIdRows")
Check 'G6: host bossId degrades honestly (no fake id, no actorID field)' (($presentationText -match 'reason = "host-actor-id-unavailable"') -and (-not ($presentationText -match 'bossPresentationKing\.actorID'))) ''
Check 'G6: host side reports the real EnemyGuid separately' ($presentationText -match 'bossPresentationKing\.EnemyGuid') ''
Check 'G6: rows carry a bossIdReason next to bossId' (([regex]::Matches($presentationText, '"bossIdReason"')).Count -ge 3) ''
Check 'G7: cell json carries the six machine fields' (($skeletonText -match '\\"cell\\"') -and ($skeletonText -match '\\"probe\\"') -and ($skeletonText -match '\\"state\\"') -and ($skeletonText -match '\\"values\\"') -and ($skeletonText -match '\\"samples\\"') -and ($skeletonText -match '\\"reason\\"')) ''
foreach ($state in @('observed', 'phase-absent', 'gauge-pending', 'missing', 'not-required')) {
    Check ("G7: state vocabulary contains " + $state) ($skeletonText -match [regex]::Escape($state)) ''
}
$expectedNormalFailures = if ($SelfCheck) { 1 } else { 0 }
$actualNormalFailures = if ($normal -match 'failures=(\d+)') { [int]$Matches[1] } else { -1 }
Check 'R23 self: gate expectation matches the observed harness failures' ($actualNormalFailures -eq $expectedNormalFailures) ("expected=$expectedNormalFailures actual=$actualNormalFailures selfCheck=$($SelfCheck.IsPresent)")
# ---------- 9) R24/R25：编译前置三态 + 范围证明（宁可红，不许静默缩范围） ----------
$probeText = Get-Content -LiteralPath (Join-Path $RepoRoot 'tests/run_real_play_probe.ps1') -Raw
$fixtureTriState = ($probeText -match "'not-requested'") -and ($probeText -match "'requested-and-compiled'") -and ($probeText -match "'requested-but-missing'")
Check 'R24: fixture inclusion is three-state, not a boolean' $fixtureTriState ''
Check 'R24: requested-but-missing fails loudly' (($probeText -match 'COMPILE_ONLY_FIXTURE_NOT_COMPILED') -and ($probeText -match 'fixtureState -eq ''requested-but-missing''')) ''
Check 'R25: readout prints FIXTURE_STATE and TOUCHED_IN_SOURCE_SET' (($probeText -match "COMPILE_ONLY_FIXTURE_STATE=") -and ($probeText -match "COMPILE_ONLY_TOUCHED_IN_SOURCE_SET=")) ''
Check 'R25: caller can require a named source to be compiled' (($probeText -match '\$RequireCompiledSource') -and ($probeText -match 'COMPILE_ONLY_REQUIRED_SOURCE_NOT_COMPILED')) ''
$mutantTri = $probeText -replace "'requested-but-missing'", "'not-requested'"
$mutantTriOk = ($mutantTri -match "'not-requested'") -and ($mutantTri -match "'requested-and-compiled'") -and ($mutantTri -match "'requested-but-missing'")
Check 'mutant: collapsing the three-state back to a boolean is detected' (-not $mutantTriOk) ''
Check 'R24: reflection GetProperty is fail-loud, not silently cast' (($presentationText -match 'INVALID\(probe:isclient-property-missing\)') -and (-not ($presentationText -match '\(bool\)typeof\(EtgMultiplayerPlugin\)\.GetProperty'))) ''
$mutantReflect = $presentationText -replace 'INVALID\(probe:isclient-property-missing\)', 'false'
Check 'mutant: dropping the fail-loud guard on GetProperty is detected' (-not ($mutantReflect -match 'INVALID\(probe:isclient-property-missing\)')) ''

# ---------- 10) minos 需修 1/2/3：可达性、可接受集（同一段代码）、反射三条 ----------
# 需修 2：把 probe 里的 Test-CompileOnlyTouchedAcceptable 原文抽出来 eval ⇒ 门与 run 用同一段判据。
$acceptMatch = [regex]::Match($probeText, '(?ms)function Test-CompileOnlyTouchedAcceptable.*?\n\}')
Check 'R25: acceptance predicate is a single extractable function' $acceptMatch.Success ''
if ($acceptMatch.Success) {
    $acceptText = $acceptMatch.Value
    Invoke-Expression $acceptText
    Check 'R25: True is acceptable' (Test-CompileOnlyTouchedAcceptable 'True') ''
    Check 'R25: no-touched-cs is acceptable' (Test-CompileOnlyTouchedAcceptable 'no-touched-cs') ''
    Check 'R25: unknown:* is rejected' (-not (Test-CompileOnlyTouchedAcceptable 'unknown:no-git')) ''
    Check 'R25: False is rejected (changed .cs not compiled)' (-not (Test-CompileOnlyTouchedAcceptable 'False')) ''
    # 负控：把可接受集放宽（任何值都收）⇒ 同一判据必须把 unknown 判成「可接受」⇒ 上面那条会红
    $mutantAccept = $acceptText -replace "\-eq 'no-touched-cs'", '-eq $Value'
    Check 'mutant: acceptance mutation actually applied' ($mutantAccept -ne $acceptText) ''
    Invoke-Expression ($mutantAccept -replace 'function Test-CompileOnlyTouchedAcceptable', 'function Test-MutantAcceptable')
    Check 'mutant: widening the acceptance set is detectable' (Test-MutantAcceptable 'unknown:no-git') ''
    Check 'R25: run fails loudly on unacceptable touched value' ($probeText -match 'COMPILE_ONLY_TOUCHED_NOT_ACCEPTABLE') ''
}
# 需修 1：三态里的 requested-but-missing 必须可达（内容标记守卫）+ 两条失败码互斥
# 需修 1（minos）：三态判定抽成纯函数，门 eval 同一段代码跑真值表 —— 而不是拿「坏路径会抛」当归错因的旁证。
$stateMatch = [regex]::Match($probeText, '(?ms)function Get-CompileOnlyFixtureState.*?\n\}')
Check 'R24: fixture state decision is a single extractable function' $stateMatch.Success ''
if ($stateMatch.Success) {
    $stateText = $stateMatch.Value
    Invoke-Expression $stateText
    Check 'R24: not requested => not-requested' ((Get-CompileOnlyFixtureState $false $false $false) -eq 'not-requested') ''
    Check 'R24: requested+compiled+marker => requested-and-compiled' ((Get-CompileOnlyFixtureState $true $true $true) -eq 'requested-and-compiled') ''
    Check 'R24: requested+compiled but wrong content => requested-but-missing (reachable)' ((Get-CompileOnlyFixtureState $true $true $false) -eq 'requested-but-missing') ''
    Check 'R24: requested but never copied => requested-but-missing' ((Get-CompileOnlyFixtureState $true $false $false) -eq 'requested-but-missing') ''
    # 负控：让判定忽略 marker（退化成只看 copied）⇒ 第 3 行必红
    $mutantState = $stateText -replace '-and \$Included', ''
    Check 'mutant: state mutation actually applied' ($mutantState -ne $stateText) ''
    Invoke-Expression ($mutantState -replace 'function Get-CompileOnlyFixtureState', 'function Get-MutantFixtureState')
    Check 'mutant: ignoring the content marker is detectable' ((Get-MutantFixtureState $true $true $false) -ne 'requested-but-missing') ''
}
Check 'R24: two distinct failure codes exist (NOT_COPIED vs NOT_COMPILED)' (($probeText -match 'COMPILE_ONLY_FIXTURE_NOT_COPIED') -and ($probeText -match 'COMPILE_ONLY_FIXTURE_NOT_COMPILED')) ''
# 记录项 1：csc 真的跑过的机械守卫
# R25（minos 必修 ③）：诊断守卫必须是「会触发」而不只是「文本在文件里」——抽原文 eval 跑真值表。
$diagMatch = [regex]::Match($probeText, '(?ms)function Test-CompileOnlyDiagnosticsOk.*?\n\}')
Check 'R25: diagnostics predicate is a single extractable function' $diagMatch.Success ''
if ($diagMatch.Success) {
    $diagText = $diagMatch.Value
    Invoke-Expression $diagText
    Check 'R25: exit 0 with 0 warnings is rejected (csc did not run)' (-not (Test-CompileOnlyDiagnosticsOk 0 0)) ''
    Check 'R25: exit 0 with warnings is accepted' (Test-CompileOnlyDiagnosticsOk 0 145) ''
    Check 'R25: failed compile is not swallowed by this guard' (Test-CompileOnlyDiagnosticsOk 1 0) ''
    # 变异：把 -le 0 写成 -ge 0（看起来只差一个符号）⇒ 正常 run 会被误判成「没跑」⇒ 断言必须红
    $mutantDiagText = $diagText -replace '-le 0', '-ge 0'
    Check 'mutant: diagnostics mutation actually applied' ($mutantDiagText -ne $diagText) ''
    Invoke-Expression ($mutantDiagText -replace 'function Test-CompileOnlyDiagnosticsOk', 'function Test-MutantDiagnosticsOk')
    Check 'mutant: <=0 vs >=0 flip is detected' (-not (Test-MutantDiagnosticsOk 0 145)) ''
}
Check 'R25: run throws COMPILE_ONLY_NO_DIAGNOSTICS through the predicate' (($probeText -match 'COMPILE_ONLY_NO_DIAGNOSTICS') -and ($probeText -match 'Test-CompileOnlyDiagnosticsOk \$compileExit \$warningCount')) ''
# 需修 3：反射 fail-loud 三条分支各一条断言，且变异文本喂给同一条表达式
$reflectOk = {
    param([string]$Text)
    ($Text -match '"fixture-mod-missing"') -and
    ($Text -match 'INVALID\(probe:isclient-property-missing\)') -and
    ($Text -match 'INVALID\(probe:isclient-value-null\)') -and
    (-not ($Text -match '\(bool\)typeof\(EtgMultiplayerPlugin\)\.GetProperty'))
}
Check 'R24: reflection declares two INVALID markers + one plain string' (& $reflectOk $presentationText) ''
$mutantReflectText = $presentationText -replace 'INVALID\(probe:isclient-value-null\)', '"false"'
Check 'mutant: reflection mutation actually applied' ($mutantReflectText -ne $presentationText) ''
Check 'mutant: dropping one of the INVALID markers is detected by the same expression' (-not (& $reflectOk $mutantReflectText)) ''

# ---------- 11) §7.30 接线层：W6 唯一出口 / 双向变异 / D2 / 访问器分区 ----------
$cellLiteralCount = ([regex]::Matches($presentationText, '"client-cell"')).Count
Check 'W6: exactly one client-cell emitter in the fixture (unique exit)' ($cellLiteralCount -eq 1) ("count=$cellLiteralCount")
# W6 变异：把出口复制一份 ⇒ 唯一性断言必须红（先自证替换真的发生）
$mutantW6 = $presentationText -replace '"client-cell"', '"client-cell" , "client-cell"'
Check 'mutant: W6 duplication actually applied' ($mutantW6 -ne $presentationText) ''
Check 'mutant: duplicating the W6 emitter is detected' ((([regex]::Matches($mutantW6, '"client-cell"')).Count) -ne 1) ''
# 行格式断言（六字段 + 条件 tokenSource），并做两条接线层双向变异
$rowFormat = {
    param([string]$Text)
    ($Text -match '" cell=" \+ cell\.Cell') -and
    ($Text -match '" probe=" \+ cell\.Probe') -and
    ($Text -match '" state=" \+ state') -and
    ($Text -match 'ClientObservationMatrix\.StateOf\(cell, sample\)') -and
    ($Text -match '" values=" \+ \(sample\.Values') -and
    ($Text -match '" samples=" \+ sample\.Samples') -and
    ($Text -match '" reason=" \+ \(sample\.Reason') -and
    ($Text -match 'tokenSource=ClientGaugeTokens\.N1FieldsRetargeted')
}
Check 'W6: row format carries cell/probe/state/values/samples/reason + tokenSource' (& $rowFormat $presentationText) ''
$mutantNoReason = $presentationText -replace '" reason=" \+ \(sample\.Reason', '" note=" + (sample.Reason'
Check 'mutant: dropping reason= actually applied' ($mutantNoReason -ne $presentationText) ''
Check 'mutant: dropping reason= is detected by the row-format predicate' (-not (& $rowFormat $mutantNoReason)) ''
$mutantConstState = $presentationText -replace 'string state = ClientObservationMatrix\.StateOf\(cell, sample\);', 'string state = "observed";'
Check 'mutant: constant state= actually applied' ($mutantConstState -ne $presentationText) ''
Check 'mutant: constant observed state is detected' (-not (& $rowFormat $mutantConstState)) ''
Check 'mutant: constant observed state also loses the StateOf call' (-not ($mutantConstState -match 'ClientObservationMatrix\.StateOf\(cell, sample\)')) ''
# D2：must 格永不被 unobserved 满足（骨架 StateOf/RowVerdict 是唯一判据），且 gauge-pending 只从 mirror 列产出
Check 'D2: state comes from the skeleton StateOf, not a local re-implementation' (($presentationText -match 'ClientObservationMatrix\.StateOf\(cell, sample\)') -and ($presentationText -match 'ClientObservationMatrix\.RowVerdict\(')) ''
Check 'D2: every cell row is published (loop over skeleton cells)' ($presentationText -match 'ClientObservationCell\[\] cells = ClientObservationMatrix\.Cells\(\)') ''
# §7.30 ⑥ 访问器到达计数：三行 + role + 分区守卫
$accessorRows = ([regex]::Matches($presentationText, 'Log\("accessor ')).Count
Check 'accessors: three accessor rows are published' ($accessorRows -eq 3) ("rows=$accessorRows")
Check 'accessors: rows carry calls/empty/rows/threw/role' (($presentationText -match 'calls=" \+ clientAccessorSlotCalls') -and ($presentationText -match 'empty=" \+ clientAccessorSlotEmpty') -and ($presentationText -match 'rows=" \+ clientAccessorSlotRows') -and ($presentationText -match 'threw=" \+ clientAccessorSlotThrew') -and ($presentationText -match 'role=" \+ roleForCells')) ''
Check 'accessors: partition equality is enforced (INVALID on mismatch)' (($presentationText -match 'clientAccessorSlotCalls != clientAccessorSlotEmpty \+ clientAccessorSlotRows \+ clientAccessorSlotThrew') -and ($presentationText -match 'INVALID\(probe:accessor-partition-mismatch\)')) ''
Check 'accessors: Capabilities is not counted in a getter (capabilityReads explicit)' (($presentationText -match 'clientCapabilityReads = clientCapabilityReads \+ 1') -and (-not ($presentationText -match 'get \{ clientAccessor'))) ''
$mutantPartition = $presentationText -replace 'INVALID\(probe:accessor-partition-mismatch\)', '"-"'
Check 'mutant: partition guard removal is detected' (-not ($mutantPartition -match 'INVALID\(probe:accessor-partition-mismatch\)')) ''
Check 'mutant: partition guard removal actually applied' ($mutantPartition -ne $presentationText) ''

# ---------- 12) CS0649 缺口：八个访问器计数器必须真的被赋值（不是 = default 静音） ----------
$counterFields = @('clientAccessorSlotCalls','clientAccessorSlotEmpty','clientAccessorSlotRows','clientAccessorSlotThrew',
                   'clientAccessorMirrorCalls','clientAccessorMirrorEmpty','clientAccessorMirrorRows','clientAccessorMirrorThrew')
# 增量形态允许 +1 与 +N（TryMirrorRows 记的是行数，不是次数）。
$missingIncrements = @($counterFields | Where-Object { -not ($presentationText -match ([regex]::Escape($_) + ' = ' + [regex]::Escape($_) + ' \+ ')) })
Check 'accessors: all eight counters are incremented (CS0649 gap closed by real calls)' ($missingIncrements.Count -eq 0) (($missingIncrements -join ','))
# 「直调、非反射桥」只写一条判据，正向与变异共用同一表达式（minos 要求）。
$directCallOk = {
    param([string]$Text)
    ($Text -match 'plugin\.TrySlotFields\(') -and ($Text -match 'plugin\.TryMirrorRows\(') -and
    (-not ($Text -match 'GetMethod\("TrySlotFields'))
}
Check 'accessors: product accessors are called directly (no reflection bridge)' (& $directCallOk $presentationText) ''
# 变异：把直调换成反射桥 ⇒ 同一断言必须为假（R26：先自证替换发生）
$mutantBridge = $presentationText -replace 'plugin\.TrySlotFields\(', 'typeof(EtgMultiplayerPlugin).GetMethod("TrySlotFields").Invoke(plugin, new object[] { '
Check 'mutant: reflection bridge mutation actually applied' ($mutantBridge -ne $presentationText) ''
Check 'mutant: reflection bridge is detected by the same expression' (-not (& $directCallOk $mutantBridge)) ''
Check 'accessors: mirror partition counts calls, row totals are separate' (($presentationText -match 'clientAccessorMirrorRows = clientAccessorMirrorRows \+ 1;') -and ($presentationText -match 'clientAccessorMirrorRowCount = clientAccessorMirrorRowCount \+ rows\.Length;') -and ($presentationText -match 'rowCount=" \+ clientAccessorMirrorRowCount')) ''
Check 'accessors: missing plugin is not counted as a call' ($presentationText -match 'clientAccessorSlotLast = "fixture-mod-missing"') ''
# 变异：删掉一处 ++ ⇒ 缺口检查必须红（先自证替换发生）
$mutantNoIncrement = $presentationText -replace 'clientAccessorMirrorThrew = clientAccessorMirrorThrew \+ 1;', ''
Check 'mutant: counter increment removal actually applied' ($mutantNoIncrement -ne $presentationText) ''
$mutantMissing = @($counterFields | Where-Object { -not ($mutantNoIncrement -match ([regex]::Escape($_) + ' = ' + [regex]::Escape($_) + ' \+ ')) })
Check 'mutant: a missing increment is detected' ($mutantMissing.Count -ge 1) ''

# ---------- 13) R27/R28: marker gate removed, keep the three stronger proofs + denominators ----------
Check "R27: fixture marker gate is gone (no content-symbol guessing)" (-not ($probeText -match "Test-CompileOnlyFixtureMarker")) ""
Check "R27: state machine third parameter is In-Set" ($probeText -match '-Included \$inSetFlag') ""
Check "R27: denominators print sources/fixturesRequested/fixturesInSet/checked" (($probeText -match "COMPILE_ONLY_DENOMINATORS sources=") -and ($probeText -match "fixturesRequested=") -and ($probeText -match "fixturesInSet=") -and ($probeText -match "checked=")) ""
Check "R27: zero sources is INVALID(harness:never-ran)" ($probeText -match "INVALID\(harness:never-ran:sources=0\)") ""
Check "R27: requested-but-not-in-set fixture is INVALID(harness:never-ran)" ($probeText -match "INVALID\(harness:never-ran:fixture=0\)") ""
Check "R27: each phase records elapsed milliseconds" ($probeText -match "COMPILE_ONLY_PHASE phase=compile") ""
$mutantNoGuard = $probeText -replace 'INVALID\(harness:never-ran:sources=0\)', 'ok'
Check "mutant: never-ran guard removal actually applied" ($mutantNoGuard -ne $probeText) ""
Check "mutant: removing the never-ran guard is detected" (-not ($mutantNoGuard -match "INVALID\(harness:never-ran:sources=0\)")) ""

$mutantNoFixtureGuard = $probeText -replace 'INVALID\(harness:never-ran:fixture=0\)', 'ok'
Check "mutant: fixture never-ran guard removal actually applied" ($mutantNoFixtureGuard -ne $probeText) ""
Check "mutant: removing the fixture never-ran guard is detected" (-not ($mutantNoFixtureGuard -match 'INVALID\(harness:never-ran:fixture=0\)')) ""
Check "R27: checked is an independent count, not an alias of sources" (($probeText -match '\$checkedNames = \$checkedNames \+ 1') -and ($probeText -match 'checked='' \+ \$checkedNames')) ""
Check "R28: compile-only prints the fixture argv it actually used" (($probeText -match 'COMPILE_ONLY_ARGV fixtureSource=') -and ($probeText -match 'fixtureId=') -and ($probeText -match 'routePlan=')) ""
Check "R28: both entry points print the same three fixture fields" (($probeText -match 'COMPILE_ONLY_ARGV fixtureSource=') -and ((Get-Content -LiteralPath (Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room/run.ps1') -Raw) -match 'FIXTURE_ARGV fixtureSource=')) ""
# 值相等：有产物 DLL 时真跑一次 dry-run 取 FIXTURE_ARGV，再与 -CompileOnly 的 COMPILE_ONLY_ARGV 比字段值；
# 无产物时如实记 skipped（分母不为 0 的证明在各批 run 里）。
$productDll = Join-Path $RepoRoot 'build/EtgMultiplayerMod.dll'
$driverPath = Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room/RealPlayBossPresentationBulletKing.cs'
$planPath = Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room/route.json'
if (Test-Path -LiteralPath $productDll -PathType Leaf) {
    $pwshExe = (Get-Process -Id $PID).Path
    # ---- 入口 A：夹具 runner 的 dry-run ----
    $dryOut = Join-Path $RepoRoot ('build/dry-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    $dryText = (& $pwshExe -NoProfile -File (Join-Path $RepoRoot 'tests/fixtures/boss-presentation-bulletking-room/run.ps1') -EmitArgvOnly -ProductPath $productDll -Out $dryOut 2>&1) -join $NL
    $dryMatch = [regex]::Match($dryText, 'FIXTURE_ARGV fixtureSource=(?<fs>.+?) fixtureId=(?<fi>[^ ]+) routePlan=(?<rp>.+?)(
?
|$)')
    Check 'R28: dry-run prints FIXTURE_ARGV' $dryMatch.Success ''
    # ---- 入口 B：-CompileOnly（与窗口同参）----
    $coOut = Join-Path $RepoRoot ('build/co-' + [guid]::NewGuid().ToString('N').Substring(0,8))
    $coArgs = @('-NoProfile', '-File', (Join-Path $RepoRoot 'tests/run_real_play_probe.ps1'), '-CompileOnly',
                '-OutputDirectory', $coOut, '-BossPresentationFixtureSource', $driverPath,
                '-BossPresentationFixtureId', 'boss-presentation-bulletking-room', '-RoutePlan', $planPath)
    $coText = (& $pwshExe @coArgs 2>&1) -join $NL
    $coMatch = [regex]::Match($coText, 'COMPILE_ONLY_ARGV fixtureSource=(?<fs>.+?) fixtureId=(?<fi>[^ ]+) routePlan=(?<rp>.+?)(
?
|$)')
    Check 'R28: compile-only prints COMPILE_ONLY_ARGV' $coMatch.Success ''
    # ---- 跨入口**运行时值**相等（不是名字对应，也不是「两边都自称绝对路径」）----
    if ($dryMatch.Success -and $coMatch.Success) {
        $drySource = $dryMatch.Groups['fs'].Value.Trim()
        $dryId = $dryMatch.Groups['fi'].Value.Trim()
        $dryPlan = $dryMatch.Groups['rp'].Value.Trim()
        $coSource = $coMatch.Groups['fs'].Value.Trim()
        $coId = $coMatch.Groups['fi'].Value.Trim()
        $coPlan = $coMatch.Groups['rp'].Value.Trim()
        Check 'R28: cross-entry value equality (fixtureSource)' ($drySource -eq $coSource) ("dry=$drySource co=$coSource")
        Check 'R28: cross-entry value equality (fixtureId)' ($dryId -eq $coId) ("dry=$dryId co=$coId")
        Check 'R28: cross-entry value equality (routePlan)' ($dryPlan -eq $coPlan) ("dry=$dryPlan co=$coPlan")
        Check 'R28: both entries point at the frozen driver path' (($coSource -eq [IO.Path]::GetFullPath($driverPath)) -and ($coPlan -eq [IO.Path]::GetFullPath($planPath))) ''
    } else {
        Check 'R28: both entries print their fixture argv' $false ('dry=' + $dryMatch.Success + ' co=' + $coMatch.Success)
    }
    Remove-Item -LiteralPath $dryOut, $coOut -Recurse -Force -ErrorAction SilentlyContinue
} else {
    NotRun 'R28: cross-entry value comparison' 'no-product-dll'
    if ($RequireValueCompare) { Check 'R28: value comparison is required but no product DLL exists' $false 'no-product-dll' }
}

$driverInventory = @(Get-ChildItem -Path (Join-Path $RepoRoot "tests/fixtures") -Recurse -File -Filter "RealPlayBossPresentation*.cs")
Check "R27: fixture driver inventory has a non-zero denominator" ($driverInventory.Count -ge 9) ("drivers=" + $driverInventory.Count)
$partitionOk = { param([int]$Calls,[int]$Empty,[int]$Rows,[int]$Threw) return ($Calls -eq $Empty + $Rows + $Threw) }
Check "partition: N=2 rows in one call keeps the by-call invariant" (& $partitionOk 1 0 1 0) ""
Check "partition: old row-count semantics breaks the same invariant (N=2)" (-not (& $partitionOk 1 0 2 0)) ""

$fail = @($checks | Where-Object { -not $_.ok })
$checks | Format-Table -AutoSize | Out-String -Width 200 | Write-Output
if ($fail.Count -gt 0) {
    throw ('client observation checks failed: ' + (($fail | ForEach-Object { $_.name }) -join ','))
}
$passedCount = @($checks | Where-Object { $_.ok }).Count
# 跳过必须连**原因**一起露面：只给计数等于「声明了但没露面」。
# 必须走 success stream(1)：Write-Host 是 information stream(6)，重定向到文件 / Tee-Object 默认采集不到 ⇒「notRun 可见」会退化成「只在控台上可见」。
# 可见性按**真实采集路径**验证（重定向后 grep），不按控台观感。
foreach ($n in $notRun) { Write-Output ('NOTRUN ' + $n.name + ' reason=' + $n.reason) }
Write-Output ('PASS client observation checks=' + $checks.Count + ' passed=' + $passedCount + ' notRun=' + $notRun.Count + ' skeletonSha256=' + $d3 + ' selfCheck=' + $SelfCheck.IsPresent)
