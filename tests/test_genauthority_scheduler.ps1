$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\genauthority-scheduler-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$source = Join-Path $project 'src\EtgMultiplayerGenerationAuthority.cs'
$body = [IO.File]::ReadAllText($source)
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; public partial class Product {')
foreach ($name in @('TickGenAuthorityBroadcast', 'GenAuthorityPeerWaiting', 'TickGenAuthorityLegacyBroadcast', 'BuildGenAuthorityPacket')) {
    $matches = [regex]::Matches($body, '(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Method extraction mismatch: $name" }
    $pieces.Add($matches[0].Value)
}
$state = [regex]::Matches($body, '(?ms)^        private sealed class GenAuthoritySendState.*?^        \}')
if ($state.Count -ne 1) { throw 'State extraction mismatch' }
$pieces.Add($state[0].Value)
$pieces.Add('}')
$extracted = Join-Path $run 'ProductMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$fixture = Join-Path $PSScriptRoot 'GenAuthoritySchedulerTests.cs'
$exe = Join-Path $run 'SchedulerTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -codepage:65001 -langversion:5 "-out:$exe" $extracted $fixture
if ($LASTEXITCODE -ne 0) { throw "Scheduler compilation failed: $run" }
@($source, $fixture, $PSCommandPath, $extracted) | ForEach-Object { Get-FileHash -LiteralPath $_ } |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if ($LASTEXITCODE -ne 0) { throw "Scheduler regression failed: $run" }
Write-Output "GENAUTH-SCHEDULER-EVIDENCE $run"
