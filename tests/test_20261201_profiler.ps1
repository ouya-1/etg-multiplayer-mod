param([switch]$Mutations, [string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $OutputDirectory) { $OutputDirectory = Join-Path $project ('build\20261201-profiler-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff')) }
$outputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $outputDirectory) { throw 'Profiler output must be fresh.' }
$null = New-Item -ItemType Directory -Path $outputDirectory
$source = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerProfiler.cs') -Raw
$mod = Get-Content -LiteralPath (Join-Path $project 'src\EtgMultiplayerMod.cs') -Raw
$template = Get-Content -LiteralPath (Join-Path $PSScriptRoot 'test_20261201_profiler.cs') -Raw
$combat = Join-Path $project 'src\EtgMultiplayerCombatProfile.cs'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'

function Get-Method([string]$Text, [string]$Name) {
    $match = [regex]::Match($Text, '(?m)^        private (?:static )?(?:void|int|long|double|string) ' + $Name + '\([^)]*\)\s*\{')
    if (-not $match.Success) { throw "Missing production method: $Name" }
    $open = $Text.IndexOf('{', $match.Index)
    $depth = 1
    $end = $open + 1
    while ($depth -gt 0 -and $end -lt $Text.Length) {
        if ($Text[$end] -eq '{') { $depth++ }
        elseif ($Text[$end] -eq '}') { $depth-- }
        $end++
    }
    if ($depth -ne 0) { throw "Unbalanced production method: $Name" }
    return $Text.Substring($match.Index, $end - $match.Index)
}

function Invoke-Case([string]$Name, [string]$Text, [string]$ExpectedFailure, [string]$ModText = $mod) {
    $methods = @('PerfBucket', 'PerfReset', 'ResetPerfCpuSample', 'PerfCpuLabel', 'PerfCpu',
        'PerfPlugin', 'PerfFrame', 'TopFramePhases', 'ProfileSeconds', 'ProfileBegin',
        'ProfileBeginFrame', 'ProfileMark', 'ProfileFrame', 'ProfileLateUpdate', 'CompleteProfileFrame',
        'ProfileGhostBegin', 'ProfileGhostPart', 'ReportGhostProfile', 'ProfileQueueQuantile', 'Report', 'ReportCoalescedChildren', 'Reset') |
        ForEach-Object { Get-Method $Text $_ }
    $methods += Get-Method $ModText 'LateUpdate'
    $updateBody = Get-Method $ModText 'Update'
    $bodyStart = $updateBody.IndexOf('{') + 1
    $preludeEnd = $updateBody.IndexOf('TickContentPrewarm();', [StringComparison]::Ordinal)
    $footerStart = $updateBody.LastIndexOf('AllocMarkTail();', [StringComparison]::Ordinal)
    $footerEnd = $updateBody.LastIndexOf('}')
    $resetBody = [regex]::Match($updateBody, '(?s)if \(gunSoulReset != null && gunSoulReset.frame.phase < 3\)\s*\{(.*?)\r?\n            \}').Groups[1].Value
    if ($preludeEnd -le $bodyStart -or $footerStart -le $preludeEnd -or -not $resetBody) { throw 'Update entry/exit projection missing' }
    $methods += "private void ProductionUpdatePrelude() {`n" + $updateBody.Substring($bodyStart, $preludeEnd - $bodyStart) + "`n}"
    $methods += "private void ProductionUpdateTail(float dt, double profileFrameStart) {`n" + $updateBody.Substring($footerStart, $footerEnd - $footerStart) + "`n}"
    $methods += "private void ProductionResetTail(float dt, double profileFrameStart) {`n" + $resetBody + "`n}"
    $ghostCalls = foreach ($tick in @('TickGhosts', 'TickCompanions', 'TickEnemySync')) {
        $wrapped = [regex]::Match($ModText, '(?m)^\s*(?:long )?ghostMark = ProfileGhostBegin\(\); ' + $tick + '\(dt\); ProfileGhostPart\(GhostProfile\w+, ghostMark\);')
        if (-not $wrapped.Success) { throw "Missing independent ghost interval: $tick" }
        $wrapped.Value
    }
    $methods += "private void GhostTicks(float dt) {`n" + ($ghostCalls -join "`n") + "`n}"
    $ghostFields = foreach ($field in @('GhostProfilePlayers', 'GhostProfileCompanions', 'GhostProfileEnemies',
        'GhostProfileNames', 'ghostProfileCount', 'ghostProfileTotalMs', 'ghostProfileMaxMs', 'ghostProfilePeakFrame', 'profileCoalescedChildren')) {
        $declaration = [regex]::Match($Text, '(?m)^        private [^\r\n;]*\b' + $field + '\s*=[^;]+;')
        if (-not $declaration.Success) { throw "Missing production profile field: $field" }
        $declaration.Value
    }
    $childProfile = [regex]::Match($Text, '(?ms)^        private struct CoalescedChildProfile\s*\{.*?^        \}')
    if (-not $childProfile.Success) { throw 'Missing production coalesced child profile' }
    $ghostFields += $childProfile.Value
    $constants = foreach ($constantName in @('PerfBuckets', 'PerfFrameBucketMs', 'PerfReceiveBucketMs',
        'PerfFrameWorkBurstMs', 'PerfReportSeconds', 'FrameSeriesCapacity', 'QueueBuckets')) {
        $constant = [regex]::Match($Text, 'private const (?:int|double) ' + $constantName + ' = [^;]+;')
        if (-not $constant.Success) { throw "Missing production constant: $constantName" }
        $constant.Value
    }
    $generated = $template.Replace('/* CONSTANTS */', ($constants -join "`n")).Replace('/* METHODS */', ($methods -join "`n")).Replace('/* GHOST_FIELDS */', ($ghostFields -join "`n"))
    $inputPath = Join-Path $outputDirectory "$Name.cs"
    $exePath = Join-Path $outputDirectory "$Name.exe"
    [IO.File]::WriteAllText($inputPath, $generated, [Text.UTF8Encoding]::new($true))
    & $compiler /nologo /utf8output /langversion:5 "/out:$exePath" $inputPath $combat
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $Name" }
    $output = @(& $exePath)
    $exitCode = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $outputDirectory "$Name.txt") -Encoding utf8
    if ($ExpectedFailure) {
        if ($exitCode -eq 0 -or -not (($output -join "`n").Contains("FAIL: $ExpectedFailure"))) {
            throw "Mutation not rejected by expected case: $Name`: $output"
        }
        Write-Output "MUTATION REJECTED $Name"
    } else {
        $output | Write-Output
        if ($exitCode -ne 0) { throw "Profiler alignment failed: $output" }
    }
}

