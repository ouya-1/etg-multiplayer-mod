param([Parameter(Mandatory)][string]$Source, [Parameter(Mandatory)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$vswhere = "${env:ProgramFiles(x86)}\Microsoft Visual Studio\Installer\vswhere.exe"
$vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
if (-not $vs) { throw 'Window capture requires installed MSVC build tools.' }
$version = [IO.File]::ReadAllText((Join-Path $vs 'VC\Auxiliary\Build\Microsoft.VCToolsVersion.default.txt')).Trim()
$vc = Join-Path $vs "VC\Tools\MSVC\$version"
$sdk = "${env:ProgramFiles(x86)}\Windows Kits\10"
$sdkVersion = '10.0.26100.0'
$includes = @("$vc\include") + @('ucrt','shared','um','winrt','cppwinrt' | ForEach-Object { "$sdk\Include\$sdkVersion\$_" })
$libs = @("$vc\lib\x64", "$sdk\Lib\$sdkVersion\um\x64", "$sdk\Lib\$sdkVersion\ucrt\x64")
$out = (Resolve-Path -LiteralPath $OutputDirectory).Path
$oldInclude = $env:INCLUDE
$oldLib = $env:LIB
try {
    $env:INCLUDE = $includes -join ';'
    $env:LIB = $libs -join ';'
    & "$vc\bin\Hostx64\x64\cl.exe" /nologo /std:c++17 /EHsc /MD /O2 /LD /DUNICODE /D_UNICODE `
        "/Fo$out\ProbeWindowCapture.obj" $Source /link "/OUT:$out\ProbeWindowCapture.dll" `
        "/IMPLIB:$out\ProbeWindowCapture.lib" d3d11.lib dxgi.lib dwmapi.lib windowsapp.lib windowscodecs.lib ole32.lib user32.lib
    if ($LASTEXITCODE -ne 0) { throw 'Native window capture compile failed.' }
} finally {
    $env:INCLUDE = $oldInclude
    $env:LIB = $oldLib
}
