param([string]$OutputDirectory)
if (!$OutputDirectory -and $env:ETGM_TEST_TEMP_OUTPUT -eq '1') { $OutputDirectory = Join-Path ([IO.Path]::GetTempPath()) ('past-scene-' + [Guid]::NewGuid().ToString('N')) }
function Resolve-EtgmSrc([string]$root, [string]$fileName) {
    $dir = Join-Path $root 'src'
    $files = @(Get-ChildItem -LiteralPath $dir -Recurse -File -Filter $fileName -ErrorAction Stop |
        Where-Object { $_.Name -eq $fileName })
    if ($files.Count -ne 1) { throw "Expected one $fileName under $dir, found $($files.Count)" }
    return $files[0].FullName
}

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../../../..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
if ($env:ETGM_TEST_TEMP_OUTPUT -eq '1') { if ([IO.Path]::GetDirectoryName($output) -cne [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') -or (Test-Path -LiteralPath $output)) { throw 'Output must be a fresh TEMP child' } } elseif (-not $output.StartsWith([IO.Path]::GetFullPath((Join-Path $project 'build')) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be a dedicated build subdirectory' }
New-Item -ItemType Directory -Path $output -Force | Out-Null
$executable = Join-Path $output 'PastSceneWireTests.exe'
& 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' -nologo -codepage:65001 -langversion:5 "-out:$executable" `
    (Resolve-EtgmSrc $project 'EtgMultiplayerPastSceneWire.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerProtocol.cs') `
    (Resolve-EtgmSrc $project 'EtgMultiplayerReliableStream.cs') `
    (Join-Path $PSScriptRoot 'PastSceneWireTests.cs')
if ($LASTEXITCODE -ne 0) { throw 'Past scene wire compilation failed' }
& $executable
if ($LASTEXITCODE -ne 0) { throw 'Past scene wire tests failed' }
