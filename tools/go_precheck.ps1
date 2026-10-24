#Requires -Version 7.0
<#
  GO 参数自检器（离线，不启动游戏）。发任何原生 GO 之前必须先跑一次。
  用法：
    pwsh -NoProfile -File tools/go_precheck.ps1 -Out <OUT绝对路径> -Candidate <DLL绝对路径> -CandidateSha <EXPECTED_SHA> -Flags LaunchGame,UserAuthorizedLive,SaveProtectionWaived -Wrapper <wrapper绝对路径> [-CaseScope all] [-SuiteParts 3] [-AnalysisDir <out下analyzer目录>] [-Json]
  通过 => exit 0 + "GO-PRECHECK PASS"；任一不过 => exit 1 + "NO-GO(go-params:<item>)" 明细。
#>
[CmdletBinding()]
param(
  [Parameter(Mandatory=$true)][string]$Out,
  [Parameter(Mandatory=$true)][string]$Candidate,
  [string]$CandidateSha,
  [string[]]$Flags = @('LaunchGame','UserAuthorizedLive','SaveProtectionWaived'),
  [string]$Wrapper,
  [string]$CaseScope,
  [int]$SuiteParts = 0,
  [string]$AnalysisDir,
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
  $bytes = (Get-Item -LiteralPath $Candidate).Length
  $info.candidateSha256 = $actual
  $info.candidateBytes = $bytes
  if ($CandidateSha -and ($actual -ne ($CandidateSha -replace '\s','').ToUpperInvariant())) {
    Add-Fail 'candidate-sha' "expected=$CandidateSha actual=$actual"
  }
}

if (Test-Path -LiteralPath $Out) { Add-Fail 'out-exists' "path=$Out" }
$info.out = $Out

if ($Wrapper) {
  if (-not (Test-Path -LiteralPath $Wrapper -PathType Leaf)) { Add-Fail 'wrapper' "not-found=$Wrapper" }
  else { $info.wrapperSha256 = (Get-FileHash -LiteralPath $Wrapper -Algorithm SHA256).Hash }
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

$status = if ($failures.Count -eq 0) { 'PASS' } else { 'FAIL' }
$result = [ordered]@{ schema = 1; kind = 'go-precheck'; status = $status; failures = @($failures); info = $info }
if ($Json) { $result | ConvertTo-Json -Depth 6 }
else {
  if ($failures.Count -eq 0) { Write-Output 'GO-PRECHECK PASS' }
  else { $failures | ForEach-Object { Write-Output $_ } }
  Write-Output ('flags={0} cand={1} outExists={2} case={3} suiteParts={4}' -f $info.flags, $info.candidateSha256, (Test-Path -LiteralPath $Out), $CaseScope, $SuiteParts)
}
if ($failures.Count -gt 0) { exit 1 } else { exit 0 }
