#Requires -Version 7.0
# 旧哈希参数不再影响结果；真实输入缺失和参数冲突仍拒绝。
param([string]$Root = (Split-Path -Parent $PSScriptRoot), [Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
$null = New-Item -ItemType Directory -Path $Out
$precheck = Join-Path $Root 'tools\go_precheck.ps1'
$wrapper = Join-Path $Root 'tests\fixtures\boss-presentation-ammoconda-room\run.ps1'
$pwsh = 'C:\Users\17559\.cache\codex-runtimes\codex-primary-runtime\dependencies\native\powershell\pwsh.exe'
$candidate = Join-Path $Out 'candidate-input.txt'
[IO.File]::WriteAllText($candidate, '仅用于参数自检，非产品程序集。')
$checks = 0
function Run-Case([string]$Name, [string[]]$Arguments, [int]$Expected, [string]$Reason = '') {
    $output = @(& $pwsh -NoLogo -NoProfile -NonInteractive -File $precheck @Arguments)
    $code = $LASTEXITCODE
    $report = ($output -join "`n") | ConvertFrom-Json
    [IO.File]::WriteAllText((Join-Path $Out ($Name + '.json')), ($report | ConvertTo-Json -Depth 6), [Text.UTF8Encoding]::new($false))
    if ($code -ne $Expected) { throw "$Name exit=$code expected=$Expected" }
    if ($Reason -and -not (($report.failures -join ' ') -match $Reason)) { throw "$Name missing reason=$Reason" }
    if ($Expected -eq 0 -and ($report.info.candidateSha256 -or $report.info.fileSha -or $report.info.patchHash)) { throw "$Name produced obsolete identity output" }
    $script:checks++
}
$common = @('-Out', (Join-Path $Out 'unused-run'), '-Candidate', $candidate, '-Wrapper', $wrapper, '-RepoRoot', $Root, '-Json')
Run-Case 'ordinary-input' $common 0
Run-Case 'obsolete-hash-parameters' ($common + @('-CandidateSha', 'ignored', '-PatchExpectSha', 'ignored', '-PatchExpectBytes', '1', '-FileSha', 'missing-file=ignored', '-FileShaMap', 'missing-map.json')) 0
Run-Case 'missing-candidate' @('-Out', (Join-Path $Out 'unused-run'), '-Candidate', (Join-Path $Out 'missing-input'), '-Json') 1 'go-params:candidate'
Run-Case 'missing-wrapper' @('-Out', (Join-Path $Out 'unused-run'), '-Candidate', $candidate, '-Wrapper', (Join-Path $Out 'missing-wrapper'), '-Json') 1 'go-params:wrapper'
Run-Case 'output-exists' @('-Out', $Out, '-Candidate', $candidate, '-Json') 1 'go-params:out-exists'
Run-Case 'unknown-wrapper-argument' ($common + @('-Argv', 'NotARealArgument')) 1 'go-params:argv-param'
Write-Output "GO_PRECHECK_NOHASH checks=$checks failures=0"
