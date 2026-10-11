param([string]$Dll = '')
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (-not $Dll) { $Dll = Join-Path $project 'build/EtgMultiplayerMod.dll' }
$run = Join-Path $project ('build/gull-outro-ingress-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $run
$paths = @($Dll, (Join-Path $game 'BepInEx/core/Mono.Cecil.dll'),
    (Join-Path $PSScriptRoot 'GullOutroIngressTests.cs'), $PSCommandPath,
    (Join-Path $project 'src/EtgMultiplayerWorld.cs'), (Join-Path $project 'src/EtgMultiplayerProtocol.cs'))
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $run (Split-Path -Leaf $path)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [ordered]@{source=$path; snapshot=$snapshot; sha256=(Get-FileHash -LiteralPath $snapshot).Hash}
}
# The executable resolves native type metadata but never creates a plugin or calls Unity.
$dependencies = foreach ($folder in @('EtG_Data/Managed', 'BepInEx/core')) {
    Get-ChildItem -LiteralPath (Join-Path $game $folder) -Filter '*.dll' | ForEach-Object {
        [ordered]@{source=$_.FullName; sha256=(Get-FileHash -LiteralPath $_.FullName).Hash}
    }
}
@{inputs=$manifest; metadataDependencies=$dependencies} | ConvertTo-Json -Depth 5 |
    Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$exe = Join-Path $run 'tests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" /nologo /utf8output /langversion:5 `
    "/out:$exe" "/reference:$run/Mono.Cecil.dll" (Join-Path $run 'GullOutroIngressTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Ingress harness compilation failed: $run" }
$product = Join-Path $run (Split-Path -Leaf $Dll)
$baseline = @(& $exe test $product $game 2>&1)
$exit = $LASTEXITCODE
$baseline | Set-Content -LiteralPath (Join-Path $run 'baseline.log')
$mutations = @()
if ($exit -eq 0) {
    foreach ($mutation in @(
        @{name='missing-whitelist'; expected='FAIL Gull world whitelist admits B7'},
        @{name='skip-inner-validation'; expected='FAIL invalid inner sequence rejected through envelope'}
    )) {
        $directory = Join-Path $run $mutation.name
        $null = New-Item -ItemType Directory -Path $directory
        $mutant = Join-Path $directory (Split-Path -Leaf $Dll)
        & $exe mutate $product $mutant $mutation.name
        if ($LASTEXITCODE -ne 0) { throw "Ingress IL mutation failed: $($mutation.name)" }
        $output = @(& $exe test $mutant $game 2>&1)
        $mutationExit = $LASTEXITCODE
        $output | Set-Content -LiteralPath (Join-Path $directory 'test.log')
        if ($mutationExit -ne 1 -or -not ($output -contains $mutation.expected)) {
            throw "Ingress IL mutant not caught by expected assertion: $($mutation.name)"
        }
        $mutations += @{name=$mutation.name; kind='compiled-product-il'; completed=$true; expected=$mutation.expected; caught=$true}
    }
}
@{pass=$exit -eq 0; exitCode=$exit; baseline=$baseline; mutations=$mutations;
    productHash=(Get-FileHash -LiteralPath $product).Hash; nativeUnityExecution=$false;
    note='Actual compiled encoder, envelope codec and ingress predicates; no gameplay or pixel acceptance.'} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
$baseline
if ($exit -ne 0) { throw "Gull ingress failed: $run" }
Write-Output "GULL-INGRESS PASS: $run"
