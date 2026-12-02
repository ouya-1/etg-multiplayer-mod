param([string]$SourceDirectory = '', [string]$Label = 'candidate', [string]$OutputRoot = '', [string]$Only = '', [switch]$Journal, [switch]$Transport, [switch]$Playback, [switch]$Child, [switch]$EnemyR3, [string]$GameDirectory = '', [string]$ExtractorPath = '', [string]$OutputDirectory = '', [switch]$ReplayQueues2105)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
if ($Playback -and !$Transport) { throw 'Playback requires Transport' }
if ($ReplayQueues2105 -and !$Playback) { throw 'ReplayQueues2105 requires Playback' }
if ($Child -and !$Playback) { throw 'Child requires Playback' }
if ($EnemyR3 -and !$Playback) { throw 'EnemyR3 requires Playback' }
$project = Split-Path -Parent $PSScriptRoot
if (!$GameDirectory) { $GameDirectory = Split-Path -Parent $project }
if (!$ExtractorPath) { $ExtractorPath = Join-Path $project 'tools/extract_product_members.ps1' }
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if ($Label -notmatch '^[A-Za-z0-9-]+$') { throw 'Invalid label' }
if ($OutputDirectory) { $out = $OutputDirectory }
else {
    if (!$OutputRoot) { $OutputRoot = Join-Path $project 'local' }
    $OutputRoot = (Resolve-Path -LiteralPath $OutputRoot).Path
    $out = Join-Path $OutputRoot ('authored-audio-' + $Label + '-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
if (Test-Path -LiteralPath $out) { throw 'Evidence exists' }
$inputs = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$sources = @()
foreach ($name in @('EtgMultiplayerAuthoredAudioCapture.cs', 'EtgMultiplayerAuthoredAudioEmitterLease.cs', 'EtgMultiplayerAuthoredAudioJournal.cs', 'EtgMultiplayerDragunThunderAudio.cs', 'EtgMultiplayerEnemyScriptAudio.cs')) {
    if (Test-Path -LiteralPath (Join-Path $SourceDirectory $name)) {
        Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
        $sources += Join-Path $inputs.FullName $name
    }
}
foreach ($name in @('EtgMultiplayerMod.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerSteamBridge.cs')) {
    Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
}
& $ExtractorPath -Source $inputs.FullName `
    -Out (Join-Path $inputs.FullName 'ProductHook.cs') -Members @{ 'EtgMultiplayerMod.cs' = @('EnemyEnableHook') }
$sources += Join-Path $inputs.FullName 'ProductHook.cs'
# EnemyEnableHook gained an unrelated Old King observer on current main. Preserve the exact
# extracted audio lease and OnEnemyEnabled calls; route only that one unrelated observer through
# the same fixture seam as OnEnemyEnabled, rather than importing the whole Unity boss hierarchy.
$productHookPath = Join-Path $inputs.FullName 'ProductHook.cs'
$productHook = [IO.File]::ReadAllText($productHookPath)
$oldKingCall = 'inst.ObserveOldKingActor(__instance);'
if (($productHook.Split(@($oldKingCall), [StringSplitOptions]::None).Count - 1) -ne 1) {
    throw 'Expected one Old King observer call in the extracted EnemyEnableHook.'
}
[IO.File]::WriteAllText($productHookPath,
    $productHook.Replace($oldKingCall, 'inst.OnOldKingEnemyEnabled(__instance);'))
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioCaptureTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioEmitterTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioQuarantineTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioListenerTests.cs'),(Join-Path $PSScriptRoot 'AuthoredAudioNativeIlTests.cs'),$PSCommandPath -Destination $inputs.FullName
$sources += Join-Path $inputs.FullName 'AuthoredAudioCaptureTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioEmitterTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioQuarantineTests.cs'
$sources += Join-Path $inputs.FullName 'AuthoredAudioListenerTests.cs'
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioOrderTests.cs') -Destination $inputs.FullName
$sources += Join-Path $inputs.FullName 'AuthoredAudioOrderTests.cs'
if ($Journal) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioJournalTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioJournalTests.cs'
}
if ($Transport) {
    $protocolPath = Join-Path $inputs.FullName 'EtgMultiplayerProtocol.cs'
    $protocolTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($protocolPath))
    $revision = @($protocolTree.GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
        $_.Parent.Identifier.ValueText -ceq 'WireProtocol' -and
        $_.Declaration.Variables.Identifier.ValueText -ccontains 'Revision'
    })
    if ($revision.Count -ne 1) { throw 'Expected one product WireProtocol.Revision' }
    $protocolFixture = Join-Path $inputs.FullName 'AudioFixtureProtocol.cs'
    [IO.File]::WriteAllText($protocolFixture, "namespace EtgMultiplayer { internal static class AudioFixtureProtocol {`n" +
        $revision[0].ToFullString() + "`n} }`n", [Text.UTF8Encoding]::new($false))
    @{ source=$protocolPath;start=$revision[0].FullSpan.Start;length=$revision[0].FullSpan.Length;
        output=$protocolFixture } | ConvertTo-Json |
        Set-Content -LiteralPath "$protocolFixture.source.json" -Encoding utf8
    $sources += $protocolFixture
    foreach ($name in @('EtgMultiplayerAuthoredAudioDelivery.cs', 'EtgMultiplayerAuthoredAudioTransport.cs', 'EtgMultiplayerAuthoredAudioPlayback.cs', 'EtgMultiplayerRoomFootprintWire.cs', 'EtgMultiplayerProjectileWire.cs')) {
        if (Test-Path -LiteralPath (Join-Path $SourceDirectory $name)) {
            Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $inputs.FullName
            $sources += Join-Path $inputs.FullName $name
        }
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioTransportTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioTransportTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioPlaybackNativeFixture.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioPlaybackNativeFixture.cs'
}
if ($Playback) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioPlaybackTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioPlaybackTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioLifecycleTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioLifecycleTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioRecoveryTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioRecoveryTests.cs'
    # #257 lane 257-a1: the residual (gun/duck tenure, duck playback, 4p fan-out) partial only
    # compiles when -Playback pulls in the gun/duck product partials.
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioResidualTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioResidualTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioRelayEndTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioRelayEndTests.cs'
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioColdCaptureTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioColdCaptureTests.cs'
}
$harmony = Join-Path $GameDirectory 'BepInEx/core/0Harmony.dll'
if ($Child) {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioChildTests.cs') -Destination $inputs.FullName
    $sources += Join-Path $inputs.FullName 'AuthoredAudioChildTests.cs'
}
if ($EnemyR3) {
    foreach ($path in @((Join-Path $SourceDirectory 'EtgMultiplayerMeduziAudio.cs'),
        (Join-Path $PSScriptRoot 'EnemyAudioR3Tests.cs'))) {
        Copy-Item -LiteralPath $path -Destination $inputs.FullName
        $sources += Join-Path $inputs.FullName (Split-Path -Leaf $path)
    }
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'EnemyAudioR3NativeIlTests.cs') -Destination $inputs.FullName
}
Copy-Item -LiteralPath $harmony -Destination $out
foreach ($dependency in @('Mono.Cecil.dll','MonoMod.Utils.dll','MonoMod.RuntimeDetour.dll')) {
    Copy-Item -LiteralPath (Join-Path (Split-Path -Parent $harmony) $dependency) -Destination $out
}
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe = Join-Path $out 'AuthoredAudioCaptureTests.exe'
$args = @('-nologo','-noconfig','-utf8output','-codepage:65001','-langversion:5','-optimize-',
    "-out:$exe","-r:$harmony", ('-r:' + (Join-Path (Split-Path -Parent $compiler) 'System.dll'))) + $sources
