param([Parameter(Mandatory = $true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $output.StartsWith([IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a dedicated build subdirectory' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$executable = Join-Path $output 'PastSceneVisualTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$executable" `
    (Join-Path $project 'src/EtgMultiplayerPastSceneVisual.cs') `
    (Join-Path $project 'src/EtgMultiplayerSceneAssetCache.cs') `
    (Join-Path $project 'src/EtgMultiplayerPastSceneWire.cs') `
    (Join-Path $project 'src/EtgMultiplayerProtocol.cs') `
    (Join-Path $project 'src/EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'PastSceneVisualTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Past scene visual compilation failed' }
& $executable
if ($LASTEXITCODE -ne 0) { throw 'Past scene visual tests failed' }
