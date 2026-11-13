[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$SourceRoot,
    [Parameter(Mandatory)][string]$BaselineRevision,
    [Parameter(Mandatory)][string]$OutputDirectory
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ([IO.Path]::GetDirectoryName($output) -ne [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')) {
    throw 'Output must be a new directory directly under TEMP'
}
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }

function Get-Block([string]$text, [string]$signature) {
    $start = $text.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source member: $signature" }
    $brace = $text.IndexOf('{', $start)
    $depth = 0
    for ($offset = $brace; $offset -lt $text.Length; $offset++) {
        if ($text[$offset] -eq '{') { $depth++ }
        elseif ($text[$offset] -eq '}') {
            $depth--
            if ($depth -eq 0) { return $text.Substring($start, $offset - $start + 1) }
        }
    }
    throw "Unterminated member: $signature"
}

function Get-Parts([string]$text) {
    $parts = [ordered]@{
        '__SOURCE_SHOT_CLASS__' = Get-Block $text 'private sealed class GhostShot'
        '__SOURCE_TICK__' = Get-Block $text 'private void TickGhostShots(float deltaTime)'
    }
    foreach ($name in @('Interval', 'Lifetime')) {
        $match = [regex]::Match($text, "private const float GhostShot$name = [^;]+;")
        if (-not $match.Success) { throw "Missing source constant: GhostShot$name" }
        $parts["__SOURCE_$($name.ToUpperInvariant())__"] = $match.Value
    }
    return $parts
}

function Invoke-Case([string]$name, $parts) {
    $source = $template
    foreach ($key in $parts.Keys) { $source = $source.Replace($key, $parts[$key]) }
    $sourcePath = Join-Path $output "$name.cs"
    $executable = Join-Path $output "$name.exe"
    [IO.File]::WriteAllText($sourcePath, $source, [Text.UTF8Encoding]::new($false))
    $diagnostics = @(& $compiler /nologo /utf8output /codepage:65001 /target:exe /langversion:5 "/out:$executable" $sourcePath 2>&1)
    $compileExit = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output "$name.compile.txt"), ($diagnostics -join "`n"))
    if ($compileExit -ne 0) {
        return [ordered]@{ state = 'COMPILE_FAILED'; compileExit = $compileExit; ran = $false }
    }
    $lines = @(& $executable 2>&1)
    $exitCode = $LASTEXITCODE
    [IO.File]::WriteAllText((Join-Path $output "$name.stdout.txt"), ($lines -join "`n"))
    $checks = @()
    foreach ($line in $lines) {
        if ($line -match '^CHECK\|(PASS|FAIL)\|([^|]+)$') {
            $checks += [ordered]@{ name = $matches[2]; result = $matches[1] }
        }
    }
    return [ordered]@{
        state = 'EXECUTED'; compileExit = $compileExit; ran = $true; exitCode = $exitCode
        passed = @($checks | Where-Object result -EQ 'PASS').Count
        failed = @($checks | Where-Object result -EQ 'FAIL').Count
        checks = $checks
    }
}

$candidate = Get-Parts ([IO.File]::ReadAllText((Join-Path $SourceRoot 'EtgMultiplayerGhostShots.cs')))
$baselineLines = & git -C $project show "${BaselineRevision}:src/EtgMultiplayerGhostShots.cs"
if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline: $BaselineRevision" }
$baseline = Get-Parts ($baselineLines -join "`n")
$oldGetButton = [ordered]@{}
$rawPressed = [ordered]@{}
foreach ($key in $candidate.Keys) { $oldGetButton[$key] = $candidate[$key]; $rawPressed[$key] = $candidate[$key] }
$pattern = 'input\.GetButtonDown\(GungeonActions\.GungeonActionType\.Shoot\)\s*\|\|\s*input\.GetButton\(GungeonActions\.GungeonActionType\.Shoot\)'
if (-not [regex]::IsMatch($candidate['__SOURCE_TICK__'], $pattern)) { throw 'Negative control input target missing' }
$oldGetButton['__SOURCE_TICK__'] = [regex]::Replace($candidate['__SOURCE_TICK__'], $pattern,
    'input.GetButton(GungeonActions.GungeonActionType.Shoot)')
