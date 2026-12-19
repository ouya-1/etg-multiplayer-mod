#requires -Version 7.0
param(
    [ValidateSet('foyer','kickable')][string]$Scenario = 'foyer',
    [Parameter(Mandatory)][string]$CandidateDll,
    [ValidateSet('headless','interactive')][string]$Mode = 'headless',
    [ValidateRange(1,2147483647)][int]$Seed = 892748981,
    [string]$OutDir,
    [ValidateRange(10,3600)][int]$TimeoutSec = 120,
    [switch]$RunCompare,
    [string]$GameTemplate = (Join-Path $PSScriptRoot 'staged\game'),
    [string]$ProbeDll,
    [switch]$Launch,
    [switch]$IsolatedTestAccount
)
$ErrorActionPreference = 'Stop'
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$runner = [IO.Path]::GetFullPath($PSScriptRoot)
$utf8 = [Text.UTF8Encoding]::new($false)
function InRoot([string]$path,[string]$root) {
    $full = [IO.Path]::GetFullPath($path)
    if (!$full.StartsWith($root.TrimEnd('\') + '\',[StringComparison]::OrdinalIgnoreCase)) {
        throw "路径越界：$full"
    }
    for ($item = $full; $item; $item = [IO.Path]::GetDirectoryName($item)) {
        if ((Test-Path -LiteralPath $item) -and ((Get-Item -Force -LiteralPath $item).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "路径含重解析点：$item"
        }
        if ($item -ieq $root) { break }
    }
    $full
}
function Need([string]$path) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少已暂备输入：$path" }
}
function Assert-NoIngress {
    # 产品 UDP 监听可能绑定 Any。不能仅靠客户端连 127.0.0.1 声称外部不可达。
    $links = @(Get-NetAdapter -IncludeHidden -ErrorAction Stop | Where-Object { $_.Status -eq 'Up' })
    $external = @(Get-NetIPAddress -ErrorAction Stop | Where-Object {
        $ip = [IPAddress]::Parse(($_.IPAddress -split '%')[0])
        $connected = $_.InterfaceIndex -in $links.ifIndex
        $connected -and ![IPAddress]::IsLoopback($ip)
    })
    if ($links.Count -ne 0 -or $external.Count) { throw '需要无启用网络适配器的隔离环境；不改防火墙或平台配置。' }
    if (Get-Process -Name steam,steamwebhelper -ErrorAction SilentlyContinue) { throw '检测到 Steam；此离线 runner 不接触现有会话。' }
}
function State($role) {
    $p = Join-Path $role.dir 'driver-state.json'
    if (!(Test-Path -LiteralPath $p -PathType Leaf)) { return $null }
    $file = [IO.File]::Open($p,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete)
    try {
        $reader = [IO.StreamReader]::new($file)
        try { $reader.ReadToEnd() | ConvertFrom-Json }
        finally { $reader.Dispose() }
    } finally { $file.Dispose() }
}
function Compile([string]$target,[string]$source,[string[]]$refs) {
    $cc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    Need $cc
    $oldTemp = $env:TEMP; $oldTmp = $env:TMP
    try {
        $env:TEMP = $env:TMP = $out
        & $cc /nologo /langversion:5 /target:library /optimize+ /codepage:65001 "/out:$target" @($refs | ForEach-Object { "/r:$_" }) $source
        if ($LASTEXITCODE) { throw "C#5 编译失败：$target，退出码 $LASTEXITCODE" }
    } finally { $env:TEMP = $oldTemp; $env:TMP = $oldTmp }
}
if (!$OutDir) { $OutDir = Join-Path $runner ('duo-' + [Guid]::NewGuid().ToString('N')) }
$out = InRoot $OutDir $runner
if (Test-Path -LiteralPath $out) { throw 'OutDir 必须是不存在的独占目录。' }
[void][IO.Directory]::CreateDirectory($out)
[IO.File]::WriteAllText((Join-Path $out 'lab-owned.txt'),$out,$utf8)
$clock = [Diagnostics.Stopwatch]::StartNew()
$roles = [ordered]@{}
foreach ($name in 'host','client') {
    $dir = Join-Path $out $name
    $roles[$name] = [ordered]@{
        dir=$dir; pid=$null; exitCode=$null; process=$null; forcedExit=$false
        eventsFile=(Join-Path $dir 'events.ndjson'); logFile=(Join-Path $dir 'unity.log')
    }
}
$result = [ordered]@{
    scenario=$Scenario; mode=$Mode; candidateDll=$CandidateDll; seed=$Seed
    startedUtc=[DateTime]::UtcNow.ToString('o'); endedUtc=$null; elapsedMs=0
    roles=$null; residualEtgCount=$null; status='blocked'; error=$null
}
$failure = $null
try {
    if (!$IsWindows) { throw '仅支持验证过的 Windows ETG 启动契约。' }
    $candidate = InRoot $CandidateDll $repo; Need $candidate
    $result.candidateDll = $candidate
    $template = InRoot $GameTemplate $runner
    Need (Join-Path $template 'EtG.exe')
    Need (Join-Path $template 'winhttp.dll')
    Need (Join-Path $template 'doorstop_config.ini')
    $settings = Get-Content -LiteralPath (Join-Path $template 'doorstop_config.ini') -Raw
    if ($settings -notmatch '(?im)^\s*enabled\s*=\s*true\s*$' -or
        $settings -notmatch '(?im)^\s*target_assembly\s*=\s*"?BepInEx[\\/]core[\\/]BepInEx\.Preloader\.dll"?\s*$') {
        throw 'Doorstop 必须启用且只加载模板内的 BepInEx.Preloader。'
    }
    $items = @(Get-ChildItem -LiteralPath $template -Recurse -Force)
    if (@($items | Where-Object {
        ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        (!$_.PSIsContainer -and $_.FullName.Substring($template.Length) -match '^(?i)\\(save(?:-legacy)?|BepInEx\\(?:plugins|patchers|config))\\')
    }).Count) { throw '模板包含链接、已有存档、插件、补丁器或配置。' }
    $managed = Join-Path $template 'EtG_Data\Managed'
    $core = Join-Path $template 'BepInEx\core'
    $refs = @((Join-Path $core 'BepInEx.dll'), $candidate)
    $refs += @('Assembly-CSharp','Assembly-CSharp-firstpass','UnityEngine','UnityEngine.CoreModule' | ForEach-Object { Join-Path $managed "$_.dll" })
    $cecil = Join-Path $core 'Mono.Cecil.dll'
    foreach ($ref in ($refs + @($cecil))) { Need $ref }
    if ($ProbeDll) { $ProbeDll = InRoot $ProbeDll $repo; Need $ProbeDll }
    $driver = Join-Path $out 'DriverPlugin.dll'
    $patcher = Join-Path $out 'ProbeSaveIsolationPatcher.dll'
    Compile $driver (Join-Path $runner 'DriverPlugin.cs') $refs
    Compile $patcher (Join-Path $repo 'etg-test-lab\probes\ProbeSaveIsolationPatcher.cs') @($cecil)
    if (!$Launch) { $result.status='compile_only'; return }
    if (!$IsolatedTestAccount) { throw '实际运行仅限隔离测试账户；需要明确指定 -IsolatedTestAccount。' }
    Assert-NoIngress
    if ($Mode -eq 'interactive') {
        if (![Environment]::UserInteractive -or [Diagnostics.Process]::GetCurrentProcess().SessionId -eq 0) {
            throw 'DX11 需要已登录可交互桌面，不能在 Session 0 运行。'
        }
        Add-Type -AssemblyName System.Windows.Forms
        if (![Windows.Forms.Screen]::PrimaryScreen) { throw '没有交互显示器。' }
    }
    $port = 18177
    if (Get-NetUDPEndpoint -LocalPort $port -ErrorAction SilentlyContinue) { throw "端口 $port 已占用。" }
    foreach ($name in 'host','client') {
        $r = $roles[$name]
        Copy-Item -LiteralPath $template -Destination $r.dir -Recurse
        Need (Join-Path $r.dir 'EtG.exe')
        foreach ($relative in 'BepInEx\plugins','BepInEx\patchers','save','save-legacy') {
            [void][IO.Directory]::CreateDirectory((Join-Path $r.dir $relative))
        }
        [IO.File]::WriteAllText((Join-Path $r.dir 'generation-probe-owned.txt'),$out,$utf8)
        Copy-Item -LiteralPath $candidate -Destination (Join-Path $r.dir 'BepInEx\plugins\EtgMultiplayerMod.dll')
        Copy-Item -LiteralPath $driver -Destination (Join-Path $r.dir 'BepInEx\plugins\DriverPlugin.dll')
        Copy-Item -LiteralPath $patcher -Destination (Join-Path $r.dir 'BepInEx\patchers\ProbeSaveIsolationPatcher.dll')
        if ($ProbeDll) { Copy-Item -LiteralPath $ProbeDll -Destination (Join-Path $r.dir 'BepInEx\plugins\ProbePlugin.dll') }
    }
    function Start-Role([string]$name) {
        Assert-NoIngress
        $r = $roles[$name]
        $start = [Diagnostics.ProcessStartInfo]::new((Join-Path $r.dir 'EtG.exe'))
        $start.UseShellExecute = $false; $start.WorkingDirectory = $r.dir
        foreach ($e in @($start.Environment.Keys)) {
            if ($e -match '^(DOORSTOP|BEPINEX|ETG_LAB)_') { [void]$start.Environment.Remove($e) }
        }
        $envs = @{
            ROLE=$name; SCENARIO=$Scenario; OUT_DIR=$r.dir; EVENTS_FILE=$r.eventsFile
            DRIVER_STATE_FILE=(Join-Path $r.dir 'driver-state.json'); SEED=$Seed; TIMEOUT_SEC=$TimeoutSec
        }
        foreach ($e in $envs.Keys) { $start.Environment["ETG_LAB_$e"] = [string]$envs[$e] }
        $args = @('-logFile',$r.logFile,'-etgm-client-id',[Guid]::NewGuid().ToString(),
            '-etgm-listen',$(if ($name -eq 'host') { "$port" } else { "$($port+1)" }))
        if ($Mode -eq 'headless') { $args += @('-batchmode','-nographics') }
        else { $args += @('-force-d3d11','-screen-fullscreen','0','-screen-width','960','-screen-height','540') }
        if ($name -eq 'host') { $args += '-etgm-autohost' }
        else { $args += @('-etgm-connect',"127.0.0.1:$port") }
        foreach ($arg in $args) { $start.ArgumentList.Add($arg) }
        $r.process = [Diagnostics.Process]::Start($start)
        $r.pid = $r.process.Id
        $null = $r.process.Handle
    }
    $deadline = $clock.Elapsed.TotalSeconds + $TimeoutSec
    Start-Role host
    $result.status = 'running'
    while ($true) {
        if ($clock.Elapsed.TotalSeconds -gt $deadline) { throw '主机就绪超时。' }
        if ($roles.host.process.HasExited) { throw '主机在就绪前退出。' }
        $s = State $roles.host
        if ($s.stage -eq 'scenario_failed') { throw "主机：$($s.detail)" }
        if ($s.ready -and @(Get-NetUDPEndpoint -LocalPort $port -OwningProcess $roles.host.pid -ErrorAction SilentlyContinue).Count) { break }
        Start-Sleep -Milliseconds 200
    }
    Start-Role client
    $nextIngress = 0
    while ($true) {
        if ($clock.Elapsed.TotalSeconds -gt $deadline) { throw '双端场景超时。' }
        if ($clock.Elapsed.TotalSeconds -ge $nextIngress) { Assert-NoIngress; $nextIngress = $clock.Elapsed.TotalSeconds + 2 }
        $done = 0
        foreach ($name in 'host','client') {
            $r = $roles[$name]; $s = State $r
            if ($s.stage -eq 'scenario_failed') { throw "$name：$($s.detail)" }
            if ($s.stage -eq 'scenario_done') { $done++ }
            elseif ($r.process.HasExited) { throw "$name 在场景完成前退出。" }
        }
        if ($done -eq 2) { break }
        Start-Sleep -Milliseconds 200
    }
    $result.status = 'scenario_done'
} catch {
    $failure = $_
    $result.error = $_.Exception.Message
    if ($result.status -eq 'running') { $result.status = 'failed' }
} finally {
    $owned = @($roles.Values | Where-Object { $null -ne $_.process })
    foreach ($r in $owned) {
        try {
            if ($result.status -eq 'scenario_done' -and !$r.process.HasExited) { [void]$r.process.WaitForExit(4000) }
            if (!$r.process.HasExited) {
                if ($r.process.CloseMainWindow()) { [void]$r.process.WaitForExit(2500) }
                if (!$r.process.HasExited) {
                    $r.process.Kill($true)
                    $r.forcedExit = $result.status -eq 'scenario_done'
                    [void]$r.process.WaitForExit(5000)
                }
            }
            if ($r.process.HasExited) { $r.exitCode = $r.process.ExitCode }
        } catch { Write-Warning $_.Exception.Message }
    }
    if ($owned.Count) { $result.residualEtgCount = @($owned | Where-Object { !$_.process.HasExited }).Count }
    if ($result.status -eq 'scenario_done' -and @($owned | Where-Object { $_.exitCode -ne 0 -and !$_.forcedExit }).Count) {
        $result.status='failed'; $result.error='场景标记齐全，但至少一个进程非正常退出。'
    }
    $result.roles = [ordered]@{}
    foreach ($name in 'host','client') {
        $r = $roles[$name]
        $result.roles[$name] = [ordered]@{ pid=$r.pid; exitCode=$r.exitCode; forcedExit=$r.forcedExit
            eventsFile=$r.eventsFile; logFile=$r.logFile }
        if ($r.process) { $r.process.Dispose() }
    }
    $result.endedUtc=[DateTime]::UtcNow.ToString('o')
    $result.elapsedMs=$clock.ElapsedMilliseconds
    if ($result.residualEtgCount) { $result.status='blocked'; $result.error='仍有本轮拥有的 ETG 进程。' }
    [IO.File]::WriteAllText((Join-Path $out 'run.json'),($result | ConvertTo-Json -Depth 8),$utf8)
}
if ($failure) { throw $failure }
if ($result.error) { throw $result.error }
if ($RunCompare) {
    $compare = Join-Path $repo 'etg-test-lab\compare\compare_run.py'
    Need $compare
    & (Get-Command python.exe -CommandType Application -ErrorAction Stop).Source -B $compare --run-dir $out --scenario $Scenario --out (Join-Path $out 'result.json')
    if ($LASTEXITCODE) { throw "比较器退出码 $LASTEXITCODE" }
}
