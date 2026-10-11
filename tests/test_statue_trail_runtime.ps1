$ErrorActionPreference='Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project=Split-Path -Parent $PSScriptRoot
$run=Join-Path $project ('build\statue-trail-runtime-'+(Get-Date -Format yyyyMMdd-HHmmss-fff))
$null=New-Item -ItemType Directory -Path $run
$files=@(
    'src\EtgMultiplayerStatueTrailWire.cs',
    'src\EtgMultiplayerStatueTrailGeometry.cs',
    'src\EtgMultiplayerStatueTrailResources.cs',
    'src\EtgMultiplayerStatueTrail.cs',
    'src\EtgMultiplayerStatueEyeWire.cs',
    'src\EtgMultiplayerBossChildrenWire.cs',
    'src\EtgMultiplayerBeholsterChargeWire.cs',
    'src\EtgMultiplayerProtocol.cs',
    'src\EtgMultiplayerReliableStream.cs',
    'tests\StatueTrailEngineStubs.cs',
    'tests\StatueTrailRuntimeFixture.cs',
    'tests\StatueTrailRuntimeHarness.cs',
    'tests\StatueTrailRuntimeTests.cs') | ForEach-Object { Join-Path $project $_ }
$files | Get-FileHash | ConvertTo-Json | Set-Content (Join-Path $run 'source-manifest.json') -Encoding utf8
$files | ForEach-Object { Copy-Item -LiteralPath $_ -Destination $run }
$inputs=@($files | ForEach-Object { Join-Path $run (Split-Path -Leaf $_) })
$csc="$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$exe=Join-Path $run 'StatueTrailRuntimeTests.exe'
& $csc -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @inputs
if($LASTEXITCODE -ne 0){throw "Compile failed: $run"}
& $exe | Tee-Object -FilePath (Join-Path $run 'result.log')
if($LASTEXITCODE -ne 0){throw "Tests failed: $run"}
$managed=Join-Path (Split-Path -Parent $project) 'EtG_Data\Managed'
$apiSources=@($inputs | Where-Object { (Split-Path -Leaf $_) -notin @(
    'StatueTrailEngineStubs.cs','StatueTrailRuntimeHarness.cs','StatueTrailRuntimeTests.cs') })
$apiRefs=@('mscorlib.dll','System.dll','System.Core.dll','Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll','UnityEngine.dll','UnityEngine.CoreModule.dll',
    'UnityEngine.ParticleSystemModule.dll','UnityEngine.PhysicsModule.dll',
    'UnityEngine.Physics2DModule.dll') | ForEach-Object { '-r:'+(Join-Path $managed $_) }
$apiLog=Join-Path $run 'real-engine-api-compile.log'
& $csc -noconfig -nologo -utf8output -codepage:65001 -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $run 'real-engine-api.dll')" @apiRefs @apiSources *> $apiLog
if($LASTEXITCODE -ne 0){Get-Content -LiteralPath $apiLog; throw "Real engine API compile failed: $run"}
Write-Host 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$mutants=@(
    @{ Name='pending-cap'; Index=3; Find='assembler == null && statueTrailPending.Count >= StatueTrailWire.MaxOwners'; Replace='false'; Expected='partial flood cannot allocate views or exceed pending cap' },
    @{ Name='pending-expiry'; Index=3; Find='!StatueTrailWire.Fresh(statueTrailPending[id].startedAt, now)'; Replace='false'; Expected='partial-only owners expire without replay entry' },
    @{ Name='pending-tombstone'; Index=3; Find='if (IsEnemyTombstoned(part.Enemy)) return;'; Replace=''; Expected='tombstone rejected before partial allocation' },
    @{ Name='first-material-table'; Index=3; Find='if (c == 0) materials = table;'; Replace='materials = table;'; Expected='first chunk material table survives later chunks' },
    @{ Name='mixed-level'; Index=3; Find='assembler.level != part.Level'; Replace='false'; Expected='mixed multipart header rejected at 14' },
    @{ Name='mixed-visible'; Index=3; Find='assembler.visible != part.Visible'; Replace='false'; Expected='mixed multipart header rejected at 15' },
    @{ Name='full-authored-count'; Index=3; Find='frame.Trails.Length != view.trails.Count'; Replace='false'; Expected='naming a subset of authored ids fails closed' },
    @{ Name='native-empty-node'; Index=3; Find='StatueTrailResources.Node node = nodes[i];'; Replace='StatueTrailResources.Node node = nodes[i]; if (node != null && node.PointCount == 0) continue;'; Expected='native sample preserves zero-point authored nodes' },
    @{ Name='native-active-state'; Index=2; Find='Enabled = renderer.enabled && renderer.gameObject.activeInHierarchy'; Replace='Enabled = renderer.enabled'; Expected='inactive child cannot report visible' },
    @{ Name='world-points'; Index=3; Find='line.SetPositions(world);'; Replace='line.SetPositions(new Vector3[count]);'; Expected='world points drawn verbatim (bent mid point)' },
    @{ Name='level-cleanup'; Index=3; Find='DestroyStatueTrailGameObject(previous);'; Replace='previous.SetActive(false);'; Expected='previous staging clone was destroyed (no leak)' },
    @{ Name='prevalidate-components'; Index=3; Find='StatueTrailResources.AssertPureTrailTree(prefab);'; Replace=''; Expected='script-bearing tree refused' }
)
foreach($mutant in $mutants) {
    $folder=Join-Path $run $mutant.Name
    $null=New-Item -ItemType Directory -Path $folder
    $text=Get-Content -LiteralPath $inputs[$mutant.Index] -Raw
    if(([regex]::Matches($text,[regex]::Escape($mutant.Find))).Count -ne 1) {
        throw "Mutation target not unique: $($mutant.Name)"
    }
    $changed=Join-Path $folder (Split-Path -Leaf $inputs[$mutant.Index])
    $text.Replace($mutant.Find,$mutant.Replace) | Set-Content -LiteralPath $changed -Encoding utf8
    $sources=@($inputs); $sources[$mutant.Index]=$changed
    $mutantExe=Join-Path $folder 'test.exe'
    & $csc -nologo -utf8output -codepage:65001 -langversion:5 "-out:$mutantExe" @sources *> (Join-Path $folder 'compile.log')
    if($LASTEXITCODE -ne 0){throw "Mutant compile failed: $($mutant.Name)"}
    $output=& $mutantExe 2>&1
    $exit=$LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $folder 'result.log') -Encoding utf8
    if($exit -eq 0 -or ($output -join "`n") -notlike "*FAIL $($mutant.Expected)*") {
        throw "Mutant not detected as expected: $($mutant.Name): $output"
    }
    Write-Host "MUTANT REJECTED $($mutant.Name)"
}
Write-Output "STATUE-TRAIL-RUNTIME-EVIDENCE $run"
