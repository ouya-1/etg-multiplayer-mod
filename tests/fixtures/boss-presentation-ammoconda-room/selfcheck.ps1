#Requires -Version 7.0
# Offline self-check for the Bashellisk observation state machine (issue 85).
# Extracts the Unity-free block between the selfcheck-state markers from the observer file,
# compiles it with a synthetic frame-sequence driver and asserts that all five groups produce
# real values, plus negative controls where one key input is removed (must be reported, not 0).
param([string]$Out = '', [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '../../..')).Path)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $Root).Path
$fixture = $PSScriptRoot
$observer = Join-Path $fixture 'RealPlayBossPresentationBashellisk.cs'
$driver = Join-Path $fixture 'BashelliskSelfCheck.cs'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
if ($Out) { $work = [IO.Path]::GetFullPath($Out) } else { $work = Join-Path $root ('build/lane-85-a2/offline-gates/selfcheck-' + $stamp) }
if (Test-Path -LiteralPath $work) { throw 'Self-check work directory must be fresh.' }
$null = New-Item -ItemType Directory -Path $work
$text = [IO.File]::ReadAllText($observer)
$start = $text.IndexOf('// >>> selfcheck-state')
$end = $text.IndexOf('// <<< selfcheck-state')
if ($start -lt 0 -or $end -lt 0 -or $end -le $start) { throw 'selfcheck-state markers missing from the observer.' }
$block = $text.Substring($start, $end - $start)
$stateFile = Join-Path $work 'state.g.cs'
$header = 'using System;' + [Environment]::NewLine + 'using System.Collections.Generic;' + [Environment]::NewLine + 'using System.Globalization;' + [Environment]::NewLine
[IO.File]::WriteAllText($stateFile, $header + 'public sealed partial class RealPlayProbe' + [Environment]::NewLine + '{' + [Environment]::NewLine + $block + [Environment]::NewLine + '}' + [Environment]::NewLine, [Text.UTF8Encoding]::new($false))
Copy-Item -LiteralPath $driver -Destination (Join-Path $work 'BashelliskSelfCheck.cs')
$game = $null
$probe = $root
for ($i = 0; $i -lt 6 -and $probe; $i++) { if (Test-Path -LiteralPath (Join-Path $probe 'EtG_Data')) { $game = $probe; break }; $probe = Split-Path -Parent $probe }
if (-not $game) { throw 'Cannot locate the game root (EtG_Data).' }
$managed = Join-Path (Join-Path $game 'EtG_Data') 'Managed'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $work 'BashelliskSelfCheck.exe'
$args = @('-nologo','-noconfig','-nostdlib+','-codepage:65001','-langversion:5','-target:exe', ('-out:' + $exe),
    ('-r:' + (Join-Path $managed 'mscorlib.dll')), ('-r:' + (Join-Path $managed 'System.dll')), ('-r:' + (Join-Path $managed 'System.Core.dll')),
    $stateFile, (Join-Path $work 'BashelliskSelfCheck.cs'))
$compile = (& $csc @args 2>&1 | Out-String)
$compileExit = $LASTEXITCODE
$positive = ''
$negative = ''
$positiveExit = 127
$negativeExit = 127
if ($compileExit -eq 0) {
    $positive = (& $exe 2>&1 | Out-String)
    $positiveExit = $LASTEXITCODE
    $negative = ''
    $negativeExit = 0
    foreach ($mode in @('--omit-pickups','--omit-segments','--omit-streams','--omit-fixture-health')) {
        $one = (& $exe $mode 2>&1 | Out-String)
        if ($LASTEXITCODE -ne 0) { $negativeExit = $LASTEXITCODE }
        $negative += ('[' + $mode + ']' + [Environment]::NewLine + $one)
    }
}
$status = 'FAIL'
if ($compileExit -eq 0 -and $positiveExit -eq 0 -and $negativeExit -eq 0 -and $positive -match 'SELFCHECK-PASS' -and $negative -match 'SELFCHECK-NEG-PASS') { $status = 'PASS' }
$result = [ordered]@{
    schema = 1
    gate = 'observer-selfcheck'
    status = $status
    compileExit = $compileExit
    compileOutput = ($compile -split [Environment]::NewLine | Where-Object { $_ -match 'error CS' })
    positiveExit = $positiveExit
    positiveOutput = ($positive -split [Environment]::NewLine | Where-Object { $_ -match 'SELFCHECK-|OBSERVATION-GATE-CHECKS' })
    negativeExit = $negativeExit
    negativeOutput = ($negative -split [Environment]::NewLine | Where-Object { $_ -match 'SELFCHECK-|OBSERVATION-GATE-CHECKS' })
    workDirectory = $work
    nativeExecution = $false
    builtAt = (Get-Date -Format 'o')
}
$result | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $work 'selfcheck.json') -Encoding utf8NoBOM
[pscustomobject]$result | ConvertTo-Json -Depth 5
if ($status -ne 'PASS') { Write-Output $compile; Write-Output $positive; Write-Output $negative; exit 1 }
exit 0
