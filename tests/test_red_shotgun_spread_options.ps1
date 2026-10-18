#requires -Version 7.0
# Pure option and admission test for the dedicated red shotgun native entry
# (tests/test_red_shotgun_spread_native.ps1 plus its runner gate in run_real_play_probe.ps1).
#
# g168 (issue #36, parent #23). This file checks the launch surface and the admission contract
# without launching a game, starting a child process, creating a backup or writing a temp file:
#   * the wrapper admits only red-shotgun-spread; Performance requires the real overlap load;
#   * the wave-mode switch admits 'legacy' and 'script-overlap' only, and the default is the single
#     volley;
#   * the instance record really admits a native entry bound to issue #36 with the original five
#     relative angles and speed 5;
#   * the new schedule class parses the two modes and refuses anything else (run as real code by
#     extracting the plain managed class from the real source, not by reading its text);
#   * the entry source is present and bound in the runner's frozen source list (checked as a fact
#     and reported; the runner itself is coordinator-owned).
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Out)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$script:checks = 0
function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw "FAIL: $Message" }
    $script:checks++
    Write-Output "PASS $Message"
}
function Get-Parsed([string]$Path) {
    $tokens = $null
    $errors = $null
    $ast = [Management.Automation.Language.Parser]::ParseFile($Path, [ref]$tokens, [ref]$errors)
    if ($errors.Count) { throw "$Path has parse errors: $($errors[0].Message)" }
    return $ast
}
$testsRoot = $PSScriptRoot
$wrapperPath = Join-Path $testsRoot 'test_red_shotgun_spread_native.ps1'
$runnerPath = Join-Path $testsRoot 'run_real_play_probe.ps1'
$probePath = Join-Path $testsRoot 'RealPlayProbe.cs'
$fixturePath = Join-Path $testsRoot 'RealPlayProjectileInstance.cs'
$sourcePath = Join-Path $testsRoot 'RealPlayRedShotgunInstance.cs'
$instanceRecordPath = Join-Path $testsRoot 'projectile-instances\red-shotgun-spread.json'
foreach ($required in @($wrapperPath, $runnerPath, $probePath, $fixturePath, $sourcePath, $instanceRecordPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
Assert-True ($null -ne $wrapperAst -and $null -ne $runnerAst) 'the two real PowerShell scripts parse'
# .cs files are C#, not PowerShell scripts: the PowerShell AST reports their `using` directives as
# script parse errors, so they are read as text and checked by the real C# compiler in step 4 instead.
$fixtureText = [string](Get-Content -LiteralPath $fixturePath -Raw)
$entryText = [string](Get-Content -LiteralPath $sourcePath -Raw)
$wrapperText = [string](Get-Content -LiteralPath $wrapperPath -Raw)
$runnerText = [string](Get-Content -LiteralPath $runnerPath -Raw)

# --- 1. Wrapper parameter surface: one admitted instance, split measurement, two wave modes.
$parameters = $wrapperAst.ParamBlock.Parameters
$instanceParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Instance' })
Assert-True ($instanceParam.Count -eq 1) 'wrapper declares exactly one Instance parameter'
$instanceSet = @($instanceParam[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($instanceSet -join ',') -ceq 'red-shotgun-spread') 'Instance admits exactly red-shotgun-spread'
Assert-True ($instanceParam[0].DefaultValue.SafeGetValue() -ceq 'red-shotgun-spread') 'Instance default is the admitted instance'
$measurementParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Measurement' })[0]
$measurementSet = @($measurementParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($measurementSet -join ',') -ceq 'Motion,Performance') 'Measurement admits distinct Motion and Performance runs'
Assert-True ($measurementParam.DefaultValue.SafeGetValue() -ceq 'Motion') 'Measurement defaults to Motion'
$graphicsParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'GraphicsThreading' })[0]
$graphicsSet = @($graphicsParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($graphicsSet -join ',') -ceq 'default,single') 'GraphicsThreading admits exactly default,single'
Assert-True ($graphicsParam.DefaultValue.SafeGetValue() -ceq 'default') 'GraphicsThreading defaults to default'
$waveParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'WaveMode' })
Assert-True ($waveParam.Count -eq 1) 'wrapper declares exactly one WaveMode parameter'
$waveSet = @($waveParam[0].Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($waveSet -join ',') -ceq 'legacy,script-overlap') 'WaveMode admits legacy and script-overlap only'
Assert-True ($waveParam[0].DefaultValue.SafeGetValue() -ceq 'legacy') 'WaveMode defaults to the single volley'

