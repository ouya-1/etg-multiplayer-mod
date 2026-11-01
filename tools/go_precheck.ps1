#Requires -Version 7.0
<#
  GO 参数自检器（离线，不启动游戏）。发任何原生 GO 之前必须先跑一次。
  2026-11-01 用户规则：不产生哈希/manifest/patch/inventory 回执。
  本脚本只核对真实参数与输入是否存在（候选 DLL、wrapper、argv 预览、输出目录、候选提交），
  不再计算或比较任何 SHA256：
    - -CandidateSha / -PatchExpectSha / -PatchExpectBytes / -FileSha / -FileShaMap 仅保留参数兼容，
      不计算、不比较，也不会因为它们而失败。
    - 结果身份改用 candidateCommit（git HEAD）以及实际路径/参数/退出码。
  用法示例：
    pwsh -NoProfile -File tools/go_precheck.ps1 -Out <OUT> -Candidate <DLL> -Wrapper <WRAPPER> [-CaseScope all] [-Json]
  通过 => exit 0 + "GO-PRECHECK PASS"；任一不过 => exit 1 + "NO-GO(go-params:<item>)"。
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory=$true)][string]$Out,
  [Parameter(Mandatory=$true)][string]$Candidate,
  [string]$CandidateSha,
  [string[]]$Flags = @('LaunchGame','UserAuthorizedLive','SaveProtectionWaived'),
  [string]$Wrapper,
  [string[]]$Argv = @(),
  [string]$ArgvPreviewFile,
  [switch]$AllowDualMode,
  [string]$CaseScope,
  [int]$SuiteParts = 0,
  [string]$AnalysisDir,
  [string]$PatchBase,
  [string]$PatchHead,
  [string]$PatchExpectSha,
  [long]$PatchExpectBytes = 0,
  [string[]]$FileSha = @(),
  [string]$FileShaMap,
  [string]$RepoRoot,
  [switch]$Json
)

$ErrorActionPreference = 'Stop'
$failures = [System.Collections.Generic.List[string]]::new()
$info = [ordered]@{}
function Add-Fail([string]$item, [string]$detail) { $failures.Add("NO-GO(go-params:$item) $detail") }

$required = @('LaunchGame','UserAuthorizedLive','SaveProtectionWaived')
$missing = $required | Where-Object { $Flags -notcontains $_ }
if ($missing.Count -gt 0) { Add-Fail 'flags' ('missing=' + ($missing -join ',')) }
$info.flags = ($Flags -join ',')

# 候选身份 = 候选提交（git HEAD）与实际路径；不计算内容哈希。
$repoRoot = if ($RepoRoot) { $RepoRoot } else { (Get-Location).Path }
$candidateCommit = $null
try {
  $head = (& git -C $repoRoot rev-parse HEAD 2>$null)
  if ($LASTEXITCODE -eq 0 -and $head) { $candidateCommit = ([string]$head).Trim() }
} catch { $candidateCommit = $null }
$info.candidateCommit = $candidateCommit
$info.candidateSha256 = $null

if (-not (Test-Path -LiteralPath $Candidate -PathType Leaf)) {
  Add-Fail 'candidate' "not-found=$Candidate"
} else {
  $info.candidate = (Resolve-Path -LiteralPath $Candidate).Path
}

if (Test-Path -LiteralPath $Out) { Add-Fail 'out-exists' "path=$Out" }
$info.out = $Out

if ($Wrapper) {
  if (-not (Test-Path -LiteralPath $Wrapper -PathType Leaf)) { Add-Fail 'wrapper' "not-found=$Wrapper" }
  else {
    $info.wrapper = (Resolve-Path -LiteralPath $Wrapper).Path
    $info.wrapperSha256 = $null
    # static check: every argv parameter named in the GO must exist in the wrapper's param() block
    if ($Argv.Count -gt 0) {
      $tokens = $null; $errors = $null
      $ast = [System.Management.Automation.Language.Parser]::ParseFile((Resolve-Path -LiteralPath $Wrapper).Path, [ref]$tokens, [ref]$errors)
      $names = @()
      foreach ($prm in $ast.ParamBlock.Parameters) { $names += ($prm.Name.VariablePath.UserPath) }
      $info.wrapperParams = ($names -join ',')
      $used = @($Argv | ForEach-Object { $_ -split ',' } | ForEach-Object { $_.Trim().TrimStart('-') } | Where-Object { $_ })
      $info.argvUsed = ($used -join ',')
      foreach ($a in $used) {
        if ($names -notcontains $a) { Add-Fail 'argv-param' "wrapper has no parameter -$a (params: $($names -join ','))" }
      }
    }
  }
}

