param(
    [Parameter(Mandatory)][string]$CandidateRoot,
    [Parameter(Mandatory)][ValidateSet('text', 'directory', 'build')][string]$Suite
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $CandidateRoot).Path
switch ($Suite) {
    'text' {
        $out = Join-Path $root 'build\lan802-text-20261112-f9'
        & (Join-Path $root 'tests\test_steam_room_text.ps1') -Root $root -Out $out
    }
    'directory' {
        $out = Join-Path $env:TEMP 'lan802-directory-20261112-f9'
        & (Join-Path $root 'tests\test_steam_directory.ps1') -SourceRoot $root -Out $out
        $result = [IO.File]::ReadAllText((Join-Path $out 'result.json')) | ConvertFrom-Json
        if ($result.status -ne 'passed' -or $result.compileExit -ne 0 -or $result.testExit -ne 0 -or $result.cleanup -ne 'completed') { throw 'DIRECTORY_NOT_PASSED' }
    }
    'build' {
        $out = Join-Path $env:TEMP 'lan802-build-f9-20261112'
        if (Test-Path -LiteralPath $out) { throw 'OUTPUT_ALREADY_EXISTS' }
        & 'G:\SteamLibrary\steamapps\common\Enter the Gungeon\multiplayer_mod\tools\build_review_candidate.ps1' -SourceDirectory (Join-Path $root 'src') -OutputDirectory $out -CompileTimeoutSeconds 120
    }
}
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output ('CHECK_802_COMPLETED suite=' + $Suite)
