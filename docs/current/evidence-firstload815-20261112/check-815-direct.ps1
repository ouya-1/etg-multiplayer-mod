param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('admission','build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
if ($Suite -eq 'admission') {
    $output = Join-Path $root 'build\lan815-admission-20261112-f9-r1'
    & (Join-Path $root 'tests\test_first_load_admission.ps1') -SourceRoot $root -Out $output -BaselineCommit 'bb55d57016445c9664b322f9eebe5152d6a941af' -CompileTimeoutSeconds 120 -TestTimeoutSeconds 120
    $code = $LASTEXITCODE
    if ($code -ne 0) { exit $code }
    $result = [IO.File]::ReadAllText((Join-Path $output 'result.json')) | ConvertFrom-Json
    if ($result.status -ne 'passed' -or $result.cleanup.status -ne 'completed') { throw 'ADMISSION_NOT_PASSED' }
} else {
    $output = Join-Path $env:TEMP 'lan815-build-f9-20261112-r1'
    if (Test-Path -LiteralPath $output) { throw 'OUTPUT_ALREADY_EXISTS' }
    & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $output -CompileTimeoutSeconds 120
    $code = $LASTEXITCODE
    if ($code -ne 0) { exit $code }
}
Write-Output ('CHECK_815_COMPLETED suite=' + $Suite + ' exit=' + $code)
