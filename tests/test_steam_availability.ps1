param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $project ('build\next-round\steam-availability-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build\next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output outside build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists, refusing overwrite.' }
$null = New-Item -ItemType Directory -Path $out
$bridge = Join-Path $project 'src/EtgMultiplayerSteamBridge.cs'
$menu = Join-Path $project 'src/EtgMultiplayerMenu.cs'
$selected = [ordered]@{}
$selected[$bridge] = @('SteamRuntimeReady', 'InstallSteamBridge', 'UninstallSteamBridge',
    'RetrySteamAvailability', 'RefreshSteamEntryButton', 'RefreshSteamMenuStatus',
    'SteamAvailabilityDetail', 'SteamStatusText')
$selected[$menu] = @('OpenNativeNetworkMenu')
$pieces = New-Object System.Collections.Generic.List[string]
$pieces.Add("using System;`nusing System.Reflection;`nusing System.Globalization;`nusing Steamworks;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {")
foreach ($file in $selected.Keys) {
    $body = [IO.File]::ReadAllText($file)
    foreach ($name in $selected[$file]) {
        $pattern = '(?ms)^        private [^\r\n]*\b' + [regex]::Escape($name) + '\([^\r\n]*\).*?^        \}'
        $matches = [regex]::Matches($body, $pattern)
        $expected = if ($name -eq 'SteamRuntimeReady') { 2 } else { 1 }
        if ($matches.Count -ne $expected) { throw "Method extraction mismatch: $file $name" }
        foreach ($match in $matches) { $pieces.Add($match.Value) }
    }
}
$pieces.Add('} }')
$extracted = Join-Path $out 'SteamAvailabilityProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"), (New-Object Text.UTF8Encoding($false)))
$menuBody = [IO.File]::ReadAllText($menu)
$setView = [regex]::Match($menuBody, '(?ms)^        private void SetNetworkMenuView\(.*?^        \}').Value
if ($setView -notmatch 'RefreshSteamEntryButton\(\);') { throw 'View transitions must use the shared Steam entry refresh.' }
$bridgeBody = [IO.File]::ReadAllText($bridge)
$tick = [regex]::Match($bridgeBody, '(?ms)^        private void TickSteamBridge\(.*?^        \}').Value
if ($tick -notmatch 'RetrySteamAvailability\(\)' -or $tick -notmatch 'RefreshSteamMenuStatus\(\)') {
    throw 'Availability retry/menu refresh must be driven by the product tick.'
}
$sources = @(
    (Join-Path $project 'src/EtgMultiplayerTransport.cs'),
    (Join-Path $project 'src/EtgMultiplayerSteamLobby.cs'),
    # Plan 6.4 per-attempt record: Unity-free, and the bridge's install/uninstall paths touch it.
    (Join-Path $project 'src/EtgMultiplayerSteamConnectFlow.cs'),
    (Join-Path $PSScriptRoot 'SteamAvailabilityTests.cs'),
    $extracted
)
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'SteamAvailabilityTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 -target:exe "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw 'Availability tests compile failed.' }
$log = @(& $exe)
$code = $LASTEXITCODE
$log | Out-File -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | ForEach-Object { Write-Output $_ }
@($sources + @($bridge, $menu, $PSCommandPath)) |
    ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding utf8
Write-Output "STEAM_AVAILABILITY_OUTPUT $out"
if ($code -ne 0) { throw 'Availability tests failed.' }
