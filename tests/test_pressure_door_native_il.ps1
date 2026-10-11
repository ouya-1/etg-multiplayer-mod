param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$out = Join-Path $project ('build\pressure-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$native = Join-Path $game 'EtG_Data\Managed\Assembly-CSharp.dll'
$product = Join-Path $project 'build\EtgMultiplayerMod.dll'
$cecil = Join-Path $game 'BepInEx\core\Mono.Cecil.dll'
$test = Join-Path $PSScriptRoot 'PressureDoorNativeIlTests.cs'
$inputs = @($native, $product, $cecil, $test, $PSCommandPath)
$hashes = @($inputs | ForEach-Object {
    [pscustomobject]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash }
})
Copy-Item -LiteralPath $cecil -Destination $out
$exe = Join-Path $out 'PressureDoorNativeIlTests.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -utf8output -langversion:5 "-r:$cecil" "-out:$exe" $test
if ($LASTEXITCODE -ne 0) { throw 'Native IL fixture compilation failed' }
$log = (& $exe $native $product $out 2>&1 | Out-String)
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
if ($exitCode -ne 0 -or $log -notmatch 'failures=0') { throw "Native IL checks failed: $out" }
Write-Host "PRESSURE-NATIVE-IL $out"