# Bind the real parameter block: an unknown value must be rejected by binding itself.
$realParams = [scriptblock]::Create(
    $wrapperAst.ParamBlock.Extent.Text + "`nprocess { @{ Instance = `$Instance; Measurement = `$Measurement; GraphicsThreading = `$GraphicsThreading; WaveMode = `$WaveMode } }")
$bound = & $realParams -Instance 'red-shotgun-spread'
Assert-True ($bound.Instance -ceq 'red-shotgun-spread' -and $bound.WaveMode -ceq 'legacy') 'the admitted instance binds with the single-volley default'
foreach ($bad in @(
    @{ name = 'unknown-instance'; mode = @{ Instance = 'chancebulon-mouth' } },
    @{ name = 'instance-off-set'; mode = @{ Instance = 'red-shotgun-spread2' } },
    @{ name = 'measurement-off-set'; mode = @{ Measurement = 'Perf' } },
    @{ name = 'graphics-off-set'; mode = @{ GraphicsThreading = 'quad' } },
    @{ name = 'wave-off-set'; mode = @{ WaveMode = 'overlap' } }
)) {
    $rejected = $false
    try { $null = & $realParams @($bad.mode) } catch { $rejected = $true }
    Assert-True $rejected "invalid binding is rejected: $($bad.name)"
}

# --- 2. Wrapper admission gates: full pressure load required, single only as a motion diagnostic,
#        and the always-requested fixture arena plus the two-peer spread check must be wired.
Assert-True ($wrapperText -match 'Performance requires the real overlapping 64-volley load') `
    'wrapper requires the original pressure load for Performance'
Assert-True ($wrapperText -match "-ProjectileInstanceArena'\s*," -or $wrapperText -match "-ProjectileInstanceArena'\s*$") `
    'wrapper always requests the fixture arena'
Assert-True ($wrapperText -match 'Assert-NativePeerIdentity -Native \$native' -and
    $wrapperText -match 'Assert-NativeArenaIdentity -Native \$native') 'wrapper verifies peer identity and the arena'
Assert-True ($wrapperText -match 'function Assert-NativePeerIdentity' -and
    $wrapperText -match '\$VolleySize' -and $wrapperText -match 'aimedRelativeAnglesDegrees') `
    'the peer check declares its own VolleySize input and validates the aimed relative angles'
$labelGate = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Extent.Text -match [regex]::Escape("`$Measurement -eq 'Performance'") -and
        $node.Extent.Text -match [regex]::Escape("`$WaveMode -ne 'script-overlap'") -and $node.Extent.Text -match '\bthrow\b'
}, $true))
Assert-True ($labelGate.Count -ge 1) 'the pressure admission gate is a real throw'

# The instance record is read here because the argv regression below needs its admitted volley size.
$record = Get-Content -LiteralPath $instanceRecordPath -Raw | ConvertFrom-Json

