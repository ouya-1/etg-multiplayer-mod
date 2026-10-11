# Floor-specific wrapper for the existing actual-product generation scheduler regression.
# Only the fixture's wire revision is rebound to the frozen product revision; no shared file changes.
param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('local/floor-readiness-scheduler-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $out) { throw "Refusing to overwrite evidence: $out" }
$null = New-Item -ItemType Directory -Path $out
$inputs = @((Join-Path $project 'src/EtgMultiplayerGenerationAuthority.cs'),
    (Join-Path $project 'src/EtgMultiplayerProtocol.cs'), (Join-Path $PSScriptRoot 'GenAuthoritySchedulerTests.cs'), $PSCommandPath)
$manifest = @($inputs | ForEach-Object {
    $copy = Join-Path $out (Split-Path -Leaf $_)
    Copy-Item -LiteralPath $_ -Destination $copy
    [ordered]@{source=$_;snapshot=$copy;sha256=(Get-FileHash -LiteralPath $copy).Hash}
})
$body = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerGenerationAuthority.cs'))
$protocol = [IO.File]::ReadAllText((Join-Path $out 'EtgMultiplayerProtocol.cs'))
$revision = [regex]::Match($protocol,'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Missing frozen protocol revision.' }
$parts = @('using System; using System.Collections.Generic; public partial class Product {')
foreach ($name in @('TickGenAuthorityBroadcast','GenAuthorityPeerWaiting','TickGenAuthorityLegacyBroadcast','BuildGenAuthorityPacket')) {
    $matches = [regex]::Matches($body,'(?ms)^        private [^\r\n]*\b' + $name + '\([^\r\n]*\).*?^        \}')
    if ($matches.Count -ne 1) { throw "Actual method extraction mismatch: $name" }
    $parts += $matches[0].Value
}
$state = [regex]::Matches($body,'(?ms)^        private sealed class GenAuthoritySendState.*?^        \}')
if ($state.Count -ne 1) { throw 'Actual state extraction mismatch.' }
$parts += $state[0].Value
$parts += '}'
$generated = Join-Path $out 'ProductMethods.cs'
[IO.File]::WriteAllText($generated, ($parts -join "`n"), [Text.UTF8Encoding]::new($false))
$fixture = [IO.File]::ReadAllText((Join-Path $out 'GenAuthoritySchedulerTests.cs'))
if ([regex]::Matches($fixture,'ProtocolRevision = \d+').Count -ne 1) { throw 'Fixture protocol declaration mismatch.' }
$fixture = [regex]::Replace($fixture,'ProtocolRevision = \d+',('ProtocolRevision = ' + $revision))
$boundFixture = Join-Path $out 'FloorSchedulerBoundFixture.cs'
[IO.File]::WriteAllText($boundFixture,$fixture,[Text.UTF8Encoding]::new($false))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'FloorSchedulerTests.exe'
$args = @('-nologo','-utf8output','-langversion:5',('-out:' + $exe),$generated,$boundFixture)
$compile = @(& $csc @args 2>&1)
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8NoBOM
$testExit = $null
$output = @()
if ($compileExit -eq 0) {
    $output = @(& $exe 2>&1)
    $testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8NoBOM
}
$pass = $compileExit -eq 0 -and $testExit -eq 0
[ordered]@{passed=$pass;out=$out;protocol=[int]$revision;inputs=$manifest;command=(@($csc)+$args);
    compileExit=$compileExit;testExit=$testExit;output=$output;nativeUnityExecution=$false;
    fixtureBinding='Only ProtocolRevision literal is rebound; original shared fixture snapshot retained';
    executableSha256=$(if (Test-Path -LiteralPath $exe) { (Get-FileHash -LiteralPath $exe).Hash } else { $null })
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
$output | Write-Output
Write-Output "FLOOR-SCHEDULER evidence=$out compileExit=$compileExit testExit=$testExit protocol=$revision"
if (-not $pass) { throw 'Floor scheduler product-path regression failed.' }
