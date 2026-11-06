param(
    [string]$SourceDirectory = '',
    [string]$ManagedDirectory = '',
    [string]$BepInExCore = '',
    [string]$Compiler = ''
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
$gameRoot = Split-Path -Parent $project
if (!$ManagedDirectory) { $ManagedDirectory = Join-Path $gameRoot 'EtG_Data/Managed' }
if (!$BepInExCore) { $BepInExCore = Join-Path $gameRoot 'BepInEx/core' }
if (!$Compiler) { $Compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe' }
$ManagedDirectory = (Resolve-Path -LiteralPath $ManagedDirectory).Path
$BepInExCore = (Resolve-Path -LiteralPath $BepInExCore).Path
$Compiler = (Resolve-Path -LiteralPath $Compiler).Path
$framework = Split-Path -Parent $Compiler
$harmonyDependencies = @(
    (Join-Path $BepInExCore '0Harmony.dll'),
    (Join-Path $BepInExCore 'MonoMod.Utils.dll'),
    (Join-Path $BepInExCore 'MonoMod.RuntimeDetour.dll'),
    (Join-Path $BepInExCore 'Mono.Cecil.dll')
)
$harmony = $harmonyDependencies[0]
$cecil = $harmonyDependencies[3]
$system = Join-Path $framework 'System.dll'
$managed = @((Join-Path $ManagedDirectory 'Assembly-CSharp.dll'),
    (Join-Path $ManagedDirectory 'Assembly-CSharp-firstpass.dll'))
foreach ($path in $harmonyDependencies + @($system) + $managed) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing input: $path" }
}
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = Join-Path $tempRoot ('etgm-539-freeze-' + [guid]::NewGuid().ToString('N'))
$scratch = Join-Path $root 'compile'
if (Test-Path -LiteralPath $root) { throw 'FRESH_TEMP_OUTPUT_REQUIRED' }
New-Item -ItemType Directory -Path $root | Out-Null
New-Item -ItemType Directory -Path $scratch | Out-Null

function Replace-Once([string]$Text, [string]$Old, [string]$New) {
    $count = [regex]::Matches($Text, [regex]::Escape($Old)).Count
    if ($count -ne 1) { throw "Mutation anchor count $count" }
    return $Text.Replace($Old, $New)
}

function Invoke-TestProcess([string]$Exe, [string[]]$Arguments, [string]$LogPath) {
    $output = @(& $Exe @Arguments 2>&1 | ForEach-Object { "$_" })
    $exit = $LASTEXITCODE
    [IO.File]::WriteAllLines($LogPath, [string[]]$output, [Text.UTF8Encoding]::new($false))
    $summaryLine = @($output | Where-Object { $_ -match '^SUMMARY ' } | Select-Object -Last 1)
    $summary = @{}
    if ($summaryLine.Count -gt 0) {
        foreach ($match in [regex]::Matches($summaryLine[0], '([A-Za-z]+)=([^\s]+)')) {
            $summary[$match.Groups[1].Value] = $match.Groups[2].Value
        }
    }
    $hookErrors = @($output | Where-Object { $_ -match '^(HOOK_ERROR|GUN_HOOK_ERROR)' }).Count
    $assertionFailures = @($output | Where-Object {
        $_ -match '^FAIL .+ Exception: assertion failed @'
    }).Count
    $nonAssertionFailures = @($output | Where-Object {
        $_ -match '^FAIL ' -and $_ -notmatch '^FAIL .+ Exception: assertion failed @'
    }).Count
    $unexpected = if ($summaryLine.Count -eq 0 -or ($exit -ne 0 -and $exit -ne 1) -or `
        $hookErrors -gt 0 -or $nonAssertionFailures -gt 0) { 1 } else { 0 }
    return [ordered]@{
        exit = $exit
        output = $output
        summary = $summary
        summaryLine = if ($summaryLine.Count -eq 0) { $null } else { $summaryLine[0] }
        assertionFailures = $assertionFailures
        nonAssertionFailures = $nonAssertionFailures
        unexpected = $unexpected
    }
}

function Show-Failure([string]$Name, [object]$Result, [string]$CompileLog, [string]$RunLog) {
    Write-Output "FAILED_VARIANT $Name"
    if (Test-Path -LiteralPath $CompileLog) { Get-Content -LiteralPath $CompileLog | Select-Object -Last 40 | ForEach-Object { "COMPILE $_" } }
    if (Test-Path -LiteralPath $RunLog) { Get-Content -LiteralPath $RunLog | Select-Object -Last 60 | ForEach-Object { "RUNTIME $_" } }
}

function Remove-OwnedScratch([string]$EvidenceRoot, [string]$ScratchPath,
    [string[]]$EvidencePaths) {
    $cleanup = [ordered]@{
        evidenceRoot = $EvidenceRoot
        scratchPath = $ScratchPath
        removed = $false
        reason = ''
    }
    try {
        $evidenceFull = [IO.Path]::GetFullPath($EvidenceRoot).TrimEnd('\')
        $scratchFull = [IO.Path]::GetFullPath($ScratchPath).TrimEnd('\')
        if ([IO.Path]::GetDirectoryName($evidenceFull) -ne $tempRoot -or `
            [IO.Path]::GetFileName($evidenceFull) -notlike 'etgm-539-freeze-*') {
            $cleanup['reason'] = 'evidence-root-outside-temp'
            return $cleanup
        }
        if ([IO.Path]::GetDirectoryName($scratchFull) -ne $evidenceFull) {
            $cleanup['reason'] = 'scratch-not-direct-child'
            return $cleanup
        }
        $currentOwner = [Security.Principal.WindowsIdentity]::GetCurrent().Name
        $scratchOwner = (Get-Acl -LiteralPath $scratchFull).Owner
        if ($scratchOwner -ne $currentOwner) {
            $cleanup['reason'] = 'scratch-owner-mismatch'
            return $cleanup
        }
        $cursor = $scratchFull
        while ($cursor) {
            $attributes = (Get-Item -LiteralPath $cursor -Force).Attributes
            if ($attributes -band [IO.FileAttributes]::ReparsePoint) {
                $cleanup['reason'] = 'scratch-ancestor-reparse'
                return $cleanup
            }
            if ($cursor -eq $tempRoot) { break }
            $cursor = [IO.Path]::GetDirectoryName($cursor)
        }
        $items = @(Get-ChildItem -LiteralPath $scratchFull -Recurse -Force)
        if (@($items | Where-Object {
            $_.Attributes -band [IO.FileAttributes]::ReparsePoint
        }).Count -gt 0) {
            $cleanup['reason'] = 'scratch-descendant-reparse'
            return $cleanup
        }
        if (@($items | Where-Object {
            !$_.PSIsContainer -and ($_.Name -eq 'result.json' -or $_.Extension -eq '.log')
        }).Count -gt 0) {
            $cleanup['reason'] = 'evidence-inside-scratch'
            return $cleanup
        }
        foreach ($evidencePath in $EvidencePaths) {
            if (!(Test-Path -LiteralPath $evidencePath)) { continue }
            $evidencePathFull = [IO.Path]::GetFullPath($evidencePath)
            if (!$evidencePathFull.StartsWith($evidenceFull + '\', [StringComparison]::OrdinalIgnoreCase) -or `
                $evidencePathFull.StartsWith($scratchFull + '\', [StringComparison]::OrdinalIgnoreCase)) {
                $cleanup['reason'] = 'evidence-dependency-outside-root'
                return $cleanup
            }
        }
        $liveProcesses = @(Get-Process | Where-Object {
            $_.Path -and $_.Path.StartsWith($scratchFull + '\', [StringComparison]::OrdinalIgnoreCase)
        })
        if ($liveProcesses.Count -gt 0) {
            $cleanup['reason'] = 'live-owned-process'
            return $cleanup
        }
        Remove-Item -LiteralPath $scratchFull -Recurse -Force
        $cleanup['removed'] = !(Test-Path -LiteralPath $scratchFull)
        if (!$cleanup['removed']) { $cleanup['reason'] = 'scratch-still-present' }
    } catch {
        $cleanup['reason'] = 'cleanup-error: ' + $_.Exception.Message
    }
    return $cleanup
}

$productNames = @(
    'EtgMultiplayerAuthoredAudioCapture.cs',
    'EtgMultiplayerAuthoredAudioDelivery.cs',
    'EtgMultiplayerAuthoredAudioEmitterLease.cs',
    'EtgMultiplayerAuthoredAudioJournal.cs',
    'EtgMultiplayerAuthoredAudioPlayback.cs',
    'EtgMultiplayerAuthoredAudioTransport.cs',
    'EtgMultiplayerDragunThunderAudio.cs',
    'EtgMultiplayerEnemyScriptAudio.cs'
)
$testNames = @(
    'AuthoredAudioCaptureTests.cs',
    'AuthoredAudioEmitterTests.cs',
    'AuthoredAudioJournalTests.cs',
    'AuthoredAudioLifecycleTests.cs',
    'AuthoredAudioListenerTests.cs',
    'AuthoredAudioOrderTests.cs',
    'AuthoredAudioPlaybackNativeFixture.cs',
    'AuthoredAudioPlaybackTests.cs',
    'AuthoredAudioQuarantineTests.cs',
    'AuthoredAudioRecoveryTests.cs',
    'AuthoredAudioResidualTests.cs',
    'AuthoredAudioTransportTests.cs',
    'FreezeDeathAudioTests.cs'
)
$variants = @(
    @{ name = 'none'; mutation = $null; expected = $null },
    @{ name = 'drop-freeze-source'; mutation = 'source'; expected = 'freeze-death-closure-' },
    @{ name = 'drop-terminal-at-capture'; mutation = 'terminal'; expected = 'freeze-death-terminal-' },
    @{ name = 'drop-persistent-emitter'; mutation = 'playback'; expected = 'freeze-death-site3-playback-' }
)
$results = @{}
$nativeResults = @{}
$failed = $false
$fatalError = $null
$baseline = $null
$baselineRun = $null
$baselineGreen = $false
$nativeGreen = $false
$mutationsKilled = 0

try {
    foreach ($variant in $variants) {
        $directory = Join-Path $scratch $variant.name
        $source = Join-Path $directory 'src'
        $tests = Join-Path $directory 'tests'
        $bin = Join-Path $directory 'bin'
        $inputs = Join-Path $directory 'inputs'
        New-Item -ItemType Directory -Path $source, $tests, $bin, $inputs | Out-Null
        foreach ($name in $productNames) {
            Copy-Item -LiteralPath (Join-Path $SourceDirectory $name) -Destination $source
        }
        foreach ($name in $testNames) {
            Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $tests
        }
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'AuthoredAudioNativeIlTests.cs') -Destination $tests
        Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'FreezeDeathAudioNativeIlTests.cs') -Destination $tests
        Copy-Item -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerMod.cs') -Destination $inputs
        Copy-Item -LiteralPath (Join-Path $SourceDirectory 'EtgMultiplayerProtocol.cs') -Destination $inputs

        if ($variant.mutation -eq 'source') {
            $path = Join-Path $source 'EtgMultiplayerEnemyScriptAudio.cs'
            $text = [IO.File]::ReadAllText($path)
            $text = Replace-Once $text 'yield return new CodeInstruction(OpCodes.Ldfld, actor);' @'
yield return new CodeInstruction(OpCodes.Pop);
                    yield return new CodeInstruction(OpCodes.Ldnull);
'@
            [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
        }
        if ($variant.mutation -eq 'terminal') {
            $path = Join-Path $source 'EtgMultiplayerAuthoredAudioCapture.cs'
            $text = [IO.File]::ReadAllText($path)
            $text = Replace-Once $text @'
terminalAtCapture = site == 3 && eventName == "Play_OBJ_crystal_shatter_01"
                    && owner.actor != null && owner.actor.healthHaver.IsDead };
'@ @'
terminalAtCapture = false };
'@
            [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
        }
        if ($variant.mutation -eq 'playback') {
            $path = Join-Path $source 'EtgMultiplayerAuthoredAudioPlayback.cs'
            $text = [IO.File]::ReadAllText($path)
            $text = Replace-Once $text @'
AuthoredAudioPlaybackPostEvent(frame.Name,
                frame.Site == 3 && frame.Name == "Play_OBJ_crystal_shatter_01"
                    ? GameManager.Instance.PrimaryPlayer.gameObject : emitter.gameObject);
'@ @'
AuthoredAudioPlaybackPostEvent(frame.Name, emitter.gameObject);
'@
            [IO.File]::WriteAllText($path, $text, [Text.UTF8Encoding]::new($false))
        }

        $mod = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerMod.cs'))
        $method = [regex]::Match($mod,
            '(?ms)^        public static void EnemyEnableHook\(AIActor __instance\)\s*\{.*?^        \}')
        if (!$method.Success) { throw 'EnemyEnableHook extraction failed' }
        if ([regex]::Matches($method.Value,
            [regex]::Escape('inst.ObserveOldKingActor(__instance);')).Count -ne 1) {
            throw 'EnemyEnableHook observer anchor mismatch'
        }
        $hook = $method.Value.Replace('inst.ObserveOldKingActor(__instance);',
            'inst.OnOldKingEnemyEnabled(__instance);')
        [IO.File]::WriteAllText((Join-Path $source 'ProductHook.cs'),
            "using System;`nusing UnityEngine;`nnamespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
            $hook + "`n} }`n", [Text.UTF8Encoding]::new($false))

        $protocol = [IO.File]::ReadAllText((Join-Path $inputs 'EtgMultiplayerProtocol.cs'))
        $revision = [regex]::Match($protocol, '(?m)^\s*public const byte Revision = (\d+);')
        if (!$revision.Success) { throw 'WireProtocol.Revision extraction failed' }
        [IO.File]::WriteAllText((Join-Path $source 'AudioFixtureProtocol.cs'),
            "namespace EtgMultiplayer { public static class AudioFixtureProtocol { " +
            "public const byte Revision = " + $revision.Groups[1].Value + "; } }`n",
            [Text.UTF8Encoding]::new($false))

        foreach ($dependency in $harmonyDependencies) {
            Copy-Item -LiteralPath $dependency -Destination $bin
        }
        $exe = Join-Path $bin 'FreezeDeathAudioRuntime.exe'
        $sources = @()
        foreach ($name in @($productNames) + @('ProductHook.cs', 'AudioFixtureProtocol.cs')) {
            $sources += Join-Path $source $name
        }
        foreach ($name in $testNames) { $sources += Join-Path $tests $name }
        $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            '-optimize-', "-out:$exe", "-r:$(Join-Path $bin '0Harmony.dll')", "-r:$system",
            '-define:AUTHORED_AUDIO_JOURNAL', '-define:AUTHORED_AUDIO_TRANSPORT',
            '-define:AUTHORED_AUDIO_PLAYBACK', '-define:AUTHORED_AUDIO_FREEZE_DEATH') + $sources
        $compileLog = Join-Path $root ($variant.name + '.compile.log')
        $runLog = Join-Path $root ($variant.name + '.run.log')
        $compileOutput = @(& $Compiler @arguments 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines($compileLog, [string[]]$compileOutput, [Text.UTF8Encoding]::new($false))
        $results[$variant.name] = [ordered]@{
            directory = $directory
            exe = $exe
            compileLog = $compileLog
            runLog = $runLog
            compileExit = $compileExit
            compileOutput = $compileOutput
            runtime = $null
            killed = $false
        }
    }

    $baseline = $results['none']
    if ($baseline.compileExit -eq 0) {
        $baseline['runtime'] = Invoke-TestProcess $baseline.exe @() $baseline.runLog
    }

    $baselineBin = Join-Path $baseline.directory 'bin'
    $nativeSources = @(
        @{ name = 'AuthoredAudioNativeIlTests'; source = 'AuthoredAudioNativeIlTests.cs';
            exe = 'AuthoredAudioNativeIlTests.exe'; candidate = $false },
        @{ name = 'FreezeDeathAudioNativeIlTests'; source = 'FreezeDeathAudioNativeIlTests.cs';
            exe = 'FreezeDeathAudioNativeIlTests.exe'; candidate = $true }
    )
    $nativeResults = @{}
    foreach ($native in $nativeSources) {
        if ($native.candidate -and $baseline.compileExit -ne 0) {
            $nativeResults[$native.name] = [ordered]@{
                status = 'not-run'
                reason = 'baseline-compile-failed'
                compileExit = 'NA'
                compileLog = 'NA'
                runLog = 'NA'
                run = $null
                exe = 'NA'
            }
            Write-Output ("NATIVEIL {0}=not-run reason=baseline-compile-failed" -f $native.name)
            continue
        }
        $nativeExe = Join-Path $baselineBin $native.exe
        $nativeArguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            "-out:$nativeExe", "-r:$baselineBin\Mono.Cecil.dll", "-r:$system",
            (Join-Path $baseline.directory ('tests\' + $native.source)))
        $nativeCompileLog = Join-Path $root ($native.name + '.compile.log')
        $nativeRunLog = Join-Path $root ($native.name + '.run.log')
        $nativeCompileOutput = @(& $Compiler @nativeArguments 2>&1 | ForEach-Object { "$_" })
        $nativeCompileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines($nativeCompileLog, [string[]]$nativeCompileOutput, [Text.UTF8Encoding]::new($false))
        $nativeResult = [ordered]@{ status = 'ran'; reason = ''; compileExit = $nativeCompileExit;
            compileLog = $nativeCompileLog; runLog = $nativeRunLog; run = $null; exe = $nativeExe }
        if ($nativeCompileExit -eq 0) {
            $nativeInputs = @($managed)
            if ($native.candidate) { $nativeInputs += $baseline.exe }
            $nativeResult['run'] = Invoke-TestProcess $nativeExe $nativeInputs $nativeRunLog
        }
        $nativeResults[$native.name] = $nativeResult
    }

    foreach ($variant in $variants) {
        $result = $results[$variant.name]
        if ($variant.name -ne 'none') {
            if ($result.compileExit -eq 0) {
                $result['runtime'] = Invoke-TestProcess $result.exe @('-only:freeze-death-') $result.runLog
                $run = $result.runtime
                $result['checkFailures'] = @($run.output | Where-Object { $_ -match '^FAIL ' }).Count
                $normalFailurePattern = '^FAIL ' + [regex]::Escape($variant.expected) + `
                    '.* Exception: assertion failed @'
                $normalFailureLines = @($run.output | Where-Object {
                    $_ -match $normalFailurePattern
                }).Count
                $result['normalFailures'] = $normalFailureLines
                $result['killed'] = $result.compileExit -eq 0 -and $run.exit -eq 1 -and `
                    $normalFailureLines -gt 0 -and `
                    $run.unexpected -eq 0 -and [int]$run.summary['failures'] -gt 0
            }
        }
    }

    $baselineRun = $baseline.runtime
    $oldNative = $nativeResults['AuthoredAudioNativeIlTests']
    $newNative = $nativeResults['FreezeDeathAudioNativeIlTests']
    $baselineGreen = $false
    if ($baseline.compileExit -eq 0 -and $baselineRun -ne $null) {
        $baselineGreen = $baselineRun.exit -eq 0 -and `
            $baselineRun.unexpected -eq 0 -and `
            [int]$baselineRun.summary['failures'] -eq 0 -and `
            [int]$baselineRun.summary['blocked'] -eq 0 -and `
            [int]$baselineRun.summary['uncovered'] -eq 0
    }
    $oldNativeGreen = $false
    if ($oldNative.compileExit -eq 0 -and $oldNative.run -ne $null) {
        $oldNativeGreen = $oldNative.run.exit -eq 0 -and `
            [int]$oldNative.run.summary['failures'] -eq 0 -and `
            [int]$oldNative.run.summary['unexpected'] -eq 0
    }
    $newNativeGreen = $false
    if ($newNative.compileExit -eq 0 -and $newNative.run -ne $null) {
        $newNativeGreen = $newNative.run.exit -eq 0 -and `
            [int]$newNative.run.summary['failures'] -eq 0 -and `
            [int]$newNative.run.summary['unexpected'] -eq 0 -and `
            [int]$newNative.run.summary['closureIl'] -eq 45
    }
    $nativeGreen = $oldNativeGreen -and $newNativeGreen
    $mutationsKilled = @($variants | Where-Object {
        $_.name -ne 'none' -and $results[$_.name]['killed']
    }).Count
    $allGreen = $baselineGreen -and $nativeGreen -and $mutationsKilled -eq 3
    $closureIl = if ($newNative.run -eq $null) { 'NA' } else { $newNative.run.summary['closureIl'] }

    $originalRuntimeExit = if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.exit }
    $originalNativeExit = if ($newNative.run -eq $null) { 'NA' } else { $newNative.run.exit }
    $originalOldNativeExit = if ($oldNative.run -eq $null) { 'NA' } else { $oldNative.run.exit }
    Write-Output ("ORIGINAL compile={0} runtime={1} nativeil=compile:{2}/run:{3} old_nativeil=compile:{4}/run:{5} checks={6} failures={7} blocked={8} uncovered={9}" -f `
        $baseline.compileExit, $originalRuntimeExit, $newNative.compileExit, $originalNativeExit,
        $oldNative.compileExit, $originalOldNativeExit,
        $(if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.summary['checks'] }),
        $(if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.summary['failures'] }),
        $(if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.summary['blocked'] }),
        $(if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.summary['uncovered'] }))
    if (!$baselineGreen) {
        $failed = $true
        Show-Failure 'none' $baseline $baseline.compileLog $baseline.runLog
    }
    foreach ($variant in @($variants | Where-Object { $_.name -ne 'none' })) {
        $result = $results[$variant.name]
        $run = $result.runtime
        Write-Output ("MUTATION {0} compile={1} runtime={2} checkfail={3} normalfail={4} unexpected={5} killed={6}" -f `
            $variant.name, $result.compileExit, $(if ($run -eq $null) { 'NA' } else { $run.exit }),
            $(if ($run -eq $null) { 'NA' } else { $result.checkFailures }),
            $(if ($run -eq $null) { 'NA' } else { $result.normalFailures }),
            $(if ($run -eq $null) { 'NA' } else { $run.unexpected }),
            $(if ($result.killed) { 'yes' } else { 'no' }))
        if (!$result.killed) {
            $failed = $true
            Show-Failure $variant.name $result $result.compileLog $result.runLog
        }
    }
    Write-Output ("SUMMARY issue=539 variants=4 original={0} mutations={1}/3 nativeil={2} closureIl={3} nativeUnityExecution=false" -f `
        $(if ($baselineGreen) { 'pass' } else { 'fail' }), $mutationsKilled,
        $(if ($nativeGreen) { 'pass' } else { 'fail' }), $closureIl)
    if (!$nativeGreen) {
        $failed = $true
        foreach ($native in @($oldNative, $newNative)) {
            if ($native.status -eq 'not-run') {
                Write-Output ("NATIVEIL not-run reason={0}" -f $native.reason)
            }
            if ($native.compileLog -ne 'NA' -and (Test-Path -LiteralPath $native.compileLog) -and `
                $native.compileExit -ne 0) {
                Get-Content -LiteralPath $native.compileLog | Select-Object -Last 40 |
                    ForEach-Object { "NATIVE_COMPILE $_" }
            }
            if ($native.run -ne $null) {
                $native.run.output | Select-Object -Last 40 | ForEach-Object { "NATIVE_RUNTIME $_" }
            }
        }
    }
    if (!$allGreen) { $failed = $true }
} catch {
    $failed = $true
    $fatalError = $_.Exception.ToString()
    Write-Output ("FATAL " + $_.Exception.Message)
}

$evidencePaths = @()
foreach ($result in $results.Values) {
    $evidencePaths += $result['compileLog']
    $evidencePaths += $result['runLog']
}
foreach ($native in $nativeResults.Values) {
    $evidencePaths += $native['compileLog']
    $evidencePaths += $native['runLog']
}
$cleanup = Remove-OwnedScratch $root $scratch $evidencePaths
if (!$cleanup['removed']) { $failed = $true }

$variantEvidence = @()
foreach ($variant in $variants) {
    $entry = $results[$variant.name]
    if ($entry -eq $null) {
        $variantEvidence += [ordered]@{
            name = $variant.name; mutation = $variant.mutation; expected = $variant.expected
            compileExit = 'NA'; runtimeExit = 'NA'; runtimeSummary = @{}; runtimeUnexpected = 'NA'
            checkFailures = 'NA'; normalFailures = 'NA'; killed = $false
            compileLog = 'NA'; runLog = 'NA'
        }
        continue
    }
    $run = $entry.runtime
    $variantEvidence += [ordered]@{
        name = $variant.name
        mutation = $variant.mutation
        expected = $variant.expected
        compileExit = $entry.compileExit
        runtimeExit = if ($run -eq $null) { 'NA' } else { $run.exit }
        runtimeSummary = if ($run -eq $null) { @{} } else { $run.summary }
        runtimeUnexpected = if ($run -eq $null) { 'NA' } else { $run.unexpected }
        checkFailures = if ($entry.Contains('checkFailures')) { $entry.checkFailures } else { 'NA' }
        normalFailures = if ($entry.Contains('normalFailures')) { $entry.normalFailures } else { 'NA' }
        killed = $entry.killed
        compileLog = $entry.compileLog
        runLog = $entry.runLog
    }
}

$originalEntry = $results['none']
$originalRuntime = if ($originalEntry -eq $null) { $null } else { $originalEntry.runtime }
$oldNativeEntry = $nativeResults['AuthoredAudioNativeIlTests']
$newNativeEntry = $nativeResults['FreezeDeathAudioNativeIlTests']
$nativeEvidence = [ordered]@{
    old = if ($oldNativeEntry -eq $null) { $null } else { [ordered]@{
        status = $oldNativeEntry.status
        reason = $oldNativeEntry.reason
        compileExit = $oldNativeEntry.compileExit
        compileLog = $oldNativeEntry.compileLog
        runtimeExit = if ($oldNativeEntry.run -eq $null) { 'NA' } else { $oldNativeEntry.run.exit }
        runtimeSummary = if ($oldNativeEntry.run -eq $null) { @{} } else { $oldNativeEntry.run.summary }
        runtimeUnexpected = if ($oldNativeEntry.run -eq $null) { 'NA' } else { $oldNativeEntry.run.unexpected }
        runLog = $oldNativeEntry.runLog
    } }
    new = if ($newNativeEntry -eq $null) { $null } else { [ordered]@{
        status = $newNativeEntry.status
        reason = $newNativeEntry.reason
        compileExit = $newNativeEntry.compileExit
        compileLog = $newNativeEntry.compileLog
        runtimeExit = if ($newNativeEntry.run -eq $null) { 'NA' } else { $newNativeEntry.run.exit }
        runtimeSummary = if ($newNativeEntry.run -eq $null) { @{} } else { $newNativeEntry.run.summary }
        runtimeUnexpected = if ($newNativeEntry.run -eq $null) { 'NA' } else { $newNativeEntry.run.unexpected }
        runLog = $newNativeEntry.runLog
    } }
}

$resultObject = [ordered]@{
    issue = 539
    status = if ($failed) { 'failed' } else { 'passed' }
    sourceDirectory = $SourceDirectory
    managedDirectory = $ManagedDirectory
    compiler = $Compiler
    evidenceRoot = $root
    fatalError = if ($fatalError -eq $null) { $null } else { $fatalError }
    original = [ordered]@{
        compileExit = if ($originalEntry -eq $null) { 'NA' } else { $originalEntry.compileExit }
        runtimeExit = if ($originalRuntime -eq $null) { 'NA' } else { $originalRuntime.exit }
        runtimeSummary = if ($originalRuntime -eq $null) { @{} } else { $originalRuntime.summary }
        runtimeUnexpected = if ($originalRuntime -eq $null) { 'NA' } else { $originalRuntime.unexpected }
        compileLog = if ($originalEntry -eq $null) { 'NA' } else { $originalEntry.compileLog }
        runLog = if ($originalEntry -eq $null) { 'NA' } else { $originalEntry.runLog }
    }
    variants = $variantEvidence
    native = $nativeEvidence
    cleanup = $cleanup
}
$resultPath = Join-Path $root 'result.json'
[IO.File]::WriteAllText($resultPath,
    ($resultObject | ConvertTo-Json -Depth 10), [Text.UTF8Encoding]::new($false))
Write-Output "EVIDENCE $root"
Write-Output "RESULT $resultPath"
if ($failed) { exit 1 }
exit 0