# --- 2b. The runner argv really carries the admitted volley size (g173/g175, issue #36).
# The g172 native run failed with "Missing an argument for parameter 'ProjectileCount'" because the
# argv referenced a name the wrapper never bound. Checking that a string appears in the script would
# not have caught it, and neither would feeding the count in as a known-good value: what matters is
# the value the wrapper's own construction produces from the instance record. So the wrapper's real
# volley-size initializer and its real $arguments assignment are executed together, in one scope,
# with only the instance record and the other required inputs supplied - never a pre-made count.
$argvAssignment = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments'
}, $true))
Assert-True ($argvAssignment.Count -eq 1) 'the wrapper builds the runner argv exactly once'
$argvText = $argvAssignment[0].Right.Extent.Text
Assert-True ($argvText -match '^\s*@\(') 'the runner argv is a real argument array literal'
# The real volley-size initialization: the assignment that reads the admitted record's volley_size.
# It is located by shape, not by a fixed spelling, so the name the argv reads is taken from the source
# instead of being asserted, and a rename cannot make this check pass by accident.
$volleyFeed = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -match '^\$volleySize$' -and
        $node.Right.Extent.Text -match 'volley_size'
}, $true))
Assert-True ($volleyFeed.Count -eq 1) 'the wrapper initializes the volley size from the instance record exactly once'
$feedTarget = $volleyFeed[0].Left.Extent.Text
# Which names the real argv reads, again from the AST rather than assumed.
$argvNames = @([Management.Automation.Language.Parser]::ParseInput(
    '$arguments = ' + $argvText, [ref]$null, [ref]$null).FindAll({
        param($node)
        $node -is [Management.Automation.Language.VariableExpressionAst]
    }, $true) | ForEach-Object { $_.VariablePath.UserPath } | Sort-Object -Unique)
Assert-True (@($argvNames) -ccontains $feedTarget.TrimStart('$')) `
    "the real argv reads the very name the initialization assigns ($feedTarget; argv reads: $($argvNames -join ', '))"
$feedText = $volleyFeed[0].Extent.Text
# The real construction exactly as the wrapper runs it: one scope, real initializer, real argv.
# $instanceCase is the admitted record itself - the same object the wrapper reads from disk - so the
# volley count flows from the record into the argv and is never supplied here.
$argvRunner = [scriptblock]::Create(@"
param(`$Instance, `$instanceCase, `$WaveMode, `$Seconds, `$ProductPath, `$native, `$pwsh, `$GraphicsThreading, `$PSScriptRoot, `$Measurement = 'Motion')
$feedText
`$arguments = $argvText
`$arguments
"@)
$realArgv = @(& $argvRunner -Instance 'red-shotgun-spread' -instanceCase $record `
    -WaveMode 'legacy' -Seconds 15 `
    -ProductPath 'C:\product\EtgMultiplayerMod.dll' -native 'C:\out\native' -pwsh 'pwsh.exe' `
    -GraphicsThreading 'default' -PSScriptRoot $testsRoot)
Assert-True ($realArgv.Count -gt 0 -and $realArgv[0] -ceq '-NoProfile') 'the real argv starts a child PowerShell 7 with -NoProfile'
$countIndexes = @(0..($realArgv.Count - 1) | Where-Object { $realArgv[$_] -ceq '-ProjectileCount' })
Assert-True ($countIndexes.Count -eq 1) 'the real argv passes -ProjectileCount exactly once'
$countValue = $realArgv[$countIndexes[0] + 1]
Assert-True ($countValue -eq 5 -and $countValue -is [int]) `
    "the real argv passes -ProjectileCount 5 as the admitted volley size (got '$countValue')"
# Fail-first control: the same construction with the real initializer removed must stop producing
# that count. This runs entirely in memory; the wrapper on disk is never touched. An unbound name does
# not throw here - it silently yields $null, which is exactly how g172 lost the value - so the control
# inspects the resulting value, the same thing the check above inspects.
$strippedText = $feedText.Trim()
$strippedBody = $argvRunner.ToString().Replace($strippedText, '').Trim()
Assert-True ($strippedBody -cne $argvRunner.ToString()) 'the fail-first control really removed the initialization'
$strippedRunner = [scriptblock]::Create($strippedBody)
$strippedFailed = $false
try {
    $strippedArgv = @(& $strippedRunner -Instance 'red-shotgun-spread' -instanceCase $record `
        -WaveMode 'legacy' -Seconds 15 `
        -ProductPath 'C:\product\EtgMultiplayerMod.dll' -native 'C:\out\native' -pwsh 'pwsh.exe' `
        -GraphicsThreading 'default' -PSScriptRoot $testsRoot)
    $strippedIndexes = @(0..($strippedArgv.Count - 1) | Where-Object { $strippedArgv[$_] -ceq '-ProjectileCount' })
    $strippedValue = if ($strippedIndexes.Count -eq 1) { $strippedArgv[$strippedIndexes[0] + 1] } else { $null }
    $strippedFailed = -not ($strippedValue -eq 5 -and $strippedValue -is [int])
} catch {
    # Throwing also means the unchecked construction cannot pass, so the control is satisfied.
    $strippedFailed = $true
}
Assert-True $strippedFailed 'without the real initialization the same value check fails (fail-first control)'
# The receipt and the peer check must carry the same one volley size. -match against a single string
# returns one bool, so it is asserted directly; @(...).Count is 1 whether the match succeeded or not.
Assert-True ($wrapperText -match 'volleySize=\$volleySize') 'the receipt records the same one admitted volley size'
Assert-True ($wrapperText -match '(?s)Assert-NativePeerIdentity[^\r\n]*?\s*\r?\n\s*-VolleySize \$volleySize') `
    'the peer identity check receives that same volley size value'

# --- 3. Instance record: admits a native entry bound to #36 with the original geometry.
Assert-True ($record.schema -eq 1 -and $record.issue_id -eq 36) 'instance record is schema 1 for issue 36'
Assert-True ($record.native_entry -and $record.native_entry.admitted -eq $true) 'instance record admits a native entry'
Assert-True ($record.native_entry.wrapper -ceq 'tests/test_red_shotgun_spread_native.ps1') 'native entry names this wrapper'
Assert-True ($record.native_entry.volley_size -eq 5) 'native entry declares a five-shot volley'
$angles = @($record.native_entry.aimed_relative_angles_degrees)
Assert-True (($angles -join ',') -ceq '-12,-6,0,6,12') 'native entry declares the original relative angles'
Assert-True ([double]$record.native_entry.aimed_speed -eq 5) 'native entry declares the original speed 5'
Assert-True ($record.native_status -ceq 'failed' -and -not $record.close_eligible) `
    'the prior native failure is preserved; this development edit claims no native pass'

