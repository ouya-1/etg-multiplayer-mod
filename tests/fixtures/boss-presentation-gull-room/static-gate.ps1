#Requires -Version 7.0
# Offline compliance gate for the #80 Gatling Gull named boss fixture (route v2 shape).
# Reads the fixture + wrapper + observer only; never launches the game, never writes build output.
param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path,
    [string]$Out = '',
    # #316: 产品侧「五处不动」不变量断言的基准提交（本票 base；只增不改的块的逐块 sha 比对）。
    [string]$ProductBase = '996fe34c'
)
$ErrorActionPreference = 'Stop'
# #80：`git show` 取 base 快照时必须按 UTF-8 解码。本机控制台是 GB2312(936)，
# 原生进程 stdout 会按该代码页解码，CJK 注释变成乱码后连行数都会被吞掉，
# 让逐块 sha 比对出现假 DIFF。与 tests/test_hybrid_evidence_chain.ps1 同一做法。
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$OutputEncoding = [Text.UTF8Encoding]::new($false)
. (Join-Path $Root 'tests/ProbeBossRoutePlan.ps1')
$root = (Resolve-Path -LiteralPath $Root).Path
$fixtureDir = $PSScriptRoot
$id = Split-Path -Leaf $fixtureDir
$fixturePath = Join-Path $fixtureDir 'fixture.json'
$routePath = Join-Path $fixtureDir 'route.json'
$wrapperPath = Join-Path $fixtureDir 'run.ps1'
$config = Get-Content -LiteralPath $fixturePath -Raw | ConvertFrom-Json
$route = Get-Content -LiteralPath $routePath -Raw | ConvertFrom-Json
$wrapper = [IO.File]::ReadAllText($wrapperPath)
$observerName = 'RealPlayBossPresentation' + $config.bossType + '.cs'
$observer = [IO.File]::ReadAllText((Join-Path $fixtureDir $observerName))
$checks = [Collections.Generic.List[object]]::new()
$failed = [Collections.Generic.List[string]]::new()
function Check([string]$Name, [bool]$Pass, [string]$Detail = '') {
    $checks.Add([ordered]@{ name = $Name; pass = $Pass; detail = $Detail })
    if (-not $Pass) { $failed.Add($Name) }
}
# 1) the ticket identity this fixture was generated for
Check 'test-id-matches-directory' ($config.testId -eq $id) ('fixture=' + $config.testId + ' dir=' + $id)
Check 'issue-is-80' ([int]$config.issue -eq 80) ([string]$config.issue)
Check 'boss-guid-native' ($config.bossGuid -eq 'ec6b674e0acd4553b47ee94493d66422') ([string]$config.bossGuid)
Check 'boss-type-observes-gull' ($config.bossType -eq 'GatlingGull') ([string]$config.bossType)
Check 'target-floor-1' ([int]$config.targetFloor -eq 1) ([string]$config.targetFloor)
# GO-80g: the pinned fresh-save seed (892756900) selects the Room02 variant; all five Gull variants are allowed.
Check 'expected-room-gull' ($config.expectedRoom.name -eq 'GatlingGullRoom02' -and @($config.expectedRoom.allowed) -contains [string]$config.expectedRoom.name) ([string]$config.expectedRoom.name)
Check 'mode-native-elevator' ($config.mode -eq 'native-elevator-direct-boss-room') ([string]$config.mode)
# 2) route v2 shape: shared validator (shape + route.json equality + direct-spawn scan)
$planResult = $null
try {
    $planResult = Get-BossRoutePlan -FixturePath $fixturePath -RoutePlanPath $routePath -RepoRoot $root
    Check 'shared-validator-accepts' $true ('routePlanSha256=' + $planResult.RoutePlanSha256)
} catch {
    Check 'shared-validator-accepts' $false ([string]$_.Exception.Message)
}
Check 'route-kind-elevator-direct' ($route.kind -eq 'elevator-direct') ([string]$route.kind)
Check 'route-two-steps' (@($route.steps).Count -eq 2) ('count=' + @($route.steps).Count)
if (@($route.steps).Count -eq 2) {
    Check 'route-step-0-elevator' ($route.steps[0].kind -eq 'elevator' -and [int]$route.steps[0].expect.floor -eq 1) ([string]$route.steps[0].kind)
    Check 'route-step-1-boss-door' ($route.steps[1].kind -eq 'boss-door' -and [string]$route.steps[1].expect.bossGuid -eq $config.bossGuid) ([string]$route.steps[1].kind)
}
Check 'route-no-room-clears' (@($route.steps | Where-Object { $_.allowRoomClears -ne $false }).Count -eq 0) 'allowRoomClears=false on every step'
Check 'route-boss-door-step-1' ([int]$route.bossDoorStep -eq 1) ([string]$route.bossDoorStep)
Check 'route-gather-required' ($route.gatherRequired -eq $true) ([string]$route.gatherRequired)
Check 'route-save-advance-false' ($route.saveAdvance -eq $false) ([string]$route.saveAdvance)
Check 'route-multi-actor-false' ($route.multiActor -eq $false) ([string]$route.multiActor)
Check 'route-budget-bounded' ([int]$route.budgetSeconds -ge 60 -and [int]$route.budgetSeconds -le 3600) ([string]$route.budgetSeconds)
# 3) wrapper must express the same route and never advance the save / clear normal rooms
Check 'wrapper-forces-native-mode' ($wrapper.Contains("if (`$config.mode -ne 'native-elevator-direct-boss-room') { throw 'Native elevator transport required.' }")) 'run.ps1 mode guard'
Check 'wrapper-binds-target-floor' ($wrapper.Contains('BossRoomTargetFloor = [int]$config.targetFloor')) 'run.ps1 target floor'
Check 'wrapper-declares-route-plan-param' ($wrapper.Contains("[string]`$RoutePlan = ''")) 'param [string]$RoutePlan (optional, explicit plan wins)'
Check 'wrapper-binds-route-plan' ($wrapper.Contains('[string]::IsNullOrWhiteSpace($RoutePlan)') -and $wrapper.Contains('elseif (Test-Path -LiteralPath (Join-Path $PSScriptRoot ''route.json'') -PathType Leaf)')) 'run.ps1 route plan: explicit param wins, else fixture route.json'
# argv declares the wrapper's own parameters (go_precheck rejects unknown names), so it must stay equal to param().
Check 'wrapper-argv-matches-param' ($wrapper.Contains("-Argv @('-ProductPath','-Out','-Seconds','-TimeoutSeconds','-CameraView','-RoutePlan','-ClientSaveDirectory','-LaunchGame','-ObserveOnly')")) 'argv keyset == param keyset incl. -RoutePlan and -ClientSaveDirectory'
Check 'wrapper-binds-room-name' ($wrapper.Contains('BossPresentationFixtureRoomName = $config.expectedRoom.name')) 'run.ps1 room name'
# The runner's fail-closed launch assertion needs an explicit true waiver; saveAdvance is audit metadata.
Check 'wrapper-fresh-host' ($wrapper.Contains('FreshHost = $true')) 'FreshHost = $true: A never copies a real Slot*.save'
# GO-80g: seed is pinned and the room expectation is a variant set (same Boss, five room variants).
Check 'fixture-seed-pinned' ([int]$config.seed -eq 892756900) ('seed=' + $config.seed)
# #80 review: the free-prefix namePattern was removed; the exact allowed set is the only room expectation.
Check 'fixture-expected-room-variants' (@($config.expectedRoom.allowed).Count -eq 5 -and $null -eq $config.expectedRoom.PSObject.Properties['namePattern']) ('allowed=' + (@($config.expectedRoom.allowed) -join ',') + ' namePattern=' + $(if ($null -ne $config.expectedRoom.PSObject.Properties['namePattern']) { [string]$config.expectedRoom.namePattern } else { 'absent' }))
Check 'fixture-room06-rejected' (-not (@($config.expectedRoom.allowed) -contains 'GatlingGullRoom06') -and -not ([string]$config.expectedRoom.name).StartsWith('GatlingGullRoom06')) 'Room06..99 must not be accepted by the exact allowed set'
Check 'wrapper-passes-seed' ($wrapper.Contains('Seed = $(if ($null -ne $config.PSObject.Properties[''seed''])')) 'pinned seed is forwarded to the runner'
Check 'wrapper-passes-room-variants' ($wrapper.Contains('BossPresentationFixtureRoomAllowed') -and $wrapper.Contains('BossPresentationFixtureRoomPattern')) 'variant expectation forwarded as allowed+pattern'
Check 'wrapper-declares-save-dir-params' ($wrapper.Contains('[string]$ClientSaveDirectory') -and $wrapper.Contains('[string]$HostSaveDirectory')) 'param() declares -ClientSaveDirectory and -HostSaveDirectory'
Check 'wrapper-passes-client-save-dir' ($wrapper.Contains('$arguments.ClientSaveDirectory =') -and $wrapper.Contains('IsNullOrWhiteSpace($ClientSaveDirectory)')) 'ClientSaveDirectory is passed through only when supplied (empty keeps the historical argv)'
Check 'wrapper-save-protection-waived' ($wrapper.Contains('$arguments.SaveProtectionWaived = $true') -and -not $wrapper.Contains('SaveProtectionWaived = ($config.route.saveAdvance')) 'SaveProtectionWaived = $true (aligned with ammoconda, not derived from saveAdvance)'
Check 'wrapper-floorcount-contract' ($wrapper -match '(?m)^\s*FloorCount\s*=\s*2\s*(?:#.*)?$') 'FloorCount = 2 (runner ValidateRange(2,8))'
Check 'wrapper-preview-boundary' ($wrapper.Contains('transport=descend:warp-elevator') -and $wrapper.Contains('floorProgressionSwitches=(none)') -and $wrapper.Contains('normal-room-combat=false') -and $wrapper.Contains('characterAttack=unchanged')) 'preview'
Check 'wrapper-no-floor-progression-json' (-not (Test-Path -LiteralPath (Join-Path $fixtureDir 'floor-progression.json'))) 'no floor-progression.json'
# GO-80d: the transport verdict must accept a fixture that starts on the target floor (no descend).
Check 'wrapper-uses-fixture-transport-verdict' ($wrapper.Contains('. $transportJudgementPath') -and $wrapper.Contains('Get-GullTransportVerdict -Receipt $receipt -TargetFloor')) 'wrapper dot-sources transport-judgement.ps1 and calls Get-GullTransportVerdict'
Check 'wrapper-no-floor-after-equality-gate' (-not $wrapper.Contains('$entry.transport.floorAfter -ne [int]$config.targetFloor')) 'old floorAfter==targetFloor criterion removed'
Check 'wrapper-receipt-carries-transport-verdict' ($wrapper.Contains('transportVerdict = $transportVerdict') -and $wrapper.Contains('saveProtectionWaivedPolicy')) 'receipt carries transportVerdict + save waiver policy'
Check 'wrapper-preview-waiver-policy' ($wrapper.Contains('SaveProtectionWaived=true (fixture policy, ammoconda-aligned)')) 'preview/trace states the fixture save waiver policy'
Check 'transport-judgement-present' (Test-Path -LiteralPath (Join-Path $fixtureDir 'transport-judgement.ps1')) 'fixture-local judgement exists'
Check 'transport-controls-present' (Test-Path -LiteralPath (Join-Path $fixtureDir 'transport-gate.ps1')) 'offline positive/negative controls exist'
# #80: the field-derived presentation predicate must actually reject explicit phase/gauge gaps.
# Extract the predicate from the wrapper (single source of truth) and drive it with synthetic receipts.
$runText = Get-Content -LiteralPath (Join-Path $fixtureDir 'run.ps1') -Raw
$predicateMatch = [regex]::Match($runText, '(?sm)^function Test-GullFieldObserved\(\$receipt\) \{.*?^\}$')
Check 'presentation-predicate-extractable' ($predicateMatch.Success) 'Test-GullFieldObserved is a top-level function in run.ps1'
if ($predicateMatch.Success) {
    Invoke-Expression $predicateMatch.Value
    function New-GullSample([string]$n1, [string]$n2, [string]$n3, [string]$n4, [string]$n5, [int]$seconds) {
        return [pscustomobject]@{ observation = [pscustomobject]@{ observedSeconds = $seconds; N1 = $n1; N2 = $n2; N3 = $n3; N4 = $n4; N5 = $n5 } }
    }
    $transitionRow = 'sampled(transition): native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)'
    $allMeasured = New-GullSample 'sampled(intro): x' 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    $phaseAbsent = New-GullSample 'sampled(intro): x' 'sampled(combat): x' $transitionRow 'unobserved(phase-absent:retirement-not-reached)' 'sampled(retirement): x' 47
    $gaugeMissing = New-GullSample 'unobserved(gauge-missing:introHeight)' 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    Check 'presentation-accepts-measured' ((Test-GullFieldObserved $allMeasured) -eq $true) 'all five rows measured => presentation true'
    Check 'presentation-rejects-phase-absent' ((Test-GullFieldObserved $phaseAbsent) -eq $false) 'a row starting with unobserved(phase-absent: must reject'
    Check 'presentation-rejects-gauge-missing' ((Test-GullFieldObserved $gaugeMissing) -eq $false) 'a row starting with unobserved(gauge-missing: must reject'
    # #316: 新分支各配一条正例 + 一条负例（每条都能独立变红）。
    $replicaRow = 'sampled(intro): phases=0..14 gaugeTarget=replicaTable (from fields) replicaTable=1 (count) replicaTableHit=1 (hit) replicaTableFields=15 (count|ids|sprite|renderer)'
    $doerRow = 'sampled(intro): phases=0..14 gaugeTarget=doer (from fields) replicaTable=0 (count) replicaTableHit=0 (hit) replicaTableFields=3 (count|ids)'
    $invalidRow = 'sampled(intro): x gaugeTarget=replicaTable replicaTableFields=INVALID(field:unknown)'
    $missingRow = 'sampled(intro): x gaugeTarget=MISSING (from fields) replicaTable=-1 (count)'
    $acceptReplica = New-GullSample $replicaRow 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    $acceptDoer = New-GullSample $doerRow 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    $rejectInvalid = New-GullSample $invalidRow 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    $rejectTargetMissing = New-GullSample $missingRow 'sampled(combat): x' $transitionRow 'sampled(death): x' 'sampled(retirement): x' 47
    Check 'presentation-accepts-replica-table' ((Test-GullFieldObserved $acceptReplica) -eq $true) 'N1 with gaugeTarget=replicaTable + replicaTableFields=15 => presentation true (positive control)'
    Check 'presentation-accepts-gauge-target-doer' ((Test-GullFieldObserved $acceptDoer) -eq $true) 'host N1 gaugeTarget=doer + replicaTable=0 => true (empty table is a real reading, not a rejection)'
    Check 'presentation-rejects-replica-fields-invalid' ((Test-GullFieldObserved $rejectInvalid) -eq $false) 'replicaTableFields=INVALID(field:unknown) must reject'
    Check 'presentation-rejects-gauge-target-missing' ((Test-GullFieldObserved $rejectTargetMissing) -eq $false) 'gaugeTarget=MISSING must reject even without an unobserved(...) prefix'
}

