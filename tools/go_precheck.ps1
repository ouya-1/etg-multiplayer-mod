#Requires -Version 7.0
<#
  GO 参数自检器（离线，不启动游戏）。发任何原生 GO 之前必须先跑一次。
  两类哈希必须分开校验（Lead 2026-10-24 要求）：
    - patchHash：sha256(git diff --binary <PatchBase>..<PatchHead> -- src tests) + bytes（diff 级）
    - 文件 sha：-FileSha "path=sha256" 逐项（内容级，wrapper/driver/analyzer 各一）
  用法示例：
    pwsh -NoProfile -File tools/go_precheck.ps1 -Out <OUT> -Candidate <DLL> -CandidateSha <SHA> -Wrapper <WRAPPER> -PatchBase <main> -PatchHead <HEAD> -FileSha "tests/x.ps1=ABCD..." [-CaseScope all] [-SuiteParts 3] [-Json]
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

if (-not (Test-Path -LiteralPath $Candidate -PathType Leaf)) {
  Add-Fail 'candidate' "not-found=$Candidate"
} else {
  $actual = (Get-FileHash -LiteralPath $Candidate -Algorithm SHA256).Hash
  $info.candidateSha256 = $actual
  $info.candidateBytes = (Get-Item -LiteralPath $Candidate).Length
  if ($CandidateSha -and ($actual -ne ($CandidateSha -replace '\s','').ToUpperInvariant())) {
    Add-Fail 'candidate-sha' "expected=$CandidateSha actual=$actual"
  }
}

if (Test-Path -LiteralPath $Out) { Add-Fail 'out-exists' "path=$Out" }
$info.out = $Out

if ($Wrapper) {
  if (-not (Test-Path -LiteralPath $Wrapper -PathType Leaf)) { Add-Fail 'wrapper' "not-found=$Wrapper" }
  else {
    $info.wrapperSha256 = (Get-FileHash -LiteralPath $Wrapper -Algorithm SHA256).Hash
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

# patchHash（diff 级）与文件 sha（内容级）分开校验
if ($PatchBase -and $PatchHead) {
  $root = if ($RepoRoot) { $RepoRoot } else { (Get-Location).Path }
  $tmp = [System.IO.Path]::Combine([System.IO.Path]::GetTempPath(), ("go-precheck-" + [guid]::NewGuid().ToString("N") + ".patch"))
  $prev = $env:GIT_CONFIG_COUNT; $env:GIT_CONFIG_COUNT = $null
  try {
    & git -C $root diff --binary --output=$tmp "$PatchBase..$PatchHead" -- src tests 2>$null
    if (-not (Test-Path -LiteralPath $tmp)) { Add-Fail 'patch-diff' "git diff produced no patch ($PatchBase..$PatchHead)" }
    else {
      $patchSha = (Get-FileHash -LiteralPath $tmp -Algorithm SHA256).Hash
      $patchBytes = (Get-Item -LiteralPath $tmp).Length
      $info.patchHash = $patchSha
      $info.patchBytes = $patchBytes
      if ($PatchExpectSha -and ($patchSha -ne ($PatchExpectSha -replace '\s','').ToUpperInvariant())) { Add-Fail 'patch-hash' "expected=$PatchExpectSha actual=$patchSha" }
      if ($PatchExpectBytes -gt 0 -and $patchBytes -ne $PatchExpectBytes) { Add-Fail 'patch-bytes' "expected=$PatchExpectBytes actual=$patchBytes" }
    }
  } finally { Remove-Item -LiteralPath $tmp -Force -ErrorAction SilentlyContinue; $env:GIT_CONFIG_COUNT = $prev }
}

if ($FileShaMap) {
  if (-not (Test-Path -LiteralPath $FileShaMap -PathType Leaf)) { Add-Fail 'file-sha-map' "not-found=$FileShaMap" }
  else {
    $map = Get-Content -LiteralPath $FileShaMap -Raw | ConvertFrom-Json
    foreach ($prop in $map.PSObject.Properties) { $FileSha += ($prop.Name + '=' + [string]$prop.Value) }
  }
}

if ($FileSha.Count -gt 0) {
  $checked = [ordered]@{}; $root = if ($RepoRoot) { $RepoRoot } else { (Get-Location).Path }
  foreach ($pair in $FileSha) {
    $parts = $pair -split '=', 2
    if ($parts.Count -ne 2) { Add-Fail 'file-sha-format' "bad entry: $pair (expect path=sha256)"; continue }
    $rel = $parts[0].Trim(); $want = ($parts[1].Trim()).ToUpperInvariant()
    $full = if ([System.IO.Path]::IsPathRooted($rel)) { $rel } else { Join-Path $root $rel }
    if (-not (Test-Path -LiteralPath $full -PathType Leaf)) { Add-Fail 'file-sha' "not-found=$rel"; continue }
    $got = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash
    $bytes = (Get-Item -LiteralPath $full).Length
    $checked[$rel] = "$got/$bytes"
    if ($got -ne $want) { Add-Fail 'file-sha' "$rel expected=$want actual=$got" }
  }
  $info.fileSha = $checked
}

$status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
$result = [ordered]@{ schema = 2; kind = 'go-precheck'; status = $status; failures = @($failures); info = $info }
if ($Json) { $result | ConvertTo-Json -Depth 6 }
else {
  if ($failures.Count -eq 0) { Write-Output 'GO-PRECHECK PASS' } else { $failures | ForEach-Object { Write-Output $_ } }
  Write-Output ('flags={0} cand={1} outExists={2} patchHash={3} patchBytes={4}' -f $info.flags, $info.candidateSha256, (Test-Path -LiteralPath $Out), $info.patchHash, $info.patchBytes)
}
if ($failures.Count -gt 0) { exit 1 } else { exit 0 }
