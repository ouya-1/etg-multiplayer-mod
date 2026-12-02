#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = (Join-Path (Split-Path -Parent $PSScriptRoot) 'src')
)

$ErrorActionPreference = 'Stop'
$source = [IO.Path]::GetFullPath($SourceDirectory)
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $run.StartsWith($tempRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_PATH' }
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run

Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll')
Add-Type -Path (Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll')
$formTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerEnemyForm.cs'))).GetRoot()
$specialTree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText(
    [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerSpecialBosses.cs'))).GetRoot()
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($field in $formTree.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax]
}) { $pieces.Add($field.ToString()) }
foreach ($field in $specialTree.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
        $_.Declaration.Variables[0].Identifier.ValueText -ceq 'clientGunjurerSpins'
}) { $pieces.Add($field.ToString()) }
foreach ($selection in @(
    @{ Tree=$formTree; Names=@('FieldOf', 'ResolveEnemyForm', 'ReadEnemyForm', 'FindBehavior', 'Scan', 'ScanGroup', 'IntOf',
        'BoolOf', 'go_IsGone', 'go_Collides', 'TickEnemyForm', 'FlushEnemyForm', 'HandleEnemyForm',
        'ApplyEnemyForm', 'ClearEnemyForm') },
    @{ Tree=$specialTree; Names=@('TrackClientGunjurerSpin', 'TickClientGunjurerBulletAbsorb', 'IsWithinGunjurerCatchRadius') }
)) {
    foreach ($name in $selection.Names) {
        $methods = @($selection.Tree.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
        })
        $expected = if ($name -ceq 'ScanGroup') { 2 } else { 1 }
        if ($methods.Count -ne $expected) { throw "METHOD_EXTRACTION_MISMATCH: $name" }
        foreach ($method in $methods) { $pieces.Add($method.ToString()) }
    }
}
$pieces.Add('} }')
$protocol = [IO.File]::ReadAllText((Join-Path $source 'EtgMultiplayerProtocol.cs'))
$constants = foreach ($name in @('EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload', 'Magic')) {
    $matches = [regex]::Matches($protocol, '(?m)^        public const \w+ ' + $name + ' = [^;]+;')
    if ($matches.Count -ne 1) { throw "PROTOCOL_CONSTANT_NOT_UNIQUE: $name" }
    $matches[0].Value
}
$pieces.Add('namespace EtgMultiplayer { public static class WireProtocol {' + ($constants -join "`n") + '} }')
$extracted = Join-Path $run 'GunjurerPhaseMethods.cs'
[IO.File]::WriteAllText($extracted, ($pieces -join "`r`n"))
$csc = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $run 'GunjurerAbsorbPhaseTests.exe'
$compileArgs = @('/nologo', '/noconfig', '/langversion:5', '/codepage:65001', '/target:exe',
    ('/reference:' + (Join-Path (Split-Path -Parent $csc) 'System.dll')),
    ('/reference:' + (Join-Path (Split-Path -Parent $csc) 'System.Core.dll')),
    ('/out:' + $exe), $extracted,
    (Join-Path $source 'EtgMultiplayerEnemyFormWire.cs'),
    (Join-Path $source 'EtgMultiplayerProjectileWire.cs'),
    (Join-Path $PSScriptRoot 'GunjurerAbsorbPhaseTests.cs'))
$compileOutput = @(& $csc @compileArgs 2>&1 | ForEach-Object { [string]$_ })
$compileExit = $LASTEXITCODE
$result = [ordered]@{
    boundary = 'Real form sampling, wire, receive and client absorb methods with Unity/transport shape stubs; no game execution or ownership handoff acceptance'
    sourceDirectory = $source
    compileCommand = @($csc) + $compileArgs
    compileExitCode = $compileExit
    compileOutput = $compileOutput
    runCommand = @($exe)
    runExitCode = $null
    runOutput = @()
    checks = $null
    failures = $null
    passed = $false
}
if ($compileExit -eq 0) {
    $result.runOutput = @(& $exe 2>&1 | ForEach-Object { [string]$_ })
    $result.runExitCode = $LASTEXITCODE
    $summary = [regex]::Match(($result.runOutput -join "`n"), 'Gunjurer absorb phase: (\d+) checks, (\d+) failures\.')
    if ($summary.Success) {
        $result.checks = [int]$summary.Groups[1].Value
        $result.failures = [int]$summary.Groups[2].Value
    }
    $result.passed = $result.runExitCode -eq 0 -and $summary.Success -and $result.failures -eq 0
}
$result | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8NoBOM
$compileOutput
$result.runOutput
Write-Output "RESULT=$run/result.json"
if ($compileExit -ne 0) { throw 'COMPILE_FAILED(GunjurerAbsorbPhase)' }
if (-not $result.passed) { throw 'TEST_FAILED(GunjurerAbsorbPhase)' }
