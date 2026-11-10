#requires -Version 7.0
param([Parameter(Mandatory = $true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$run = [IO.Path]::GetFullPath($OutputDirectory)
$temp = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not $run.StartsWith($temp, [StringComparison]::OrdinalIgnoreCase)) { throw 'Use a private TEMP output directory' }
if (Test-Path -LiteralPath $run) { throw 'Output directory must be new' }
$null = New-Item -ItemType Directory -Path $run
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$common = @('src\EtgMultiplayerStatusCrystals.cs', 'src\EtgMultiplayerStatusCrystalsWire.cs',
    'src\EtgMultiplayerProtocol.cs', 'src\EtgMultiplayerReliableStream.cs') |
    ForEach-Object { Join-Path $project $_ }
$fixture = @('StatusCrystalsEngineStubs.cs', 'StatusCrystalsProductTests.cs') |
    ForEach-Object { Join-Path $PSScriptRoot $_ }
$executable = Join-Path $run 'StatusCrystalsProductTests.exe'
$compileOutput = & $compiler -nologo -noconfig -r:System.dll -r:System.Core.dll -codepage:65001 -langversion:5 -target:exe "-out:$executable" $common $fixture 2>&1
$compileExit = $LASTEXITCODE
$compileOutput | Set-Content -LiteralPath (Join-Path $run 'product-compile.log') -Encoding utf8
if ($compileExit -ne 0) { $compileOutput | Write-Output; throw 'Offline product-source fixture compilation failed' }
$testOutput = & $executable 2>&1
$testExit = $LASTEXITCODE
$testOutput | Tee-Object -FilePath (Join-Path $run 'product-test.log')
if ($testExit -ne 0) { throw 'Offline product-source behavior test failed' }
$managed = Join-Path $game 'EtG_Data\Managed'
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
$references += '-r:' + (Join-Path $game 'BepInEx\core\0Harmony.dll')
$apiDll = Join-Path $run 'StatusCrystalsApiBindings.dll'
$apiOutput = & $compiler -nologo -noconfig -nostdlib+ -codepage:65001 -langversion:5 -target:library "-out:$apiDll" `
    $common (Join-Path $PSScriptRoot 'StatusCrystalsApiBindings.cs') $references 2>&1
$apiExit = $LASTEXITCODE
$apiOutput | Set-Content -LiteralPath (Join-Path $run 'api-compile.log') -Encoding utf8
if ($apiExit -ne 0) { $apiOutput | Write-Output; throw 'Focused real-API symbol compilation failed' }
Add-Type -LiteralPath (Join-Path $game 'BepInEx\core\Mono.Cecil.dll')
$assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Join-Path $managed 'Assembly-CSharp.dll'))
$ilChecks = 0
foreach ($name in @('GameActorFreezeEffect', 'GameActorCheeseEffect')) {
    $type = $assembly.MainModule.Types | Where-Object Name -eq $name
    $tick = $type.Methods | Where-Object Name -eq 'EffectTick'
    $spawnSites = @($tick.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -eq 'SpawnManager' `
            -and $_.Operand.Name -eq 'SpawnVFX' -and $_.Operand.Parameters.Count -eq 4
    })
    if ($spawnSites.Count -ne 1 -or $tick.Parameters.Count -ne 2 `
        -or $tick.Parameters[0].ParameterType.Name -ne 'GameActor' `
        -or $tick.Parameters[1].ParameterType.Name -ne 'RuntimeGameActorEffectData') {
        throw "Native crystal birth signature mismatch: $name"
    }
    $destroy = $type.Methods | Where-Object Name -eq 'DestroyCrystals'
    $trigger = @($destroy.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.DeclaringType.Name -eq 'DebrisObject' `
            -and $_.Operand.Name -eq 'Trigger'
    })
    $clear = @($destroy.Body.Instructions | Where-Object {
        $_.Operand -is [Mono.Cecil.MethodReference] -and $_.Operand.Name -eq 'Clear'
    })
    if ($trigger.Count -ne 1 -or $clear.Count -ne 1 -or $trigger[0].Offset -ge $clear[0].Offset `
        -or $destroy.Parameters[0].ParameterType.Name -ne 'RuntimeGameActorEffectData') {
        throw "Native crystal detach signature mismatch: $name"
    }
    $ilChecks += 2
}
$assembly.Dispose()
[ordered]@{ productSourceTests = @($testOutput | ForEach-Object { [string]$_ }); productCompileExit = $compileExit;
    productTestExit = $testExit; focusedApiCompileExit = $apiExit; nativeIlReadChecks = $ilChecks;
    fullCandidateBuild = $false; gameMethodExecution = $false; nativeVerification = $false;
    cleanup = 'Retained this round private offline outputs; no historical cleanup attempted' } |
    ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "STATUS_CRYSTALS_API_COMPILE exit=$apiExit executed=false"
Write-Output "STATUS_CRYSTALS_NATIVE_IL checks=$ilChecks readOnly=true"
Write-Output "OUTPUT_DIRECTORY=$run"
