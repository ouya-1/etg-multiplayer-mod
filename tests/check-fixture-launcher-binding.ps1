#Requires -Version 7.0
param(
    [string]$Root = (Join-Path $PSScriptRoot 'fixtures'),
    [string[]]$Only = @()
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

$targetsRoot = $Root
$targets = @(
    [pscustomobject]@{ name = 'template'; path = 'boss-presentation-template/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'beholster'; path = 'boss-presentation-beholster-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'bulletking'; path = 'boss-presentation-bulletking-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'dragun'; path = 'boss-presentation-dragun-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'gorgun'; path = 'boss-presentation-gorgun-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'ammoconda'; path = 'boss-presentation-ammoconda-room/run.ps1'; preflight = $false },
    [pscustomobject]@{ name = 'gull'; path = 'boss-presentation-gull-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'highpriest'; path = 'boss-presentation-highpriest-room/run.ps1'; preflight = $true },
    [pscustomobject]@{ name = 'treadnaught'; path = 'boss-presentation-treadnaught-room/run.ps1'; preflight = $true }
)
if ($Only.Count -gt 0) { $targets = @($targets | Where-Object { $Only -contains $_.name }) }
if ($targets.Count -eq 0) { throw 'No wrappers selected' }

function Get-Keys([string]$Body) {
    $keys = [Collections.Generic.List[string]]::new()
    foreach ($part in ($Body -split '[\r\n;]')) {
        if ($part -match '([A-Za-z_][A-Za-z0-9_]*)\s*=') { $keys.Add($Matches[1]) }
    }
    return $keys
}

$assertions = [Collections.Generic.List[object]]::new()
# 失败信息必须三点可定位（fixture / key / wrapper）——GO-82b 之所以要人肉翻代码，
# 就因为原信息只说「缺了个东西」。见 docs/current/prereg-hard-rules.md R12。
function Add-Assertion([string]$Token, [string]$Source, [bool]$Actual, [string]$Key = '', [string]$Wrapper = '') {
    $row = [ordered]@{ token = $Token; kind = 'boolean'; expect = $true; actual = $Actual; source = $Source }
    if ($Key) { $row.key = $Key; $row.fixture = [string]$row.source.Split('/')[0] }
    if ($Wrapper) { $row.wrapper = $Wrapper }
    if (-not $Actual -and $Key) {
        $row.message = ('argv:' + $Key + '-missing fixture=' + [string]$row.fixture + ' key=' + $Key + ' wrapper=' + $Wrapper)
    }
    $assertions.Add($row)
}

foreach ($target in $targets) {
    $path = Join-Path $Root $target.path
    $source = $target.path
    $upper = $target.name.ToUpperInvariant()
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        Add-Assertion ('WRAPPER_{0}_RUN_PS1_PRESENT' -f $upper) $source $false
        continue
    }
    $text = Get-Content -LiteralPath $path -Raw
    $paramMatch = [regex]::Match($text, '(?ms)^param\((?<body>.*?)^\)')
    $argumentsMatch = [regex]::Match($text, '(?ms)^\$arguments\s*=\s*\[ordered\]@\{(?<body>.*?)^\}')
    if (-not $paramMatch.Success -or -not $argumentsMatch.Success) {
        Add-Assertion ('WRAPPER_{0}_PARAM_AND_ARGUMENTS_PRESENT' -f $upper) $source $false
        continue
    }
    $paramNames = @([regex]::Matches($paramMatch.Groups['body'].Value, '\$([A-Za-z_][A-Za-z0-9_]*)') | ForEach-Object { $_.Groups[1].Value })
    $argumentKeys = Get-Keys $argumentsMatch.Groups['body'].Value
    Add-Assertion ('WRAPPER_{0}_PARAM_HAS_ROUTE_PLAN' -f $upper) $source ($paramNames -contains 'RoutePlan') 'RoutePlan' $path
    Add-Assertion ('WRAPPER_{0}_ARGUMENTS_HAS_ROUTE_PLAN' -f $upper) $source ($argumentKeys -contains 'RoutePlan') 'RoutePlan' $path
    $argvBodies = @([regex]::Matches($text, '(?m)-Argv\s+@\((?<body>[^\r\n]*)\)') | ForEach-Object { $_.Groups['body'].Value })
    $argvLines = @(($text -split '\r?\n') | Where-Object { $_ -match '\$precheckArgv\s*\+?=' })
    $flags = @([regex]::Matches(($argvBodies + $argvLines -join [Environment]::NewLine), "'(-[A-Za-z][A-Za-z0-9]*)'") | ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)
    # Per-target exception map (was a single global list): only **gull** declares HostSaveDirectory for argv
    # parity without forwarding it; its behaviour is unchanged, byte for byte. Every other target — bulletking
    # included, which now forwards Seed / PinBossRoom / HostSaveDirectory / ClientSaveDirectory — must list
    # each declared flag in -Argv, so the equality below catches a silently dropped key (R10).
    $notForwardedByTarget = @{ gull = @('HostSaveDirectory') }
    $notForwarded = if ($notForwardedByTarget.ContainsKey($target.name)) { @($notForwardedByTarget[$target.name]) } else { @() }
    $expectedFlags = @($paramNames | Where-Object { $notForwarded -notcontains $_ } | ForEach-Object { '-' + $_ } | Sort-Object)
    $actualFlags = @($flags | Sort-Object)
    Add-Assertion ('WRAPPER_{0}_ARGV_FLAG_SET_EQ_EXPECTED' -f $upper) $source (($actualFlags -join '|') -eq ($expectedFlags -join '|'))
    $missingFlags = @($flags | Where-Object { $paramNames -notcontains $_.TrimStart('-') } | Select-Object -Unique)
    Add-Assertion ('WRAPPER_{0}_ARGV_FLAGS_DECLARED_IN_PARAM' -f $upper) $source ($missingFlags.Count -eq 0) $($missingFlags -join ',') $path
    # 参数化变异负控的被测对象：声明集与 -Argv 集的差集；差集非空时给出三点 message（哪个夹具、哪个键、哪个文件）。
    $flagDelta = @(($expectedFlags | Where-Object { $actualFlags -notcontains $_ }) + ($actualFlags | Where-Object { $expectedFlags -notcontains $_ }) | Select-Object -Unique)
    Add-Assertion ('WRAPPER_{0}_ARGV_FLAG_DELTA_EMPTY' -f $upper) $source ($flagDelta.Count -eq 0) (($flagDelta | ForEach-Object { $_.TrimStart('-') }) -join ',') $path
    # 声明了就要传：夹具声明了 seed / pinBossRoom 的 target，wrapper 必须真的把值绑进 $arguments
    # （字面键 Seed = ...，或 $arguments.Seed = ... 赋值）。仅当 wrapper 也声明了同名参数时才要求，
    # 其余 target 记 SKIP（actual=true，token 带 _SKIP 后缀），不伪装成通过。
    $fixturePath = Join-Path (Split-Path -Parent (Join-Path $targetsRoot $target.path)) 'fixture.json'
    $fixtureCfg = if (Test-Path -LiteralPath $fixturePath) { Get-Content -LiteralPath $fixturePath -Raw | ConvertFrom-Json } else { $null }
    function Test-ArgumentsBinding([string]$Body, [string]$Key) {
        return ($Body -match ('(?m)^\s*' + [regex]::Escape($Key) + '\s*=')) -or ($Body -match ('\$arguments\.' + [regex]::Escape($Key) + '\s*='))
    }
    if ($null -ne $fixtureCfg -and ($fixtureCfg.PSObject.Properties.Name -contains 'seed')) {
        if ($paramNames -contains 'Seed') {
            Add-Assertion ('WRAPPER_{0}_ARGUMENTS_BINDS_SEED' -f $upper) $source ((Test-ArgumentsBinding $text 'Seed')) 'Seed' $path
        } else {
            Add-Assertion ('WRAPPER_{0}_ARGUMENTS_BINDS_SEED_SKIP' -f $upper) $source $true '' ''
        }
    }
    if ($null -ne $fixtureCfg -and ($fixtureCfg.PSObject.Properties.Name -contains 'pinBossRoom')) {
        if ($paramNames -contains 'PinBossRoom') {
            Add-Assertion ('WRAPPER_{0}_ARGUMENTS_BINDS_PIN' -f $upper) $source (((Test-ArgumentsBinding $text 'PinBossRoom')) -or ((Test-ArgumentsBinding $text 'BossPresentationFixturePinBossRoom'))) 'PinBossRoom' $path
        } else {
            Add-Assertion ('WRAPPER_{0}_ARGUMENTS_BINDS_PIN_SKIP' -f $upper) $source $true '' ''
        }
    }
    if ($target.preflight) {
        $preflightMatch = [regex]::Match($text, '(?m)^\$preflightArgs\s*=\s*\[ordered\]@\{(?<body>[^\r\n]*)\}')
        if (-not $preflightMatch.Success) {
            Add-Assertion ('WRAPPER_{0}_PREFLIGHT_BLOCK_PRESENT' -f $upper) $source $false
            continue
        }
        $preflightBody = $preflightMatch.Groups['body'].Value
        $preflightKeys = Get-Keys $preflightBody
        Add-Assertion ('WRAPPER_{0}_PREFLIGHT_HAS_ROUTE_PLAN' -f $upper) $source ($preflightKeys -contains 'RoutePlan')
        Add-Assertion ('WRAPPER_{0}_ROUTE_PLAN_BINDS_ARGUMENTS' -f $upper) $source ($preflightBody -match 'RoutePlan\s*=\s*\$arguments\.RoutePlan')
        $unbound = @($preflightKeys | Where-Object { $_ -ne 'CompileOnly' -and $argumentKeys -notcontains $_ })
        Add-Assertion ('WRAPPER_{0}_PREFLIGHT_KEYS_BOUND_BY_ARGUMENTS' -f $upper) $source ($unbound.Count -eq 0)
    }
}

$failures = @($assertions | Where-Object { $_.actual -ne $_.expect })
# 计数必须带分母：_SKIP 不是真断言，必须单列（R9：分母从产物数出来，不靠推算）。
$skipped = @($assertions | Where-Object { $_.token -like '*_SKIP' }).Count
$real = $assertions.Count - $skipped
$result = [ordered]@{
    status = $(if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' })
    checks = $assertions.Count
    skipped = $skipped
    real = $real
    failures = @($failures | ForEach-Object { $_.token })
    assertions = $assertions
}
$result | ConvertTo-Json -Depth 6
Write-Output ($result.status + ' binding checks=' + $result.checks + ' skipped=' + $result.skipped + ' real=' + $result.real + ' failures=' + $failures.Count)
if ($failures.Count -ne 0) { exit 1 }
exit 0
