param([switch]$NoMutations)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }

$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$fixture = Join-Path $tempRoot ('enemy-explosion-issue11-' + [guid]::NewGuid().ToString('N'))
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$stamp = Get-Date -Format 'yyyyMMdd-HHmmssfff'
$localDir = Join-Path $project ('local\issue11-' + $stamp + '-' + [guid]::NewGuid().ToString('N').Substring(0, 8))
$resultPath = Join-Path $localDir 'result.json'

function Assert-Under([string]$path, [string]$root, [string]$label) {
    $full = [IO.Path]::GetFullPath($path)
    $rootFull = [IO.Path]::GetFullPath($root).TrimEnd('\')
    if (-not $full.StartsWith($rootFull + '\', [StringComparison]::OrdinalIgnoreCase)) { throw "PATH_ESCAPES_ROOT($label): $full" }
    return $full
}
function Assert-NoReparseAncestors([string]$path) {
    $current = [IO.Path]::GetFullPath($path)
    while ($true) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_ANCESTOR: $current" }
        }
        $parent = [IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
}
function Assert-TreeNoReparse([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return }
    foreach ($item in Get-ChildItem -LiteralPath $root -Recurse -Force) {
        if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "REPARSE_DESCENDANT: $($item.FullName)" }
    }
}
function Get-TreeBytes([string]$root) {
    if (-not (Test-Path -LiteralPath $root)) { return 0 }
    $sum = 0
    foreach ($file in Get-ChildItem -LiteralPath $root -Recurse -Force -File) { $sum += $file.Length }
    return $sum
}
function Get-LiveFixtureProcesses([string]$root) {
    $live = @()
    foreach ($process in Get-Process -ErrorAction SilentlyContinue) {
        try {
            if ($process.Path -and $process.Path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { $live += ($process.Id.ToString() + ':' + $process.Path) }
        } catch { }
    }
    return $live
}
function Start-Bound([string]$exe, [string]$argumentLine, [string]$stdout, [string]$stderr, [string]$workdir) {
    if ([string]::IsNullOrEmpty($argumentLine)) {
        $process = Start-Process -FilePath $exe -WindowStyle Hidden -PassThru -Wait `
            -WorkingDirectory $workdir -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    } else {
        $process = Start-Process -FilePath $exe -ArgumentList $argumentLine -WindowStyle Hidden -PassThru -Wait `
            -WorkingDirectory $workdir -RedirectStandardOutput $stdout -RedirectStandardError $stderr
    }
    return $process
}
function Read-Log([string]$path) { return (Get-Content -LiteralPath $path -Raw -ErrorAction SilentlyContinue) }
function Member([string]$text, [string]$signature, [bool]$isType) {
    $hits = @()
    $at = $text.IndexOf($signature)
    while ($at -ge 0) { $hits += $at; $at = $text.IndexOf($signature, $at + 1) }
    if ($hits.Count -eq 0) { throw "MEMBER_NOT_FOUND: $signature" }
    if ($hits.Count -gt 1) { throw "MEMBER_NOT_UNIQUE: $signature" }
    $start = $hits[0]
    if ($isType) { $start = $text.LastIndexOf("`n", $start) + 1 }
    $open = $text.IndexOf('{', $start)
    if ($open -lt 0) { throw "MEMBER_NO_BODY: $signature" }
    $depth = 0; $i = $open
    while ($i -lt $text.Length) {
        if ($text[$i] -eq '{') { $depth++ }
        elseif ($text[$i] -eq '}') { $depth--; if ($depth -eq 0) { break } }
        $i++
    }
    if ($depth -ne 0) { throw "MEMBER_UNBALANCED: $signature" }
    return $text.Substring($start, $i - $start + 1)
}
function Span([string]$text, [string]$startAnchor, [string]$endAnchor) {
    $s = $text.IndexOf($startAnchor)
    if ($s -lt 0) { throw "SPAN_START_NOT_FOUND: $startAnchor" }
    if ($text.IndexOf($startAnchor, $s + 1) -ge 0) { throw "SPAN_START_NOT_UNIQUE: $startAnchor" }
    $lineStart = $text.LastIndexOf("`n", $s) + 1
    $e = $text.IndexOf($endAnchor, $s)
    if ($e -lt 0) { throw "SPAN_END_NOT_FOUND: $endAnchor" }
    $lineEnd = $text.IndexOf("`n", $e)
    if ($lineEnd -lt 0) { $lineEnd = $text.Length }
    return $text.Substring($lineStart, $lineEnd - $lineStart)
}
function Change([string]$text, [string]$before, [string]$after) {
    $at = $text.IndexOf($before)
    if ($at -lt 0) { throw "MUTATION_ANCHOR_NOT_FOUND: $before" }
    if ($text.IndexOf($before, $at + 1) -ge 0) { throw "MUTATION_NOT_UNIQUE: $before" }
    return $text.Substring(0, $at) + $after + $text.Substring($at + $before.Length)
}

$state = @{ ok = $false; failure = $null; sourceFence = 'UNKNOWN'; cleanup = 'NOT_ATTEMPTED'; residual = @(); sourceBound = $false }
$inputs = @(
    'src/EtgMultiplayerNativeExplosionCapture.cs',
    'src/EtgMultiplayerEnemyExplosionWire.cs',
    'src/EtgMultiplayerEnemyExplosionVisuals.cs',
    'tests/EnemyExplosionLifecycleTests.cs',
    'tests/test_enemy_explosion_lifecycle.ps1'
)
$cases = New-Object System.Collections.ArrayList
$mutants = New-Object System.Collections.ArrayList
$bytesBefore = 0; $bytesAfter = 0; $fixtureBytes = 0

if (Test-Path -LiteralPath $fixture) { throw "FIXTURE_ROOT_NOT_FRESH: $fixture" }
$fixture = Assert-Under $fixture $tempRoot 'fixture'
Assert-NoReparseAncestors $fixture

try {
    $before = @()
    foreach ($relative in $inputs) {
        $full = Join-Path $project $relative
        if (-not (Test-Path -LiteralPath $full)) { throw "INPUT_MISSING: $relative" }
        $before += [ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash; bytes = (Get-Item -LiteralPath $full).Length }
    }
    $compilerBefore = [ordered]@{ path = $csc; sha256 = (Get-FileHash -LiteralPath $csc -Algorithm SHA256).Hash; version = (Get-Item -LiteralPath $csc).VersionInfo.FileVersion }

    New-Item -ItemType Directory -Path $fixture -Force | Out-Null
    $bytesBefore = Get-TreeBytes $fixture

    $captureText = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerNativeExplosionCapture.cs') -Raw
    $visualsText = Get-Content -LiteralPath (Join-Path $project 'src/EtgMultiplayerEnemyExplosionVisuals.cs') -Raw

    $parts = New-Object System.Collections.ArrayList
    $captureFieldsStart = $captureText.IndexOf('[ThreadStatic] private static NativeExplosionScope nativeExplosionScope;')
    $captureFieldsEnd = $captureText.IndexOf('private void InstallNativeExplosionHooks(')
    [void]$parts.Add($captureText.Substring($captureFieldsStart, $captureFieldsEnd - $captureFieldsStart))
    [void]$parts.Add((Member $captureText 'private void NativeExplosionObservationFailed(' $false))
    [void]$parts.Add((Member $captureText 'private bool NativeExplosionScopeCurrent(' $false))
    [void]$parts.Add((Member $captureText 'private static IEnumerator ScopeNativeExplosion(' $false))
    [void]$parts.Add((Member $captureText 'private static void NativeMechDeathExplosionsPostfix(' $false))
    [void]$parts.Add((Member $captureText 'private static void NativeExplosionSpawnPostfix(' $false))
    [void]$parts.Add((Member $captureText 'private EnemyExplosionWire.Frame NativeExplosionFrame(' $false))
    [void]$parts.Add((Member $captureText 'private void FlushNativeExplosionSpawns(' $false))
    [void]$parts.Add((Member $captureText 'private static void NativeExplosionDespawnPrefix(' $false))
    [void]$parts.Add((Member $captureText 'private sealed class NativeExplosionScope' $true))
    [void]$parts.Add((Span $visualsText 'private sealed class ExplosionSend' 'private long explosionReceived, explosionRendered, explosionExpired, explosionResourceMissing, explosionSendOverflow;'))
    [void]$parts.Add((Member $visualsText 'private void QueueEnemyExplosionVisual(' $false))
    [void]$parts.Add((Member $visualsText 'private void HandleEnemyExplosionVisual(' $false))
    [void]$parts.Add((Member $visualsText 'private void DrainPendingEnemyExplosionVisuals(' $false))
    [void]$parts.Add((Member $visualsText 'private static bool ExplosionVisualPrefabSafe(' $false))
    [void]$parts.Add((Member $visualsText 'private string ExplosionVisualPrefabRejection(' $false))
    [void]$parts.Add((Member $visualsText 'private void PresentNativeExplosionVisual(' $false))
    [void]$parts.Add((Member $visualsText 'private void DestroyExplosionView(' $false))
    [void]$parts.Add((Member $visualsText 'private void ClearEnemyExplosionVisuals(' $false))

    # Binding gate: every audited member came out of the three real product files above.
    # A case may only run (and a mutant may only be judged killed) after this is true.
    $state.sourceBound = $true

    $extracted = "using System;`r`nusing System.Collections;`r`nusing System.Collections.Generic;`r`nusing UnityEngine;`r`nnamespace EtgMultiplayer`r`n{`r`n    public partial class EtgMultiplayerPlugin`r`n    {`r`n" + ($parts -join "`r`n") + "`r`n    }`r`n}`r`n"

    $wireCopy = Join-Path $fixture 'wire.cs'
    Copy-Item -LiteralPath (Join-Path $project 'src/EtgMultiplayerEnemyExplosionWire.cs') -Destination $wireCopy
    $testCopy = Join-Path $fixture 'fixture.cs'
    Copy-Item -LiteralPath (Join-Path $project 'tests/EnemyExplosionLifecycleTests.cs') -Destination $testCopy

    function Invoke-Case([string]$name, [string]$text, [bool]$expectFailure) {
        $dir = Join-Path $fixture $name
        New-Item -ItemType Directory -Path $dir -Force | Out-Null
        $source = Join-Path $dir 'extracted.cs'
        Set-Content -LiteralPath $source -Value $text -NoNewline
        $exe = Join-Path $dir 'run.exe'
        $compileOut = Join-Path $dir 'compile.out'; $compileErr = Join-Path $dir 'compile.err'
        $iterator = Join-Path $project 'src/EtgMultiplayerScopedNativeIterator.cs'
        $scheduler = Join-Path $project 'src/EtgMultiplayerWorkScheduler.cs'
        $compile = Start-Bound $csc ('-nologo -langversion:5 -target:exe -optimize+ -out:"' + $exe + '" "' + $source + '" "' + $wireCopy + '" "' + $testCopy + '" "' + $iterator + '" "' + $scheduler + '"') $compileOut $compileErr $dir
        if ($compile.ExitCode -ne 0) {
            $context = ''
            foreach ($match in [regex]::Matches((Read-Log $compileOut) + (Read-Log $compileErr), 'extracted\.cs\((\d+),')) {
                $lineNumber = [int]$match.Groups[1].Value
                $lines = @(Get-Content -LiteralPath $source)
                if ($lineNumber -ge 1 -and $lineNumber -le $lines.Count) { $context += (' | ' + $lineNumber + ': ' + $lines[$lineNumber - 1].Trim()) }
            }
            throw ("FIXTURE_COMPILE_FAILED(" + $name + "): " + ((((Read-Log $compileOut) + (Read-Log $compileErr)) -split "`n" | Select-Object -First 8) -join ' ') + ' CONTEXT' + $context)
        }
        $runOut = Join-Path $dir 'run.out'; $runErr = Join-Path $dir 'run.err'
        $run = Start-Bound $exe '' $runOut $runErr $dir
        $log = (Read-Log $runOut) + (Read-Log $runErr)
        $marker = [regex]::Match($log, 'PASS checks=(\d+)')
        $failureLabel = [regex]::Match($log, 'FAILED: ([^\r\n]+)')
        if ($expectFailure) {
            if ($run.ExitCode -eq 0 -and $marker.Success) { throw "MUTANT_SURVIVED($name)" }
            if (-not $failureLabel.Success) { throw "MUTANT_FAILED_WITHOUT_ASSERTION($name)" }
        } else {
            if ($run.ExitCode -ne 0) { throw ("CASE_FAILED(" + $name + "): " + ($log -split "`n" | Select-Object -First 6 | Out-String)) }
            if (-not $marker.Success) { throw "CASE_NO_PASS_MARKER($name)" }
        }
        return [ordered]@{ name = $name; pid = $run.Id; started = $run.StartTime.ToString('o'); exit = $run.ExitCode
            checks = $(if ($marker.Success) { [int]$marker.Groups[1].Value } else { 0 })
            killedBy = $(if ($failureLabel.Success) { $failureLabel.Groups[1].Value.Trim() } else { '' }) }
    }

    [void]$cases.Add((Invoke-Case 'lifecycle' $extracted $false))
    if (-not $NoMutations) {
        $mutantA = Change $extracted 'Angle = go.transform.eulerAngles.z,' 'Angle = scope.normal.x,'
        [void]$mutants.Add((Invoke-Case 'mut-angle-source' $mutantA $true))
        $mutantB = Change $extracted 'Height = sprite == null ? 0 : sprite.HeightOffGround,' 'Height = 0,'
        [void]$mutants.Add((Invoke-Case 'mut-height-dropped' $mutantB $true))
        $mutantC = Change $extracted 'float fps = frame.Fps > 0 ? frame.Fps : animator.DefaultClip.fps;' 'float fps = animator.DefaultClip.fps;'
        [void]$mutants.Add((Invoke-Case 'mut-receiver-ignores-fps' $mutantC $true))
        $mutantD = Change $extracted 'if (normal == Vector2.zero) launcher.Launch(); else launcher.Launch(normal);' 'launcher.Launch();'
        [void]$mutants.Add((Invoke-Case 'mut-receiver-drops-normal' $mutantD $true))
        $mutantQueue = Change $extracted 'if (pendingExplosionVisuals.Count >= 256) { explosionExpired++; return; }' ''
        [void]$mutants.Add((Invoke-Case 'mut-unbounded-queue' $mutantQueue $true))
        $mutantDrain = Change $extracted 'int remaining = 16;' 'int remaining = int.MaxValue;'
        [void]$mutants.Add((Invoke-Case 'mut-unbounded-drain' $mutantDrain $true))
    }

    $state.ok = $true
}
catch {
    $state.failure = $_.Exception.Message
}
finally {
    $after = @()
    try {
        foreach ($relative in $inputs) {
            $full = Join-Path $project $relative
            $after += [ordered]@{ path = $relative; sha256 = (Get-FileHash -LiteralPath $full -Algorithm SHA256).Hash; bytes = (Get-Item -LiteralPath $full).Length }
        }
        $stable = $true
        for ($i = 0; $i -lt $before.Count; $i++) {
            if ($before[$i].sha256 -ne $after[$i].sha256 -or $before[$i].bytes -ne $after[$i].bytes) { $stable = $false }
        }
        $compilerAfter = [ordered]@{ sha256 = (Get-FileHash -LiteralPath $csc -Algorithm SHA256).Hash; version = (Get-Item -LiteralPath $csc).VersionInfo.FileVersion }
        if ($compilerBefore.sha256 -ne $compilerAfter.sha256) { $stable = $false }
        $state.sourceFence = $(if ($stable) { 'STABLE' } else { 'CHANGED' })
        if (-not $stable) { $state.ok = $false; if (-not $state.failure) { $state.failure = 'SOURCE_FENCE_CHANGED' } }
    } catch {
        $state.sourceFence = 'FENCE_ERROR'
        $state.ok = $false
        if (-not $state.failure) { $state.failure = 'SOURCE_FENCE_ERROR: ' + $_.Exception.Message }
    }
    try {
        $fixtureBytes = Get-TreeBytes $fixture
        Assert-Under $fixture $tempRoot 'cleanup'
        Assert-NoReparseAncestors $fixture
        Assert-TreeNoReparse $fixture
        $live = Get-LiveFixtureProcesses $fixture
        if ($live.Count -gt 0) {
            $state.cleanup = 'BLOCKED_LIVE_PROCESS'
            $state.residual += $live
            $state.ok = $false
        } elseif (Test-Path -LiteralPath $fixture) {
            Remove-Item -LiteralPath $fixture -Recurse -Force
            if (Test-Path -LiteralPath $fixture) { $state.cleanup = 'BLOCKED_RESIDUAL'; $state.ok = $false } else { $state.cleanup = 'DELETED' }
        } else {
            $state.cleanup = 'DELETED'
        }
        $bytesAfter = Get-TreeBytes $fixture
        if ($state.cleanup -eq 'DELETED' -and $bytesAfter -ne 0) { $state.cleanup = 'BLOCKED_RESIDUAL'; $state.ok = $false }
    } catch {
        $state.cleanup = 'BLOCKED_SAFETY'
        $state.ok = $false
        if (-not $state.failure) { $state.failure = 'CLEANUP_ERROR: ' + $_.Exception.Message }
    }
}

if (Test-Path -LiteralPath $localDir) { throw "RESULT_DIR_EXISTS: $localDir" }
New-Item -ItemType Directory -Path $localDir | Out-Null
$report = [ordered]@{
    task = 'issue11-dsh-explosion-lifecycle-review-20261013'
    command = 'pwsh -NoProfile -File tests/test_enemy_explosion_lifecycle.ps1'
    runner = 'tests/test_enemy_explosion_lifecycle.ps1'
    fixture = [ordered]@{ root = $fixture; freshGuid = $true; bytesBefore = $fixtureBytes; bytesAfter = $bytesAfter; cleanup = $state.cleanup; residual = $state.residual }
    sourceFence = $state.sourceFence
    inputs = $before
    inputsAfter = $after
    compiler = $compilerBefore
    compilerAfter = $compilerAfter
    extraction = [ordered]@{
        capture = 'src/EtgMultiplayerNativeExplosionCapture.cs'
        visuals = 'src/EtgMultiplayerEnemyExplosionVisuals.cs'
        wire = 'src/EtgMultiplayerEnemyExplosionWire.cs (compiled whole, pure CLR)'
        members = $parts.Count
        skipped = @('InstallNativeExplosionHooks', 'MakeNativeExplosionScope', 'trigger/chain/exploder iterator postfixes', 'TickEnemyExplosionVisuals', 'SweepNativeExplosionWarnings (removed with the frozen F6 candidate)')
    }
    cases = $cases
    mutants = $mutants
    mutations = @(
        'mut-angle-source: NativeExplosionFrame captures Angle from scope.normal.x instead of the spawned object''s Z rotation',
        'mut-height-dropped: NativeExplosionFrame writes Height = 0 instead of the spawned sprite HeightOffGround',
        'mut-receiver-ignores-fps: PresentNativeExplosionVisual ignores frame.Fps and always uses the asset clip fps',
        'mut-receiver-drops-normal: PresentNativeExplosionVisual launches debris without the announced normal'
    )
    coverageLimits = @(
        'Unity surface is an ordinary CLR model: Instantiate is a deep clone, Awake/Play ordering is not simulated.',
        'The receiver clone proves field parity only; real Unity animation playback, particle systems and Wwise audio are not executed.',
        'Prefab identity is asserted through the shared-default resolution (root + child count) because the wire carries no asset id by design.',
        'No Unity native method body, no EtG process, no deployment: the real assembly is read as metadata only.'
    )
    ok = $state.ok
    failure = $state.failure
    sourceBound = $state.sourceBound
    references = [ordered]@{
        wire = 'src/EtgMultiplayerEnemyExplosionWire.cs (copied byte-for-byte into the fixture)'
        fixture = 'tests/EnemyExplosionLifecycleTests.cs (copied byte-for-byte into the fixture)'
        compile = '-nologo -langversion:5 -target:exe -optimize+ -out:<fixture>/<case>/run.exe <extracted.cs> <wire.cs> <fixture.cs>'
        revision = 'Encode/TryRead receive the wire revision as an argument; the fixture supplies a controlled value so the run never binds to the shared protocol file (now owned by another worker, revision 132).'
    }
}
$resultWritten = $false
try {
    if (Test-Path -LiteralPath $resultPath) { throw "RESULT_EXISTS: $resultPath" }
    Set-Content -LiteralPath $resultPath -Value ($report | ConvertTo-Json -Depth 8) -Encoding utf8 -ErrorAction Stop
    $resultWritten = $true
} catch {
    Write-Host ("FAIL result-write: " + $_.Exception.Message)
    $state.ok = $false
    if (-not $state.failure) { $state.failure = 'RESULT_WRITE_FAILED: ' + $_.Exception.Message }
}

if (-not $state.sourceBound -and $state.ok) { $state.ok = $false; $state.failure = 'SOURCE_NOT_BOUND' }
if (-not $state.ok) {
    Write-Host ("FAIL fixture=" + $state.cleanup + " fence=" + $state.sourceFence + " bound=" + $state.sourceBound + " written=" + $resultWritten + " reason=" + $state.failure)
    throw ("F7_CASE_FAILED: " + $state.failure)
}
$checks = 0
foreach ($case in $cases) { $checks += $case.checks }
Write-Host ("PASS checks=" + $checks + " cases=" + $cases.Count + " mutants=" + $mutants.Count + " fixture=" + $state.cleanup + " bytes=" + $fixtureBytes + '->' + $bytesAfter + " fence=" + $state.sourceFence + " result=" + $resultPath)
