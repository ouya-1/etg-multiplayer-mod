#requires -Version 7.0
# 真网络适配器；只有入口明确 -AllowNetwork 才创建并调用。没有自动重试/列群/上传端接口。
function Resolve-DiagnosticGitExecutable {
    # 只在绝对路径候选中选择已存在的 .exe；不用裸名，避免 CreateProcess 先搜当前目录。
    param([string[]]$Candidates)
    foreach ($candidate in $Candidates) {
        if ([string]::IsNullOrWhiteSpace($candidate)) { continue }
        if (![IO.Path]::IsPathRooted($candidate)) { continue }
        if (!$candidate.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) { continue }
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return [IO.Path]::GetFullPath($candidate) }
    }
    throw 'DIAG_CREDENTIAL_UNAVAILABLE'
}
function New-DiagnosticCredentialStartInfo {
    # -GitExecutable / -CredentialTimeoutMs 是仅供离线测试使用的窄注入接缝，默认 $null => 行为与
    # 既有实现逐字节一致（仍走 Get-Command 探测 + 绝对路径 .exe 候选 + 固定 10000ms）。
    #
    # 关于 -GitExecutable 的诚实边界，不做任何"命令行用户够不到"的软化声明：
    #   * 这是普通 PS 函数，任何能调用它的代码都能传入这个参数；
    #   * 该参数只做"是否绝对路径 + 是否 .exe 结尾 + 是否存在"三项检查，
    #     这三项都不构成"可执行文件可信来源"的证明——同路径文件随时可被替换，
    #     存在性检查也无法证明内容、签名或发布者；
    #   * 因此它不是安全边界，只是让测试能把凭据子进程指向本轮源绑定生成的合成假 git，
    #     从而离线覆盖"子进程失败"这一面，而不必触碰真实 git / credential helper / manager。
    #   * 生产入口（fetch_diagnostic_log.ps1 的 CLI/环境/包字段）没有任何一条路径映射到它。
    param([string]$GitExecutable, [int]$CredentialTimeoutMs = 0)
    # 0 表示"未指定"，走既有固定 10000ms；非 0 才校验正数上限。
    # 不能写成 -lt 1 就拒绝：不传参时 [int] 默认值恰为 0，那会把默认调用一并打死，
    # 使生产取凭据路径彻底不可用（本轮实测踩到过）。
    if ($CredentialTimeoutMs -ne 0 -and ($CredentialTimeoutMs -lt 1 -or $CredentialTimeoutMs -gt 60000)) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
    $psi=[Diagnostics.ProcessStartInfo]::new()
    if ($GitExecutable) {
        if (![IO.Path]::IsPathRooted($GitExecutable)) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        if (!$GitExecutable.EndsWith('.exe', [StringComparison]::OrdinalIgnoreCase)) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        if (!(Test-Path -LiteralPath $GitExecutable -PathType Leaf)) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        $psi.FileName=[IO.Path]::GetFullPath($GitExecutable)
    } else {
        $candidates=[Collections.Generic.List[string]]::new()
        $found=Get-Command git.exe -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($found) { $candidates.Add([string]$found.Source) }
        foreach ($base in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:LOCALAPPDATA)) {
            if ($base) { $candidates.Add((Join-Path $base 'Git\cmd\git.exe')) }
        }
        $psi.FileName=Resolve-DiagnosticGitExecutable -Candidates $candidates
    }
    $psi.UseShellExecute=$false; $psi.CreateNoWindow=$true
    $psi.RedirectStandardInput=$true; $psi.RedirectStandardOutput=$true; $psi.RedirectStandardError=$true
    # 不采用仓库可配置的 shell credential helper；限定已安装的用户级 Git Credential Manager。
    foreach ($arg in @('-c','credential.helper=','-c','credential.helper=manager','credential','fill')) { $psi.ArgumentList.Add($arg) }
    $psi.WorkingDirectory=[Environment]::GetFolderPath('UserProfile')
    $psi.Environment['GIT_TERMINAL_PROMPT']='0'; $psi.Environment['GCM_INTERACTIVE']='never'
    $psi.Environment['GCM_CREDENTIAL_STORE']='wincred'; $psi.Environment['GCM_PROVIDER']='generic'
    # 去掉可落盘跟踪开关，以及可由外部环境注入的 git 配置/凭据助手开关。
    foreach ($name in @('GIT_CONFIG_PARAMETERS','GIT_CONFIG_COUNT','GIT_ASKPASS','SSH_ASKPASS')) { $psi.Environment.Remove($name) | Out-Null }
    foreach ($name in @($psi.Environment.Keys)) {
        if ($name -like 'GIT_TRACE*' -or $name -like 'GCM_TRACE*' -or $name -eq 'GIT_CURL_VERBOSE' -or
            $name -like 'GIT_CONFIG_KEY_*' -or $name -like 'GIT_CONFIG_VALUE_*') { $psi.Environment.Remove($name) | Out-Null }
    }
    return $psi
}

