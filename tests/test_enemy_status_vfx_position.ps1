#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$SourceDirectory = '',
    [string]$BaselineRevision = ''
)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$run = [IO.Path]::GetFullPath($OutputDirectory)
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\', '/')
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or
    -not $run.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OUTPUT_MUST_BE_ABSOLUTE_TEMP_DIRECTORY'
}
if (Test-Path -LiteralPath $run) { throw 'OUTPUT_NOT_FRESH' }
$null = New-Item -ItemType Directory -Path $run
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.dll'))
[void][Reflection.Assembly]::LoadFrom((Join-Path $PSHOME 'Microsoft.CodeAnalysis.CSharp.dll'))
$parseOptions = [Microsoft.CodeAnalysis.CSharp.CSharpParseOptions]::Default.WithLanguageVersion(
    [Microsoft.CodeAnalysis.CSharp.LanguageVersion]::CSharp5)
function Product-Root([string]$name) {
    $content = if ($BaselineRevision) {
        $lines = @(& git -C $project show ($BaselineRevision + ':src/' + $name))
        if ($LASTEXITCODE -ne 0) { throw "BASELINE_READ_FAILED: $name" }
        $lines -join "`n"
    } else { [IO.File]::ReadAllText((Join-Path $SourceDirectory $name)) }
    $tree = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($content, $parseOptions)
    $errors = @($tree.GetDiagnostics() | Where-Object Severity -eq 'Error')
    if ($errors.Count) { throw ($errors -join "`n") }
    return [Microsoft.CodeAnalysis.CSharp.CSharpExtensions]::GetCompilationUnitRoot($tree, [Threading.CancellationToken]::None)
}
$statusRoot = Product-Root 'EtgMultiplayerEnemyStatus.cs'
$plugin = @($statusRoot.DescendantNodes() | Where-Object {
    $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
})
if ($plugin.Count -ne 1) { throw 'PLUGIN_NOT_UNIQUE' }
$pieces = [Collections.Generic.List[string]]::new()
$pieces.Add('using System; using System.Collections.Generic; using System.Reflection; using HarmonyLib; using UnityEngine; namespace EtgMultiplayer {')
foreach ($constants in @(
    @{ File = 'EtgMultiplayerProtocol.cs'; Class = 'WireProtocol'; Names = @('Revision', 'Magic', 'EnvelopeSize', 'DatagramBudget', 'MaxInnerPayload') },
    @{ File = 'EtgMultiplayerEnemyDeathProfiles.cs'; Class = 'EnemyDeathProfiles'; Names = @('StatusFrozen', 'StatusBurning', 'StatusPoisoned') }
)) {
    $constantRoot = Product-Root $constants.File
    $pieces.Add('internal static class ' + $constants.Class + ' {')
    foreach ($name in $constants.Names) {
        $field = @($constantRoot.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -and
            @($_.Declaration.Variables | Where-Object { $_.Identifier.ValueText -ceq $name }).Count -eq 1
        })
        if ($field.Count -ne 1) { throw "CONSTANT_NOT_UNIQUE: $name" }
        $pieces.Add($field[0].ToString())
    }
    $pieces.Add('}')
}
$pieces.Add('public partial class EtgMultiplayerPlugin {')
foreach ($member in $plugin[0].Members) {
    if ($member -is [Microsoft.CodeAnalysis.CSharp.Syntax.FieldDeclarationSyntax] -or
        $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.StructDeclarationSyntax] -or
        $member -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) { $pieces.Add($member.ToString()) }
}
foreach ($name in @('ReadEnemyStatus', 'TickEnemyStatus', 'SendEnemyStatusPacket', 'HandleEnemyStatus',
    'ReceiveEnemyFlashSequence', 'FlashSeqOf', 'TickEnemyFlash', 'ApplyEnemyStatusToActor', 'SyncMirrorOverrideMaterial',
    'StatusEffectFor', 'SyncEnemyStatusVfx', 'TickBurningSparks', 'DropEnemyStatusVfx', 'DeferEnemyStatus',
    'ApplyPendingEnemyStatus', 'TickPendingEnemyStatus', 'ResetEnemyStatusState', 'RestoreEnemyFlash', 'AddEnemyFlashSprite',
    'AddEnemyFlashSurface', 'SyncRegisteredEnemyStatusBodies')) {
    $method = @($plugin[0].Members | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq $name
    })
    if ($method.Count -eq 0 -and $name -eq 'AddEnemyFlashSprite') { continue }
    if ($method.Count -ne 1) { throw "METHOD_NOT_UNIQUE: $name" }
    $pieces.Add($method[0].ToString())
}
$pieces.Add('}')
foreach ($helper in 'OwnedPresentationMaterial', 'ScopedPresentationTint') {
    $pieces.Add(($statusRoot.DescendantNodes() | Where-Object {
        $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax] -and $_.Identifier.ValueText -ceq $helper
    }).ToString())
}
$pieces.Add('}')
$source = Join-Path $run 'EnemyStatusVfxPositionProduct.cs'
[IO.File]::WriteAllText($source, ($pieces -join "`n"), [Text.UTF8Encoding]::new($false))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$executable = Join-Path $run 'EnemyStatusVfxPositionTests.exe'
Write-Output 'BOUNDARY: Active effect lists remain empty; Wolf resource access throws. No Wolf status coverage.'
& $compiler -nologo -noconfig -utf8output -codepage:65001 -langversion:5 "-out:$executable" $source (Join-Path $PSScriptRoot 'EnemyStatusVfxPairingTests.cs') (Join-Path $PSScriptRoot 'fixtures/PresentationPropertyBlockStub.cs') (Join-Path $SourceDirectory 'EtgMultiplayerProjectileWire.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw 'STATUS_VFX_POSITION_COMPILE_FAILED' }
& $executable 2>&1 | Tee-Object -FilePath (Join-Path $run 'result.log')
$testExit = $LASTEXITCODE
[ordered]@{
    sourceDirectory = [IO.Path]::GetFullPath($SourceDirectory); baselineRevision = $BaselineRevision
    compiled = $true; clrExecuted = $true; exitCode = $testExit; nativeExecuted = $false
    scope = 'Exact product status fields/types and 17 methods compiled as C#5 and executed. Unity objects, actor/collider geometry, effect resources, transport, particles and EnemyState are fixture models. No game, Steam, pixels or native lifecycle timing acceptance; no WINDOW.'
} | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
exit $testExit
