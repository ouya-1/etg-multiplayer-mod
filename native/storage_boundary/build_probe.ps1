$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required; no fallback.' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$out = Join-Path $project ('build/native-storage-boundary-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if ($LASTEXITCODE -ne 0 -or -not $vs) { throw 'Native boundary probe requires installed MSVC build tools.' }
$version = [IO.File]::ReadAllText((Join-Path $vs 'VC\Auxiliary\Build\Microsoft.VCToolsVersion.default.txt')).Trim()
$vc = Join-Path $vs "VC\Tools\MSVC\$version"
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10"
$sdkVersion = '10.0.26100.0'
$null = New-Item -ItemType Directory -Path $out
$source = Join-Path $PSScriptRoot 'NativeStorageBoundaryProbe.cpp'
$snapshot = Join-Path $out 'NativeStorageBoundaryProbe.cpp'
$sourceHash = (Get-FileHash -LiteralPath $source).Hash
Copy-Item -LiteralPath $source -Destination $snapshot
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'build_probe.ps1')
if ((Get-FileHash -LiteralPath $snapshot).Hash -ne $sourceHash) { throw 'SOURCE_SNAPSHOT_CHANGED' }
$oldInclude = $env:INCLUDE
$oldLib = $env:LIB
$passed = $false
try {
    $env:INCLUDE = (@("$vc\include") + @('ucrt','shared','um' | ForEach-Object { "$sdk\Include\$sdkVersion\$_" })) -join ';'
    $env:LIB = @("$vc\lib\x64", "$sdk\Lib\$sdkVersion\um\x64", "$sdk\Lib\$sdkVersion\ucrt\x64") -join ';'
    & "$vc\bin\Hostx64\x64\cl.exe" /nologo /std:c++17 /EHsc /MT /O2 /W4 /DUNICODE /D_UNICODE `
        "/Fo$out\NativeStorageBoundaryProbe.obj" $snapshot /link "/OUT:$out\NativeStorageBoundaryProbe.exe" *> (Join-Path $out 'compile.log')
    if ($LASTEXITCODE -ne 0) { throw "NATIVE_BOUNDARY_COMPILE_FAILED: $out/compile.log" }
    if ((Get-FileHash -LiteralPath $source).Hash -ne $sourceHash) { throw 'SOURCE_CHANGED_DURING_BUILD' }
    $passed = $true
} finally {
    $env:INCLUDE = $oldInclude
    $env:LIB = $oldLib
    [ordered]@{
        status = $(if ($passed) { 'COMPILED_NOT_EXECUTED' } else { 'FAIL' })
        sourceSha256 = $sourceHash
        compilerVersion = $version
        sdkVersion = $sdkVersion
        productSha256 = $(if ($passed) { (Get-FileHash -LiteralPath (Join-Path $out 'NativeStorageBoundaryProbe.exe')).Hash } else { $null })
        nativeProbeExecuted = $false
        nativeUnityExecution = $false
        liveAuthorization = $false
        deployed = $false
    } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'build-result.json') -Encoding utf8NoBOM
    Write-Output "NATIVE_BOUNDARY_BUILD=$out/build-result.json"
}
