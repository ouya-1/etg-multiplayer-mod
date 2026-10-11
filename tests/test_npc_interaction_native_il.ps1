param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$game = Split-Path -Parent $project
$out = Join-Path $project ('build/npc-native-il-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $out
$native = Join-Path $game 'EtG_Data/Managed/Assembly-CSharp.dll'
$product = Join-Path $project 'build/EtgMultiplayerMod.dll'
$cecil = Join-Path $game 'BepInEx/core/Mono.Cecil.dll'
$test = Join-Path $PSScriptRoot 'NpcInteractionNativeIlTests.cs'
$playMaker = Join-Path $game 'EtG_Data/Managed/PlayMaker.dll'
$protocol = Join-Path $project 'src/EtgMultiplayerProtocol.cs'
$inputs = @($native, $product, $cecil, $test, $PSCommandPath, $playMaker, $protocol)
$hashes = @($inputs | ForEach-Object {
    [pscustomobject]@{ path = $_; sha256 = (Get-FileHash -LiteralPath $_).Hash }
})
Copy-Item -LiteralPath $cecil -Destination $out
$exe = Join-Path $out 'NpcInteractionNativeIlTests.exe'
& "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 "-r:$cecil" "-out:$exe" $test
if ($LASTEXITCODE -ne 0) { throw 'NPC native IL fixture compilation failed' }
$revision = [regex]::Match([IO.File]::ReadAllText($protocol), 'public const byte Revision = (\d+);').Groups[1].Value
if (-not $revision) { throw 'Missing current protocol revision' }
$log = (& $exe $native $product $playMaker $revision 2>&1 | Out-String)
$exitCode = $LASTEXITCODE
$log | Set-Content -LiteralPath (Join-Path $out 'test.log') -Encoding utf8
foreach ($entry in $hashes) {
    if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256) { throw "Input changed: $($entry.path)" }
}
[pscustomobject]@{
    exitCode = $exitCode
    nativeUnityExecution = $false
    harmonyPatchExecution = $false
    inputsUnchanged = $true
    inputs = $hashes
} | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host $log
if ($exitCode -ne 0 -or $log -notmatch 'failures=0') { throw "NPC native IL checks failed: $out" }
Write-Host "NPC-NATIVE-IL $out"