# --- 4. The schedule class runs as real code: extract the plain managed class and execute it.
$scheduleStart = $entryText.IndexOf('public sealed class RedShotgunWavePlan', [StringComparison]::Ordinal)
Assert-True ($scheduleStart -ge 0) 'the real source carries the schedule class'
$scheduleEnd = $entryText.IndexOf('public sealed class RedShotgunVolleyRecord', $scheduleStart, [StringComparison]::Ordinal)
Assert-True ($scheduleEnd -gt $scheduleStart) 'the schedule class is bounded by its record class'
$scheduleText = $entryText.Substring($scheduleStart, $scheduleEnd - $scheduleStart)
$scheduleChecks = @'
using System;
public static class RedShotgunScheduleProbe {
    private static int checks, failures;
    private static void Check(bool ok, string name) {
        checks++;
        if (ok) { Console.WriteLine("PASS " + name); return; }
        failures++; Console.WriteLine("FAIL " + name);
    }
    public static int Main() {
        Check(RedShotgunWavePlan.ParseMode(null) == RedShotgunWavePlan.ModeLegacy, "parse-null-is-legacy");
        Check(RedShotgunWavePlan.ParseMode("") == RedShotgunWavePlan.ModeLegacy, "parse-empty-is-legacy");
        Check(RedShotgunWavePlan.ParseMode("legacy") == RedShotgunWavePlan.ModeLegacy, "parse-legacy");
        Check(RedShotgunWavePlan.ParseMode("script-overlap") == RedShotgunWavePlan.ModeScriptOverlap, "parse-overlap");
        bool rejected = false;
        try { RedShotgunWavePlan.ParseMode("overlap"); } catch (InvalidOperationException) { rejected = true; }
        Check(rejected, "parse-refuses-unknown");
        RedShotgunWavePlan single = RedShotgunWavePlan.Create(null, 15f);
        Check(single.mode == RedShotgunWavePlan.ModeLegacy && single.waves == 1 && !single.Overlaps
            && single.RequestedTotal == 5 && single.minimumSeconds == 15f, "single-is-one-volley-and-full-observation");
        Check(single.WaveDue(0, 0) && !single.WaveDue(1, 100000), "single-fires-once");
        RedShotgunWavePlan overlap = RedShotgunWavePlan.Create("script-overlap", 15f);
        Check(overlap.Overlaps && overlap.waves == 64 && overlap.RequestedTotal == 320, "overlap-is-64-original-volleys");
        Check(!overlap.WaveDue(1, 0) && overlap.WaveDue(1, overlap.spacingTicks)
            && overlap.WaveDue(4, overlap.FinalLifecycleTick), "overlap-schedule-is-tick-based");
        Check(overlap.FinalLifecycleTick == 63 * overlap.spacingTicks + overlap.lifetimeTicks,
            "overlap-final-tick-covers-the-last-lifetime");
        Check(overlap.spacingTicks < overlap.lifetimeTicks, "overlap-waves-really-overlap");
        // g201 (#36): the plan is the dispatch bound as well as the request. Without it a script-overlap
        // run kept firing wave 64, 65, ... for the whole window (measured 606 volleys / 3030 bullets
        // against this 64-volley / 320-bullet plan) and could never satisfy its own drain condition.
        Check(overlap.RequestedVolleys == overlap.waves && overlap.RequestedVolleys == 64,
            "overlap-publishes-its-planned-volleys");
        Check(overlap.WaveDue(63, overlap.FinalLifecycleTick) && !overlap.WaveDue(64, overlap.FinalLifecycleTick)
            && !overlap.WaveDue(64, int.MaxValue) && !overlap.WaveDue(-1, int.MaxValue),
            "overlap-schedule-stops-at-the-plan");
        Console.WriteLine("SCHEDULE-CONTRACT checks=" + checks + " failures=" + failures);
        return failures == 0 ? 0 : 1;
    }
}
'@
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../build')) + '\'
if (-not $Out.StartsWith($buildRoot,[StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh build child.'
}
$runRoot = $Out
$null = New-Item -ItemType Directory -Path $runRoot
try {
    $scheduleFile = Join-Path $runRoot 'RedShotgunWavePlan.cs'
    $harnessFile = Join-Path $runRoot 'RedShotgunScheduleProbe.cs'
    $exe = Join-Path $runRoot 'RedShotgunScheduleProbe.exe'
    # Only the two plain classes plus System: no Unity, no game assembly, no product.
    # The volley record is only data; the schedule class never references it, so it is not needed here.
    [IO.File]::WriteAllText($scheduleFile, "using System;`nusing System.Globalization;`n" + $scheduleText)
    [IO.File]::WriteAllText($harnessFile, $scheduleChecks)
    $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
    Assert-True (Test-Path -LiteralPath $csc -PathType Leaf) 'the verified .NET Framework compiler is available'
    $compile = & $csc '-nologo' '-codepage:65001' '-langversion:5' '-target:exe' "-out:$exe" `
        '-r:System.dll' $scheduleFile $harnessFile 2>&1 | Out-String
    Assert-True ($LASTEXITCODE -eq 0) ("the schedule class compiles as real code: " + ($compile -replace '\s+', ' '))
    if ($LASTEXITCODE -eq 0) {
        $output = & $exe 2>&1 | Out-String
        Assert-True ($LASTEXITCODE -eq 0 -and $output -match 'SCHEDULE-CONTRACT checks=\d+ failures=0') `
            ("the schedule contract runs green: " + ($output -replace '\s+', ' '))
    }
}
finally {
    $generated = @($scheduleFile,$harnessFile,$exe) | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) }
    $bytes = [long](($generated | Get-Item | Measure-Object Length -Sum).Sum)
    foreach ($path in $generated) {
        if ((Get-Item -LiteralPath $path).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Generated output is a reparse point.' }
        Remove-Item -LiteralPath $path -Force
    }
    Write-Output "CLEANUP generatedBytes=$bytes -> 0; evidence root=$runRoot"
}