# argv mode exclusivity: a probe launch must carry exactly one scenario mode
if ($ArgvPreviewFile) {
  if (-not (Test-Path -LiteralPath $ArgvPreviewFile -PathType Leaf)) { Add-Fail 'argv-preview' "not-found=$ArgvPreviewFile" }
  else {
    $pv = Get-Content -LiteralPath $ArgvPreviewFile -Raw
    # accept wrapper-level preview as well: -BossRoomEntry <room> plus explicit "floorProgressionSwitches=(none)"
    # FIX9 (#91) removed the floor-progression path, so a pilot preview now carries
    # "-BossRoomEntry <room>" plus "transport=descend:warp-elevator" instead of the old marker.
    $hasRoom = ($pv -match 'etgm-boss-room-entry') `
      -or (($pv -match '(?i)-BossRoomEntry') -and ($pv -match 'floorProgressionSwitches=\(none\)')) `
      -or (($pv -match '(?i)-BossRoomEntry') -and ($pv -match 'transport=descend:warp-elevator'))
    $hasProg = ($pv -match 'etgm-floor-progression') -and -not ($pv -match 'floorProgressionSwitches=\(none\)')
    $info.argvMode = "bossRoomEntry=$hasRoom floorProgression=$hasProg"
    if ($hasRoom -and $hasProg) {
      if ($AllowDualMode) { $info.dualModeAllowed = 'explicit -AllowDualMode (pilot: independent gates)' }
      else { Add-Fail 'argv-mode-conflict' 'etgm-boss-room-entry and etgm-floor-progression are both present (pass -AllowDualMode only for the pilot fixture, with the reason recorded)' }
    }
    if (-not ($hasRoom -or $hasProg)) { Add-Fail 'argv-mode' 'no scenario mode found in argv preview' }
    if ($Argv -contains 'BossRoomEntry' -and -not $hasRoom) { Add-Fail 'argv-mode' '-BossRoomEntry declared but argv preview has no etgm-boss-room-entry' }
  }
}

if ($SuiteParts -gt 0) {
  if (-not $CaseScope) { Add-Fail 'case-scope' "analyzer needs suiteParts=$SuiteParts but -CaseScope not declared" }
  elseif ($CaseScope -ne 'all') { Add-Fail 'case-scope' "analyzer needs suiteParts=$SuiteParts; -Case $CaseScope cannot satisfy it (use all)" }
  $info.suiteParts = $SuiteParts
  $info.caseScope = $CaseScope
}

$info.layoutExpected = 'direct <run>/<role>'
if ($AnalysisDir -and (Test-Path -LiteralPath $AnalysisDir)) {
  $roleDirs = Get-ChildItem -LiteralPath $AnalysisDir -Directory -ErrorAction SilentlyContinue | Where-Object { $_.Name -in @('A','B') }
  if (-not $roleDirs) { Add-Fail 'layout' "no direct <run>/<role> role dir under $AnalysisDir" }
  $info.roleDirs = ($roleDirs.Name -join ',')
}

# 2026-11-01 用户规则：不生成临时 patch，不计算/比较 patchHash 与字节数。
# -PatchBase/-PatchHead/-PatchExpectSha/-PatchExpectBytes 仅保留参数兼容，只记录范围名供审阅。
if ($PatchBase -or $PatchHead) {
  $info.patchBase = $PatchBase
  $info.patchHead = $PatchHead
  $info.patchHash = $null
  $info.patchBytes = $null
}

# 旧哈希参数仅兼容调用，不读取映射、不检查其中的值或文件。
$info.fileSha = $null

$status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
$result = [ordered]@{ schema = 2; kind = 'go-precheck'; status = $status; failures = @($failures); info = $info }
if ($Json) { $result | ConvertTo-Json -Depth 6 }
else {
  if ($failures.Count -eq 0) { Write-Output 'GO-PRECHECK PASS' } else { $failures | ForEach-Object { Write-Output $_ } }
  Write-Output ('flags={0} cand={1} candidateExists={2} outExists={3} candidateCommit={4}' -f $info.flags, $Candidate, (Test-Path -LiteralPath $Candidate), (Test-Path -LiteralPath $Out), $info.candidateCommit)
}
if ($failures.Count -gt 0) { exit 1 } else { exit 0 }
