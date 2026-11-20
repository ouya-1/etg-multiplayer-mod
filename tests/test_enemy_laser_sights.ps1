$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 7) { throw 'PowerShell 7 required' }
$project = Split-Path -Parent $PSScriptRoot
$run = Join-Path $project ('build\enemy-laser-sights-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
if (Test-Path -LiteralPath $run) { throw 'Output must be a fresh build child.' }
$ancestor = Get-Item -LiteralPath $project
while ($null -ne $ancestor) {
    if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse output ancestor.' }
    $ancestor = $ancestor.Parent
}
if ((Test-Path -LiteralPath (Join-Path $project 'build')) -and
    ((Get-Item -LiteralPath (Join-Path $project 'build')).Attributes -band [IO.FileAttributes]::ReparsePoint)) {
    throw 'Reparse build directory.'
}
$inputDirectory = Join-Path $run 'inputs'
$null = New-Item -ItemType Directory -Path $inputDirectory -Force
$generated = [Collections.Generic.List[string]]::new()
try {
$names = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerBossChildrenWire.cs', 'EtgMultiplayerProjectileWire.cs',
    'EtgMultiplayerEnemyLaserWire.cs', 'EtgMultiplayerEnemyLaserSights.cs', 'EtgMultiplayerReplaySpriteMesh.cs', 'EtgMultiplayerMod.cs',
    'EtgMultiplayerWorld.cs', 'EtgMultiplayerTransportPolicy.cs')
$paths = @($names | ForEach-Object { Join-Path $project ('src\' + $_) }) + @(
    (Join-Path $PSScriptRoot 'EnemyLaserWireTests.cs'),
    (Join-Path $PSScriptRoot 'EnemyLaserRuntimeTests.cs'), $PSCommandPath)
$manifest = foreach ($path in $paths) {
    $snapshot = Join-Path $inputDirectory (Split-Path -Leaf $path)
    $generated.Add($snapshot)
    Copy-Item -LiteralPath $path -Destination $snapshot
    [pscustomobject]@{ source = $path; snapshot = $snapshot }
}
$manifest | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'source-manifest.json') -Encoding utf8
$compiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$common = @('EtgMultiplayerProtocol.cs', 'EtgMultiplayerReliableStream.cs', 'EtgMultiplayerProjectileWire.cs', 'EtgMultiplayerEnemyLaserWire.cs')
function Invoke-LaserSuite([string]$suite, [string]$label, [string]$replacementName = '', [string]$replacementPath = '') {
    $files = $common + @(if ($suite -eq 'wire') { 'EnemyLaserWireTests.cs' } else {
        'EtgMultiplayerBossChildrenWire.cs'; 'EtgMultiplayerEnemyLaserSights.cs'; 'EtgMultiplayerReplaySpriteMesh.cs'; 'EnemyLaserRuntimeTests.cs'
    })
    $sources = @($files | ForEach-Object {
        if ($_ -eq $replacementName) { $replacementPath } else { Join-Path $inputDirectory $_ }
    })
    $exe = Join-Path $run ($label + '.exe')
    $generated.Add($exe)
    & $compiler -nologo -utf8output -codepage:65001 -langversion:5 "-out:$exe" @sources 2>&1 |
        Tee-Object -FilePath (Join-Path $run ($label + '-compile.log')) | Out-Host
    if ($LASTEXITCODE -ne 0) { throw "Laser $label compilation failed (not a caught mutation): $run" }
    $output = @(& $exe 2>&1 | ForEach-Object { "$_" })
    $code = $LASTEXITCODE
    $output | Set-Content -LiteralPath (Join-Path $run ($label + '.log')) -Encoding utf8
    [pscustomobject]@{ exit = $code; output = $output }
}
$baseline = @{}
foreach ($suite in @('wire', 'runtime')) {
    $result = Invoke-LaserSuite $suite $suite
    $result.output | Write-Output
    if ($result.exit -ne 0) { throw "Laser $suite regression failed: $run" }
    $summary = @($result.output | Where-Object { $_ -match "^Enemy laser $suite`: (\d+) checks, 0 failures\.$" })
    if ($summary.Count -ne 1) { throw "Missing $suite result summary" }
    $null = $summary[0] -match '(\d+) checks'
    $baseline[$suite] = [int]$Matches[1]
}
# Full plugin integration is native-assembly BuildOnly checked separately. These
# source wiring assertions make a detached feature fail its own offline gate.
$main = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerMod.cs'))
$world = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerWorld.cs'))
$policy = [IO.File]::ReadAllText((Join-Path $inputDirectory 'EtgMultiplayerTransportPolicy.cs'))
$wiring = @(
    @('hook installation', $main.Contains('InstallEnemyLaserHooks(h);')),
    @('frame tick', $main.Contains('TickEnemyLaserSights(dt);')),
    @('floor cleanup', $main.Contains('ClearEnemyLaserSights();')),
    @('terminal cleanup', $main.Contains('DropEnemyLaser(id);')),
    @('world dispatch', $main.Contains('else if (type == EnemyLaserWire.MsgEnemyLaser) { if (IsClient) HandleEnemyLaser(data); }')),
    @('strict validator', [regex]::IsMatch($main, 'case EnemyLaserWire.MsgEnemyLaser:\s*return EnemyLaserWire.Valid\(data, ProtocolRevision\);')),
    @('world whitelist', $world.Contains('|| type == EnemyLaserWire.MsgEnemyLaser')),
    @('audited state delivery', $policy.Contains('Row(0xB0, ChannelId.State, DeliveryKind.UnreliableNoDelay, TransportPolicySource.Audited, "MsgEnemyLaser")')),
    @('pre-fire queue bypass', [regex]::IsMatch($main, 'return type == MsgPlayerState \|\| type == MsgEnemySnap \|\| type == MsgProjectileSnapshot[\s\S]{0,400}\|\| type == EnemyLaserWire.MsgEnemyLaser'))
)
foreach ($check in $wiring) { if (-not $check[1]) { throw "FAIL integration $($check[0])" } }
Write-Output "Enemy laser integration: $($wiring.Count) wiring checks."
$mutations = @(
    @{ Name='unconditional-native-rebuild'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='view.mesh.Apply(sight, (frame.Flags & EnemyLaserWire.Perpendicular) != 0);';
       After='sight.IsPerpendicular = (frame.Flags & EnemyLaserWire.Perpendicular) != 0; sight.ForceRotationRebuild();';
       Expected='FAIL laser stable 300 frames do not rebuild geometry' },
    @{ Name='orientation-only'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='view.mesh.Apply(sight, (frame.Flags & EnemyLaserWire.Perpendicular) != 0);';
       After='if (sight.IsPerpendicular != ((frame.Flags & EnemyLaserWire.Perpendicular) != 0)) sight.IsPerpendicular = (frame.Flags & EnemyLaserWire.Perpendicular) != 0;';
       Expected='FAIL laser rotation rebuilds geometry once' },
    @{ Name='duplicate-rotation-rebuild'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='view.mesh.Apply(sight, (frame.Flags & EnemyLaserWire.Perpendicular) != 0);';
       After='view.mesh.Apply(sight, (frame.Flags & EnemyLaserWire.Perpendicular) != 0); sight.ForceRotationRebuild();';
       Expected='FAIL laser rotation rebuilds geometry once' },
    @{ Name='zero-owner-rejected'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before='return frame != null && frame.Sequence != 0'; After='return frame != null && frame.EnemyId != 0 && frame.Sequence != 0';
       Expected='FAIL enemy zero is a valid sight owner' },
    @{ Name='duplicate-refresh'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before='unchecked((int)(frame.Sequence - previous.Sequence)) <= 0'; After='unchecked((int)(frame.Sequence - previous.Sequence)) < 0';
       Expected='FAIL duplicate sample rejected' },
    @{ Name='tombstone-admitted'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before=' || tombstoned || '; After=' || ';
       Expected='FAIL tombstone packet not stored' },
    @{ Name='lost-stop-sticky'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before=' && now - receivedAt <= StaleAfter'; After=''; Expected='FAIL lost stop expires sight' },
    @{ Name='stop-visible'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before='&& (frame.Flags & Visible) != 0'; After='&& true'; Expected='FAIL stop frame never draws' },
    @{ Name='oversized-geometry'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before=' && frame.Length * frame.Width <= 4096f'; After=''; Expected='FAIL tiled geometry area bounded' },
    @{ Name='old-revision-accepted'; Suite='wire'; File='EtgMultiplayerEnemyLaserWire.cs';
       Before=' || data[7] != revision'; After=''; Expected='FAIL wrong revision rejected' },
    @{ Name='native-hidden-line-sampled'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='source.renderer.enabled && '; After=''; Expected='FAIL native flash off edge immediate' },
    @{ Name='client-emits'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='if (IsClient || !hosting || !sessionStarted || id < 0'; After='if (!hosting || !sessionStarted || id < 0';
       Expected='FAIL client cannot capture host warnings' },
    @{ Name='old-floor-source'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='|| authority.floor != hostFloorCounter'; After=''; Expected='FAIL cached gun cannot sample an old floor' },
    @{ Name='tombstone-stored-view'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='IsEnemyTombstoned(pair.Key), present'; After='false, present'; Expected='FAIL tombstone suppresses an already stored frame' },
    @{ Name='hidden-weapon-warning'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before=' && !state.gunHidden'; After=''; Expected='FAIL hidden gun cannot draw sight' },
    @{ Name='native-controller-cloned'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='go.layer = template.sprite.gameObject.layer;'; After='go.AddComponent<LaserSightController>(); go.layer = template.sprite.gameObject.layer;';
       Expected='FAIL client view has no native countdown controller' },
    @{ Name='client-collider'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='sprite.CreateBoxCollider = false;'; After='sprite.CreateBoxCollider = true;'; Expected='FAIL client view cannot create collision' },
    @{ Name='anchor-before-collection'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='sprite.SetSprite(collection, frame.SpriteId);'; After='';
       Expected='FAIL native geometry initialized before anchor change' },
    @{ Name='view-under-frozen-subtree'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='sprite.anchor = template.sprite.anchor;'; After='sprite.transform.parent = actor.transform; sprite.anchor = template.sprite.anchor;';
       Expected='FAIL view independent of frozen enemy renderer subtree' },
    @{ Name='reset-hook-omitted'; Suite='runtime'; File='EtgMultiplayerEnemyLaserSights.cs';
       Before='harmony.Patch(reset, postfix: visual);'; After=''; Expected='FAIL all native observation hooks installed' }
)
$negativeResults = foreach ($mutation in $mutations) {
    $original = [IO.File]::ReadAllText((Join-Path $inputDirectory $mutation.File))
    if ([regex]::Matches($original, [regex]::Escape($mutation.Before)).Count -ne 1) {
        throw "Mutation target not unique: $($mutation.Name)"
    }
    $mutant = Join-Path $run ($mutation.Name + '.cs')
    $generated.Add($mutant)
    [IO.File]::WriteAllText($mutant, $original.Replace($mutation.Before, $mutation.After))
    $result = Invoke-LaserSuite $mutation.Suite $mutation.Name $mutation.File $mutant
    if ($result.exit -eq 0 -or $result.output -notcontains $mutation.Expected) {
        throw "Mutation not rejected by expected behavioral check: $($mutation.Name)"
    }
    Write-Host "MUTATION-REJECTED $($mutation.Name)"
    [pscustomobject]@{ name=$mutation.Name; compiled=$true; exit=$result.exit; expected=$mutation.Expected; caught=$true }
}
[pscustomobject]@{ pass=$true; wireChecks=$baseline.wire; runtimeChecks=$baseline.runtime;
    wiringChecks=$wiring.Count; mutations=@($negativeResults); nativeUnityExecution=$false;
    note='Real codec and complete runtime source; engine stand-ins. Not multiplayer screenshot/timing acceptance.' } |
    ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $run 'result.json') -Encoding utf8
Write-Output "ENEMY-LASER-EVIDENCE $run"
}
finally {
    $ancestor = Get-Item -LiteralPath $run
    while ($null -ne $ancestor) {
        if ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Reparse cleanup ancestor.' }
        $ancestor = $ancestor.Parent
    }
    if (@(Get-Process | Where-Object { $_.Path -and $_.Path.StartsWith($run + '\', [StringComparison]::OrdinalIgnoreCase) }).Count) {
        throw 'Generated test process is still active.'
    }
    foreach ($path in $generated) {
        if (-not (Test-Path -LiteralPath $path)) { continue }
        $file = Get-Item -LiteralPath $path
        if ($file.PSIsContainer -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            ($file.DirectoryName -ine $run -and $file.DirectoryName -ine $inputDirectory)) { throw 'Generated cleanup target changed.' }
        Remove-Item -LiteralPath $path -Force
    }
    [pscustomobject]@{ status='CLEANED'; scope='This invocation copied/generated source and executables';
        retained='Source paths, result and compile/runtime logs including rejected mutations'; localTouched=$false } |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $run 'cleanup-result.json') -Encoding utf8
}
exit 0
