param(
    [string]$SourceDirectory = '',
    [string]$NativeAssembly = '',
    [string]$CecilAssembly = '',
    [string]$OutputDirectory = '',
    [string]$ResultPath = '',
    [switch]$CompileOnly
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7 -or $PSEdition -ne 'Core') {
    throw 'PowerShell 7 Core is required.'
}

$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
if (!$SourceDirectory) { $SourceDirectory = Join-Path $project 'src' }
$SourceDirectory = (Resolve-Path -LiteralPath $SourceDirectory).Path
if (!$NativeAssembly) { $NativeAssembly = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll' }
if (!$CecilAssembly) { $CecilAssembly = Join-Path $game 'BepInEx\core\Mono.Cecil.dll' }
$NativeAssembly = (Resolve-Path -LiteralPath $NativeAssembly).Path
$CecilAssembly = (Resolve-Path -LiteralPath $CecilAssembly).Path

$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) { throw "csc.exe not found: $compiler" }
$framework = Split-Path -Parent $compiler
$system = Join-Path $framework 'System.dll'
$systemCore = Join-Path $framework 'System.Core.dll'

$nativeTest = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryNativeIlTests.cs'
$runtimeTest = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryTests.cs'
$fakes = Join-Path $PSScriptRoot 'PaydayDrillRoomRuntimeGeometryFakes.cs'
$productNames = @('EtgMultiplayerDrillRooms.cs', 'EtgMultiplayerDrillRoomWire.cs')
$product = @($productNames | ForEach-Object { Join-Path $SourceDirectory $_ })
foreach ($path in @($nativeTest, $runtimeTest, $fakes) + $product) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing test or product input: $path" }
}

$scratchRoot = [IO.Path]::GetFullPath((Join-Path $project 'build'))
if (!$OutputDirectory) {
    $OutputDirectory = Join-Path $scratchRoot ('probe-476-drill-geometry-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff') + '-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
}
$output = [IO.Path]::GetFullPath($OutputDirectory)
$allowed = $scratchRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
if (!$output.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
    throw "Output must be a fresh child of $scratchRoot"
}
if (Test-Path -LiteralPath $output) { throw "Output already exists: $output" }

function Assert-NoReparse([string]$path, [string]$stop) {
    $current = [IO.Path]::GetFullPath($path)
    $stop = [IO.Path]::GetFullPath($stop)
    while ($current.StartsWith($stop, [StringComparison]::OrdinalIgnoreCase)) {
        if (Test-Path -LiteralPath $current) {
            $item = Get-Item -LiteralPath $current -Force
            if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw "Reparse point in scratch path: $current"
            }
        }
        if ($current.Equals($stop, [StringComparison]::OrdinalIgnoreCase)) { break }
        $current = Split-Path -Parent $current
    }
}

$result = [ordered]@{
    issue = 476
    scope = 'CLR_FAKE_RUNTIME_AND_READ_ONLY_NATIVE_METADATA'
    sourceDirectory = $SourceDirectory
    sourceFiles = $product
    nativeAssembly = $NativeAssembly
    cecilAssembly = $CecilAssembly
    scratch = $output
    owner = $null
    compileOnly = [bool]$CompileOnly
    nativeCompileExit = $null
    runtimeCompileExit = $null
    nativeExit = $null
    runtimeExit = $null
    cleanup = 'not-started'
    nativeUnityExecution = $false
    gameAssemblyLoad = $false
}

