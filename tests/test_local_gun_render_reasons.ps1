#requires -Version 7.0
<#
.SYNOPSIS
    #268 / lane #269-A1 离线红→绿 witness（test-only；无 Unity/无游戏）。
    -Prefix 只跑红契约（当前救起路径残留 dodgeroll ⇒ RED_CONFIRMED）。
    默认跑绿契约（plan §4.2/F1 PlannedRestore ⇒ GREEN_CONFIRMED + 合法键保留/幂等）。
    同时做静态漂移检查：产品当前救起语句仍在 src/EtgMultiplayerLifecycle.cs（红模型绑定源码），
    且产品尚未出现白名单清键调用（修复落地前预期；落地后本脚本需要升级为抽取实现）。
#>
[CmdletBinding()]
param(
    [switch]$Prefix,
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss-fff'
$out = if ($OutputDirectory) { $OutputDirectory } else { Join-Path $repo ('build/lane-269-a1/witness-' + $stamp) }
New-Item -ItemType Directory -Force -Path $out | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "csc not found: $csc" }
$source = Join-Path $repo 'tests/LocalGunRenderWitnesses.cs'
if (-not (Test-Path -LiteralPath $source)) { throw "witness source missing: $source" }
$exe = Join-Path $out 'LocalGunRenderWitnesses.exe'
$log = Join-Path $out 'witness.log'
$failures = New-Object System.Collections.Generic.List[string]

function Write-Log([string]$text) {
    Write-Host $text
    Add-Content -LiteralPath $log -Value $text -Encoding utf8
}

Write-Log ("WITNESS begin " + (Get-Date -Format o))
Write-Log ("repo=" + $repo)
Write-Log ("csc=" + $csc)

& $csc -nologo -utf8output -codepage:65001 -langversion:5 -target:exe "-out:$exe" $source 2>&1 |
    ForEach-Object { Add-Content -LiteralPath $log -Value $_ -Encoding utf8; Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw "witness compile failed (exit $LASTEXITCODE)" }
Write-Log ("compile PASS exe=" + $exe + " sha256=" + (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash)

# 静态漂移检查 1：产品当前救起语句仍在（红模型绑定源码；语句顺序按 Lifecycle.cs:655-667）。
$lifecycle = Join-Path $repo 'src/EtgMultiplayerLifecycle.cs'
$sourceText = Get-Content -Raw -LiteralPath $lifecycle
$required = @(
    'player.ToggleGunRenderers(true, CoopDownInput);',
    'player.ToggleHandRenderers(true, CoopDownInput);',
    'player.ToggleGunRenderers(true, "generic");',
    'player.ToggleHandRenderers(true, "generic");'
)
foreach ($statement in $required) {
    if ($sourceText.IndexOf($statement) -lt 0) {
        $failures.Add("source-drift: missing current restore statement: $statement")
    }
}
# 静态漂移检查 2：修复前产品不应已有白名单清键 helper（若已有 ⇒ 本 witness 要升级为抽取实现）。
foreach ($name in @('ClearCoopStrandedGunHideReasons', 'CoopGunHideHasOverride')) {
    if ($sourceText.IndexOf($name) -ge 0) {
        Write-Log ("WITNESS note product already contains " + $name + "; red model must be upgraded to extract the real helper")
    }
}

function Invoke-WitnessMode([string]$mode) {
    Write-Log ("WITNESS mode=" + $mode)
    & $exe $mode 2>&1 | ForEach-Object { Write-Log ([string]$_) }
    $code = $LASTEXITCODE
    Write-Log ("WITNESS mode=" + $mode + " exit=" + $code)
    return $code
}

$prefixExit = -1
$postfixExit = -1
if ($Prefix) {
    $prefixExit = Invoke-WitnessMode 'prefix'
    if ($prefixExit -ne 0) { $failures.Add("prefix exit=$prefixExit (expected RED_CONFIRMED)") }
} else {
    $postfixExit = Invoke-WitnessMode 'postfix'
    if ($postfixExit -ne 0) { $failures.Add("postfix exit=$postfixExit (expected GREEN_CONFIRMED)") }
}

$summary = [ordered]@{
    kind = 'local-gun-render-witness'
    issue = 268
    lane = '269-a1'
    mode = if ($Prefix) { 'prefix' } else { 'postfix' }
    source = $source
    sourceSha256 = (Get-FileHash -LiteralPath $source -Algorithm SHA256).Hash
    exe = $exe
    exeSha256 = (Get-FileHash -LiteralPath $exe -Algorithm SHA256).Hash
    prefixExit = $prefixExit
    postfixExit = $postfixExit
    failures = @($failures)
    verdict = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
    note = 'semantic-model red/green only; native pixel visibility/timing still owned by the real-play probe'
}
$summaryPath = Join-Path $out 'witness-summary.json'
[IO.File]::WriteAllText($summaryPath, ($summary | ConvertTo-Json -Depth 6), (New-Object System.Text.UTF8Encoding($false)))
Write-Log ("WITNESS summary=" + $summaryPath)
Write-Log ("WITNESS verdict=" + $summary.verdict)
if ($failures.Count -ne 0) {
    foreach ($failure in $failures) { Write-Log ("WITNESS FAIL " + $failure) }
    exit 1
}
Write-Log ("WITNESS PASS mode=" + $summary.mode)
exit 0
