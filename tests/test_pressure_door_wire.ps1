param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }

function Resolve-EtgmSrc([string]$fileName) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot '../src') -Recurse -File -Force -Filter $fileName)
    if ($files.Count -ne 1) { throw "Expected one $fileName in src, found $($files.Count)" }
    $files[0].FullName
}

$project = Split-Path -Parent $PSScriptRoot
$out = Join-Path $project ('build\pressure-door-wire-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$protocolSource = Resolve-EtgmSrc 'EtgMultiplayerProtocol.cs'
$revision = [regex]::Match([IO.File]::ReadAllText($protocolSource), 'public const byte Revision = (\d+);')
if (-not $revision.Success -or -not ([IO.File]::ReadAllText((Join-Path $PSScriptRoot 'PressureDoorWireTests.cs')).Contains('const byte Protocol = ' + $revision.Groups[1].Value + ';'))) {
    throw 'Pressure-door wire fixture revision differs from current product'
}
$sources = @(
    (Resolve-EtgmSrc 'EtgMultiplayerPressureDoorWire.cs'),
    (Join-Path $PSScriptRoot 'PressureDoorWireTests.cs')
)
$hashes = @((@($sources) + @($PSCommandPath, $protocolSource)) | ForEach-Object {
    [pscustomobject]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash }
})
$exe = Join-Path $out 'PressureDoorWireTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-out:$exe" @sources
if ($LASTEXITCODE -ne 0) { throw "Pressure door wire compilation failed: $out" }
$log = (& $exe 2>&1 | Out-String)
$exitCode = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
foreach ($entry in $hashes) {
    if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256) { throw "Input changed: $($entry.path)" }
}
[pscustomobject]@{
    exitCode = $exitCode
    nativeUnityExecution = $false
    inputsUnchanged = $true
    inputs = $hashes
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host $log
if ($exitCode -ne 0 -or $log -notmatch 'failures=0') { throw "Pressure door wire checks failed: $out" }
Write-Host "PRESSURE-DOOR-WIRE $out"