# #316/minos：身高口径对称判定从 wrapper 现场抽取后用合成收据驱动（正例 + 两条负例，各自可独立失败）。
$heightSourceMatch = [regex]::Match($runText, '(?sm)^function Get-GullHeightSourceText\(\$receipt\) \{.*?^\}$')
$heightVerdictMatch = [regex]::Match($runText, '(?sm)^function Test-GullHeightSourceSymmetric\(\$receiptA, \$receiptB\) \{.*?^\}$')
Check 'height-source-predicate-extractable' ($heightSourceMatch.Success -and $heightVerdictMatch.Success) 'both height-source helpers are top-level functions in run.ps1'
if ($heightSourceMatch.Success -and $heightVerdictMatch.Success) {
    Invoke-Expression $heightSourceMatch.Value
    Invoke-Expression $heightVerdictMatch.Value
    function New-GullHeightSample([string]$n1) {
        return [pscustomobject]@{ observation = [pscustomobject]@{
            observedSeconds = 47
            N1 = $n1
            N2 = 'sampled(combat): x'
            N3 = 'sampled(transition): native=none(GatlingGullIntroDoer has no phase transition; ticket cell N/A)'
            N4 = 'sampled(death): x'
            N5 = 'sampled(retirement): x' } }
    }
    $hsHost = New-GullHeightSample 'sampled(intro): introHeight=48 heightSource=gullAnimator.GetBounds'
    $hsClient = New-GullHeightSample 'sampled(intro): introHeight=48 heightSource=replicaTable.GetBounds'
    $hsField = New-GullHeightSample 'sampled(intro): introHeight=48 heightSource=gullDoer.boundsField'
    $hsMissing = New-GullHeightSample 'sampled(intro): introHeight=-1 heightSource=MISSING(introHeight)'
    Check 'height-source-symmetric' ((Test-GullHeightSourceSymmetric $hsHost $hsClient) -eq 'same-source') 'both ends derive from .GetBounds => judgeable'
    Check 'height-source-mismatch-negative' ((Test-GullHeightSourceSymmetric $hsHost $hsField) -eq 'unobserved(gauge-method-mismatch:introHeight)') 'a non-GetBounds source => gauge-method-mismatch'
    Check 'height-source-incomplete-negative' ((Test-GullHeightSourceSymmetric $hsHost $hsMissing) -eq 'incomplete') 'an unreachable end is incomplete, not mismatch'
}

