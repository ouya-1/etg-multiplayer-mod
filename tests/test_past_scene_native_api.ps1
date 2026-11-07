param(
    [Parameter(Mandatory = $true)][string]$GameDirectory,
    [Parameter(Mandatory = $true)][string]$OutputDirectory
)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $output.StartsWith([IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a dedicated build subdirectory' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$cecil = Join-Path $GameDirectory 'BepInEx/core/Mono.Cecil.dll'
$assembly = Join-Path $GameDirectory 'EtG_Data/Managed/Assembly-CSharp.dll'
$executable = Join-Path $output 'PastSceneNativeApiTests.exe'
Copy-Item -LiteralPath $cecil -Destination (Join-Path $output 'Mono.Cecil.dll')
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$executable" `
    "-r:$cecil" (Join-Path $PSScriptRoot 'PastSceneNativeApiTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Past scene API tests compilation failed' }
& $executable $assembly
if ($LASTEXITCODE -ne 0) { throw 'Past scene native API checks failed' }
