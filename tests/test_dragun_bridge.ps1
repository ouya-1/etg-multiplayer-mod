param([switch]$CompareBaseline)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\dragun-bridge-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$environment = Join-Path $project 'src\EtgMultiplayerEnvironment.cs'
$protocol = Join-Path $project 'src\EtgMultiplayerProtocol.cs'
$bridge = Join-Path $project 'src\EtgMultiplayerDragunBridge.cs'
$fixture = Join-Path $PSScriptRoot 'DragunBridgeTests.cs'
if ($CompareBaseline) {
    $baseline = Join-Path $run 'baseline'
    $null = New-Item -ItemType Directory -Path $baseline
    foreach ($name in 'EtgMultiplayerEnvironment.cs', 'EtgMultiplayerDragunBridge.cs') {
        git -C $project show "db9d91da:src/$name" | Set-Content -LiteralPath (Join-Path $baseline $name)
        if ($LASTEXITCODE) { throw "Missing baseline $name" }
    }
}
Copy-Item -LiteralPath $environment, $protocol, $bridge, $fixture -Destination $run
function Project-Environment([string]$source, [string]$destination) {
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($match in [regex]::Matches($body, '(?m)^        private const (?:byte|int) [^\r\n;]+;')) {
    $pieces.Add($match.Value)
}
$columnCounter = [regex]::Matches($body, '(?m)^        private long environmentColumnRegressions;')
if ($columnCounter.Count -ne 1) { throw 'Column diagnostic extraction mismatch' }
$pieces.Add($columnCounter[0].Value)
$revision = [regex]::Match([IO.File]::ReadAllText($protocol), 'public const byte Revision = (\d+);')
if (-not $revision.Success) { throw 'Missing protocol revision' }
$pieces.Add('private const byte ProtocolRevision = ' + $revision.Groups[1].Value + ';')
foreach ($name in @('PublishEnvironmentState', 'BuildEnvironmentStatePacket', 'HandleEnvironmentState', 'EnvironmentReplayAllowed',
        'ClearPendingEnvironmentReplay', 'EnvironmentReplayEpisodeClear')) {
    $matches = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^)]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$state = [regex]::Matches($body, '(?ms)^        private sealed class EnvironmentState.*?^        \}')
if ($state.Count -ne 1) { throw 'Environment state extraction mismatch' }
$pieces.Add($state[0].Value)
$resend = [regex]::Match($body, '(?ms)^            foreach \(EnvironmentState state in environmentStates.Values\)\s*\{\s*if \(state.lastStatus == EnvironmentChestFuseLit.*?^            \}')
if (!$resend.Success -or !$resend.Value.Contains('PublishEnvironmentState(state, state.lastStatus, state.switchDirection);')) {
    throw 'Terminal retransmission extraction mismatch'
}
$pieces.Add('private void RepublishTerminalStates() {' + $resend.Value + '}')
$pieces.Add('}}')
[IO.File]::WriteAllText($destination, ($pieces -join "`r`n"))
}
$extracted = Join-Path $run 'EnvironmentMethods.cs'
Project-Environment $environment $extracted
$copiedBridge = Join-Path $run 'EtgMultiplayerDragunBridge.cs'
$copiedFixture = Join-Path $run 'DragunBridgeTests.cs'
$exe = Join-Path $run 'DragunBridgeTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $copiedBridge $copiedFixture
if ($LASTEXITCODE -ne 0) { throw "Bridge compilation failed: $run" }
@($environment, $protocol, $bridge, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Bridge regression failed: $run" }
$original = [IO.File]::ReadAllText($copiedBridge)
$before = 'state.terminalTrigger = true;'
if (-not $original.Contains($before)) { throw 'Idempotence mutation target missing' }
$mutant = Join-Path $run 'missing-terminal-guard.cs'
[IO.File]::WriteAllText($mutant, $original.Replace($before, 'state.terminalTrigger = false;'))
$mutantExe = Join-Path $run 'missing-terminal-guard.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo "-out:$mutantExe" $extracted $mutant $copiedFixture
if ($LASTEXITCODE -ne 0) { throw 'Mutation compilation failed' }
$output = @(& $mutantExe)
$exit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $run 'missing-terminal-guard.log') -Encoding utf8
if ($exit -eq 0 -or $output -notcontains 'FAIL duplicate snapshot does not replay bridge twice') { throw 'Idempotence mutation was not caught' }
if ($CompareBaseline) {
    $baselineProjection = Join-Path $baseline 'EnvironmentMethods.cs'
    Project-Environment (Join-Path $baseline 'EtgMultiplayerEnvironment.cs') $baselineProjection
    foreach ($mode in 'baseline', 'candidate') {
        $dll = Join-Path $run "BridgeDiscovery-$mode.dll"
        $inputs = if ($mode -eq 'baseline') { $baselineProjection; Join-Path $baseline 'EtgMultiplayerDragunBridge.cs' }
            else { $extracted; $copiedBridge }
        & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -optimize+ -target:library "-out:$dll" @inputs $copiedFixture
        if ($LASTEXITCODE -ne 0) { throw "Bridge benchmark compilation failed: $mode" }
        $method = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin').GetMethod('RunBridgeDiscoveryBenchmark')
        Write-Output "BRIDGE-BENCHMARK $mode"
        $result = $method.Invoke($null, @(($mode -eq 'baseline')))
        if ($result) { throw "Bridge discovery benchmark failed ($mode, check $result)" }
    }
}
Write-Output "DRAGUN-BRIDGE-EVIDENCE $run"
