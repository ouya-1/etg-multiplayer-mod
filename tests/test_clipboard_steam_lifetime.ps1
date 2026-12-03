#requires -Version 7.0
param([string]$OutputDirectory)
. (Join-Path $PSScriptRoot 'steam-evidence/OfflineFixture.ps1')
$project = Split-Path -Parent $PSScriptRoot
$run = New-OfflineFixture $OutputDirectory 'etgm-clipboard-steam-lifetime-'
try {
    $clipboard = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerClipboard.cs'))
    $interop = '(?m)^        \[DllImport\("\w+\.dll"\)\] private static extern (?<type>\w+) (?<name>\w+)\((?<args>[^)]*)\);'
    $boundaries = [regex]::Matches($clipboard, $interop)
    if ($boundaries.Count -ne 11) { throw 'Clipboard entry point projection incomplete.' }
    $clipboard = [regex]::Replace($clipboard, $interop, {
        param($match)
        $names = @(foreach ($argument in ($match.Groups['args'].Value -split ',')) {
            if ($argument.Trim()) { ($argument.Trim() -split ' ')[-1] }
        }) -join ', '
        $name = $match.Groups['name'].Value
        "        private static $($match.Groups['type'].Value) $name($($match.Groups['args'].Value)) { return ClipboardWin32Fixture.$name($names); }"
    })
    $source = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerSteamBridge.cs'))
    $pool = [regex]::Match($source, '(?ms)^        private sealed class SteamLobbyCalls<T>\s*\{.*?^        \}')
    if (!$pool.Success) { throw 'Product lobby call pool missing.' }
    $clipboardFile = Join-Path $run.Scratch 'ClipboardBridge.cs'
    $poolFile = Join-Path $run.Scratch 'SteamLobbyCalls.cs'
    [IO.File]::WriteAllText($clipboardFile, $clipboard)
    [IO.File]::WriteAllText($poolFile, ('using System; using System.Collections.Generic; using Steamworks; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + $pool.Value + '}}'))
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
    $exe = Join-Path $run.Scratch 'Lifetime.exe'
    $build = Invoke-OfflineFixtureProcess $run $compiler @('-nologo', '-langversion:5', '-codepage:65001', "-out:$exe", $clipboardFile, $poolFile, (Join-Path $PSScriptRoot 'ClipboardAndSteamCallTests.cs')) 'compile'
    if ($build.ExitCode) { throw $build.Text }
    $result = Invoke-OfflineFixtureProcess $run $exe @() 'lifetime'
    if ($result.ExitCode) { throw $result.Text }
    Write-Output $result.Text
} finally { Remove-OfflineFixtureScratch $run }