$rawPressed['__SOURCE_TICK__'] = [regex]::Replace($candidate['__SOURCE_TICK__'], $pattern,
    'input.ActiveActions.ShootAction.IsPressed')
$template = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'GhostShootInputRegressionHarness.cs.txt'))
[void](New-Item -ItemType Directory -Path $output)
$builds = [ordered]@{}
foreach ($case in @(
    @{ name = 'baseline'; parts = $baseline },
    @{ name = 'candidate'; parts = $candidate },
    @{ name = 'getbutton-negative'; parts = $oldGetButton },
    @{ name = 'raw-pressed-negative'; parts = $rawPressed }
)) {
    $builds[$case.name] = Invoke-Case $case.name $case.parts
    if ($builds[$case.name].state -ne 'EXECUTED') { break }
}

$expectedNames = @('fresh-press', 'long-hold-cadence', 'release-up-during-cooldown', 'repeat-press',
    'rapid-repeat', 'short-tap', 'predeath-consumed', 'ui-consume-all', 'suppress-until-release',
    'nonghost-no-consumption', 'intent-route-no-double-fire', 'eligibility-gates')
$redCases = @{
    'baseline' = @('fresh-press', 'long-hold-cadence', 'release-up-during-cooldown', 'repeat-press',
        'rapid-repeat', 'short-tap', 'suppress-until-release')
    'candidate' = @()
    'getbutton-negative' = @('fresh-press', 'long-hold-cadence', 'repeat-press', 'rapid-repeat', 'short-tap')
    'raw-pressed-negative' = @('short-tap', 'ui-consume-all')
}
$expectations = [ordered]@{}
foreach ($name in @('baseline', 'candidate', 'getbutton-negative', 'raw-pressed-negative')) {
    $row = $builds[$name]
    $expectedRed = $redCases[$name]
    $valid = $null -ne $row -and $row.state -eq 'EXECUTED'
    if ($valid) {
        $actualNames = @($row.checks.name | Sort-Object)
        $actualRed = @($row.checks | Where-Object result -EQ 'FAIL' | ForEach-Object name | Sort-Object)
        $valid = ($actualNames -join '|') -eq (($expectedNames | Sort-Object) -join '|') `
            -and ($actualRed -join '|') -eq (($expectedRed | Sort-Object) -join '|') `
            -and $row.exitCode -eq $(if ($name -eq 'candidate') { 0 } else { 1 })
    }
    $expectations[$name] = $valid
}
$allMet = $expectations.Values -notcontains $false
$result = [ordered]@{
    issue = 917; parentIssue = 916; scope = 'OFFLINE_CLR_SOURCE_SLICE'
    sourceRoot = [IO.Path]::GetFullPath($SourceRoot); baselineRevision = $BaselineRevision; outputDirectory = $output
    builds = $builds; expectations = $expectations; allMet = $allMet
    nativeExecuted = $false; productAcceptance = $false; window = 'NOT_USED'
    limits = @(
        '实际 TickGhostShots、GhostShot 类和节奏常量由源码提取，在 C#5/.NET Framework stub 中执行。'
        '输入端口模拟原生缓冲 Down/Hold/Up、ConsumeAll 与独立 raw Held；不是实际 UI/设备采样。'
        'AcceptGhostShotIntent、BuildIntent 和 SendWorldPacket 仅记录受控输出，不验证真实网络、接收、弹体或伤害。'
        '不启动 Unity/Steam、不部署、不作实机验收；原票仍为 0/2（本轮 +0）。'
    )
}
[IO.File]::WriteAllText((Join-Path $output 'result.json'), ($result | ConvertTo-Json -Depth 8) + "`n", [Text.UTF8Encoding]::new($false))
foreach ($name in $builds.Keys) { Write-Output "$name state=$($builds[$name].state) passed=$($builds[$name].passed) failed=$($builds[$name].failed)" }
Write-Output "GHOST_SHOOT_INPUT allMet=$allMet result=$output\result.json"
if (-not $allMet) { exit 1 }
exit 0
