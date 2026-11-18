param([string]$GameDirectory)
$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build/replica-body-motion-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$inputs = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputs
$paths = @('src/EtgMultiplayerReplaySpriteMesh.cs','src/EtgMultiplayerReplicaParts.cs', 'src/EtgMultiplayerBossPartsWire.cs',
    'src/EtgMultiplayerProtocol.cs', 'src/EtgMultiplayerReliableStream.cs',
    'tests/ReplicaBodyMotionTests.cs', 'tests/ReplicaBodyMotionRealApi.cs', 'tests/test_replica_body_motion.ps1')
$manifest = foreach ($relative in $paths) {
    $source = Join-Path $project $relative
    $copy = Join-Path $inputs (Split-Path -Leaf $relative)
    Copy-Item -LiteralPath $source -Destination $copy
    [pscustomobject]@{source=$source; snapshot=$copy}
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json')
$code = Get-Content -Raw -LiteralPath (Join-Path $inputs 'EtgMultiplayerReplicaParts.cs')
$csc = "$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/csc.exe"
$shared = @('EtgMultiplayerReplaySpriteMesh.cs','EtgMultiplayerBossPartsWire.cs', 'EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs') |
    ForEach-Object { Join-Path $inputs $_ }
function Run-Case([string]$Name, [string]$Code, [string]$Expected = '') {
    $file = Join-Path $run "$Name.cs"
    $exe = Join-Path $run "$Name.exe"
    [IO.File]::WriteAllText($file, $Code)
    & $csc -noconfig -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" `
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.Core.dll" `
        "-r:$env:WINDIR/Microsoft.NET/Framework64/v4.0.30319/System.dll" `
        @shared $file (Join-Path $inputs 'ReplicaBodyMotionTests.cs') 2>&1 |
        Set-Content -LiteralPath (Join-Path $run "$Name-compile.log")
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed, not a caught mutant: $Name" }
    $output = & $exe 2>&1 | Out-String
    $exitCode = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run "$Name.log")
    if ($Expected) {
        if ($exitCode -eq 0 -or -not $output.Contains($Expected)) { throw "Mutant survived: $Name : $output" }
        Write-Host "MUTATION-REJECTED $Name"
    } elseif ($exitCode -ne 0) { throw $output } else { Write-Host $output.Trim() }
}
Run-Case 'baseline' $code
$managed = Join-Path (Split-Path -Parent $project) 'EtG_Data/Managed'
if ($GameDirectory) { $managed = Join-Path $GameDirectory 'EtG_Data/Managed' }
$references = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Assembly-CSharp.dll',
    'Assembly-CSharp-firstpass.dll', 'UnityEngine.dll', 'UnityEngine.CoreModule.dll',
    'UnityEngine.PhysicsModule.dll', 'UnityEngine.Physics2DModule.dll') |
    ForEach-Object { '-r:' + (Join-Path $managed $_) }
& $csc -noconfig -nologo -nostdlib+ -langversion:5 -target:library `
    "-out:$(Join-Path $run 'real-engine-api.dll')" @references @shared `
    (Join-Path $inputs 'EtgMultiplayerReplicaParts.cs') (Join-Path $inputs 'ReplicaBodyMotionRealApi.cs') 2>&1 |
    Set-Content -LiteralPath (Join-Path $run 'real-engine-api-compile.log')
if ($LASTEXITCODE -ne 0) { throw 'Replica body real engine API compilation failed' }
Write-Host 'REAL-ENGINE-API-COMPILE PASS nativeUnityExecution=False'
$mutations = @(
    @('snap', 'part.offset = Vector2.Lerp(part.offset, offset, blend);', 'part.offset = offset;', 'FAIL arrival does not snap body'),
    @('angle-long', 'Mathf.LerpAngle(part.angle, angle, blend)', 'Mathf.Lerp(part.angle, angle, blend)', 'FAIL shortest angle path'),
    @('blend-frame-dependent', '1f - Mathf.Exp(-16f * elapsed)', '0.5f', 'FAIL arrival does not snap body'),
    @('gap', 'Time.unscaledTime - frame.receivedAt > 0.25f', 'false', 'FAIL long gap resets pose'),
    @('head-teleport', '(actor.transform.position - frame.renderedHead).sqrMagnitude > 64f', 'false', 'FAIL head teleport resets pose'),
    @('offset-teleport', '(part.offset - offset).sqrMagnitude > 64f', 'false', 'FAIL offset teleport resets pose'),
    @('topology', 'frame.packet[6] != packet[6]', 'false', 'FAIL topology resets atomically'),
    @('prefab-reset', 'part.posePrimed = false;', '', 'FAIL prefab replacement resets pose'),
    @('actor-replaced', '!object.ReferenceEquals(frame.actor, null) && !object.ReferenceEquals(frame.actor, actor)', 'false', 'FAIL actor replacement drops old pose'),
    @('destroyed-actor', '!object.ReferenceEquals(frame.actor, null)', 'frame.actor != null', 'FAIL destroyed actor replacement drops old pose'),
    @('render-stall', 'elapsed > 0.25f', 'false', 'FAIL render stall resets pose'),
    @('stored-tombstone', 'IsEnemyTombstoned(pair.Key) || !enemyStates.TryGetValue', '!enemyStates.TryGetValue', 'FAIL stored tombstone cannot draw'),
    @('duplicate-refresh', 'unchecked((int)(sequence - frame.sequence)) <= 0', 'unchecked((int)(sequence - frame.sequence)) < 0', 'FAIL duplicates do not refresh clock'),
    @('pending-cap', 'replicaBodyFrames.Count >= 32', 'false', 'FAIL pending bounded'),
    @('pending-expiry', 'Time.unscaledTime - frame.receivedAt > 10f', 'false', 'FAIL missing head expires')
)
foreach ($m in $mutations) {
    if ([regex]::Matches($code, [regex]::Escape($m[1])).Count -ne 1) { throw "Mutation target not unique: $($m[0])" }
    $mutant = $code.Replace($m[1], $m[2])
    Run-Case $m[0] $mutant $m[3]
}
[pscustomobject]@{pass=$true; mutations=$mutations.Count; realEngineApiCompile=$true;
    nativeUnityExecution=$false; productBuilt=$false; formalPluginDeployed=$false} |
    ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'result.json')
Write-Host "REPLICA-BODY-MOTION EVIDENCE $run"
