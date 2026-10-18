#requires -Version 7.0
# Pure option and admission test for the dedicated blue shotgun native entry
# (tests/test_blue_shotgun_staggered_waves_native.ps1 plus its runner gate in run_real_play_probe.ps1).
#
# #52. This file checks the launch surface and the admission contract without launching a game,
# starting a child process, creating a backup or writing a temp file:
#   * the wrapper admits only blue-shotgun-staggered-waves;
#   * Performance requires repeated real sample sets, so a single-group Performance is refused
#     before any output directory or product access;
#   * the wrapper passes the runner argument list the instance needs and never passes the
#     driver-private sample selector (the driver defaults to all three samples);
#   * the instance record admits a native entry bound to issue #52 with the original's own geometry;
#   * the driver carries the original's constants and the three independently judged samples;
#   * the entry source is frozen and compiled in the runner's real source list.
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
$project = Split-Path $PSScriptRoot -Parent
$Out = [IO.Path]::GetFullPath($Out)
$buildRoot = [IO.Path]::GetFullPath((Join-Path $project 'build')) + '\'
if (-not $Out.StartsWith($buildRoot, [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Options output must be a fresh build child.'
}
$ancestor = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($Out))
while ($null -ne $ancestor) {
    if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Options output has a reparse ancestor.'
    }
    $ancestor = $ancestor.Parent
}
$null = New-Item -ItemType Directory -Path $Out
$instance = 'blue-shotgun-staggered-waves'
# The file name token is a different thing from the launch identity; both are derived from the one
# instance id so a rename cannot silently bind another entry's script.
$fileToken = $instance.Replace('-', '_')
$issue = 52
$projectileId = 'PATTERN-ENEMY-BLUE-SHOTGUN'
$samples = @('small', 'large', 'stunned')
$wrapperPath = Join-Path $PSScriptRoot "test_${fileToken}_native.ps1"
$optionsPath = Join-Path $PSScriptRoot "test_${fileToken}_options.ps1"
$runnerPath = Join-Path $PSScriptRoot 'run_real_play_probe.ps1'
$probePath = Join-Path $PSScriptRoot 'RealPlayProbe.cs'
$fixturePath = Join-Path $PSScriptRoot 'RealPlayProjectileInstance.cs'
$arenaPath = Join-Path $PSScriptRoot 'RealPlayProjectileInstanceArena.cs'
$sourcePath = Join-Path $PSScriptRoot 'RealPlayBlueShotgunInstance.cs'
$recordPath = Join-Path $PSScriptRoot "projectile-instances\$instance.json"
foreach ($required in @($wrapperPath, $optionsPath, $runnerPath, $probePath, $fixturePath, $arenaPath, $sourcePath, $recordPath)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Missing entry file: $required" }
}
$wrapperAst = Get-Parsed $wrapperPath
$runnerAst = Get-Parsed $runnerPath
$optionsAst = Get-Parsed $optionsPath
Assert-True ($null -ne $wrapperAst -and $null -ne $runnerAst -and $null -ne $optionsAst) 'the three real PowerShell scripts parse'
# .cs files are C#, not PowerShell scripts: the PowerShell AST reports their `using` directives as
# script parse errors, so they are read as text and checked as facts here.
$entryText = [string](Get-Content -LiteralPath $sourcePath -Raw)
$runnerText = [string](Get-Content -LiteralPath $runnerPath -Raw)
$wrapperText = [string](Get-Content -LiteralPath $wrapperPath -Raw)
$fixtureText = [string](Get-Content -LiteralPath $fixturePath -Raw)
$arenaText = [string](Get-Content -LiteralPath $arenaPath -Raw)
$probeText = [string](Get-Content -LiteralPath $probePath -Raw)
$record = Get-Content -LiteralPath $recordPath -Raw | ConvertFrom-Json