Check 'room-variant-matcher-gate-present' ((Test-Path -LiteralPath (Join-Path $fixtureDir 'room-variant-gate.ps1')) -and (Test-Path -LiteralPath (Join-Path $fixtureDir 'room-variant-tests.cs.txt'))) 'offline room-variant matcher gate (6 positive + 1 negative control) exists'
# #316: 驱动不得再用陈旧类型名 / 私表反射（旧实现找的类型名在产品里不存在，Instance 也不是 property）。
# 负控：把陈旧字面量注入副本后，同一断言必须为假 —— 证明这条 token 真能变红。
function Test-GullDriverFreshTypeName([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return $false }
    return (-not $text.Contains('EtgMultiplayerBosses')) -and $text.Contains('"EtgMultiplayerPlugin"') -and $text.Contains('GetField("Instance"')
}
Check 'driver-no-stale-type-name' (Test-GullDriverFreshTypeName $observer) 'driver resolves EtgMultiplayerPlugin.Instance as a static field'
Check 'driver-no-stale-type-name-negative-control' (-not (Test-GullDriverFreshTypeName ($observer + [string][char]10 + '// EtgMultiplayerBosses'))) 'injecting the stale literal turns the same token false (negative control)'
# #316/minos 收紧：正文（注释除外）**完全不出现**私表标识符，并且 GetField/GetFields 都不得取私表。
function Get-GullDriverCode([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return '' }
    $lines = $text.Split([char[]]@([char]13, [char]10), [StringSplitOptions]::RemoveEmptyEntries)
    $kept = @()
    foreach ($line in $lines) { if (-not $line.TrimStart().StartsWith('//')) { $kept += $line } }
    return ($kept -join [string][char]10)
}
function Test-GullNoPrivateTable([string]$code) {
    if ([string]::IsNullOrEmpty($code)) { return $false }
    $hits = @('bossIntroSprites', 'bossIntroGuns' | Where-Object { $code.Contains($_) })
    $reflection = [regex]::Matches($code, 'GetFields?\s*\(\s*"(bossIntroSprites|bossIntroGuns)"').Count
    return ($hits.Count -eq 0 -and $reflection -eq 0)
}
$driverCode = Get-GullDriverCode $observer
Check 'driver-no-private-table-reflection' (Test-GullNoPrivateTable $driverCode) ('正文（注释除外）不含私表标识符、也不含 GetField(s) 取私表；codeBytes=' + $driverCode.Length)
$mutatedDriver = $driverCode + [string][char]10 + 'FieldInfo f = type.GetField("bossIntroSprites", BindingFlags.Instance | BindingFlags.NonPublic);' + [string][char]10 + 'FieldInfo[] all = type.GetFields();' + [string][char]10
Check 'driver-no-private-table-reflection-negative-control' (-not (Test-GullNoPrivateTable $mutatedDriver)) 'injecting the private-table identifier or GetFields() turns the same token red'
Check 'driver-window-threshold-from-fixture' ($observer.Contains('GatlingGullIdentity.observationSeconds') -and -not ($observer -match 'WindowFull\([^)]*240')) 'budget comes from the fixture identity (observationSeconds), never a literal in WindowFull'
Check 'driver-height-source-getbounds' ($observer.Contains('gullAnimator.GetBounds') -and $observer.Contains('replicaTable.GetBounds') -and $observer.Contains('gauge-method-mismatch:introHeight')) 'both ends label <member>.GetBounds and the method-mismatch marker exists'

