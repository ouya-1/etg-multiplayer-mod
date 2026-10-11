$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$output = Join-Path $project ('build\background-desktop-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $output
foreach ($name in 'ProbeBackgroundDesktop.cs','ProbeBackgroundDesktopTests.cs','test_probe_background_desktop.ps1') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $name) -Destination $output
}
$sources = @('ProbeBackgroundDesktop.cs','ProbeBackgroundDesktopTests.cs') | ForEach-Object { Join-Path $output $_ }
$exe = Join-Path $output 'BackgroundDesktopTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -target:exe "-out:$exe" -r:System.Windows.Forms.dll @sources
if ($LASTEXITCODE -ne 0) { throw 'Background desktop fixture compile failed' }
& $exe $output 2>&1 | Tee-Object -FilePath (Join-Path $output 'test.log')
if ($LASTEXITCODE -ne 0) { throw "Background desktop fixture failed: $output" }
Get-ChildItem -LiteralPath $output -File | Get-FileHash |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $output 'hashes.json') -Encoding UTF8
"EVIDENCE=$output"
