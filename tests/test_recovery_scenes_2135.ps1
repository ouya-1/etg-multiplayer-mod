#requires -Version 7.0
param(
    [string]$SourceDirectory = (Split-Path -Parent $PSScriptRoot),
    [string]$FloorScenesSource = (Join-Path $SourceDirectory 'src/EtgMultiplayerFloorScenes.cs'),
    [string]$Baseline = 'f7915040',
    [ValidateSet('none', 'main-only', 'stale-scenes', 'per-target-find', 'read-roots-no-clear')][string]$NegativeControl = 'none',
    [string]$OutputDirectory = ''
)
$ErrorActionPreference = 'Stop'
$project = (Resolve-Path -LiteralPath $SourceDirectory).Path
$FloorScenesSource = (Resolve-Path -LiteralPath $FloorScenesSource).Path
$build = Join-Path $project 'build'
if (!$OutputDirectory) { $OutputDirectory = Join-Path $build ('recovery-scenes-2135-' + [guid]::NewGuid().ToString('N')) }
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ([IO.Path]::GetDirectoryName($output) -ne $build -or (Test-Path -LiteralPath $output)) { throw 'Fresh build child required.' }
foreach ($assembly in @('Microsoft.CodeAnalysis.dll', 'Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $assembly) }
function Root([string]$text) { [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($text).GetRoot() }
function Method($tree, [string]$name) {
    $nodes = @($tree.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -eq $name })
    if ($nodes.Count -ne 1) { throw "Method not unique: $name" }
    $nodes[0]
}
$specs = [ordered]@{
    'EtgMultiplayerNpcDoctorPresentation.cs' = @('BindDoctorTents')
    'EtgMultiplayerNpcGunslingTaskRecovery.cs' = @('FindNpcGunslingMachine')
    'EtgMultiplayerNpcOxJournal.cs' = @('RetireNpcOxTakenSources')
    'EtgMultiplayerNpcOxRecovery.cs' = @('RestoreNpcOxItems')
    'EtgMultiplayerNpcShopRecovery.cs' = @('BindNpcShop')
    'EtgMultiplayerNpcWinchesterRecovery.cs' = @('FindNpcWinchesterMachine', 'FindNpcWinchesterController', 'CaptureNpcWinchesterGames')
    'EtgMultiplayerGunSoulRecovery.cs' = @('CaptureGunSoulRecovery', 'QueueGunSoulRecoveryWorld', 'TickGunSoulRecoveryWorld', 'HasLiveGunSoulRecoveryPile')
}
$currentFilters = [Collections.Generic.List[string]]::new()
$baselineFilters = [Collections.Generic.List[string]]::new()
$names = [Collections.Generic.List[string]]::new()
$consumers = [Collections.Generic.List[string]]::new()
$fullMethods = @('BindDoctorTents', 'FindNpcGunslingMachine', 'FindNpcWinchesterMachine', 'FindNpcWinchesterController', 'HasLiveGunSoulRecoveryPile')
foreach ($file in $specs.Keys) {
    $current = Root ([IO.File]::ReadAllText((Join-Path $project "src/$file")))
    $priorText = @(& git -C $project show "${Baseline}:src/$file")
    if ($LASTEXITCODE) { throw "Baseline unavailable: $file" }
    $prior = Root ($priorText -join "`n")
    foreach ($name in $specs[$file]) {
        $method = Method $current $name
        $oldMethod = Method $prior $name
        $calls = @($method.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.InvocationExpressionSyntax] -and $_.Expression.ToString() -match '^(scenes|CurrentRecoveryScenes\(\))\.Contains$'
        })
        $oldComparisons = @($oldMethod.DescendantNodes() | Where-Object {
            $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.BinaryExpressionSyntax] -and $_.Left.ToString().EndsWith('.gameObject.scene') -and $_.OperatorToken.Text -in @('==','!=')
        })
        if ($calls.Count -eq 0 -or $calls.Count -ne $oldComparisons.Count) { throw "Scene predicates missing: $file/$name" }
        if ($calls[0].Expression.ToString().StartsWith('scenes.') -and
            -not $method.ToString().Contains('FloorScenes scenes = CurrentRecoveryScenes();')) { throw "Scene cache not wired: $name" }
        for ($index = 0; $index -lt $calls.Count; $index++) {
            $expression = $calls[$index].ToString().Replace($calls[$index].ArgumentList.Arguments[0].ToString(), 'target').Replace('scenes.Contains', 'CurrentRecoveryScenes().Contains')
            $old = $oldComparisons[$index]
            $baselineExpression = 'target.scene ' + $old.OperatorToken.Text + ' GameManager.Instance.Dungeon.gameObject.scene'
            if ($old.OperatorToken.Text -eq '!=') { $baselineExpression = '!(' + $baselineExpression + ')' }
            $currentFilters.Add("target => $expression")
            $baselineFilters.Add("target => $baselineExpression")
            $names.Add('"' + $name + '/' + $index + '"')
        }
        if ($name -in $fullMethods) { $consumers.Add($method.ToFullString()) }
    }
}
$generated = 'using System; using System.Collections.Generic; using Dungeonator; using UnityEngine; namespace EtgMultiplayer { public partial class EtgMultiplayerPlugin {' +
    'private static readonly Func<GameObject,bool>[] CurrentFilters = {' + ($currentFilters -join ',') + '};' +
    'private static readonly Func<GameObject,bool>[] BaselineFilters = {' + ($baselineFilters -join ',') + '};' +
    'private static readonly string[] FilterNames = {' + ($names -join ',') + '};' + ($consumers -join "`n") + '} }'