# #316: 产品侧「五处不动」= 机械断言：base 与 HEAD 逐块 bytes + sha256 必须完全相同（行尾归一化为 LF 后比较）。
$productPath = Join-Path $root 'src/EtgMultiplayerBosses.cs'
$productHeadText = if (Test-Path -LiteralPath $productPath) { [IO.File]::ReadAllText($productPath) } else { '' }
$productBaseText = ''
try {
    $baseRevPath = $ProductBase + ':src/EtgMultiplayerBosses.cs'
    $baseLines = & git -C $root show $baseRevPath
    if ($null -ne $baseLines) { $productBaseText = [string]::Join([string][char]10, [string[]]$baseLines) }
} catch { $productBaseText = '' }
Check 'product-base-available' ($productBaseText.Length -gt 0 -and $productHeadText.Length -gt 0) ('base=' + $ProductBase + ' headBytes=' + $productHeadText.Length)
function ConvertTo-GullLf([string]$text) {
    if ([string]::IsNullOrEmpty($text)) { return '' }
    return $text.Replace(([string][char]13 + [string][char]10), [string][char]10)
}
function Get-GullBlock([string]$text, [string]$startAnchor, [string]$endAnchor) {
    $lf = ConvertTo-GullLf $text
    $i = $lf.IndexOf($startAnchor, [StringComparison]::Ordinal)
    if ($i -lt 0) { return $null }
    $j = $lf.IndexOf($endAnchor, $i, [StringComparison]::Ordinal)
    if ($j -lt 0) { return $null }
    return $lf.Substring($i, $j - $i + $endAnchor.Length)
}
function Get-GullSha([string]$text) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $bytes = [Text.Encoding]::UTF8.GetBytes($text)
        return (($sha.ComputeHash($bytes) | ForEach-Object { $_.ToString('x2') }) -join '')
    } finally { $sha.Dispose() }
}
$productBlocks = @(
    @{ name = 'product-block-declarations'; start = 'private readonly Dictionary<int, tk2dSprite> bossIntroSprites'; end = 'private readonly Dictionary<int, tk2dSprite> bossIntroGuns = new Dictionary<int, tk2dSprite>();' }
    @{ name = 'product-block-sprite-write'; start = 'if (!bossIntroSprites.TryGetValue(frame.id, out sprite) || sprite == null)'; end = 'sprite.renderer.enabled = (frame.flags & 16) != 0;' }
    @{ name = 'product-block-gun-write'; start = 'if ((frame.flags & 32) != 0 && (!bossIntroGuns.TryGetValue(frame.id, out gun) || gun == null))'; end = 'gun.UpdateZDepth();' }
    @{ name = 'product-block-recycle'; start = 'if (bossIntroSprites.Count > 0)'; end = 'if (!extant.Contains(introIds[i])) DestroyBossIntroActors(introIds[i]);' }
    @{ name = 'product-block-destroy'; start = 'private void DestroyBossIntroActors(int id)'; end = 'FinishGullIntroPresentation(id);' }
    @{ name = 'product-block-clear-all'; start = 'foreach (int id in new List<int>(bossIntroSprites.Keys)) DestroyBossIntroActors(id);'; end = 'foreach (int id in new List<int>(bossIntroSprites.Keys)) DestroyBossIntroActors(id);' }
    @{ name = 'product-block-draw-gate'; start = 'private static BossIntroDrawState SelectBossIntroDrawState(byte flags)'; end = 'state.recordMissing = running && !material;' }
    @{ name = 'product-block-shadow-write'; start = 'shadow.renderer.enabled = (frame.flags & 64) != 0;'; end = 'shadow.UpdateZDepth();' }
    @{ name = 'product-block-intro-on'; start = '+ " introSpr=" + (introSprite == null ? -1 : introSprite.spriteId)'; end = '+ " introOn=" + (introSprite == null || introSprite.renderer == null ? -1 : (introSprite.renderer.enabled ? 1 : 0))' }
)
foreach ($block in $productBlocks) {
    $baseBlock = Get-GullBlock $productBaseText $block.start $block.end
    $headBlock = Get-GullBlock $productHeadText $block.start $block.end
    $baseSha = if ($null -eq $baseBlock) { 'MISSING' } else { Get-GullSha $baseBlock }
    $headSha = if ($null -eq $headBlock) { 'MISSING' } else { Get-GullSha $headBlock }
    $headBytes = if ($null -eq $headBlock) { -1 } else { [Text.Encoding]::UTF8.GetByteCount($headBlock) }
    $same = ($null -ne $baseBlock -and $null -ne $headBlock -and $baseBlock.Length -eq $headBlock.Length -and $baseSha -eq $headSha)
    Check $block.name $same ('bytes=' + $headBytes + ' sha256=' + $headSha + ' baseSha256=' + $baseSha)
}

