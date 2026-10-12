# #20 窄清单只读校验。由唯一入口 dot-source；无删除、执行授权或大目录扫描。
function Assert-PruneKeys($Object, [string[]]$Keys) {
    if ($Object -isnot [Collections.IDictionary] -or $Object.Count -ne $Keys.Count) { throw 'SCHEMA_FIELDS' }
    foreach ($key in $Object.Keys) { if ($key -cnotin $Keys) { throw 'SCHEMA_FIELDS' } }
}
function Read-PruneJson([byte[]]$Data) {
    $doc = $null
    try {
        $text = [Text.UTF8Encoding]::new($false, $true).GetString($Data)
        $doc = [Text.Json.JsonDocument]::Parse($text)
        function Visit-PruneJson($Element, [int]$Depth) {
            if ($Depth -gt 24) { throw 'JSON_DEPTH' }
            if ($Element.ValueKind -eq [Text.Json.JsonValueKind]::Object) {
                $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
                foreach ($p in $Element.EnumerateObject()) {
                    if (-not $seen.Add($p.Name)) { throw 'JSON_DUPLICATE_KEY' }
                    Visit-PruneJson $p.Value ($Depth + 1)
                }
            } elseif ($Element.ValueKind -eq [Text.Json.JsonValueKind]::Array) {
                foreach ($v in $Element.EnumerateArray()) { Visit-PruneJson $v ($Depth + 1) }
            }
        }
        Visit-PruneJson $doc.RootElement 0
        # PowerShell 7.5+ otherwise silently turns ISO JSON strings into DateTime values.
        if (-not (Get-Command ConvertFrom-Json).Parameters.ContainsKey('DateKind')) {
            throw 'POWERSHELL_7_5_JSON_STRING_MODE_REQUIRED'
        }
        return ConvertFrom-Json -InputObject $text -AsHashtable -Depth 24 -NoEnumerate -DateKind String
    } catch { throw 'INVALID_OR_AMBIGUOUS_JSON' }
    finally { if ($doc) { $doc.Dispose() } }
}
function Get-PruneLiteralPath([string]$Relative, [string]$Root) {
    # 窄格式只接受仓库相对 / 路径；拒绝别名，而不是默默修复 ..、ADS、8.3 或尾点。
    if (-not $Relative -or $Relative -cnotmatch '^[A-Za-z0-9_ .\-/]+$') { throw 'PATH_NOT_LITERAL' }
    foreach ($part in $Relative.Split('/')) {
        if (-not $part -or $part -in @('.', '..') -or $part.EndsWith('.') -or $part.EndsWith(' ') -or
            $part -match '^(?i:CON|PRN|AUX|NUL|COM[0-9]|LPT[0-9])(?:\.|$)') { throw 'PATH_ALIAS' }
    }
    $full = [IO.Path]::GetFullPath((Join-Path $Root $Relative))
    $prefix = [IO.Path]::GetFullPath($Root).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
    if (-not $full.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase)) { throw 'PATH_OUTSIDE_ROOT' }
    return $full
}
function Read-PruneFile([string]$Path, [string]$Root, [long]$Limit = 2097152) {
    try { $item = Assert-PrunePath $Path $Root $false }
    catch {
        if ($_.Exception.Message -like '拒绝重解析点*') { throw 'REPARSE_EXCLUDED' }
        throw 'INPUT_UNSAFE_OR_MISSING'
    }
    if ($item.Length -gt $Limit) { throw 'INPUT_TOO_LARGE' }
    $length = $item.Length; $modified = $item.LastWriteTimeUtc
    # 有界读取；前后元数据检查不是稳定句柄/TOCTOU 证明，结果始终声明该缺口。
    $stream = [IO.File]::OpenRead($item.FullName)
    $reader = [IO.BinaryReader]::new($stream)
    try { $data = $reader.ReadBytes([int]($Limit + 1)) }
    finally { $reader.Dispose(); $stream.Dispose() }
    $after = Assert-PrunePath $Path $Root $false
    if ($data.Length -gt $Limit -or $after.Length -ne $length -or $after.LastWriteTimeUtc -ne $modified) { throw 'INPUT_CHANGED' }
    return [pscustomobject]@{ path = $item.FullName; bytes = $data.LongLength
        sha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($data)); data = $data }
}
function Read-PruneIdentity($Identity, [string]$Root, [bool]$Git = $false) {
    $keys = @('path', 'bytes', 'sha256'); if ($Git) { $keys += 'commit' }
    Assert-PruneKeys $Identity $keys
    if ($Identity.path -isnot [string] -or $Identity.sha256 -isnot [string] -or
        $Identity.sha256 -cnotmatch '^[A-Fa-f0-9]{64}$' -or
        ($Identity.bytes -isnot [int] -and $Identity.bytes -isnot [long]) -or
        $Identity.bytes -lt 0 -or $Identity.bytes -gt 2097152) { throw 'IDENTITY_FORMAT' }
    $full = Get-PruneLiteralPath $Identity.path $Root
    $file = Read-PruneFile $full $Root
    if ($file.bytes -ne $Identity.bytes -or $file.sha256 -ne $Identity.sha256) { throw 'IDENTITY_MISMATCH' }
    if ($Git) {
        if ($Identity.commit -isnot [string] -or $Identity.commit -cnotmatch '^[a-fA-F0-9]{40}$') { throw 'GIT_COMMIT_FORMAT' }
        # 只读解析对象。Git 源属于工具所在仓库，不随测试用 ProjectRoot 指向伪仓库。
        $kind = @(& git -C $Root cat-file -t $Identity.commit 2>&1)
        if ($LASTEXITCODE -ne 0 -or $kind.Count -ne 1 -or $kind[0] -cne 'commit') { throw 'GIT_COMMIT_UNAVAILABLE' }
        $blob = @(& git -C $Root rev-parse --verify "$($Identity.commit):$($Identity.path)" 2>&1)
        if ($LASTEXITCODE -ne 0 -or $blob.Count -ne 1 -or $blob[0] -notmatch '^[a-fA-F0-9]{40}$') { throw 'GIT_SOURCE_UNAVAILABLE' }
        $header = [Text.Encoding]::ASCII.GetBytes("blob $($file.bytes)`0")
        $hash = [Security.Cryptography.IncrementalHash]::CreateHash([Security.Cryptography.HashAlgorithmName]::SHA1)
        try { $hash.AppendData($header); $hash.AppendData($file.data); $actual = [Convert]::ToHexString($hash.GetHashAndReset()) }
        finally { $hash.Dispose() }
        if ($actual -ne $blob[0]) { throw 'GIT_SOURCE_MISMATCH' }
    }
    return $file
}
function Get-PruneExclusion([string]$Relative, $Policy) {
    # 当前活跃 #17 是另一独立边界，不把它伪写成每个文件曾遭策略拒绝。
    if ($Relative.StartsWith('local/issue17-', [StringComparison]::OrdinalIgnoreCase)) { return 'ACTIVE_ISSUE17_EXCLUDED' }
    foreach ($item in $Policy.exclusions) {
        if ($Relative.StartsWith($item.prefix, [StringComparison]::OrdinalIgnoreCase)) { return 'PRIOR_POLICY_SCOPE_EXCLUDED' }
    }
    return $null
}
function Read-PruneGeneratedEvidence($Entry, [string]$Scope, [string]$Project, [string]$GitRoot) {
    Assert-PruneKeys $Entry.provenance @('kind')
    if ($Entry.retained.path -cne "$Scope/run-completed.json") { throw 'COMPLETED_RUN_NOT_BOUND_TO_SCOPE' }
    $retained = Read-PruneIdentity $Entry.retained $Project
    $run = Read-PruneJson $retained.data
    Assert-PruneKeys $run @('schema', 'runId', 'output', 'startedAtUtc', 'completedAtUtc', 'outcome',
        'producer', 'recorder', 'start', 'processId', 'processStartedUtc', 'outputs', 'notProduced')
    if ($run.schema -cne 'prune-output-completed-v1' -or $run.output -cne $Scope -or
        $run.outcome -cnotin @('PASS', 'FAIL', 'CANCELLED') -or
        $run.outputs -isnot [array] -or $run.outputs.Count -lt 1 -or $run.outputs.Count -gt 16 -or
        $run.notProduced -isnot [array] -or $run.notProduced.Count -gt 16 -or
        $run.start.path -cne "$Scope/run-start.json" -or $run.runId -cnotmatch '^[a-f0-9-]{36}$' -or
        $run.producer.path -cnotmatch '^(tools|tests)/[A-Za-z0-9_./-]+\.ps1$' -or
        $run.recorder.path -cne 'tools/prune_local_outputs.ps1') { throw 'COMPLETED_RUN_SCHEMA' }
    $startFile = Read-PruneIdentity $run.start $Project
    $start = Read-PruneJson $startFile.data
    Assert-PruneKeys $start @('schema', 'runId', 'output', 'startedAtUtc', 'producer', 'recorder',
        'processId', 'processStartedUtc', 'declared')
    if ($start.schema -cne 'prune-output-start-v1' -or $start.runId -cne $run.runId -or
        $start.output -cne $Scope -or $start.startedAtUtc -cne $run.startedAtUtc -or
        $start.processId -ne $run.processId -or $start.processStartedUtc -cne $run.processStartedUtc -or
        $start.declared -isnot [array] -or $start.declared.Count -lt 1 -or $start.declared.Count -gt 16) {
        throw 'RUN_START_BINDING'
    }
    $started = [datetimeoffset]::MinValue; $completed = [datetimeoffset]::MinValue
    if (-not [datetimeoffset]::TryParse([string]$run.startedAtUtc, [ref]$started) -or
        -not [datetimeoffset]::TryParse([string]$run.completedAtUtc, [ref]$completed) -or
        $completed -lt $started -or $completed -gt [datetimeoffset]::UtcNow.AddMinutes(1)) { throw 'RUN_NOT_COMPLETED' }
    $producer = Read-PruneIdentity $run.producer $GitRoot
    $recorder = Read-PruneIdentity $run.recorder $GitRoot
    foreach ($key in @('producer', 'recorder')) {
        Assert-PruneKeys $start[$key] @('path', 'bytes', 'sha256')
        foreach ($field in @('path', 'bytes', 'sha256')) {
            if ($start[$key][$field] -cne $run[$key][$field]) { throw 'RUN_SOURCE_BINDING' }
        }
    }
    $declared = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($item in $start.declared) {
        Assert-PruneKeys $item @('name', 'existedBefore')
        if ($item.name -isnot [string] -or $item.name -cnotmatch '^[A-Za-z0-9_-][A-Za-z0-9_.-]*\.(cs|exe|log)$' -or
            $item.existedBefore -isnot [bool] -or $item.existedBefore -or -not $declared.Add($item.name)) {
            throw 'OUTPUT_NOT_DECLARED_ABSENT'
        }
        $null = Get-PruneLiteralPath "$Scope/$($item.name)" $Project
    }
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    $found = $null
    foreach ($output in $run.outputs) {
        Assert-PruneKeys $output @('path', 'bytes', 'sha256')
        $name = [IO.Path]::GetFileName([string]$output.path)
        if ($output.path -cne "$Scope/$name" -or -not $declared.Contains($name) -or
            -not $seen.Add($name)) { throw 'GENERATED_OUTPUT_SET_INVALID' }
        if ($output.path -ceq $Entry.target.path) { $found = $output }
    }
    foreach ($name in $run.notProduced) {
        if ($name -isnot [string] -or -not $declared.Contains($name) -or -not $seen.Add($name)) {
            throw 'GENERATED_OUTPUT_SET_INVALID'
        }
    }
    if ($seen.Count -ne $declared.Count -or -not $found) { throw 'GENERATED_TARGET_NOT_RECORDED' }
    $target = Read-PruneIdentity $Entry.target $Project
    if ($target.bytes -ne $found.bytes -or $target.sha256 -cne $found.sha256) { throw 'GENERATED_OUTPUT_HASH_CHANGED' }
    return @{ target = $target; retained = $retained; generator = $producer; recorder = $recorder
        source = $startFile; producer = @{ pid = $run.processId; startedUtc = $run.processStartedUtc } }
}
function Invoke-PruneAdmission([string]$ManifestPath, [string]$Project, [string]$GitRoot) {
    $r = [ordered]@{ schema = 'prune-admission-result-v1'; status = 'REVIEW_REQUIRED'; mode = 'READ_ONLY'
        applyEnabled = $false; approvedToDelete = $false; deletedCount = 0; deletedLogicalBytes = 0
        entries = @(); gaps = @('NO_QUIET_WINDOW_CLEARANCE', 'OPEN_HANDLES_UNKNOWN', 'FILE_ID_AND_HARDLINKS_UNVERIFIED',
            'NO_STABLE_ANCESTOR_OR_FILE_HANDLES', 'NO_TOCTOU_GUARANTEE', 'EXECUTION_AND_INTERRUPTION_TESTS_NOT_RUN') }
    $rows = [Collections.Generic.List[object]]::new()
    try {
        $r.validator = @('prune_local.ps1', 'prune_local_admission.ps1') | ForEach-Object {
            $vf = Read-PruneFile (Join-Path $PSScriptRoot $_) $GitRoot
            @{ path = $vf.path; bytes = $vf.bytes; sha256 = $vf.sha256 }
        }
        $policyFile = Read-PruneFile (Join-Path $PSScriptRoot 'prune_local_policy.json') $GitRoot 32768
        $policy = Read-PruneJson $policyFile.data
        Assert-PruneKeys $policy @('schema', 'exclusions')
        if ($policy.schema -isnot [string] -or $policy.schema -cne 'prune-prior-policy-v1' -or $policy.exclusions -isnot [array] -or $policy.exclusions.Count -lt 1) { throw 'DENYLIST_INVALID' }
        foreach ($item in $policy.exclusions) {
            Assert-PruneKeys $item @('prefix', 'evidence', 'classification')
            if ($item.prefix -isnot [string] -or -not $item.prefix.StartsWith('local/', [StringComparison]::Ordinal) -or
                $item.evidence -isnot [string] -or -not $item.evidence -or $item.classification -isnot [string] -or
                $item.classification -cne 'PRIOR_BLOCKED_SCOPE') { throw 'DENYLIST_INVALID' }
            $null = Get-PruneLiteralPath $item.prefix.TrimEnd('/') $Project
        }
        $r.policy = @{ path = $policyFile.path; sha256 = $policyFile.sha256; bytes = $policyFile.bytes }
        if (-not $ManifestPath) { throw 'MANIFEST_REQUIRED' }
        $fullManifest = if ([IO.Path]::IsPathFullyQualified($ManifestPath)) { [IO.Path]::GetFullPath($ManifestPath) } else { Get-PruneLiteralPath $ManifestPath $Project }
        $relativeManifest = [IO.Path]::GetRelativePath($Project, $fullManifest).Replace('\', '/')
        $canonicalManifest = Get-PruneLiteralPath $relativeManifest $Project
        if ($relativeManifest -cnotmatch '^(local/|tools/|docs/current/)') { throw 'MANIFEST_OUTSIDE_ALLOWED_INPUT_SCOPE' }
        $mf = Read-PruneFile $canonicalManifest $Project 131072
        $r.manifest = @{ path = $mf.path; sha256 = $mf.sha256; bytes = $mf.bytes }
        $m = Read-PruneJson $mf.data
        Assert-PruneKeys $m @('schema', 'before', 'scopes', 'entries')
        if ($m.schema -isnot [string] -or $m.schema -cnotin @('prune-admission-v1', 'prune-generated-admission-v1')) { throw 'UNSUPPORTED_SCHEMA' }
        $generatedRun = $m.schema -ceq 'prune-generated-admission-v1'
        $producers = [Collections.Generic.List[object]]::new()
        $cutoff = [datetime]::MinValue
        if ($m.before -isnot [string] -or -not [datetime]::TryParseExact($m.before, 'yyyy-MM-dd',
            [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::None, [ref]$cutoff) -or
            $cutoff -gt [datetime]::Today) { throw 'BEFORE_INVALID_OR_FUTURE' }
        if ($m.scopes -isnot [array] -or $m.scopes.Count -lt 1 -or $m.scopes.Count -gt 3 -or
            $m.entries -isnot [array] -or $m.entries.Count -lt 1 -or $m.entries.Count -gt 16) { throw 'NARROW_LIMIT' }
        $scopes = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($scope in $m.scopes) {
            if ($scope -isnot [string] -or $scope -cnotmatch '^local/[^/]+$') { throw 'SCOPE_FORMAT' }
            $null = Get-PruneLiteralPath $scope $Project
            if (-not $scopes.Add($scope)) { throw 'DUPLICATE_SCOPE' }
            $exclusion = Get-PruneExclusion ($scope + '/') $policy
            if ($exclusion) { throw $exclusion }
            $date = Get-PruneBatchDate $scope.Substring(6)
            if ($null -eq $date -or ($generatedRun -and $date -gt $cutoff) -or
                (-not $generatedRun -and $date -ge $cutoff)) { throw 'SCOPE_DATE_REVIEW_REQUIRED' }
        }
        $targets = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $ids = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        $matchedBytes = 0L
        foreach ($entry in $m.entries) {
            $row = [ordered]@{ index = $rows.Count; status = 'REVIEW_REQUIRED'; approvedToDelete = $false }
            try {
                Assert-PruneKeys $entry @('id', 'target', 'retained', 'provenance')
                if ($entry.id -isnot [string] -or $entry.id -cnotmatch '^[A-Za-z0-9_-]{1,40}$' -or -not $ids.Add($entry.id)) { throw 'ENTRY_ID' }
                $row.id = $entry.id
                Assert-PruneKeys $entry.target @('path', 'bytes', 'sha256')
                if ($entry.target.path -isnot [string]) { throw 'TARGET_PATH_FORMAT' }
                $targetPath = Get-PruneLiteralPath $entry.target.path $Project
                $scope = $entry.target.path.Substring(0, $entry.target.path.LastIndexOf('/'))
                if (-not $scopes.Contains($scope)) { throw 'TARGET_OUTSIDE_LITERAL_SCOPE' }
                $exclusion = Get-PruneExclusion $entry.target.path $policy
                if ($exclusion) { throw $exclusion }
                if (-not $targets.Add($targetPath)) { throw 'DUPLICATE_TARGET_ALIAS' }
                $row.target = @{ path = $targetPath; bytes = $entry.target.bytes; sha256 = $entry.target.sha256 }
                $p = $entry.provenance
                if ($p -isnot [Collections.IDictionary] -or $p.kind -isnot [string]) { throw 'PROVENANCE_REQUIRED' }
                if ($generatedRun) {
                    if ($p.kind -cne 'recorded-generated-output-v1') { throw 'GENERATED_RUN_PROVENANCE_REQUIRED' }
                    $evidence = Read-PruneGeneratedEvidence $entry $scope $Project $GitRoot
                    foreach ($key in @('retained', 'generator', 'source', 'recorder')) {
                        $file = $evidence[$key]
                        $row[$key] = @{ path = $file.path; sha256 = $file.sha256; bytes = $file.bytes }
                    }
                    $producers.Add($evidence.producer)
                    $row.provenance = $p.kind
                    $row.status = 'EVIDENCE_MATCHED_READ_ONLY'
                    $matchedBytes += $evidence.target.bytes
                    $rows.Add($row)
                    continue
                }
                switch -CaseSensitive ($p.kind) {
                    'result-log-crlf-v1' { Assert-PruneKeys $p @('kind', 'field', 'generator', 'basis') }
                    'native-fixture-copy-v1' { Assert-PruneKeys $p @('kind', 'generator', 'source', 'basis') }
                    default { throw 'UNSUPPORTED_PROVENANCE' }
                }
                # 只支持上轮人工核实的生成器版本，不把任意自述脚本当生成证明。
                if ($p.generator.path -cne 'tests/test_floor_readiness_native.ps1' -or
                    $p.generator.sha256 -ne '934961E06DC6FD96C86E4E154AA1ADD149032C392E41FB4DBD4480BD5EDCA583') { throw 'UNREVIEWED_GENERATOR' }
                $generator = Read-PruneIdentity $p.generator $GitRoot $true
                Assert-PruneKeys $entry.retained @('path', 'bytes', 'sha256')
                if ($entry.retained.path -cne "$scope/result.json") { throw 'RETAINED_RESULT_NOT_BOUND_TO_BATCH' }
                $retained = Read-PruneIdentity $entry.retained $Project
                $result = Read-PruneJson $retained.data
                if ($result -isnot [Collections.IDictionary] -or $result.runnerSha256 -isnot [string] -or
                    $result.runnerSha256 -ne $generator.sha256) { throw 'RESULT_GENERATOR_BINDING' }
                $target = Read-PruneIdentity $entry.target $Project
                if ($p.kind -ceq 'result-log-crlf-v1') {
                    if ($p.field -isnot [string] -or $p.basis -isnot [string]) { throw 'PROVENANCE_FORMAT' }
                    $name = switch -CaseSensitive ($p.field) { 'ilOutput' { 'il-test.log' }; 'compileOutput' { 'real-api-compile.log' }; default { throw 'UNSUPPORTED_RESULT_FIELD' } }
                    if ($entry.target.path -cne "$scope/$name" -or $p.basis -cne "native-runner.$($p.field)") { throw 'GENERATION_BASIS_MISMATCH' }
                    if ($result[$p.field] -isnot [array]) { throw 'RESULT_OUTPUT_NOT_STRING_ARRAY' }
                    foreach ($line in $result[$p.field]) { if ($line -isnot [string]) { throw 'RESULT_OUTPUT_NOT_STRING_ARRAY' } }
                    $bytes = [Text.UTF8Encoding]::new($false).GetBytes(($result[$p.field] -join "`r`n") + "`r`n")
                    if ($bytes.LongLength -ne $target.bytes -or [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ne $target.sha256) { throw 'LOG_CONTENT_NOT_EXACT' }
                } else {
                    if ($p.basis -isnot [string]) { throw 'PROVENANCE_FORMAT' }
                    if ($p.basis -cne 'native-runner.fixtureCopy' -or $entry.target.path -cne "$scope/FloorReadinessNativeIlRegression.cs" -or
                        $p.source.path -cne 'tests/FloorReadinessNativeIlRegression.cs') { throw 'GENERATION_BASIS_MISMATCH' }
                    $source = Read-PruneIdentity $p.source $GitRoot $true
                    if ($result.fixtureSha256 -isnot [string] -or $source.sha256 -ne $target.sha256 -or
                        $source.bytes -ne $target.bytes -or $result.fixtureSha256 -ne $source.sha256) { throw 'COPY_SOURCE_BINDING_MISMATCH' }
                    $row.source = @{ path = $source.path; sha256 = $source.sha256; bytes = $source.bytes; commit = $p.source.commit }
                }
                $row.retained = @{ path = $retained.path; sha256 = $retained.sha256; bytes = $retained.bytes }
                $row.generator = @{ path = $generator.path; sha256 = $generator.sha256; bytes = $generator.bytes; commit = $p.generator.commit }
                $row.provenance = $p.kind
                $row.status = 'EVIDENCE_MATCHED_READ_ONLY'
                $matchedBytes += $target.bytes
            } catch { $row.reason = $_.Exception.Message }
            $rows.Add($row)
        }
        $r.entries = $rows.ToArray()
        $r.matchedCount = @($r.entries | Where-Object status -CEQ 'EVIDENCE_MATCHED_READ_ONLY').Count
        $r.matchedLogicalBytes = $matchedBytes
        if ($r.matchedCount -eq $m.entries.Count) { $r.status = 'REVIEW_ONLY' }
        $r.before = $m.before
        $r.scopes = @($m.scopes)
        if ($generatedRun) { $r.producers = $producers.ToArray() }
    } catch { $r.reason = $_.Exception.Message; $r.entries = $rows.ToArray() }
    return $r
}
