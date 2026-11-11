param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('panel', 'foyer', 'build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
switch ($Suite) {
    'panel' {
        $out = Join-Path $root 'build\lan793-panel-20261112-f9'
        & (Join-Path $root 'tests\test_foyer_ready_panel.ps1') -Root $root -Out $out
    }
    'foyer' {
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\build\lan-review-20261111-f9\check-793-foyer.ps1' -CandidateRoot $root
    }
    'build' {
        $out = Join-Path $env:TEMP 'lan793-build-f9-20261112'
        $null = Get-Item -LiteralPath $env:TEMP
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $out -CompileTimeoutSeconds 120
    }
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output ('CHECK_793_COMPLETED suite=' + $Suite)