# #316: 每帧路径不得分配：per-frame 方法体内不得出现 new int[ / ToArray / ToList / foreach；
# SnapshotBossIntroTable 是唯一允许 new int[ 的方法（低频、驱动侧 <=1 Hz）。
function Get-GullMethodBody([string]$text, [string]$signature) {
    $lf = ConvertTo-GullLf $text
    $i = $lf.IndexOf($signature, [StringComparison]::Ordinal)
    if ($i -lt 0) { return $null }
    $close = [string][char]10 + '        }'
    $j = $lf.IndexOf($close, $i, [StringComparison]::Ordinal)
    if ($j -lt 0) { return $null }
    return $lf.Substring($i, $j - $i + $close.Length)
}
$perFrameMethods = @(
    'private int SnapshotBossIntroCount()',
    'private BossIntroSpriteSnapshot SnapshotBossIntroSprite(int id)',
    'private BossIntroSpriteSnapshot SnapshotBossIntroSpriteForActor(AIActor actor)',
    'private BossIntroSpriteSnapshot SnapshotBossIntroGunForActor(AIActor actor)',
    'private int SnapshotBossIntroIdForActor(AIActor actor)',
    'private static BossIntroSpriteSnapshot EmptyBossIntroSnapshot()',
    'private static BossIntroSpriteSnapshot FillBossIntroSnapshot('
)
$perFrameOffenders = @()
foreach ($signature in $perFrameMethods) {
    $body = Get-GullMethodBody $productHeadText $signature
    if ($null -eq $body) { $perFrameOffenders += ($signature + ':missing'); continue }
    foreach ($forbidden in @('new int[', 'ToArray', 'ToList', 'foreach')) {
        if ($body.Contains($forbidden)) { $perFrameOffenders += ($signature + ':' + $forbidden) }
    }
}
Check 'product-readonly-no-allocation' ($perFrameOffenders.Count -eq 0) ($perFrameOffenders -join ',')
$tableBody = Get-GullMethodBody $productHeadText 'private BossIntroTableSnapshot SnapshotBossIntroTable()'
$tableAllocs = if ($null -eq $tableBody) { -1 } else { $tableBody.Split([string[]]@('new int['), [StringSplitOptions]::None).Length - 1 }
$tableClean = ($null -ne $tableBody) -and (-not $tableBody.Contains('ToArray')) -and (-not $tableBody.Contains('ToList')) -and (-not $tableBody.Contains('foreach'))
Check 'product-table-ids-single-allocation' ($tableAllocs -eq 1 -and $tableClean) ('new int[ count=' + $tableAllocs)
# 4) driver must stay observation-only: default INCOMPLETE and no PASS branch
Check 'observer-defaults-incomplete' ($observer.Contains('INCOMPLETE(read-only-sample-only)') -and -not $observer.Contains('status = "PASS"')) 'no auto PASS'
# GO-80e return: the attach line must be emitted BEFORE the first sample line, else "attached but no
# phase yet" is indistinguishable from "never attached" (the whole point of the attach evidence).
$attachNeedle = $observer.IndexOf('GullRoomLog.Attach(', [StringComparison]::Ordinal)
$sampleNeedle = $observer.IndexOf('GullRoomLog.Sample(', [StringComparison]::Ordinal)
Check 'observer-attach-before-sample' ($attachNeedle -ge 0 -and $sampleNeedle -ge 0 -and $attachNeedle -lt $sampleNeedle) ('attachAt=' + $attachNeedle + ' sampleAt=' + $sampleNeedle)
Check 'observer-reads-native-gull-parts' ($observer.Contains('GatlingGullIntroDoer') -and $observer.Contains('GatlingGullOutroDoer') -and $observer.Contains('numFeathersToSpawn')) 'read-only native objects'
Check 'observer-no-transport-tokens' (($observer -notmatch 'AIActor\s*\.\s*Spawn\s*\(') -and ($observer -notmatch '\.\s*WarpToPoint\s*\(') -and ($observer -notmatch 'Teleport\s*\(')) 'no direct transport'
$result = [ordered]@{
    schema = 1
    status = $(if ($failed.Count) { 'FAIL' } else { 'PASS' })
    testId = $id
    routePlanSha256 = $(if ($null -ne $planResult) { $planResult.RoutePlanSha256 } else { '' })
    checks = $checks.Count
    failures = @($failed)
    nativeExecution = $false
    rows = $checks
}
if ($Out) {
    New-Item -ItemType Directory -Path $Out -Force | Out-Null
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'static-gate.json') -Encoding utf8NoBOM
}
[pscustomobject]$result | ConvertTo-Json -Depth 4
if ($failed.Count) { exit 1 }
