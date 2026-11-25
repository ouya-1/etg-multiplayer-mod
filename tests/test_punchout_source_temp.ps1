#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [ValidateSet('Current', 'Baseline', 'ResetBaseline', 'ReviewBaseline')][string]$Control = 'Current',
    [switch]$CompileOnly,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core',
    [string]$ParserDirectory = $PSHOME
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = Split-Path -Parent $PSScriptRoot
$resetBaseline = '94188764b72726a9d4df7cff355286a4b2a16c35'
$reviewBaseline = 'b245760cb5c4e2a48d1832547f32e4a3a26c0283'
$baseline = if ($Control -eq 'Baseline') { '1096cf83793d6df10c166e3690106857c580abe6' }
    elseif ($Control -eq 'ReviewBaseline') { $reviewBaseline }
    else { $resetBaseline }
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Out must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) {
    throw 'Out must be a fresh direct TEMP child.'
}
function PlainAncestors([string]$Path) {
    $ancestor = [IO.DirectoryInfo]::new($Path)
    while ($null -ne $ancestor) {
        if ($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw "Reparse ancestor: $($ancestor.FullName)" }
        $ancestor = $ancestor.Parent
    }
}
PlainAncestors $Out
$null = New-Item -ItemType Directory -Path $Out
$owner = (Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value
$generated = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[object]]::new()
$result = [ordered]@{
    issue = $(if ($Control -eq 'Baseline') { 1327 } else { 1331 }); status = 'INCOMPLETE'; control = $Control; baseline = $baseline
    compileOnly = [bool]$CompileOnly; compileSuccess = $false; testExit = $null
    nativeUnity = $false; window = 'NOT_USED'; outputDirectory = $Out
    boundary = 'Verbatim product PunchoutStars, Combat damage prefix/classification/pending/ACK, native PunchoutGunController and Projectile.HandleDamage. CLR Unity objects, health, HUD, physical collision driver, Gun.Emit and envelope/transport sinks. Host ACK outcome is scenario input, not host damage validation. No Unity/game execution or full plugin build.'
    failures = @(); errors = @()
}
function Product([string]$File) {
    if ($Control -eq 'Current') { return [IO.File]::ReadAllText((Join-Path $project $File)) }
    $lines = & git -C $project show ($baseline + ':' + $File)
    if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline $File" }
    return $lines -join "`n"
}
function Extract([string]$Text, [string]$File, [string]$Class, [string]$Name) {
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($Text).GetRoot()
    $found = @($root.DescendantNodes() | Where-Object {
        $parentName = if ($_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
            $_.Parent.Name.ToString()
        } else { $_.Parent.Identifier.ValueText }
        if ($parentName -cne $Class) { return $false }
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            return $_.Declaration.Variables.Identifier.ValueText -ccontains $Name
        }
        return $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MemberDeclarationSyntax] -and $_.Identifier.ValueText -ceq $Name
    })
    if ($found.Count -ne 1) { throw "Expected one $Class.$Name in $File" }
    $node = $found[0]
    $spans.Add([ordered]@{ file = $File; member = $Name; line = $node.GetLocation().GetLineSpan().StartLinePosition.Line + 1 })
    return $Text.Substring($node.Span.Start, $node.Span.Length)
}
function Generated([string]$Name, [string]$Text) {
    $path = Join-Path $Out $Name
    [IO.File]::WriteAllText($path, $Text, [Text.UTF8Encoding]::new($false))
    $generated.Add($path)
    return $path
}
$failed = $false
try {
    $result.sourceHead = & git -C $project rev-parse HEAD
    foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
        Add-Type -Path (Join-Path $ParserDirectory $name)
    }
    $sources = [Collections.Generic.List[string]]::new()
    if ($Control -eq 'Current' -or $Control -eq 'ReviewBaseline') {
        $sources.Add((Join-Path $PSScriptRoot 'NonDevolverCombatStubs.cs'))
        $sources.Add((Join-Path $PSScriptRoot 'NonFreezeHitStubs.cs'))
        $sources.Add((Join-Path $PSScriptRoot 'NonExplosionFreezeStubs.cs'))
        $result.boundary += ' Devolver and freeze hit dependencies are non-applicable stubs; no Devolver or freeze authority coverage.'
    }
    $sources.Add((Generated 'PunchoutProduct.cs' (Product 'src/EtgMultiplayerPunchoutStars.cs')))
    $combat = Product 'src/EtgMultiplayerCombat.cs'
    $members = foreach ($name in @('PendingEnemyHit', 'DamageObservation', 'NetworkDamagePrefix',
        'BeforeEnemyDamage', 'TryFindEnemy', 'QueueEnemyHit', 'HandleEnemyHitAck')) {
        Extract $combat 'src/EtgMultiplayerCombat.cs' 'EtgMultiplayerPlugin' $name
    }
    if ($combat.Contains('EnemyHitNativePlayerExplosion')) {
        $members += Extract (Product 'src/EtgMultiplayerPlayerExplosionDamage.cs') 'src/EtgMultiplayerPlayerExplosionDamage.cs' 'EtgMultiplayerPlugin' 'EnemyHitNativePlayerExplosion'
    }
    if ($combat.Contains('EnemyHitNativeBlueGuon')) {
        $members += Extract (Product 'src/EtgMultiplayerPlayerOrbitalDamage.cs') 'src/EtgMultiplayerPlayerOrbitalDamage.cs' 'EtgMultiplayerPlugin' 'EnemyHitNativeBlueGuon'
    }
    if ($combat.Contains('EnemyHitNativePlayerSword')) {
        $members += Extract (Product 'src/EtgMultiplayerSwordDamage.cs') 'src/EtgMultiplayerSwordDamage.cs' 'EtgMultiplayerPlugin' 'EnemyHitNativePlayerSword'
    }
    if (($Control -eq 'Current' -or $Control -eq 'ReviewBaseline') -and $combat.Contains('EnemyHitNativePlayerRoll')) {
        $roll = Product 'src/EtgMultiplayerRollDamage.cs'
        $members += Extract $roll 'src/EtgMultiplayerRollDamage.cs' 'EtgMultiplayerPlugin' 'EnemyHitNativePlayerRoll'
        $members += Extract $roll 'src/EtgMultiplayerRollDamage.cs' 'EtgMultiplayerPlugin' 'EnemyHitNativePlayerFrozenRoll'
    }
    $sources.Add((Generated 'CombatMembers.cs' ('using System; using System.Collections.Generic; using UnityEngine;' +
        'namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '}}')))
    $sources.Add((Generated 'NativePunchout.cs' ([IO.File]::ReadAllText((Join-Path $NativeRoot 'PunchoutGunController.cs')))))
    $projectile = [IO.File]::ReadAllText((Join-Path $NativeRoot 'Projectile.cs'))
    $members = foreach ($name in @('HandleDamageResult', 'HandleDamage', 'HandleDelayedDamage')) {
        Extract $projectile 'decompiled/Projectile.cs' 'Projectile' $name
    }
    $sources.Add((Generated 'NativeProjectile.cs' ('using System; using System.Collections; using UnityEngine;' +
        'public partial class Projectile {' + ($members -join "`n") + '}')))
    $shared = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PlayerExplosionDamageStubs.cs'))
    $unity = foreach ($name in @('Object', 'Component', 'MonoBehaviour', 'Coroutine', 'GameObject', 'Transform',
        'Vector2', 'Vector3', 'Quaternion', 'Mathf', 'Time', 'WaitForSeconds')) {
        Extract $shared 'tests/PlayerExplosionDamageStubs.cs' 'UnityEngine' $name
    }
    $schedulerRoot = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($shared).GetRoot()
    $scheduler = @($schedulerRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'FixtureScheduler'
    })[0]
    $sources.Add((Generated 'UnityModel.cs' ('using System; using System.Collections; using System.Collections.Generic;' +
        'using System.Runtime.CompilerServices; using UnityEngine; namespace UnityEngine {' + ($unity -join "`n") + '}' + $scheduler.ToString())))
    foreach ($name in @('PunchoutSourceStubs.cs', 'PunchoutSourceTests.cs')) {
        if ($Control -eq 'Baseline') {
            $lines = & git -C $project show ($resetBaseline + ':tests/' + $name)
            if ($LASTEXITCODE -ne 0) { throw "Cannot read legacy fixture $name" }
            $sources.Add((Generated $name ($lines -join "`n")))
        } else {
            $sources.Add((Join-Path $PSScriptRoot $name))
        }
    }
    $libraries = foreach ($name in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll')) {
        $target = Join-Path $Out $name
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $target
        $generated.Add($target)
        $target
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in (@('mscorlib.dll', 'System.dll', 'System.Core.dll') | ForEach-Object { Join-Path $framework $_ }) + $libraries) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) {
        $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path), $null, $path, [Text.Encoding]::UTF8))
    }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication)
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('PunchoutSourceFixture', $trees.ToArray(), $references.ToArray(), $options)
    $exe = Join-Path $Out 'PunchoutSourceFixture.exe'
    $generated.Add($exe)
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'), [string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavior negative control.' }
    if ($CompileOnly) {
        $result.status = 'COMPILED_NOT_RUN'
    } else {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName = $exe; $start.WorkingDirectory = $Out; $start.UseShellExecute = $false; $start.CreateNoWindow = $true
        $start.RedirectStandardOutput = $true; $start.RedirectStandardError = $true
        $process = [Diagnostics.Process]::new(); $process.StartInfo = $start
        try {
            if (-not $process.Start()) { throw 'Fixture did not start.' }
            $stdout = $process.StandardOutput.ReadToEndAsync(); $stderr = $process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit = $process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'), $stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'), $stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines = [IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $summary = @($lines | Where-Object { $_ -match '^PUNCHOUT_SOURCE ' })
        if ($summary.Count -ne 1 -or $summary[0] -notmatch '^PUNCHOUT_SOURCE cases=(\d+) failures=(\d+) errors=(\d+)$') { throw 'Incomplete test summary.' }
        $caseCount = [int]$Matches[1]; $failureCount = [int]$Matches[2]; $errorCount = [int]$Matches[3]
        $cases = @('installer', 'glove-fatal', 'roll', 'other-inflight', 'unsubscribed-539', 'nonfatal',
            'zero-damage', 'duplicate-ack', 'switch-before-hit', 'switch-before-ack', 'same-id-before-hit',
            'same-id-before-ack', 'projectile-gone-before-ack', 'dropped-before-ack', 'roll-after-glove', 'star-cap')
        if ($Control -eq 'Current' -or $Control -eq 'ReviewBaseline') {
            $cases += @('switch-before-hit-multicast', 'damage-before-ack', 'ack-before-damage', 'damage-before-hit', 'disabled-damage-before-ack',
                'reset-one-controller', 'damage-new-hit-before-old-ack', 'drop-repickup-before-ack',
                'consume-before-ack', 'prefire-without-stars')
        }
        elseif ($Control -eq 'ResetBaseline') {
            $cases += @('switch-before-hit-multicast', 'damage-before-ack', 'ack-before-damage', 'damage-before-hit', 'disabled-damage-before-ack',
                'reset-one-controller', 'damage-new-hit-before-old-ack', 'drop-repickup-before-ack',
                'consume-before-ack', 'prefire-without-stars')
        }
        $actual = @($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' } | ForEach-Object { ($_ -split ' ', 3)[1] })
        if ($caseCount -ne $cases.Count -or $actual.Count -ne $cases.Count -or @(Compare-Object ($actual | Sort-Object) ($cases | Sort-Object)).Count) {
            throw 'Missing or duplicated named cases.'
        }
        $result.failures = @($lines | Where-Object { $_ -match '^FAIL ' })
        $result.errors = @($lines | Where-Object { $_ -match '^ERROR ' })
        if ($errorCount -ne 0 -or $failureCount -ne $result.failures.Count) { throw 'Unexpected runtime error or count.' }
        if ($Control -ne 'Current') {
            $expected = if ($Control -eq 'Baseline') { @('FAIL roll | roll added star', 'FAIL other-inflight | other projectile added star',
                'FAIL unsubscribed-539 | gun id replaced subscription',
                'FAIL switch-before-hit | switch before hit lost original controller',
                'FAIL switch-before-ack | switch before ack lost original controller',
                'FAIL same-id-before-hit | same id hit reassigned controller',
                'FAIL same-id-before-ack | same id ack reassigned controller',
                'FAIL roll-after-glove | projectile context leaked to roll')
            } elseif ($Control -eq 'ResetBaseline') { @('FAIL switch-before-ack | switch reset restored old star',
                'FAIL damage-before-ack | damage reset restored old stars',
                'FAIL reset-one-controller | controller reset retained own pending star',
                'FAIL damage-new-hit-before-old-ack | old ACK contaminated new stars',
                'FAIL drop-repickup-before-ack | repickup restored pre-drop star',
                'FAIL consume-before-ack | consumption restored pre-consume star')
            } else { @('FAIL switch-before-hit-multicast | multicast hit after gun switch lost subscribed controller or additional callback') }
            if ($result.testExit -ne 1 -or @(Compare-Object ($expected | Sort-Object) ($result.failures | Sort-Object)).Count) {
                throw 'True baseline did not produce exact expected failures.'
            }
            $result.status = 'EXPECTED_BASELINE_REGRESSION'
        } else {
            if ($result.testExit -ne 0 -or $failureCount -ne 0) { throw 'Current behavior failed.' }
            $result.status = 'PASS_OFFLINE'
        }
    }
} catch {
    $failed = $true; $result.status = 'FAIL_EXECUTION_OR_VALIDATION'; $result.error = $_.Exception.Message
} finally {
    try {
        PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $live = @(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out + '\', [StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($Out + '\', [StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'Output still has a running consumer.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Generated path escaped output.' }
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item = Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated file changed kind.' }
            if ((Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Generated file owner changed.' }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup = 'Removed generated source, executable and DLL copies; retained compile/test logs, spans and result.'
    } catch { $failed = $true; $result.cleanup = 'BLOCKED: ' + $_.Exception.Message }
    $spans | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Punchout source fixture failed; inspect retained logs.' }
