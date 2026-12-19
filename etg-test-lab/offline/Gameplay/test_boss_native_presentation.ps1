#Requires -Version 7.0
param([string]$Out = '')
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'

function Assert-RunParent {
    if (-not [IO.Path]::IsPathFullyQualified($run) -or $run.StartsWith('\\') -or
        [IO.Path]::GetDirectoryName($run) -ine $temp) { throw 'Expected a direct local TEMP child.' }
    for ($a = Get-Item -LiteralPath $temp -Force; $null -ne $a; $a = $a.Parent) {
        if ($a.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Linked TEMP ancestry.' }
    }
}
function Get-RunSid([string]$path) {
    (Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value
}
function Get-OwnedEntries([string[]]$allowedNames) {
    Assert-RunParent
    $root = Get-Item -LiteralPath $run -Force
    if (-not $root.PSIsContainer -or ($root.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        $root.FullName -ine $run -or $root.CreationTimeUtc -ne $created -or (Get-RunSid $run) -cne $owner) {
        throw 'Scratch root identity changed.'
    }
    $items = @(Get-ChildItem -LiteralPath $run -Force)
    foreach ($item in $items) {
        if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            $item.Name -cnotin $allowedNames -or (Get-RunSid $item.FullName) -cne $owner) {
            throw "Unexpected scratch entry: $($item.Name)"
        }
    }
    $items
}

$project = (Join-Path $PSScriptRoot '../../..')
$temp = [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetTempPath())
if ($Out -and -not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Absolute output required.' }
$run = if ($Out) { [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($Out)) } else {
    Join-Path $temp ('boss-native-presentation-' + [guid]::NewGuid().ToString('N'))
}
Assert-RunParent
if (Test-Path -LiteralPath $run) { throw 'Output already exists.' }
$null = New-Item -ItemType Directory -Path $run
$created = (Get-Item -LiteralPath $run -Force).CreationTimeUtc
$owner = Get-RunSid $run
$allowed = @('WaitForSecondsStub.cs','BossNativePresentationDriverTests.exe','driver.log')
try {
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$driver = Resolve-EtgmSrc $project 'EtgMultiplayerBossNativePresentationDriver.cs'
$scheduler = Resolve-EtgmSrc $project 'EtgMultiplayerBossNativePresentationScheduler.cs'
$test = Join-Path $PSScriptRoot '../../offline/World/BossNativePresentationDriverTests.cs'
$stubs = Join-Path $run 'WaitForSecondsStub.cs'
[IO.File]::WriteAllText($stubs, 'namespace UnityEngine { public sealed class WaitForSeconds { public WaitForSeconds(float seconds) { Seconds = seconds; } public float Seconds; } }')
$exe = Join-Path $run 'BossNativePresentationDriverTests.exe'
& $compiler -nologo -codepage:65001 -langversion:5 "-out:$exe" $driver $scheduler $test $stubs
if ($LASTEXITCODE -ne 0) { throw 'COMPILE_FAILED(BossNativePresentationDriverTests)' }
& $exe | Tee-Object -FilePath (Join-Path $run 'driver.log')
if ($LASTEXITCODE -ne 0) { throw 'DRIVER_REGRESSION_FAILED' }

$mutations = @(
    @{Name='no-progress-refresh'; Before='lastProgressElapsed = 0f;'; After=''; Expected='FAIL '},
    @{Name='complete-on-first-yield'; Before='current = scheduler.Current;'; After='return Finish(Exit.Completed);'; Expected='FAIL '},
    @{Name='scaled-stall-disabled'; Before='if (lastProgressElapsed >= stallSeconds)'; After='if (false && lastProgressElapsed >= stallSeconds)'; Expected='FAIL unscaled stall remains live'},
    @{Name='no-overall-bound'; Before='if (elapsed >= maximumSeconds)'; After='if (false && elapsed >= maximumSeconds)'; Expected='FAIL surface progress cannot defeat overall bound'},
    @{Name='frozen-wait-not-exempt'; Before='if (!(current is UnityEngine.WaitForSeconds) || !ScaledWaitSuspended())'; After='if (true)'; Expected='FAIL independent monitor permits frozen scaled wait'},
    @{Name='monitor-advances-pending-wait'; Before='if (!allowAdvance) return true;'; After=''; Expected='FAIL monitor never advances a pending native wait'},
    @{Name='abort-not-terminal'; Before='if (!finished) Finish(Exit.Aborted);'; After=''; Expected='FAIL abort is idempotent'},
    # Reviewer finding: ScaledWaitSuspended() performs the Finish itself, so without an explicit
    # finished check the enclosing Tick answered "still running" for one frame after the failure.
    @{Name='failed-scale-reports-running'; Before='if (finished) return false;'; After=''; FollowedBy='if (elapsed >= maximumSeconds) return Finish(Exit.TimedOut);'; Expected='FAIL NaN time scale fails in the same tick it is observed'},
    @{Name='unadvanced-tick-counts-as-progress'; Before='if (scheduler.AdvanceCalls != advancesBefore)'; After='if (true)'; Expected='FAIL '}
)
foreach ($mutation in $mutations) {
    $allowed += @(($mutation.Name + '.cs'),($mutation.Name + '.exe'),($mutation.Name + '.log'))
    $original = [IO.File]::ReadAllText($driver)
    if (-not $original.Contains($mutation.Before)) { throw "Mutation target missing: $($mutation.Name)" }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    if ($mutation.ContainsKey('FollowedBy')) {
        $pattern = [regex]::Escape($mutation.Before) + '(?=\r?\n[ \t]*' + [regex]::Escape($mutation.FollowedBy) + ')'
        $match = [regex]::Matches($original, $pattern)
        if ($match.Count -ne 1) { throw "Expected one contextual mutation target: $($mutation.Name)" }
        $content = $original.Remove($match[0].Index, $match[0].Length).Insert($match[0].Index, $mutation.After)
    } else {
        $content = $original.Replace($mutation.Before, $mutation.After)
    }
    [IO.File]::WriteAllText($mutant, $content)
    $mutantExe = Join-Path $run ($mutation.Name + '.exe')
    & $compiler -nologo -codepage:65001 -langversion:5 "-out:$mutantExe" $mutant $scheduler $test $stubs
    if ($LASTEXITCODE -ne 0) { throw "Mutation compilation failed: $($mutation.Name)" }
    $old = $ErrorActionPreference; $ErrorActionPreference = 'Continue'
    $text = @(& $mutantExe 2>&1) -join "`n"; $code = $LASTEXITCODE
    $ErrorActionPreference = $old
    $text | Set-Content -LiteralPath (Join-Path $run ($mutation.Name + '.log'))
    if ($code -eq 0 -or -not $text.Contains($mutation.Expected)) { throw "Mutation not detected: $($mutation.Name)" }
    Write-Output "MUTATION-REJECTED $($mutation.Name)"
}
if ($Out) { Write-Output "BOSS_NATIVE_PRESENTATION_EVIDENCE $run" }
} finally {
    if (-not $Out) {
    foreach ($item in @(Get-OwnedEntries $allowed)) { [IO.File]::Delete($item.FullName) }
    [IO.Directory]::Delete($run,$false)
    }
}
