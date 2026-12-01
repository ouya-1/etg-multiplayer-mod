#requires -Version 7.0
param([Parameter(Mandatory)][string]$Out, [Parameter(Mandatory)][string]$Game)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$Out = [IO.Path]::GetFullPath($Out)
if (-not $Out.StartsWith((Join-Path $project 'build') + '\', [StringComparison]::OrdinalIgnoreCase) -or (Test-Path -LiteralPath $Out)) {
    throw 'Output must be a fresh build child.'
}
$null = New-Item -ItemType Directory -Path $Out
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
foreach ($name in @('Microsoft.CodeAnalysis.dll','Microsoft.CodeAnalysis.CSharp.dll')) { Add-Type -Path (Join-Path $PSHOME $name) }
$mod = [IO.File]::ReadAllText((Join-Path $project 'src/EtgMultiplayerMod.cs'))
$root = [Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree]::ParseText($mod).GetRoot()
$update = @($root.DescendantNodes() | Where-Object { $_ -is [Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax] -and $_.Identifier.ValueText -ceq 'Update' -and $_.Parent.Identifier.ValueText -ceq 'EtgMultiplayerPlugin' })[0]
$phases = [Collections.Generic.List[string]]::new()
$spans = [Collections.Generic.List[int]]::new()
$open = $null
foreach ($statement in $update.Body.Statements) {
    if ($statement.ToString() -match '^workGovernor.Enter\(FrameWorkGovernor\.(Phase\w+),') {
        if ($null -ne $open) { throw 'Nested top-level governor phase.' }
        $open = $statement
        $phase = $Matches[1]
    } elseif ($statement.ToString() -match '^workGovernor.Exit\(') {
        if ($null -eq $open) { throw 'Governor exit without entry.' }
        $phases.Add('EtgMultiplayer.FrameWorkGovernor.' + $phase)
        $spans.Add($statement.GetLocation().GetLineSpan().EndLinePosition.Line - $open.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
        $open = $null
    }
}
if ($null -ne $open -or $phases.Count -lt 8) { throw 'Incomplete Update governor phase shape.' }
$shape = Join-Path $Out 'quota-shape.cs'
[IO.File]::WriteAllText($shape, 'public static partial class WorkGovernorClockBudgetTests {' +
    'private static readonly int[] UpdatePhases = new int[] {' + ($phases -join ',') + '};' +
    'private static readonly double[] UpdateSpans = new double[] {' + ($spans -join ',') + '};' +
    'private const double UpdateSpanTotal = ' + ($spans | Measure-Object -Sum).Sum + '.0; }')
[ordered]@{ phases=$phases; spans=$spans; source='src/EtgMultiplayerMod.cs'; syntheticTiming=$true } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $Out 'quota-shape.json')
$results = [Collections.Generic.List[object]]::new()
foreach ($case in @(
    @('offset', 'EtgMultiplayerProjectileMotion.cs', 'SourceOffsetEstimatorTests.cs'),
    @('governor', 'EtgMultiplayerWorkScheduler.cs', 'WorkGovernorClockTests.cs'),
    @('quota', 'EtgMultiplayerWorkScheduler.cs', 'WorkGovernorClockBudgetTests.cs')
)) {
    $executable = Join-Path $Out ($case[0] + '.exe')
    $inputs = @((Join-Path $project ('src/' + $case[1])), (Join-Path $PSScriptRoot $case[2]))
    if ($case[0] -eq 'quota') { $inputs += $shape }
    & $compiler -nologo -noconfig -utf8output -langversion:5 -r:System.dll -r:System.Core.dll "-out:$executable" @inputs 2>&1 |
        Tee-Object -FilePath (Join-Path $Out ($case[0] + '-compile.log'))
    $compiled = $LASTEXITCODE
    if ($compiled -ne 0) {
        $results.Add([ordered]@{ name = $case[0]; compileExit = $compiled; testExit = $null })
        continue
    }
    & $executable 2>&1 | Tee-Object -FilePath (Join-Path $Out ($case[0] + '-test.log'))
    $results.Add([ordered]@{ name = $case[0]; compileExit = $compiled; testExit = $LASTEXITCODE })
}
$managed = Join-Path $Game 'EtG_Data/Managed'
$references = @((Join-Path $project 'build/EtgMultiplayerMod.dll'))
foreach ($name in @('Assembly-CSharp', 'Assembly-CSharp-firstpass', 'UnityEngine', 'UnityEngine.CoreModule', 'UnityEngine.Physics2DModule')) {
    $references += Join-Path $managed ($name + '.dll')
}
foreach ($name in @('BepInEx', '0Harmony')) { $references += Join-Path $Game ('BepInEx/core/' + $name + '.dll') }
$references = @($references | ForEach-Object { '-r:' + $_ })
$stress = Join-Path $Out 'stress.exe'
& $compiler -nologo -utf8output "-out:$stress" (Join-Path $PSScriptRoot 'Playtest20261130StressTests.cs') @references 2>&1 |
    Tee-Object -FilePath (Join-Path $Out 'stress-compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Existing stress fixture compile failed.' }
$runtime = Join-Path $Out 'runtime.exe'
& $compiler -nologo -utf8output "-out:$runtime" (Join-Path $PSScriptRoot 'runtime_20261201_motion.cs')
if ($LASTEXITCODE -ne 0) { throw 'Regression runtime compile failed.' }
& $runtime $stress (Join-Path $project 'build') $Game $project 2>&1 | Tee-Object -FilePath (Join-Path $Out 'stress-test.log')
$results.Add([ordered]@{ name = 'stress'; compileExit = 0; testExit = $LASTEXITCODE })
$results | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Out 'result.json')
$results | ConvertTo-Json
if (@($results | Where-Object { $_.compileExit -ne 0 -or $_.testExit -ne 0 }).Count) { exit 1 }
