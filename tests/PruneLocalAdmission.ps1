param([Parameter(Mandatory)][string]$Output, [switch]$SkipFileSymlink)
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$tool = Join-Path $project 'tools/prune_local.ps1'
$helper = Join-Path $project 'tools/prune_local_admission.ps1'
$Output = [IO.Path]::GetFullPath($Output)
$local = (Join-Path $project 'local').TrimEnd('\') + '\'
if (-not $Output.StartsWith($local, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Output)) { throw '输出必须是新的本仓库 local 子目录。' }
$null = New-Item -ItemType Directory -Path $Output
$checks = [Collections.Generic.List[object]]::new()
$cases = [Collections.Generic.List[object]]::new()
$failure = $null; $linkStatus = 'NOT_ATTEMPTED'; $fileLinkStatus = 'NOT_ATTEMPTED'; $fileLinkError = $null; $inputs = @()
function Check([bool]$Ok, [string]$Name) {
    $checks.Add(@{ name = $Name; passed = $Ok }); if (-not $Ok) { throw "FAIL $Name" }
}
function Identity([string]$Path, [string]$Relative) {
    $item = Get-Item -LiteralPath $Path
    return @{ path = $Relative; bytes = $item.Length; sha256 = (Get-FileHash -LiteralPath $Path).Hash }
}
function Probe([hashtable]$Arguments) {
    $lines = [Collections.Generic.List[string]]::new(); $threw = $false
    try { & $tool @Arguments | ForEach-Object { $lines.Add([string]$_) } } catch { $threw = $true }
    return @{ threw = $threw; data = (($lines -join "`n") | ConvertFrom-Json -AsHashtable) }
}
function Case([string]$Name, [scriptblock]$Mutate, [string]$ExpectedReason, [string]$ExpectedStatus = 'REVIEW_REQUIRED') {
    $m = $base | ConvertTo-Json -Depth 16 | ConvertFrom-Json -AsHashtable
    & $Mutate $m
    $path = Join-Path $root "local/case-$($cases.Count).json"
    $m | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $path -Encoding utf8NoBOM
    $probe = Probe @{ ProjectRoot = $root; ReviewManifest = $path }
    $a = $probe.data.admission
    $reasons = @($a.reason) + @($a.entries | ForEach-Object { $_.reason })
    $cases.Add(@{ name = $Name; manifest = (Identity $path $path); result = $probe.data.result
        status = $probe.data.status; reasons = $reasons; matched = $a.matchedCount })
    Check (-not $probe.threw -and $probe.data.status -eq $ExpectedStatus) "$Name 状态"
    if ($ExpectedReason) { Check ($ExpectedReason -in $reasons) "$Name 原因" }
    Check (-not $a.approvedToDelete -and -not $a.applyEnabled -and $probe.data.deletedCount -eq 0 -and
        (Test-Path -LiteralPath $probe.data.result)) "$Name 留证且不授权"
}
try {
    foreach ($path in @($tool, $helper)) {
        $tokens = $null; $errors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
        Check ($errors.Count -eq 0) "AST $([IO.Path]::GetFileName($path))"
        $commands = @($ast.FindAll({ param($n) $n -is [Management.Automation.Language.CommandAst] }, $true) | ForEach-Object { $_.GetCommandName() })
        Check (-not @($commands | Where-Object { $_ -match '^(Remove-Item|del|erase|rm|rmdir|Move-Item|Start-Process|Invoke-Expression)$' }).Count) '无删除/移动/动态执行命令'
        Check (-not ($ast.Extent.Text -match '\]::(Delete|Move)\(')) '无静态删除/移动API'
    }
    $legacyOutput = Join-Path $Output 'legacy'
    & (Join-Path $PSScriptRoot 'test_prune_local.ps1') -Output $legacyOutput | Out-Null
    $legacy = Get-Content (Join-Path $legacyOutput 'result.json') -Raw | ConvertFrom-Json
    Check ($legacy.status -eq 'PASS' -and $legacy.checks.Count -eq 43) '旧43项只读入口回归（不是删除验收）'
    $root = Join-Path $Output 'fixture-project'
    $scope = 'local/floor-readiness-native-20261011-synthetic'
    $batch = Join-Path $root $scope
    $null = New-Item -ItemType Directory -Path $batch
    $generator = Identity (Join-Path $project 'tests/test_floor_readiness_native.ps1') 'tests/test_floor_readiness_native.ps1'
    $generator.commit = 'ce1b08115262fce7f1be7d54b0426a8476bc6b49'
    $source = Identity (Join-Path $project 'tests/FloorReadinessNativeIlRegression.cs') 'tests/FloorReadinessNativeIlRegression.cs'
    $source.commit = $generator.commit
    $log = Join-Path $batch 'il-test.log'
    [IO.File]::WriteAllText($log, "ok`r`n", [Text.UTF8Encoding]::new($false))
    $resultPath = Join-Path $batch 'result.json'
    @{ runnerSha256 = $generator.sha256; fixtureSha256 = $source.sha256; ilOutput = @('ok') } |
        ConvertTo-Json | Set-Content -LiteralPath $resultPath -Encoding utf8NoBOM
    # 一个9.8KB受控测试源码副本供Git绑定正控，不复制产品源码或程序集。
    $copyPath = Join-Path $batch 'FloorReadinessNativeIlRegression.cs'
    [IO.File]::WriteAllBytes($copyPath, [IO.File]::ReadAllBytes((Join-Path $project $source.path)))
    $inputs = @($log, $resultPath, $copyPath) | ForEach-Object { Identity $_ $_ }
    $base = @{ schema = 'prune-admission-v1'; before = '2026-10-12'; scopes = @($scope); entries = @(
        @{ id = 'tiny-log'; target = (Identity $log "$scope/il-test.log"); retained = (Identity $resultPath "$scope/result.json")
            provenance = @{ kind = 'result-log-crlf-v1'; field = 'ilOutput'; basis = 'native-runner.ilOutput'; generator = $generator } }) }
    Case '精确日志正控' {} '' 'REVIEW_ONLY'
    Case 'Git源复制正控' { param($m)
        $m.entries[0].target = Identity $copyPath "$scope/FloorReadinessNativeIlRegression.cs"
        $m.entries[0].provenance = @{ kind = 'native-fixture-copy-v1'; basis = 'native-runner.fixtureCopy'; generator = $generator; source = $source }
    } '' 'REVIEW_ONLY'
    Case '同长度异内容哈希' { param($m) $m.entries[0].target.sha256 = 'A' * 64 } 'IDENTITY_MISMATCH'
    Case '长度被改' { param($m) $m.entries[0].target.bytes++ } 'IDENTITY_MISMATCH'
    Case '证据哈希被改' { param($m) $m.entries[0].retained.sha256 = 'B' * 64 } 'IDENTITY_MISMATCH'
    Case '证据路径缺失' { param($m) $m.entries[0].retained.path = "$scope/missing.json" } 'RETAINED_RESULT_NOT_BOUND_TO_BATCH'
    Case '缺证据字段' { param($m) $m.entries[0].Remove('retained') } 'SCHEMA_FIELDS'
    Case '旧schema' { param($m) $m.schema = 1 } 'UNSUPPORTED_SCHEMA'
    Case 'schema数组不强转' { param($m) $m.schema = @('prune-admission-v1') } 'UNSUPPORTED_SCHEMA'
    Case '来源数组不强转' { param($m) $m.entries[0].provenance.kind = @('result-log-crlf-v1') } 'PROVENANCE_REQUIRED'
    Case '来源字段数组不强转' { param($m) $m.entries[0].provenance.field = @('ilOutput') } 'PROVENANCE_FORMAT'
    Case '非整数长度' { param($m) $m.entries[0].target.bytes = '4' } 'IDENTITY_FORMAT'
    Case '未知来源' { param($m) $m.entries[0].provenance.kind = 'extension-is-generated' } 'UNSUPPORTED_PROVENANCE'
    Case '未知顶层授权字段' { param($m) $m.approvedToDelete = $true } 'SCHEMA_FIELDS'
    Case '未知来源字段' { param($m) $m.entries[0].provenance.approved = $true } 'SCHEMA_FIELDS'
    Case '根外路径' { param($m) $m.entries[0].target.path = '../outside.log' } 'PATH_ALIAS'
    Case '反斜杠别名' { param($m) $m.entries[0].target.path = $m.entries[0].target.path.Replace('/', '\') } 'PATH_NOT_LITERAL'
    Case 'ADS' { param($m) $m.entries[0].target.path += ':stream' } 'PATH_NOT_LITERAL'
    Case '尾点别名' { param($m) $m.entries[0].target.path += '.' } 'PATH_ALIAS'
    Case '重复目标大小写别名' { param($m)
        $dupe = $m.entries[0] | ConvertTo-Json -Depth 10 | ConvertFrom-Json -AsHashtable
        $dupe.id = 'dupe'; $dupe.target.path = $dupe.target.path.ToUpperInvariant(); $m.entries += $dupe
    } 'DUPLICATE_TARGET_ALIAS'
    Case '相同scope重复' { param($m) $m.scopes += $m.scopes[0] } 'DUPLICATE_SCOPE'
    Case '重复scope' { param($m) $m.scopes += $m.scopes[0].ToUpperInvariant() } 'SCOPE_FORMAT'
    Case '目标不在字面范围' { param($m) $m.entries[0].target.path = 'local/other-20261011/il-test.log' } 'TARGET_OUTSIDE_LITERAL_SCOPE'
    Case '独立真实策略denylist' { param($m)
        $m.scopes = @('local/issue5-owner-transition-20261012')
    } 'PRIOR_POLICY_SCOPE_EXCLUDED'
    Case '活跃issue17单独排除' { param($m) $m.scopes = @('local/issue17-synthetic-20261012') } 'ACTIVE_ISSUE17_EXCLUDED'
    Case '当日其他批次不纳入' { param($m) $m.scopes = @('local/other-20261012-synthetic') } 'SCOPE_DATE_REVIEW_REQUIRED'
    Case '未来Before' { param($m) $m.before = '2999-01-01' } 'BEFORE_INVALID_OR_FUTURE'
    Case '错误生成依据' { param($m) $m.entries[0].provenance.basis = 'because-log-extension' } 'GENERATION_BASIS_MISMATCH'
    Case '未审生成器' { param($m) $m.entries[0].provenance.generator.sha256 = 'C' * 64 } 'UNREVIEWED_GENERATOR'
    Case 'Git版本不可用' { param($m) $m.entries[0].provenance.generator.commit = '0' * 40 } 'GIT_COMMIT_UNAVAILABLE'
    Case '复制的Git版本不可用' { param($m)
        $m.entries[0].target = Identity $copyPath "$scope/FloorReadinessNativeIlRegression.cs"
        $badSource = $source.Clone(); $badSource.commit = '0' * 40
        $m.entries[0].provenance = @{ kind = 'native-fixture-copy-v1'; basis = 'native-runner.fixtureCopy'; generator = $generator; source = $badSource }
    } 'GIT_COMMIT_UNAVAILABLE'
    Case '复制依据数组不强转' { param($m)
        $m.entries[0].target = Identity $copyPath "$scope/FloorReadinessNativeIlRegression.cs"
        $m.entries[0].provenance = @{ kind = 'native-fixture-copy-v1'; basis = @('native-runner.fixtureCopy'); generator = $generator; source = $source }
    } 'PROVENANCE_FORMAT'
    $missingScope = 'local/floor-readiness-native-20261011-missing'
    $null = New-Item -ItemType Directory -Path (Join-Path $root $missingScope)
    Case '实物保留证据缺失' { param($m)
        $m.scopes = @($missingScope); $m.entries[0].target.path = "$missingScope/il-test.log"; $m.entries[0].retained.path = "$missingScope/result.json"
    } 'INPUT_UNSAFE_OR_MISSING'
    $originalResult = [IO.File]::ReadAllBytes($resultPath)
    @{ runnerSha256 = $generator.sha256; ilOutput = @(42) } | ConvertTo-Json | Set-Content $resultPath -Encoding utf8NoBOM
    Case '保留输出不是字符串' { param($m) $m.entries[0].retained = Identity $resultPath "$scope/result.json" } 'RESULT_OUTPUT_NOT_STRING_ARRAY'
    @{ runnerSha256 = ('D' * 64); ilOutput = @('ok') } | ConvertTo-Json | Set-Content $resultPath -Encoding utf8NoBOM
    Case '保留结果伪生成器绑定' { param($m) $m.entries[0].retained = Identity $resultPath "$scope/result.json" } 'RESULT_GENERATOR_BINDING'
    @{ runnerSha256 = @($generator.sha256); ilOutput = @('ok') } | ConvertTo-Json | Set-Content $resultPath -Encoding utf8NoBOM
    Case '保留生成器哈希数组不强转' { param($m) $m.entries[0].retained = Identity $resultPath "$scope/result.json" } 'RESULT_GENERATOR_BINDING'
    @{ runnerSha256 = $generator.sha256; fixtureSha256 = @($source.sha256) } | ConvertTo-Json | Set-Content $resultPath -Encoding utf8NoBOM
    Case '复制源哈希数组不强转' { param($m)
        $m.entries[0].target = Identity $copyPath "$scope/FloorReadinessNativeIlRegression.cs"
        $m.entries[0].retained = Identity $resultPath "$scope/result.json"
        $m.entries[0].provenance = @{ kind = 'native-fixture-copy-v1'; basis = 'native-runner.fixtureCopy'; generator = $generator; source = $source }
    } 'COPY_SOURCE_BINDING_MISMATCH'
    [IO.File]::WriteAllBytes($resultPath, $originalResult)
    # 只读核心Git绑定负控：本轮自己修改的入口与固定Git基线不符，绝不修改被比较的源。
    $tokens = $null; $errors = $null
    $entryAst = [Management.Automation.Language.Parser]::ParseFile($tool, [ref]$tokens, [ref]$errors)
    foreach ($f in $entryAst.FindAll({ param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] }, $false)) { . ([scriptblock]::Create($f.Extent.Text)) }
    . $helper
    $changed = Identity $tool 'tools/prune_local.ps1'; $changed.commit = $generator.commit
    $gitReason = ''; try { $null = Read-PruneIdentity $changed $project $true } catch { $gitReason = $_.Exception.Message }
    Check ($gitReason -eq 'GIT_SOURCE_MISMATCH') 'Git字节绑定拒绝工作树与固定commit不同'
    $large = Join-Path $batch 'tiny-limit-input.txt'; [IO.File]::WriteAllText($large, '12345')
    $limitReason = ''; try { $null = Read-PruneFile $large $root 4 } catch { $limitReason = $_.Exception.Message }
    Check ($limitReason -eq 'INPUT_TOO_LARGE') '有界读取拒绝超额（5字节夹具）'
    # 修改的只有合成夹具；原始输入身份在result中保留，测试后恢复以验证不由入口修改。
    [IO.File]::WriteAllText($log, "NO`r`n", [Text.UTF8Encoding]::new($false))
    Case '实物同长度篡改' {} 'IDENTITY_MISMATCH'
    Case '实物与清单同改仍不等保留内容' { param($m) $m.entries[0].target = Identity $log "$scope/il-test.log" } 'LOG_CONTENT_NOT_EXACT'
    [IO.File]::WriteAllText($log, "ok`r`n", [Text.UTF8Encoding]::new($false))
    $duplicateJson = Join-Path $root 'local/duplicate-keys.json'
    [IO.File]::WriteAllText($duplicateJson, '{"schema":"prune-admission-v1","schema":1}', [Text.UTF8Encoding]::new($false))
    $probe = Probe @{ ProjectRoot = $root; ReviewManifest = $duplicateJson }
    Check ($probe.data.status -eq 'REVIEW_REQUIRED' -and $probe.data.admission.reason -eq 'INVALID_OR_AMBIGUOUS_JSON') '重复JSON键拒绝并留证'
    $probe = Probe @{ ProjectRoot = $root; ReviewManifest = $duplicateJson; Before = '2026-10-12' }
    Check ($probe.threw -and $probe.data.status -eq 'BLOCKED' -and $probe.data.error -like 'REVIEW_MODE_PARAMETER_CONFLICT*') '两种模式参数冲突不默默忽略'
    $noScan = & {
        function Get-ChildItem { throw '禁止扫描local' }
        Probe @{ ProjectRoot = $root; ReviewManifest = (Join-Path $root 'local/case-0.json') }
    }
    Check (-not $noScan.threw -and $noScan.data.status -eq 'REVIEW_ONLY') '窄清单不枚举全部local'
    Check ($noScan.data.admission.validator.Count -eq 2 -and -not $noScan.data.approvedToDelete) '结果绑定入口与助手身份且无授权'
    foreach ($apply in @('', '../old-schema.json', $duplicateJson)) {
        $probe = Probe @{ ProjectRoot = $root; ApplyPlan = $apply; ReviewManifest = $duplicateJson }
        Check ($probe.threw -and $probe.data.status -eq 'BLOCKED' -and $probe.data.error -like 'APPLY_DISABLED*' -and $probe.data.deletedCount -eq 0) 'Apply优先且始终拒绝，不读取清单'
    }
    $linkScope = 'local/floor-readiness-native-20261011-link'
    $link = Join-Path $root $linkScope
    try { $null = New-Item -ItemType Junction -Path $link -Target $batch; $linkStatus = 'CREATED_SYNTHETIC_JUNCTION' }
    catch { $linkStatus = 'UNAVAILABLE_NO_RETRY' }
    if ($linkStatus -eq 'CREATED_SYNTHETIC_JUNCTION') {
        Case '重解析祖先拒绝' { param($m)
            $m.scopes = @($linkScope); $m.entries[0].target.path = "$linkScope/il-test.log"; $m.entries[0].retained.path = "$linkScope/result.json"
        } ''
        $last = $cases[$cases.Count - 1]
        Check ('REPARSE_EXCLUDED' -in $last.reasons) '实际junction负控命中（仅新合成目标）'
    }
    if ($SkipFileSymlink) { $fileLinkStatus = 'SKIPPED_PREVIOUS_UNAVAILABLE' }
    else {
        $fileLinkScope = 'local/floor-readiness-native-20261011-filelink'
        $fileLinkBatch = Join-Path $root $fileLinkScope
        $null = New-Item -ItemType Directory -Path $fileLinkBatch
        [IO.File]::WriteAllBytes((Join-Path $fileLinkBatch 'result.json'), $originalResult)
        try {
            $null = New-Item -ItemType SymbolicLink -Path (Join-Path $fileLinkBatch 'il-test.log') -Target $log
            $fileLinkStatus = 'CREATED_SYNTHETIC_SYMLINK'
        } catch {
            $fileLinkStatus = 'UNAVAILABLE_NO_RETRY'
            $fileLinkError = @{ type = $_.Exception.GetType().FullName; id = $_.FullyQualifiedErrorId }
        }
    }
    if ($fileLinkStatus -eq 'CREATED_SYNTHETIC_SYMLINK') {
        Case '重解析目标拒绝' { param($m)
            $m.scopes = @($fileLinkScope); $m.entries[0].target.path = "$fileLinkScope/il-test.log"; $m.entries[0].retained.path = "$fileLinkScope/result.json"
        } 'REPARSE_EXCLUDED'
    }
    foreach ($input in $inputs) { Check ((Get-FileHash -LiteralPath $input.path).Hash -eq $input.sha256) '合成输入结束身份不变' }
} catch { $failure = $_.Exception.Message }
# 不沿junction量测，不调用清理：当前唯一入口的Apply禁用，残留明确记BLOCKED。
$files = [Collections.Generic.List[object]]::new(); $links = [Collections.Generic.List[string]]::new()
function Measure-PruneFixture([string]$Path) {
    foreach ($item in Get-ChildItem -LiteralPath $Path -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $links.Add($item.FullName); continue }
        if ($item.PSIsContainer) { Measure-PruneFixture $item.FullName } else { $files.Add($item) }
    }
}
Measure-PruneFixture $Output
$bytes = [long](($files | Measure-Object Length -Sum).Sum)
$result = [ordered]@{ status = $(if ($failure) { 'FAIL' } else { 'PASS' }); error = $failure; checks = $checks.ToArray()
    cases = $cases.ToArray(); inputs = @($inputs); reparseTest = $linkStatus; fileReparseTest = $fileLinkStatus
    fileReparseError = $fileLinkError
    source = @($tool, $helper, (Join-Path $project 'tools/prune_local_policy.json'), $PSCommandPath) | ForEach-Object { Identity $_ $_ }
    boundary = '只读证据校验；未验证删除、无占用、稳定句柄、TOCTOU或原生功能。'
    cleanup = @{ status = 'BLOCKED'; reason = 'APPLY_DISABLED_REVIEW_REQUIRED'; deletedCount = 0; deletedLogicalBytes = 0
        beforeCount = $files.Count; afterCount = $files.Count; beforeLogicalBytes = $bytes; afterLogicalBytes = $bytes
        reparseExcluded = $links.ToArray(); resultExcludedFromMeasurement = $true
        retainedUse = '当前微型夹具/身份/拒绝回执用于审核和补负控；非永久pin，后续退役须另审唯一入口。' } }
$result | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $Output 'result.json') -Encoding utf8NoBOM
@{ status = $result.status; checks = $checks.Count; cases = $cases.Count; output = $Output; cleanup = $result.cleanup } | ConvertTo-Json -Depth 6
if ($failure) { throw $failure }
