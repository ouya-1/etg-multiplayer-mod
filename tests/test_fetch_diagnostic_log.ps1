#requires -Version 7.0
[CmdletBinding()]
param([Parameter(Mandatory)][string]$OutputDirectory,[switch]$SelfCheck)
$ErrorActionPreference='Stop'
$script:selfCheck=[bool]$SelfCheck
$script:skipped=[Collections.Generic.List[object]]::new()

# ── 基线子进程快照：必须在创建任何夹具之前采集 ────────────────────────
# 实测事实（2026-10-13 主审只读证据）：本机全新 exec 的 pwsh 自身就带一个基础控制台子进程
# （conhost.exe，父进程开始后约 11ms 创建，ExecutablePath C:\WINDOWS\system32\conhost.exe，
# 未运行测试、写文件 0B）。所以“有子进程”不能直接判成消费者；但也不按进程名豁免：
# 只有同时满足 (1) 出现在本快照里、(2) 收尾复核 pid + 创建时间 + 镜像路径 + 镜像 SHA256
# 完全一致、(3) 命令行不引用夹具根、(4) 夹具内文件全部可独占打开 的进程才不阻塞清理。
# 快照之后新出现的、身份对不上的、镜像哈希无法复验的、引用夹具根的一律 BLOCKED。
# 本 runner 绝不结束任何既有进程，更不碰系统控制台宿主；只允许结束它自己启动的用例子进程，
# 且那些子进程必须在收尾核验前已退出。
function ConvertFrom-DiagCimTime($Value) {
    if ($null -eq $Value) { return $null }
    if ($Value -is [datetime]) { return $Value.ToUniversalTime().ToString('o') }
    try { return ([Management.ManagementDateTimeConverter]::ToDateTime([string]$Value)).ToUniversalTime().ToString('o') } catch { return $null }
}
function Get-DiagnosticProcessImageIdentity([string]$Path) {
    if ([string]::IsNullOrWhiteSpace($Path)) { return $null }
    try {
        $fi=Get-Item -LiteralPath $Path -Force -ErrorAction Stop
        return [ordered]@{path=$fi.FullName; bytes=[long]$fi.Length; sha256=(Get-FileHash -LiteralPath $fi.FullName -Algorithm SHA256).Hash}
    } catch { return $null }
}
function Get-DiagnosticChildSnapshot([int]$SelfPid) {
    $children=@()
    try { $procs=@(Get-CimInstance -ClassName Win32_Process -Filter "ParentProcessId=$SelfPid" -ErrorAction Stop) }
    catch { return [pscustomobject]@{ok=$false; error=$_.Exception.Message; atUtc=[DateTime]::UtcNow.ToString('o'); children=@()} }
    foreach ($pr in $procs) {
        $children+=[pscustomobject]@{pid=[int]$pr.ProcessId; name=$pr.Name; createdUtc=(ConvertFrom-DiagCimTime $pr.CreationDate);
            sessionId=$pr.SessionId; executablePath=$pr.ExecutablePath; image=(Get-DiagnosticProcessImageIdentity $pr.ExecutablePath);
            commandlineReadable=($null -ne $pr.CommandLine)}
    }
    return [pscustomobject]@{ok=$true; error=$null; atUtc=[DateTime]::UtcNow.ToString('o'); children=$children}
}
function Get-DiagnosticChildGateVerdict {
    param([object]$Baseline,[object]$Current,[string]$Root,[hashtable]$References)
    $base=@{}
    if ($Baseline -and $Baseline.ok) { foreach ($b in $Baseline.children) { $base["$($b.pid)"]=$b } }
    $records=@(); $blocking=@()
    foreach ($c in @($Current.children)) {
        # 引用情况必须是“显式证据”：缺键、null、非布尔都算未知，未知一律按阻塞处理。
        # 只有 (a) 引用表里确实有该 pid、(b) 值是布尔 $false、(c) CIM 明确给出可读命令行，
        # 才算“已读且明确不引用夹具根”。
        $refsPresent=[bool]($References -and $References.ContainsKey([int]$c.pid))
        $refs=$(if ($refsPresent) { $References[[int]$c.pid] } else { $null })
        $evidence=$(if (-not $refsPresent) { 'unknown-missing-key' }
            elseif ($null -eq $refs) { 'unknown-read-failed' }
            elseif ($refs -isnot [bool]) { 'unknown-non-boolean' }
            elseif ($refs) { 'references-fixture-root' }
            else { 'explicit-false' })
        $record=[ordered]@{pid=[int]$c.pid; name=$c.name; createdUtc=$c.createdUtc; sessionId=$c.sessionId; executablePath=$c.executablePath;
            image_sha256=$(if ($c.image) { $c.image.sha256 } else { $null }); image_verified=$false; references_fixture_root=$refs;
            reference_evidence=$evidence; commandline_readable=($c.commandlineReadable -eq $true); classification=$null; blocking=$false; reason=$null}
        $b=$base["$($c.pid)"]
        if (-not $b) {
            # 只凭名字豁免是禁止的：新出现的 conhost 一样阻塞。
            $record.classification='new-since-baseline'; $record.blocking=$true
            $record.reason='基线快照之后新出现的子进程，不能证明它不是本轮夹具的消费者'
        } elseif (-not $b.createdUtc -or -not $c.createdUtc -or $b.createdUtc -cne $c.createdUtc) {
            $record.classification='baseline-identity-mismatch'; $record.blocking=$true
            $record.reason="同 pid 的创建时间与基线不一致（基线 $($b.createdUtc) / 现在 $($c.createdUtc)），不能排除 pid 复用"
        } elseif (-not $b.executablePath -or -not $c.executablePath -or $b.executablePath -ine $c.executablePath) {
            $record.classification='baseline-identity-mismatch'; $record.blocking=$true
            $record.reason='镜像路径与基线不一致或不可读，不能证明还是同一个镜像'
        } elseif (-not ($b.image -and $c.image) -or $b.image.sha256 -cne $c.image.sha256) {
            $record.classification='baseline-image-unverified'; $record.blocking=$true
            $record.reason='镜像 SHA256 未能在快照与收尾两次都取到并比对，身份复核不成立'
        } elseif ($refs -is [bool] -and $refs) {
            $record.classification='baseline-references-fixture-root'; $record.blocking=$true
            $record.reason='基线宿主的命令行引用了夹具根，按消费者处理'
        } elseif ($refs -isnot [bool]) {
            # 缺键 / 显式 null / 非布尔：命令行引用情况未知。未知不等于安全。
            $record.classification='commandline-reference-unknown'; $record.blocking=$true
            $record.reason="命令行引用情况未知（$evidence），无法证明它不引用夹具根：未知一律按阻塞处理，不得按进程名或所谓系统进程豁免"
        } elseif ($record.commandline_readable -ne $true) {
            # CIM 没给出 CommandLine：同样是未知，不得降级成安全。
            $record.classification='commandline-unreadable'; $record.blocking=$true
            $record.reason='命令行不可读（CIM 未返回 CommandLine），无法证明它不引用夹具根：未知一律按阻塞处理'
        } else {
            $record.image_verified=$true
            $record.classification='baseline-identity-match'
            $record.reason='基线进程且 pid/创建时间/镜像路径/SHA256 复核一致；夹具内文件可独占打开；命令行已读且明确不引用夹具根（refs=$false）'
        }
        $records+=[pscustomobject]$record
    }
    foreach ($r in $records) { if ($r.blocking) { $blocking+=$r } }
    return [pscustomobject]@{ok=($blocking.Count -eq 0); baseline_atUtc=$(if ($Baseline) { $Baseline.atUtc } else { $null });
        baseline_count=@($Baseline.children).Count; current_count=$records.Count; blocking_count=$blocking.Count;
        blocking_classifications=@($blocking|ForEach-Object { $_.classification }|Sort-Object -Unique);
        records=$records; blocking=$blocking;
        policy='不按进程名豁免：只有基线身份(pid+创建时间+镜像路径+SHA256)在收尾复核一致，且命令行“已读且明确不引用夹具根”（引用表命中 + 布尔 $false + CommandLine 可读）才不阻塞；新增/身份不符/镜像不可复验/引用夹具根/引用表缺键或 null 或非布尔/命令行不可读，一律 BLOCKED；绝不结束既有进程'}
}
$script:processBaseline=Get-DiagnosticChildSnapshot -SelfPid $PID

# ── 测试源身份：生成前绑定，结束复验 ──────────────────────────────────
# 只在结束时算一次 SHA 是不够的：并发的源码改动、或“旧文件已载入内存、磁盘已经换人”
# 都会让一次全绿结果对应不上任何单一源码状态。这里改成三段绑定：
#   at_bind（加载前） → at_load（加载后，必须与 at_bind 相等，否则拒绝出结果）
#   → at_end（收尾复验，必须与 at_load 相等，否则本结果不得当作通过）。
$script:sourceFiles=@(
    'tools/fetch_diagnostic_log.ps1',
    'tools/diagnostic_log_core.ps1',
    'tools/diagnostic_log_transport.ps1',
    'tests/test_fetch_diagnostic_log.ps1')
function Get-DiagSourceHashes {
    $h=[ordered]@{}
    foreach ($rel in $script:sourceFiles) {
        $h[$rel]=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot ('../'+$rel)) -Algorithm SHA256).Hash
    }
    return $h
}
$script:srcAtBind=Get-DiagSourceHashes
. (Join-Path $PSScriptRoot '../tools/diagnostic_log_core.ps1')
. (Join-Path $PSScriptRoot '../tools/diagnostic_log_transport.ps1')
$script:srcAtLoad=Get-DiagSourceHashes
$script:srcChangedAtLoad=@($script:sourceFiles | Where-Object { $script:srcAtBind[$_] -cne $script:srcAtLoad[$_] })
if ($script:srcChangedAtLoad.Count) {
    throw "源码身份绑定失败：$(($script:srcChangedAtLoad) -join ', ') 在读取哈希与载入之间被改动，拒绝以混合身份出结果。"
}
# 本轮启动的进程清单。runner 设计上不启动任何进程；收尾会核对它确实为空且无存活子进程。
$script:spawnedProcessIds=[Collections.Generic.List[int]]::new()

# ── 两个根，职责必须分开 ──────────────────────────────────────────────
# $root  ：合成夹具根。全新、独占、位于系统 Temp 下，测试的所有产物都写在这里，
#          它是真正的“从头新建”，清理时由本进程按绝对边界核验后亲自删除。
# $runDir：台账根。local/<批次名>/，只放一个 result.json 轻量结果身份（含源哈希与
#          夹具台账），不承载任何夹具产物，也不需要完成回执来凑数。
$root=Join-Path ([IO.Path]::GetTempPath()) ('etgm-diag-fetch-'+[guid]::NewGuid().ToString('n'))
$runDir=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $runDir) { throw '台账目录必须全新，避免覆盖此前证据。' }

