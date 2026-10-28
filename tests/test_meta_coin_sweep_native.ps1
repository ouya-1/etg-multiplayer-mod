param(
    [Parameter(Mandatory)][ValidateSet('meta-coin-sweep-2p')][string]$Case,
    [Parameter(Mandatory)][ValidateSet('Native','Analyze','Compile')][string]$Mode,
    [Parameter(Mandatory)][string]$Out,
    [string]$ProductPath,
    [string]$GameDirectory,
    [string]$HostSaveDirectory,
    [string]$ClientSaveDirectory,
    [switch]$UserAuthorizedLive,
    [switch]$SaveProtectionWaived,
    # #382：B 端丢弃已知币的 0x40 重播，重播窗口关闭后请求一次 income 基线，只靠基线跟位。
    [switch]$LateBaseline,
    [ValidateRange(120,1800)][int]$TimeoutSeconds = 900)
# #355：具名、独立结果入口。仅启动已有 runner，不改源、不永久部署、不清 local。
# Native 的正式存档备份/前后审计由主控负责，SaveProtectionWaived 不代表存档隔离验收。
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
if (-not (Test-Path -LiteralPath $pwsh -PathType Leaf)) { throw 'Verified PowerShell 7 executable missing.' }
$project = [IO.Path]::GetFullPath((Split-Path -Parent $PSScriptRoot))
$build = Join-Path $project 'build'
$run = [IO.Path]::GetFullPath($Out)
if (-not $run.StartsWith($build + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Out must be a build child of this candidate checkout.'
}
$ancestor = [IO.DirectoryInfo]::new($run)
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
$runner = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$analyzer = Join-Path $PSScriptRoot 'analyze_meta_coin_sweep.ps1'
foreach ($path in @($runner, $analyzer)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw ('Missing entry input: ' + $path) }
}
if ($Mode -eq 'Analyze') {
    if (-not (Test-Path -LiteralPath $run -PathType Container)) { throw 'Analyze requires existing run evidence.' }
    & $pwsh -NoProfile -File $analyzer -Run $run -Out (Join-Path $run 'meta-coin-analysis.json')
    exit $LASTEXITCODE
}
if (Test-Path -LiteralPath $run) { throw 'Native/Compile requires fresh Out.' }
if (-not $ProductPath -or -not $GameDirectory) { throw 'Native/Compile requires explicit ProductPath and GameDirectory.' }
$product = (Resolve-Path -LiteralPath $ProductPath).Path
$game = (Resolve-Path -LiteralPath $GameDirectory).Path
if ((Split-Path -Leaf $product) -cne 'EtgMultiplayerMod.dll' -or -not (Test-Path -LiteralPath $product -PathType Leaf)) {
    throw 'ProductPath must be the frozen DLL named EtgMultiplayerMod.dll; wrapper never renames or builds it.'
}
if (-not (Test-Path -LiteralPath (Join-Path $game 'EtG.exe') -PathType Leaf)) { throw 'GameDirectory must be the actual game installation.' }
$productSha = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash
$sourceReceipt = @($runner, (Join-Path $PSScriptRoot 'RealPlayPickupSweep.cs'), $PSCommandPath, $analyzer) | ForEach-Object {
    [ordered]@{ path=$_; sha256=(Get-FileHash -LiteralPath $_ -Algorithm SHA256).Hash }
}
$saveInputs = @()
$arguments = @('-NoProfile','-File',$runner,'-PickupSweep','-PickupSweepKind','Meta','-RoleCount','2',
    '-FloorCount','2','-OutputDirectory',$run,'-TimeoutSeconds',$TimeoutSeconds.ToString(),
    '-ProductPath',$product,'-GameDirectory',$game)
