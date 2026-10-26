$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$root = Split-Path -Parent $PSScriptRoot
$out = Join-Path $root ('build\bashellisk-death-transport-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
New-Item -ItemType Directory -Path $out | Out-Null
$runnerHash = (Get-FileHash -LiteralPath $PSCommandPath).Hash
Copy-Item -LiteralPath $PSCommandPath -Destination (Join-Path $out 'runner.ps1')
$paths = @('src\EtgMultiplayerBashelliskDeathTransport.cs','src\EtgMultiplayerBashelliskDeathWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs','src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs','tests\BashelliskDeathTransportTests.cs')
$inputs = foreach ($path in $paths) {
    $source = Join-Path $root $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$inputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'inputs.json') -Encoding utf8
$exe = Join-Path $out 'test.exe'
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$exe" @($inputs.snapshot)
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk transport compile failed' }
$baseline = & $exe 2>&1 | Out-String
$baselineExit = $LASTEXITCODE
$baseline | Set-Content -LiteralPath (Join-Path $out 'output.txt') -Encoding utf8
$summary = [regex]::Matches($baseline, 'BASHELLISK-DEATH-TRANSPORT PASS checks=(\d+) nativeNetworkExecution=False')
if ($baselineExit -ne 0 -or $summary.Count -ne 1 -or $baseline -cmatch '(?m)^FAIL') {
    throw "Bashellisk transport test failed: $baseline"
}
$checks = [int]$summary[0].Groups[1].Value
$baseline.Trim()
$mutants = @(
    @('native-room', 'stream.room = room;', 'stream.room = actor.ParentRoom;', 'unregistered replica uses authoritative room'),
    @('native-registration', 'if (actor.GetComponent<BashelliskHeadController>() == null)', 'if (actor.GetComponent<BashelliskHeadController>() == null || actor.ParentRoom == null)', 'terminal retires only replica after provenance'),
    @('actor-provenance', ' || !object.ReferenceEquals(state.actor, actor)', '', 'replacement cannot borrow terminal provenance'),
    @('bounds', 'if (!gm.Dungeon.data.CheckInBoundsAndValid(cell))', 'if (false)', 'invalid cell cannot resolve room'),
    @('missing-room', 'if (room == null) return BashelliskViewRefused(id, "no-room-at " + cell);', '', 'unresolved room preserves fallback'),
    @('terminal-gate', 'if (stream.frame.Ended) DisposeBashelliskView(stream);', '', 'end disposes view'),
    @('room-exit', '|| gm.PrimaryPlayer.CurrentRoom != stream.room', '', 'departure closes view'),
    @('late-reopen', 'if (stream.closed) return;', 'if (stream.closed) { stream.closed = false; stream.assembler = new BashelliskDeathWire.Assembler(id); }', 'terminal cannot reopen'),
    @('catalog-dispose', 'stream.resources.Dispose();', '', 'end disposes resource catalog'),
    @('catalog-without-view', 'if (stream.view != null) { stream.view.Dispose(); stream.view = null; }',
        'if (stream.view == null) return; stream.view.Dispose(); stream.view = null;', 'constructor failure disposes catalog without view')
)
$results = foreach ($m in $mutants) {
    $text = Get-Content -LiteralPath $inputs[0].snapshot -Raw
    if (!$text.Contains($m[1])) { throw "Mutation target absent: $($m[0])" }
    $path = Join-Path $out ($m[0] + '.cs')
    $text.Replace($m[1], $m[2]) | Set-Content -LiteralPath $path -Encoding utf8
    $target = Join-Path $out ($m[0] + '.exe')
    $sources = @($inputs.snapshot)
    $sources[0] = $path
    & "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -nologo -langversion:5 "-out:$target" @sources | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Bashellisk transport mutant compile failed: $($m[0])" }
    $output = & $target 2>&1 | Out-String
    $exit = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $out ($m[0] + '.txt')) -Encoding utf8
    if ($exit -ne 1 -or !$output.Contains('FAIL ' + $m[3])) { throw "Bashellisk transport mutant survived: $($m[0]): $output" }
    [pscustomobject]@{ name=$m[0]; exit=$exit; expected=$m[3]; detection='first-failing assertion' }
}
"MUTANTS $($mutants.Count) detected"
$apiInputs = foreach ($path in @('src\EtgMultiplayerBashelliskDeathVisual.cs',
    'src\EtgMultiplayerBashelliskDeathResources.cs', 'tests\BashelliskDeathTransportRealApi.cs',
    'src\EtgMultiplayerBashelliskDeathMaterials.cs')) {
    $source = Join-Path $root $path
    $copy = Join-Path $out (Split-Path -Leaf $source)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{ source=$source; snapshot=$copy; sha256=(Get-FileHash -LiteralPath $copy).Hash }
}
$apiInputs | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-inputs.json') -Encoding utf8
$managed = Join-Path (Split-Path -Parent $root) 'EtG_Data\Managed'
$assemblies = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll', 'UnityEngine.ParticleSystemModule.dll') |
    ForEach-Object { $path = Join-Path $managed $_
        [pscustomobject]@{path=$path; sha256=(Get-FileHash -LiteralPath $path).Hash} }
$assemblies | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $out 'api-manifest.json') -Encoding utf8
$references = @($assemblies | ForEach-Object { '-r:' + $_.path })
$apiSources = @($inputs.snapshot | Select-Object -First 5) + @($apiInputs.snapshot)
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $out 'real-engine-api.dll')" @references @apiSources 2>&1 |
    Tee-Object -FilePath (Join-Path $out 'real-engine-api-compile.txt')
if ($LASTEXITCODE -ne 0) { throw 'Bashellisk transport real engine API compilation failed' }
'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
foreach ($input in @($inputs) + @($apiInputs)) {
    if ((Get-FileHash -LiteralPath $input.source).Hash -ne $input.sha256 `
        -or (Get-FileHash -LiteralPath $input.snapshot).Hash -ne $input.sha256) {
        throw "Bashellisk transport source drift: $($input.source)"
    }
}
foreach ($assembly in $assemblies) {
    if ((Get-FileHash -LiteralPath $assembly.path).Hash -ne $assembly.sha256) {
        throw "Bashellisk transport assembly drift: $($assembly.path)"
    }
}
if ((Get-FileHash -LiteralPath $PSCommandPath).Hash -ne $runnerHash `
    -or (Get-FileHash -LiteralPath (Join-Path $out 'runner.ps1')).Hash -ne $runnerHash) {
    throw 'Bashellisk transport runner drift'
}
[pscustomobject]@{status='PASS'; checks=$checks; mutants=@($results); runnerSha256=$runnerHash
    realApiCompile=$true; sourceDrift=0; assemblyDrift=0; nativeNetworkExecution=$false
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false} |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'result.json') -Encoding utf8
"EVIDENCE $out"
