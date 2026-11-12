param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('foyer','diagnostics','build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
switch ($Suite) {
    'foyer' {
        $out = Join-Path $root 'build\lan810-foyer-20261112-f9-r1'
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-810-foyer.ps1' -CandidateRoot $root -Out $out
        $suiteExit = $LASTEXITCODE
        $result = [IO.File]::ReadAllText((Join-Path $out 'result.json')) | ConvertFrom-Json
        if (-not $result.passed -or $result.cleanup -ne 'COMPLETED') { throw 'FOYER_NOT_PASSED' }
    }
    'diagnostics' {
        $out = Join-Path $root 'build\lan810-diagnostics-20261112-f9-r1'
        & (Join-Path $root 'tests\test_foyer_lobby_diagnostics.ps1') -SourceRoot $root -BaselineSourceRoot $root -Out $out
        $suiteExit = $LASTEXITCODE
        $result = [IO.File]::ReadAllText((Join-Path $out 'result.json')) | ConvertFrom-Json
        if ($result.status -ne 'passed' -or $result.cleanup.status -ne 'completed') { throw 'DIAGNOSTICS_NOT_PASSED' }
    }
    'build' {
        $out = Join-Path $env:TEMP 'lan810-build-f9-20261112-r1'
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $out -CompileTimeoutSeconds 120
        $suiteExit = $LASTEXITCODE
    }
}
if ($suiteExit -ne 0) { exit $suiteExit }
Write-Output ('CHECK_810_COMPLETED suite=' + $Suite + ' exit=' + $suiteExit)