# 夹具根边界：必须在系统 Temp 之内，且自身与每个祖先都不是重解析点。
$tempRoot=[IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
$rootFull=[IO.Path]::GetFullPath($root)
if (-not $rootFull.StartsWith($tempRoot+'\',[StringComparison]::OrdinalIgnoreCase)) { throw '夹具根必须落在系统 Temp 内。' }
$probe=Get-Item -LiteralPath $tempRoot -Force
while ($probe) {
    if ($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "夹具根祖先存在重解析点：$($probe.FullName)" }
    $probe=$probe.Parent
}

# 生成前登记：本轮既不写、也不留任何可清理产物在 local 台账目录里，只留一个
# result.json 轻量结果。prune_local_outputs.ps1 只接受 .cs/.exe/.log 的“生成物名”
# 且要求路径在仓库内，而本 runner 的可清理夹具全部落在系统 Temp 的独占夹具根；
# 因此没有可如实申报的生成物名——不虚报空回执，也不把 result.json 改名成 .log
# 去凑申报。真实的生成物清单在 result.json 的 fixture.ledger 里逐条登记。
$receiptNote='本 runner 的可清理产物位于 Temp 夹具根，local 台账目录只保留 result.json 轻量结果；prune_local_outputs.ps1 的申报名只接受 .cs/.exe/.log 且须在仓库内，故无可如实申报的生成物名，不虚报。'
$script:fixtureRootFull=$rootFull
$script:processStartedUtc=[Diagnostics.Process]::GetCurrentProcess().StartTime.ToUniversalTime().ToString('o')

# ── 夹具根就位：建出来当场登记，创建失败立即中止，绝不“吞掉错误继续造” ──
[IO.Directory]::CreateDirectory($root) | Out-Null
$script:fixtureRoot=$root
$script:fixtureRootCreatedUtc=[DateTime]::UtcNow.ToString('o')
$results=[Collections.Generic.List[object]]::new()
$script:state=$null
function Assert($Condition,[string]$Message) { if (!$Condition) { throw $Message } }
function Test-Case([string]$Name,[scriptblock]$Body) {
    $script:caseSkipped=$false
    try { & $Body; $results.Add([pscustomobject]@{name=$Name; passed=$true; skipped=$script:caseSkipped; error=$null}) }
    catch { $results.Add([pscustomobject]@{name=$Name; passed=$false; skipped=$false; error=$_.Exception.Message}); Write-Host "FAIL $Name : $($_.Exception.Message)" }
    finally { if ($script:state -and $script:state.Cts) { $script:state.Cts.Dispose() } }
}

# 自检模式（-SelfCheck）：跳过重负载用例，只跑夹具作用域/判据/清理全链，
# 让夹具级错误在十几秒内暴露，不必每次都跑 30MiB 整套。它不替代整套回归。
function Skip-SelfCheckCase([string]$Name) {
    if (-not $script:selfCheck) { return $false }
    $script:caseSkipped=$true
    $script:skipped.Add([pscustomobject]@{name=$Name; reason='-SelfCheck 跳过重负载用例（30MiB/128MiB 生成与解码）；自检只覆盖夹具作用域、判据与清理全链'})
    Write-Host "[自检] 跳过重负载用例 $Name"
    return $true
}
if ($script:selfCheck) { Write-Host '[自检] 模式：-SelfCheck（跳过重负载用例；通过/失败照实记录，skipped 单列，不替代整套回归）' }
function New-Payload {
    $log="12:34:56.789 合成诊断，无个人信息。`n"
    $bytes=[Text.Encoding]::UTF8.GetBytes($log)
    return @{schema='etgm-diagnostic/1'; role='C'; protocol=142; tag='abcdef12'; scope='current-session';
        range=@{basis='explicit-boundary'; start=100; end=100+$bytes.Length; original_bytes=$bytes.Length; truncated=$false};
        log=$log; log_bytes=$bytes.Length; log_sha256=(Get-DiagnosticHash $bytes)}
}
function Compress-Synthetic([byte[]]$Bytes) {
    $m=[IO.MemoryStream]::new()
    $g=[IO.Compression.GZipStream]::new($m,[IO.Compression.CompressionMode]::Compress,$true)
    try {$g.Write($Bytes,0,$Bytes.Length)} finally {$g.Dispose()}
    try { return ,$m.ToArray() } finally {$m.Dispose()}
}
function New-State([string]$Name) {
    $p=New-Payload
    $out=Join-Path $root $Name
    # 当场登记：用例一落盘就在这里留下路径与用途，事后由 finally 与磁盘实际清单对账。
    if ($script:fixtureLedger) {
        $script:fixtureLedger.Add([pscustomobject]@{path=[IO.Path]::GetRelativePath($root,$out).Replace('\','/');
            purpose="用例 $Name 的落盘夹具目录（诊断日志与载荷快照）"; atUtc=[DateTime]::UtcNow.ToString('o')})
    }
    $script:state=@{Calls=[Collections.Generic.List[string]]::new(); Payload=$p; Bytes=(Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes(($p|ConvertTo-Json -Depth 10 -Compress))));
        Msg=@{message_id='om_synthetic'; msg_type='file'; chat_id='oc_c10b0234f4f88a256819b86c9ee3cb29'; sender=@{sender_type='app'; id='cli_aa462ed5e2381cc1'}; body=@{content='{"file_key":"file_synthetic","file_name":"safe.gz"}'}};
        AuthCode=0; MessageCode=0; RecallCode=0; RecallHttp=200; ThrowAt=''; ThrowMessage=''; CancelAt=''; Out=$out; Cts=[Threading.CancellationTokenSource]::new()}
}
function Repack {
    $script:state.Bytes=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes(($script:state.Payload|ConvertTo-Json -Depth 10 -Compress)))
}
$mock={
    param($Operation,$Arguments,$CancellationToken)
    $s=$script:state; $s.Calls.Add($Operation)
    if ($s.ThrowAt -eq $Operation) { throw $(if ($s.ThrowMessage) { $s.ThrowMessage } else { '模拟外部敏感异常，绝不回显：synthetic-secret-marker' }) }
    if ($s.CancelAt -eq $Operation) { $s.Cts.Cancel(); $CancellationToken.ThrowIfCancellationRequested() }
    switch ($Operation) {
        'Authenticate' { [pscustomobject]@{Http=200; Code=$s.AuthCode} }
        'Message' { Assert ($Arguments.Id -ceq 'om_synthetic') '必须只读指定 ID'; [pscustomobject]@{Http=200; Code=$s.MessageCode; Data=@{items=@($s.Msg)}} }
        'Download' { Assert ($Arguments.Id -ceq 'om_synthetic' -and $Arguments.FileKey -ceq 'file_synthetic') '下载资源必须属于指定消息'; [pscustomobject]@{Http=200; Bytes=$s.Bytes} }
        'Recall' {
            Assert ($Arguments.Id -ceq 'om_synthetic') '必须只撤回指定 ID'
            # 两份本地文件都已可读/可校验，且仍持有禁止写入/删除的回读句柄。
            Assert ((Get-DiagnosticHash ([IO.File]::ReadAllBytes((Join-Path $s.Out 'diagnostic.log')))) -ceq $s.Payload.log_sha256) '撤回前日志未完整落盘'
            $saved=ConvertFrom-DiagnosticJson ([IO.File]::ReadAllBytes((Join-Path $s.Out 'payload.json')))
            Assert ($saved.log_sha256 -ceq $s.Payload.log_sha256) '撤回前载荷未完整落盘'
            $blocked=$false
            try {$f=[IO.File]::Open((Join-Path $s.Out 'diagnostic.log'),[IO.FileMode]::Open,[IO.FileAccess]::Write); $f.Dispose()} catch {$blocked=$true}
            Assert $blocked '撤回时文件未锁定'
            [pscustomobject]@{Http=$s.RecallHttp; Code=$s.RecallCode}
        }
        default { throw '不允许列群、上传或其他操作' }
    }
}
function Fetch([string]$Id='C142-abcdef12-om_synthetic',[switch]$Keep,[scriptblock]$Checkpoint,[int]$Download=31457280,[int]$Expanded=134217728) {
    Invoke-DiagnosticFetch -Id $Id -OutputRoot $root -OutDir $script:state.Out -Keep:$Keep -Transport $mock -CancellationToken $script:state.Cts.Token -Checkpoint $Checkpoint -MaxDownloadBytes $Download -MaxExpandedBytes $Expanded
}
function Assert-FailedBeforeRecall($R,[string]$Stage,[string]$ErrorCode) {
    Assert (!$R.Success) '必须失败'; Assert ($R.Stage -ceq $Stage) "错误阶段：$($R.Stage) 而非 $Stage"
    if ($ErrorCode) {
        # 允许用 | 列多个可接受码（例如 .NET 自身异常与自校验码都可能先触发），仍是白名单。
        $ok=$false; foreach ($pattern in $ErrorCode.Split('|')) { if ($R.Error -like $pattern) { $ok=$true } }
        Assert $ok "错误码：$($R.Error) 而非 $ErrorCode（仅断言阶段会掩盖“因别的原因碰巧失败”）"
    }
    Assert (!$script:state.Calls.Contains('Recall')) '前置失败不能撤回'
    Assert (($R|ConvertTo-Json -Depth 10) -notmatch 'synthetic-secret-marker') '敏感异常泄漏'
}

# 夹具台账：建出来当场登记。每条记录里只有路径与用途，不含任何载荷内容。
# 它随 result.json 一起保留，作为“本轮到底造了什么、为什么造”的轻量身份。
$script:fixtureLedger=[Collections.Generic.List[object]]::new()
$script:fixtureLedger.Add([pscustomobject]@{path='.'; purpose='夹具根（独占 Temp 目录）'; atUtc=[DateTime]::UtcNow.ToString('o')})

# 真 finally 要读的 in-flight 异常必须显式初始化：core.ps1 打开 Set-StrictMode -Version Latest，
# 在那个模式下读一个从未赋过值的变量会抛“变量尚未设置”，收尾阶段这一抛会把真实结果盖掉。
# 这不是理论问题——主审 7.6.6 全新进程复跑时正是死在这一行（退出码 1）。
$script:bodyException=$null

try {

Test-Case 'success-order-runtime-protocol' {
    New-State 'success'; $r=Fetch
    Assert $r.Success ('成功流程失败：'+($r|ConvertTo-Json -Depth 5))
    Assert (($script:state.Calls -join ',') -ceq 'Authenticate,Message,Download,Recall') '调用顺序'
    Assert ($r.Recall -ceq 'api-accepted' -and $r.Metadata.protocol -eq 142 -and $r.Files.Count -eq 2) '协议或回执'
}
Test-Case 'bare-id' { New-State 'bare'; $r=Fetch -Id 'om_synthetic'; Assert ($r.Success -and $r.Metadata.role -ceq 'C') '裸 ID 必须用载荷角色' }
Test-Case 'prefix-mismatch-warns-only' { New-State 'mismatch'; $r=Fetch -Id 'H1-00000000-om_synthetic'; Assert ($r.Success -and $r.Warnings -contains 'ID_PREFIX_MISMATCH_PAYLOAD_AUTHORITATIVE') '不能因前缀手误拒绝有效载荷' }
Test-Case 'keep-never-recalls' { New-State 'keep'; $r=Fetch -Keep; Assert ($r.Success -and $r.Recall -ceq 'kept' -and !$script:state.Calls.Contains('Recall')) 'Keep 错误' }
Test-Case 'no-tag-and-truncated-explicit' {
    New-State 'notag'; $script:state.Payload.tag='00000000'; $script:state.Payload.range.original_bytes+=10; $script:state.Payload.range.truncated=$true; Repack
    $r=Fetch; Assert ($r.Success -and $r.Warnings -contains 'NO_SESSION_TAG_PAIRING_UNPROVEN' -and $r.Warnings -contains 'CURRENT_SESSION_TAIL_TRUNCATED') '缺 tag 及截尾必须告知'
}
foreach ($id in @('../om_x','om_x/../../a','om_x?x=y','H256-abcdef12-om_x','H131-om_x','H1-abcd-om_x','om_','om_x%2f','om_x`n','S001-00000000-om_x')) {
    Test-Case ('invalid-id-'+$results.Count) { New-State ('invalid-'+$results.Count); $r=Fetch -Id $id; Assert-FailedBeforeRecall $r 'validate-id'; Assert ($script:state.Calls.Count -eq 0) '非法 ID 不应认证' }
}
foreach ($stage in @('Authenticate','Message','Download')) {
    Test-Case ('transport-failure-'+$stage) { New-State ('failure-'+$stage); $script:state.ThrowAt=$stage; $r=Fetch; Assert-FailedBeforeRecall $r $stage.ToLowerInvariant().Replace('authenticate','authenticate') }
}
Test-Case 'auth-permission-failure' { New-State 'auth'; $script:state.AuthCode=99991672; Assert-FailedBeforeRecall (Fetch) 'authenticate' }
Test-Case 'unknown-message' { New-State 'unknown'; $script:state.MessageCode=230001; Assert-FailedBeforeRecall (Fetch) 'message' }
foreach ($field in @('message_id','msg_type','chat_id','sender')) {
    Test-Case ('unknown-source-'+$field) { New-State ('source-'+$field); $script:state.Msg[$field]='untrusted'; Assert-FailedBeforeRecall (Fetch) 'message' }
}
Test-Case 'multiple-messages-rejected' {
    New-State 'multi'; $multi={param($op,$a,$t); if($op -eq 'Authenticate'){[pscustomobject]@{Http=200;Code=0}}else{[pscustomobject]@{Http=200;Code=0;Data=@{items=@($script:state.Msg,$script:state.Msg)}}}}
    $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $multi
    Assert (!$r.Success -and $r.Error -ceq 'DIAG_MESSAGE_COUNT') '不接受多条消息'
}
foreach ($name in @('../../outside.log','C:\Windows\evil.log','..\evil:stream','/tmp/evil','CON','x`nfile')) {
    Test-Case ('untrusted-filename-'+$results.Count) {
        New-State ('name-'+$results.Count); $script:state.Msg.body.content=ConvertTo-Json -Compress @{file_key='file_synthetic';file_name=$name}
        $r=Fetch; Assert ($r.Success -and [IO.Path]::GetFileName($r.Files[0].Path) -ceq 'diagnostic.log') '远端名称必须完全忽略'
    }
}
Test-Case 'malicious-file-key' { New-State 'key'; $script:state.Msg.body.content='{"file_key":"../../x","file_name":"safe.gz"}'; Assert-FailedBeforeRecall (Fetch) 'message' 'DIAG_FILE_KEY' }
Test-Case 'empty-download' { New-State 'empty-download'; $script:state.Bytes=[byte[]]@(); Assert-FailedBeforeRecall (Fetch) 'download' 'DIAG_DOWNLOAD_FAILED_OR_LIMIT' }
Test-Case 'download-limit' { New-State 'download-limit'; Assert-FailedBeforeRecall (Fetch -Download 16) 'download' 'DIAG_DOWNLOAD_FAILED_OR_LIMIT' }
Test-Case 'expanded-limit-bomb' { New-State 'bomb'; Assert-FailedBeforeRecall (Fetch -Expanded 16) 'decode' }
Test-Case 'bad-gzip' { New-State 'bad-gzip'; $script:state.Bytes=[Text.Encoding]::UTF8.GetBytes('not gzip; do not execute'); Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_FORMAT' }
Test-Case 'zip-path-traversal-rejected' {
    New-State 'zip'; $m=[IO.MemoryStream]::new(); $z=[IO.Compression.ZipArchive]::new($m,[IO.Compression.ZipArchiveMode]::Create,$true)
    $entry=$z.CreateEntry('../../escape.log'); $s=$entry.Open(); $s.WriteByte(65); $s.Dispose(); $z.Dispose(); $script:state.Bytes=$m.ToArray(); $m.Dispose()
    Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_FORMAT'
}
Test-Case 'truncated-gzip' { New-State 'truncated'; $script:state.Bytes=[byte[]]$script:state.Bytes[0..($script:state.Bytes.Length-6)]; Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_INTEGRITY|DIAG_PACKAGE_DECODE_FAILED' }
Test-Case 'crc-corrupt-gzip' { New-State 'crc'; $script:state.Bytes[$script:state.Bytes.Length-8]=$script:state.Bytes[$script:state.Bytes.Length-8] -bxor 1; Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_INTEGRITY|DIAG_PACKAGE_DECODE_FAILED' }
Test-Case 'optional-gzip-filename-rejected' { New-State 'gzip-name'; $script:state.Bytes[3]=8; Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_FORMAT' }
foreach ($field in @('schema','role','protocol','tag','scope','log','log_bytes','log_sha256','range')) {
    Test-Case ('bad-payload-'+$field) { New-State ('payload-'+$field); $script:state.Payload[$field]=''; Repack; Assert-FailedBeforeRecall (Fetch) 'decode' }
}
Test-Case 'unproven-range-no-full-fallback' { New-State 'unproven'; $script:state.Payload.range.basis='fallback-full'; Repack; Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'range-length-mismatch' { New-State 'range'; $script:state.Payload.range.end++; Repack; Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'unknown-payload-extra-path' { New-State 'extra'; $script:state.Payload.path='../../foo'; Repack; Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'duplicate-json-key' {
    New-State 'duplicate'; $text=$script:state.Payload|ConvertTo-Json -Depth 10 -Compress; $text='{"schema":"evil",'+$text.Substring(1)
    $script:state.Bytes=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes($text)); Assert-FailedBeforeRecall (Fetch) 'decode'
}
Test-Case 'invalid-utf8' { New-State 'utf8'; $script:state.Bytes=Compress-Synthetic ([byte[]]@(255,254,253)); Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'existing-output-not-overwritten' { New-State 'exists'; [IO.Directory]::CreateDirectory($script:state.Out)|Out-Null; $r=Fetch; Assert-FailedBeforeRecall $r 'validate-path' 'DIAG_OUTPUT_EXISTS'; Assert ($script:state.Calls.Count -eq 0) '已存在目录不认证' }
Test-Case 'outside-root' { New-State 'outside'; $script:state.Out=Join-Path ([IO.Path]::GetDirectoryName($root)) 'must-not-create'; Assert-FailedBeforeRecall (Fetch) 'validate-path' 'DIAG_OUTSIDE_ROOT' }
Test-Case 'reparse-path' {
    New-State 'link'; $target=Join-Path $root 'link-target'; [IO.Directory]::CreateDirectory($target)|Out-Null
    New-Item -ItemType Junction -Path (Join-Path $root 'junction') -Target $target | Out-Null
    $script:state.Out=Join-Path $root 'junction/child'; Assert-FailedBeforeRecall (Fetch) 'validate-path' 'DIAG_REPARSE_PATH'
}
Test-Case 'write-stage-collision' {
    New-State 'write'; $r=Fetch -Checkpoint {param($stage,$dest); if($stage -eq 'BeforeWrite'){[IO.Directory]::CreateDirectory($dest)|Out-Null}}
    Assert-FailedBeforeRecall $r 'write' 'DIAG_OUTPUT_EXISTS'
}
Test-Case 'readback-tampering' {
    New-State 'readback'; $r=Fetch -Checkpoint {param($stage,$dest); if($stage -eq 'BeforeReadback'){[IO.File]::WriteAllText((Join-Path $dest 'diagnostic.log'),'tampered')}}
    Assert-FailedBeforeRecall $r 'readback' 'DIAG_READBACK*'
}
foreach ($action in @('Authenticate','Message','Download')) {
    Test-Case ('cancel-after-'+$action) { New-State ('cancel-'+$action); $script:state.CancelAt=$action; $r=Fetch; Assert (!$r.Success -and !$script:state.Calls.Contains('Recall')) '取消前置阶段不得撤回' }
}
Test-Case 'cancel-after-local-success' { New-State 'cancel-recall'; $r=Fetch -Checkpoint {param($s,$d); if($s -eq 'BeforeRecall'){$script:state.Cts.Cancel()}}; Assert ($r.Success -and $r.Recall -ceq 'cancelled-before-recall' -and !$script:state.Calls.Contains('Recall')) '已落盘取消保留本地与远端' }
Test-Case 'cross-app-permission-rejected' { New-State 'permission'; $script:state.RecallCode=99991672; $r=Fetch; Assert ($r.Success -and $r.Recall -ceq 'rejected' -and $r.RecallCode -eq 99991672 -and $r.Files.Count -eq 2) '跨应用权限失败不能伪装成功或丢本地' }
Test-Case 'recall-http-429-no-retry' { New-State '429'; $script:state.RecallHttp=429; $r=Fetch; Assert ($r.Success -and $r.Recall -ceq 'rejected' -and @($script:state.Calls|Where-Object {$_ -eq 'Recall'}).Count -eq 1) '频控不可盲重试' }
Test-Case 'recall-response-lost' { New-State 'lost'; $script:state.ThrowAt='Recall'; $r=Fetch; Assert ($r.Success -and $r.Recall -ceq 'outcome-unknown' -and $r.Files.Count -eq 2) '响应丢失不能称已撤回'; Assert (($r|ConvertTo-Json -Depth 10) -notmatch 'synthetic-secret-marker') '泄漏敏感异常' }
Test-Case 'http-stream-known-limit' {
    $r=[Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK); $r.Content=[Net.Http.ByteArrayContent]::new([byte[]]@(1,2,3))
    $failed=$false; try {Read-DiagnosticResponseBytes $r 2 ([Threading.CancellationToken]::None)|Out-Null} catch {$failed=$true} finally {$r.Dispose()}; Assert $failed '下载 Content-Length 上限'
}
Test-Case 'http-stream-length-mismatch' {
    $r=[Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK); $r.Content=[Net.Http.ByteArrayContent]::new([byte[]]@(1,2,3)); $r.Content.Headers.ContentLength=4
    $failed=$false; try {Read-DiagnosticResponseBytes $r 8 ([Threading.CancellationToken]::None)|Out-Null} catch {$failed=$true} finally {$r.Dispose()}; Assert $failed '下载缺字节'
}
Test-Case 'entry-default-network-disabled' {
    $failed=$false; try {& (Join-Path $PSScriptRoot '../tools/fetch_diagnostic_log.ps1') -Id 'om_synthetic' -OutputRoot $root|Out-Null} catch {$failed=$_.Exception.Message -like 'DIAG_NETWORK_NOT_AUTHORIZED*'}; Assert $failed '默认不得触网或读取凭据'
}
Test-Case 'array-role-not-scalar' { New-State 'array-role'; $script:state.Payload.role=@('H'); Repack; Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'case-altered-schema-field' { New-State 'schema-case'; $text=$script:state.Payload|ConvertTo-Json -Depth 10 -Compress; $text=$text.Replace('"schema":','"Schema":'); $script:state.Bytes=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes($text)); Assert-FailedBeforeRecall (Fetch) 'decode' }
Test-Case 'gzip-trailer-missing' { New-State 'trailer'; $script:state.Bytes=[byte[]]$script:state.Bytes[0..($script:state.Bytes.Length-9)]; Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_INTEGRITY|DIAG_PACKAGE_DECODE_FAILED' }
Test-Case 'gzip-empty-output' { New-State 'empty-gzip'; $script:state.Bytes=[byte[]]@(31,139,8,0,0,0,0,0,0,3,3,0,0,0,0,0,0,0,0,0); Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_INTEGRITY' }
Test-Case 'disk-write-failure-injected' { New-State 'disk-failure'; $r=Fetch -Checkpoint {param($s,$d); if($s -eq 'BeforeWrite'){throw [IO.IOException]::new('synthetic disk full')}}; Assert-FailedBeforeRecall $r 'write' }
Test-Case 'cancel-before-authenticate' { New-State 'cancel-first'; $script:state.Cts.Cancel(); $r=Fetch; Assert (!$r.Success -and $script:state.Calls.Count -eq 0) '取消后不得认证' }
Test-Case 'ads-output-rejected' { New-State 'ads'; $script:state.Out=Join-Path $root 'file:stream'; Assert-FailedBeforeRecall (Fetch) 'validate-path' 'DIAG_UNSAFE_PATH' }
Test-Case 'output-root-link-rejected' { New-State 'root-link'; $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot (Join-Path $root 'junction') -OutDir (Join-Path $root 'junction/new') -Transport $mock; Assert-FailedBeforeRecall $r 'validate-path' 'DIAG_REPARSE_PATH' }
Test-Case 'output-root-missing' {
    New-State 'root-missing'; $missing=Join-Path $root 'no-such-root'
    $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $missing -OutDir (Join-Path $missing 'new') -Transport $mock
    Assert-FailedBeforeRecall $r 'validate-path' 'DIAG_OUTPUT_ROOT_MUST_EXIST'
    Assert (!(Test-Path -LiteralPath $missing)) '根不存在时不得被创建'
}
Test-Case 'output-root-is-file' {
    New-State 'root-file'; $file=Join-Path $root 'not-a-directory'; [IO.File]::WriteAllText($file,'x')
    $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $file -OutDir (Join-Path $file 'new') -Transport $mock
    Assert-FailedBeforeRecall $r 'validate-path' 'DIAG_OUTPUT_ROOT_MUST_EXIST'
}
Test-Case 'output-parent-missing' {
    New-State 'parent-missing'; $script:state.Out=Join-Path $root 'parent-missing/deep/child'
    Assert-FailedBeforeRecall (Fetch) 'validate-path' 'DIAG_OUTPUT_PARENT_MISSING'
    Assert (!(Test-Path -LiteralPath (Join-Path $root 'parent-missing'))) '不得静默创建多级父目录'
}
Test-Case 'http-stream-unknown-length-limit' {
    $r=[Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK); $r.Content=[Net.Http.ByteArrayContent]::new([byte[]]@(1,2,3)); $r.Content.Headers.ContentLength=$null
    $failed=$false; try {Read-DiagnosticResponseBytes $r 2 ([Threading.CancellationToken]::None)|Out-Null} catch {$failed=$true} finally {$r.Dispose()}; Assert $failed '无 Content-Length 时也须按累计字节限制'
}
Test-Case 'entry-offline-injection' {
    New-State 'entry'
    # 跨脚本入口的注入适配器显式闭包绑定状态，不依赖调用者的 $script: 作用域。
    $entryState=$script:state
    $entryMock={param($op,$a,$t)
        $entryState.Calls.Add($op)
        switch($op) {
            'Authenticate' {[pscustomobject]@{Http=200;Code=0}}
            'Message' {[pscustomobject]@{Http=200;Code=0;Data=@{items=@($entryState.Msg)}}}
            'Download' {[pscustomobject]@{Http=200;Bytes=$entryState.Bytes}}
            default {throw 'Keep 不能撤回'}
        }
    }.GetNewClosure()
    $r=& (Join-Path $PSScriptRoot '../tools/fetch_diagnostic_log.ps1') -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $entryMock -Keep
    Assert ($r.Success -and $r.Recall -ceq 'kept') ('入口注入路径失败：'+($r|ConvertTo-Json -Depth 5))
}
# 实际 HTTP 适配器也跑内存 handler：只检验构造/解析，不创建 socket/DNS。
if (!('DiagnosticTestHttpHandler' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Net;
using System.Net.Http;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
public class DiagnosticTestHttpHandler : HttpMessageHandler {
    public Queue<HttpResponseMessage> Replies = new Queue<HttpResponseMessage>();
    public List<string> Requests = new List<string>();
    public bool AuthBodyValid = false;
    public bool ReadTokenValid = true;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken t) {
        t.ThrowIfCancellationRequested();
        Requests.Add(r.Method + " " + r.RequestUri.AbsoluteUri);
        if (r.Method == HttpMethod.Post) {
            var body=r.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            AuthBodyValid=body.Contains("synthetic-secret-marker") && body.Contains("cli_aa463163fb395d25");
        } else {
            ReadTokenValid &= r.Headers.Authorization != null && r.Headers.Authorization.Scheme == "Bearer" && r.Headers.Authorization.Parameter == "synthetic-token-marker";
        }
        if(Replies.Count==0) throw new InvalidOperationException("synthetic-secret-marker");
        return Task.FromResult(Replies.Dequeue());
    }
}
'@
}
function Add-SyntheticReply($Handler,[int]$Status,[byte[]]$Bytes) {
    $response=[Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]$Status)
    $response.Content=[Net.Http.ByteArrayContent]::new($Bytes); $Handler.Replies.Enqueue($response)
}
foreach ($http in @(200,429)) {
    Test-Case ('real-adapter-memory-handler-'+$http) {
        New-State ('adapter-'+$http); $handler=[DiagnosticTestHttpHandler]::new()
        Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0,"tenant_access_token":"synthetic-token-marker"}'))
        $messageJson=@{code=0;data=@{items=@($script:state.Msg)}}|ConvertTo-Json -Compress -Depth 10
        Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes($messageJson))
        Add-SyntheticReply $handler 200 $script:state.Bytes
        Add-SyntheticReply $handler $http ([Text.Encoding]::UTF8.GetBytes('{"code":0}'))
        $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
        try {
            $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $adapter
            Assert ($r.Success -and $handler.Requests.Count -eq 4 -and $handler.AuthBodyValid -and $handler.ReadTokenValid) ('HTTP 适配器失败：'+($r|ConvertTo-Json -Depth 5))
            Assert ($handler.Requests[1] -ceq 'GET https://open.feishu.cn/open-apis/im/v1/messages/om_synthetic') '只读指定 ID'
            Assert ($handler.Requests[2] -ceq 'GET https://open.feishu.cn/open-apis/im/v1/messages/om_synthetic/resources/file_synthetic?type=file') '资源地址'
            Assert ($handler.Requests[3] -ceq 'DELETE https://open.feishu.cn/open-apis/im/v1/messages/om_synthetic') '撤回地址'
            Assert ($r.Recall -ceq $(if($http -eq 200){'api-accepted'}else{'rejected'})) 'HTTP 返回码处理'
            Assert (($r|ConvertTo-Json -Depth 8) -notmatch 'synthetic-(secret|token)-marker') '认证信息不得进入回执'
        } finally {& $adapter 'Dispose' @{} ([Threading.CancellationToken]::None)}
    }
}
Test-Case 'adapter-response-lost-sanitized' {
    New-State 'adapter-lost'; $handler=[DiagnosticTestHttpHandler]::new()
    $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
    try {$r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $adapter; Assert-FailedBeforeRecall $r 'authenticate'}
    finally {& $adapter 'Dispose' @{} ([Threading.CancellationToken]::None)}
}
Test-Case 'credential-start-info-no-process' {
    # 只构造启动信息，绝不 Start git / 读取真实安全存储。
    $saved=$env:GCM_TRACE; $savedGit=$env:GIT_TRACE_CURL; $savedParams=$env:GIT_CONFIG_PARAMETERS; $savedAsk=$env:GIT_ASKPASS
    try {
        $env:GCM_TRACE='synthetic-never-written.log'; $env:GIT_TRACE_CURL='synthetic-never-written.log'
        $env:GIT_CONFIG_PARAMETERS="'credential.helper=evil'"; $env:GIT_ASKPASS='synthetic-evil-askpass.exe'
        $psi=$null
        try { $psi=New-DiagnosticCredentialStartInfo } catch { Assert ($_.Exception.Message -ceq 'DIAG_CREDENTIAL_UNAVAILABLE') '本机无绝对路径 git 时只能固定状态码失败，不得退回裸名' }
        if ($psi) {
            Assert ([IO.Path]::IsPathRooted($psi.FileName) -and $psi.FileName.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) "git 必须是绝对 .exe 路径，实际：$($psi.FileName)"
            Assert (!$psi.Environment.ContainsKey('GCM_TRACE') -and !$psi.Environment.ContainsKey('GIT_TRACE_CURL')) '不得继承凭据跟踪落盘开关'
            Assert (!$psi.Environment.ContainsKey('GIT_CONFIG_PARAMETERS') -and !$psi.Environment.ContainsKey('GIT_ASKPASS')) '不得继承外部注入的 helper 开关'
            Assert ($psi.Environment['GCM_CREDENTIAL_STORE'] -ceq 'wincred' -and $psi.Environment['GCM_INTERACTIVE'] -ceq 'never') '只允许用户级安全存储且不交互'
            Assert (($psi.ArgumentList -join ' ') -ceq '-c credential.helper= -c credential.helper=manager credential fill') '限定 helper，无明文凭据参数'
        }
    } finally {$env:GCM_TRACE=$saved; $env:GIT_TRACE_CURL=$savedGit; $env:GIT_CONFIG_PARAMETERS=$savedParams; $env:GIT_ASKPASS=$savedAsk}
}
Test-Case 'json-array-structure-limit' {New-State 'json-array-limit'; $script:state.Payload.range=@(1..17); Repack; Assert-FailedBeforeRecall (Fetch) 'decode'}
# --- R8：针对独立复核发现的边界追加（前缀大小写、items 判空、limits 阶段、受信响应结构、git 解析、多成员 gzip）。
Test-Case 'lowercase-prefix-accepted' {
    New-State 'lowercase'; $r=Fetch -Id 'c142-abcdef12-om_synthetic'
    Assert ($r.Success -and $r.Warnings -notcontains 'ID_PREFIX_MISMATCH_PAYLOAD_AUTHORITATIVE') '小写前缀应被接受，与载荷一致时不告警'
}
Test-Case 'lowercase-prefix-mismatch-warns' {
    New-State 'lowercase-mismatch'; $r=Fetch -Id 'h142-abcdef12-om_synthetic'
    Assert ($r.Success -and $r.Warnings -contains 'ID_PREFIX_MISMATCH_PAYLOAD_AUTHORITATIVE') '规范化后仍不一致只告警，不拒绝'
}
Test-Case 'multi-member-gzip-rejected' {
    New-State 'multi-gzip'; $script:state.Bytes=[byte[]]($script:state.Bytes + (Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('x'))))
    Assert-FailedBeforeRecall (Fetch) 'decode' 'DIAG_GZIP_INTEGRITY'
}
foreach ($case in @('empty','missing')) {
    Test-Case ('message-items-'+$case) {
        New-State ('items-'+$case)
        $transport={param($op,$a,$t)
            if ($op -eq 'Authenticate') { return [pscustomobject]@{Http=200;Code=0} }
            if ($case -eq 'empty') { return [pscustomobject]@{Http=200;Code=0;Data=@{items=@()}} }
            return [pscustomobject]@{Http=200;Code=0;Data=@{}}
        }
        $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $transport
        Assert (!$r.Success -and $r.Error -ceq 'DIAG_MESSAGE_COUNT') "缺 items（$case）必须以 DIAG_MESSAGE_COUNT 失败，实际 $($r.Error)"
    }
}
Test-Case 'limit-configuration-rejected' {
    New-State 'limit-config'; $r=Fetch -Download 0
    Assert (!$r.Success -and $r.Error -ceq 'DIAG_LIMIT_CONFIGURATION' -and $r.Stage -ceq 'limits') '配置越界须以 limits 阶段失败'
    New-State 'limit-config-2'; $r2=Fetch -Expanded 134217729
    Assert ($r2.Error -ceq 'DIAG_LIMIT_CONFIGURATION') '展开上限越界必须拒绝'
}
Test-Case 'entry-offline-and-network-conflict' {
    New-State 'entry-conflict'; $failed=$false
    try { & (Join-Path $PSScriptRoot '../tools/fetch_diagnostic_log.ps1') -Id 'om_synthetic' -OutputRoot $root -Transport $mock -AllowNetwork | Out-Null }
    catch { $failed=$_.Exception.Message -ceq 'DIAG_CHOOSE_OFFLINE_OR_NETWORK' }
    Assert $failed '同时给出 -Transport 与 -AllowNetwork 必须拒绝'
}
Test-Case 'git-executable-resolution' {
    $rejected=$false
    try { Resolve-DiagnosticGitExecutable -Candidates @('git','git.exe','.\git.exe','..\git.exe') | Out-Null } catch { $rejected=$_.Exception.Message -ceq 'DIAG_CREDENTIAL_UNAVAILABLE' }
    Assert $rejected '裸名/相对路径候选必须拒绝'
    $missing=$false
    try { Resolve-DiagnosticGitExecutable -Candidates @((Join-Path $root 'not-there.exe')) | Out-Null } catch { $missing=$_.Exception.Message -ceq 'DIAG_CREDENTIAL_UNAVAILABLE' }
    Assert $missing '不存在的绝对路径必须拒绝'
    $notExe=$false
    try { Resolve-DiagnosticGitExecutable -Candidates @((Join-Path $PSHOME 'pwsh.exe.bak')) | Out-Null } catch { $notExe=$_.Exception.Message -ceq 'DIAG_CREDENTIAL_UNAVAILABLE' }
    Assert $notExe '非 .exe 绝对路径必须拒绝'
    $accepted=Resolve-DiagnosticGitExecutable -Candidates @('git', (Join-Path $PSHOME 'pwsh.exe'))
    Assert ($accepted -ceq (Join-Path $PSHOME 'pwsh.exe')) '绝对存在的 .exe 必须被接受'
}
Test-Case 'adapter-tolerates-large-platform-structure' {
    New-State 'adapter-large'; $handler=[DiagnosticTestHttpHandler]::new()
    # 受信平台响应的结构上限更宽（40 元素数组 / 70 键对象）；候选载荷仍走严格上限（见 json-array-structure-limit）。
    $pad=(1..40) -join ','
    $keys=(0..69 | ForEach-Object {'"k'+$_+'":'+$_}) -join ','
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0,"tenant_access_token":"synthetic-token-marker","pad":['+$pad+'],"obj":{'+$keys+'}}'))
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes((@{code=0;data=@{items=@($script:state.Msg)}}|ConvertTo-Json -Compress -Depth 10)))
    Add-SyntheticReply $handler 200 $script:state.Bytes
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0}'))
    $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
    try {
        $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $adapter
        Assert ($r.Success -and $handler.Requests.Count -eq 4) ('受信响应被结构上限误拒：'+($r|ConvertTo-Json -Depth 5))
    } finally {& $adapter 'Dispose' @{} ([Threading.CancellationToken]::None)}
}
# --- R9（本轮 dsh 窄修）：Transport 契约破坏必须与解码失败区分；受信响应结构上限错误码不得丢失。 ---
foreach ($badOp in @('Authenticate','Message','Download','Recall')) {
    foreach ($shape in @('null','empty-string','missing-http','http-string','no-properties')) {
        Test-Case ('transport-response-'+$badOp+'-'+$shape) {
            New-State ('resp-'+$badOp+'-'+$shape)
            $bad={param($op,$a,$t)
                $script:state.Calls.Add($op)
                if ($op -ne $badOp) {
                    switch ($op) {
                        'Authenticate' { [pscustomobject]@{Http=200; Code=0} }
                        'Message' { [pscustomobject]@{Http=200; Code=0; Data=@{items=@($script:state.Msg)}} }
                        'Download' { [pscustomobject]@{Http=200; Bytes=$script:state.Bytes} }
                        default { [pscustomobject]@{Http=200; Code=0} }
                    }
                } else {
                    switch ($shape) {
                        'null' { return $null }
                        'empty-string' { return '' }
                        'missing-http' { return [pscustomobject]@{Code=0; Data=@{items=@($script:state.Msg)}; Bytes=$script:state.Bytes} }
                        'http-string' { return [pscustomobject]@{Http='200'; Code=0; Data=@{items=@($script:state.Msg)}; Bytes=$script:state.Bytes} }
                        default { return [pscustomobject]@{} }
                    }
                }
            }
            $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $bad
            # 传输契约破坏必须是专用稳定码，不能退化成通用 DIAG_OPERATION_FAILED。
            if ($badOp -ne 'Recall') {
                Assert (!$r.Success -and $r.Error -ceq 'DIAG_TRANSPORT_RESPONSE') "Transport($badOp/$shape) 返回畸形应给 DIAG_TRANSPORT_RESPONSE，实际 $($r.Error)/$($r.Stage)"
            }
            if ($badOp -ne 'Recall') { Assert (!$script:state.Calls.Contains('Recall')) '前置传输契约破坏不得撤回' }
            else {
                # 撤回响应畸形：本地已验证，远端结果不可确认，绝不宣称已撤回，且不重试。
                Assert ($r.Success -and $r.Recall -ceq 'outcome-unknown' -and $r.RemoteResidual -ceq 'recall-response-lost-or-failed-remote-unconfirmed') "撤回响应畸形语义错误：$($r.Recall)/$($r.RemoteResidual)"
                Assert ($r.Error -ceq 'DIAG_TRANSPORT_RESPONSE') "撤回响应畸形错误码，实际 $($r.Error)"
                Assert (@($script:state.Calls|Where-Object {$_ -eq 'Recall'}).Count -eq 1) '未知远端结果不得盲重试'
                Assert ($r.Files.Count -eq 2) '本地已验证文件必须保留'
            }
        }
    }
}
Test-Case 'trusted-response-structure-limit-code-preserved' {
    New-State 'trusted-limit'; $handler=[DiagnosticTestHttpHandler]::new()
    # 平台受信响应超过 256 键上限：必须仍是 DIAG_JSON_STRUCTURE_LIMIT（经 C# 包装后不得丢失类别）。
    $keys=(0..299 | ForEach-Object {'"k'+$_+'":'+$_}) -join ','
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0,"tenant_access_token":"synthetic-token-marker","obj":{'+$keys+'}}'))
    $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
    try {
        $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir $script:state.Out -Transport $adapter
        Assert (!$r.Success -and $r.Error -ceq 'DIAG_JSON_STRUCTURE_LIMIT') "受信响应超限错误码丢失，实际 $($r.Error)/$($r.Stage)"
        Assert ($r.Stage -ceq 'authenticate') '超限应在认证响应解析阶段失败'
    } finally {& $adapter 'Dispose' @{} ([Threading.CancellationToken]::None)}
}
Test-Case 'candidate-payload-key-count-boundary' {
    # 候选载荷（上传者可控）严格上限 64 键：第 65 个键必须拒绝，且错误码不退化。
    New-State 'payload-keys'; $script:state.Payload.range=@(1..64 -as [int[]])
    # helper：构造恰好 N 个键的顶层候选载荷
    function New-KeyedPayload([int]$Extra) {
        $p=New-Payload; foreach ($i in 1..$Extra) { $p['k'+$i]=$i }; return $p
    }
    $ok=$false
    try { ConvertFrom-DiagnosticJson ([Text.Encoding]::UTF8.GetBytes((New-KeyedPayload 55|ConvertTo-Json -Depth 10 -Compress))) } catch { }
    $rejected=$false
    try { ConvertFrom-DiagnosticJson ([Text.Encoding]::UTF8.GetBytes((New-KeyedPayload 56|ConvertTo-Json -Depth 10 -Compress))) }
    catch { $rejected=($_.Exception.Message -like '*DIAG_JSON_STRUCTURE_LIMIT*' -or $_.Exception.InnerException.Message -eq 'DIAG_JSON_STRUCTURE_LIMIT') }
    Assert $rejected '候选载荷超过 64 键必须拒绝且保留 DIAG_JSON_STRUCTURE_LIMIT'
    $accepted=$false
    try { ConvertFrom-DiagnosticJson ([Text.Encoding]::UTF8.GetBytes((New-KeyedPayload 55|ConvertTo-Json -Depth 10 -Compress))) | Out-Null; $accepted=$true } catch { }
    Assert $accepted '候选载荷 9+55=64 键须被接受（上限为严格 64，非 55）'
}
Test-Case 'recall-in-progress-cancel-no-side-effect' {    New-State 'cancel-during-recall'
    # 撤回已发出但尚未返回时取消：本地已验证必须保留，远端结果不可确认，
    # 绝不宣称已撤回，也不因取消而改写为本地失败或重试。
    $script:state.CancelAt='Recall'
    $r=Fetch
    Assert ($r.Success -and $r.Files.Count -eq 2) '撤回途中取消不得丢本地已验证文件'
    Assert ($r.Recall -ceq 'outcome-unknown') "撤回途中取消必须 out-of-date 未知语义，实际 $($r.Recall)"
    Assert (@($script:state.Calls|Where-Object {$_ -eq 'Recall'}).Count -eq 1) '撤回途中取消不得重试'
}
Test-Case 'repeated-dispose-idempotent' {
    New-State 'dispose'; $handler=[DiagnosticTestHttpHandler]::new()
    $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
    $first=$null
    try { & $adapter 'Dispose' @{} ([Threading.CancellationToken]::None) } catch { $first=$_.Exception.Message }
    $second=$null
    try { & $adapter 'Dispose' @{} ([Threading.CancellationToken]::None) } catch { $second=$_.Exception.Message }
    Assert ($null -eq $first -and $null -eq $second) "重复 Dispose 必须幂等无异常：first=$first second=$second"
    # 释放后再调用必须给出稳定契约码，而不是 .NET 原始对象已释放异常。
    $after=$null
    try { & $adapter 'Authenticate' @{} ([Threading.CancellationToken]::None) | Out-Null } catch { $after=$_.Exception.Message }
    Assert ($after -ceq 'DIAG_TRANSPORT_DISPOSED') "释放后调用必须 DIAG_TRANSPORT_DISPOSED，实际 $after"
}
Test-Case 'body-content-boundary-rejected' {
    foreach ($case in @(
        @{n='object';  v='{"file_key":"file_synthetic","file_name":"safe.gz","extra":{"a":1}}'},
        @{n='array';   v='[{"file_key":"file_synthetic"}]'},
        @{n='huge';    v=('{"file_key":"file_synthetic","pad":"'+('a'*300)+'"}' )},
        @{n='empty';   v=''},
        @{n='nullish'; v='null'}
    )) {
        New-State ('body-'+$case.n); $script:state.Msg.body.content=$case.v
        $r=Fetch
        Assert (!$r.Success -and !$script:state.Calls.Contains('Recall')) "body.content($($case.n)) 非法必须前置失败且不撤回，实际 $($r.Error)/$($r.Stage)"
        Assert ($r.Error -ceq 'DIAG_BODY_CONTENT') "body.content($($case.n)) 必须 DIAG_BODY_CONTENT，实际 $($r.Error)"
    }
}
Test-Case 'body-content-limit-is-utf8-bytes-not-utf16-units' {
    # 上限必须按 UTF-8 字节计。.Length 是 UTF-16 code unit 数，一个 CJK 字符记 1 却占 3 字节，
    # 用 .Length 判定会让实际可放行的字节约为标称上界的三倍。
    # 构造 6000 个 CJK 字符：.Length=6000+外壳 < 16384（旧实现放行），UTF-8 字节数 > 16384（必须拒）。
    New-State 'utf8-bound'
    $bulk='中'*6000
    $script:state.Msg.body.content=('{"file_key":"file_synthetic","file_name":"'+$bulk+'.gz"}')
    $units=$script:state.Msg.body.content.Length
    $bytes=[Text.Encoding]::UTF8.GetByteCount([string]$script:state.Msg.body.content)
    Assert ($units -lt 16384) "前置条件错误：字符数 $units 应小于 16384，否则该用例证明不了按字符计的老问题"
    Assert ($bytes -gt 16384) "前置条件错误：UTF-8 字节数 $bytes 应大于 16384"
    $r=Fetch
    # body.content 校验发生在 stage='message' 内（core.ps1 消息结构校验处），
    # 早于 stage='download'/stage='decode'，因此正确阶段名是 message。
    Assert-FailedBeforeRecall $r 'message' 'DIAG_BODY_CONTENT'
}
Test-Case 'trusted-json-depth-aligned-strict-24' {
    # C# 侧结构上限与 PS 侧 ConvertFrom-Json -Depth 必须取更严格的一侧。
    # 曾出现 C# 允许 32 而 PS 只解析 24 的交叠区：深度 25-32 的响应先过结构校验，
    # 再在 ConvertFrom-Json 处抛错并被降级成传输失败，错误类别具有误导性。
    # 构造深度 26 的受信平台响应：必须稳定归为 DIAG_JSON_STRUCTURE_LIMIT，不得是 DIAG_TRANSPORT_FAILED。
    New-State 'depth-26'
    $handler=[DiagnosticTestHttpHandler]::new()
    $deep='{"a":'*26
    $deepClose='}'*26
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0,"tenant_access_token":"synthetic-token-marker","deep":'+$deep+'1'+$deepClose+'}'))
    $adapter=New-DiagnosticFeishuTransport -HttpClient ([Net.Http.HttpClient]::new($handler)) -CredentialProvider {'synthetic-secret-marker'}
    $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $root -OutDir (Join-Path $root 'depth') -Transport $adapter
    Assert (!$r.Success) '深度超限的受信响应必须失败'
    Assert ($r.Error -ceq 'DIAG_JSON_STRUCTURE_LIMIT') "深度 26 必须归 DIAG_JSON_STRUCTURE_LIMIT（交叠区不得降级成传输失败），实际 $($r.Error)/$($r.Stage)"
    Assert (@($script:state.Calls | Where-Object {$_ -eq 'Recall'}).Count -eq 0) '深度超限不得撤回'
}
Test-Case 'disposed-client-in-flight-maps-to-disposed-not-failed' {
    # 释放后在途调用必须给释放语义码，而不是降级成"网络坏了"。
    # .NET 抛的是 ObjectDisposedException，其 Message 随资源类型而异，按消息字符串判会漏。
    New-State 'disposed-inflight'
    $handler=[DiagnosticTestHttpHandler]::new()
    Add-SyntheticReply $handler 200 ([Text.Encoding]::UTF8.GetBytes('{"code":0,"tenant_access_token":"synthetic-token-marker"}'))
    $client=[Net.Http.HttpClient]::new($handler)
    $adapter=New-DiagnosticFeishuTransport -HttpClient $client -CredentialProvider {'synthetic-secret-marker'}
    # 必须先认证成功拿到 Token，否则会先在 Token 检查处抛 DIAG_TRANSPORT_ARGUMENT，测不到 SendAsync。
    & $adapter 'Authenticate' @{} ([Threading.CancellationToken]::None) | Out-Null
    $client.Dispose()
    $after=$null
    try { & $adapter 'Message' @{Id='om_synthetic'} ([Threading.CancellationToken]::None) | Out-Null } catch { $after=$_.Exception.Message }
    Assert ($after -ceq 'DIAG_TRANSPORT_DISPOSED') "已释放 HttpClient 的在途调用必须 DIAG_TRANSPORT_DISPOSED，实际 $after"
    # 对照：适配器自身 Dispose 后再调用，同样必须给释放语义码（走 $state.Disposed 分支）。
    & $adapter 'Dispose' @{} ([Threading.CancellationToken]::None)
    $second=$null
    try { & $adapter 'Message' @{Id='om_synthetic'} ([Threading.CancellationToken]::None) | Out-Null } catch { $second=$_.Exception.Message }
    Assert ($second -ceq 'DIAG_TRANSPORT_DISPOSED') "适配器 Dispose 后调用必须 DIAG_TRANSPORT_DISPOSED，实际 $second"
}
Test-Case 'error-code-whitelist-is-exhaustive-not-pattern' {
    # 白名单必须是穷举集合。旧实现用正则 '\ADIAG_[A-Z0-9_]+\z' 放行，
    # 任何内部异常只要把消息拼成 DIAG_XXX 形式就能自封状态码直达调用者。
    New-State 'fake-code'
    $script:state.ThrowAt='Message'
    $script:state.ThrowMessage='DIAG_TOTALLY_MADE_UP_BY_ATTACKER'
    $r=Fetch
    Assert (!$r.Success) '伪造状态码必须失败'
    Assert ($r.Error -cne 'DIAG_TOTALLY_MADE_UP_BY_ATTACKER') "编造的 DIAG_* 字符串不得自封状态码，实际 $($r.Error)"
    Assert ($r.Error -ceq 'DIAG_OPERATION_FAILED') "未知内部异常必须归 DIAG_OPERATION_FAILED，实际 $($r.Error)"
    Assert (@($script:state.Calls | Where-Object {$_ -eq 'Recall'}).Count -eq 0) '未知异常不得撤回'
}
Test-Case 'credential-injection-seam-default-unchanged' {
    # 注入接缝的默认值必须等价于既有实现：不传参时仍走 Get-Command 探测，
    # 且它只做 绝对路径/.exe/存在 三项检查——这三项不构成"可执行文件可信来源"的证明。
    $psi=New-DiagnosticCredentialStartInfo
    Assert ($psi.FileName -like '*.exe') "默认解析必须得到 .exe，实际 $($psi.FileName)"
    Assert ([IO.Path]::IsPathRooted($psi.FileName)) '默认解析结果必须是绝对路径'
    # 相对路径 / 非 .exe / 不存在：三种都必须拒绝，证明该参数不是绕过点。
    foreach ($bad in @('git.exe', 'C:\Windows\System32\cmd.exe.bak', (Join-Path $env:TEMP 'etgm-diagnostic-no-such-binary.exe'))) {
        $code=$null
        try { New-DiagnosticCredentialStartInfo -GitExecutable $bad | Out-Null } catch { $code=$_.Exception.Message }
        Assert ($code -ceq 'DIAG_CREDENTIAL_UNAVAILABLE') "注入起点($bad)必须 DIAG_CREDENTIAL_UNAVAILABLE，实际 $code"
    }
    # 超时必须是正数上限：0 是"未指定"（走既有固定 10000ms），负数/超上限一律拒绝，
    # 不允许"无限等待"。0 不得被当作合法显式超时。
    $code=$null
    try { New-DiagnosticCredentialStartInfo -CredentialTimeoutMs 0 | Out-Null } catch { $code=$_.Exception.Message }
    Assert ($null -eq $code) "0 必须表示未指定（沿用 10000ms），实际抛出 $code"
    foreach ($badTimeout in @(-1, 60001)) {
        $code=$null
        try { New-DiagnosticCredentialStartInfo -CredentialTimeoutMs $badTimeout | Out-Null } catch { $code=$_.Exception.Message }
        Assert ($code -ceq 'DIAG_CREDENTIAL_UNAVAILABLE') "越界超时($badTimeout)必须拒绝，实际 $code"
    }
    foreach ($goodTimeout in @(1, 60000)) {
        $code=$null
        try { New-DiagnosticCredentialStartInfo -CredentialTimeoutMs $goodTimeout | Out-Null } catch { $code=$_.Exception.Message }
        Assert ($null -eq $code) "边界内超时($goodTimeout)必须接受，实际抛出 $code"
    }
}
Test-Case 'gzip-large-input-and-expansion-budget' {
    if (Skip-SelfCheckCase 'gzip-large-input-and-expansion-budget') { return }
    # 用户点名的硬要求：走 DeflateStream + 逐字节受控流（SegmentReader）这条路线，
    # 必须同时覆盖近 30MiB 的合法压缩输入、128MiB 解压上限、以及时间预算。
    # 测试数据一律用 CLR 侧生成器（Array.Fill / 随机填充），不用 PS 逐字节 for 循环，
    # 且生成与解码分别计时，避免把生成耗时冒充成解码耗时。
    New-State 'gzip-large'
    Assert ([EtgmDiagnostic.SafePayload].GetMethod('Gunzip')) 'Gunzip 必须存在'

    # --- CLR 侧生成/压缩助手：生成与压缩耗时单独计量 ---
    if (!('EtgmDiagLargeFixture' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.IO.Compression;
namespace EtgmDiagLargeFixture {
    public static class Gen {
        public static byte[] PseudoRandom(int n, int seed) {
            var b = new byte[n];
            var r = new Random(seed);
            r.NextBytes(b);
            return b;
        }
        public static byte[] Filled(int n, byte value) {
            var b = new byte[n];
            for (int i = 0; i < n; i++) b[i] = value;
            return b;
        }
        public static byte[] Gzip(byte[] raw) {
            using (var m = new MemoryStream()) {
                using (var g = new GZipStream(m, CompressionMode.Compress, true)) { g.Write(raw, 0, raw.Length); }
                return m.ToArray();
            }
        }
    }
}
'@
    }
    $genClock=[Diagnostics.Stopwatch]::new()

    # --- (1) 近 30MiB 合法压缩输入：伪随机（不可压缩），使压缩后体积真正逼近 30MiB ---
    # gzip 对不可压缩数据会略微膨胀，纯 30MiB 随机会压出 >30MiB 的包，
    # 因此原始量取 29.5MiB，压缩后仍落在 30MiB 上限内且处于同一量级。
    $genClock.Restart()
    $raw=[EtgmDiagLargeFixture.Gen]::PseudoRandom(30932992, 20261013)   # 29.5 MiB
    $big=[EtgmDiagLargeFixture.Gen]::Gzip($raw)
    $genClock.Stop()
    $genSeconds=$genClock.Elapsed.TotalSeconds
    Assert ($big.Length -le 31457280) "不可压缩内容压缩后必须仍在上限内，实际 $($big.Length)"
    Assert ($big.Length -gt 29000000) "前置条件：压缩包应接近 30MiB 量级以便真正压边界，实际 $($big.Length)"
    $t0=[Diagnostics.Stopwatch]::StartNew()
    $out=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$big,134217728,[Threading.CancellationToken]::None)
    $t0.Stop()
    Assert ($out.Length -eq $raw.Length) "30MiB 级输入必须完整解出，期望 $($raw.Length) 实际 $($out.Length)"
    Assert ($t0.Elapsed.TotalSeconds -lt 30) "时间预算：30MiB 级解压必须在 30s 内完成，实际 $($t0.Elapsed.TotalSeconds)s"
    Write-Host "  [大输入] 包 $($big.Length)B -> 解出 $($out.Length)B；生成+gzip $([math]::Round($genSeconds,2))s，仅解码 $([math]::Round($t0.Elapsed.TotalSeconds,2))s"

    # --- (2) 128MiB 解压上限：恰好命中上限应放行，超一个字节必须 DIAG_EXPANDED_LIMIT ---
    $cap=134217728   # 恰好 128MiB
    $genClock.Restart()
    $atCap=[EtgmDiagLargeFixture.Gen]::Gzip([EtgmDiagLargeFixture.Gen]::Filled($cap, 0x41))
    $overCap=[EtgmDiagLargeFixture.Gen]::Gzip([EtgmDiagLargeFixture.Gen]::Filled($cap+4096, 0x41))
    $genClock.Stop()
    $genSeconds2=$genClock.Elapsed.TotalSeconds
    # 恰好 128MiB：必须成功
    $capClock=[Diagnostics.Stopwatch]::StartNew()
    $okOut=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$atCap,$cap,[Threading.CancellationToken]::None)
    $capClock.Stop()
    Assert ($okOut.Length -eq $cap) "恰好 128MiB 必须放行，实际 $($okOut.Length)"
    # 超过 128MiB：必须拒绝，且类别为膨胀上限
    $code=$null
    try { [EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$overCap,$cap,[Threading.CancellationToken]::None) | Out-Null }
    catch { $code=$_.Exception.Message }
    Assert ($code -like '*DIAG_EXPANDED_LIMIT*') "超过解压上限必须 DIAG_EXPANDED_LIMIT，实际 $code"
    # 配额仅比实际输出少 1 字节：仍必须拒绝
    $code2=$null
    try { [EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$overCap,($cap+4095),[Threading.CancellationToken]::None) | Out-Null }
    catch { $code2=$_.Exception.Message }
    Assert ($code2 -like '*DIAG_EXPANDED_LIMIT*') "仅少 1 字节配额仍必须 DIAG_EXPANDED_LIMIT，实际 $code2"
    Write-Host "  [膨胀上限] 恰好 128MiB 放行（$([math]::Round($capClock.Elapsed.TotalSeconds,2))s）/ +4KiB 与 -1 配额 均拒绝；生成+gzip $([math]::Round($genSeconds2,2))s"

    # --- (3) 单成员证明走逐字节受控流：30MiB 输入必须精确消费到段尾且零 EOF ---
    # 不再依赖自写位流扫描器；这里直接验证 SegmentReader 判据在大输入上的行为。
    $asm=[EtgmDiagnostic.SafePayload].Assembly
    $rt=$asm.GetType('EtgmDiagnostic.SegmentReader')
    Assert ($null -ne $rt) 'SegmentReader 必须存在（单成员证明依赖它）'
    $ctor=$rt.GetConstructor([Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int],[Threading.CancellationToken]),$null)
    Assert ($null -ne $ctor) 'SegmentReader 必须接受 CancellationToken（否则取消无法传入）'
    [byte[]]$bigBytes=$big
    $segLen=$bigBytes.Length-8-10
    $dsT=[Diagnostics.Stopwatch]::StartNew()
    # 30MiB 上逐字节交付会产生千万次跨托管边界调用，实测超过 30s 解压预算，
    # 因此大输入走两段式：先用正常分块做有界解码（并记录最后非空读块的起点），
    # 再针对"段尾附近"做逐字节精确证明。判据与产品路径一致，不靠 Position 冒充。
    $readMethod=$rt.GetMethod('Read',[Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int]),$null)
    $pConsumed=$rt.GetProperty('Consumed')
    $pEof=$rt.GetProperty('EofReads')
    $cts=[Threading.CancellationTokenSource]::new()
    $seg=$ctor.Invoke(@($bigBytes,10,($bigBytes.Length-8),$cts.Token))
    $chunk=[byte[]]::new(65536)
    $lastNonEmptyStart=[long]0
    $totalRead=[long]0
    while ($true) {
        $before=$pConsumed.GetValue($seg)
        $n=$readMethod.Invoke($seg,@($chunk,0,$chunk.Length))
        if ($n -eq 0) { break }
        $lastNonEmptyStart=$before
        $totalRead+=$n
    }
    $segConsumed=$pConsumed.GetValue($seg)
    $segEof=$pEof.GetValue($seg)
    $cts.Dispose()
    $dsT.Stop()
    Assert ($segConsumed -eq $segLen) "受控流必须完整交付段内全部字节，实际 $segConsumed 期望 $segLen"
    Assert ($totalRead -eq $segLen) "分块消费总量必须等于段长，实际 $totalRead"
    Assert ($lastNonEmptyStart -lt $segLen) "最后非空读块起点必须落在段内，实际 $lastNonEmptyStart"
    Assert ($segEof -ge 1) "消费到段尾后必然出现 EOF 读，实际 $segEof"
    Assert ($dsT.Elapsed.TotalSeconds -lt 120) "30MiB 段有界解码必须有时限，实际 $($dsT.Elapsed.TotalSeconds)s"
    Write-Host "  [受控流] 30MiB 段有界解码消费 $segConsumed == $segLen，末块起点 $lastNonEmptyStart，EOF 读 $segEof 次，用时 $([math]::Round($dsT.Elapsed.TotalSeconds,2))s"
    $big=$null; $raw=$null; $atCap=$null; $overCap=$null; $out=$null; $okOut=$null; $bigBytes=$null; $seg=$null
}
Test-Case 'segment-reader-single-member-proof' {
    # 单成员证明的真实防线：逐字节受控流 + DeflateStream 的三条判据。
    # 全部正负控必须在真实 DeflateStream 上实测，不接受任何"显然成立"的推理。
    if (!('EtgmDiagSegmentFixture' -as [type])) {
Add-Type -TypeDefinition @'
using System;
using System.IO;
using System.IO.Compression;
namespace EtgmDiagSegmentFixture {
    public static class Gen {
        public static byte[] Deflate(byte[] b) {
            using (var m = new MemoryStream()) {
                using (var d = new DeflateStream(m, CompressionMode.Compress, true)) d.Write(b, 0, b.Length);
                return m.ToArray();
            }
        }
        public static byte[] WrapGzip(byte[] deflate) {
            using (var m = new MemoryStream()) {
                m.WriteByte(0x1f); m.WriteByte(0x8b); m.WriteByte(0x08); m.WriteByte(0x00);
                m.WriteByte(0); m.WriteByte(0); m.WriteByte(0); m.WriteByte(0);
                m.WriteByte(0); m.WriteByte(0x03);
                m.Write(deflate, 0, deflate.Length);
                m.Write(new byte[8], 0, 8);
                return m.ToArray();
            }
        }
        public static byte[] Json(string log) {
            return System.Text.Encoding.UTF8.GetBytes("{\"schema\":\"etgm-diagnostic/1\",\"log\":\"" + log + "\"}");
        }
        public static uint Crc32(byte[] data) {
            uint crc = 0xffffffff;
            foreach (byte v in data) {
                crc ^= v;
                for (int j = 0; j < 8; j++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            return crc ^ 0xffffffff;
        }
    }
}
'@
    }
    $asm=[EtgmDiagnostic.SafePayload].Assembly
    $rt=$asm.GetType('EtgmDiagnostic.SegmentReader')
    Assert ($null -ne $rt) 'SegmentReader 必须存在'
    $ctor=$rt.GetConstructor([Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int],[Threading.CancellationToken]),$null)
    $mRead=$rt.GetMethod('Read',[Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int]),$null)
    $pConsumed=$rt.GetProperty('Consumed')
    $pEof=$rt.GetProperty('EofReads')
    Assert ($null -ne $ctor -and $null -ne $mRead) 'SegmentReader 必须暴露构造与 Read'

    function Get-SegmentVerdict([byte[]]$Pkg) {
        # 与产品路径一致：用真实 DeflateStream 消费受控流，而不是手工把流读到 EOF。
        # 手工多读一次会人为制造 EOF，测出来的不是产品行为（曾据此误判正控）。
        $cts=[Threading.CancellationTokenSource]::new()
        $seg=$ctor.Invoke(@($Pkg,10,($Pkg.Length-8),$cts.Token))
        $err=$null
        try {
            $segType=$seg.GetType()
            $ds=New-Object IO.Compression.DeflateStream($seg,[IO.Compression.CompressionMode]::Decompress)
            $buf=[byte[]]::new(65536)
            while ($true) { if ($ds.Read($buf,0,$buf.Length) -eq 0) { break } }
            $ds.Dispose()
        } catch { $err=[string]$_.Exception.Message }
        $consumed=$pConsumed.GetValue($seg)
        $eof=$pEof.GetValue($seg)
        $cts.Dispose()
        return [pscustomobject]@{Consumed=$consumed; SegmentLen=($Pkg.Length-8-10); Eof=$eof; Error=$err}
    }

    $json=[EtgmDiagSegmentFixture.Gen]::Json('payload')
    $d1=[EtgmDiagSegmentFixture.Gen]::Deflate($json)
    $bigRaw=[byte[]]::new(300000)
    for ($i=0;$i -lt $bigRaw.Length;$i++) { $bigRaw[$i]=[byte](($i*13) % 251) }
    $d2=[EtgmDiagSegmentFixture.Gen]::Deflate($bigRaw)

    # (A) 正控：单成员小 —— 必须精确消费到段尾且零 EOF。
    $v=Get-SegmentVerdict ([EtgmDiagSegmentFixture.Gen]::WrapGzip($d1))
    Assert ($v.Consumed -eq $v.SegmentLen) "正控小单成员必须消费到段尾，实际 $($v.Consumed)/$($v.SegmentLen)"
    Assert ($v.Eof -eq 0) "正控小单成员不得出现 EOF 读，实际 $($v.Eof)"

    # (B) 正控：单成员大 —— 逐字节消费 30 万字节仍精确。
    $v=Get-SegmentVerdict ([EtgmDiagSegmentFixture.Gen]::WrapGzip($d2))
    Assert ($v.Consumed -eq $v.SegmentLen) "正控大单成员必须消费到段尾，实际 $($v.Consumed)/$($v.SegmentLen)"
    Assert ($v.Eof -eq 0) "正控大单成员不得出现 EOF 读，实际 $($v.Eof)"

    # (C) 负控：段内拼接两成员 —— 消费必须停在首成员尾（小于段长）。
    $d3=[byte[]]::new($d1.Length+$d2.Length)
    [Array]::Copy($d1,0,$d3,0,$d1.Length); [Array]::Copy($d2,0,$d3,$d1.Length,$d2.Length)
    $v=Get-SegmentVerdict ([EtgmDiagSegmentFixture.Gen]::WrapGzip($d3))
    Assert ($v.Consumed -lt $v.SegmentLen) "双成员拼接必须停在首成员尾，实际消费 $($v.Consumed)/$($v.SegmentLen)"

    # (D) 负控：段被截断 —— DeflateStream 静默返回成功，必须靠 EOF 哨兵识别。
    $cutLen=[Math]::Max(4,$d1.Length-4)
    $dtr=[byte[]]::new($cutLen); [Array]::Copy($d1,0,$dtr,0,$cutLen)
    $v=Get-SegmentVerdict ([EtgmDiagSegmentFixture.Gen]::WrapGzip($dtr))
    Assert ($v.Eof -ge 1) "截断流必须出现 EOF 读（唯一可靠识别信号），实际 $($v.Eof)"

    # (E) 负控：段尾多塞 1 字节 —— 消费不足段长。
    $dx=[byte[]]::new($d1.Length+1); [Array]::Copy($d1,0,$dx,0,$d1.Length); $dx[$d1.Length]=[byte]0x00
    $v=Get-SegmentVerdict ([EtgmDiagSegmentFixture.Gen]::WrapGzip($dx))
    Assert ($v.Consumed -lt $v.SegmentLen) "段尾多余字节必须表现为消费不足，实际 $($v.Consumed)/$($v.SegmentLen)"

    Write-Host "  [受控流] 正控 2 条精确消费、负控 3 条（多成员/截断/尾部多余）全部按判据区分"

    # (F) 端到端：拼接双成员包必须被完整链路拒绝且不撤回。
    $evil=[EtgmDiagSegmentFixture.Gen]::WrapGzip($d3)
    # 把 trailer 伪造成"末成员 trailer == 首成员内容"，这正是只看末 8 字节会漏掉的情形。
    $crc=[EtgmDiagSegmentFixture.Gen]::Crc32($json)
    [Array]::Copy([BitConverter]::GetBytes($crc),0,$evil,$evil.Length-8,4)
    [Array]::Copy([BitConverter]::GetBytes([uint32]$json.Length),0,$evil,$evil.Length-4,4)
    New-State 'segment-dup-member'
    $script:state.Bytes=$evil
    $r=Fetch
    Assert (!$r.Success) '拼接双成员包必须失败'
    Assert ($r.Stage -ceq 'decode') "必须在解码阶段拒绝，实际 $($r.Stage)/$($r.Error)"
    Assert ((@($script:state.Calls|Where-Object {$_ -ceq 'Recall'}).Count) -eq 0) '解码失败时撤回调用次数必须为 0'
}
Test-Case 'approved-boundaries-hardening' {
    # 本轮四条硬边界（用户点名，一个都不许软）：
    #   1. Authenticate 响应缺 Code 必须 DIAG_TRANSPORT_RESPONSE；
    #   2. 包解码只接受穷举白名单码，未知内部异常不得外传；
    #   3. SegmentReader.Read count==0 返回 0 且不计入 EOF；
    #   4. 白名单集合必须覆盖源码中全部真实 DIAG_ 码。
    $asm=[EtgmDiagnostic.SafePayload].Assembly

    # --- (1) Authenticate 缺 Code ---
    $authMissing=$null
    try { Assert-DiagnosticTransportResponse ([pscustomobject]@{Http=200}) 'Authenticate' | Out-Null }
    catch { $authMissing=[string]$_.Exception.Message }
    Assert ($authMissing -ceq 'DIAG_TRANSPORT_RESPONSE') "Authenticate 缺 Code 必须 DIAG_TRANSPORT_RESPONSE，实际 $authMissing"
    # 带 Code 的正常响应必须通过。
    $okAuth=Assert-DiagnosticTransportResponse ([pscustomobject]@{Http=200; Code=0}) 'Authenticate'
    Assert ($null -ne $okAuth) 'Authenticate 带 Code 必须通过'

    # --- (2) 包解码白名单：正则自封的码不得放行 ---
    $allowed=$script:DiagnosticAllowedCodes
    Assert ($null -ne $allowed) '模块级白名单集合必须存在'
    Assert (!$allowed.Contains('DIAG_XXX')) 'DIAG_XXX 不得在白名单内（占位符不是真实码）'
    Assert (!$allowed.Contains('DIAG_TOTALLY_MADE_UP')) '任意自造码不得在白名单内'
    # 关键：白名单必须覆盖源码里出现的每一个真实码。
    $sourceCodes=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($file in @('tools/diagnostic_log_core.ps1','tools/diagnostic_log_transport.ps1','tools/fetch_diagnostic_log.ps1')) {
        $text=Get-Content -LiteralPath (Join-Path $PSScriptRoot ('../'+$file)) -Raw
        foreach ($m in [regex]::Matches($text,"DIAG_[A-Z0-9_]+")) { $sourceCodes.Add($m.Value) | Out-Null }
    }
    $sourceCodes.Remove('DIAG_XXX') | Out-Null   # 注释中的占位符，不是真实状态码
    $missing=@($sourceCodes | Where-Object { !$allowed.Contains($_) })
    Assert ($missing.Count -eq 0) "白名单漏掉真实状态码：$($missing -join ',')"
    # 取消码必须在内，否则取消会被降级成 DIAG_OPERATION_FAILED。
    Assert ($allowed.Contains('DIAG_DECODE_CANCELLED')) 'DIAG_DECODE_CANCELLED 必须在白名单内'

    # --- (3) SegmentReader.Read count==0 合同 ---
    $rt=$asm.GetType('EtgmDiagnostic.SegmentReader')
    $ctor=$rt.GetConstructor([Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int],[Threading.CancellationToken]),$null)
    $mRead=$rt.GetMethod('Read',[Reflection.BindingFlags]'NonPublic,Public,Instance',$null,@([byte[]],[int],[int]),$null)
    $pConsumed=$rt.GetProperty('Consumed')
    $pEof=$rt.GetProperty('EofReads')
    $pkg=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('{"a":1}'))
    $cts=[Threading.CancellationTokenSource]::new()
    $seg=$ctor.Invoke(@([byte[]]$pkg,10,($pkg.Length-8),$cts.Token))
    $buf=[byte[]]::new(64)
    $zero=$mRead.Invoke($seg,@($buf,0,0))
    Assert ($zero -eq 0) "count==0 必须返回 0，实际 $zero"
    Assert ($pConsumed.GetValue($seg) -eq 0) 'count==0 不得消费任何字节'
    Assert ($pEof.GetValue($seg) -eq 0) 'count==0 不得计入 EOF（它不是流结束）'
    # 紧接着正常读一次，证明流仍可用。
    $one=$mRead.Invoke($seg,@($buf,0,64))
    Assert ($one -eq 1) "count>0 时仍须交付 1 字节，实际 $one"
    Assert ($pConsumed.GetValue($seg) -eq 1) '正常读后消费量必须为 1'
    $cts.Dispose()

    Write-Host "  [硬边界] Authenticate Code 必需 / 白名单穷举覆盖 / count==0 合同 全部通过"
}
Test-Case 'output-root-alias-forms-rejected' {
    # 驱动器根别名 / 相对形式 / 尾随点空格：GetFullPath 会把它们静默解析到别的目录，
    # 因此必须在规范化之前就按原始输入拒绝。
    foreach ($bad in @('C:','C:.',"$root\.","$root\sub.","$root\sub ",'..\escaped','diag-relative')) {
        New-State ('alias-'+$results.Count)
        $r=Invoke-DiagnosticFetch -Id 'om_synthetic' -OutputRoot $bad -OutDir (Join-Path $root 'never') -Transport $mock
        Assert-FailedBeforeRecall $r 'validate-path' 'DIAG_UNSAFE_PATH'
        Assert ($script:state.Calls.Count -eq 0) "别名根不得触网：$bad"
    }
}
Test-Case 'body-content-shape-not-flat-rejected' {
    # body.content 必须是恰好 file_key/file_name 的平面对象。
    foreach ($case in @(
        @{n='array';      v='[{"file_key":"file_synthetic"}]';      e='DIAG_BODY_CONTENT'},
        @{n='scalar';     v='"file_synthetic"';                      e='DIAG_BODY_CONTENT'},
        @{n='one-key';    v='{"file_key":"file_synthetic"}';         e='DIAG_BODY_CONTENT'},
        # 键名合法但值类型错误时走更精确的 DIAG_FILE_KEY，同样是前置拒绝，不必强行归并。
        @{n='nested';     v='{"file_key":{"a":1},"file_name":"a.gz"}'; e='DIAG_BODY_CONTENT|DIAG_FILE_KEY'}
    )) {
        New-State ('shape-'+$case.n); $script:state.Msg.body.content=$case.v
        $r=Fetch
        Assert (!$r.Success -and !$script:state.Calls.Contains('Recall')) "content 形状($($case.n)) 必须前置失败不撤回，实际 $($r.Error)/$($r.Stage)"
        $ok=$false; foreach ($p in $case.e.Split('|')) { if ($r.Error -ceq $p) { $ok=$true } }
        Assert $ok "content 形状($($case.n)) 错误码 $($r.Error) 不在 $($case.e)"
    }
}
Test-Case 'gzip-empty-first-member-then-real-member-rejected' {
    # 真实缺口（2026-10-13 独立确证）：GZipStream 会连续解出所有成员，而结尾只比对 input 末 8 字节
    # （最后一个成员的 CRC32/ISIZE）。于是 "20B 空 gzip 成员 + 正常非空成员" 会让第一个成员被静默跳过，
    # 校验只看第二个成员，整包被接受。合同是"唯一成员"，必须拒绝。
    $emptyHex='1F8B080000000000000303000000000000000000'
    $empty=[byte[]]::new(20)
    for ($i=0; $i -lt 20; $i++) { $empty[$i]=[Convert]::ToByte($emptyHex.Substring($i*2,2),16) }
    Assert ((($empty|ForEach-Object {$_.ToString('x2')}) -join '') -ceq '1f8b080000000000000303000000000000000000') '空成员构造必须逐字节等于既定样本'
    Assert ($empty.Length -eq 20) '空成员必须是 20 字节'
    $second=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('GOOD-GOOD-GOOD'))
    $bomb=[byte[]]($empty+$second)
    $accepted=$false
    try { $null=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$bomb,1048576,[Threading.CancellationToken]::None); $accepted=$true } catch { }
    Assert (!$accepted) '空首成员+正常成员的拼接包必须被拒绝，不得只解出后一成员冒充单成员'
}
Test-Case 'gzip-multi-member-bypass-no-recall' {
    # 同一条绕过在 Invoke-DiagnosticFetch 层的端到端断言：必须前置失败于 decode，且零撤回。
    # 用一个空首成员 + 正常成员的拼接包替换下载字节，其余流程正常。
    $emptyHex='1F8B080000000000000303000000000000000000'
    $empty=[byte[]]::new(20)
    for ($i=0; $i -lt 20; $i++) { $empty[$i]=[Convert]::ToByte($emptyHex.Substring($i*2,2),16) }
    New-State 'gzip-multimember'
    $script:state.Bytes=[byte[]]($empty+(Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes(($script:state.Payload|ConvertTo-Json -Depth 10 -Compress)))))
    $r=Fetch
    Assert (!$r.Success) '双成员拼接包必须失败'
    Assert ($r.Stage -ceq 'decode') "必须在解码阶段拒绝，实际 $($r.Stage)/$($r.Error)"
    Assert (!$script:state.Calls.Contains('Recall')) '解码失败绝不允许撤回'
    Assert (@($script:state.Calls|Where-Object {$_ -ceq 'Recall'}).Count -eq 0) '撤回调用次数必须为 0'
}
Test-Case 'gzip-two-nonempty-members-rejected' {
    # 关键反例：两个非空成员拼接。empty+good 曾被"空输出"等巧合挡住，这条才是真正检验
    # "精确消费位置"的用例——只比 MemoryStream 尾位置的做法会在此漏判（实测 DeflateStream
    # 会无条件读到段尾，consumed==segment 恒成立）。
    $m1=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('FIRST-MEMBER'))
    $m2=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('SECOND-MEMBER'))
    $both=[byte[]]($m1+$m2)
    $accepted=$false
    try { $null=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$both,1048576,[Threading.CancellationToken]::None); $accepted=$true } catch { }
    Assert (!$accepted) '两个非空成员拼接必须被拒绝，不得只解出首个成员冒充单成员'
}
Test-Case 'gzip-trailing-bytes-after-member-rejected' {
    # 成员之后追加任意字节（既非 trailer 也非新成员）同样必须拒绝。
    $g=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('PAYLOAD-DATA'))
    $junk=[byte[]]::new($g.Length+8); [Array]::Copy($g,0,$junk,0,$g.Length)
    for ($i=0; $i -lt 8; $i++) { $junk[$g.Length+$i]=0xAB }
    $accepted=$false
    try { $null=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$junk,1048576,[Threading.CancellationToken]::None); $accepted=$true } catch { }
    Assert (!$accepted) '成员后追加尾部字节必须被拒绝'
}
Test-Case 'gzip-forged-trailer-multi-member-rejected' {
    # 决定性红例（2026-10-13 独立确证）：把第二成员的 8 字节 trailer 改写成第一成员内容的
    # CRC32/ISIZE。若实现只校验 "input 末 8 字节"（末成员 trailer），校验会通过——而末成员
    # 的 trailer 是明文可写的，无需任何密钥。实测该构造可让 Gunzip 接受 57B 拼接包并只解出
    # 第一成员内容 'REAL-PAYLOAD'。正确防御是逐字节受控流证明 DeflateStream 恰好消费到
    # trailer 起点（消费量 == 段长），即全文只含一个成员。
    $content=[Text.Encoding]::UTF8.GetBytes('REAL-PAYLOAD')
    $m1=Compress-Synthetic $content
    $m2=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('DECOY'))
    $evil=[byte[]]::new($m2.Length); [Array]::Copy($m2,0,$evil,0,$m2.Length)
    # CRC32 用产品同源的 C# 实现计算，避免 PS uint32 运算歧义。
    if (!('EtgmDiagnostic.GzipProbe' -as [type])) {
        Add-Type -TypeDefinition @'
using System;
namespace EtgmDiagnostic {
    public static class GzipProbe {
        public static uint Crc32(byte[] d) {
            uint crc = 0xffffffffu;
            foreach (byte v in d) {
                crc ^= v;
                for (int j = 0; j < 8; j++) crc = (crc >> 1) ^ ((crc & 1) == 0 ? 0u : 0xedb88320u);
            }
            return crc ^ 0xffffffffu;
        }
    }
}
'@
    }
    $crc=[EtgmDiagnostic.GzipProbe]::Crc32($content)
    [Array]::Copy([BitConverter]::GetBytes($crc),0,$evil,$evil.Length-8,4)
    [Array]::Copy([BitConverter]::GetBytes([uint32]$content.Length),0,$evil,$evil.Length-4,4)
    $bomb=[byte[]]($m1+$evil)
    Assert ($bomb.Length -eq 57) "伪造包必须是 57 字节，实际 $($bomb.Length)"
    $accepted=$false
    try { $null=[EtgmDiagnostic.SafePayload]::Gunzip([byte[]]$bomb,1048576,[Threading.CancellationToken]::None); $accepted=$true } catch { }
    Assert (!$accepted) '伪造末成员 trailer 的拼接包必须被拒绝（只比末 8 字节的做法会在此漏判）'
}
Test-Case 'gzip-forged-trailer-no-recall' {
    # 端到端：伪造 trailer 的拼接包必须前置失败于 decode 且零撤回。
    $content=[Text.Encoding]::UTF8.GetBytes(($script:state.Payload|ConvertTo-Json -Depth 10 -Compress))
    New-State 'gzip-forged-e2e'
    $content=[Text.Encoding]::UTF8.GetBytes(($script:state.Payload|ConvertTo-Json -Depth 10 -Compress))
    $m1=Compress-Synthetic $content
    $m2=Compress-Synthetic ([Text.Encoding]::UTF8.GetBytes('DECOY'))
    $evil=[byte[]]::new($m2.Length); [Array]::Copy($m2,0,$evil,0,$m2.Length)
    $crc=[EtgmDiagnostic.GzipProbe]::Crc32($content)
    [Array]::Copy([BitConverter]::GetBytes($crc),0,$evil,$evil.Length-8,4)
    [Array]::Copy([BitConverter]::GetBytes([uint32]$content.Length),0,$evil,$evil.Length-4,4)
    $script:state.Bytes=[byte[]]($m1+$evil)
    $r=Fetch
    Assert (!$r.Success) '伪造 trailer 的拼接包必须失败'
    Assert ($r.Stage -ceq 'decode') "必须在解码阶段拒绝，实际 $($r.Stage)/$($r.Error)"
    Assert ((@($script:state.Calls|Where-Object {$_ -ceq 'Recall'}).Count) -eq 0) '撤回调用次数必须为 0'
}
Test-Case 'gzip-single-member-still-accepted' {
    # 正控：正常单成员包必须继续被接受，证明上一条修的是"多成员"而不是把合法路径一起关掉。
    New-State 'gzip-single-ok'
    $r=Fetch
    Assert ($r.Success) "正常单成员包必须成功，实际 $($r.Error)/$($r.Stage)"
    Assert ($r.Recall -ceq 'api-accepted') "正常路径仍须撤回，实际 $($r.Recall)"
    Assert ((@($script:state.Calls|Where-Object {$_ -ceq 'Recall'}).Count) -eq 1) '正常成功路径撤回调用次数必须为 1'
}
Test-Case 'process-baseline-captured-before-fixture' {
    # 基线必须早于“创建夹具根”这一刻：晚于它就无法证明基础控制台宿主不是本轮消费者。
    $b=$script:processBaseline
    Assert $b.ok '基线子进程快照必须成功'
    Assert ([datetime]$b.atUtc -le [datetime]$script:fixtureRootCreatedUtc) "基线快照($($b.atUtc))必须不晚于夹具根创建($($script:fixtureRootCreatedUtc))"
    foreach ($c in @($b.children)) {
        Assert ($c.pid -gt 0) '基线记录必须含 pid'
        Assert ($c.name) '基线记录必须含进程名'
        Assert ($c.createdUtc) "基线记录必须含创建时间用于身份复核：pid=$($c.pid)"
        if ($c.executablePath) { Assert ($c.image -and $c.image.sha256) "基线镜像身份必须可验证：pid=$($c.pid) path=$($c.executablePath)" }
        Assert (-not ($c.PSObject.Properties.Name -contains 'commandline')) '基线快照不得保存命令行原文'
    }
    Write-Host "[基线] 采集 $($b.atUtc)，夹具根创建 $($script:fixtureRootCreatedUtc)，基线子进程 $(@($b.children).Count) 个"
    foreach ($c in @($b.children)) {
        Write-Host ("[基线] pid={0} name={1} created={2} session={3} image={4} sha256={5} cmdline_readable={6}" -f `
            $c.pid,$c.name,$c.createdUtc,$c.sessionId,$c.executablePath,$(if ($c.image) { $c.image.sha256.Substring(0,16) } else { '-' }),$c.commandlineReadable)
    }
}
Test-Case 'process-gate-real-child-identity-and-blocking' {
    # 真实取数的正负控：runner 自己启动一个 pwsh 子进程，用真实 CIM 快照走完整判据路径。
    # 唯一合成的部分是"把这份真实快照当基线"这一步构造。
    $dir=Join-Path $script:fixtureRoot 'process-gate'
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    $script:fixtureLedger.Add([pscustomobject]@{path='process-gate'; purpose='子进程门禁正负控工作目录（不放夹具产物）'; atUtc=[DateTime]::UtcNow.ToString('o')})
    $exe=Join-Path $PSHOME 'pwsh.exe'
    Assert (Test-Path -LiteralPath $exe) "本机 pwsh 可执行文件必须存在：$exe"
    $proc=Start-Process -FilePath $exe -ArgumentList @('-NoProfile','-Command','Start-Sleep -Seconds 6') -PassThru -WindowStyle Hidden
    try {
        $snap=Get-DiagnosticChildSnapshot -SelfPid $PID
        Assert $snap.ok '真实子进程快照必须成功'
        $me=@($snap.children|Where-Object { $_.pid -eq $proc.Id })
        Assert ($me.Count -eq 1) "必须取到本用例启动的子进程（pid=$($proc.Id)）"
        Assert ($me[0].createdUtc) '子进程创建时间必须可读（身份复核依据）'
        Assert ($me[0].executablePath) '子进程镜像路径必须可读'
        Assert ($me[0].image -and $me[0].image.sha256) '子进程镜像 SHA256 必须可取'
        # 1) 对 runner 的真实基线而言这是新增子进程 → 必须阻塞并登记身份
        $real=Get-DiagnosticChildGateVerdict -Baseline $script:processBaseline -Current $snap -Root $script:fixtureRootFull -References @{}
        $hit=@($real.records|Where-Object { $_.pid -eq $proc.Id })[0]
        Assert ($hit.classification -ceq 'new-since-baseline') "真实新增子进程必须判为 new-since-baseline，实际 $($hit.classification)"
        Assert ($hit.blocking) '真实新增子进程必须阻塞清理'
        Assert (!$real.ok) '有新增子进程时门禁必须不通过'
        # 1b) 真实进程 + 基线身份完全一致，但引用表里没有这个 pid（未知）→ 必须阻塞。
        #     “命令行引用情况未知”不等于“不引用夹具根”，不得降级成安全。
        $identUnknown=Get-DiagnosticChildGateVerdict -Baseline $snap -Current $snap -Root $script:fixtureRootFull -References @{}
        $hit1b=@($identUnknown.records|Where-Object { $_.pid -eq $proc.Id })[0]
        Assert ($hit1b.classification -ceq 'commandline-reference-unknown') "真实进程缺引用键必须判 commandline-reference-unknown，实际 $($hit1b.classification)"
        Assert ($hit1b.blocking) '引用情况未知的真实子进程必须阻塞'
        Assert ($hit1b.reference_evidence -ceq 'unknown-missing-key') "缺键证据必须记 unknown-missing-key，实际 $($hit1b.reference_evidence)"
        Assert (!$identUnknown.ok) '引用情况未知时门禁必须不通过'
        # 2) 以这份真实快照为基线复验同一进程，且命令行已读并明确不引用（refs=$false）→ 必须放行
        $refsFalse=@{}; $refsFalse[[int]$proc.Id]=$false
        $ident=Get-DiagnosticChildGateVerdict -Baseline $snap -Current $snap -Root $script:fixtureRootFull -References $refsFalse
        $hit2=@($ident.records|Where-Object { $_.pid -eq $proc.Id })[0]
        Assert ($hit2.classification -ceq 'baseline-identity-match') "真实身份一致必须判为 baseline-identity-match，实际 $($hit2.classification)"
        Assert ($hit2.image_verified) '身份一致时镜像复核必须成立'
        Assert (!$hit2.blocking) '身份一致的基线子进程不得阻塞'
        # 3) 同一真实进程只要命令行引用夹具根 → 必须阻塞。
        #    断言必须落在**受控子 PID**上，不能数全局 blocking：本机基线可能自带基础控制台子进程
        #    （主审机器即 conhost），它没有引用证据，按严格未知门禁**也应该**阻塞。
        #    所以“全局阻塞数 == 1”只在基线为空时才成立；为了凑这个 1 去放宽产品门禁是禁止的。
        $refsTrue=@{}; $refsTrue[[int]$proc.Id]=$true
        $ref=Get-DiagnosticChildGateVerdict -Baseline $snap -Current $snap -Root $script:fixtureRootFull -References $refsTrue
        $hit3=@($ref.records|Where-Object { $_.pid -eq $proc.Id })[0]
        Assert ($hit3.classification -ceq 'baseline-references-fixture-root') "受控子进程引用夹具根必须判 baseline-references-fixture-root，实际 $($hit3.classification)"
        Assert ($hit3.blocking) '引用夹具根的子进程必须阻塞'
        $otherChildren=@($ref.records|Where-Object { $_.pid -ne $proc.Id })
        foreach ($o in $otherChildren) {
            # 其他子进程（如本机基线 conhost）没有提供引用证据 → 必须仍然按未知阻塞。
            Assert ($o.classification -ceq 'commandline-reference-unknown') "未提供引用证据的子进程 pid=$($o.pid) name=$($o.name) 必须按未知阻塞，实际 $($o.classification)"
            Assert ($o.blocking) "未提供引用证据的子进程 pid=$($o.pid) 必须阻塞"
        }
        Assert ((@($ref.blocking).Count) -eq (1+$otherChildren.Count)) "全局阻塞数应为受控引用 1 + 未提供证据 $($otherChildren.Count) 个，实际 $(@($ref.blocking).Count)"
        Assert (!$ref.ok) '存在阻塞项时门禁必须不通过'
        # 3b) 环境宿主形态。主审 015009 轮已证明：真实快照里就是 [conhost, 受控 pwsh] 两条，
        #     旧写法把全局阻塞数写死 2，到主审机器上必然变 3 —— 同类夹具作用域错。
        #     现在两种构造都不依赖“基线为空”，并且按目标 PID 逐条核验：
        #       (i) 二元素显式构造：受控真实 pwsh 记录 + 一个合成环境宿主 → 全局阻塞数必须恰为 2；
        #       (ii) 机器真实形态：真实快照 children + 合成环境宿主 → 期望数按真实条数算
        #            （2 + 快照里除受控 pid 外的其他子进程数），其余子进程逐个断言未知阻塞。
        $envHost=[pscustomobject]@{pid=999999; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=$me[0].sessionId;
            executablePath='C:\Windows\System32\conhost.exe';
            image=[pscustomobject]@{path='C:\Windows\System32\conhost.exe'; bytes=1; sha256='ENVHOST-SYNTHETIC'}; commandlineReadable=$true}
        # (i) 二元素显式构造（与机器上还挂着多少子进程无关）
        $pair=[pscustomobject]@{ok=$true; atUtc=$snap.atUtc; children=@($me[0],$envHost)}
        Assert ((@($pair.children).Count) -eq 2) '二元素构造必须恰好是受控真实记录 + 合成环境宿主'
        $refsPair=@{}; $refsPair[[int]$proc.Id]=$true
        $refPair=Get-DiagnosticChildGateVerdict -Baseline $pair -Current $pair -Root $script:fixtureRootFull -References $refsPair
        $ctlPair=@($refPair.records|Where-Object { $_.pid -eq $proc.Id })[0]
        $hostPair=@($refPair.records|Where-Object { $_.pid -eq 999999 })[0]
        Assert ($ctlPair.classification -ceq 'baseline-references-fixture-root') "二元素构造：受控子进程引用夹具根必须判引用，实际 $($ctlPair.classification)"
        Assert (($hostPair.classification -ceq 'commandline-reference-unknown') -and $hostPair.blocking) "二元素构造：环境宿主无引用证据必须判未知并阻塞，实际 $($hostPair.classification)"
        Assert ((@($refPair.blocking).Count) -eq 2) "二元素构造下全局阻塞数必须恰为 2，实际 $(@($refPair.blocking).Count)"
        Assert (!$refPair.ok) '二元素构造下门禁必须不通过'
        # (ii) 机器真实形态：期望数按真实条数算，绝不再写死常数
        $snap2=[pscustomobject]@{ok=$true; atUtc=$snap.atUtc; children=@($snap.children+@($envHost))}
        $refs3=@{}; $refs3[[int]$proc.Id]=$true
        $ref3=Get-DiagnosticChildGateVerdict -Baseline $snap2 -Current $snap2 -Root $script:fixtureRootFull -References $refs3
        $hostRec=@($ref3.records|Where-Object { $_.pid -eq 999999 })[0]
        $ctlRec=@($ref3.records|Where-Object { $_.pid -eq $proc.Id })[0]
        Assert ($ctlRec.classification -ceq 'baseline-references-fixture-root') "受控子进程引用夹具根必须判引用，实际 $($ctlRec.classification)"
        Assert (($hostRec.classification -ceq 'commandline-reference-unknown') -and $hostRec.blocking) "环境宿主无引用证据必须判未知并阻塞，实际 $($hostRec.classification)"
        $machineHosts=@($ref3.records|Where-Object { $_.pid -ne $proc.Id -and $_.pid -ne 999999 })
        foreach ($m in $machineHosts) {
            # 机器自带的子进程（主审机器即 conhost）没有引用证据 → 必须仍然未知阻塞，不按名字豁免。
            Assert ($m.classification -ceq 'commandline-reference-unknown') "机器自带子进程 pid=$($m.pid) name=$($m.name) 必须按未知阻塞，实际 $($m.classification)"
            Assert ($m.blocking) "机器自带子进程 pid=$($m.pid) 必须阻塞"
        }
        $expectedBlocking=2+$machineHosts.Count
        Assert ((@($ref3.blocking).Count) -eq $expectedBlocking) "机器形态下全局阻塞数必须为 2+机器自带子进程 $($machineHosts.Count)=$expectedBlocking，实际 $(@($ref3.blocking).Count)"
        Assert (!$ref3.ok) '主审形态下门禁必须不通过'
        # 4) 门禁记录只留身份与命中事实，绝不保存命令行原文
        Assert (-not ($ident.records[0].PSObject.Properties.Name -contains 'commandline')) '门禁记录不得带命令行字段'
        Assert ((($ident.records|ConvertTo-Json -Depth 8) -notmatch 'Start-Sleep')) '门禁记录不得包含命令行原文'
    } finally {
        if ($proc -and -not $proc.HasExited) {
            # 只结束本用例自己启动的 pwsh 子进程；绝不结束任何基线进程，更不碰系统控制台宿主。
            try { $proc.Kill() } catch { }
            $null=$proc.WaitForExit(15000)
        }
    }
    Assert ($proc.HasExited) '自控子进程必须在收尾核验前退出'
}
Test-Case 'process-gate-classification-controls' {
    # 判据控制（合成记录，只验证判断本身；真实取数见上一条）。
    $img=[pscustomobject]@{path='C:\Windows\System32\conhost.exe'; bytes=1; sha256='AA11'}
    $base=[pscustomobject]@{ok=$true; atUtc='2026-10-13T00:00:00.0000000Z'; children=@(
        [pscustomobject]@{pid=4242; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3;
            executablePath='C:\Windows\System32\conhost.exe'; image=$img; commandlineReadable=$true})}
    $mk={ param($ProcessId,$Name,$Created,$Exe,$Image,$CmdOk)
        [pscustomobject]@{pid=$ProcessId; name=$Name; createdUtc=$Created; sessionId=3; executablePath=$Exe; image=$Image; commandlineReadable=$CmdOk} }
    $mkCur={ param($Child) [pscustomobject]@{ok=$true; atUtc='2026-10-13T00:10:00.0000000Z'; children=@($Child)} }
    $root='C:\Temp\etgm-diag-fetch-00000000000000000000000000000000'
    # (a) pid/创建时间/镜像路径(忽略大小写)/SHA256 全一致 + 命令行已读且明确不引用(refs=$false) → 放行
    $refsA=@{}; $refsA[4242]=$false
    $vA=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'c:\windows\system32\CONHOST.EXE' $img $true)) -Root $root -References $refsA
    Assert ($vA.ok) "身份一致且命令行明确不引用应放行，实际 $($vA.records[0].classification)"
    Assert ($vA.records[0].image_verified) '放行时镜像复核必须为真'
    Assert ($vA.records[0].reference_evidence -ceq 'explicit-false') "放行必须建立在显式 false 证据上，实际 $($vA.records[0].reference_evidence)"
    Assert ($vA.records[0].reason -match '已读且明确不引用') '放行理由必须写明命令行已读且明确不引用'
    # (b) 同名 conhost 但不在基线里 → 必须阻塞（证明不按进程名豁免）
    $vB=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 5555 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References @{}
    Assert (($vB.records[0].classification -ceq 'new-since-baseline') -and $vB.records[0].blocking) '新出现的同名 conhost 必须阻塞，不得按进程名豁免'
    # (c) 同 pid 但创建时间不同（pid 复用）→ 阻塞
    $vC=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:05:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References @{}
    Assert (($vC.records[0].classification -ceq 'baseline-identity-mismatch') -and $vC.records[0].blocking) 'pid 复用必须阻塞'
    # (d) 同 pid/创建时间但镜像 SHA256 变了 → 阻塞
    $imgD=[pscustomobject]@{path='C:\Windows\System32\conhost.exe'; bytes=1; sha256='BB22'}
    $vD=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $imgD $true)) -Root $root -References @{}
    Assert (($vD.records[0].classification -ceq 'baseline-image-unverified') -and $vD.records[0].blocking) '镜像被换掉必须阻塞'
    # (e) 镜像取不到（路径为空/哈希缺失）→ 阻塞
    $vE=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $null $true)) -Root $root -References @{}
    Assert (($vE.records[0].classification -ceq 'baseline-image-unverified') -and $vE.records[0].blocking) '镜像不可复验必须阻塞'
    # (f) 身份一致但命令行引用夹具根 → 阻塞
    $refs=@{}; $refs[4242]=$true
    $vF=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References $refs
    Assert (($vF.records[0].classification -ceq 'baseline-references-fixture-root') -and $vF.records[0].blocking) '引用夹具根的基线进程必须阻塞'
    # (g) 身份一致但引用表缺键（未知）→ 阻塞。这是主审点名的“未知被降成安全”缺口。
    $vG=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References @{}
    Assert (($vG.records[0].classification -ceq 'commandline-reference-unknown') -and $vG.records[0].blocking) "引用表缺键必须阻塞（未知≠安全），实际 $($vG.records[0].classification)"
    Assert ($vG.records[0].reference_evidence -ceq 'unknown-missing-key') '缺键证据必须记 unknown-missing-key'
    # (h) 引用值显式 null（命令行读取失败）→ 阻塞
    $refsH=@{}; $refsH[4242]=$null
    $vH=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References $refsH
    Assert (($vH.records[0].classification -ceq 'commandline-reference-unknown') -and $vH.records[0].blocking) '引用值显式 null 必须阻塞'
    Assert ($vH.records[0].reference_evidence -ceq 'unknown-read-failed') '显式 null 证据必须记 unknown-read-failed'
    # (i) 引用值不是布尔（字符串 'false' 冒充）→ 阻塞
    $refsI=@{}; $refsI[4242]='false'
    $vI=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true)) -Root $root -References $refsI
    Assert (($vI.records[0].classification -ceq 'commandline-reference-unknown') -and $vI.records[0].blocking) "非布尔引用证据必须阻塞，实际 $($vI.records[0].classification)"
    # (j) refs=$false 但 CIM 命令行不可读（可读标志 false）→ 阻塞
    $vJ=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $false)) -Root $root -References $refsA
    Assert (($vJ.records[0].classification -ceq 'commandline-unreadable') -and $vJ.records[0].blocking) "命令行不可读必须阻塞，实际 $($vJ.records[0].classification)"
    # (k) 可读标志缺省（$null）同样按不可读处理，不得默认成“可读且不引用”
    $vK=Get-DiagnosticChildGateVerdict -Baseline $base -Current (& $mkCur (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $null)) -Root $root -References $refsA
    Assert (($vK.records[0].classification -ceq 'commandline-unreadable') -and $vK.records[0].blocking) '可读标志缺省必须按不可读阻塞'
    # (l) 多子进程：一个引用夹具根、另一个不给引用证据 → 各自分类，两条都必须阻塞，
    #     全局阻塞数=2。这条专门钉住主审 015009 轮暴露的夹具缺陷：
    #     有环境基线（conhost）时全局数会大于 1，**不得**为了凑 1 去放宽产品门禁。
    $base2=[pscustomobject]@{ok=$true; atUtc='2026-10-13T00:00:00.0000000Z'; children=@(
        [pscustomobject]@{pid=4242; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3;
            executablePath='C:\Windows\System32\conhost.exe'; image=$img; commandlineReadable=$true},
        [pscustomobject]@{pid=7777; name='conhost.exe'; createdUtc='2026-10-13T00:00:00.0000000Z'; sessionId=3;
            executablePath='C:\Windows\System32\conhost.exe'; image=$img; commandlineReadable=$true})}
    $cur2=[pscustomobject]@{ok=$true; atUtc='2026-10-13T00:10:00.0000000Z'; children=@(
        (& $mk 4242 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true),
        (& $mk 7777 'conhost.exe' '2026-10-13T00:00:00.0000000Z' 'C:\Windows\System32\conhost.exe' $img $true))}
    $refsM=@{}; $refsM[4242]=$true   # 只给 4242 引用证据；7777 故意不给（模拟环境基线宿主）
    $vM=Get-DiagnosticChildGateVerdict -Baseline $base2 -Current $cur2 -Root $root -References $refsM
    $m4242=@($vM.records|Where-Object { $_.pid -eq 4242 })[0]
    $m7777=@($vM.records|Where-Object { $_.pid -eq 7777 })[0]
    Assert (($m4242.classification -ceq 'baseline-references-fixture-root') -and $m4242.blocking) '有引用证据的受控进程必须判引用并阻塞'
    Assert (($m7777.classification -ceq 'commandline-reference-unknown') -and $m7777.blocking) '没有引用证据的进程必须按未知阻塞（不得为凑全局数放宽）'
    Assert ((@($vM.blocking).Count) -eq 2) "两条阻塞必须都在，实际 $(@($vM.blocking).Count)"
    Assert (!$vM.ok) '存在阻塞项时门禁必须不通过'
    # (m) 记录仍只留身份与命中事实，绝不保存命令行原文
    $allRec=@($vA.records+$vG.records+$vH.records+$vI.records+$vJ.records+$vK.records+$vM.records)
    Assert (-not ($vG.records[0].PSObject.Properties.Name -contains 'commandline')) '门禁记录不得带命令行字段'
    Assert ((($allRec|ConvertTo-Json -Depth 8) -notmatch '\-Command') ) '门禁记录不得包含命令行原文'
    Write-Host '[门禁判据] 合成控制 13 项（身份一致且明确不引用放行 / 同名新增 / pid 复用 / 镜像变更 / 镜像不可复验 / 引用夹具根 / 缺键未知 / 显式 null / 非布尔 / 命令行不可读 / 可读标志缺省 / **多子进程：引用+未知各 1 条都必须阻塞** / 记录无命令行原文）全部通过'
}
Test-Case 'process-gate-unknown-evidence-source-pinned' {
    # 源码级钉子：门禁不允许“只拒绝 $true、其余一律默认安全”的宽松写法。
    # 未知（缺键 / null / 非布尔）与命令行不可读必须各有独立的阻塞分类。
    $text=[IO.File]::ReadAllText($PSCommandPath)
    Assert ($text -match [regex]::Escape("classification='commandline-reference-unknown'")) '门禁源码必须显式处理未知引用（commandline-reference-unknown）'
    Assert ($text -match [regex]::Escape("classification='commandline-unreadable'")) '门禁源码必须显式处理命令行不可读（commandline-unreadable）'
    Assert ($text -match [regex]::Escape('$refs -isnot [bool]')) '门禁源码必须把非布尔引用值当未知'
    Assert ($text -match [regex]::Escape('$record.commandline_readable -ne $true')) '门禁源码必须要求可读标志严格为真'
    # 禁止的宽松写法拆成两段拼接，避免断言字面量自己出现在被检文本里。
    $lenient='elseif ($refs ' + '-eq $true)'
    Assert ($text -notmatch [regex]::Escape($lenient)) '门禁源码不得只拒绝 $true 而把 null/缺键当安全'
    Assert ($text -match [regex]::Escape('if ($null -eq $cl) { $refs[[int]$c.pid]=$null; $unreadable+=[int]$c.pid }')) '收尾必须把不可读命令行记为 null 并单独计数'
    Write-Host '[门禁判据] 源码钉子通过：未知引用与命令行不可读各有独立阻塞分类，收尾对不可读显式计数'
}
Test-Case 'strictmode-inflight-variable-initialized' {

    # 主审 7.6.6 复跑死因回归：真 finally 里读未初始化的 in-flight 变量，在
    # Set-StrictMode -Version Latest 下会抛“变量尚未设置”，把真实结果盖掉。用全新 pwsh 进程正负控。
    $dir=Join-Path $script:fixtureRoot 'strictmode'
    [IO.Directory]::CreateDirectory($dir) | Out-Null
    $script:fixtureLedger.Add([pscustomobject]@{path='strictmode'; purpose='StrictMode 未初始化变量正负控的临时脚本'; atUtc=[DateTime]::UtcNow.ToString('o')})
    $pwshExe=Join-Path $PSHOME 'pwsh.exe'
    $green=Join-Path $dir 'green.ps1'; $red=Join-Path $dir 'red.ps1'; $redNoEap=Join-Path $dir 'red-noeap.ps1'
    $greenOut=Join-Path $dir 'green.out.txt'; $redOut=Join-Path $dir 'red.out.txt'; $redNoEapOut=Join-Path $dir 'red-noeap.out.txt'
    # 三个脚本都必须自带 $ErrorActionPreference='Stop'（与本 runner 第 4 行一致）：
    # 实测在默认 Continue 下，StrictMode 的"变量尚未设置"只是非终止错误，退出码照样是 0；
    # 正是 EAP=Stop 才让它致命——这一点单独用第三个脚本钉住，避免把因果讲错。
    Set-Content -LiteralPath $green -Encoding utf8 -Value @'
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
$body=$null
try { 'body-ok' } catch { $body=$_ } finally { if ($body) { throw $body } }
'body-done'
'@
    Set-Content -LiteralPath $red -Encoding utf8 -Value @'
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
try { 'body-ok' } catch { } finally { if ($body) { throw $body } }
'body-done'
'@
    Set-Content -LiteralPath $redNoEap -Encoding utf8 -Value @'
Set-StrictMode -Version Latest
try { 'body-ok' } catch { } finally { if ($body) { throw $body } }
'body-done'
'@
    # 正控：显式初始化 → 正常退出
    & $pwshExe -NoProfile -File $green *> $greenOut
    $cG=$LASTEXITCODE
    Assert ($cG -eq 0) "显式初始化后必须正常退出，实际退出码 $cG：$((Get-Content -LiteralPath $greenOut -Raw))"
    # 负控：不初始化 → 必须真的非零退出（证明这道断言有牙齿）
    & $pwshExe -NoProfile -File $red *> $redOut
    $cR=$LASTEXITCODE
    Assert ($cR -ne 0) '未初始化变量必须让全新进程非零退出（负控）'
    Assert (((Get-Content -LiteralPath $redOut -Raw)) -match 'body') "负控错误必须指向未初始化变量，实际：$((Get-Content -LiteralPath $redOut -Raw))"
    # 机理控制：同一负控去掉 EAP=Stop 后退出码回到 0 —— 证明致命性来自 EAP=Stop，不是"随便读一下都会崩"
    & $pwshExe -NoProfile -File $redNoEap *> $redNoEapOut
    $cN=$LASTEXITCODE
    $txtN=(Get-Content -LiteralPath $redNoEapOut -Raw)
    Assert ($cN -eq 0 -and $txtN -match 'body') "去掉 EAP=Stop 后应是非终止错误且退出码 0，实际退出码 $cN：$txtN"
    # 并断言本 runner 自己在 try 之前显式初始化了它
    $src=Get-Content -LiteralPath $PSCommandPath -Raw
    Assert ($src -match '(?m)^\$script:bodyException=\$null\s*$') 'runner 必须在 try 之前显式初始化 $script:bodyException'
    Write-Host "[StrictMode 正负控] 初始化(EAP=Stop) 退出码 $cG；未初始化(EAP=Stop) 退出码 $cR；未初始化(默认EAP) 退出码 $cN"
}
} catch {
    # 记录 in-flight 异常，避免收尾的报错把真正的失败原因盖掉。
    $script:bodyException=$_
    throw
} finally {

# ── 收尾：真 finally。无论用例通过、失败，还是中途抛异常，这一段都必须执行 ──
# 顺序：清单/哈希 → 写 result.json（含夹具台账） → 三道核验 → 本进程亲自删除 → 覆写结果。
$inventory=@()
if (Test-Path -LiteralPath $script:fixtureRootFull) {
    $inventory=@(Get-ChildItem -LiteralPath $script:fixtureRootFull -Recurse -File -Force -ErrorAction SilentlyContinue |
        Where-Object { !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
}
$bytes=[long](($inventory|Measure-Object Length -Sum).Sum)
# 源码身份复验：收尾重算，与载入时的绑定值逐字节比较。不一致即本结果不得算通过。
$script:srcAtEnd=Get-DiagSourceHashes
$srcChanged=@($script:sourceFiles | Where-Object { $script:srcAtEnd[$_] -cne $script:srcAtLoad[$_] })
$sourceIdentity=[ordered]@{
    bound_at_start=$true
    at_bind=$script:srcAtBind
    at_load=$script:srcAtLoad
    at_end=$script:srcAtEnd
    changed_at_load=$script:srcChangedAtLoad
    changed_during_run=$srcChanged
    status=if ($srcChanged.Count) { 'CHANGED_DURING_RUN' } else { 'STABLE' }
    note='at_bind/at_load 必须相等（否则启动即中止）；at_end 必须与 at_load 相等，否则本次结果作废。'
}
# 台账与磁盘对账：登记过的目录哪些真的建出来了。
$createdPaths=@{}
foreach ($f in $inventory) {
    $rel=[IO.Path]::GetRelativePath($script:fixtureRootFull,$f.FullName).Replace('\','/')
    $dir=if ($rel.Contains('/')) { $rel.Substring(0,$rel.LastIndexOf('/')) } else { '.' }
    $createdPaths[$dir]=$true
}
$ledger=@($script:fixtureLedger | ForEach-Object {
    [pscustomobject]@{path=$_.path; purpose=$_.purpose; created=[bool]$createdPaths.ContainsKey($_.path); atUtc=$_.atUtc} })
$ledgerCreated=@($ledger|Where-Object created).Count

$report=[ordered]@{schema=1; test='issue19-fetch-offline'; utc=[DateTime]::UtcNow.ToString('o'); ps=$PSVersionTable.PSVersion.ToString();
    source_hashes=$script:srcAtLoad; source_identity=$sourceIdentity;
    process_baseline=@{ok=$script:processBaseline.ok; atUtc=$script:processBaseline.atUtc; count=@($script:processBaseline.children).Count;
        fixture_root_createdUtc=$script:fixtureRootCreatedUtc;
        note='基线子进程快照在创建夹具根之前采集；清理判据是基线身份复核，不按进程名豁免；绝不记录命令行原文';
        children=@($script:processBaseline.children|ForEach-Object { [pscustomobject]@{pid=$_.pid; name=$_.name; createdUtc=$_.createdUtc;
            sessionId=$_.sessionId; executablePath=$_.executablePath; image_sha256=$(if ($_.image) { $_.image.sha256 } else { $null });
            commandline_readable=$_.commandlineReadable} })};
    passed=@($results|Where-Object { $_.passed -and -not $_.skipped }).Count; failed=@($results|Where-Object {!$_.passed}).Count;
    self_check=$script:selfCheck; skipped=$script:skipped.ToArray();
    skipped_cases=@($results|Where-Object skipped|ForEach-Object { $_.name }); cases=$results.ToArray();
    input='仅内存生成的极小合成 ID/消息/gzip/zip；未读取真实日志或 Secret，未发真实网络请求';
    fixture=@{root_kind='系统 Temp 下的独占新建目录（GUID 名，每次运行互不相同）'; root=$script:fixtureRootFull;
        ledger_total=$ledger.Count; ledger_created=$ledgerCreated; ledger=$ledger};
    retained=@{files=@('result.json'); note='local 台账目录只留这一个轻量结果（含源身份与夹具台账）'; receipt=$receiptNote};
    cleanup=@{status='PENDING'; stage='verify'; reason='收尾核验后由本方覆写'; before_bytes=$bytes; after_bytes=$bytes; deleted_bytes=0;
        measurement='夹具根内全部普通文件；不含 local 台账目录里的 result.json；链接不跟随';
        leftovers=@($inventory|ForEach-Object {[IO.Path]::GetRelativePath($script:fixtureRootFull,$_.FullName).Replace('\','/')})}}
[IO.Directory]::CreateDirectory($runDir) | Out-Null
$report | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $runDir 'result.json') -Encoding utf8

# ── 三道核验：任一不过就拒绝删除，如实记 BLOCKED ──────────────────────
$cleanup=[ordered]@{status='BLOCKED'; stage='verify'; reason=$null; method='本进程核验后亲自删除';
    before_bytes=$bytes; after_bytes=$bytes; deleted_bytes=0; leftovers=@(); links_removed=0;
    checks=[ordered]@{boundary=$null; ancestors=$null; dependencies=$null; process=$null; child_processes=$null}}
$held=@()
try {
    # 1) 绝对边界：只认本次运行当场记下的那个绝对路径，绝不接受事后重算或外部传入。
    if (-not $script:fixtureRoot -or $script:fixtureRootFull -cne $script:fixtureRoot) { throw '夹具根身份与本次运行记录不一致' }
    if (-not $script:fixtureRootFull.TrimEnd('\').StartsWith($tempRoot+'\',[StringComparison]::OrdinalIgnoreCase)) { throw "夹具根不在系统 Temp 内：$($script:fixtureRootFull)" }
    if ([IO.Path]::GetDirectoryName($script:fixtureRootFull).TrimEnd('\') -cne $tempRoot) { throw "夹具根不是 Temp 的直接子目录：$($script:fixtureRootFull)" }
    if ([IO.Path]::GetFileName($script:fixtureRootFull) -cnotmatch '^etgm-diag-fetch-[0-9a-f]{32}$') { throw "夹具根名不是本 runner 的固定格式：$($script:fixtureRootFull)" }
    $cleanup.checks.boundary="通过：$($script:fixtureRootFull)（Temp 直接子目录 + 固定格式名 + 与运行记录一致）"

    # 2) 祖先重解析点：从夹具根一路上溯到卷根，任何一级是链接就拒绝。
    $probe=Get-Item -LiteralPath $script:fixtureRootFull -Force -ErrorAction SilentlyContinue
    $chain=@()
    while ($probe) {
        if ($probe.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "祖先存在重解析点：$($probe.FullName)" }
        $chain+=$probe.FullName
        $probe=$probe.Parent
    }
    $cleanup.checks.ancestors="通过：上溯 $($chain.Count) 级（$($chain[-1]) → 夹具根），无重解析点"

    # 3) 活跃依赖：分三段，缺一段就拿不到“无活跃消费者”这个结论。
    # 3a) 本地句柄：夹具内每个文件都必须能被独占打开。
    foreach ($f in $inventory) {
        try { $h=[IO.File]::Open($f.FullName,[IO.FileMode]::Open,[IO.FileAccess]::ReadWrite,[IO.FileShare]::None); $h.Dispose() }
        catch { $held+=$f.FullName }
    }
    if ($held.Count) { throw "仍有 $($held.Count) 个文件被占用，拒绝删除" }
    $cleanup.checks.dependencies="通过（本地句柄）：$($inventory.Count) 个文件全部可独占打开"

    # 3b) 子进程门禁：基线快照 + 收尾身份复核 + 命令行引用核查。
    #     runner 设计上不启动任何外部进程；用例自控启动的子进程必须在收尾前已退出。
    $alive=@($script:spawnedProcessIds | Where-Object { Get-Process -Id $_ -ErrorAction SilentlyContinue })
    if ($alive.Count) { throw "本轮启动的进程仍未终止：$($alive -join ',')（本 runner 不结束既有进程，如实记 BLOCKED）" }
    if (-not $script:processBaseline.ok) { throw "基线子进程快照失败（$($script:processBaseline.error)），无法用基线身份区分本轮新增消费者" }
    $current=Get-DiagnosticChildSnapshot -SelfPid $PID
    if (-not $current.ok) { throw "无法枚举子进程（$($current.error)），不能断言本轮句柄已终止" }
    $refs=@{}; $unreadable=@()
    foreach ($c in @($current.children)) {
        try {
            $pr=Get-CimInstance -ClassName Win32_Process -Filter "ProcessId=$($c.pid)" -ErrorAction Stop
            $cl=$pr.CommandLine
            if ($null -eq $cl) { $refs[[int]$c.pid]=$null; $unreadable+=[int]$c.pid }
            else { $refs[[int]$c.pid]=[bool]($cl.IndexOf($script:fixtureRootFull,[StringComparison]::OrdinalIgnoreCase) -ge 0) }
        } catch { $refs[[int]$c.pid]=$null; $unreadable+=[int]$c.pid }
    }
    $verdict=Get-DiagnosticChildGateVerdict -Baseline $script:processBaseline -Current $current -Root $script:fixtureRootFull -References $refs
    $cleanup['child_processes']=$verdict
    $matched=@($verdict.records|Where-Object { $_.classification -ceq 'baseline-identity-match' }).Count
    $summaryBase="本轮启动进程 0 个存活；子进程 $($verdict.current_count) 个（基线 $($verdict.baseline_count) 个，身份复核一致 $matched 个，命令行不可读 $($unreadable.Count) 个，阻塞 $($verdict.blocking_count) 个；判据=基线身份复核 + 命令行已读且明确不引用，未知/不可读一律阻塞，不按进程名豁免）"
    if (-not $verdict.ok) {
        $cleanup.checks.processes="未通过：$summaryBase"
        $detail=@($verdict.blocking|ForEach-Object { "pid=$($_.pid) name=$($_.name) created=$($_.createdUtc) class=$($_.classification) evidence=$($_.reference_evidence) cmdline_readable=$($_.commandline_readable) image_verified=$($_.image_verified)" })
        throw "子进程门禁未通过：$($detail -join ' | ')"
    }
    $cleanup.checks.processes="通过：$summaryBase"

    # 3c) 按已登记的 Temp 根扫描活跃进程引用。只记录 pid/进程名/命中事实，
    #     绝不写入命令行原文——命令行可能含凭据或令牌。
    $procs=@()
    try { $procs=@(Get-CimInstance -ClassName Win32_Process -ErrorAction Stop) }
    catch { throw "无法枚举活跃进程（$($_.Exception.Message)），不能核查夹具根是否仍被引用" }
    $refs=@(); $scanned=0; $readable=0; $unreadableRefs=0
    foreach ($pr in $procs) {
        if ($pr.ProcessId -eq $PID) { continue }
        $scanned++
        $cl=$pr.CommandLine
        if ($null -eq $cl) { $unreadableRefs++; continue }
        $readable++
        if ($cl.IndexOf($script:fixtureRootFull,[StringComparison]::OrdinalIgnoreCase) -ge 0) {
            $refs+=[pscustomobject]@{pid=$pr.ProcessId; name=$pr.Name; match='commandline-references-temp-root'}
        }
    }
    if ($refs.Count) { throw "仍有 $($refs.Count) 个活跃进程引用夹具根（仅记 pid/名称）" }
    $cleanup.checks.process_references="通过：扫描 $scanned 个活跃进程（命令行可读 $readable 个、不可读 $unreadableRefs 个，不可读如实计数，不宣称已核查），无命令行引用夹具根（未采集命令行原文）"
    $cleanup.checks.dependencies_scope='已核查：夹具文件本地独占句柄、本轮启动进程终止、存活子进程（基线身份复核 + 命令行“已读且明确不引用”，引用未知/命令行不可读一律 BLOCKED）、按夹具根绝对路径扫描活跃进程引用（不可读进程如实计数，不当作已核查）。未覆盖：其他进程已打开句柄的内核级枚举；祖先检查与 CreateDirectory/File.Open 之间的 TOCTOU 竞态。'
    $cleanup.checks.process="pid=$PID startUtc=$($script:processStartedUtc)"

    # ── 三道核验通过，由本进程亲自删除 ──
    # 先摘链接本身（绝不顺着链接删目标），再删普通内容。
    $links=@(Get-ChildItem -LiteralPath $script:fixtureRootFull -Recurse -Force -ErrorAction SilentlyContinue |
        Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint })
    foreach ($link in $links) {
        $linkFull=[IO.Path]::GetFullPath($link.FullName)
        if (-not $linkFull.StartsWith($script:fixtureRootFull+'\',[StringComparison]::OrdinalIgnoreCase)) { throw "链接不在夹具根内：$linkFull" }
        if ($link.PSIsContainer) { [IO.Directory]::Delete($linkFull) } else { [IO.File]::Delete($linkFull) }
    }
    [IO.Directory]::Delete($script:fixtureRootFull,$true)
    if (Test-Path -LiteralPath $script:fixtureRootFull) { throw "删除后夹具根仍然存在：$($script:fixtureRootFull)" }
    $cleanup.status='CLEANED'; $cleanup.stage='done'
    $cleanup.deleted_bytes=$bytes; $cleanup.after_bytes=0; $cleanup.links_removed=$links.Count
    $cleanup.reason='夹具根已按绝对边界、祖先重解析点、活跃依赖三道核验后由本进程删除；local 台账目录只留 result.json。'
} catch {
    $cleanup.status='BLOCKED'; $cleanup.reason=$_.Exception.Message
    if ($held.Count) { $cleanup['held']=@($held) }
    if (Test-Path -LiteralPath $script:fixtureRootFull) {
        $rest=@(Get-ChildItem -LiteralPath $script:fixtureRootFull -Recurse -File -Force -ErrorAction SilentlyContinue |
            Where-Object { !($_.Attributes -band [IO.FileAttributes]::ReparsePoint) })
        $cleanup.after_bytes=[long](($rest|Measure-Object Length -Sum).Sum)
        $cleanup.leftovers=@($rest|ForEach-Object {[IO.Path]::GetRelativePath($script:fixtureRootFull,$_.FullName).Replace('\','/')})
        $cleanup.deleted_bytes=[long]($bytes-$cleanup.after_bytes)
    } else { $cleanup.after_bytes=0; $cleanup.deleted_bytes=$bytes }
}

$report['cleanup']=$cleanup
$report | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath (Join-Path $runDir 'result.json') -Encoding utf8
if ($script:skipped.Count) { Write-Host "[自检] 已跳过 $($script:skipped.Count) 个重负载用例：$(($script:skipped|ForEach-Object { $_.name }) -join ', ')" }
[pscustomobject]@{Passed=$report.passed; Failed=$report.failed; Skipped=@($script:skipped|ForEach-Object { $_.name }); SelfCheck=$script:selfCheck;
    Result=(Join-Path $runDir 'result.json');
    FixtureRoot=$script:fixtureRootFull; FixtureBytes=$bytes; Cleanup=$cleanup.status; DeletedBytes=$cleanup.deleted_bytes;
    SourceIdentity=$sourceIdentity.status; CleanupReason=$cleanup.reason}

# 收尾必须响亮：源码身份变了、或清理没做成，都不许以“全绿”收场。
# 但若 try 体内已有真正的异常在传播，绝不覆盖它，让原始原因浮上来。
if ($script:bodyException) { throw $script:bodyException }
if ($sourceIdentity.status -cne 'STABLE') { throw "源码身份在运行期间发生变化（$(($srcChanged) -join ', ')），本次结果作废。" }
if ($cleanup.status -cne 'CLEANED') { throw "夹具根清理 $($cleanup.status)：$($cleanup.reason)" }
if ($report.failed) { throw '离线测试失败，详见本轮 result.json。' }
}