# --- 5. The entry source is bound to the instance and its volley geometry in the real source.
Assert-True ($fixtureText -match 'if \(RedShotgunMode\)' -and $fixtureText -match 'RedShotgunInstanceChecks\(\)') `
    'the fixture dispatches the red shotgun entry by instance id'
Assert-True ($entryText -match 'RedShotgunInstanceId = "red-shotgun-spread"') 'the entry binds its own instance id'
Assert-True ($entryText -match 'RedShotgunScriptType = "BulletShotgunManRedBasicAttack1"') `
    'the entry binds the original script class'
Assert-True ($entryText -match 'FindRedShotgunSource' -and $entryText -match 'EnemyDatabase') `
    'the entry discovers the real prefab from EnemyDatabase rather than a hardcoded GUID'
Assert-True ($entryText -match 'new Speed\(5' -or $entryText -match 'RedShotgunSpeed = 5f') `
    'the entry carries the original speed 5'
Assert-True ($entryText -match 'DirectionType' -or $entryText -match 'DryRunRedShotgun') `
    'the entry re-runs the original class to measure the aimed geometry'

# --- 6. The runner binding this entry depends on, asserted as real wiring (g169). The three
#        facts below must all be true in the actual runner: the new source is frozen and compiled,
#        the fixture arena admits this instance, and script-overlap is admitted for the instance
#        with the mode forwarded on the instance argv. A print-only report is no longer accepted.
$sourceListBound = $runnerText -match "'RealPlayRedShotgunInstance\.cs'"
$sourceCompileBound = $runnerText -match "\(Join-Path \`$inputs 'RealPlayRedShotgunInstance\.cs'\)"
$sourceBound = $sourceListBound -and $sourceCompileBound
Assert-True $sourceListBound 'runner freezes RealPlayRedShotgunInstance.cs in its source list'
Assert-True $sourceCompileBound 'runner compiles RealPlayRedShotgunInstance.cs into the fixture'

# The arena gate must admit both the accepted bashellisk instance and this entry, and still refuse
# every other instance. The gate is the one whose *condition* mentions $ProjectileInstanceArena and
# whose body throws (a receipt body elsewhere also contains the variable name, so the condition is
# matched, not the whole extent).
$arenaGate = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match [regex]::Escape('$ProjectileInstanceArena') -and
        $node.Extent.Text -match '\bthrow\b'
}, $true))
Assert-True ($arenaGate.Count -eq 1) 'the fixture-arena admission gate is a single real throw'
$arenaCondition = $arenaGate[0].Clauses[0].Item1.Extent.Text
$arenaAdmitted = $arenaCondition -match [regex]::Escape("'bashellisk-side-wave'") -and
    $arenaCondition -match [regex]::Escape("'red-shotgun-spread'")
Assert-True $arenaAdmitted 'the fixture-arena gate admits both bashellisk-side-wave and red-shotgun-spread'
Assert-True ($arenaCondition -match '\$ProjectileInstance -cne') 'the arena gate still compares the instance id (not a blanket admit)'

# script-overlap must be admitted for this instance only, and the mode must be forwarded on the
# instance argv. The gate is the one whose condition mentions $ProjectileWaveMode and throws.
$waveGate = @($runnerAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match [regex]::Escape('$ProjectileWaveMode') -and
        $node.Extent.Text -match '\bthrow\b'
}, $true))
Assert-True ($waveGate.Count -ge 1) 'the wave-mode admission gate is a real throw'
$waveCondition = ($waveGate | ForEach-Object { $_.Clauses[0].Item1.Extent.Text }) -join ' || '
$waveAdmitted = $waveCondition -match [regex]::Escape("'red-shotgun-spread'")
Assert-True $waveAdmitted 'the wave-mode gate admits script-overlap for the red-shotgun-spread instance'
Assert-True ($waveCondition -match '\$ProjectileCase') 'the wave-mode gate keeps the accepted ProjectileCase admission'
$argvBound = $runnerText -match [regex]::Escape("'-etgm-projectile-instance',`$ProjectileInstance") -and
    $runnerText -match [regex]::Escape("'-etgm-projectile-wave-mode',`$ProjectileWaveMode")
Assert-True $argvBound 'the instance argv forwards -etgm-projectile-wave-mode to the probe'

Write-Output ("RUNNER-BINDING sourceFrozen=$sourceBound arenaAdmitted=$arenaAdmitted waveAdmittedForInstance=$waveAdmitted")

Write-Output ("RED-SHOTGUN-OPTIONS checks=$script:checks failures=0")
