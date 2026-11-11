param([string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory).TrimEnd('\') }
    else { Join-Path $tempRoot ('etgm-corpse-grace-747-' + [guid]::NewGuid().ToString('N')) }
if ([IO.Path]::GetDirectoryName($out) -ne $tempRoot) { throw 'OUTPUT_NOT_TEMP_CHILD' }
if (Test-Path -LiteralPath $out) { throw 'OUTPUT_NOT_FRESH' }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

function Read-Method([string]$source, [string]$signature) {
    $start = $source.IndexOf($signature, [StringComparison]::Ordinal)
    if ($start -lt 0) { throw "Missing source method: $signature" }
    $open = $source.IndexOf('{', $start)
    $end = $open + 1
    $depth = 1
    while ($end -lt $source.Length -and $depth -gt 0) {
        if ($source[$end] -eq '{') { $depth++ }
        elseif ($source[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced source method: $signature" }
    $source.Substring($start, $end - $start)
}

$mod = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $project 'src\EtgMultiplayerWorld.cs'))
$tick = Read-Method $mod 'private void TickEnemyGhosts(float dt)'
$expire = Read-Method $world 'private void ExpireCorpseGraces()'
$graceStart = $world.IndexOf('private const float CorpseGraceSeconds = ', [StringComparison]::Ordinal)
if ($graceStart -lt 0) { throw 'Missing product grace fields.' }
$graceEnd = $world.IndexOf($expire, [StringComparison]::Ordinal) + $expire.Length
$grace = $world.Substring($graceStart, $graceEnd - $graceStart)
$generated = "using System; using System.Collections.Generic; using UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n$grace`n$tick`n} }"

# Exclusive TEMP output; no game assemblies, repository build/ or local/ artifacts.
$null = Get-Item -LiteralPath $tempRoot
$null = New-Item -ItemType Directory -Path $out
$owner = (Get-Acl -LiteralPath $out).Owner
Write-Output "CORPSE-GRACE output=$out"
$sourcePath = Join-Path $out 'CorpseGrace.generated.cs'
$exe = Join-Path $out 'EnemyCorpseGraceTests.exe'
try {
    [IO.File]::WriteAllText($sourcePath, $generated)
    $compileLog = @(& $compiler /nologo /noconfig /utf8output /codepage:65001 /langversion:5 "/out:$exe" $sourcePath (Join-Path $project 'tests\EnemyCorpseGraceTests.cs') 2>&1)
    $compileExit = $LASTEXITCODE
    $compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
    $compileLog | Write-Output
    if ($compileExit -ne 0) { throw "Corpse grace compilation failed (exit $compileExit). Logs: $out" }
    $testLog = @(& $exe 2>&1)
    $testExit = $LASTEXITCODE
    $testLog | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
    $testLog | Write-Output
    if ($testExit -ne 0) { throw "Corpse grace regression failed (exit $testExit). Logs: $out" }
} finally {
    # Delete only this invocation's generated source/executable, after synchronous processes exit.
    # Retain small compiler/test logs on either pass or failure; never sweep TEMP or local/.
    $ancestor = Get-Item -LiteralPath $out
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Cleanup blocked by reparse ancestor: $($ancestor.FullName)"
        }
        $ancestor = $ancestor.Parent
    }
    if ((Get-Acl -LiteralPath $out).Owner -ne $owner) { throw 'OUTPUT_OWNER_CHANGED' }
    $consumers = @(Get-CimInstance Win32_Process | Where-Object { $_.ProcessId -ne $PID -and
        (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
         ($_.CommandLine -and $_.CommandLine.IndexOf($out, [StringComparison]::OrdinalIgnoreCase) -ge 0)) })
    if ($consumers.Count) { throw 'OUTPUT_HAS_LIVE_CONSUMER' }
    foreach ($path in @($sourcePath, $exe)) {
        if (Test-Path -LiteralPath $path) {
            if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Cleanup blocked by reparse file: $path"
            }
            if ((Get-Acl -LiteralPath $path).Owner -ne $owner) { throw "SCRATCH_OWNER_MISMATCH: $path" }
            Remove-Item -LiteralPath $path -Confirm:$false
        }
    }
    Write-Output "CORPSE-GRACE cleanup=generated source/executable removed; retained compiler/test logs in $out"
}
