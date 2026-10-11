param()
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$core = Join-Path (Split-Path -Parent $project) 'BepInEx/core'
$out = Join-Path $project ('build/npc-reward-origin-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path (Join-Path $out 'inputs')
$inputs = @(
    (Join-Path $project 'src/EtgMultiplayerNpcRewardOrigin.cs'),
    (Join-Path $PSScriptRoot 'NpcRewardOriginTests.cs'), $PSCommandPath
) + @(Get-ChildItem -LiteralPath $core -Filter '*.dll' -File | ForEach-Object FullName)
$manifest = @($inputs | ForEach-Object {
    $copy = Join-Path $out ('inputs/' + (Split-Path -Leaf $_))
    Copy-Item -LiteralPath $_ -Destination $copy
    [pscustomobject]@{path=$_; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash}
})
Get-ChildItem -LiteralPath $core -Filter '*.dll' -File | Copy-Item -Destination $out
$source = Get-Content -LiteralPath (Join-Path $out 'inputs/EtgMultiplayerNpcRewardOrigin.cs') -Raw
function Run-Case([string]$name, [string]$text) {
    $cs = Join-Path $out "$name.cs"
    $text | Set-Content -LiteralPath $cs -Encoding utf8
    $exe = Join-Path $out "$name.exe"
    $compile = & "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe" -nologo -utf8output -langversion:5 -optimize- `
        "-r:$out/0Harmony.dll" "-out:$exe" $cs (Join-Path $out 'inputs/NpcRewardOriginTests.cs') 2>&1 | Out-String
    $compile | Set-Content -LiteralPath (Join-Path $out "$name-compile.log") -Encoding utf8
    if ($LASTEXITCODE -ne 0) { throw "NPC_ORIGIN_COMPILE_FAILED: $name $out`n$compile" }
    $log = & $exe 2>&1 | Out-String
    $code = $LASTEXITCODE
    $log | Set-Content -LiteralPath (Join-Path $out "$name.log") -Encoding utf8
    [pscustomobject]@{name=$name; exitCode=$code; log=$log}
}
$baseline = Run-Case 'baseline' $source
Write-Host $baseline.log
if ($baseline.exitCode -ne 0 -or $baseline.log -notmatch 'NPC-ORIGIN checks=(\d+) failures=0') {
    throw "NPC_ORIGIN_BASELINE_FAILED: $out"
}
$count = [int]$Matches[1]
$mutations = @(
    @{name='nested-inherits'; before='npcSpawnPending = null;'; after='npcSpawnPending = frame.origin;'},
    @{name='no-finalizer-unwind'; before='npcSpawnFrame = frame.previous;'; after='npcSpawnFrame = frame;'},
    @{name='no-pre-drop-marker'; before='origin.plugin.ObserveNpcRewardClone(origin, item);'; after='GC.KeepAlive(item);'},
    @{name='no-epoch-check'; before='origin.epoch == sessionEpoch && '; after=''},
    @{name='no-generation-check'; before='origin.generation == npcRewardOriginGeneration && '; after=''},
    @{name='unbounded-trace'; before='npcRewardOriginLogs >= 16'; after='false'}
)
$results = @()
foreach ($mutation in $mutations) {
    if ([regex]::Matches($source, [regex]::Escape($mutation.before)).Count -ne 1) {
        throw "NPC_ORIGIN_MUTATION_NOT_UNIQUE: $($mutation.name)"
    }
    $result = Run-Case $mutation.name ($source.Replace($mutation.before, $mutation.after))
    if ($result.exitCode -ne 1 -or $result.log -notmatch "NPC-ORIGIN checks=$count failures=[1-9]\d*") {
        throw "NPC_ORIGIN_MUTATION_NOT_BEHAVIORAL: $($mutation.name) $out"
    }
    $results += [pscustomobject]@{name=$mutation.name; rejected=$true}
}
foreach ($entry in $manifest) {
    if ((Get-FileHash -LiteralPath $entry.path).Hash -ne $entry.sha256) { throw "INPUT_CHANGED: $($entry.path)" }
}
[pscustomobject]@{checks=$count; mutations=$results; inputs=$manifest; realHarmony=$true;
    nativeUnityExecution=$false; paymentAuthority=$false; passed=$true} | ConvertTo-Json -Depth 6 |
    Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
Write-Host "NPC-ORIGIN PASS $count checks $($results.Count) mutants $out"
