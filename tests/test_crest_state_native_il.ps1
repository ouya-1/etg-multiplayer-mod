param([string]$ProductPath)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 is required.' }
$project = Split-Path $PSScriptRoot -Parent
$game = Split-Path $project -Parent
$out = Join-Path $project ('build/crest-state-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
if (-not $ProductPath) { $ProductPath = Join-Path $project 'build/EtgMultiplayerMod.dll' }
$ProductPath = [IO.Path]::GetFullPath($ProductPath)
if (-not (Test-Path -LiteralPath $ProductPath -PathType Leaf)) { throw "Product candidate missing: $ProductPath" }
$inputs = @((Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'),
    $ProductPath, (Join-Path $game 'BepInEx/core/Mono.Cecil.dll'),
    (Join-Path $PSScriptRoot 'CrestStateNativeIlTests.cs'), $PSCommandPath)
foreach ($input in $inputs) { Copy-Item -LiteralPath $input -Destination $out }
$inputs | ForEach-Object {
    $snapshot = Get-Item -LiteralPath (Join-Path $out (Split-Path $_ -Leaf))
    [ordered]@{ source=$_; name=$snapshot.Name; bytes=$snapshot.Length; sha256=(Get-FileHash -LiteralPath $snapshot.FullName).Hash }
} | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $out 'source-manifest.json') -Encoding utf8NoBOM
$exe = Join-Path $out 'tests.exe'
& (Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe') /nologo /utf8output /langversion:5 "/out:$exe" `
    ("/reference:" + (Join-Path $out 'Mono.Cecil.dll')) (Join-Path $out 'CrestStateNativeIlTests.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $out 'compile.log')
if ($LASTEXITCODE -ne 0) { throw "Crest state IL harness compilation failed: $out" }
$output = @(& $exe (Join-Path $out 'Assembly-CSharp.dll') (Join-Path $out 'EtgMultiplayerMod.dll') (Join-Path $out 'contracts.il') 2>&1)
$exit = $LASTEXITCODE
[ordered]@{ passed=$exit -eq 0; exitCode=$exit; nativeUnityExecution=$false; output=$output; evidence=$out } |
    ConvertTo-Json -Depth 4 | Tee-Object -FilePath (Join-Path $out 'result.json')
if ($exit -ne 0) { throw "Crest state native IL contract failed: $out" }
