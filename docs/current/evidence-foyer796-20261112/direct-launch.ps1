param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('gate', 'diagnostics', 'foyer', 'build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
switch ($Suite) {
    'gate' {
        $out = Join-Path $root 'build\lan796-gate-20261112-f9'
        & (Join-Path $root 'tests\test_foyer_gate_single_pass.ps1') -Root $root -Out $out
    }
    'diagnostics' {
        $out = Join-Path $root 'build\lan796-diagnostics-20261112-f9'
        & (Join-Path $root 'tests\test_foyer_lobby_diagnostics.ps1') -SourceRoot $root -BaselineSourceRoot $root -Out $out
        # The legacy runner leaves its expected no-log exit 1 in LASTEXITCODE.
        $result = [IO.File]::ReadAllText((Join-Path $out 'result.json')) | ConvertFrom-Json
        if ($result.status -ne 'passed' -or $result.cleanup.status -ne 'completed') { throw 'DIAGNOSTICS_NOT_PASSED' }
        $global:LASTEXITCODE = 0
    }
    'foyer' {
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-796-foyer.ps1' -CandidateRoot $root
    }
    'build' {
        $out = Join-Path $env:TEMP 'lan796-build-f9-20261112'
        $null = Get-Item -LiteralPath $env:TEMP
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $out -CompileTimeoutSeconds 120
    }
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output ('CHECK_796_COMPLETED suite=' + $Suite)
