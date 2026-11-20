#requires -Version 7.0
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Out,
    [switch]$Baseline,
    [switch]$CompileOnly,
    [string]$NativeRoot = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/multiplayer_mod/decompiled',
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$project = Split-Path -Parent $PSScriptRoot
$tempRoot = [IO.Path]::GetFullPath($env:TEMP).TrimEnd('\')
if (-not [IO.Path]::IsPathFullyQualified($Out)) { throw 'Output must be absolute.' }
$Out = [IO.Path]::GetFullPath($Out).TrimEnd('\')
if ([IO.Path]::GetDirectoryName($Out) -ine $tempRoot -or (Test-Path -LiteralPath $Out)) { throw 'Output must be a fresh direct TEMP child.' }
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
$result = [ordered]@{ issue=1334; status='INCOMPLETE'; sourceHead=(& git -C $project rev-parse HEAD)
    baseline='94188764b72726a9d4df7cff355286a4b2a16c35'; baselineControl=[bool]$Baseline
    output=$Out; compileOnly=[bool]$CompileOnly; compileSuccess=$false; testExit=$null
    nativeUnity=$false; window='NOT_USED'; failures=@(); errors=@(); cleanup='NOT_ATTEMPTED'
    boundary='Verbatim native Knife OnPreCollision/DestroyKnife with actual caller hooks, Before/Forward/Grant/Execute/Apply, codecs, handoff and queue. Existing CLR reflection body and Unity/connection/lease setup models; no full plugin/game/physical transport claim.' }
$revision = if ($Baseline) { $result.baseline } else { '' }
$control = if ($Baseline) { 'baseline' } else { 'current' }
$cases = @('grant-consumes-original','recorded-effect-not-new-contact','duplicate-grant-no-extra-consumption',
    'invalid-grant-no-consumption','recorded-second-blade','throwing-reflection-no-consumption','missing-lease-no-consumption',
    'non-light-control','player-projectile-control','local-projectile-native-control')
$expectedFailures = @($cases[0..2] | ForEach-Object { "FAIL $_ | granted light knife did not consume original blade once" })
$expectedFailures += 'FAIL recorded-second-blade | grant did not consume recorded second blade'
function RecordSpan([string]$File, $Node) {
    $spans.Add([ordered]@{source=$File;member=$Node.Identifier.ValueText;line=$Node.GetLocation().GetLineSpan().StartLinePosition.Line+1})
    $Node.ToString()
}
$failed = $false
try {
    foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
    $helperPath = Join-Path $PSScriptRoot 'test_projectile_reflection_lifetime_temp.ps1'
    $tokens = $parseErrors = $null
    $helperAst = [Management.Automation.Language.Parser]::ParseFile($helperPath,[ref]$tokens,[ref]$parseErrors)
    if ($parseErrors.Count) { throw 'Shared extraction runner parse failed.' }
    foreach ($name in @('Read-Source','Write-Generated','Parse-Source','Write-ProductSlice')) {
        $function = @($helperAst.FindAll({param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst]},$false) | Where-Object Name -eq $name)
        if ($function.Count -ne 1) { throw "Missing shared extraction function: $name" }
        . ([scriptblock]::Create($function[0].Extent.Text))
    }
    foreach ($name in @('complete','nativeMethods')) {
        $assignment = @($helperAst.FindAll({param($node) $node -is [Management.Automation.Language.AssignmentStatementAst]},$false) |
            Where-Object { $_.Left.VariablePath.UserPath -ceq $name })
        if ($assignment.Count -ne 1) { throw "Missing shared extraction list: $name" }
        $values = @($assignment[0].Right.FindAll({param($node)
            $node -is [Management.Automation.Language.StringConstantExpressionAst]
        },$false) | ForEach-Object Value)
        Set-Variable -Name $name -Value $values
    }
    $null = & git -C $project cat-file -e "$($result.baseline)^{commit}"
    if ($LASTEXITCODE -ne 0) { throw 'Missing true baseline.' }
    $sources = [Collections.Generic.List[string]]::new()
    foreach ($name in $complete) { $sources.Add((Write-Generated $name (Read-Source "src/$name" $revision))) }
    $sources.Add((Write-ProductSlice $control $revision))
    $pieces = [Collections.Generic.List[string]]::new()
    $pieces.Add('using System; using System.Collections.Generic; using System.Linq; using System.Runtime.CompilerServices; using UnityEngine;')
    foreach ($name in @('ProjectileReflectionNativeTests.cs','ProjectileReflectionAgunimStateTests.cs')) {
        $root = Parse-Source (Read-Source "tests/$name" '')
        foreach ($node in $root.Members) {
            if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
                if ($node.Name.ToString() -ceq 'EtgMultiplayer') { continue }
                $members = @($node.Members | Where-Object { $_.Identifier.ValueText -cne 'Vector3' } | ForEach-Object { RecordSpan "tests/$name" $_ })
                $pieces.Add('namespace ' + $node.Name.ToString() + ' {' + ($members -join "`n") + '}')
            } elseif ($node.Identifier.ValueText -cnotin @('SpeculativeRigidbody','ReflectionNativeTestEntry')) {
                $pieces.Add((RecordSpan "tests/$name" $node))
            }
        }
    }
    $lifetime = Parse-Source (Read-Source 'tests/ProjectileReflectionLifetimeTests.cs' '')
    foreach ($node in $lifetime.Members) {
        if ($node -is [Microsoft.CodeAnalysis.CSharp.Syntax.NamespaceDeclarationSyntax]) {
            $plugin = $node.Members | Where-Object { $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' }
            $members = foreach ($member in $plugin.Members) {
                if ($member -isnot [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
                    $member.Identifier.ValueText -cin @('LocalOriginBinding','EnsureLocalIncarnation','CurrentBranchId',
                        'ReflectionTransportPeerCurrent','NativeReflectionQuarantined','LogBoth','TryFindEnemyActor',
                        'CaptureEnemyProjectile','EnsureHostProjectileReflection','HostReflectionCurrent','SuspendNativeReflection',
                        'ResumeNativeReflection','CaptureNativeReflection','QuarantineNativeReflection','ReadHostProjectile',
                        'Client','AddProjectile','Pending')) { RecordSpan 'tests/ProjectileReflectionLifetimeTests.cs' $member }
            }
            $pieces.Add('namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' + ($members -join "`n") + '} }')
        } elseif ($node.Identifier.ValueText -cnotin @('KnifeShieldEffect','ProjectileReflectionLifetimeTests')) {
            $pieces.Add((RecordSpan 'tests/ProjectileReflectionLifetimeTests.cs' $node))
        }
    }
    $sources.Add((Write-Generated 'SharedBoundary.cs' ($pieces -join "`n")))
    $nativePath = Join-Path $NativeRoot 'KnifeShieldEffect.cs'
    $nativeRootNode = Parse-Source ([IO.File]::ReadAllText($nativePath))
    $knife = $nativeRootNode.Members | Where-Object { $_.Identifier.ValueText -ceq 'KnifeShieldEffect' }
    $names = @('deathVFX','m_lightknife','m_player','m_knives','OnPreCollision','DestroyKnife')
    $nativeMembers = foreach ($member in $knife.Members) {
        $selected = if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            @($member.Declaration.Variables.Identifier.ValueText | Where-Object { $_ -cin $names }).Count -gt 0
        } else { $member.Identifier.ValueText -cin $names }
        if ($selected) { RecordSpan $nativePath $member }
    }
    if ($nativeMembers.Count -ne $names.Count) { throw 'Missing native knife members.' }
    $sources.Add((Write-Generated 'NativeKnife.cs' ('using System; using UnityEngine; public partial class KnifeShieldEffect : BraveBehaviour {' + ($nativeMembers -join "`n") + '}')))
    $sources.Add((Join-Path $PSScriptRoot 'KnifeReflectionTailModel.cs'))
    $sources.Add((Join-Path $PSScriptRoot 'KnifeReflectionTailTests.cs'))
    $libraries = foreach ($name in @('0Harmony.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll','Mono.Cecil.dll')) {
        $target = Join-Path $Out $name; $generated.Add($target)
        Copy-Item -LiteralPath (Join-Path $CoreDirectory $name) -Destination $target; $target
    }
    $framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
    $references = [Collections.Generic.List[Microsoft.CodeAnalysis.MetadataReference]]::new()
    foreach ($path in @($libraries) + @('mscorlib.dll','System.dll','System.Core.dll' | ForEach-Object { Join-Path $framework $_ })) {
        $references.Add([Microsoft.CodeAnalysis.MetadataReference]::CreateFromFile($path))
    }
    $trees = [Collections.Generic.List[Microsoft.CodeAnalysis.SyntaxTree]]::new()
    foreach ($path in $sources) { $trees.Add([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText([IO.File]::ReadAllText($path),$null,$path)) }
    $options = [Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions]::new([Microsoft.CodeAnalysis.OutputKind]::ConsoleApplication).WithMainTypeName('KnifeReflectionTailEntry')
    $compilation = [Microsoft.CodeAnalysis.CSharp.CSharpCompilation]::Create('KnifeReflectionTail',$trees.ToArray(),$references.ToArray(),$options)
    $exe = Join-Path $Out 'KnifeReflectionTail.exe'; $generated.Add($exe)
    $stream = [IO.File]::Create($exe)
    try { $emitted = $compilation.Emit($stream) } finally { $stream.Dispose() }
    [IO.File]::WriteAllLines((Join-Path $Out 'compile.log'),[string[]]@($emitted.Diagnostics | ForEach-Object { $_.ToString() }))
    $result.compileSuccess = $emitted.Success
    if (-not $emitted.Success) { throw 'Compilation failed; not a behavioral negative control.' }
    if ($CompileOnly) { $result.status='COMPILED_BEHAVIOR_NOT_RUN' }
    else {
        $start = [Diagnostics.ProcessStartInfo]::new()
        $start.FileName=$exe; $start.WorkingDirectory=$Out; $start.UseShellExecute=$false; $start.CreateNoWindow=$true
        $start.RedirectStandardOutput=$true; $start.RedirectStandardError=$true
        $process = [Diagnostics.Process]::new(); $process.StartInfo=$start
        $stdout = $stderr = $null
        try {
            if (-not $process.Start()) { throw 'Fixture did not start.' }
            $stdout=$process.StandardOutput.ReadToEndAsync(); $stderr=$process.StandardError.ReadToEndAsync()
            if (-not $process.WaitForExit(60000)) { $process.Kill($true); $process.WaitForExit(); throw 'Fixture timed out.' }
            $result.testExit=$process.ExitCode
        } finally {
            if ($null -ne $stdout) { [IO.File]::WriteAllText((Join-Path $Out 'test.log'),$stdout.GetAwaiter().GetResult()) }
            if ($null -ne $stderr) { [IO.File]::WriteAllText((Join-Path $Out 'test.stderr.log'),$stderr.GetAwaiter().GetResult()) }
            $process.Dispose()
        }
        $lines=[IO.File]::ReadAllLines((Join-Path $Out 'test.log'))
        $outcomes=@($lines | Where-Object { $_ -match '^(PASS|FAIL|ERROR) ' })
        $actual=@($outcomes | ForEach-Object { ($_ -split ' ',3)[1] })
        $result.failures=@($outcomes | Where-Object { $_ -match '^FAIL ' }); $result.errors=@($outcomes | Where-Object { $_ -match '^ERROR ' })
        $failureCount=if ($Baseline) { $expectedFailures.Count } else { 0 }
        $exitCode=if ($Baseline) { 1 } else { 0 }
        if ($actual.Count -ne $cases.Count -or @(Compare-Object ($actual | Sort-Object) ($cases | Sort-Object)).Count -or
            @($actual | Sort-Object -Unique).Count -ne $cases.Count -or $result.errors.Count -or
            @($lines | Where-Object { $_ -ceq "KNIFE_REFLECTION_TAIL cases=10 failures=$failureCount errors=0" }).Count -ne 1 -or
            $result.testExit -ne $exitCode) { throw 'Incomplete fixture or unexpected runtime error/exit.' }
        $expected=if ($Baseline) { $expectedFailures } else { @() }
        if (@(Compare-Object @($result.failures | Sort-Object) @($expected | Sort-Object)).Count) { throw 'Specified behavior failures did not match.' }
        $result.status=if ($Baseline) { 'EXPECTED_BASELINE_REGRESSION' } else { 'PASS_OFFLINE_NOT_NATIVE' }
    }
} catch { $failed=$true; $result.status='FAIL_EXECUTION_OR_VALIDATION'; $result.error=$_.Exception.Message }
finally {
    try {
        PlainAncestors $Out
        if ((Get-Acl -LiteralPath $Out).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Output owner changed.' }
        $live=@(Get-CimInstance Win32_Process | Where-Object {
            $_.ProcessId -ne $PID -and (($_.ExecutablePath -and $_.ExecutablePath.StartsWith($Out+'\',[StringComparison]::OrdinalIgnoreCase)) -or
                ($_.CommandLine -and $_.CommandLine.IndexOf($Out+'\',[StringComparison]::OrdinalIgnoreCase) -ge 0))
        })
        if ($live.Count) { throw 'Output has a live consumer.' }
        foreach ($path in $generated) {
            if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ine $Out) { throw 'Generated path escaped output.' }
            if (-not (Test-Path -LiteralPath $path)) { continue }
            $item=Get-Item -LiteralPath $path -Force
            if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Generated file changed kind.' }
            if ((Get-Acl -LiteralPath $path).GetOwner([Security.Principal.SecurityIdentifier]).Value -cne $owner) { throw 'Generated file owner changed.' }
            Remove-Item -LiteralPath $path
        }
        $result.cleanup='Generated source/executable/dependencies removed; compile/test logs, spans and result retained.'
    } catch { $failed=$true; $result.cleanup='BLOCKED: '+$_.Exception.Message }
    $spans | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Out 'spans.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $Out 'result.json') -Encoding utf8NoBOM
    $result | ConvertTo-Json -Depth 4
}
if ($failed) { throw 'Knife reflection tail fixture failed; inspect logs.' }