if ($Journal) { $args += '-define:AUTHORED_AUDIO_JOURNAL' }
if ($Playback) { $args += '-define:AUTHORED_AUDIO_PLAYBACK' }
if ($ReplayQueues2105) {
    $args += '-define:REPLAY_AUDIO_2105','-main:ReplayQueues2105Entry',(Join-Path $PSScriptRoot 'ReplayQueues2105Tests.cs')
}
if ($Child) { $args += '-define:AUTHORED_AUDIO_CHILD' }
if ($EnemyR3) { $args += '-define:ENEMY_AUDIO_R3' }
if ($Transport) {
    $args += '-define:AUTHORED_AUDIO_TRANSPORT'
    $systemReference = Join-Path (Split-Path -Parent $compiler) 'System.dll'
    $args += "-r:$systemReference"
}
$output = @(& $compiler @args 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$output | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$testExit = $null
$runArgs = @()
if ($compileExit -eq 0) {
    if ($Only) { $runArgs += "-only:$Only" }
    $output = @(& $exe @runArgs 2>&1 | ForEach-Object { "$_" })
    $testExit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
}
$nativeExe = Join-Path $out 'AuthoredAudioNativeIlTests.exe'
$nativeArgs = @('-nologo','-noconfig','-utf8output','-langversion:5',"-out:$nativeExe",
    "-r:$(Join-Path $out 'Mono.Cecil.dll')",(Join-Path $inputs.FullName 'AuthoredAudioNativeIlTests.cs'))
if ($EnemyR3) {
    $nativeArgs += @('-define:ENEMY_AUDIO_R3', "-r:$harmony", (Join-Path $inputs.FullName 'EnemyAudioR3NativeIlTests.cs'))
}
$nativeOutput = @(& $compiler @nativeArgs 2>&1 | ForEach-Object { "$_" })
$nativeCompileExit = $LASTEXITCODE
$nativeOutput | Set-Content -LiteralPath (Join-Path $out 'native-compile.log') -Encoding utf8
$nativeExit = $null
$nativeInputs = @('Assembly-CSharp.dll','Assembly-CSharp-firstpass.dll') | ForEach-Object {
    Join-Path $GameDirectory "EtG_Data/Managed/$_"
}
if ($EnemyR3) { $nativeInputs += $exe }
if ($nativeCompileExit -eq 0) {
    $nativeOutput = @(& $nativeExe @nativeInputs 2>&1 | ForEach-Object { "$_" })
    $nativeExit = $LASTEXITCODE
    $nativeOutput | Set-Content -LiteralPath (Join-Path $out 'native-il.log') -Encoding utf8
}
# #257 lane 257-a1: machine-readable residual counts. A missing run.log or a failed compile
# leaves the counts null (NA); they must never be reported as 0.
$residualChecks = $null; $residualFailures = $null; $residualSkipped = $null
$residualBlocked = $null; $residualUncovered = $null; $residualOnly = $null; $residualCaps = $null
$residualGroups = @{}
$runLog = Join-Path $out 'run.log'
if (Test-Path -LiteralPath $runLog) {
    $summary = @(Select-String -LiteralPath $runLog -Pattern '^SUMMARY ' -Encoding utf8)
    if ($summary.Count -gt 0) {
        $line = $summary[$summary.Count - 1].Line
        $match = [regex]::Match($line, 'checks=(\d+)'); if ($match.Success) { $residualChecks = [int]$match.Groups[1].Value }
        $match = [regex]::Match($line, 'failures=(\d+)'); if ($match.Success) { $residualFailures = [int]$match.Groups[1].Value }
        $match = [regex]::Match($line, 'skipped=(\d+)'); if ($match.Success) { $residualSkipped = [int]$match.Groups[1].Value }
        $match = [regex]::Match($line, 'blocked=(\d+)'); if ($match.Success) { $residualBlocked = [int]$match.Groups[1].Value }
        $match = [regex]::Match($line, 'uncovered=(\d+)'); if ($match.Success) { $residualUncovered = [int]$match.Groups[1].Value }
        $match = [regex]::Match($line, 'only=([^ ]+)'); if ($match.Success) { $residualOnly = $match.Groups[1].Value }
    }
    $capsLine = @(Select-String -LiteralPath $runLog -Pattern '^CAPS ' -Encoding utf8)
    if ($capsLine.Count -gt 0) { $residualCaps = $capsLine[$capsLine.Count - 1].Line.Substring(5) }
    # Group keys follow the plan; the control group matches only this lane's residual controls
    # ("control-residual-..."), because the baseline suite already owns five "control-*" tests that
    # must not be double-counted into the residual group (N5).
    foreach ($group in @(@('m1-', 'm1-'), @('m2-', 'm2-'), @('m3-', 'm3-'), @('control-', 'control-residual-'))) {
        $residualGroups[$group[0]] = @{
            checks = @(Select-String -LiteralPath $runLog -Pattern ('^PASS ' + [regex]::Escape($group[1])) -Encoding utf8).Count
            failures = @(Select-String -LiteralPath $runLog -Pattern ('^FAIL ' + [regex]::Escape($group[1])) -Encoding utf8).Count
        }
    }
}
$green = ($compileExit -eq 0) -and ($testExit -eq 0) -and ($nativeCompileExit -eq 0) -and ($nativeExit -eq 0) -and ($residualFailures -eq 0) -and ($residualBlocked -eq 0) -and ($residualUncovered -eq 0)
@{compileExit=$compileExit;testExit=$testExit;source=$SourceDirectory;
    command=@($compiler)+$args;runCommand=@($exe)+$runArgs;nativeUnityExecution=$false;
    nativeCompileExit=$nativeCompileExit;nativeExit=$nativeExit;
    checks=$residualChecks;failures=$residualFailures;skipped=$residualSkipped;
    blocked=$residualBlocked;uncovered=$residualUncovered;only=$residualOnly;
    groups=$residualGroups;green=$green;caps=$residualCaps;
    nativeCompileCommand=@($compiler)+$nativeArgs;nativeRunCommand=@($nativeExe)+$nativeInputs;
    scope='Actual complete capture module, Harmony patch installation/transpiler, ring and Roslyn-extracted EnemyEnableHook. Unity objects, enemy roster storage/OnEnemyEnabled, four native caller bodies and AkSoundEngine.PostEvent are explicit stand-ins; listener Start/subscription/tag matching is a native-service fixture. No Wwise runtime or network playback. Baseline absent module leaves original native boundary calls unchanged.'} |
    ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
$output | Write-Output
$nativeOutput | Write-Output
Write-Output "AUDIO_OUTPUT $out"
if ($compileExit -ne 0 -or $testExit -ne 0 -or $nativeCompileExit -ne 0 -or $nativeExit -ne 0) {
    throw 'Authored audio capture regression failed; evidence retained'
}
