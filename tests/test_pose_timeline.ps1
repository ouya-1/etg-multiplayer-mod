$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\pose-timeline-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$sources = @(
    (Join-Path $project 'src\EtgMultiplayerProtocol.cs'),
    (Join-Path $project 'src\EtgMultiplayerReliableStream.cs'),
    (Join-Path $project 'src\EtgMultiplayerSampleHistory.cs'),
    (Join-Path $PSScriptRoot 'PoseTimelineReplay.cs')
)
@($sources + @($PSCommandPath)) | ForEach-Object { Get-FileHash -LiteralPath $_ -Algorithm SHA256 } |
    Export-Csv -LiteralPath (Join-Path $out 'inputs.csv') -NoTypeInformation -Encoding UTF8
$frozen = foreach ($source in $sources) {
    $destination = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $destination
    $destination
}
$exe = Join-Path $out 'PoseTimelineReplay.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -codepage:65001 "-out:$exe" @frozen 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'compile.log') | Write-Host
if ($LASTEXITCODE -ne 0) { throw "Timeline compile failed: $out" }
& $exe $out | Tee-Object -FilePath (Join-Path $out 'result.log') | Write-Host
if ($LASTEXITCODE -ne 0) { throw "Timeline replay failed: $out" }
Write-Output "POSE_TIMELINE_OUTPUT $out"