$exit = 1
try {
    if (!(Test-Path -LiteralPath $scratchRoot)) { $null = New-Item -ItemType Directory -Path $scratchRoot }
    Assert-NoReparse $scratchRoot $project
    $null = New-Item -ItemType Directory -Path $output
    Assert-NoReparse $output $scratchRoot
    $result.owner = (Get-Acl -LiteralPath $output).Owner

    $nativeExe = Join-Path $output 'PaydayDrillRoomRuntimeGeometryNativeIlTests.exe'
    $nativeArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', "-out:$nativeExe", "-r:$system", "-r:$systemCore",
        "-r:$($CecilAssembly)", $nativeTest)
    $nativeCompile = @(& $compiler @nativeArgs 2>&1 | ForEach-Object { "$_" })
    $result.nativeCompileExit = $LASTEXITCODE
    $nativeCompile | Set-Content -LiteralPath (Join-Path $output 'native-compile.log') -Encoding utf8
    if ($nativeCompile.Count -gt 0) { $nativeCompile | Write-Output }
    if ($result.nativeCompileExit -ne 0) { throw "Native metadata test compile failed: $($result.nativeCompileExit)" }

    $runtimeExe = Join-Path $output 'PaydayDrillRoomRuntimeGeometryTests.exe'
    $runtimeSources = $product + @($fakes, $runtimeTest)
    $runtimeArgs = @('-nologo', '-noconfig', '-utf8output', '-codepage:65001', '-langversion:5',
        '-target:exe', "-out:$runtimeExe", "-r:$system", "-r:$systemCore") + $runtimeSources
    $runtimeCompile = @(& $compiler @runtimeArgs 2>&1 | ForEach-Object { "$_" })
    $result.runtimeCompileExit = $LASTEXITCODE
    $runtimeCompile | Set-Content -LiteralPath (Join-Path $output 'runtime-compile.log') -Encoding utf8
    if ($runtimeCompile.Count -gt 0) { $runtimeCompile | Write-Output }
    if ($result.runtimeCompileExit -ne 0) { throw "Runtime geometry test compile failed: $($result.runtimeCompileExit)" }

    if (!$CompileOnly) {
        $nativeRun = @(& $nativeExe $NativeAssembly 2>&1 | ForEach-Object { "$_" })
        $result.nativeExit = $LASTEXITCODE
        $nativeRun | Set-Content -LiteralPath (Join-Path $output 'native.log') -Encoding utf8
        $nativeRun | Write-Output
        if ($result.nativeExit -ne 0) { throw "Native metadata test failed: $($result.nativeExit)" }

        $runtimeRun = @(& $runtimeExe $SourceDirectory 2>&1 | ForEach-Object { "$_" })
        $result.runtimeExit = $LASTEXITCODE
        $runtimeRun | Set-Content -LiteralPath (Join-Path $output 'runtime.log') -Encoding utf8
        $runtimeRun | Write-Output
        if ($result.runtimeExit -ne 0) { throw "Runtime geometry test failed: $($result.runtimeExit)" }
    }
    $exit = 0
}
catch {
    $result.error = $_.Exception.Message
    Write-Output ("ERROR " + $_.Exception.Message)
}
finally {
    if ($ResultPath) {
        $ResultPath = [IO.Path]::GetFullPath($ResultPath)
        if ($ResultPath.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
            throw 'ResultPath must be outside the runner scratch root'
        }
        if (Test-Path -LiteralPath $ResultPath) { throw "Result already exists: $ResultPath" }
        $parent = Split-Path -Parent $ResultPath
        if ($parent -and !(Test-Path -LiteralPath $parent)) { $null = New-Item -ItemType Directory -Path $parent }
        $result | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ResultPath -Encoding utf8
    }

    if (Test-Path -LiteralPath $output) {
        $current = [IO.Path]::GetFullPath($output)
        if (!$current.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing cleanup outside scratch root: $current"
        }
        Assert-NoReparse $current $scratchRoot
        foreach ($file in Get-ChildItem -LiteralPath $current -File -Recurse) {
            $handle = [IO.File]::Open($file.FullName, [IO.FileMode]::Open,
                [IO.FileAccess]::Read, [IO.FileShare]::None)
            $handle.Dispose()
        }
        Remove-Item -LiteralPath $current -Recurse -Force
        $result.cleanup = 'removed'
    }
}

if ($ResultPath -and (Test-Path -LiteralPath $ResultPath)) {
    $persisted = Get-Content -LiteralPath $ResultPath -Raw | ConvertFrom-Json
    $persisted.cleanup = $result.cleanup
    $persisted | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $ResultPath -Encoding utf8
}

"DRILL-RUNTIME-GEOMETRY exit=$exit compileOnly=$([bool]$CompileOnly) scratch=$output cleanup=$($result.cleanup)"
exit $exit
