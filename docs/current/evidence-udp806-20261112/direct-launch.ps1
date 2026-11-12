param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('recovery', 'build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
switch ($Suite) {
    'recovery' {
        $out = Join-Path $root 'build\lan806-recovery-20261112-f9-r1'
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & (Join-Path $root 'tests\test_udp_recovery_handle.ps1') -SourceRoot $root -Out $out
        $runExit = $LASTEXITCODE
    }
    'build' {
        $out = Join-Path $env:TEMP 'lan806-build-f9-20261112-r1'
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $out -CompileTimeoutSeconds 120
        $runExit = $LASTEXITCODE
    }
}
if ($runExit -ne 0) { exit $runExit }
Write-Output ('CHECK_806_COMPLETED suite=' + $Suite)