Invoke-Case 'production' $source ''
$update = Get-Method $mod 'Update'
$settleAt = $update.IndexOf('ProfileBeginFrame(dt);', [StringComparison]::Ordinal)
$governorAt = $update.IndexOf('workGovernor.BeginFrame(', [StringComparison]::Ordinal)
if ($settleAt -lt 0 -or $governorAt -le $settleAt) { throw 'Previous frame must settle before the governor starts the next frame' }
Write-Output 'PASS: profiler settles before governor BeginFrame'
if ($settleAt -ge $update.IndexOf('PerfArms.Tick(', [StringComparison]::Ordinal) -or
    [regex]::Matches($update, 'float dt = Time.unscaledDeltaTime;').Count -ne 1 -or
    [regex]::Matches($update, 'ProfileBegin\(\);').Count -ne 1) { throw 'Update must settle and start profiling once before its first business call' }
Write-Output 'PASS: profiler settles before first Update business call'
if ($Mutations) {
    $mutationCases = @(
        @('same-frame', 'profilePendingSeconds = frameSeconds;', 'profilePendingSeconds = frameSeconds; CompleteProfileFrame(frameSeconds);', 'frame end waits for the real game duration'),
        @('clear-phases-early', 'if (!profileEnabled) ResetPerfCpuSample();', 'ClearCombatProfileFrame(); if (!profileEnabled) ResetPerfCpuSample();', 'spike retains its phases and combat parts'),
        @('discard-real-frame', 'profileRealFrameMs > 0.0 ? profileRealFrameMs : frameMs', 'frameMs', 'spike retains its phases and combat parts'),
        @('current-load-flag', 'bool loading = profileFrameLoading;', 'bool loading = GameManager.Instance.IsLoadingLevel;', 'entering load does not erase preceding gameplay spike'),
        @('skip-cpu-sample', 'PerfCpu(realFrameMs);', '', 'GC spike and plugin work share the completed game frame'),
        @('late-includes-game-gap', 'profileClock.ElapsedTicks - startTicks', 'profileClock.ElapsedTicks - (long)profileMarkTicks', 'LateUpdate measures its own work and excludes intervening game time'),
        @('late-does-not-add-plugin', 'perfFramePluginMs += seconds * 1000.0;', '', 'LateUpdate spike is attributed to the same pending frame'),
        @('late-loses-load-marker', 'profileFrameLoading |= gm != null && gm.IsLoadingLevel;', '', 'load started during LateUpdate stays out of gameplay distributions'),
        @('ghost-double-plugin', 'ghostProfileTotalMs[part] += milliseconds;', 'ghostProfileTotalMs[part] += milliseconds; perfFramePluginMs += milliseconds;', 'ghost subphases do not double-count plugin time'),
        @('ghost-double-window', 'ghostProfileTotalMs[part] += milliseconds;', 'ghostProfileTotalMs[part] += milliseconds; profileTotals[GhostProfileNames[part]] = milliseconds / 1000.0;', 'ghost subphases stay outside parent phase totals'),
        @('ghost-reset-missing', 'Array.Clear(ghostProfileCount, 0, ghostProfileCount.Length);', '', 'ghost window reset clears count total max and peak identity'),
        @('ghost-no-report', 'ReportGhostProfile();', '', 'ghost report includes independent count total max and peak frame'),
        @('ghost-disabled-clock', 'return profileEnabled ? profileClock.ElapsedTicks : 0L;', 'return profileClock.ElapsedTicks;', 'disabled ghosts profiling reads no clock and records no samples')
    )
    foreach ($mutation in $mutationCases) {
        if (-not $source.Contains($mutation[1])) { throw "Mutation anchor missing: $($mutation[0])" }
        Invoke-Case $mutation[0] $source.Replace($mutation[1], $mutation[2]) $mutation[3]
    }
    $lateEntry = $mod.Replace('            ProfileBeginFrame(dt);', '').Replace('            TickCrestConversation();', "            TickCrestConversation();`n            ProfileBeginFrame(dt);")
    Invoke-Case 'prelude-pollutes-previous-cpu' $source 'current prelude cannot pollute previous CPU or GC sample' $lateEntry
    Invoke-Case 'epilogue-not-marked' $source 'normal Update tail includes log and allocation-end work' $mod.Replace('ProfileMark("epilogue");', '')
    Invoke-Case 'reset-not-marked' $source 'GunSoul early return retains its remaining plugin work' $mod.Replace('ProfileMark("reset");', '')
    $frame = Get-Method $source 'ProfileFrame'
    Invoke-Case 'menu-instance-access' $source.Replace($frame, $frame.Replace('GameManager.HasInstance ? GameManager.Instance : null', 'GameManager.Instance')) 'menu early return does not access GameManager.Instance'
    $complete = Get-Method $source 'CompleteProfileFrame'
    $withoutRearm = $complete.Replace('PerfCpu(0.0);', '')
    if ($withoutRearm -eq $complete) { throw 'Missing loading baseline rearm mutation anchor' }
    Invoke-Case 'load-baseline-not-rearmed' $source.Replace($complete, $withoutRearm) 'load rearms CPU baseline without recording loading work or collections'
    $late = Get-Method $source 'ProfileLateUpdate'
    $unsafeLookup = [regex]::Replace($late, '(?s)            try\s*\{.*?\}\s*catch \(Exception\) \{ \}', '            profileFrameLoading |= GameManager.HasInstance && GameManager.Instance.IsLoadingLevel;')
    if ($unsafeLookup -eq $late) { throw 'Missing LateUpdate singleton mutation anchor' }
    Invoke-Case 'late-singleton-unguarded' $source.Replace($late, $unsafeLookup) 'missing LateUpdate singleton cannot throw into the game loop'
}
Write-Output "PROFILER-ALIGNMENT output=$outputDirectory nativeUnityExecution=false"