# --- 1. Wrapper parameter surface: one admitted instance and a split measurement.
$parameters = $wrapperAst.ParamBlock.Parameters
foreach ($name in @('ProductPath', 'Out', 'Measurement', 'Groups', 'Seconds')) {
    Assert-True (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq $name }).Count -eq 1) "wrapper declares exactly one $name parameter"
}
Assert-True (@($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Instance' }).Count -eq 0) 'the wrapper binds a single admitted instance, so it takes no instance parameter'
$measurementParam = @($parameters | Where-Object { $_.Name.VariablePath.UserPath -ceq 'Measurement' })[0]
$measurementSet = @($measurementParam.Attributes | Where-Object { $_.TypeName.Name -ceq 'ValidateSet' } |
    ForEach-Object { $_.PositionalArguments | ForEach-Object { $_.Value } })
Assert-True (($measurementSet -join ',') -ceq 'Motion,Performance') 'Measurement admits distinct Motion and Performance runs'
Assert-True ($measurementParam.DefaultValue.SafeGetValue() -ceq 'Motion') 'Measurement defaults to Motion'
Assert-True ($wrapperText -match [regex]::Escape("`$instance='$instance'")) 'the wrapper binds this instance id'
Assert-True ($wrapperText -match '\$issue\s*=\s*52') 'the wrapper binds issue 52'
Assert-True ($wrapperText -match [regex]::Escape("`$projectileId='$projectileId'")) 'the wrapper binds the pattern projectile id'
# A single-group Performance would measure one sample set and call it pressure, so it is refused by
# binding-time logic rather than by a comment: the guard is a real throw before any output is made.
$singleGroupGate = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.IfStatementAst] -and
        $node.Clauses[0].Item1.Extent.Text -match [regex]::Escape("`$Measurement -eq 'Performance'") -and
        $node.Clauses[0].Item1.Extent.Text -match [regex]::Escape('$Groups -lt 2') -and
        $node.Extent.Text -match '\bthrow\b'
}, $true))
Assert-True ($singleGroupGate.Count -ge 1) 'the repeated-set admission gate is a real throw'
$runsOnce = $false
try {
    & $wrapperPath -ProductPath 'not-read.dll' -Out (Join-Path $Out 'must-not-exist') -Measurement Performance -Groups 1
} catch { $runsOnce = $_.Exception.Message -ceq 'Performance requires repeated original sample sets.' }
Assert-True ($runsOnce -and -not (Test-Path -LiteralPath (Join-Path $Out 'must-not-exist'))) `
    'single-group Performance is refused before output or product access'

# --- 2. The runner argv the wrapper builds for this instance.
$argvAssignment = @($wrapperAst.FindAll({
    param($node)
    $node -is [Management.Automation.Language.AssignmentStatementAst] -and
        $node.Left.Extent.Text -ceq '$arguments'
}, $true))
Assert-True ($argvAssignment.Count -eq 1) 'the wrapper builds the runner argv exactly once'
$argvText = $argvAssignment[0].Right.Extent.Text
Assert-True ($argvText -match '^\s*@\(') 'the runner argv is a real argument array literal'
$argvNames = @([Management.Automation.Language.Parser]::ParseInput(
    '$arguments = ' + ($argvText -replace '(?m)^\s*#.*$', ''), [ref]$null, [ref]$null).FindAll({
        param($node)
        $node -is [Management.Automation.Language.VariableExpressionAst]
    }, $true) | ForEach-Object { $_.VariablePath.UserPath } | Sort-Object -Unique)
foreach ($needed in @('ProductPath', 'instance', 'Seconds', 'Groups', 'Measurement')) {
    Assert-True (@($argvNames) -ccontains $needed) "the real argv reads `$$needed"
}
# The driver-private sample selector must NOT be passed by the wrapper: the default run is all three
# samples, and a wrapper that forced one would silently drop the other two from every launch.
Assert-True ($wrapperText -notmatch 'etgm-blue-shotgun-aim') 'the wrapper does not pass the driver-private sample selector'
$argvRunner = [scriptblock]::Create(@"
param(`$ProductPath, `$instance, `$Seconds, `$Groups, `$Measurement, `$native, `$PSScriptRoot)
$argvText
`$arguments
"@)
$realArgv = @(& $argvRunner -ProductPath 'C:\product\EtgMultiplayerMod.dll' -instance $instance `
    -Seconds 15 -Groups 4 -Measurement 'Motion' -native 'C:\out\native' -PSScriptRoot $PSScriptRoot)
Assert-True ($realArgv.Count -gt 0 -and $realArgv[0] -ceq '-NoProfile') 'the real argv starts a child PowerShell 7 with -NoProfile'
foreach ($pair in @(@('-ProjectileInstance', $instance), @('-ProjectileObservation', 'Motion'),
        @('-ProjectileCount', '4'), @('-ProjectileSeconds', '15'))) {
    $indexes = @(0..($realArgv.Count - 1) | Where-Object { $realArgv[$_] -ceq $pair[0] })
    Assert-True ($indexes.Count -eq 1) "the real argv passes $($pair[0]) exactly once"
    Assert-True ([string]$realArgv[$indexes[0] + 1] -ceq [string]$pair[1]) "the real argv passes $($pair[0]) $($pair[1])"
}
Assert-True (@($realArgv | Where-Object { $_ -ceq '-etgm-blue-shotgun-aim' }).Count -eq 0) 'the real argv carries no sample selector'
Assert-True (@($realArgv | Where-Object { $_ -ceq '-LaunchGame' }).Count -eq 1 -and
    @($realArgv | Where-Object { $_ -ceq '-UserAuthorizedLive' }).Count -eq 1) 'the real argv is an authorized live launch'

# --- 3. Instance record: admits a native entry bound to #52 with the original's own geometry.
Assert-True ($record.schema -eq 1 -and $record.issue_id -eq $issue -and $record.native_entry.issue_id -eq $issue) 'instance record is schema 1 for issue 52'
Assert-True ($record.test_id -ceq $instance -and $record.projectile_id -ceq $projectileId) 'instance record carries this ticket id and pattern id'
Assert-True ($record.native_entry -and $record.native_entry.admitted -eq $true) 'instance record admits a native entry'
Assert-True ($record.native_entry.instance -ceq $instance) 'record names this instance'
Assert-True ($record.native_entry.wrapper -ceq "tests/test_${fileToken}_native.ps1") 'native entry names this wrapper'
Assert-True ($record.native_entry.options_test -ceq "tests/test_${fileToken}_options.ps1") 'native entry names these options'
Assert-True ($record.native_entry.script -ceq 'tests/RealPlayBlueShotgunInstance.cs') 'native entry names this driver'
Assert-True ($record.native_entry.source -ceq 'decompiled/BulletShotgunManBlueBasicAttack1.cs:8') 'native entry names the original source line'
Assert-True ($record.native_entry.source_sha256 -ceq '72614C106606FCF8528B3112DED54E641774E0E17C3C8AFA2C66B368DD23B005') 'native entry carries the verified source hash'
Assert-True ($record.native_entry.runtime_type -ccontains 'BulletShotgunManBlueBasicAttack1') 'native entry declares the original script class'
Assert-True ((@($record.native_entry.measurements) -join ',') -ceq 'Motion,Performance') 'native entry declares the two separate measurements'
$declared = @($record.native_entry.samples | ForEach-Object { $_.name }) | Sort-Object
Assert-True (($declared -join ',') -ceq 'large,small,stunned') 'native entry declares the three independently judged samples'
$reasons = ($record.native_entry.samples | ForEach-Object { $_.requires }) -join ' | '
Assert-True ($reasons -match '30' -and $reasons -match 'IsStunned' -and $reasons -match 'ORIGINAL') 'the three samples state the original branch each one exercises'
Assert-True ($record.native_status -ceq 'wired_not_run' -and $record.performance_status -ceq 'not_run' -and -not $record.close_eligible) 'the record claims no native or performance pass'
Assert-True ($record.native_status_detail -match 'wired_not_run') 'native_status_detail is honest about being wired but not run'

# --- 4. The driver carries the original's own constants and the three samples as real code.
Assert-True ($entryText -match 'BlueShotgunInstanceId = "blue-shotgun-staggered-waves"') 'the driver binds this instance id'
Assert-True ($entryText -match 'BulletShotgunManBlueBasicAttack1') 'the driver binds the original script class'
Assert-True ($entryText -match 'BlueShotgunFirstWaveLength = 5' -and $entryText -match 'BlueShotgunSecondWaveLength = 4') 'the driver carries the original five and four'
Assert-True ($entryText -match 'BlueShotgunSpeed = 5f' -and $entryText -match 'BlueShotgunWaitTicks = 40') 'the driver carries the original speed 5 and the 40-tick wait'
Assert-True ($entryText -match 'BlueShotgunReaimDegrees = 30f') 'the driver carries the original 30-degree re-aim threshold'
Assert-True ($entryText -match 'BlueShotgunAimArgument = "-etgm-blue-shotgun-aim"') 'the driver declares its own private sample selector'
foreach ($name in $samples) {
    Assert-True ($entryText -match ("BlueShotgun" + $name.Substring(0, 1).ToUpper() + $name.Substring(1) + ' = "' + $name + '"')) "the driver names the '$name' sample"
}
Assert-True ($entryText -match 'new float\[\] \{ -40f, -20f, 0f, 20f, 40f \}') 'the driver asserts the original first-wave offsets'
Assert-True ($entryText -match 'new float\[\] \{ -30f, -10f, 10f, 30f \}') 'the driver asserts the original second-wave offsets'
Assert-True ($entryText -match 'EnemyDatabase') 'the driver discovers the actor from the live database'
Assert-True ($entryText -match 'BlueShotgunHasSelector' -and $entryText -notmatch 'ShotgrubGrossBranch') 'discovery is by the original script class, not the bank fallback key'
Assert-True ($entryText -match 'behaviorSpeculator\.Stun\(') 'the stunned sample drives the game own Stun API'
Assert-True ($entryText -match 'IsStunned') 'the driver reads the live IsStunned the original reads'
Assert-True ($entryText -match 'motionRowsOmittedByAxis') 'the driver publishes whether per-tick rows were omitted by axis'
Assert-True ($entryText -notmatch 'new Bullet\(') 'the driver never constructs a bullet itself'
Assert-True ($entryText -notmatch '\.Fire\(') 'the driver never calls Fire itself'

# --- 5. The runner and probe wiring this entry depends on, asserted as real facts.
Assert-True ($runnerText -match "'RealPlayBlueShotgunInstance\.cs'") 'runner freezes RealPlayBlueShotgunInstance.cs in its source list'
Assert-True ($runnerText -match "\(Join-Path \`$inputs 'RealPlayBlueShotgunInstance\.cs'\)") 'runner compiles RealPlayBlueShotgunInstance.cs into the fixture'
# Every whitelist that already admits the sibling instance must admit this one too: the count is
# taken from the sibling in the same file, so a list that was missed shows up as a difference
# instead of being papered over by a fixed number.
$siblingOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'shotgrub-grub-wiggle'"))).Count
$whitelistOccurrences = ([regex]::Matches($runnerText, [regex]::Escape("'" + $instance + "'"))).Count
Assert-True ($siblingOccurrences -ge 3) "the sibling instance appears in more than one runner admission list (found $siblingOccurrences)"
Assert-True ($whitelistOccurrences -eq $siblingOccurrences) "the instance id is admitted by every list that admits its sibling (found $whitelistOccurrences of $siblingOccurrences)"
Assert-True ($arenaText -match "blue-shotgun-staggered-waves") 'the arena plan admits this instance id'
Assert-True ($arenaText -match 'new Admission\(BlueShotgunInstanceId, Default\)') 'the arena admits the instance in the DEFAULT layout'
Assert-True ($probeText -match 'InstallBlueShotgunDiagnostics\(observation\)') 'the probe installs the driver diagnostics'
Assert-True ($probeText -match 'if \(BlueShotgunMode\) ObserveBlueShotgunFrame\(\)') 'the probe calls the driver per-frame sampler'
Assert-True ($probeText -match 'else if \(BlueShotgunMode\) yield return BlueShotgunChecks\(\)') 'the probe dispatches the driver checks'

$result = [ordered]@{
    kind = 'offline-options-only'; checks = $script:checks; failures = 0; gameLaunched = $false
    nativeAcceptance = $false; instance = $instance; issue = $issue
    whitelistOccurrences = $whitelistOccurrences
}
$result | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
Write-Output ("BLUE-SHOTGUN-OPTIONS checks=$script:checks failures=0")
