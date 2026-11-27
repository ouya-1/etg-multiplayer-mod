#requires -Version 7.0
param(
    [string]$Current = (Join-Path $env:TEMP 'etgm-1926-native-int1'),
    [string]$Previous = (Join-Path $env:TEMP 'etgm-1922-native-int1'),
    [string]$Warmup = (Join-Path $env:TEMP 'etgm-1920-native-int-final')
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$run = [IO.Directory]::CreateTempSubdirectory('etgm-1926-runtime-').FullName
$owner = (Get-Acl -LiteralPath $run).Owner
Write-Output "Runtime fixture: $run (bridge inputs remain read-only)"
Add-Type -AssemblyName Microsoft.CodeAnalysis.CSharp
function Get-Members([string]$path, [string[]]$names, [switch]$Except) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText((Join-Path $project $path)))
    $class = $tree.GetRoot().DescendantNodes() | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' -and $_.Members }
    foreach ($m in $class.Members) {
        $selected = $m.Identifier.ValueText -cin $names -or @($m.Declaration.Variables.Identifier.ValueText | Where-Object { $_ -cin $names }).Count -gt 0
        if ($selected -ne $Except.IsPresent) { $m.ToString() }
    }
}
$members = @(
    # Reuse the CLI fixture's config/log/UDP fields, not its copy of the product's default.
    Get-Members 'tests/LanCommandLineTests.cs' @('SteamBackendKind','requestedSteamBackend','Check','Main','checks') -Except
    Get-Members 'src/EtgMultiplayerMod.cs' @('requestedSteamBackend','SelectedSteamBackendKind','ActiveSteamTransportCapability','ParseArgs','ParseConnectTarget')
    Get-Members 'src/EtgMultiplayerSteamBridge.cs' @('InstallSteamSocketsBackend','SteamAvailabilityDetail')
)
$source = Join-Path $run 'Members.cs'; $exe = Join-Path $run 'Suite.exe'
[IO.File]::WriteAllText($source, ('using System; using System.Net; using System.Net.Sockets; using System.Collections.Generic; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '}}'))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$files = @($source, (Join-Path $PSScriptRoot 'SteamGameBridgeTests.cs'))
foreach ($name in 'SteamGameBridge','EtgMultiplayerSteamSocketsNative','EtgMultiplayerTransport','EtgMultiplayerProtocol','EtgMultiplayerReliableStream') { $files += Join-Path $project "src/$name.cs" }
& $compiler -nologo -nowarn:0414,0649 -langversion:5 -codepage:65001 -platform:x64 "-out:$exe" @files
if ($LASTEXITCODE) { throw 'Runtime fixture compile failed' }
function Invoke-Case { & $exe @args; if ($LASTEXITCODE) { throw "Failed: $args" } }
Invoke-Case cli sns2 none
Invoke-Case cli p2p1 none -etgm-steam-backend p2p
Invoke-Case cli p2p1 127.0.0.1:7777 -etgm-steam-backend LEGACY -etgm-connect 127.0.0.1
Invoke-Case cli sns2 127.0.0.1:7777 -etgm-steam-backend sockets -etgm-connect 127.0.0.1
Invoke-Case cli sns2 none -etgm-steam-backend unknown
Invoke-Case current $Current 2026112704
Invoke-Case old $Previous 2026112703
Invoke-Case old $Warmup 2026112702
Invoke-Case missing (Join-Path $run 'absent')
$dll = 'etgm_steamnet_bridge.dll'
$pair = Join-Path $run 'pair'; $null = New-Item -ItemType Directory -Path $pair
Copy-Item -LiteralPath (Join-Path $Previous $dll) -Destination $pair
Invoke-Case nostamp $pair
Copy-Item -LiteralPath (Join-Path $Current ($dll + '.build.txt')) -Destination $pair
Invoke-Case mixed $pair
# No implicit cleanup on a failed check. On success remove only these known private outputs.
for ($ancestor = Get-Item -LiteralPath $pair; $ancestor; $ancestor = $ancestor.Parent) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse ancestor prevents cleanup' }
}
$owned = @($source, $exe, (Join-Path $pair $dll), (Join-Path $pair ($dll + '.build.txt')), $pair, $run)
foreach ($path in $owned) {
    if ((Get-Acl -LiteralPath $path).Owner -ne $owner -or ((Get-Item -LiteralPath $path -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Unexpected fixture owner/path' }
}
if (Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($run+'\',[StringComparison]::OrdinalIgnoreCase)) -or ($_.CommandLine -and $_.CommandLine.Contains($run))) }) { throw 'Fixture still in use' }
foreach ($path in $owned) { Remove-Item -LiteralPath $path -Confirm:$false }
'PASS: CLI + game loader; no Unity, Steam SDK, connection, package or deployment.'
