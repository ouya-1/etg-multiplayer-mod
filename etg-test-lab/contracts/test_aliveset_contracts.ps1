param([string]$OutputDirectory = '')

# Offline gate for the enemy alive-set convergence (plan V-6 / user ruling #7):
# compile the shipped Unity-free decision core together with its cases and run the
# decision table off-line, the same way test_r4_contracts.ps1 compiles the goop
# contract.  Nothing here touches the product binary, the deployed plugin or a save.
function Resolve-EtgmSrc([string]$Root, [string]$FileName) {
    $dir = Join-Path $Root 'src'
    $hits = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $FileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $FileName })
    if ($hits.Count -ne 1) { throw "Expected one $FileName under $dir, found $($hits.Count)" }
    return $hits[0].FullName
}

$ErrorActionPreference = 'Stop'
$project = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
# Offline children use their own fresh per-process TEMP; never write into the worktree.
$parent = if ($env:ETGM_TEST_TEMP_OUTPUT -ceq '1') { [IO.Path]::GetTempPath() } else { Join-Path $project 'build' }
if (-not $OutputDirectory) {
    $OutputDirectory = Join-Path $parent ('probe-aliveset-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
}
$out = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = [IO.Path]::GetFullPath($parent).TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (-not $out.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be under the selected scratch parent' }
if (Test-Path -LiteralPath $out) { throw "Attempt exists, preserved: $out" }
$null = New-Item -ItemType Directory -Path $out

$sources = @(
    (Resolve-EtgmSrc $project 'EtgMultiplayerEnemyScope.cs'),
    (Join-Path $PSScriptRoot 'AliveSetContractCases.cs'),
    (Join-Path $PSScriptRoot 'AliveSetFrameworkMain.cs')
)
foreach ($source in $sources) { Copy-Item -LiteralPath $source -Destination $out }

$dll = Join-Path $out 'AliveSetContracts.exe'
$frozenSources = @($sources | ForEach-Object { Join-Path $out (Split-Path -Leaf $_) })
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw "csc.exe not found: $compiler" }
$compileLog = & $compiler -nologo -langversion:5 -codepage:65001 -target:exe -main:AliveSetFrameworkMain "-out:$dll" @frozenSources 2>&1
$compileLog | Out-File -LiteralPath (Join-Path $out 'compile.log') -Encoding UTF8
if ($LASTEXITCODE -ne 0) { throw "alive-set contract compile failed: $out`n$compileLog" }
# Run these unchanged cases on the pinned desktop CLR rather than loading the
# framework assembly into pwsh's CoreCLR. No execution policy changes or SDK needed.
& $dll $out
if ($LASTEXITCODE -ne 0) { throw "alive-set .NET Framework cases failed ($LASTEXITCODE)" }
