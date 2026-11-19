param(
    [string]$SourceDirectory = '',
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$CoreDirectory = 'C:/Program Files (x86)/Steam/steamapps/common/Enter the Gungeon/BepInEx/core'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'Use PowerShell 7 with -NoProfile.' }
$project = Split-Path -Parent $PSScriptRoot
if (-not $SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$src = (Resolve-Path -LiteralPath $SourceDirectory).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath((Join-Path $project 'build/next-round')) + '\'
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must stay in build/next-round.' }
if (Test-Path -LiteralPath $out) { throw 'Output exists; select an exclusive directory.' }
$null = New-Item -ItemType Directory -Path $out
Write-Output "REFLECTION_REPLICA_CACHE_SOURCE $src"
Write-Output "REFLECTION_REPLICA_CACHE_OUTPUT $out"
foreach ($name in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) {
    Add-Type -Path (Join-Path $PSHOME $name)
}
$selected = [ordered]@{
    'EtgMultiplayerProjectileReflectionReplicas.cs' = @('ApplyProjectileReflectionSnapshot',
        'ReflectionReplicaCurrent', 'ApplyProjectileReflectionComponents')
    'EtgMultiplayerProjectiles.cs' = @('NetworkProjectile', 'RemoteProjectileCollision', 'RemoteProjectileExplosion',
        'IsProjectileSampleNewer', 'ApplyProjectileVisual', 'DestroyRemoteProjectile')
}
$builder = [Text.StringBuilder]::new()
$null = $builder.AppendLine('using System; using System.Collections.Generic; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {')
foreach ($fileName in $selected.Keys) {
    $text = [IO.File]::ReadAllText((Join-Path $src $fileName))
    $root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot()
    foreach ($member in $selected[$fileName]) {
        $nodes = @($root.DescendantNodes() | Where-Object {
            ($_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -or
             $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.ClassDeclarationSyntax]) -and
             $_.Identifier.ValueText -ceq $member -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin'
        })
        if ($nodes.Count -ne 1) { throw "Product member extraction failed: $fileName $member ($($nodes.Count))" }
        $null = $builder.AppendLine($text.Substring($nodes[0].Span.Start, $nodes[0].Span.Length))
    }
}
$null = $builder.AppendLine('} }')
$productSlice = Join-Path $out 'ReplicaProductMethods.cs'
[IO.File]::WriteAllText($productSlice, $builder.ToString())
foreach ($fixture in @('ProjectileReflectionNativeTests.cs', 'ProjectileReflectionAgunimStateTests.cs')) {
    $text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot $fixture))
    $prefix = [regex]::Matches($text, '(?ms)\A.*?(?=^namespace EtgMultiplayer\b)')
    if ($prefix.Count -ne 1) { throw "Fixture seam extraction failed: $fixture" }
    $fakePath = Join-Path $out $fixture
    [IO.File]::WriteAllText($fakePath, $prefix[0].Value)
}
$sources = @(foreach ($name in @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs',
    'EtgMultiplayerTransport.cs', 'EtgMultiplayerProjectileReflectionHandoff.cs',
    'EtgMultiplayerProjectileReflectionObservation.cs', 'EtgMultiplayerProjectileReflectionState.cs',
    'EtgMultiplayerProjectileReflectionAgunim.cs', 'EtgMultiplayerProjectileReflectionReplicaState.cs',
    'EtgMultiplayerProjectileReflectionDelivery.cs', 'EtgMultiplayerProjectileReflectionMessages.cs',
    'EtgMultiplayerProjectileMotion.cs')) { Join-Path $src $name })
$sources += @($productSlice, (Join-Path $out 'ProjectileReflectionNativeTests.cs'),
    (Join-Path $out 'ProjectileReflectionAgunimStateTests.cs'), (Join-Path $PSScriptRoot 'ProjectileReflectionReplicaTests.cs'))
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$exe = Join-Path $out 'ProjectileReflectionReplicaTests.exe'
$compileArguments = @('-nologo', '-utf8output', '-codepage:65001', '-langversion:5', '-target:exe',
    '-define:REFLECTION_REPLICA_CACHE', '-main:ReflectionReplicaCacheEntry', "-out:$exe",
    ('-r:' + (Join-Path $CoreDirectory '0Harmony.dll'))) + $sources
$compileLog = @(& $compiler @compileArguments)
$compileExit = $LASTEXITCODE
$compileLog | Set-Content -LiteralPath (Join-Path $out 'compile.log') -Encoding utf8
$compileLog | Write-Output
if ($compileExit -ne 0) { throw 'Reflection replica fixture compilation failed.' }
$log = @(& $exe $CoreDirectory)
$testExit = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'run.log') -Encoding utf8
$log | Write-Output
[ordered]@{
    sourceDirectory = $src; outputDirectory = $out; compileExit = $compileExit; testExit = $testExit
    compileArguments = $compileArguments; executable = $exe; arguments = @($CoreDirectory)
    boundary = 'Actual product snapshot acceptance, replica presentation, retirement, real decoder and Agunim restore. Unity scalars, pool, quarantine ownership and unrelated effects are fixtures. No game, network, Harmony installation or full plugin build.'
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
if ($testExit -ne 0) { throw 'Reflection replica fixture failed; preserve run.log.' }
