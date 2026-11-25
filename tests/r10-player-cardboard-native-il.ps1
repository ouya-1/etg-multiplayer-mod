param(
    [Parameter(Mandatory)][string]$ProductPath,
    [string]$GameRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$run = New-OfflineFixture $OutputDirectory 'etgm-r10-cardboard-il-'
$result = [ordered]@{ status = 'blocked'; productPath = [IO.Path]::GetFullPath($ProductPath);
    actualNativeIl = $true; nativeUnityExecution = $false; runs = $run.Runs }
$failure = $null
try {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $core = Join-Path $GameRoot 'BepInEx/core'
    $references = @('0Harmony.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll', 'Mono.Cecil.dll' |
        ForEach-Object { '-r:' + (Join-Path $core $_) })
    $exe = Join-Path $run.Scratch 'R10CardboardNativeIl.exe'
    $arguments = @('-nologo', '-noconfig', '-langversion:5', '-target:exe', '-utf8output', "-out:$exe",
        "-r:$framework/System.dll", "-r:$framework/System.Core.dll", (Join-Path $PSScriptRoot 'r10-player-cardboard-native-il.cs')) + $references
    $compile = Invoke-OfflineFixtureProcess $run (Join-Path $framework 'csc.exe') $arguments 'compile'
    if ($compile.ExitCode -ne 0) { Write-Output $compile.Text; throw 'Native cardboard IL fixture compile failed.' }
    $test = Invoke-OfflineFixtureProcess $run $exe @($result.productPath, $GameRoot) 'test'
    Write-Output ($test.Text -split "`r?`n" | Where-Object { $_ -match '^(FAIL |R10_CARDBOARD_NATIVE_IL )' })
    if ($test.Text -notmatch 'R10_CARDBOARD_NATIVE_IL checks=(\d+) failures=(\d+)') { Write-Output $test.Text; throw 'Native cardboard IL fixture summary missing.' }
    $result.checks = [int]$Matches[1]; $result.failures = [int]$Matches[2]
    if ($test.ExitCode -ne 0 -or $result.failures -ne 0) { throw 'Native cardboard IL fixture failed.' }
    $result.status = 'passed'
} catch {
    $failure = $_; $result.error = $_.Exception.Message
} finally {
    try { Remove-OfflineFixtureScratch $run; $result.cleanup = 'passed' }
    catch { $result.cleanup = 'blocked'; $result.cleanupError = $_.Exception.Message; if (!$failure) { $failure = $_ } }
    $result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run.Output 'result.json')
}
if ($failure) { Write-Error $failure; exit 1 }