function Get-DiagnosticAppBSecret {
    # 同 New-DiagnosticCredentialStartInfo：这两个参数是离线测试专用接缝，默认 $null 等价原行为。
    # 任何调用者只要能调用本函数就能传参——不声称调用方受限；其安全意义仅在于
    # "让失败面可离线复现"，而不是"生产不可能被指向假 git"。
    param([string]$GitExecutable, [int]$CredentialTimeoutMs)
    $psi=New-DiagnosticCredentialStartInfo -GitExecutable $GitExecutable -CredentialTimeoutMs $CredentialTimeoutMs
    $timeout=if ($CredentialTimeoutMs -gt 0) { $CredentialTimeoutMs } else { 10000 }
    $p=[Diagnostics.Process]::new(); $p.StartInfo=$psi; $lines=$null; $secret=$null
    try {
        if (!$p.Start()) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        $stdout=$p.StandardOutput.ReadToEndAsync(); $stderr=$p.StandardError.ReadToEndAsync()
        $p.StandardInput.Write("protocol=https`nhost=etg-diag-log`nusername=app-b`n`n"); $p.StandardInput.Close()
        if (!$p.WaitForExit($timeout)) { $p.Kill($true); throw 'DIAG_CREDENTIAL_TIMEOUT' }
        if ($p.ExitCode -ne 0) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        $lines=$stdout.GetAwaiter().GetResult()
        foreach ($line in ($lines -split "`n")) {
            if ($line.StartsWith('password=')) { $secret=$line.Substring(9).TrimEnd("`r") }
        }
        if ([string]::IsNullOrWhiteSpace($secret)) { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
        return $secret
    } catch { throw 'DIAG_CREDENTIAL_UNAVAILABLE' }
    finally { $lines=$null; $secret=$null; $stdout=$null; $stderr=$null; $p.Dispose() }
}

function Read-DiagnosticResponseBytes($Response, [int]$Limit, [Threading.CancellationToken]$Token) {
    $declared=$Response.Content.Headers.ContentLength
    if ($null -ne $declared -and ($declared -lt 0 -or $declared -gt $Limit)) { throw 'DIAG_RESPONSE_LIMIT' }
    $inputStream=$Response.Content.ReadAsStreamAsync().GetAwaiter().GetResult()
    $output=[IO.MemoryStream]::new(); $buffer=[byte[]]::new(8192)
    try {
        while (($n=$inputStream.ReadAsync($buffer,0,$buffer.Length,$Token).GetAwaiter().GetResult()) -gt 0) {
            if ($output.Length + $n -gt $Limit) { throw 'DIAG_RESPONSE_LIMIT' }
            $output.Write($buffer,0,$n)
        }
        if ($null -ne $declared -and $output.Length -ne $declared) { throw 'DIAG_RESPONSE_TRUNCATED' }
        return ,$output.ToArray()
    } finally { $inputStream.Dispose(); $output.Dispose() }
}

function New-DiagnosticFeishuTransport {
    param(
        # 仅离线测试使用内存 handler/合成凭据闭包；生产入口不暴露这两个参数。
        [Net.Http.HttpClient]$HttpClient,
        [scriptblock]$CredentialProvider
    )
    if (!$HttpClient) {
        $handler=[Net.Http.HttpClientHandler]::new()
        $handler.AllowAutoRedirect=$false; $handler.UseCookies=$false
        $handler.AutomaticDecompression=[Net.DecompressionMethods]::None
        # 保留系统证书校验；不安装信任所有证书回调。
        $HttpClient=[Net.Http.HttpClient]::new($handler)
    }
    $HttpClient.Timeout=[TimeSpan]::FromSeconds(30)
    if (!$CredentialProvider) { $CredentialProvider={ Get-DiagnosticAppBSecret } }
    $state=@{ Client=$HttpClient; CredentialProvider=$CredentialProvider; Token=$null; Disposed=$false }
    $invoke={
        param([string]$Operation, [hashtable]$Arguments, [Threading.CancellationToken]$CancellationToken)
        # Dispose 幂等：重复释放不得抛 .NET 原始异常，也不得重复释放已释放的 HttpClient。
        if ($Operation -eq 'Dispose') {
            if ($state.Disposed) { return }
            $state.Disposed=$true
            $state.Token=$null; $state.CredentialProvider=$null
            try { $state.Client.Dispose() } finally { $state.Client=$null }
            return
        }
        # 释放后调用给稳定契约码，绝不泄露 .NET ObjectDisposedException 原文。
        if ($state.Disposed) { throw 'DIAG_TRANSPORT_DISPOSED' }
        $request=$null; $response=$null; $secret=$null; $body=$null
        $timeout=[Threading.CancellationTokenSource]::CreateLinkedTokenSource($CancellationToken)
        $timeout.CancelAfter(30000)
        try {
            $method='GET'; $path=$null; $limit=65536
            switch -Exact ($Operation) {
                'Authenticate' {
                    $secret=& $state.CredentialProvider
                    $body=ConvertTo-Json -Compress @{app_id='cli_aa463163fb395d25'; app_secret=$secret}
                    $method='POST'; $path='auth/v3/tenant_access_token/internal'
                }
                'Message' { $path='im/v1/messages/' + $Arguments.Id }
                'Download' { $path='im/v1/messages/' + $Arguments.Id + '/resources/' + $Arguments.FileKey + '?type=file'; $limit=$Arguments.Limit }
                'Recall' { $path='im/v1/messages/' + $Arguments.Id; $method='DELETE' }
                default { throw 'DIAG_TRANSPORT_OPERATION' }
            }
            # 适配器自身也验证参数；核心之外的调用不能借此访问任意 URL。
            if ($Operation -ne 'Authenticate') {
                $parsed=ConvertFrom-DiagnosticId $Arguments.Id
                if ($parsed.MessageId -cne $Arguments.Id -or !$state.Token) { throw 'DIAG_TRANSPORT_ARGUMENT' }
            }
            if ($Operation -eq 'Download' -and ($Arguments.FileKey -cnotmatch '\Afile_[A-Za-z0-9_-]{1,200}\z' -or $limit -lt 1 -or $limit -gt 31457280)) { throw 'DIAG_TRANSPORT_ARGUMENT' }
            $request=[Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($method), 'https://open.feishu.cn/open-apis/' + $path)
            if ($Operation -eq 'Authenticate') {
                $request.Content=[Net.Http.ByteArrayContent]::new([Text.Encoding]::UTF8.GetBytes($body))
                $request.Content.Headers.ContentType=[Net.Http.Headers.MediaTypeHeaderValue]::Parse('application/json; charset=utf-8')
            } else { $request.Headers.Authorization=[Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer',$state.Token) }
            $response=$state.Client.SendAsync($request,[Net.Http.HttpCompletionOption]::ResponseHeadersRead,$timeout.Token).GetAwaiter().GetResult()
            $http=[int]$response.StatusCode
            if ($http -ne 200) {
                # 不读取/打印可能带敏感内容的 HTTP 错误正文。业务码仅处理正常 JSON 响应。
                return [pscustomobject]@{ Http=$http; Code=$null; Data=$null; Bytes=$null }
            }
            [byte[]]$bytes=Read-DiagnosticResponseBytes $response $limit $timeout.Token
            if ($Operation -eq 'Download') { return [pscustomobject]@{Http=$http; Code=$null; Data=$null; Bytes=$bytes} }
            $json=ConvertFrom-DiagnosticJson $bytes -TrustedPlatformResponse
            if (!$json.Contains('code') -or ($json.code -isnot [int] -and $json.code -isnot [long])) { throw 'DIAG_API_SCHEMA' }
            if ($Operation -eq 'Authenticate' -and $json.code -eq 0) {
                if ($json.tenant_access_token -isnot [string] -or $json.tenant_access_token.Length -lt 1 -or $json.tenant_access_token.Length -gt 4096) { throw 'DIAG_AUTH_SCHEMA' }
                $state.Token=$json.tenant_access_token
            }
            return [pscustomobject]@{Http=$http; Code=$json.code; Data=$(if ($Operation -eq 'Message' -and $json.Contains('data')) {$json.data} else {$null}); Bytes=$null}
        } catch {
            # 契约/校验类稳定码必须原样上抛（否则核心只能看到统一的 DIAG_TRANSPORT_FAILED，
            # 无法区分“传输坏了”与“平台响应超结构上限/不合约”），其余一律降级为传输失败。
            $code=$null; $exception=$_.Exception
            if ($exception.Message -ceq 'DIAG_TRANSPORT_DISPOSED') { throw 'DIAG_TRANSPORT_DISPOSED' }
            # Dispose 与在途请求并发时，.NET 抛的是 ObjectDisposedException（消息随类型/资源而异），
            # 不按类型识别就会被降级成 DIAG_TRANSPORT_FAILED，把"已释放"误报成"网络坏了"。
            # 沿 InnerException 链做类型判定，命中即按释放语义上抛。
            $probe=$exception
            while ($null -ne $probe) {
                if ($probe -is [ObjectDisposedException]) { throw 'DIAG_TRANSPORT_DISPOSED' }
                $probe=$probe.InnerException
            }
            # C# 侧结构/解析校验用 .NET 原生异常类型上抛，消息是英文 .NET 文本、不含 DIAG_ 前缀
            # （实测深度超限抛 JsonReaderException："The maximum configured depth of 24 has been
            # exceeded..."）。只按消息匹配会把它降级成传输失败，抹掉"响应超结构上限"这一类别。
            # 因此按类型映射成稳定码；这一映射与核心侧白名单里的同名码必须一致。
            $probe=$exception
            while ($null -ne $probe) {
                if ($probe -is [Text.Json.JsonException]) { $code='DIAG_JSON_STRUCTURE_LIMIT'; break }
                if ($probe -is [IO.InvalidDataException] -and $probe.Message -cmatch '\ADIAG_[A-Z0-9_]+\z') { $code=$probe.Message; break }
                if ($probe -is [IO.InvalidDataException]) { $code='DIAG_JSON_PARSE'; break }
                $probe=$probe.InnerException
            }
            if (-not $code) {
                while ($null -ne $exception) {
                    if ($exception.Message -cmatch '\ADIAG_[A-Z0-9_]+\z' -and $exception.Message -cnotin @('DIAG_TRANSPORT_FAILED','DIAG_CREDENTIAL_UNAVAILABLE','DIAG_CREDENTIAL_TIMEOUT')) { $code=$exception.Message; break }
                    $exception=$exception.InnerException
                }
            }
            throw ($(if ($code) { $code } else { 'DIAG_TRANSPORT_FAILED' }))
        }
        finally {
            if ($response) { $response.Dispose() }; if ($request) { $request.Dispose() }
            $timeout.Dispose(); $secret=$null; $body=$null; $json=$null; $bytes=$null
        }
    }.GetNewClosure()
    # GetNewClosure 的动态模块不会继承调用脚本的函数作用域；绑定本适配器的私有依赖，
    # 保证经入口脚本调用与测试调用一致，不依赖用户全局会话中恰好已有函数。
    $definitions=@{}
    foreach ($name in @('New-DiagnosticCredentialStartInfo','Resolve-DiagnosticGitExecutable','Get-DiagnosticAppBSecret','Read-DiagnosticResponseBytes','ConvertFrom-DiagnosticId','ConvertFrom-DiagnosticJson','Initialize-DiagnosticDecoder')) {
        $definitions[$name]=(Get-Command $name -CommandType Function).ScriptBlock.ToString()
    }
    & $invoke.Module { param($defs)
        foreach ($name in $defs.Keys) { Set-Item -Path ("Function:script:"+$name) -Value ([scriptblock]::Create($defs[$name])) }
    } $definitions
    return $invoke
}
