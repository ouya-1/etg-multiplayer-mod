param([switch]$ExpectCurrentFailure, [string]$SourceDirectory = '', [string]$OutputDirectory = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path $PSScriptRoot -Parent
$out = if ($OutputDirectory) { [IO.Path]::GetFullPath($OutputDirectory) } else {
    Join-Path ([IO.Path]::GetTempPath()) ('goop-timed-rect-' + [guid]::NewGuid().ToString('N')) }
if (Test-Path -LiteralPath $out) { throw 'Output directory already exists' }
New-Item -ItemType Directory -Path $out | Out-Null
$source = if ($SourceDirectory) { (Resolve-Path -LiteralPath $SourceDirectory).Path } else { Join-Path $project 'src' }
$goopSource = Join-Path $source 'EtgMultiplayerGoop.cs'
$wire = Join-Path $source 'EtgMultiplayerGoopWire.cs'
$fixture = Join-Path $PSScriptRoot 'GoopTimedRectTests.cs'
$members = Join-Path $out 'ProductMembers.cs'
$exe = Join-Path $out 'GoopTimedRectTests.exe'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { throw "COMPILER_BINDING: not found: $csc" }

$text = [IO.File]::ReadAllText($goopSource)
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$rootNode = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
$plugin = $rootNode.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
}
$names = @('goopPrimitiveDepth', 'goopTimedRectScope', 'GoopCellAuthorityHost', 'GoopCellCaptureGate',
    'GoopRectPostfix', 'GoopPrimitivePrefix', 'GoopPrimitiveExit', 'GoopTimedRectIteratorPostfix',
    'GoopAddPointsPrefix', 'GoopAddPointsPostfix', 'GoopAddPositionPrefix', 'GoopAddPositionPostfix')
$addState = $text -match '\bGoopAddPositionPrefix\([^)]*\bout bool __state\)'
$observedAdd = $text.Contains('struct GoopAddObservation')
if ($addState) {
    $names += 'GoopMGoopedCellsField'
}
if ($addState -or $observedAdd) {
    $names += 'GoopCellRefreshKey', 'goopCellRefreshSentAt', 'GoopCellRefreshCooldownSeconds', 'ShouldThrottleGoopCellRefresh'
}
if ($observedAdd) {
    $names += 'GoopAddObservation', 'goopAddObservation', 'GoopAddObservationHook', 'GoopObserveAddCreation',
        'GoopObserveAddRefresh', 'GoopAddChanged'
}
if ($text.Contains('goopCellRefreshExpiry')) { $names += 'goopCellRefreshExpiry' }
$mutationAware = $text.Contains('goopPrimitiveChanged')
if ($mutationAware) { $names += 'goopPrimitiveChanged' }
$membersText = foreach ($name in $names) {
    $nodes = @($plugin.Members | Where-Object {
        if ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]) {
            $_.Declaration.Variables.Identifier.ValueText -ccontains $name
        } else { $_.Identifier.ValueText -ceq $name }
    })
    if ($nodes.Count -ne 1) { throw "MEMBER_MISSING_OR_AMBIGUOUS: $name" }
    $nodes[0].ToFullString()
}
if ($observedAdd) {
    $adapter = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerGoopNativeAdapter.cs'))
    $nativeSnapshot = @([Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($adapter).GetRoot().DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'GoopNativeAddRefresh'
    })
    if ($nativeSnapshot.Count -ne 1) { throw 'MEMBER_MISSING_OR_AMBIGUOUS: GoopNativeAddRefresh' }
    $membersText += $nativeSnapshot[0].ToFullString()
}
[IO.File]::WriteAllText($members,
    "using System;`nusing System.Collections;`nusing System.Collections.Generic;`nusing System.Reflection;`nusing UnityEngine;`nusing HarmonyLib;`n" +
    "namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {`n" +
    ($membersText -join "`n") + "`n} }`n",
    [Text.UTF8Encoding]::new($false))

$arguments = @(
    '/nologo', '/noconfig', '/utf8output', '/langversion:5', '/optimize+', '/target:exe',
    "/out:$exe", "-r:$framework\System.dll", "-r:$framework\System.Core.dll",
    $wire, (Join-Path $source 'EtgMultiplayerScopedNativeIterator.cs'), $members, $fixture
)
$arguments += Join-Path $PSScriptRoot 'fixtures/GoopObservedAddFixture.cs'
if ($text.Contains('goopCellAddFrame')) {
    $arguments += Join-Path $PSScriptRoot 'fixtures/GoopLegacyCellCaptureFields.cs'
}
if ($addState) { $arguments += '/define:GOOP_ADD_STATE' }
if ($observedAdd) { $arguments += '/define:GOOP_OBSERVED_ADD' }
if ($mutationAware) { $arguments += '/define:GOOP_PRIMITIVE_MUTATION' }
$compile = @(& $csc @arguments 2>&1 | ForEach-Object { "$_" })
$compileExit = $LASTEXITCODE
$compile | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compile | Write-Output; throw "COMPILATION_FAILED: exit=$compileExit" }

$env:ETGM_GOOP_SOURCE = $goopSource
try {
    $lines = @(& $exe 2>&1)
    $runExit = $LASTEXITCODE
}
catch {
    $runExit = -1
    $lines = @($_.Exception.ToString())
}
$lines | ForEach-Object { [Console]::WriteLine($_) }
$lines | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$status = if (($runExit -eq 0) -ne [bool]$ExpectCurrentFailure) { 'PASS' } else { 'FAIL' }
[ordered]@{
    status = $status
    nativeUnityExecution = $false
    productMembersExtracted = $true
    extractor = 'Roslyn member selection (no identity artifact)'
    expectCurrentFailure = [bool]$ExpectCurrentFailure
    compileExit = 0
    runExit = $runExit
    failures = @($lines | Where-Object { $_ -match '^FAIL ' }).Count
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "GOOP_TIMED_RECT_RESULT $out status=$status exit=$runExit"
if ($status -ne 'PASS') { exit 1 }
exit 0