$cursor = $output
while ($cursor) {
    if ((Test-Path -LiteralPath $cursor) -and ((Get-Item -LiteralPath $cursor -Force).Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Reparse ancestor' }
    $cursor = [IO.Path]::GetDirectoryName($cursor)
}
$null = New-Item -ItemType Directory -Path $output
$projection = Join-Path $output 'Product.cs'
[IO.File]::WriteAllText($projection, $generated)
$cache = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerRecoveryScenes.cs'))
$shared = [IO.File]::ReadAllText($FloorScenesSource)
$expectedFailure = ''
switch ($NegativeControl) {
    'main-only' {
        $shared = $shared.Replace(' || (roomsHost != null && target.scene == roomsHost.scene)', '')
        $expectedFailure = 'FAIL additive scene BindDoctorTents/0'
    }
    'stale-scenes' {
        $cache = $cache.Replace('recoverySceneDungeon = null;', ';')
        $expectedFailure = 'FAIL same dungeon discovers additive scene load'
    }
    'per-target-find' {
        $cache = $cache.Replace('if (recoverySceneDungeon != dungeon)', 'if (true)')
        $expectedFailure = 'FAIL steady cache has no Find or allocation'
    }
    'read-roots-no-clear' {
        $shared = $shared.Replace('roots.Clear();', '')
        $expectedFailure = 'FAIL read-roots-pass0-clears-prior-items'
    }
}
$cachePath = Join-Path $output 'RecoveryScenes.cs'
$sharedPath = Join-Path $output 'FloorScenes.cs'
[IO.File]::WriteAllText($cachePath, $cache)
[IO.File]::WriteAllText($sharedPath, $shared)
$dll = Join-Path $output 'RecoveryScenesTests.dll'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
& $compiler -nologo -utf8output -codepage:65001 -langversion:5 -optimize+ -target:library "-out:$dll" $projection `
    $cachePath $sharedPath (Join-Path $PSScriptRoot 'RecoveryScenesTests.cs') 2>&1 |
    Tee-Object -FilePath (Join-Path $output 'compile.log')
if ($LASTEXITCODE) { throw 'Recovery scene fixture compile failed.' }
$type = [Reflection.Assembly]::LoadFile($dll).GetType('EtgMultiplayer.EtgMultiplayerPlugin')
try {
    $type.GetMethod('Run').Invoke($null, $null)
    if ($NegativeControl -ne 'none') { throw 'Mutation was not detected.' }
} catch {
    if (!$expectedFailure -or !$_.Exception.ToString().Contains($expectedFailure)) { throw }
    Write-Output "RECOVERY_SCENES_NEGATIVE=$NegativeControl detected=$expectedFailure"
}
[ordered]@{ baseline=$Baseline; files=$specs.Keys; predicates=$currentFilters.Count; fullMethods=$fullMethods; status='PASS_OFFLINE';
    negativeControl=$NegativeControl;
    checks=$(if ($NegativeControl -eq 'none') { $type.GetField('checks', [Reflection.BindingFlags]'NonPublic,Static').GetValue($null) } else { $null });
    steadyFinds=$(if ($NegativeControl -eq 'none') { 0 } else { $null });
    steadyBytes=$(if ($NegativeControl -eq 'none') { 0 } else { $null });
    boundary='Real scene expressions, five complete consumer methods, actual FloorScenes and recovery cache. Unity scene/object/FSM/resource endpoints are substitutes. Other recovery side effects, physics, journals and native rendering are not executed.' } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $output 'result.json') -Encoding utf8
Write-Output "RECOVERY_SCENES_OUTPUT=$output"
