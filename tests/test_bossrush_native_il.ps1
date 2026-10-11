param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required.' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$out = Join-Path $project ('build/bossrush-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$product = Join-Path $project 'build/EtgMultiplayerMod.dll'
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$test = Join-Path $PSScriptRoot 'BossRushNativeIlTests.cs'
$routes = Join-Path $project 'src/BossRushRoutes.cs'
$inputs = @($native, $product, $cecil, $test, $routes, $PSCommandPath) + @(Get-ChildItem -LiteralPath (Join-Path $project 'src') -Filter '*.cs' -File | ForEach-Object FullName)
$inputs = @($inputs | Sort-Object -Unique)
$manifest = @($inputs | ForEach-Object { [ordered]@{path=$_; sha256=(Get-FileHash -LiteralPath $_).Hash} })
Copy-Item -LiteralPath $cecil -Destination $out
$exe = Join-Path $out 'BossRushNativeIlTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-r:$cecil" "-out:$exe" $test $routes
if ($LASTEXITCODE -ne 0) { throw "Boss Rush native IL compile failed: $out" }
$log = @(& $exe $native $product 2>&1)
$code = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8NoBOM
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256) { throw "INPUT_CHANGED: $($entry.path)" }
}
[ordered]@{passed=($code -eq 0); nativeUnityExecution=$false; harmonyPatchExecution=$false; inputs=$manifest; output=$log} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8NoBOM
if ($code -ne 0) { throw "Boss Rush native IL failed: $out`n$($log -join "`n")" }
$hash = (Get-FileHash -LiteralPath $product).Hash
[ordered]@{
    candidateId=('bossrush-backend-' + $hash.Substring(0, 12)); productSha256=$hash; protocol=106; recovery=10
    inputs=@($manifest | ForEach-Object { [ordered]@{path=[IO.Path]::GetRelativePath($game, $_.path); sha256=$_.sha256} })
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'candidate.json') -Encoding utf8NoBOM
Write-Host ($log -join "`n")
Write-Host "BOSSRUSH-NATIVE-IL $out"
