param([Parameter(Mandatory)][string]$CandidateRoot)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
$runner = Join-Path $root 'tests\test_first_load_admission.ps1'
$tokens = $null
$errors = $null
$null = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$errors)
Write-Output ('ADMISSION_PARSE_ERRORS=' + $errors.Count)
if ($errors.Count) { $errors | Format-List; exit 7 }
$output = Join-Path $root 'build\lan815-admission-20261112-f9-r3'
& $runner -SourceRoot $root -Out $output -BaselineCommit 'bb55d57016445c9664b322f9eebe5152d6a941af' -CompileTimeoutSeconds 120 -TestTimeoutSeconds 120
$code = $LASTEXITCODE
if ($code -ne 0) { exit $code }
$result = [IO.File]::ReadAllText((Join-Path $output 'result.json')) | ConvertFrom-Json
if ($result.status -ne 'passed' -or $result.cleanup.status -ne 'completed') { throw 'ADMISSION_NOT_PASSED' }
Write-Output ('CHECK_815_R3_COMPLETED exit=' + $code)
