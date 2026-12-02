param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Baseline = '056e5d74c28d8d5d0f7899f11925b973386d5793'
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'POWERSHELL_7_REQUIRED' }
$root = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $output -ErrorAction Stop | Out-Null
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$cases = @(
    @{ Name='spawn-candidate'; Runner='test_rocket_landing_spawn.ps1'; Variant='Candidate'; ExpectedExit=0; Check='ROCKET_LANDING_SPAWN_BOUNDARY_MODEL' },
    @{ Name='spawn-before'; Runner='test_rocket_landing_spawn.ps1'; Variant='Baseline'; ExpectedExit=1; Check='ROCKET_LANDING_SPAWN_BOUNDARY_MODEL' },
    @{ Name='spawn-wrong-position'; Runner='test_rocket_landing_spawn.ps1'; Variant='WrongPosition'; ExpectedExit=1; Check='ROCKET_LANDING_SPAWN_BOUNDARY_MODEL' },
    @{ Name='queue-candidate'; Runner='test_rocket_landing_queue.ps1'; Variant='Candidate'; ExpectedExit=0; Check='ROCKET_LANDING_QUEUE_BOUNDARY_MODEL' },
    @{ Name='queue-forced'; Runner='test_rocket_landing_queue.ps1'; Variant='ForceQueued'; ExpectedExit=1; Check='ROCKET_LANDING_QUEUE_BOUNDARY_MODEL' }
)
$results = [Collections.Generic.List[object]]::new()
foreach ($case in $cases) {
    $directory = Join-Path $output $case.Name
    $prepare = @{ Repository=$root; Variant=$case.Variant; PrepareOnly=$true; OutputDirectory=$directory }
    if ($case.Variant -eq 'Baseline') { $prepare.Baseline = $Baseline }
    if ($case.ExpectedExit -ne 0) { $prepare.ExpectRegression = $true }
    & (Join-Path $PSScriptRoot $case.Runner) @prepare
    $prepared = Join-Path $directory 'PreparedSource.cs'
    $executable = Join-Path $directory 'BoundaryTests.exe'
    $compiled = @(& $compiler -noconfig -nologo -utf8output -codepage:65001 -langversion:5 -r:System.dll -r:System.Core.dll "-out:$executable" $prepared 2>&1)
    $compileExit = $LASTEXITCODE
    $compiled | Set-Content -LiteralPath (Join-Path $directory 'compile.log') -Encoding utf8
    $testExit = $null
    $testOutput = @()
    $summary = $null
    if ($compileExit -eq 0) {
        if ($case.Name -eq 'spawn-candidate') {
            $testOutput = @(& $executable '--allocation' 2>&1)
            $testExit = $LASTEXITCODE
        } else {
            $testOutput = @(& $executable 2>&1)
            $testExit = $LASTEXITCODE
        }
        $testOutput | Set-Content -LiteralPath (Join-Path $directory 'execution.log') -Encoding utf8
        $summary = [regex]::Match(($testOutput -join "`n"), $case.Check + ' checks=(\d+) failures=(\d+)')
    }
    $accepted = $compileExit -eq 0 -and $testExit -eq $case.ExpectedExit -and $summary -and $summary.Success
    if ($accepted) {
        $failures = [int]$summary.Groups[2].Value
        $accepted = if ($case.ExpectedExit -eq 0) { $failures -eq 0 } else { $failures -gt 0 }
    }
    $results.Add([ordered]@{
        name=$case.Name; variant=$case.Variant; compileExit=$compileExit; testExit=$testExit
        expectedExit=$case.ExpectedExit; accepted=[bool]$accepted
        checks=$(if($summary -and $summary.Success){[int]$summary.Groups[1].Value}else{0})
        failures=$(if($summary -and $summary.Success){[int]$summary.Groups[2].Value}else{$null})
        nativeExecuted=$false; compiler=$compiler
        compileArguments=@('-noconfig','-nologo','-utf8output','-codepage:65001','-langversion:5','-r:System.dll','-r:System.Core.dll',"-out:$executable",$prepared)
        executable=$executable; output=$directory
    })
    $compiled | Write-Output
    $testOutput | Write-Output
    "BOUNDARY $($case.Name) accepted=$([bool]$accepted) compile=$compileExit exit=$testExit expected=$($case.ExpectedExit)"
}
[ordered]@{
    issue=596; baseline=$Baseline; candidate=(& git -C $root rev-parse HEAD)
    scope='actual extracted landing, terminal codec/consumer and queue argument model; not Unity or native gameplay'
    nativeExecuted=$false; windowUsed=$false; cases=@($results.ToArray())
} | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath (Join-Path $output 'clr-result.json') -Encoding utf8
if (@($results | Where-Object { -not $_.accepted }).Count) { exit 1 }