if ($Mode -eq 'Native') {
    if (-not $UserAuthorizedLive -or -not $SaveProtectionWaived) {
        throw 'Native requires explicit UserAuthorizedLive and SaveProtectionWaived.'
    }
    if (-not $HostSaveDirectory -or -not $ClientSaveDirectory) { throw 'Native requires the orchestrator-provided two SlotA save copies.' }
    $formal = [IO.Path]::GetFullPath((Join-Path $env:USERPROFILE 'AppData\LocalLow\Dodge Roll\Enter the Gungeon'))
    foreach ($dir in @($HostSaveDirectory, $ClientSaveDirectory)) {
        $full = (Resolve-Path -LiteralPath $dir).Path.TrimEnd('\')
        if ($full.Equals($formal, [StringComparison]::OrdinalIgnoreCase) -or
            $full.StartsWith($formal + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Save inputs must not be the formal save tree.' }
        $slot = Join-Path $full 'SlotA.save'
        if (-not (Test-Path -LiteralPath $slot -PathType Leaf)) { throw ('Missing SlotA input: ' + $slot) }
        $saveInputs += [ordered]@{ directory=$full; slotA=$slot; sha256=(Get-FileHash -LiteralPath $slot -Algorithm SHA256).Hash }
    }
    if ($saveInputs[0].directory -eq $saveInputs[1].directory -or $saveInputs[0].sha256 -cne $saveInputs[1].sha256) {
        throw 'Native requires distinct directories containing identical SlotA inputs.'
    }
    $arguments += @('-LaunchGame','-UserAuthorizedLive','-SaveProtectionWaived','-HostSaveDirectory',$saveInputs[0].directory,
        '-ClientSaveDirectory',$saveInputs[1].directory,'-ScreenshotCapture','unity','-CameraView','room')
} else {
    if ($UserAuthorizedLive -or $SaveProtectionWaived) { throw 'Compile never accepts live authorization switches.' }
    $arguments += @('-CompileOnly','-RequireCompiledSource','RealPlayPickupSweep.cs')
}
# 真正的外层退出码，不把 analyzer 成功覆盖 runner 失败；输出仍为同一个独立 run。
$savedLateBaseline = $env:ETGM_META382_LATE_BASELINE
if ($LateBaseline) { $env:ETGM_META382_LATE_BASELINE = '1' } else { Remove-Item Env:ETGM_META382_LATE_BASELINE -ErrorAction SilentlyContinue }
try {
    & $pwsh @arguments
    $probeExit = $LASTEXITCODE
} finally {
    if ($null -eq $savedLateBaseline) { Remove-Item Env:ETGM_META382_LATE_BASELINE -ErrorAction SilentlyContinue }
    else { $env:ETGM_META382_LATE_BASELINE = $savedLateBaseline }
}
if ($null -eq $probeExit) { $probeExit = 1 }
if (-not (Test-Path -LiteralPath $run -PathType Container)) { $null = New-Item -ItemType Directory -Path $run }
$analysisExit = $null
if ($Mode -eq 'Native') {
    & $pwsh -NoProfile -File $analyzer -Run $run -Out (Join-Path $run 'meta-coin-analysis.json')
    $analysisExit = $LASTEXITCODE
    if ($null -eq $analysisExit) { $analysisExit = 1 }
}
$productUnchanged = (Get-FileHash -LiteralPath $product -Algorithm SHA256).Hash -ceq $productSha
$passed = $probeExit -eq 0 -and $productUnchanged -and ($Mode -eq 'Compile' -or $analysisExit -eq 0)
$record = [ordered]@{
    schema=1; caseId=$Case; mode=$Mode; verdict=$(if ($passed) {'PASS'} else {'FAIL'});
    probeExitCode=$probeExit; analysisExitCode=$analysisExit; productPath=$product; productSha256=$productSha;
    lateBaseline=[bool]$LateBaseline;
    productUnchanged=$productUnchanged; gameDirectory=$game; roleCount=2; sourceInputs=@($sourceReceipt);
    saveInputs=$saveInputs; runDirectory=$run; runnerArguments=$arguments; finishedUtc=(Get-Date).ToUniversalTime().ToString('o');
    boundary='受控标记 BulletMan 原生奖励；非自然 Boss 战、非音频验收；原生 META_CURRENCY 内存余额，不证明存档跨重启持久性';
    formalSaveAudit='主控提供正式存档备份及前后审计；本 wrapper 不把 SaveProtectionWaived 当隔离通过';
    cleanup='本 wrapper 不删 local 或运行副本；主控/检查方按本轮来源与依赖核验后清理并记录字节'
}
[IO.File]::WriteAllText((Join-Path $run 'meta-coin-entry.json'), ($record | ConvertTo-Json -Depth 10))
'META355 ' + $Mode + ' ' + $record.verdict + ' runnerExit=' + $probeExit + ' analysisExit=' + $analysisExit
if ($probeExit -ne 0) { exit $probeExit }
if ($Mode -eq 'Native' -and $analysisExit -ne 0) { exit $analysisExit }
if (-not $productUnchanged) { exit 1 }
exit 0
