#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [ValidateSet('boss', 'meduzi', 'meduzi-visual')][string]$Suite = 'boss',
    [string]$BaselineRevision
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }
$null = New-Item -ItemType Directory -Path $output
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
function Read-ProductSource([string]$Name) {
    if ($BaselineRevision) {
        $text = @(& git -C $project show "${BaselineRevision}:src/$Name")
        if ($LASTEXITCODE -ne 0) { throw "Cannot read baseline source: $Name" }
        return $text -join "`n"
    }
    return [IO.File]::ReadAllText((Join-Path $project "src/$Name"))
}
$members = @{
    'EtgMultiplayerMeduziAnimation.cs' = @(
        'MeduziAnimationTraceEnabled', 'MeduziAnimationSample', 'MeduziUnityPoseState',
        'meduziUnityPoses', 'meduziUnderwaterSamples', 'meduziAnimationExpired', 'meduziAnimationLogs', 'meduziAnimationReplayDepth',
        'MeduziUnityAnimationSamplePostfix', 'SendMeduziAnimation', 'TraceMeduziUnityPose', 'LogMeduziBodyFrame',
        'MeduziUnityName', 'MeduziUnderwaterName', 'TryApplyMeduziAnimation', 'TickMeduziAnimationSamples'
    )
    'EtgMultiplayerMeduziBodyAnimation.cs' = @(
        'MeduziBodyReplay', 'MeduziBodyCommand', 'MeduziBodyFacing', 'meduziBodyReplays',
        'meduziBodyFacings', 'meduziPendingBody', 'meduziBodyErrors', 'CaptureMeduziBodyAnimatorState',
        'meduziPendingBodyKeys', 'meduziPendingBodyCursor', 'MeduziPendingBodyOwnersPerTick',
        'TickMeduziBodyAnimations', 'ApplyMeduziBodyCommand', 'MeduziBodyReplayFor',
        'MeduziBodyLogicalName', 'MeduziBodyClip', 'MeduziBodyMissing'
    )
    'EtgMultiplayerMeduziVisuals.cs' = @('meduziBodyTraceAt', 'TraceMeduziVisualBody')
}
$declarations = [Collections.Generic.List[string]]::new()
foreach ($file in ($members.Keys | Sort-Object)) {
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText((Read-ProductSource $file))
    foreach ($name in $members[$file]) {
        $nodes = @($tree.GetRoot().DescendantNodes() | Where-Object {
            $_.Parent -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and
            $_.Parent.Identifier.ValueText -eq 'EtgMultiplayerPlugin' -and
            (($_.PSObject.Properties['Identifier'] -and $_.Identifier.ValueText -ceq $name) -or
                ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
                    $_.Declaration.Variables.Identifier.ValueText -ccontains $name))
        })
        if ($name -eq 'MeduziAnimationTraceEnabled' -and $nodes.Count -eq 0) { continue }
        if ($nodes.Count -eq 0) { throw "Missing product member: $file $name" }
        foreach ($node in $nodes) { $declarations.Add($node.ToFullString()) }
    }
}
$generated = Join-Path $output 'MeduziProductMembers.cs'
[IO.File]::WriteAllText($generated, "using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($declarations -join "`n") + "`n} }", [Text.UTF8Encoding]::new($false))
$executable = Join-Path $output 'BossAnimationClockTraceTests.exe'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$bossSource = Join-Path $output 'BossActorVisualsProduct.cs'
[IO.File]::WriteAllText($bossSource, (Read-ProductSource 'EtgMultiplayerBossActorVisuals.cs'), [Text.UTF8Encoding]::new($false))
$sources = @(
    (Join-Path $PSScriptRoot 'BossAnimationClockTraceTests.cs'), $generated, $bossSource,
    (Join-Path $project 'src/EtgMultiplayerBossActorVisualWire.cs'),
    (Join-Path $project 'src/EtgMultiplayerMeduziPresentationWire.cs')
)
$compile = @(& $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$executable" @sources 2>&1)
$compile | Set-Content -LiteralPath (Join-Path $output 'compile.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw "Compile failed: $compile" }
$runs = if ($Suite -like 'meduzi*') { @('unset', '0', '1') } else { @('unset') }
$previous = [Environment]::GetEnvironmentVariable('ETGM_MEDUZI_ANIMATION_TRACE', 'Process')
$failed = $false
try {
    foreach ($mode in $runs) {
        [Environment]::SetEnvironmentVariable('ETGM_MEDUZI_ANIMATION_TRACE', $(if ($mode -eq 'unset') { $null } else { $mode }), 'Process')
        $log = @(& $executable $Suite $mode 2>&1)
        $exitCode = $LASTEXITCODE
        $log | Set-Content -LiteralPath (Join-Path $output "$Suite-$mode.log") -Encoding utf8
        $log
        if ($exitCode -ne 0) { $failed = $true }
    }
} finally {
    [Environment]::SetEnvironmentVariable('ETGM_MEDUZI_ANIMATION_TRACE', $previous, 'Process')
}
if ($failed) { throw "Product regressions failed: $Suite ($output)" }
