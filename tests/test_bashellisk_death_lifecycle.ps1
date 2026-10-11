$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build\bashellisk-death-lifecycle-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$paths = @('src\EtgMultiplayerBashelliskDeathTransport.cs','src\EtgMultiplayerBashelliskDeathWire.cs',
    'src\EtgMultiplayerBashelliskDeathResources.cs','src\EtgMultiplayerBashelliskDeathVisual.cs',
    'src\EtgMultiplayerBashelliskDeathMaterials.cs','tests\BashelliskDeathMaterialStubs.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs','src\EtgMultiplayerReliableStream.cs',
    'tests\BashelliskDeathResourcesTests.cs','tests\BashelliskDeathLifecycleTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $root $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 -main:EtgMultiplayer.EtgMultiplayerPlugin "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk lifecycle compile failed' }
& $exe | Tee-Object -FilePath (Join-Path $out 'output.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk lifecycle test failed' }
"EVIDENCE $out"
