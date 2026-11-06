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
$harmony = Join-Path $BepInExCore '0Harmony.dll'
$cecil = Join-Path $BepInExCore 'Mono.Cecil.dll'
$system = Join-Path $framework 'System.dll'
$managed = @((Join-Path $ManagedDirectory 'Assembly-CSharp.dll'),
    (Join-Path $ManagedDirectory 'Assembly-CSharp-firstpass.dll'))
foreach ($path in @($harmony, $cecil, $system) + $managed) {
    if (!(Test-Path -LiteralPath $path)) { throw "Missing input: $path" }
}
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
$root = Join-Path $tempRoot ('etgm-539-freeze-' + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $root) { throw 'FRESH_TEMP_OUTPUT_REQUIRED' }
New-Item -ItemType Directory -Path $root | Out-Null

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
    $unexpected = if ($summaryLine.Count -eq 0 -or ($exit -ne 0 -and $exit -ne 1) -or $hookErrors -gt 0) { 1 } else { 0 }
    return [ordered]@{
        exit = $exit
        output = $output
        summary = $summary
        summaryLine = if ($summaryLine.Count -eq 0) { $null } else { $summaryLine[0] }
        unexpected = $unexpected
    }
}

function Show-Failure([string]$Name, [object]$Result, [string]$CompileLog, [string]$RunLog) {
    Write-Output "FAILED_VARIANT $Name"
    if (Test-Path -LiteralPath $CompileLog) { Get-Content -LiteralPath $CompileLog | Select-Object -Last 40 | ForEach-Object { "COMPILE $_" } }
    if (Test-Path -LiteralPath $RunLog) { Get-Content -LiteralPath $RunLog | Select-Object -Last 60 | ForEach-Object { "RUNTIME $_" } }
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
$failed = $false

try {
    foreach ($variant in $variants) {
        $directory = Join-Path $root $variant.name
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
            $text = Replace-Once $text 'yield return new CodeInstruction(OpCodes.Ldfld, actor);' 'yield return new CodeInstruction(OpCodes.Ldnull);'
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

        Copy-Item -LiteralPath $harmony -Destination $bin
        $exe = Join-Path $bin 'FreezeDeathAudioRuntime.exe'
        $sources = @()
        foreach ($name in @($productNames) + @('ProductHook.cs', 'AudioFixtureProtocol.cs')) {
            $sources += Join-Path $source $name
        }
        foreach ($name in $testNames) { $sources += Join-Path $tests $name }
        $arguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            '-optimize-', "-out:$exe", "-r:$bin\0Harmony.dll", "-r:$system",
            '-define:AUTHORED_AUDIO_JOURNAL', '-define:AUTHORED_AUDIO_TRANSPORT',
            '-define:AUTHORED_AUDIO_PLAYBACK', '-define:AUTHORED_AUDIO_FREEZE_DEATH') + $sources
        $compileLog = Join-Path $directory 'compile.log'
        $compileOutput = @(& $Compiler @arguments 2>&1 | ForEach-Object { "$_" })
        $compileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines($compileLog, [string[]]$compileOutput, [Text.UTF8Encoding]::new($false))
        $results[$variant.name] = [ordered]@{
            directory = $directory
            exe = $exe
            compileLog = $compileLog
            compileExit = $compileExit
            compileOutput = $compileOutput
            runtime = $null
            killed = $false
        }
    }

    $baseline = $results['none']
    if ($baseline.compileExit -eq 0) {
        $baseline['runtime'] = Invoke-TestProcess $baseline.exe @() (Join-Path $baseline.directory 'run.log')
    }

    $baselineBin = Join-Path $baseline.directory 'bin'
    Copy-Item -LiteralPath $cecil -Destination $baselineBin
    $nativeSources = @(
        @{ name = 'AuthoredAudioNativeIlTests'; source = 'AuthoredAudioNativeIlTests.cs';
            exe = 'AuthoredAudioNativeIlTests.exe'; candidate = $false },
        @{ name = 'FreezeDeathAudioNativeIlTests'; source = 'FreezeDeathAudioNativeIlTests.cs';
            exe = 'FreezeDeathAudioNativeIlTests.exe'; candidate = $true }
    )
    $nativeResults = @{}
    foreach ($native in $nativeSources) {
        $nativeExe = Join-Path $baselineBin $native.exe
        $nativeArguments = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
            "-out:$nativeExe", "-r:$baselineBin\Mono.Cecil.dll", "-r:$system",
            (Join-Path $baseline.directory ('tests\' + $native.source)))
        $nativeCompileLog = Join-Path $baseline.directory ($native.name + '-compile.log')
        $nativeCompileOutput = @(& $Compiler @nativeArguments 2>&1 | ForEach-Object { "$_" })
        $nativeCompileExit = $LASTEXITCODE
        [IO.File]::WriteAllLines($nativeCompileLog, [string[]]$nativeCompileOutput, [Text.UTF8Encoding]::new($false))
        $nativeResult = [ordered]@{ compileExit = $nativeCompileExit; compileLog = $nativeCompileLog;
            run = $null; exe = $nativeExe }
        if ($nativeCompileExit -eq 0) {
            $nativeInputs = @($managed)
            if ($native.candidate) { $nativeInputs += $baseline.exe }
            $nativeResult['run'] = Invoke-TestProcess $nativeExe $nativeInputs (
                Join-Path $baseline.directory ($native.name + '.log'))
        }
        $nativeResults[$native.name] = $nativeResult
    }

    foreach ($variant in $variants) {
        $result = $results[$variant.name]
        if ($variant.name -ne 'none') {
            if ($result.compileExit -eq 0) {
                $result['runtime'] = Invoke-TestProcess $result.exe @('-only:freeze-death-') (
                    Join-Path $result.directory 'run.log')
                $run = $result.runtime
                $normalFail = @($run.output | Where-Object {
                    $_ -match ('^FAIL ' + [regex]::Escape($variant.expected))
                }).Count -gt 0
                $result['killed'] = $result.compileExit -eq 0 -and $run.exit -eq 1 -and $normalFail
                    -and $run.unexpected -eq 0 -and [int]$run.summary['failures'] -gt 0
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
        $oldNativeGreen = $oldNative.run.exit -eq 0 -and [int]$oldNative.run.summary['failures'] -eq 0
    }
    $newNativeGreen = $false
    if ($newNative.compileExit -eq 0 -and $newNative.run -ne $null) {
        $newNativeGreen = $newNative.run.exit -eq 0 -and `
            [int]$newNative.run.summary['failures'] -eq 0 -and `
            [int]$newNative.run.summary['closureIl'] -eq 45
    }
    $nativeGreen = $oldNativeGreen -and $newNativeGreen
    $mutationsKilled = @($variants | Where-Object {
        $_.name -ne 'none' -and $results[$_.name]['killed']
    }).Count
    $allGreen = $baselineGreen -and $nativeGreen -and $mutationsKilled -eq 3
    $closureIl = if ($newNative.run -eq $null) { 'NA' } else { $newNative.run.summary['closureIl'] }

    if ($baselineGreen) {
        Write-Output ("ORIGINAL compile=0 runtime=0 nativeil=0 old_nativeil=0 checks={0} failures={1} blocked={2} uncovered={3}" -f `
            $baselineRun.summary['checks'], $baselineRun.summary['failures'],
            $baselineRun.summary['blocked'], $baselineRun.summary['uncovered'])
    } else {
        $failed = $true
        Write-Output ("ORIGINAL compile={0} runtime={1} nativeil={2} old_nativeil={3}" -f `
            $baseline.compileExit, $(if ($baselineRun -eq $null) { 'NA' } else { $baselineRun.exit }),
            $(if ($newNative.run -eq $null) { 'NA' } else { $newNative.run.exit }),
            $(if ($oldNative.run -eq $null) { 'NA' } else { $oldNative.run.exit }))
        Show-Failure 'none' $baseline $baseline.compileLog (Join-Path $baseline.directory 'run.log')
    }
    foreach ($variant in @($variants | Where-Object { $_.name -ne 'none' })) {
        $result = $results[$variant.name]
        $run = $result.runtime
        Write-Output ("MUTATION {0} compile={1} runtime={2} checkfail={3} unexpected={4} killed={5}" -f `
            $variant.name, $result.compileExit, $(if ($run -eq $null) { 'NA' } else { $run.exit }),
            $(if ($run -eq $null) { 'NA' } else { @($run.output | Where-Object { $_ -match '^FAIL freeze-death-' }).Count }),
            $(if ($run -eq $null) { 'NA' } else { $run.unexpected }),
            $(if ($result.killed) { 'yes' } else { 'no' }))
        if (!$result.killed) {
            $failed = $true
            Show-Failure $variant.name $result $result.compileLog (Join-Path $result.directory 'run.log')
        }
    }
    Write-Output ("SUMMARY issue=539 variants=4 original={0} mutations={1}/3 nativeil={2} closureIl={3} nativeUnityExecution=false" -f `
        $(if ($baselineGreen) { 'pass' } else { 'fail' }), $mutationsKilled,
        $(if ($nativeGreen) { 'pass' } else { 'fail' }), $closureIl)
    if (!$nativeGreen) {
        $failed = $true
        foreach ($native in @($oldNative, $newNative)) {
            if ($native.compileExit -ne 0) {
                Get-Content -LiteralPath $native.compileLog | Select-Object -Last 40 |
                    ForEach-Object { "NATIVE_COMPILE $_" }
            }
            if ($native.run -ne $null) {
                $native.run.output | Select-Object -Last 40 | ForEach-Object { "NATIVE_RUNTIME $_" }
            }
        }
    }
    if (!$allGreen) { $failed = $true }
} finally {
    $resolved = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($resolved) -ne $tempRoot -or `
        [IO.Path]::GetFileName($resolved) -notlike 'etgm-539-freeze-*') {
        throw "Refusing cleanup outside fresh TEMP root: $resolved"
    }
    if (Test-Path -LiteralPath $resolved) { Remove-Item -LiteralPath $resolved -Recurse -Force }
}
if ($failed) { exit 1 }
exit 0
