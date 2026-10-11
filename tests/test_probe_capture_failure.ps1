$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
. (Join-Path $PSScriptRoot 'ProbeRunRules.ps1')
$root = Join-Path (Split-Path -Parent $PSScriptRoot) ('build\capture-failure-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[IO.Directory]::CreateDirectory($root) | Out-Null
$path = Join-Path $root 'capture.stderr.txt'
$writer = $null
try {
    $writer = [IO.File]::Open($path, [IO.FileMode]::Create, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    $bytes = [Text.Encoding]::UTF8.GetBytes("Desktop capture batch exceeded time bound`nCAPTURE_DIAGNOSTIC sequence=56")
    $writer.Write($bytes, 0, $bytes.Length)
    $writer.Flush()
    $failure = Get-ProbeCaptureFailure -Role B -ErrorPath $path
    if ($failure -cne "DESKTOP_CAPTURE_FAILED B: Desktop capture batch exceeded time bound`nCAPTURE_DIAGNOSTIC sequence=56") {
        throw "Shared writer diagnostic lost: $failure"
    }
} finally {
    if ($null -ne $writer) { $writer.Dispose() }
}
try {
    $writer = [IO.File]::Open($path, [IO.FileMode]::Open, [IO.FileAccess]::Write, [IO.FileShare]::None)
    $failure = Get-ProbeCaptureFailure -Role B -ErrorPath $path
    if (-not $failure.StartsWith('DESKTOP_CAPTURE_FAILED B: capture stderr unavailable:')) {
        throw "Exclusive lock masked capture failure: $failure"
    }
} finally {
    if ($null -ne $writer) { $writer.Dispose() }
}
$failure = Get-ProbeCaptureFailure -Role A -ErrorPath (Join-Path $root 'missing.txt')
if (-not $failure.StartsWith('DESKTOP_CAPTURE_FAILED A: capture stderr unavailable:')) {
    throw "Missing stderr masked capture failure: $failure"
}
$empty = Join-Path $root 'empty.txt'
[IO.File]::WriteAllText($empty, '')
if ((Get-ProbeCaptureFailure -Role A -ErrorPath $empty) -cne 'DESKTOP_CAPTURE_FAILED A: capture stderr empty') {
    throw 'Empty stderr lost capture failure'
}
$runner = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'run_real_play_probe.ps1'))
if (-not $runner.Contains('throw (Get-ProbeCaptureFailure -Role $owner.Role -ErrorPath')) {
    throw 'Runner does not preserve capture failure classification'
}
[IO.File]::WriteAllText((Join-Path $root 'result.txt'), 'PASS shared writer, exclusive lock, missing, empty and runner wiring')
Write-Host "PASS $root"
