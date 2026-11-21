param(
    [Parameter(Mandatory)][string]$HarmonyDirectory,
    [string]$Source = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src'),
    [string]$Out
)

. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$Source = (Resolve-Path -LiteralPath $Source).Path
$HarmonyDirectory = (Resolve-Path -LiteralPath $HarmonyDirectory).Path
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$framework = Split-Path -Parent $compiler
$run = New-OfflineFixture $Out 'etgm-1372-offline-'
try {
    foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        Copy-Item -LiteralPath (Join-Path $HarmonyDirectory $name) -Destination $run.Scratch
    }
    $executable = Join-Path $run.Scratch 'LichParadoxProgressTests.exe'
    $arguments = @('/nologo', '/noconfig', '/utf8output', '/codepage:65001', '/langversion:5', '/optimize-',
        '/main:LichParadoxProgressTests', "/out:$executable", "/reference:$(Join-Path $run.Scratch '0Harmony.dll')",
        "/reference:$(Join-Path $framework 'System.dll')", "/reference:$(Join-Path $framework 'System.Core.dll')",
        (Join-Path $Source 'EtgMultiplayerBossFlagProgress.cs'), (Join-Path $Source 'EtgMultiplayerProtocol.cs'),
        (Join-Path $Source 'EtgMultiplayerTransportPolicy.cs'), (Join-Path $Source 'EtgMultiplayerReliableStream.cs'),
        (Join-Path $PSScriptRoot 'BossFlagProgressTests.cs'), (Join-Path $PSScriptRoot 'LichParadoxProgressTests.cs'))
    $compile = Invoke-OfflineFixtureProcess -Run $run -File $compiler -Arguments $arguments -Name 'compile'
    if ($compile.ExitCode -ne 0) { throw "Fixture compilation failed; see $($run.Output)\compile.log." }
    $test = Invoke-OfflineFixtureProcess -Run $run -File $executable -Arguments @() -Name 'test'
    Write-Output $test.Text
    if ($test.ExitCode -ne 0) { throw "Fixture failed; see $($run.Output)\test.log." }
} finally {
    Remove-OfflineFixtureScratch $run
}
Write-Output 'PASS_OFFLINE_NOT_NATIVE: real Harmony on a CLR iterator; no game assembly or older test entry point executed.'
